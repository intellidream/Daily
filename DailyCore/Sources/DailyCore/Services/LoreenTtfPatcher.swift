import Foundation

public enum LoreenTtfPatcherError: Error, LocalizedError, Sendable {
    case invalidBaseFont
    case missingRequiredTable(String)
    case encodingFailed

    public var errorDescription: String? {
        switch self {
        case .invalidBaseFont:
            return "Base Loreen TTF data is malformed or truncated."
        case .missingRequiredTable(let tag):
            return "Base Loreen TTF is missing required table '\(tag)'."
        case .encodingFailed:
            return "Failed to encode custom Loreen TTF tables."
        }
    }
}

/// Deterministic, zero-dependency binary TrueType (`sfnt`) patcher.
/// Takes bundled `Loreen-Regular.ttf`, replaces only user-overridden A–Z glyph outlines (`glyf`)
/// and advance metrics (`hmtx`), preserves `cmap` (so lowercase, Romanian diacritics ĂÂÎȘȚ,
/// digits, and DSL punctuation remain intact), updates `loca`/`head`/`maxp`/`hhea`/`name`,
/// and emits a cache-busted, OS-ready `.ttf` binary (~15–25 KB).
public enum LoreenTtfPatcher {
    private static let defaultAdvance: Int = 860

    public static func buildCustomFont(
        baseFontData: Data,
        overrides: [String: [[LoreenPoint]]],
        halfStroke: Double,
        familyAndPostScriptName: String,
        versionNumber: Int
    ) throws -> Data {
        guard baseFontData.count >= 12 else {
            throw LoreenTtfPatcherError.invalidBaseFont
        }

        let numTables = Int(readUInt16(baseFontData, at: 4))
        guard numTables >= 10, baseFontData.count >= 12 + numTables * 16 else {
            throw LoreenTtfPatcherError.invalidBaseFont
        }

        var tables: [String: Data] = [:]
        tables.reserveCapacity(numTables)
        for i in 0..<numTables {
            let recOffset = 12 + i * 16
            guard let tag = String(data: baseFontData[recOffset..<(recOffset + 4)], encoding: .ascii) else {
                throw LoreenTtfPatcherError.invalidBaseFont
            }
            let offset = Int(readUInt32(baseFontData, at: recOffset + 8))
            let length = Int(readUInt32(baseFontData, at: recOffset + 12))
            guard offset >= 0, length >= 0, offset + length <= baseFontData.count else {
                throw LoreenTtfPatcherError.invalidBaseFont
            }
            tables[tag] = Data(baseFontData[offset..<(offset + length)])
        }

        let requiredTags = ["OS/2", "cmap", "glyf", "head", "hhea", "hmtx", "loca", "maxp", "name", "post"]
        for tag in requiredTags where tables[tag] == nil {
            throw LoreenTtfPatcherError.missingRequiredTable(tag)
        }

        var head = tables["head"]!
        var hhea = tables["hhea"]!
        var maxp = tables["maxp"]!
        let hmtx = tables["hmtx"]!
        let loca = tables["loca"]!
        let glyf = tables["glyf"]!
        let cmap = tables["cmap"]!

        guard head.count >= 54, hhea.count >= 36, maxp.count >= 10 else {
            throw LoreenTtfPatcherError.invalidBaseFont
        }

        let numGlyphs = Int(readUInt16(maxp, at: 4))
        let indexToLocFormat = Int(readInt16(head, at: 50))
        let numHMetrics = Int(readUInt16(hhea, at: 34))
        guard numGlyphs > 0, numHMetrics == numGlyphs else {
            throw LoreenTtfPatcherError.invalidBaseFont
        }

        // 1. Parse loca into per-glyph raw data slices
        var locaOffsets: [Int] = []
        locaOffsets.reserveCapacity(numGlyphs + 1)
        if indexToLocFormat == 0 {
            guard loca.count >= (numGlyphs + 1) * 2 else { throw LoreenTtfPatcherError.invalidBaseFont }
            for i in 0...numGlyphs {
                locaOffsets.append(Int(readUInt16(loca, at: i * 2)) * 2)
            }
        } else {
            guard loca.count >= (numGlyphs + 1) * 4 else { throw LoreenTtfPatcherError.invalidBaseFont }
            for i in 0...numGlyphs {
                locaOffsets.append(Int(readUInt32(loca, at: i * 4)))
            }
        }

        var glyphSlices: [Data] = []
        glyphSlices.reserveCapacity(numGlyphs)
        for gid in 0..<numGlyphs {
            let start = locaOffsets[gid]
            let end = locaOffsets[gid + 1]
            guard start >= 0, end >= start, end <= glyf.count else {
                throw LoreenTtfPatcherError.invalidBaseFont
            }
            glyphSlices.append(Data(glyf[start..<end]))
        }

        // 2. Parse hmtx entries
        guard hmtx.count >= numGlyphs * 4 else { throw LoreenTtfPatcherError.invalidBaseFont }
        var metrics: [(advance: UInt16, lsb: Int16)] = []
        metrics.reserveCapacity(numGlyphs)
        for gid in 0..<numGlyphs {
            metrics.append((
                advance: readUInt16(hmtx, at: gid * 4),
                lsb: readInt16(hmtx, at: gid * 4 + 2)
            ))
        }

        // 3. Map A-Z codepoints to glyph IDs using existing cmap format 4 subtable
        let letterGids = try parseCmapAsciiUppercaseGids(cmap)

        var globalXMin = Int(readInt16(head, at: 36))
        var globalYMin = Int(readInt16(head, at: 38))
        var globalXMax = Int(readInt16(head, at: 40))
        var globalYMax = Int(readInt16(head, at: 42))
        var maxPoints = Int(readUInt16(maxp, at: 6))
        var maxContours = Int(readUInt16(maxp, at: 8))

        // 4. Compile & patch overridden glyphs
        let effectiveHalfStroke = min(56.0, max(16.0, halfStroke))
        for (rawKey, rawStrokes) in overrides {
            let key = rawKey.uppercased()
            guard key.count == 1,
                  let gid = letterGids[key],
                  gid >= 0, gid < numGlyphs,
                  !rawStrokes.isEmpty else {
                continue
            }

            let compiled = encodeStrokesAsSimpleGlyph(rawStrokes, halfStroke: effectiveHalfStroke)
            glyphSlices[gid] = compiled.glyphData
            metrics[gid] = (advance: UInt16(compiled.advanceWidth), lsb: Int16(compiled.xMin))

            if compiled.pointCount > maxPoints { maxPoints = compiled.pointCount }
            if compiled.contourCount > maxContours { maxContours = compiled.contourCount }
            if compiled.pointCount > 0 {
                globalXMin = min(globalXMin, compiled.xMin)
                globalYMin = min(globalYMin, compiled.yMin)
                globalXMax = max(globalXMax, compiled.xMax)
                globalYMax = max(globalYMax, compiled.yMax)
            }
        }

        // 5. Rebuild glyf & long (32-bit) loca table
        var newGlyf = Data()
        var newLoca = Data()
        for gid in 0..<numGlyphs {
            appendUInt32(&newLoca, UInt32(newGlyf.count))
            var slice = glyphSlices[gid]
            while slice.count % 4 != 0 {
                slice.append(0)
            }
            newGlyf.append(slice)
        }
        appendUInt32(&newLoca, UInt32(newGlyf.count))

        // 6. Rebuild hmtx
        var newHmtx = Data()
        newHmtx.reserveCapacity(numGlyphs * 4)
        var maxAdvance: UInt16 = 0
        for m in metrics {
            appendUInt16(&newHmtx, m.advance)
            appendInt16(&newHmtx, m.lsb)
            if m.advance > maxAdvance { maxAdvance = m.advance }
        }

        // 7. Patch head, maxp, hhea
        writeInt16(&head, at: 36, Int16(clamping: globalXMin))
        writeInt16(&head, at: 38, Int16(clamping: globalYMin))
        writeInt16(&head, at: 40, Int16(clamping: globalXMax))
        writeInt16(&head, at: 42, Int16(clamping: globalYMax))
        writeInt16(&head, at: 50, 1) // long loca (format 1)
        writeUInt32(&head, at: 8, 0) // clear checkSumAdjustment before computing checksums

        writeUInt16(&maxp, at: 6, UInt16(clamping: maxPoints))
        writeUInt16(&maxp, at: 8, UInt16(clamping: maxContours))

        writeUInt16(&hhea, at: 10, maxAdvance)

        // 8. Rebuild name table with cache-busting family & PostScript name
        let newName = try buildNameTable(
            familyAndPostScriptName: familyAndPostScriptName,
            versionNumber: versionNumber
        )

        tables["glyf"] = newGlyf
        tables["loca"] = newLoca
        tables["hmtx"] = newHmtx
        tables["head"] = head
        tables["maxp"] = maxp
        tables["hhea"] = hhea
        tables["name"] = newName

        // 9. Assemble SFNT container in alphabetical tag order
        return assembleSfnt(tables: tables)
    }

