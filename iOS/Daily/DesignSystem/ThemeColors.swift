import SwiftUI
import DailyCore

public extension Color {
    init(hex: String) {
        let hex = hex.trimmingCharacters(in: CharacterSet.alphanumerics.inverted)
        var int: UInt64 = 0
        Scanner(string: hex).scanHexInt64(&int)
        let a, r, g, b: UInt64
        switch hex.count {
        case 3: // RGB (12-bit)
            (a, r, g, b) = (255, (int >> 8) * 17, (int >> 4 & 0xF) * 17, (int & 0xF) * 17)
        case 6: // RGB (24-bit)
            (a, r, g, b) = (255, int >> 16, int >> 8 & 0xFF, int & 0xFF)
        case 8: // ARGB (32-bit)
            (a, r, g, b) = (int >> 24, int >> 16 & 0xFF, int >> 8 & 0xFF, int & 0xFF)
        default:
            (a, r, g, b) = (255, 0, 0, 0)
        }
        self.init(
            .sRGB,
            red: Double(r) / 255,
            green: Double(g) / 255,
            blue: Double(b) / 255,
            opacity: Double(a) / 255
        )
    }
}

public struct ThemeColors {
    public static var isLcars: Bool { ActiveUISkinCache.current.isLcars }
    public static var lcarsPalette: LCARSPalette { LCARSPalette.forSkin(ActiveUISkinCache.current) }
    
    // Background stops (Liquid Glass navy gradient OR LCARS pure OLED black)
    public static var bgStop0: Color { isLcars ? Color.black : Color(hex: "030609") }
    public static var bgStop1: Color { isLcars ? Color.black : Color(hex: "050F1A") }
    public static var bgStop2: Color { isLcars ? Color.black : Color(hex: "0D1A35") }
    public static var bgStop3: Color { isLcars ? Color.black : Color(hex: "132B4A") }
    
    // Semantic deep-hub panel surfaces (Liquid Glass navy preserved byte-for-byte when !isLcars)
    public static var panelSurface: Color { isLcars ? lcarsPalette.surface : Color(hex: "090F1E") }
    public static var panelElevated: Color { isLcars ? lcarsPalette.surfaceElevated : Color(hex: "0D182E") }
    public static var panelCanvas: Color { isLcars ? Color.black : Color(hex: "060B16") }
    
    // Light theme background
    public static let lightBgColor = Color(hex: "D4C9B0")
    
    // Accent Glow & Highlights (byte-for-byte Liquid Glass preserved when !isLcars)
    public static var accentCyan: Color { isLcars ? lcarsPalette.primary : Color(hex: "00E5FF") }
    public static var accentBlue: Color { isLcars ? lcarsPalette.quaternary : Color(hex: "4A9EFF") }
    public static var accentPink: Color { isLcars ? lcarsPalette.alert : Color(hex: "FF2D55") }
    public static var accentPurple: Color { isLcars ? lcarsPalette.tertiary : Color(hex: "AF52DE") }
    public static var accentGreen: Color { isLcars ? lcarsPalette.success : Color(hex: "00E676") }
    public static var accentOrange: Color { isLcars ? lcarsPalette.secondary : Color(hex: "FF9500") }
    public static var glowPurple: Color { isLcars ? lcarsPalette.tertiary : Color(hex: "8A2BE2") }
    
    // Status colors
    public static var error: Color { isLcars ? lcarsPalette.alert : Color(hex: "FF6B6B") }
    public static var warning: Color { isLcars ? lcarsPalette.secondary : Color(hex: "FFD166") }
    public static var success: Color { isLcars ? lcarsPalette.success : Color(hex: "00E676") }
    
    // Foreground
    public static var fgPrimaryDark: Color { isLcars ? lcarsPalette.textBright : Color.white }
    public static var fgMutedDark: Color { isLcars ? lcarsPalette.textMuted : Color.white.opacity(0.7) }
    public static var textSecondary: Color { isLcars ? lcarsPalette.textMuted : Color.white.opacity(0.7) }
    public static var textMuted: Color { isLcars ? lcarsPalette.textMuted.opacity(0.68) : Color.white.opacity(0.45) }
    public static let fgPrimaryLight = Color(hex: "1A1A1A")
    public static let fgMutedLight = Color(hex: "1A1A1A").opacity(0.65)
    
    // Glass / LCARS styling
    public static var glassDarkBorder: LinearGradient {
        if isLcars {
            let p = lcarsPalette
            return LinearGradient(
                colors: [p.primary.opacity(0.45), p.tertiary.opacity(0.28)],
                startPoint: .topLeading,
                endPoint: .bottomTrailing
            )
        }
        return LinearGradient(
            colors: [
                Color.white.opacity(0.35),
                Color.white.opacity(0.10),
                Color.clear,
                Color.white.opacity(0.18)
            ],
            startPoint: .topLeading,
            endPoint: .bottomTrailing
        )
    }
    
    public static let glassLightBorder = LinearGradient(
        colors: [
            Color.black.opacity(0.18),
            Color.black.opacity(0.06),
            Color.clear,
            Color.black.opacity(0.12)
        ],
        startPoint: .topLeading,
        endPoint: .bottomTrailing
    )
}
