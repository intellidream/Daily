import XCTest
@testable import DailyCore
#if canImport(SwiftUI)
import SwiftUI
#endif

final class LCARSEngineTests: XCTestCase {
    func testAppSettingsBackwardCompatibilityAndRoundTrip() throws {
        // Legacy JSON missing uiSkin and lcarsSoundEffectsEnabled
        let legacyJSON = #"{"theme":"dark","glassIntensity":"high","hapticsEnabled":true}"#
        let decoded = try JSONDecoder().decode(AppSettings.self, from: Data(legacyJSON.utf8))
        XCTAssertEqual(decoded.uiSkin, .liquidGlass)
        XCTAssertFalse(decoded.lcarsSoundEffectsEnabled)
        XCTAssertTrue(decoded.lcarsCommandDeckEnabled)
        XCTAssertFalse(decoded.lcarsDockedRailEnabled)
        XCTAssertEqual(decoded.glassIntensity, .high)
        
        // Round-trip for both LCARS presets
        for preset in AppUISkin.allCases {
            var s = AppSettings()
            s.uiSkin = preset
            s.lcarsSoundEffectsEnabled = preset.isLcars
            s.lcarsSoundVolume = 0.65
            s.lcarsSoundNavEnabled = false
            s.lcarsPanelCodesEnabled = false
            s.lcarsCommandDeckEnabled = false
            s.lcarsDockedRailEnabled = preset.isLcars
            let encoded = try JSONEncoder().encode(s)
            let roundTripped = try JSONDecoder().decode(AppSettings.self, from: encoded)
            XCTAssertEqual(roundTripped.uiSkin, preset)
            XCTAssertEqual(roundTripped.lcarsSoundEffectsEnabled, preset.isLcars)
            XCTAssertEqual(roundTripped.lcarsSoundVolume, 0.65, accuracy: 0.001)
            XCTAssertFalse(roundTripped.lcarsSoundNavEnabled)
            XCTAssertFalse(roundTripped.lcarsPanelCodesEnabled)
            XCTAssertFalse(roundTripped.lcarsCommandDeckEnabled)
            XCTAssertEqual(roundTripped.lcarsDockedRailEnabled, preset.isLcars)
        }
    }
    
    func testLCARSPalettesAreDistinctAndPureOLEDBlack() {
        let classic = LCARSPalette.forSkin(.lcarsClassic)
        let picard = LCARSPalette.forSkin(.lcarsPicard)
        
        XCTAssertEqual(classic.canvasHex, "000000")
        XCTAssertEqual(picard.canvasHex, "000000")
        XCTAssertNotEqual(classic.primaryHex, picard.primaryHex)
        XCTAssertEqual(classic.presetName, "TNG")
        XCTAssertEqual(picard.presetName, "PICARD")
        XCTAssertEqual(classic.pillHex(forIndex: 0), classic.primaryHex)
        XCTAssertEqual(classic.pillHex(forIndex: 5), classic.primaryHex)
    }
    
    func testLCARSSoundEngineSynthesizesValidWavData() {
        XCTAssertEqual(LCARSSoundEngine.SoundEffect.allCases.count, 7)
        for timbre in LCARSSoundEngine.TimbreProfile.allCases {
            for effect in LCARSSoundEngine.SoundEffect.allCases {
                let wav = LCARSSoundEngine.synthesizeWavData(for: effect, timbre: timbre)
                XCTAssertGreaterThan(wav.count, 44 + 100, "Expected non-empty PCM samples for \(effect)/\(timbre)")
                let riff = String(decoding: wav[0..<4], as: UTF8.self)
                let wave = String(decoding: wav[8..<12], as: UTF8.self)
                let dataTag = String(decoding: wav[36..<40], as: UTF8.self)
                XCTAssertEqual(riff, "RIFF")
                XCTAssertEqual(wave, "WAVE")
                XCTAssertEqual(dataTag, "data")
            }
        }
        let classicTap = LCARSSoundEngine.synthesizeWavData(for: .tap, timbre: .classic)
        let picardTap = LCARSSoundEngine.synthesizeWavData(for: .tap, timbre: .picard)
        XCTAssertNotEqual(classicTap, picardTap, "Classic TNG and Modern Picard timbres must differ")
    }
    
    func testLCARSStardateDeterministicFormat() {
        var comps = DateComponents()
        comps.year = 2026
        comps.month = 12
        comps.day = 19
        comps.hour = 12
        comps.minute = 0
        let cal = Calendar(identifier: .gregorian)
        let date = cal.date(from: comps)!
        let sd = LCARSStardate.string(for: date, calendar: cal)
        XCTAssertTrue(sd.hasPrefix("SD "), "Stardate should start with 'SD ', got \(sd)")
        XCTAssertEqual(sd, LCARSStardate.string(for: date, calendar: cal))
    }
    
    func testLCARSFontRegistryRegistersAntonioFont() {
        let url = LCARSFontRegistry.resolveFontURL()
        XCTAssertNotNil(url, "Antonio-Regular.ttf must be resolvable from DailyCore Bundle.module")
        let registered = LCARSFontRegistry.registerIfNeeded()
        XCTAssertTrue(registered, "CTFontManager must register Antonio font successfully")
        #if canImport(SwiftUI)
        XCTAssertNotNil(LCARSFontRegistry.postScriptName(for: .regular))
        XCTAssertNotNil(LCARSFontRegistry.postScriptName(for: .bold))
        XCTAssertEqual(LCARSFontRegistry.postScriptName(for: .bold), "Antonio-Bold")
        #endif
    }
    
    func testActiveUISkinCacheRoundTrip() {
        let original = ActiveUISkinCache.current
        defer { ActiveUISkinCache.current = original }
        ActiveUISkinCache.current = .lcarsPicard
        XCTAssertEqual(ActiveUISkinCache.current, .lcarsPicard)
        ActiveUISkinCache.current = .lcarsClassic
        XCTAssertEqual(ActiveUISkinCache.current, .lcarsClassic)
        ActiveUISkinCache.current = .liquidGlass
        XCTAssertEqual(ActiveUISkinCache.current, .liquidGlass)
    }
}