    // MARK: - Glyph Stroke Compilation

    private struct CompiledGlyph {
        let glyphData: Data
        let advanceWidth: Int
        let xMin: Int
        let yMin: Int
        let xMax: Int
        let yMax: Int
        let contourCount: Int
        let pointCount: Int
    }

    private static func normalizedToFontUnits(_ pt: LoreenPoint) -> (Double, Double) {
        let nx = min(1.0, max(0.0, pt.x))
        let ny = min(1.0, max(0.0, pt.y))
        let fx = 430.0 + (nx - 0.5) * 1140.0
        let fy = min(820.0, max(-160.0, (0.8166667 - ny) * 1176.0))
        return (fx, fy)
    }

    private static func encodeStrokesAsSimpleGlyph(
        _ strokes: [[LoreenPoint]],
        halfStroke: Double
    ) -> CompiledGlyph {
        var contours: [[(Int, Int)]] = []

        for rawStroke in strokes where !rawStroke.isEmpty {
            let fontPts = rawStroke.map(normalizedToFontUnits)
            if fontPts.count == 1 {
                if let ring = clockwiseDotContour(center: fontPts[0], radius: halfStroke * 1.15) {
                    contours.append(ring)
                }
                continue
            }

            var addedSegment = false
            for idx in 0..<(fontPts.count - 1) {
                let p0 = fontPts[idx]
                let p1 = fontPts[idx + 1]
                if hypot(p1.0 - p0.0, p1.1 - p0.1) < 2.0 {
                    continue
                }
                addedSegment = true
                if let ring = clockwiseCapsuleContour(from: p0, to: p1, radius: halfStroke) {
                    contours.append(ring)
                }
            }

            if !addedSegment, let first = fontPts.first {
                if let ring = clockwiseDotContour(center: first, radius: halfStroke * 1.15) {
                    contours.append(ring)
                }
            }
        }

        guard !contours.isEmpty else {
            return CompiledGlyph(
                glyphData: Data(),
                advanceWidth: defaultAdvance,
                xMin: 0,
                yMin: 0,
                xMax: 0,
                yMax: 0,
                contourCount: 0,
                pointCount: 0
            )
        }

        // Compute raw bounding box and adjust horizontal placement + advance so letters never clip or collide
        var rawMinX = Int.max
        var rawMaxX = Int.min
        var minY = Int.max
        var maxY = Int.min
        for ring in contours {
            for (x, y) in ring {
                if x < rawMinX { rawMinX = x }
                if x > rawMaxX { rawMaxX = x }
                if y < minY { minY = y }
                if y > maxY { maxY = y }
            }
        }

        let targetPad = 55
        var shiftX = 0
        if rawMinX < targetPad {
            shiftX = targetPad - rawMinX
        } else if rawMaxX > defaultAdvance - targetPad {
            let centeredShift = ((defaultAdvance - (rawMaxX - rawMinX)) / 2) - rawMinX
            shiftX = max(targetPad - rawMinX, centeredShift)
        }

        if shiftX != 0 {
            contours = contours.map { ring in
                ring.map { ($0.0 + shiftX, $0.1) }
            }
        }

        let minX = rawMinX + shiftX
        let maxX = rawMaxX + shiftX
        let widthNeeded = (maxX - minX) + targetPad * 2
        let advance = min(1300, max(defaultAdvance, max(maxX + targetPad, widthNeeded)))

        // Encode simple TrueType glyf record
        var data = Data()
        var endPts: [UInt16] = []
        endPts.reserveCapacity(contours.count)

        var flatPoints: [(Int, Int)] = []
        for ring in contours {
            flatPoints.append(contentsOf: ring)
            endPts.append(UInt16(flatPoints.count - 1))
        }

        appendInt16(&data, Int16(contours.count))
        appendInt16(&data, Int16(clamping: minX))
        appendInt16(&data, Int16(clamping: minY))
        appendInt16(&data, Int16(clamping: maxX))
        appendInt16(&data, Int16(clamping: maxY))

        for endPt in endPts {
            appendUInt16(&data, endPt)
        }
        appendUInt16(&data, 0) // instructionLength = 0

        // Flags: 0x01 = on-curve, 16-bit signed X and Y deltas
        for _ in flatPoints {
            data.append(0x01)
        }

        var prevX = 0
        for (x, _) in flatPoints {
            appendInt16(&data, Int16(clamping: x - prevX))
            prevX = x
        }

        var prevY = 0
        for (_, y) in flatPoints {
            appendInt16(&data, Int16(clamping: y - prevY))
            prevY = y
        }

        return CompiledGlyph(
            glyphData: data,
            advanceWidth: advance,
            xMin: minX,
            yMin: minY,
            xMax: maxX,
            yMax: maxY,
            contourCount: contours.count,
            pointCount: flatPoints.count
        )
    }

