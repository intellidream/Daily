import SwiftUI
import DailyCore
import AppKit

public struct GlassButtonStyle: ButtonStyle {
    public enum Variant {
        case primary
        case secondary
        case destructive
        case plain
    }
    
    public var variant: Variant
    public var cornerRadius: CGFloat
    
    @State private var isHovered: Bool = false
    
    public init(variant: Variant = .secondary, cornerRadius: CGFloat = 12) {
        self.variant = variant
        self.cornerRadius = cornerRadius
    }
    
    public func makeBody(configuration: Configuration) -> some View {
        let skin = SettingsService.shared.settings.uiSkin
        let isLcars = skin.isLcars
        let lcarsForeground: Color? = {
            guard isLcars else { return nil }
            switch variant {
            case .primary, .destructive: return .black
            case .secondary, .plain: return LCARSPalette.forSkin(skin).textPrimary
            }
        }()
        configuration.label
            .font(isLcars ? .lcars(size: 14, weight: .bold) : nil)
            .textCase(isLcars ? .uppercase : nil)
            .foregroundColor(lcarsForeground)
            .fontWeight(.semibold)
            .padding(.horizontal, 16)
            .padding(.vertical, 10)
            .frame(maxWidth: .infinity)
            .background {
                background(isPressed: configuration.isPressed, skin: skin)
            }
            .overlay {
                border(skin: skin)
            }
            .scaleEffect(configuration.isPressed ? 0.98 : 1.0)
            .animation(.spring(response: 0.25, dampingFraction: 0.75), value: configuration.isPressed)
            .animation(.easeInOut(duration: 0.15), value: isHovered)
            .onHover { hovering in
                isHovered = hovering
            }
            .onChange(of: configuration.isPressed) { _, isPressed in
                if isPressed {
                    LCARSSoundEngine.shared.play(variant == .destructive ? .alert : .tap)
                    if SettingsService.shared.settings.hapticsEnabled {
                        NSHapticFeedbackManager.defaultPerformer.perform(.generic, performanceTime: .now)
                    }
                }
            }
    }
    
    @ViewBuilder
    private func background(isPressed: Bool, skin: AppUISkin) -> some View {
        if skin.isLcars {
            let p = LCARSPalette.forSkin(skin)
            switch variant {
            case .primary:
                Capsule(style: .continuous)
                    .fill(p.primary.opacity(isPressed ? 0.72 : (isHovered ? 0.88 : 1.0)))
            case .secondary:
                Capsule(style: .continuous)
                    .fill(p.quaternary.opacity(isPressed ? 0.36 : (isHovered ? 0.26 : 0.16)))
            case .destructive:
                Capsule(style: .continuous)
                    .fill(p.alert.opacity(isPressed ? 0.72 : (isHovered ? 0.88 : 1.0)))
            case .plain:
                Color.clear
            }
        } else {
            switch variant {
            case .primary:
                RoundedRectangle(cornerRadius: cornerRadius, style: .continuous)
                    .fill(Color.white)
                    .opacity(isPressed ? 0.8 : (isHovered ? 0.95 : 0.9))
                    .shadow(color: ThemeColors.accentCyan.opacity(isHovered ? 0.35 : 0.15), radius: isHovered ? 8 : 4, x: 0, y: 2)
            case .secondary:
                RoundedRectangle(cornerRadius: cornerRadius, style: .continuous)
                    .fill(Color.white.opacity(isPressed ? 0.25 : (isHovered ? 0.20 : 0.14)))
                    .background(.ultraThinMaterial, in: RoundedRectangle(cornerRadius: cornerRadius, style: .continuous))
            case .destructive:
                RoundedRectangle(cornerRadius: cornerRadius, style: .continuous)
                    .fill(ThemeColors.error.opacity(isPressed ? 0.40 : (isHovered ? 0.32 : 0.22)))
            case .plain:
                Color.clear
            }
        }
    }
    
    @ViewBuilder
    private func border(skin: AppUISkin) -> some View {
        if skin.isLcars {
            if variant == .secondary {
                Capsule(style: .continuous)
                    .strokeBorder(LCARSPalette.forSkin(skin).quaternary, lineWidth: isHovered ? 2 : 1.5)
            }
        } else if variant == .secondary {
            if isHovered {
                RoundedRectangle(cornerRadius: cornerRadius, style: .continuous)
                    .strokeBorder(Color.white.opacity(0.4), lineWidth: 1)
            } else {
                RoundedRectangle(cornerRadius: cornerRadius, style: .continuous)
                    .strokeBorder(ThemeColors.glassDarkBorder, lineWidth: 1)
            }
        } else if variant == .destructive {
            RoundedRectangle(cornerRadius: cornerRadius, style: .continuous)
                .strokeBorder(ThemeColors.error.opacity(isHovered ? 0.6 : 0.4), lineWidth: 1)
        }
    }
}
