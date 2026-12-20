import SwiftUI
import WidgetKit
import DailyCore

// MARK: - Color Hex Extension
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

// MARK: - Standard Widget Design System Colors
public struct WidgetColors {
    public static let accentCyan = Color(hex: "#00E5FF")
    public static let accentBlue = Color(hex: "#3B82F6")
    public static let accentGreen = Color(hex: "#00E676")
    public static let accentMint = Color(hex: "#00FFB2")
    public static let accentPink = Color(hex: "#FF2D55")
    public static let accentRed = Color(hex: "#EF4444")
    public static let accentAmber = Color(hex: "#FFB800")
    public static let accentOrange = Color(hex: "#F97316")
    public static let accentPurple = Color(hex: "#A855F7")
    public static let coffeeYellow = Color(hex: "#F59E0B")
    public static let teaLime = Color(hex: "#84CC16")
    public static let fgMuted = Color.white.opacity(0.6)
    
    public static let bgGradient = LinearGradient(
        colors: [Color(hex: "#040810"), Color(hex: "#0A1424")],
        startPoint: .topLeading,
        endPoint: .bottomTrailing
    )
}

// MARK: - Anatomical Vector Lungs Shape & Bronchi
public struct WidgetVectorLungsShape: Shape {
    public init() {}
    
    public func path(in rect: CGRect) -> Path {
        var path = Path()
        let w = rect.width
        let h = rect.height
        
        // Trachea / Airway
        path.move(to: CGPoint(x: w * 0.48, y: h * 0.05))
        path.addLine(to: CGPoint(x: w * 0.52, y: h * 0.05))
        path.addLine(to: CGPoint(x: w * 0.52, y: h * 0.28))
        path.addLine(to: CGPoint(x: w * 0.48, y: h * 0.28))
        path.closeSubpath()
        
        // Left Lung lobe
        path.move(to: CGPoint(x: w * 0.46, y: h * 0.29))
        path.addCurve(
            to: CGPoint(x: w * 0.12, y: h * 0.52),
            control1: CGPoint(x: w * 0.30, y: h * 0.26),
            control2: CGPoint(x: w * 0.12, y: h * 0.38)
        )
        path.addCurve(
            to: CGPoint(x: w * 0.38, y: h * 0.90),
            control1: CGPoint(x: w * 0.12, y: h * 0.72),
            control2: CGPoint(x: w * 0.22, y: h * 0.88)
        )
        path.addCurve(
            to: CGPoint(x: w * 0.46, y: h * 0.38),
            control1: CGPoint(x: w * 0.42, y: h * 0.80),
            control2: CGPoint(x: w * 0.44, y: h * 0.52)
        )
        path.closeSubpath()
        
        // Right Lung lobe
        path.move(to: CGPoint(x: w * 0.54, y: h * 0.29))
        path.addCurve(
            to: CGPoint(x: w * 0.88, y: h * 0.52),
            control1: CGPoint(x: w * 0.70, y: h * 0.26),
            control2: CGPoint(x: w * 0.88, y: h * 0.38)
        )
        path.addCurve(
            to: CGPoint(x: w * 0.62, y: h * 0.90),
            control1: CGPoint(x: w * 0.88, y: h * 0.72),
            control2: CGPoint(x: w * 0.78, y: h * 0.88)
        )
        path.addCurve(
            to: CGPoint(x: w * 0.54, y: h * 0.38),
            control1: CGPoint(x: w * 0.58, y: h * 0.80),
            control2: CGPoint(x: w * 0.56, y: h * 0.52)
        )
        path.closeSubpath()
        
        return path
    }
}

public struct WidgetVectorLungsBronchiShape: Shape {
    public init() {}
    