    private static func clockwiseDotContour(center: (Double, Double), radius: Double) -> [(Int, Int)]? {
        let steps = 12
        var raw: [(Double, Double)] = []
        raw.reserveCapacity(steps)
        for k in 0..<steps {
            // Negative angle step -> clockwise in Y-up TrueType coordinates
            let angle = -2.0 * Double.pi * Double(k) / Double(steps)
            raw.append((center.0 + radius * cos(angle), center.1 + radius * sin(angle)))
        }
        return finalizeClockwiseContour(raw)
    }

    private static func clockwiseCapsuleContour(
        from a: (Double, Double),
        to b: (Double, Double),
        radius: Double
    ) -> [(Int, Int)]? {
        let theta = atan2(b.1 - a.1, b.0 - a.0)
        let capSteps = 6
        var raw: [(Double, Double)] = []
        raw.reserveCapacity((capSteps + 1) * 2)

        // Semicircle around B from (theta + pi/2) sweeping clockwise down to (theta - pi/2)
        for k in 0...capSteps {
            let ang = theta + (Double.pi * 0.5) - Double.pi * (Double(k) / Double(capSteps))
            raw.append((b.0 + radius * cos(ang), b.1 + radius * sin(ang)))
        }
        // Semicircle around A from (theta - pi/2) sweeping clockwise to (theta - 3*pi/2)
        for k in 0...capSteps {
            let ang = theta - (Double.pi * 0.5) - Double.pi * (Double(k) / Double(capSteps))
            raw.append((a.0 + radius * cos(ang), a.1 + radius * sin(ang)))
        }
        return finalizeClockwiseContour(raw)
    }

