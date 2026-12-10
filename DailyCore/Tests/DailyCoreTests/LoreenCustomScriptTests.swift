import XCTest
import CoreText
@testable import DailyCore

final class LoreenCustomScriptTests: XCTestCase {
    func testStrokeSmootherCompactsAndPreservesDots() {
        let dotStroke = [LoreenPoint(x: 0.5, y: 0.5)]
        let denseLine = (0...100).map { i in
            let t = Double(i) / 100.0
            return LoreenPoint(x: 0.2 + 0.6 * t, y: 0.2 + 0.6 * t + (i % 2 == 0 ? 0.001 : -0.001))
        }
        let cleaned = LoreenStrokeSmoother.clean(strokes: [[], dotStroke, denseLine])
        XCTAssertEqual(cleaned.count, 2)
        XCTAssertEqual(cleaned[0].count, 1)
        XCTAssertGreaterThanOrEqual(cleaned[1].count, 2)
        XCTAssertLessThanOrEqual(cleaned[1].count, 40)
    }

    func testCompactOverridesRoundTrip() {
        var config = LoreenCustomScriptConfig(
            isActive: true,
            scriptName: "Cipher Alpha",
            version: 3,
            strokeWidth: LoreenStrokeWeight.bold.rawValue,
            overrides: [
                "A": [[LoreenPoint(x: 0.2, y: 0.8), LoreenPoint(x: 0.5, y: 0.2), LoreenPoint(x: 0.8, y: 0.8)]],
                "Z": [[LoreenPoint(x: 0.5, y: 0.5)]]
            ]
        )

        let compact = config.compactOverridesPayload()
        XCTAssertEqual(compact["A"]?.first?.first, [200, 800])
        XCTAssertEqual(compact["Z"]?.first?.first, [500, 500])

        let expanded = LoreenCustomScriptConfig.expandCompactOverrides(compact)
        XCTAssertEqual(expanded["A"]?.first?.count, 3)
        XCTAssertEqual(expanded["A"]?.first?[1].x ?? 0, 0.5, accuracy: 0.001)
        XCTAssertEqual(expanded["Z"]?.first?.first?.y ?? 0, 0.5, accuracy: 0.001)
        config.overrides = expanded
        XCTAssertTrue(config.hasCustomGlyphs)
    }

    func testTtfPatcherProducesValidCoreTextFontWithDiacriticsAndUntouchedGlyphs() throws {
        guard let baseURL = LoreenFontRegistry.resolveFontURL() else {
            XCTFail("Bundled Loreen-Regular.ttf not found")
            return
        }
        let baseData = try Data(contentsOf: baseURL)

        let triangleA: [[LoreenPoint]] = [[
            LoreenPoint(x: 0.2, y: 0.82),
            LoreenPoint(x: 0.5, y: 0.18),
            LoreenPoint(x: 0.8, y: 0.82),
            LoreenPoint(x: 0.2, y: 0.82)
        ]]
        let crossH: [[LoreenPoint]] = [
            [LoreenPoint(x: 0.25, y: 0.2), LoreenPoint(x: 0.25, y: 0.8)],
            [LoreenPoint(x: 0.75, y: 0.2), LoreenPoint(x: 0.75, y: 0.8)],
            [LoreenPoint(x: 0.25, y: 0.5), LoreenPoint(x: 0.75, y: 0.5)]
        ]
        let dotSquareZ: [[LoreenPoint]] = [
            [LoreenPoint(x: 0.22, y: 0.22), LoreenPoint(x: 0.78, y: 0.22), LoreenPoint(x: 0.78, y: 0.78), LoreenPoint(x: 0.22, y: 0.78), LoreenPoint(x: 0.22, y: 0.22)],
            [LoreenPoint(x: 0.5, y: 0.5)]
        ]

        let customName = "LoreenCustom-TestV7"
        let compiled = try LoreenTtfPatcher.buildCustomFont(
            baseFontData: baseData,
            overrides: ["A": triangleA, "H": crossH, "Z": dotSquareZ],
            halfStroke: 33.0,
            familyAndPostScriptName: customName,
            versionNumber: 7
        )
        XCTAssertGreaterThan(compiled.count, 10_000)

        let tmpURL = FileManager.default.temporaryDirectory
            .appendingPathComponent("\(customName)-\(UUID().uuidString).ttf")
        try compiled.write(to: tmpURL)
        defer {
            CTFontManagerUnregisterFontsForURL(tmpURL as CFURL, .process, nil)
            try? FileManager.default.removeItem(at: tmpURL)
        }

        var errorRef: Unmanaged<CFError>?
        let registered = CTFontManagerRegisterFontsForURL(tmpURL as CFURL, .process, &errorRef)
        XCTAssertTrue(registered, "CoreText failed to register patched font: \(String(describing: errorRef?.takeRetainedValue()))")

        let ctFont = CTFontCreateWithName(customName as CFString, 24.0, nil)
        XCTAssertEqual(CTFontCopyPostScriptName(ctFont) as String, customName)

        // Check uppercase, lowercase, Romanian diacritics mapped to A, patched H/Z, and untouched B/0
        let sampleChars: [UniChar] = Array("AaĂăÂâHZB0".utf16)
        var glyphs = [CGGlyph](repeating: 0, count: sampleChars.count)
        let mapped = CTFontGetGlyphsForCharacters(ctFont, sampleChars, &glyphs, sampleChars.count)
        XCTAssertTrue(mapped, "All sample characters including diacritics must map to glyphs")

        for (index, gid) in glyphs.enumerated() {
            XCTAssertNotEqual(gid, 0, "Glyph index at \(index) should not be .notdef")
            let path = CTFontCreatePathForGlyph(ctFont, gid, nil)
            XCTAssertNotNil(path, "Expected non-nil outline path for glyph at index \(index)")
            if let path {
                XCTAssertFalse(path.boundingBox.isEmpty, "Expected non-empty bbox for glyph at index \(index)")
            }
        }
    }

    func testStrokeRecognizerUsesCustomOverridesAndResetsCleanly() {
        defer { LoreenStrokeRecognizer.setCustomOverrides([:]) }

        let crossPlus: [[LoreenPoint]] = [
            [LoreenPoint(x: 0.5, y: 0.2), LoreenPoint(x: 0.5, y: 0.8)],
            [LoreenPoint(x: 0.2, y: 0.5), LoreenPoint(x: 0.8, y: 0.5)]
        ]
        LoreenStrokeRecognizer.setCustomOverrides(["A": crossPlus])
        XCTAssertTrue(LoreenStrokeRecognizer.matches(strokes: crossPlus, expected: "A"))

        // Clear overrides -> official circle 'A' must work again cleanly
        LoreenStrokeRecognizer.setCustomOverrides([:])
        let officialCircleA = LoreenGlyphCatalog.definition(for: "A")!.strokes
        XCTAssertTrue(LoreenStrokeRecognizer.matches(strokes: officialCircleA, expected: "A"))
    }
}