    public func path(in rect: CGRect) -> Path {
        var path = Path()
        let w = rect.width
        let h = rect.height
        
        path.move(to: CGPoint(x: w * 0.50, y: h * 0.10))
        path.addLine(to: CGPoint(x: w * 0.50, y: h * 0.28))
        
        // Left main bronchus & branches
        path.move(to: CGPoint(x: w * 0.50, y: h * 0.28))
        path.addQuadCurve(to: CGPoint(x: w * 0.33, y: h * 0.46), control: CGPoint(x: w * 0.42, y: h * 0.34))
        path.addQuadCurve(to: CGPoint(x: w * 0.27, y: h * 0.66), control: CGPoint(x: w * 0.30, y: h * 0.56))
        
        path.move(to: CGPoint(x: w * 0.33, y: h * 0.46))
        path.addQuadCurve(to: CGPoint(x: w * 0.38, y: h * 0.62), control: CGPoint(x: w * 0.37, y: h * 0.53))
        
        // Right main bronchus & branches
        path.move(to: CGPoint(x: w * 0.50, y: h * 0.28))
        path.addQuadCurve(to: CGPoint(x: w * 0.67, y: h * 0.46), control: CGPoint(x: w * 0.58, y: h * 0.34))
        path.addQuadCurve(to: CGPoint(x: w * 0.73, y: h * 0.66), control: CGPoint(x: w * 0.70, y: h * 0.56))
        
        path.move(to: CGPoint(x: w * 0.67, y: h * 0.46))
        path.addQuadCurve(to: CGPoint(x: w * 0.62, y: h * 0.62), control: CGPoint(x: w * 0.63, y: h * 0.53))
        
        return path
    }
}

// MARK: - Dynamic Lung Health & Ring Colors
public func widgetLungHealthColor(countToday: Int, baseline: Int) -> Color {
    let base = max(baseline, 1)
    let ratio = Double(countToday) / Double(base)
    if countToday == 0 {
        return Color(red: 255.0 / 255.0, green: 107.0 / 255.0, blue: 139.0 / 255.0) // Healthy pink
    } else if ratio <= 0.35 {
        let t = ratio / 0.35
        return Color(
            red: (255.0 - t * (255.0 - 215.0)) / 255.0,
            green: (107.0 + t * (125.0 - 107.0)) / 255.0,
            blue: (139.0 + t * (145.0 - 139.0)) / 255.0
        )
    } else if ratio <= 0.75 {
        let t = (ratio - 0.35) / 0.40
        return Color(
            red: (215.0 - t * (215.0 - 120.0)) / 255.0,
            green: (125.0 - t * (125.0 - 113.0)) / 255.0,
            blue: (145.0 - t * (145.0 - 108.0)) / 255.0
        )
    } else if ratio <= 1.0 {
        let t = (ratio - 0.75) / 0.25
        return Color(
            red: (120.0 - t * (120.0 - 75.0)) / 255.0,
            green: (113.0 - t * (113.0 - 85.0)) / 255.0,
            blue: (108.0 - t * (108.0 - 99.0)) / 255.0
        )
    } else {
        let t = min((ratio - 1.0) / 0.5, 1.0)
        return Color(
            red: (75.0 - t * (75.0 - 39.0)) / 255.0,
            green: (85.0 - t * (85.0 - 39.0)) / 255.0,
            blue: (99.0 - t * (99.0 - 42.0)) / 255.0
        )
    }
}

public func widgetSmokeRingColor(countToday: Int, baseline: Int) -> Color {
    let base = max(baseline, 1)
    let ratio = Double(countToday) / Double(base)
    if countToday == 0 {
        return WidgetColors.accentGreen
    } else if ratio < 0.4 {
        return WidgetColors.accentGreen
    } else if ratio < 0.75 {
        return WidgetColors.accentAmber
    } else if ratio <= 1.0 {
        return WidgetColors.accentOrange
    } else {
        return WidgetColors.accentRed
    }
}

// MARK: - Compact Formatting Helpers
public func widgetFormatCompactTimeAgo(_ date: Date?) -> String {
    guard let date = date else { return "0s" }
    let diff = max(0, Int(Date().timeIntervalSince(date)))
    let hours = diff / 3600
    let minutes = (diff % 3600) / 60
    let seconds = diff % 60
    if hours > 0 {
        return "\(hours)h"
    } else if minutes > 0 {
        return "\(minutes)m"
    } else {
        return "\(seconds)s"
    }
}

public func widgetFormatCompactNumber(_ amount: Double) -> String {
    if amount >= 1_000_000 {
        return String(format: "%.1fM", amount / 1_000_000)
    } else if amount >= 1_000 {
        let thousands = amount / 1_000
        if thousands.truncatingRemainder(dividingBy: 1) == 0 {
            return String(format: "%.0fK", thousands)
        } else {
            return String(format: "%.1fK", thousands)
        }
    } else {
        return String(format: "%.0f", amount)
    }
}

public func widgetFormatCompactIntegerEUR(_ amount: Double) -> String {
    if amount >= 1_000_000 {
        return "\(Int(round(amount / 1_000_000)))M"
    } else if amount >= 1_000 {
        return "\(Int(round(amount / 1_000)))k"
    } else {
        return "\(Int(round(amount)))"
    }
}