    private static func finalizeClockwiseContour(_ raw: [(Double, Double)]) -> [(Int, Int)]? {
        var cleaned: [(Int, Int)] = []
        cleaned.reserveCapacity(raw.count)
        for (fx, fy) in raw {
            let pt = (Int(fx.rounded()), Int(fy.rounded()))
            if let last = cleaned.last, last == pt {
                continue
            }
            cleaned.append(pt)
        }
        if cleaned.count > 1, let first = cleaned.first, let last = cleaned.last, first == last {
            cleaned.removeLast()
        }
        guard cleaned.count >= 3 else { return nil }

        let area = signedArea(cleaned)
        if area > 0 {
            cleaned.reverse()
        } else if area == 0 {
            return nil
        }
        return cleaned
    }

    private static func signedArea(_ pts: [(Int, Int)]) -> Double {
        var area = 0.0
        let n = pts.count
        for i in 0..<n {
            let (x1, y1) = pts[i]
            let (x2, y2) = pts[(i + 1) % n]
            area += Double(x1 * y2 - x2 * y1)
        }
        return 0.5 * area
    }

    // MARK: - cmap format 4 parser

    private static func parseCmapAsciiUppercaseGids(_ cmap: Data) throws -> [String: Int] {
        guard cmap.count >= 4 else { throw LoreenTtfPatcherError.invalidBaseFont }
        let numSubtables = Int(readUInt16(cmap, at: 2))
        guard cmap.count >= 4 + numSubtables * 8 else { throw LoreenTtfPatcherError.invalidBaseFont }

        var format4Offset: Int?
        for i in 0..<numSubtables {
            let subOffset = Int(readUInt32(cmap, at: 4 + i * 8 + 4))
            guard subOffset + 14 <= cmap.count else { continue }
            if readUInt16(cmap, at: subOffset) == 4 {
                format4Offset = subOffset
                break
            }
        }

        guard let subOff = format4Offset else {
            throw LoreenTtfPatcherError.missingRequiredTable("cmap(format4)")
        }

        let segCountX2 = Int(readUInt16(cmap, at: subOff + 6))
        let segCount = segCountX2 / 2
        let endCodeStart = subOff + 14
        let startCodeStart = endCodeStart + segCount * 2 + 2
        let idDeltaStart = startCodeStart + segCount * 2
        let idRangeOffsetStart = idDeltaStart + segCount * 2
        guard idRangeOffsetStart + segCount * 2 <= cmap.count else {
            throw LoreenTtfPatcherError.invalidBaseFont
        }

        var map: [String: Int] = [:]
        for code in 0x41...0x5A {
            guard let scalar = UnicodeScalar(code) else { continue }
            let letter = String(scalar)
            for s in 0..<segCount {
                let endCode = Int(readUInt16(cmap, at: endCodeStart + s * 2))
                let startCode = Int(readUInt16(cmap, at: startCodeStart + s * 2))
                guard code >= startCode && code <= endCode else { continue }

                let idRangeOffset = Int(readUInt16(cmap, at: idRangeOffsetStart + s * 2))
                if idRangeOffset == 0 {
                    let idDelta = Int(readInt16(cmap, at: idDeltaStart + s * 2))
                    map[letter] = (code + idDelta) & 0xFFFF
                } else {
                    let rangeEntryOffset = idRangeOffsetStart + s * 2
                    let glyphIndexOffset = rangeEntryOffset + idRangeOffset + (code - startCode) * 2
                    if glyphIndexOffset + 2 <= cmap.count {
                        let gid = Int(readUInt16(cmap, at: glyphIndexOffset))
                        if gid != 0 {
                            map[letter] = gid
                        }
                    }
                }
                break
            }
        }
        return map
    }

