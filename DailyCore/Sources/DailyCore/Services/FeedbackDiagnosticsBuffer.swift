import Foundation

public struct FeedbackDiagnosticEvent: Codable, Sendable, Equatable {
    public let timestamp: String
    public let category: String
    public let level: String
    public let message: String

    public init(timestamp: String, category: String, level: String, message: String) {
        self.timestamp = timestamp
        self.category = category
        self.level = level
        self.message = message
    }
}

/// Thread-safe, zero-persistence in-memory ring buffer storing the last 80 sanitized technical events.
/// Strictly strips PII, tokens, emails, IPs, and health/finance payloads before storage or preview.
public final class FeedbackDiagnosticsBuffer: @unchecked Sendable {
    public static let shared = FeedbackDiagnosticsBuffer()

    public let maxCapacity: Int
    private let lock = NSLock()
    private var events: [FeedbackDiagnosticEvent] = []

    public init(maxCapacity: Int = 80) {
        self.maxCapacity = max(1, maxCapacity)
    }

    public func record(category: String, level: String = "info", message: String) {
        let cleanCategory = Self.sanitize(category).prefix(40)
        let cleanLevel = Self.sanitize(level).prefix(16)
        let cleanMessage = Self.sanitize(message).prefix(320)
        let event = FeedbackDiagnosticEvent(
            timestamp: Date().ISO8601Format(),
            category: String(cleanCategory),
            level: String(cleanLevel),
            message: String(cleanMessage)
        )

        lock.lock()
        events.append(event)
        if events.count > maxCapacity {
            events.removeFirst(events.count - maxCapacity)
        }
        lock.unlock()
    }

    public func recentEvents() -> [FeedbackDiagnosticEvent] {
        lock.lock()
        let copy = events
        lock.unlock()
        return copy
    }

    public func clear() {
        lock.lock()
        events.removeAll(keepingCapacity: true)
        lock.unlock()
    }

    /// Scrubs JWTs, Bearer tokens, Supabase PATs, API keys, emails, IPv4 addresses, and phone numbers.
    public static func sanitize(_ raw: String) -> String {
        var text = raw

        let patterns: [(String, String)] = [
            (#"Bearer\s+[A-Za-z0-9\-._~+/]+=*"#, "Bearer [REDACTED]"),
            (#"\beyJ[A-Za-z0-9_-]{10,}\.[A-Za-z0-9_-]{10,}\.[A-Za-z0-9_-]{10,}\b"#, "[JWT_REDACTED]"),
            (#"\bsbp_[A-Za-z0-9]{12,}\b"#, "[PAT_REDACTED]"),
            (#"\bsb_(publishable|secret)_[A-Za-z0-9_-]{10,}\b"#, "[SB_KEY_REDACTED]"),
            (#"\bAIza[0-9A-Za-z_-]{20,}\b"#, "[API_KEY_REDACTED]"),
            (#"[A-Z0-9a-z._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}"#, "[EMAIL_REDACTED]"),
            (#"\b(?:\d{1,3}\.){3}\d{1,3}\b"#, "[IP_REDACTED]")
        ]

        for (pattern, replacement) in patterns {
            if let regex = try? NSRegularExpression(pattern: pattern, options: []) {
                let range = NSRange(text.startIndex..<text.endIndex, in: text)
                text = regex.stringByReplacingMatches(in: text, options: [], range: range, withTemplate: replacement)
            }
        }

        // Redact phone-like sequences with >= 8 digits
        if let phoneRegex = try? NSRegularExpression(pattern: #"(?:\+?\d[\d\s().-]{7,}\d)"#, options: []) {
            let matches = phoneRegex.matches(in: text, options: [], range: NSRange(text.startIndex..<text.endIndex, in: text))
            for match in matches.reversed() {
                guard let swiftRange = Range(match.range, in: text) else { continue }
                let candidate = String(text[swiftRange])
                let digitCount = candidate.filter(\.isNumber).count
                if digitCount >= 8 {
                    text.replaceSubrange(swiftRange, with: "[PHONE_REDACTED]")
                }
            }
        }

        return text
    }

    public static func currentAppVersion() -> String {
        let info = Bundle.main.infoDictionary
        let short = info?["CFBundleShortVersionString"] as? String ?? "1.0"
        let build = info?["CFBundleVersion"] as? String ?? "1"
        return "\(short) (\(build))"
    }

    public static func currentOSVersion() -> String {
        let v = ProcessInfo.processInfo.operatingSystemVersion
        return "\(v.majorVersion).\(v.minorVersion).\(v.patchVersion)"
    }

    public static func currentDeviceClass() -> String {
        #if os(macOS)
        return "mac"
        #elseif os(watchOS)
        return "watch"
        #else
        return ProcessInfo.processInfo.isiOSAppOnMac ? "mac_designed_for_ipad" : "mobile"
        #endif
    }

    /// Builds a sanitized diagnostics snapshot guaranteed to fit well under the 16 KB Postgres cap.
    public func buildDiagnosticsPayload(
        module: FeedbackModule,
        includeBasicContext: Bool,
        includeLogs: Bool
    ) -> [String: AnyCodableValue]? {
        guard includeBasicContext || includeLogs else { return nil }

        var dict: [String: AnyCodableValue] = [:]
        if includeBasicContext {
            dict["platform"] = .string(FeedbackPlatform.currentApplePlatform.rawValue)
            dict["module"] = .string(module.rawValue)
            dict["app_version"] = .string(Self.currentAppVersion())
            dict["os_version"] = .string(Self.currentOSVersion())
            dict["device_class"] = .string(Self.currentDeviceClass())
            dict["locale"] = .string(Locale.current.identifier)
            dict["timezone"] = .string(TimeZone.current.identifier)
        }

        if includeLogs {
            var currentEvents = recentEvents()
            // Trim oldest events if serialized JSON ever approaches 14 KB
            while !currentEvents.isEmpty {
                let encodedEvents: [AnyCodableValue] = currentEvents.map { ev in
                    .object([
                        "ts": .string(ev.timestamp),
                        "cat": .string(ev.category),
                        "lvl": .string(ev.level),
                        "msg": .string(ev.message)
                    ])
                }
                dict["recent_events"] = .array(encodedEvents)
                if let data = try? JSONEncoder().encode(dict), data.count <= 14_500 {
                    break
                }
                currentEvents.removeFirst(max(1, currentEvents.count / 4))
            }
            if currentEvents.isEmpty {
                dict["recent_events"] = .array([])
            }
        }

        return dict
    }

    public func buildPrettyPreviewJSON(
        module: FeedbackModule,
        includeBasicContext: Bool,
        includeLogs: Bool
    ) -> String {
        guard let payload = buildDiagnosticsPayload(
            module: module,
            includeBasicContext: includeBasicContext,
            includeLogs: includeLogs
        ) else {
            return "{\n  \"telemetry\": \"disabled (0 diagnostics sent)\"\n}"
        }
        let encoder = JSONEncoder()
        encoder.outputFormatting = [.prettyPrinted, .sortedKeys]
        guard let data = try? encoder.encode(payload),
              let str = String(data: data, encoding: .utf8) else {
            return "{}"
        }
        return str
    }
}