// MARK: - Procedural Vector Monkey Mascot for Widgets
public struct WidgetMonkeyMascotView: View {
    public let mood: MonkeyMood
    public var size: CGFloat = 24
    
    public init(mood: MonkeyMood, size: CGFloat = 24) {
        self.mood = mood
        self.size = size
    }
    
    private var moodAccentColor: Color {
        switch mood {
        case .zen: return Color(hex: "#00FFB2")
        case .curious: return Color(hex: "#00E5FF")
        case .busy: return Color(hex: "#FFB800")
        case .overheated: return Color(hex: "#FF3B30")
        }
    }
    
    public var body: some View {
        ZStack {
            // Subtle ambient halo
            Circle()
                .fill(moodAccentColor.opacity(0.18))
                .frame(width: size, height: size)
            
            // Left & Right Ears
            HStack(spacing: size * 0.50) {
                earView
                earView
            }
            
            // Main Monkey Head (Warm Caramel)
            Circle()
                .fill(
                    LinearGradient(
                        colors: [
                            Color(red: 0.65, green: 0.42, blue: 0.24),
                            Color(red: 0.45, green: 0.27, blue: 0.14)
                        ],
                        startPoint: .topLeading,
                        endPoint: .bottomTrailing
                    )
                )
                .frame(width: size * 0.66, height: size * 0.66)
                .overlay(
                    Circle()
                        .stroke(Color.white.opacity(0.22), lineWidth: max(0.75, size * 0.03))
                )
            
            // Inner Face Mask (Peaches & Cream)
            ZStack {
                HStack(spacing: size * 0.04) {
                    Circle()
                        .fill(Color(red: 0.96, green: 0.84, blue: 0.72))
                        .frame(width: size * 0.28, height: size * 0.28)
                    Circle()
                        .fill(Color(red: 0.96, green: 0.84, blue: 0.72))
                        .frame(width: size * 0.28, height: size * 0.28)
                }
                .offset(y: -size * 0.05)
                
                Capsule()
                    .fill(Color(red: 0.96, green: 0.84, blue: 0.72))
                    .frame(width: size * 0.50, height: size * 0.30)
                    .offset(y: size * 0.11)
            }
            
            // Eyes
            HStack(spacing: size * 0.15) {
                eyeView(isLeft: true)
                eyeView(isLeft: false)
            }
            .offset(y: -size * 0.05)
            
            // Cute Oval Nose
            Capsule()
                .fill(Color(red: 0.30, green: 0.16, blue: 0.08))
                .frame(width: size * 0.09, height: size * 0.055)
                .offset(y: size * 0.05)
            
            // Mouth
            mouthView
                .offset(y: size * 0.15)
            
            // Mood top accessory forZen / Overheated
            if mood == .zen {
                Image(systemName: "leaf.fill")
                    .font(.system(size: max(6, size * 0.24), weight: .bold))
                    .foregroundColor(Color(hex: "#00FFB2"))
                    .offset(x: size * 0.24, y: -size * 0.28)
            } else if mood == .overheated {
                Capsule()
                    .fill(
                        LinearGradient(
                            colors: [Color(hex: "#00E5FF"), Color(hex: "#3B82F6")],
                            startPoint: .leading,
                            endPoint: .trailing
                        )
                    )
                    .frame(width: size * 0.34, height: size * 0.12)
                    .rotationEffect(.degrees(-8))
                    .offset(y: -size * 0.33)
            }
        }
        .frame(width: size, height: size)
    }
    
    private var earView: some View {
        ZStack {
            Circle()
                .fill(Color(red: 0.55, green: 0.34, blue: 0.18))
                .frame(width: size * 0.24, height: size * 0.24)
            Circle()
                .fill(Color(red: 0.92, green: 0.72, blue: 0.60))
                .frame(width: size * 0.14, height: size * 0.14)
        }
    }
    