    // MARK: - name table & SFNT assembly

    private static func buildNameTable(
        familyAndPostScriptName: String,
        versionNumber: Int
    ) throws -> Data {
        let entries: [(UInt16, String)] = [
            (0, "Copyright (c) 2026 Daily / Custom"),
            (1, familyAndPostScriptName),
            (2, "Regular"),
            (3, familyAndPostScriptName),
            (4, "\(familyAndPostScriptName) Regular"),
            (5, "Version 1.\(versionNumber)"),
            (6, familyAndPostScriptName)
        ]

        struct NameRecord {
            let platformID: UInt16
            let encodingID: UInt16
            let languageID: UInt16
            let nameID: UInt16
            let bytes: Data
        }

        var records: [NameRecord] = []
        records.reserveCapacity(entries.count * 2)

        for (nid, str) in entries {
            guard let macBytes = str.data(using: .macOSRoman) ?? str.data(using: .ascii) else {
                throw LoreenTtfPatcherError.encodingFailed
            }
            records.append(NameRecord(platformID: 1, encodingID: 0, languageID: 0, nameID: nid, bytes: macBytes))
        }
        for (nid, str) in entries {
            guard let winBytes = str.data(using: .utf16BigEndian) else {
                throw LoreenTtfPatcherError.encodingFailed
            }
            records.append(NameRecord(platformID: 3, encodingID: 1, languageID: 0x0409, nameID: nid, bytes: winBytes))
        }

        let headerAndRecordsLen = 6 + records.count * 12
        var header = Data()
        appendUInt16(&header, 0) // format 0
        appendUInt16(&header, UInt16(records.count))
        appendUInt16(&header, UInt16(headerAndRecordsLen))

        var stringStorage = Data()
        for rec in records {
            appendUInt16(&header, rec.platformID)
            appendUInt16(&header, rec.encodingID)
            appendUInt16(&header, rec.languageID)
            appendUInt16(&header, rec.nameID)
            appendUInt16(&header, UInt16(rec.bytes.count))
            appendUInt16(&header, UInt16(stringStorage.count))
            stringStorage.append(rec.bytes)
        }

        header.append(stringStorage)
        return header
    }

