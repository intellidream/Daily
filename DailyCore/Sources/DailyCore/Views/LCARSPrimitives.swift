#if canImport(SwiftUI)
import SwiftUI

private struct DailyUISkinEnvironmentKey: EnvironmentKey {
    static let defaultValue: AppUISkin = .liquidGlass
}

public extension EnvironmentValues {
    var dailyUISkin: AppUISkin {
        get { self[DailyUISkinEnvironmentKey.self] }
        set { self[DailyUISkinEnvironmentKey.self] = newValue }
    }
    
    var lcarsPalette: LCARSPalette {
        LCARSPalette.forSkin(self[DailyUISkinEnvironmentKey.self])
    }
}

/// Pure vector Starfleet LCARS sweeping L-elbow shape.
/// Zero offscreen rasterization, zero blur, zero shadow.
public struct LCARSElbowShape: Shape {
    public enum Corner: Sendable {
        case topLeft
        case topRight
        case bottomLeft
        case bottomRight
    }
    
    public var corner: Corner
    public var armWidth: CGFloat
    public var barHeight: CGFloat
    public var outerRadius: CGFloat
    public var innerRadius: CGFloat
    
    public init(
        corner: Corner = .topLeft,
        armWidth: CGFloat = 20,
        barHeight: CGFloat = 22,
        outerRadius: CGFloat = 20,
        innerRadius: CGFloat = 10
    ) {
        self.corner = corner
        self.armWidth = armWidth
        self.barHeight = barHeight
        self.outerRadius = outerRadius
        self.innerRadius = innerRadius
    }
    
    public func path(in rect: CGRect) -> Path {
        let w = max(rect.width, armWidth + 2)
        let h = max(rect.height, barHeight + 2)
        let a = min(armWidth, w * 0.6)
        let b = min(barHeight, h * 0.8)
        let rOut = min(outerRadius, min(w * 0.5, h * 0.9))
        let rIn = min(innerRadius, max(0, min(w - a, h - b)))
        
        var p = Path()
        switch corner {
        case .topLeft:
            p.move(to: CGPoint(x: 0, y: h))
            p.addLine(to: CGPoint(x: 0, y: rOut))
            p.addQuadCurve(to: CGPoint(x: rOut, y: 0), control: CGPoint(x: 0, y: 0))
            p.addLine(to: CGPoint(x: w, y: 0))
            p.addLine(to: CGPoint(x: w, y: b))
            p.addLine(to: CGPoint(x: a + rIn, y: b))
            p.addQuadCurve(to: CGPoint(x: a, y: b + rIn), control: CGPoint(x: a, y: b))
            p.addLine(to: CGPoint(x: a, y: h))
            p.closeSubpath()
            
        case .topRight:
            p.move(to: CGPoint(x: w, y: h))
            p.addLine(to: CGPoint(x: w, y: rOut))
            p.addQuadCurve(to: CGPoint(x: w - rOut, y: 0), control: CGPoint(x: w, y: 0))
            p.addLine(to: CGPoint(x: 0, y: 0))
            p.addLine(to: CGPoint(x: 0, y: b))
            p.addLine(to: CGPoint(x: w - a - rIn, y: b))
            p.addQuadCurve(to: CGPoint(x: w - a, y: b + rIn), control: CGPoint(x: w - a, y: b))
            p.addLine(to: CGPoint(x: w - a, y: h))
            p.closeSubpath()
            
        case .bottomLeft:
            p.move(to: CGPoint(x: 0, y: 0))
            p.addLine(to: CGPoint(x: 0, y: h - rOut))
            p.addQuadCurve(to: CGPoint(x: rOut, y: h), control: CGPoint(x: 0, y: h))
            p.addLine(to: CGPoint(x: w, y: h))
            p.addLine(to: CGPoint(x: w, y: h - b))
            p.addLine(to: CGPoint(x: a + rIn, y: h - b))
            p.addQuadCurve(to: CGPoint(x: a, y: h - b - rIn), control: CGPoint(x: a, y: h - b))
            p.addLine(to: CGPoint(x: a, y: 0))
            p.closeSubpath()
            
        case .bottomRight:
            p.move(to: CGPoint(x: w, y: 0))
            p.addLine(to: CGPoint(x: w, y: h - rOut))
            p.addQuadCurve(to: CGPoint(x: w - rOut, y: h), control: CGPoint(x: w, y: h))
            p.addLine(to: CGPoint(x: 0, y: h))
            p.addLine(to: CGPoint(x: 0, y: h - b))
            p.addLine(to: CGPoint(x: w - a - rIn, y: h - b))
            p.addQuadCurve(to: CGPoint(x: w - a, y: h - b - rIn), control: CGPoint(x: w - a, y: h - b))
            p.addLine(to: CGPoint(x: w - a, y: 0))
            p.closeSubpath()
        }
        return p.offsetBy(dx: rect.minX, dy: rect.minY)
    }
}

/// Horizontal LCARS segmented bar composed of crisp colored blocks separated by `#000000` gaps.
public struct LCARSSegmentedRule: View {
    public let palette: LCARSPalette
    public var height: CGFloat
    public var label: String?
    public var rightEndCap: Bool
    
    public init(
        palette: LCARSPalette,
        height: CGFloat = 10,
        label: String? = nil,
        rightEndCap: Bool = true
    ) {
        self.palette = palette
        self.height = height
        self.label = label
        self.rightEndCap = rightEndCap
    }
    
    public var body: some View {
        HStack(alignment: .center, spacing: 3) {
            Rectangle()
                .fill(palette.secondary)
                .frame(maxWidth: .infinity)
                .frame(height: height)
            
            Rectangle()
                .fill(palette.tertiary)
                .frame(width: 28, height: height)
            
            if let label, !label.isEmpty {
                Text(label)
                    .font(.lcarsNumeric(size: max(10, height * 0.85), weight: .bold))
                    .foregroundColor(palette.primary)
                    .lineLimit(1)
                    .minimumScaleFactor(0.8)
                    .fixedSize(horizontal: true, vertical: false)
                    .padding(.horizontal, 4)
                    .frame(height: height, alignment: .center)
            }
            
            Rectangle()
                .fill(palette.quaternary)
                .frame(width: 18, height: height)
            
            if rightEndCap {
                UnevenRoundedRectangle(
                    topLeadingRadius: 0,
                    bottomLeadingRadius: 0,
                    bottomTrailingRadius: height * 0.5,
                    topTrailingRadius: height * 0.5,
                    style: .continuous
                )
                .fill(palette.accentInfo)
                .frame(width: 14, height: height)
            }
        }
        .frame(height: height)
        .accessibilityHidden(label == nil)
    }
}

/// Classic flat LCARS pill button style with press feedback and optional tactile chirp.
public struct LCARSPillButtonStyle: ButtonStyle {
    public let fill: Color
    public let foreground: Color
    public var playSound: Bool
    
    public init(fill: Color, foreground: Color = .black, playSound: Bool = true) {
        self.fill = fill
        self.foreground = foreground
        self.playSound = playSound
    }
    
    public func makeBody(configuration: Configuration) -> some View {
        configuration.label
            .foregroundColor(foreground)
            .background(
                Capsule(style: .continuous)
                    .fill(fill.opacity(configuration.isPressed ? 0.72 : 1.0))
            )
            .scaleEffect(configuration.isPressed ? 0.97 : 1.0)
            .animation(.easeOut(duration: 0.12), value: configuration.isPressed)
            .onChange(of: configuration.isPressed) { _, isPressed in
                if isPressed && playSound {
                    LCARSSoundEngine.shared.play(.tap)
                }
            }
    }
}
#endif