    @ViewBuilder
    private func eyeView(isLeft: Bool) -> some View {
        let darkBrown = Color(red: 0.18, green: 0.10, blue: 0.05)
        switch mood {
        case .zen:
            Circle()
                .trim(from: 0.05, to: 0.45)
                .stroke(darkBrown, style: StrokeStyle(lineWidth: max(1.0, size * 0.045), lineCap: .round))
                .frame(width: size * 0.13, height: size * 0.13)
        case .curious:
            ZStack {
                Circle()
                    .fill(darkBrown)
                    .frame(width: size * 0.11, height: size * 0.11)
                Circle()
                    .fill(Color.white)
                    .frame(width: size * 0.04, height: size * 0.04)
                    .offset(x: -size * 0.02, y: -size * 0.02)
            }
        case .busy:
            ZStack {
                Circle()
                    .fill(Color.white)
                    .frame(width: size * 0.13, height: size * 0.13)
                Circle()
                    .fill(darkBrown)
                    .frame(width: size * 0.08, height: size * 0.08)
            }
        case .overheated:
            ZStack {
                Circle()
                    .fill(Color.white)
                    .frame(width: size * 0.14, height: size * 0.14)
                Circle()
                    .fill(Color(hex: "#FF3B30"))
                    .frame(width: size * 0.06, height: size * 0.06)
            }
        }
    }
    
    @ViewBuilder
    private var mouthView: some View {
        let darkBrown = Color(red: 0.22, green: 0.12, blue: 0.06)
        switch mood {
        case .zen, .curious:
            Circle()
                .trim(from: 0.12, to: 0.38)
                .stroke(darkBrown, style: StrokeStyle(lineWidth: max(1.0, size * 0.045), lineCap: .round))
                .frame(width: size * 0.18, height: size * 0.15)
                .offset(y: -size * 0.03)
        case .busy:
            Capsule()
                .fill(darkBrown)
                .frame(width: size * 0.12, height: max(1.2, size * 0.04))
        case .overheated:
            Circle()
                .stroke(darkBrown, lineWidth: max(1.0, size * 0.04))
                .frame(width: size * 0.09, height: size * 0.09)
        }
    }
}

// MARK: - LCARS Widget Chrome & Component Kit (Zero Supabase Egress, Orbit untouched)

public func activeWidgetUISkin() -> AppUISkin {
    GroupDefaults.shared.loadSettings().uiSkin
}

public enum LcarsButtonPosition: Sendable {
    case leading
    case middle
    case trailing
    case single
}

public struct WidgetLcarsCommandCapShape: Shape {
    public let position: LcarsButtonPosition
    public var outerRadius: CGFloat
    public var innerRadius: CGFloat

    public init(position: LcarsButtonPosition = .single, outerRadius: CGFloat = 12, innerRadius: CGFloat = 2.5) {
        self.position = position
        self.outerRadius = outerRadius
        self.innerRadius = innerRadius
    }

    public func path(in rect: CGRect) -> Path {
        let rOut = min(outerRadius, rect.height / 2)
        let rIn = min(innerRadius, rect.height / 2)
        let tl: CGFloat
        let bl: CGFloat
        let tr: CGFloat
        let br: CGFloat
        switch position {
        case .leading:
            (tl, bl, tr, br) = (rOut, rOut, rIn, rIn)
        case .middle:
            (tl, bl, tr, br) = (rIn, rIn, rIn, rIn)
        case .trailing:
            (tl, bl, tr, br) = (rIn, rIn, rOut, rOut)
        case .single:
            (tl, bl, tr, br) = (rOut, rOut, rOut, rOut)
        }
        return UnevenRoundedRectangle(
            topLeadingRadius: tl,
            bottomLeadingRadius: bl,
            bottomTrailingRadius: br,
            topTrailingRadius: tr,
            style: .continuous
        ).path(in: rect)
    }
}

public struct WidgetLcarsFrameModifier: ViewModifier {
    public let title: String
    public let badge: String?
    public let badgeColor: Color?
    public let family: WidgetFamily

    public init(title: String, badge: String? = nil, badgeColor: Color? = nil, family: WidgetFamily) {
        self.title = title
        self.badge = badge
        self.badgeColor = badgeColor
        self.family = family
    }

