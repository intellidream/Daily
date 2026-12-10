import Foundation

/// Stroke weight preset for custom glyphs compiled into Loreen-patched TTF fonts.
public enum LoreenStrokeWeight: Int, CaseIterable, Codable, Sendable, Identifiable {
    case thin = 24
    case regular = 33
    case bold = 44

    public var id: Int { rawValue }

    public var displayName: String {
        switch self {
        case .thin: return "Thin"
        case .regular: return "Regular"
        case .bold: return "Bold"
        }
    }

    public static func nearest(to width: Int) -> LoreenStrokeWeight {
        allCases.min(by: { abs($0.rawValue - width) < abs($1.rawValue - width) }) ?? .regular
    }
}

/// Offline-first persisted configuration for a user's custom Loreen Glyph Studio alphabet.
public struct LoreenCustomScriptConfig: Codable, Equatable, Sendable {
    public var isActive: Bool
    public var scriptName: String
    public var version: Int
    public var strokeWidth: Int
    public var overrides: [String: [[LoreenPoint]]]
    public var updatedAt: Date

    public init(
        isActive: Bool = false,
        scriptName: String = "My Script",
        version: Int = 1,
        strokeWidth: Int = LoreenStrokeWeight.regular.rawValue,
        overrides: [String: [[LoreenPoint]]] = [:],
        updatedAt: Date = Date()
    ) {
        self.isActive = isActive
        self.scriptName = scriptName
        self.version = version
        self.strokeWidth = strokeWidth
        self.overrides = overrides
        self.updatedAt = updatedAt
    }

    public var hasCustomGlyphs: Bool {
        !overrides.isEmpty
    }

    public var effectiveWeight: LoreenStrokeWeight {
        LoreenStrokeWeight.nearest(to: strokeWidth)
    }

    public func strokesForCharacterOverrides() -> [Character: [[LoreenPoint]]] {
        var mapped: [Character: [[LoreenPoint]]] = [:]
        mapped.reserveCapacity(overrides.count)
        for (key, strokes) in overrides {
            guard key.count == 1,
                  let ch = key.uppercased().first,
                  ch >= "A" && ch <= "Z",
                  !strokes.isEmpty else {
                continue
            }
            mapped[ch] = strokes
        }
        return mapped
    }

    /// Encodes overrides as quantized `0...1000` integer pairs (`[[[x, y]]]`) for minimal Supabase JSONB egress.
    public func compactOverridesPayload() -> [String: [[[Int]]]] {
        var payload: [String: [[[Int]]]] = [:]
        payload.reserveCapacity(overrides.count)
        for (key, strokes) in overrides {
            let upper = key.uppercased()
            guard upper.count == 1, let ch = upper.first, ch >= "A" && ch <= "Z" else { continue }
            let encodedStrokes: [[[Int]]] = strokes.compactMap { stroke in
                guard !stroke.isEmpty else { return nil }
                return stroke.map { pt in
                    let qx = Int((min(1.0, max(0.0, pt.x)) * 1000.0).rounded())
                    let qy = Int((min(1.0, max(0.0, pt.y)) * 1000.0).rounded())
                    return [qx, qy]
                }
            }
            if !encodedStrokes.isEmpty {
                payload[upper] = encodedStrokes
            }
        }
        return payload
    }

    /// Expands quantized `0...1000` integer pairs back into normalized `LoreenPoint` strokes.
    public static func expandCompactOverrides(_ compact: [String: [[[Int]]]]) -> [String: [[LoreenPoint]]] {
        var result: [String: [[LoreenPoint]]] = [:]
        for (key, rawStrokes) in compact {
            let upper = key.uppercased()
            guard upper.count == 1, let ch = upper.first, ch >= "A" && ch <= "Z" else { continue }
            let expanded: [[LoreenPoint]] = rawStrokes.compactMap { stroke in
                let pts: [LoreenPoint] = stroke.compactMap { pair in
                    guard pair.count >= 2 else { return nil }
                    let nx = min(1.0, max(0.0, Double(pair[0]) / 1000.0))
                    let ny = min(1.0, max(0.0, Double(pair[1]) / 1000.0))
                    return LoreenPoint(x: nx, y: ny)
                }
                return pts.isEmpty ? nil : pts
            }
            if !expanded.isEmpty {
                result[upper] = expanded
            }
        }
        return result
    }
}

