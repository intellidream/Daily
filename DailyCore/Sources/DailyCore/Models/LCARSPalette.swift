import Foundation
#if canImport(SwiftUI)
import SwiftUI
#endif

/// Semantic color palette tokens for the unified LCARS UI engine.
/// Supports both Classic TNG and Modern Picard presets on true OLED `#000000`.
public struct LCARSPalette: Equatable, Sendable {
    public let presetName: String
    public let canvasHex: String
    public let surfaceHex: String
    public let surfaceElevatedHex: String
    public let primaryHex: String
    public let secondaryHex: String
    public let tertiaryHex: String
    public let quaternaryHex: String
    public let accentInfoHex: String
    public let alertHex: String
    public let successHex: String
    public let textPrimaryHex: String
    public let textBrightHex: String
    public let textMutedHex: String
    public let textOnPillHex: String
    
    public init(
        presetName: String,
        canvasHex: String,
        surfaceHex: String,
        surfaceElevatedHex: String,
        primaryHex: String,
        secondaryHex: String,
        tertiaryHex: String,
        quaternaryHex: String,
        accentInfoHex: String,
        alertHex: String,
        successHex: String,
        textPrimaryHex: String,
        textBrightHex: String,
        textMutedHex: String,
        textOnPillHex: String
    ) {
        self.presetName = presetName
        self.canvasHex = canvasHex
        self.surfaceHex = surfaceHex
        self.surfaceElevatedHex = surfaceElevatedHex
        self.primaryHex = primaryHex
        self.secondaryHex = secondaryHex
        self.tertiaryHex = tertiaryHex
        self.quaternaryHex = quaternaryHex
        self.accentInfoHex = accentInfoHex
        self.alertHex = alertHex
        self.successHex = successHex
        self.textPrimaryHex = textPrimaryHex
        self.textBrightHex = textBrightHex
        self.textMutedHex = textMutedHex
        self.textOnPillHex = textOnPillHex
    }
    
    /// Classic Star Trek: The Next Generation LCARS palette (warm amber, peach, lavender, periwinkle).
    public static let classic = LCARSPalette(
        presetName: "TNG",
        canvasHex: "000000",
        surfaceHex: "08080B",
        surfaceElevatedHex: "121118",
        primaryHex: "FF9900",
        secondaryHex: "FFCC99",
        tertiaryHex: "CC99CC",
        quaternaryHex: "9999FF",
        accentInfoHex: "99CCFF",
        alertHex: "CC4444",
        successHex: "66CC99",
        textPrimaryHex: "FFCC99",
        textBrightHex: "FFFFFF",
        textMutedHex: "CC99CC",
        textOnPillHex: "000000"
    )
    
    /// Modern Star Trek: Picard / SNW LCARS palette (high-contrast cyan, gold, cobalt, tactical slate).
    public static let picard = LCARSPalette(
        presetName: "PICARD",
        canvasHex: "000000",
        surfaceHex: "060A11",
        surfaceElevatedHex: "0E1522",
        primaryHex: "55CCFF",
        secondaryHex: "F5A623",
        tertiaryHex: "4F8BFF",
        quaternaryHex: "7CA6D8",
        accentInfoHex: "88E0FF",
        alertHex: "FF3B30",
        successHex: "34D399",
        textPrimaryHex: "E6F2FF",
        textBrightHex: "FFFFFF",
        textMutedHex: "8AB4D8",
        textOnPillHex: "000000"
    )
    
    public static func forSkin(_ skin: AppUISkin) -> LCARSPalette {
        switch skin {
        case .lcarsPicard: return .picard
        case .lcarsClassic, .liquidGlass: return .classic
        }
    }
    
    /// Compact 3-color preview strip used by the Appearance skin picker.
    public var swatchHexes: [String] {
        [primaryHex, secondaryHex, tertiaryHex]
    }
    
    /// Ordered hex cycle for segmented LCARS pill bars and navigation rails.
    public var pillCycleHexes: [String] {
        [primaryHex, secondaryHex, tertiaryHex, quaternaryHex, accentInfoHex]
    }
    
    public func pillHex(forIndex index: Int) -> String {
        let cycle = pillCycleHexes
        let safeIndex = ((index % cycle.count) + cycle.count) % cycle.count
        return cycle[safeIndex]
    }
    
    #if canImport(SwiftUI)
    public var canvas: Color { Self.color(fromHex: canvasHex) }
    public var surface: Color { Self.color(fromHex: surfaceHex) }
    public var surfaceElevated: Color { Self.color(fromHex: surfaceElevatedHex) }
    public var primary: Color { Self.color(fromHex: primaryHex) }
    public var secondary: Color { Self.color(fromHex: secondaryHex) }
    public var tertiary: Color { Self.color(fromHex: tertiaryHex) }
    public var quaternary: Color { Self.color(fromHex: quaternaryHex) }
    public var accentInfo: Color { Self.color(fromHex: accentInfoHex) }
    public var alert: Color { Self.color(fromHex: alertHex) }
    public var success: Color { Self.color(fromHex: successHex) }
    public var textPrimary: Color { Self.color(fromHex: textPrimaryHex) }
    public var textBright: Color { Self.color(fromHex: textBrightHex) }
    public var textMuted: Color { Self.color(fromHex: textMutedHex) }
    public var textOnPill: Color { Self.color(fromHex: textOnPillHex) }
    public var borderSubtle: Color { primary.opacity(0.28) }
    
    public func pillColor(forIndex index: Int) -> Color {
        Self.color(fromHex: pillHex(forIndex: index))
    }
    
    public static func color(fromHex hex: String) -> Color {
        let clean = hex.trimmingCharacters(in: CharacterSet.alphanumerics.inverted)
        var int: UInt64 = 0
        Scanner(string: clean).scanHexInt64(&int)
        let a, r, g, b: UInt64
        switch clean.count {
        case 3:
            (a, r, g, b) = (255, (int >> 8) * 17, (int >> 4 & 0xF) * 17, (int & 0xF) * 17)
        case 6:
            (a, r, g, b) = (255, int >> 16, int >> 8 & 0xFF, int & 0xFF)
        case 8:
            (a, r, g, b) = (int >> 24, int >> 16 & 0xFF, int >> 8 & 0xFF, int & 0xFF)
        default:
            (a, r, g, b) = (255, 0, 0, 0)
        }
        return Color(
            .sRGB,
            red: Double(r) / 255.0,
            green: Double(g) / 255.0,
            blue: Double(b) / 255.0,
            opacity: Double(a) / 255.0
        )
    }
    #endif
}

/// Deterministic Starfleet stardate formatter for LCARS telemetry headers.
public enum LCARSStardate {
    public static func value(for date: Date = Date(), calendar: Calendar = Calendar(identifier: .gregorian)) -> Double {
        let year = calendar.component(.year, from: date)
        let dayOfYear = calendar.ordinality(of: .day, in: .year, for: date) ?? 1
        let daysInYear = calendar.range(of: .day, in: .year, for: date)?.count ?? 365
        let hour = calendar.component(.hour, from: date)
        let minute = calendar.component(.minute, from: date)
        let fraction = (Double(dayOfYear - 1) + (Double(hour) + Double(minute) / 60.0) / 24.0) / Double(daysInYear)
        return 41000.0 + Double(year - 1987) * 1000.0 + fraction * 1000.0
    }
    
    public static func string(for date: Date = Date(), calendar: Calendar = Calendar(identifier: .gregorian)) -> String {
        String(format: "SD %.1f", value(for: date, calendar: calendar))
    }
}