    public func body(content: Content) -> some View {
        let skin = activeWidgetUISkin()
        let isLcars = skin.isLcars
        let isSystemFamily: Bool = {
            switch family {
            case .systemSmall, .systemMedium, .systemLarge, .systemExtraLarge:
                return true
            default:
                return false
            }
        }()

        if isLcars && isSystemFamily {
            let p = LCARSPalette.forSkin(skin)
            let isSmall = (family == .systemSmall)

            Group {
                if isSmall {
                    let barH: CGFloat = 15

                    ZStack(alignment: .topLeading) {
                        // Top LCARS header strip only — zero left vertical rail on Small for full width & clean rounded corners
                        HStack(alignment: .center, spacing: 4) {
                            UnevenRoundedRectangle(
                                topLeadingRadius: barH / 2,
                                bottomLeadingRadius: barH / 2,
                                bottomTrailingRadius: 2,
                                topTrailingRadius: 2,
                                style: .continuous
                            )
                            .fill(p.primary)
                            .frame(width: 12, height: barH)

                            Text(title.uppercased())
                                .font(.lcars(size: 10.5, weight: .bold))
                                .foregroundColor(p.primary)
                                .lineLimit(1)
                                .minimumScaleFactor(0.75)
                                .fixedSize(horizontal: true, vertical: false)

                            Rectangle()
                                .fill(p.accentInfo)
                                .frame(height: 5)
                                .frame(maxWidth: .infinity)

                            if let badge, !badge.isEmpty {
                                Text(badge.uppercased())
                                    .font(.lcars(size: 8.5, weight: .bold))
                                    .foregroundColor(.black)
                                    .lineLimit(1)
                                    .minimumScaleFactor(0.75)
                                    .fixedSize(horizontal: true, vertical: false)
                                    .padding(.horizontal, 6)
                                    .frame(height: barH)
                                    .background(
                                        UnevenRoundedRectangle(
                                            topLeadingRadius: 2,
                                            bottomLeadingRadius: 2,
                                            bottomTrailingRadius: barH / 2,
                                            topTrailingRadius: barH / 2,
                                            style: .continuous
                                        )
                                        .fill(badgeColor ?? p.secondary)
                                    )
                            } else {
                                UnevenRoundedRectangle(
                                    topLeadingRadius: 2,
                                    bottomLeadingRadius: 2,
                                    bottomTrailingRadius: barH / 2,
                                    topTrailingRadius: barH / 2,
                                    style: .continuous
                                )
                                .fill(p.secondary)
                                .frame(width: 12, height: barH)
                            }
                        }
                        .frame(height: barH)

                        // Full-width content inset clear of top header
                        content
                            .frame(maxWidth: .infinity, maxHeight: .infinity)
                            .padding(.top, barH + 5)
                    }
                } else {
                    let isMedium = (family == .systemMedium)
                    let armW: CGFloat = isMedium ? 6 : 7.5
                    let barH: CGFloat = 16
                    let bottomBarH: CGFloat = 4
                    let elbowStubW: CGFloat = 28
                    let topElbowH: CGFloat = barH + 14
                    let bottomElbowH: CGFloat = bottomBarH + 13

                    ZStack(alignment: .topLeading) {
                        // Slim vertical left connector rail spanning strictly between top and bottom elbows
                        VStack(spacing: 0) {
                            Spacer().frame(height: topElbowH + 2.5)
                            VStack(spacing: 2.5) {
                                RoundedRectangle(cornerRadius: 1.5, style: .continuous)
                                    .fill(p.secondary)
                                if !isMedium {
                                    RoundedRectangle(cornerRadius: 1.5, style: .continuous)
                                        .fill(p.tertiary)
                                        .frame(height: 36)
                                }
                            }
                            .frame(width: armW)
                            Spacer().frame(height: bottomElbowH + 2.5)
                        }

                        // Top-left curved LCARS elbow
                        LCARSElbowShape(
                            corner: .topLeft,
                            armWidth: armW,
                            barHeight: barH,
                            outerRadius: 13,
                            innerRadius: 5.5
                        )
                        .fill(p.primary)
                        .frame(width: elbowStubW, height: topElbowH)

                        // Bottom-left curved LCARS elbow + segmented footer rule
                        VStack(spacing: 0) {
                            Spacer(minLength: 0)
                            ZStack(alignment: .bottomLeading) {
                                LCARSElbowShape(
                                    corner: .bottomLeft,
                                    armWidth: armW,
                                    barHeight: bottomBarH,
                                    outerRadius: 13,
                                    innerRadius: 4.5
                                )
                                .fill(p.accentInfo)
                                .frame(width: elbowStubW, height: bottomElbowH)

                                HStack(alignment: .center, spacing: 3) {
                                    Spacer().frame(width: elbowStubW + 1)

                                    Rectangle()
                                        .fill(p.tertiary)
                                        .frame(width: 24, height: bottomBarH)

                                    Rectangle()
                                        .fill(p.secondary)
                                        .frame(height: bottomBarH)
                                        .frame(maxWidth: .infinity)

                                    UnevenRoundedRectangle(
                                        topLeadingRadius: 1.5,
                                        bottomLeadingRadius: 1.5,
                                        bottomTrailingRadius: bottomBarH / 2,
                                        topTrailingRadius: bottomBarH / 2,
                                        style: .continuous
                                    )
                                    .fill(p.primary)
                                    .frame(width: 14, height: bottomBarH)
                                }
                                .frame(height: bottomBarH)
                            }
                        }

                        // Top header bar cutout (original title + connecting rule + optional trailing status pill)
                        HStack(alignment: .center, spacing: 4) {
                            Spacer().frame(width: elbowStubW + 1)

                            Text(title.uppercased())
                                .font(.lcars(size: 11.5, weight: .bold))
                                .foregroundColor(p.primary)
                                .lineLimit(1)
                                .minimumScaleFactor(0.75)
                                .fixedSize(horizontal: true, vertical: false)

                            Rectangle()
                                .fill(p.accentInfo)
                                .frame(height: 5.5)
                                .frame(maxWidth: .infinity)

                            if let badge, !badge.isEmpty {
                                Text(badge.uppercased())
                                    .font(.lcars(size: 9.5, weight: .bold))
                                    .foregroundColor(.black)
                                    .lineLimit(1)
                                    .minimumScaleFactor(0.75)
                                    .fixedSize(horizontal: true, vertical: false)
                                    .padding(.horizontal, 8)
                                    .frame(height: barH)
                                    .background(
                                        UnevenRoundedRectangle(
                                            topLeadingRadius: 2,
                                            bottomLeadingRadius: 2,
                                            bottomTrailingRadius: barH / 2,
                                            topTrailingRadius: barH / 2,
                                            style: .continuous
                                        )
                                        .fill(badgeColor ?? p.secondary)
                                    )
                            } else {
                                UnevenRoundedRectangle(
                                    topLeadingRadius: 2,
                                    bottomLeadingRadius: 2,
                                    bottomTrailingRadius: barH / 2,
                                    topTrailingRadius: barH / 2,
                                    style: .continuous
                                )
                                .fill(p.secondary)
                                .frame(width: 16, height: barH)
                            }
                        }
                        .frame(height: barH)

                        // Content inset clear of slim left rail, top bar, and bottom footer rule
                        content
                            .frame(maxWidth: .infinity, maxHeight: .infinity)
                            .padding(.leading, armW + 6)
                            .padding(.top, barH + 5)
                            .padding(.bottom, bottomBarH + 3)
                    }
                }
            }
            .frame(maxWidth: .infinity, maxHeight: .infinity)
            .containerBackground(Color.black, for: .widget)
        } else {
            content
                .containerBackground(WidgetColors.bgGradient, for: .widget)
        }
    }
}