/// Cleans, Chaikin-smooths, and Douglas-Peucker simplifies hand-drawn strokes
/// so stored JSON stays tiny (~150 bytes/letter) while glyphs stay crisp at any display size.
public enum LoreenStrokeSmoother {
    public static func clean(strokes: [[LoreenPoint]]) -> [[LoreenPoint]] {
        strokes.compactMap { cleanSingleStroke($0) }
    }

    private static func cleanSingleStroke(_ raw: [LoreenPoint]) -> [LoreenPoint]? {
        let clamped = raw.map {
            LoreenPoint(
                x: min(0.98, max(0.02, $0.x)),
                y: min(0.98, max(0.02, $0.y))
            )
        }
        guard let first = clamped.first else { return nil }

        // Deduplicate samples closer than 0.004 in normalized coordinates
        var deduped: [LoreenPoint] = [first]
        deduped.reserveCapacity(clamped.count)
        for pt in clamped.dropFirst() {
            if let prev = deduped.last, hypot(pt.x - prev.x, pt.y - prev.y) >= 0.004 {
                deduped.append(pt)
            }
        }

        // Preserve intentional single-point dot strokes as [p]
        if deduped.count == 1 {
            return deduped
        }

        // 1 pass of endpoint-preserving Chaikin smoothing when there are 3+ points
        var smoothed = deduped
        if smoothed.count >= 3 {
            var next: [LoreenPoint] = [smoothed[0]]
            next.reserveCapacity(smoothed.count * 2)
            for idx in 0..<(smoothed.count - 1) {
                let p0 = smoothed[idx]
                let p1 = smoothed[idx + 1]
                let q = LoreenPoint(x: 0.75 * p0.x + 0.25 * p1.x, y: 0.75 * p0.y + 0.25 * p1.y)
                let r = LoreenPoint(x: 0.25 * p0.x + 0.75 * p1.x, y: 0.25 * p0.y + 0.75 * p1.y)
                next.append(q)
                next.append(r)
            }
            if let last = smoothed.last {
                next.append(last)
            }
            smoothed = next
        }

        // Simplify with Douglas-Peucker; tighten cap to <= 40 points per stroke
        var simplified = douglasPeucker(smoothed, epsilon: 0.006)
        if simplified.count > 40 {
            simplified = douglasPeucker(smoothed, epsilon: 0.012)
        }
        if simplified.count > 40, let last = simplified.last {
            let step = max(1, simplified.count / 39)
            var capped = stride(from: 0, to: simplified.count - 1, by: step).map { simplified[$0] }
            capped.append(last)
            simplified = capped
        }
        return simplified.isEmpty ? nil : simplified
    }

    private static func douglasPeucker(_ pts: [LoreenPoint], epsilon: Double) -> [LoreenPoint] {
        guard pts.count >= 3 else { return pts }
        let start = pts[0]
        let end = pts[pts.count - 1]
        var maxDist = 0.0
        var maxIdx = 0

        for idx in 1..<(pts.count - 1) {
            let d = perpendicularDistance(pts[idx], lineStart: start, lineEnd: end)
            if d > maxDist {
                maxDist = d
                maxIdx = idx
            }
        }

        if maxDist > epsilon {
            let left = douglasPeucker(Array(pts[0...maxIdx]), epsilon: epsilon)
            let right = douglasPeucker(Array(pts[maxIdx..<pts.count]), epsilon: epsilon)
            return Array(left.dropLast()) + right
        } else {
            return [start, end]
        }
    }

    private static func perpendicularDistance(_ p: LoreenPoint, lineStart a: LoreenPoint, lineEnd b: LoreenPoint) -> Double {
        let dx = b.x - a.x
        let dy = b.y - a.y
        let magSq = dx * dx + dy * dy
        if magSq < 1e-12 {
            return hypot(p.x - a.x, p.y - a.y)
        }
        return abs(dy * p.x - dx * p.y + b.x * a.y - b.y * a.x) / sqrt(magSq)
    }
}