    private static func assembleSfnt(tables: [String: Data]) -> Data {
        let sortedTags = tables.keys.sorted()
        let numTables = sortedTags.count
        var entrySelector = 0
        var pow2 = 1
        while (pow2 * 2) <= numTables {
            pow2 *= 2
            entrySelector += 1
        }
        let searchRange = pow2 * 16
        let rangeShift = numTables * 16 - searchRange

        var sfnt = Data()
        appendUInt32(&sfnt, 0x00010000)
        appendUInt16(&sfnt, UInt16(numTables))
        appendUInt16(&sfnt, UInt16(searchRange))
        appendUInt16(&sfnt, UInt16(entrySelector))
        appendUInt16(&sfnt, UInt16(rangeShift))

        var currentOffset = 12 + numTables * 16
        var paddedTables: [(tag: String, data: Data, unpaddedLength: Int, offset: Int, checksum: UInt32)] = []
        paddedTables.reserveCapacity(numTables)

        var headOffset = 0
        for tag in sortedTags {
            let raw = tables[tag]!
            var padded = raw
            while padded.count % 4 != 0 {
                padded.append(0)
            }
            let csum = computeTableChecksum(padded)
            if tag == "head" {
                headOffset = currentOffset
            }
            paddedTables.append((tag: tag, data: padded, unpaddedLength: raw.count, offset: currentOffset, checksum: csum))
            currentOffset += padded.count
        }

        for entry in paddedTables {
            sfnt.append(entry.tag.data(using: .ascii)!)
            appendUInt32(&sfnt, entry.checksum)
            appendUInt32(&sfnt, UInt32(entry.offset))
            appendUInt32(&sfnt, UInt32(entry.unpaddedLength))
        }

        for entry in paddedTables {
            sfnt.append(entry.data)
        }

        let totalChecksum = computeTableChecksum(sfnt)
        let adjustment: UInt32 = 0xB1B0AFBA &- totalChecksum
        writeUInt32(&sfnt, at: headOffset + 8, adjustment)
        return sfnt
    }

    private static func computeTableChecksum(_ data: Data) -> UInt32 {
        var sum: UInt32 = 0
        let count = data.count / 4
        for i in 0..<count {
            sum = sum &+ readUInt32(data, at: i * 4)
        }
        return sum
    }

    // MARK: - Big-Endian Binary Helpers

    private static func readUInt16(_ data: Data, at offset: Int) -> UInt16 {
        (UInt16(data[offset]) << 8) | UInt16(data[offset + 1])
    }

    private static func readInt16(_ data: Data, at offset: Int) -> Int16 {
        Int16(bitPattern: readUInt16(data, at: offset))
    }

    private static func readUInt32(_ data: Data, at offset: Int) -> UInt32 {
        (UInt32(data[offset]) << 24)
            | (UInt32(data[offset + 1]) << 16)
            | (UInt32(data[offset + 2]) << 8)
            | UInt32(data[offset + 3])
    }

    private static func writeUInt16(_ data: inout Data, at offset: Int, _ value: UInt16) {
        data[offset] = UInt8((value >> 8) & 0xFF)
        data[offset + 1] = UInt8(value & 0xFF)
    }

    private static func writeInt16(_ data: inout Data, at offset: Int, _ value: Int16) {
        writeUInt16(&data, at: offset, UInt16(bitPattern: value))
    }

    private static func writeUInt32(_ data: inout Data, at offset: Int, _ value: UInt32) {
        data[offset] = UInt8((value >> 24) & 0xFF)
        data[offset + 1] = UInt8((value >> 16) & 0xFF)
        data[offset + 2] = UInt8((value >> 8) & 0xFF)
        data[offset + 3] = UInt8(value & 0xFF)
    }

    private static func appendUInt16(_ data: inout Data, _ value: UInt16) {
        data.append(UInt8((value >> 8) & 0xFF))
        data.append(UInt8(value & 0xFF))
    }

    private static func appendInt16(_ data: inout Data, _ value: Int16) {
        appendUInt16(&data, UInt16(bitPattern: value))
    }

    private static func appendUInt32(_ data: inout Data, _ value: UInt32) {
        data.append(UInt8((value >> 24) & 0xFF))
        data.append(UInt8((value >> 16) & 0xFF))
        data.append(UInt8((value >> 8) & 0xFF))
        data.append(UInt8(value & 0xFF))
    }
}