public extension View {
    func widgetLcarsFrame(
        title: String,
        badge: String? = nil,
        badgeColor: Color? = nil,
        family: WidgetFamily
    ) -> some View {
        modifier(WidgetLcarsFrameModifier(title: title, badge: badge, badgeColor: badgeColor, family: family))
    }

    func widgetLcarsDataBay(accent: Color, isLcars: Bool, cornerRadius: CGFloat = 4) -> some View {
        modifier(WidgetLcarsDataBayModifier(accent: accent, isLcars: isLcars, cornerRadius: cornerRadius))
    }
}

public struct WidgetLcarsDataBayModifier: ViewModifier {
    public let accent: Color
    public let isLcars: Bool
    public let cornerRadius: CGFloat

    public init(accent: Color, isLcars: Bool, cornerRadius: CGFloat = 4) {
        self.accent = accent
        self.isLcars = isLcars
        self.cornerRadius = cornerRadius
    }

    public func body(content: Content) -> some View {
        if isLcars {
            content
                .background(
                    ZStack(alignment: .leading) {
                        RoundedRectangle(cornerRadius: cornerRadius, style: .continuous)
                            .fill(Color(hex: "#0B0E16"))
                        RoundedRectangle(cornerRadius: 1.5, style: .continuous)
                            .fill(accent)
                            .frame(width: 3)
                            .padding(.vertical, 2)
                    }
                )
                .clipShape(RoundedRectangle(cornerRadius: cornerRadius, style: .continuous))
        } else {
            content
        }
    }
}

public struct WidgetLcarsSegmentedRing: View {
    public let progress: CGFloat
    public var segments: Int = 20
    public let activeColor: Color
    public var secondaryColor: Color? = nil
    public var trackColor: Color = Color(hex: "#181C26")
    public var lineWidth: CGFloat = 7

    public init(
        progress: CGFloat,
        segments: Int = 20,
        activeColor: Color,
        secondaryColor: Color? = nil,
        trackColor: Color = Color(hex: "#181C26"),
        lineWidth: CGFloat = 7
    ) {
        self.progress = progress
        self.segments = max(6, segments)
        self.activeColor = activeColor
        self.secondaryColor = secondaryColor
        self.trackColor = trackColor
        self.lineWidth = lineWidth
    }

    public var body: some View {
        let clamped = min(max(progress, 0), 1)
        let activeCount = clamped > 0 ? max(1, Int(round(clamped * CGFloat(segments)))) : 0
        let gap: CGFloat = 0.0085
        let step: CGFloat = 1.0 / CGFloat(segments)

        ZStack {
            ForEach(0..<segments, id: \.self) { idx in
                let start = CGFloat(idx) * step + gap / 2
                let end = CGFloat(idx + 1) * step - gap / 2
                let isLit = idx < activeCount
                let color: Color = {
                    if !isLit { return trackColor }
                    if let sec = secondaryColor, activeCount > 1, idx >= (activeCount * 2 / 3) {
                        return sec
                    }
                    return activeColor
                }()
                Circle()
                    .inset(by: lineWidth / 2)
                    .trim(from: start, to: max(start, end))
                    .stroke(color, style: StrokeStyle(lineWidth: lineWidth, lineCap: .butt))
                    .rotationEffect(.degrees(-90))
            }
        }
    }
}

public struct WidgetLcarsMultiDrinkRing: View {
    public let todayMl: Double
    public let goalMl: Double
    public let breakdown: [(name: String, amount: Double, hexColor: String)]
    public var segments: Int = 24
    public var lineWidth: CGFloat = 7.5
    public var trackColor: Color = Color(hex: "#181C26")

    public init(
        todayMl: Double,
        goalMl: Double,
        breakdown: [(name: String, amount: Double, hexColor: String)],
        segments: Int = 24,
        lineWidth: CGFloat = 7.5,
        trackColor: Color = Color(hex: "#181C26")
    ) {
        self.todayMl = todayMl
        self.goalMl = goalMl
        self.breakdown = breakdown
        self.segments = max(8, segments)
        self.lineWidth = lineWidth
        self.trackColor = trackColor
    }

    private var segmentColors: [Color] {
        let safeGoal = max(goalMl, 1.0)
        var colors = Array(repeating: trackColor, count: segments)
        if breakdown.isEmpty {
            let filled = todayMl > 0 ? max(1, min(segments, Int(round((todayMl / safeGoal) * Double(segments))))) : 0
            for i in 0..<filled {
                colors[i] = i < Int(Double(segments) * 0.7) ? WidgetColors.accentCyan : WidgetColors.accentGreen
            }
            return colors
        }
        var idx = 0
        var cumulative = 0.0
        for item in breakdown {
            cumulative += item.amount
            let targetEnd = min(segments, Int(round((cumulative / safeGoal) * Double(segments))))
            let c = Color(hex: item.hexColor)
            let endIdx = max(idx + (item.amount > 0 ? 1 : 0), targetEnd)
            while idx < min(segments, endIdx) {
                colors[idx] = c
                idx += 1
            }
        }
        return colors
    }

    public var body: some View {
        let colors = segmentColors
        let gap: CGFloat = 0.008
        let step: CGFloat = 1.0 / CGFloat(segments)

        ZStack {
            ForEach(0..<segments, id: \.self) { idx in
                let start = CGFloat(idx) * step + gap / 2
                let end = CGFloat(idx + 1) * step - gap / 2
                Circle()
                    .inset(by: lineWidth / 2)
                    .trim(from: start, to: max(start, end))
                    .stroke(colors[idx], style: StrokeStyle(lineWidth: lineWidth, lineCap: .butt))
                    .rotationEffect(.degrees(-90))
            }
        }
    }
}

public struct WidgetLcarsSegmentedBar: View {
    public let progress: CGFloat
    public var segments: Int = 12
    public let activeColor: Color
    public var trackColor: Color = Color(hex: "#181C26")
    public var height: CGFloat = 7
    public var spacing: CGFloat = 2

    public init(
        progress: CGFloat,
        segments: Int = 12,
        activeColor: Color,
        trackColor: Color = Color(hex: "#181C26"),
        height: CGFloat = 7,
        spacing: CGFloat = 2
    ) {
        self.progress = progress
        self.segments = max(4, segments)
        self.activeColor = activeColor
        self.trackColor = trackColor
        self.height = height
        self.spacing = spacing
    }

    public var body: some View {
        let clamped = min(max(progress, 0), 1)
        let activeCount = clamped > 0 ? max(1, Int(round(clamped * CGFloat(segments)))) : 0
        HStack(spacing: spacing) {
            ForEach(0..<segments, id: \.self) { idx in
                RoundedRectangle(cornerRadius: 1.5, style: .continuous)
                    .fill(idx < activeCount ? activeColor : trackColor)
                    .frame(maxWidth: .infinity)
                    .frame(height: height)
            }
        }
        .frame(height: height)
    }
}

public struct WidgetLcarsProportionalBar: View {
    public let segments: [(fraction: Double, color: Color)]
    public var totalBlocks: Int = 18
    public var height: CGFloat = 8
    public var spacing: CGFloat = 2
    public var trackColor: Color = Color(hex: "#181C26")

    public init(
        segments: [(fraction: Double, color: Color)],
        totalBlocks: Int = 18,
        height: CGFloat = 8,
        spacing: CGFloat = 2,
        trackColor: Color = Color(hex: "#181C26")
    ) {
        self.segments = segments
        self.totalBlocks = max(6, totalBlocks)
        self.height = height
        self.spacing = spacing
        self.trackColor = trackColor
    }

    private var blockColors: [Color] {
        var colors = Array(repeating: trackColor, count: totalBlocks)
        var idx = 0
        var cumulative = 0.0
        for seg in segments where seg.fraction > 0 {
            cumulative += seg.fraction
            let targetEnd = min(totalBlocks, Int(round(cumulative * Double(totalBlocks))))
            let endIdx = max(idx + 1, targetEnd)
            while idx < min(totalBlocks, endIdx) {
                colors[idx] = seg.color
                idx += 1
            }
        }
        return colors
    }

    public var body: some View {
        let colors = blockColors
        HStack(spacing: spacing) {
            ForEach(0..<totalBlocks, id: \.self) { idx in
                RoundedRectangle(cornerRadius: 1.5, style: .continuous)
                    .fill(colors[idx])
                    .frame(maxWidth: .infinity)
                    .frame(height: height)
            }
        }
        .frame(height: height)
    }
}

public struct WidgetLcarsActionLabel: View {
    public let title: String
    public var subtitle: String? = nil
    public let fill: Color
    public var foreground: Color = .black
    public var height: CGFloat = 26
    public var position: LcarsButtonPosition = .single
    public var fontSize: CGFloat = 11.5

    public init(
        title: String,
        subtitle: String? = nil,
        fill: Color,
        foreground: Color = .black,
        height: CGFloat = 26,
        position: LcarsButtonPosition = .single,
        fontSize: CGFloat = 11.5
    ) {
        self.title = title
        self.subtitle = subtitle
        self.fill = fill
        self.foreground = foreground
        self.height = height
        self.position = position
        self.fontSize = fontSize
    }

    public var body: some View {
        VStack(spacing: 0) {
            Text(title.uppercased())
                .font(.lcars(size: fontSize, weight: .bold))
                .lineLimit(1)
                .minimumScaleFactor(0.75)
            if let subtitle, !subtitle.isEmpty {
                Text(subtitle.uppercased())
                    .font(.lcars(size: max(7.5, fontSize - 3.5), weight: .semibold))
                    .opacity(0.82)
                    .lineLimit(1)
            }
        }
        .foregroundColor(foreground)
        .frame(maxWidth: .infinity)
        .frame(height: height)
        .background(
            WidgetLcarsCommandCapShape(position: position, outerRadius: height / 2, innerRadius: 2.5)
                .fill(fill)
        )
    }
}

public struct WidgetLcarsPill: View {
    public let text: String
    public let fill: Color
    public var foreground: Color = .black
    public var fontSize: CGFloat = 8.5

    public init(text: String, fill: Color, foreground: Color = .black, fontSize: CGFloat = 8.5) {
        self.text = text
        self.fill = fill
        self.foreground = foreground
        self.fontSize = fontSize
    }

    public var body: some View {
        Text(text.uppercased())
            .font(.lcars(size: fontSize, weight: .bold))
            .foregroundColor(foreground)
            .lineLimit(1)
            .minimumScaleFactor(0.75)
            .fixedSize(horizontal: true, vertical: false)
            .padding(.horizontal, 6)
            .padding(.vertical, 2)
            .background(Capsule().fill(fill))
    }
}


