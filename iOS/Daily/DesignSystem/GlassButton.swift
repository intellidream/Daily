import SwiftUI
import DailyCore
#if canImport(UIKit)
import UIKit
#endif

public struct GlassButtonStyle: ButtonStyle {
    public enum Variant {
        case primary
        case secondary
        case destructive
        case plain
    }
    
    public var variant: Variant
    public var cornerRadius: CGFloat
    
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
            .font(isLcars ? .lcars(size: 15, weight: .bold) : nil)
            .textCase(isLcars ? .uppercase : nil)
            .foregroundColor(lcarsForeground)
            .fontWeight(.semibold)
            .padding(.horizontal, 20)
            .padding(.vertical, 14)
            .frame(maxWidth: .infinity)
            .background {
                background(isPressed: configuration.isPressed, skin: skin)
            }
            .overlay {
                border(skin: skin)
            }
            .scaleEffect(configuration.isPressed ? 0.97 : 1.0)
            .animation(.spring(response: 0.3, dampingFraction: 0.7), value: configuration.isPressed)
            .onChange(of: configuration.isPressed) { _, isPressed in
                if isPressed {
                    LCARSSoundEngine.shared.play(variant == .destructive ? .alert : .tap)
                    if SettingsService.shared.settings.hapticsEnabled {
                        #if canImport(UIKit)
                        UIImpactFeedbackGenerator(style: .light).impactOccurred()
                        #endif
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
                    .fill(p.primary.opacity(isPressed ? 0.72 : 1.0))
            case .secondary:
                Capsule(style: .continuous)
                    .fill(p.quaternary.opacity(isPressed ? 0.34 : 0.18))
            case .destructive:
                Capsule(style: .continuous)
                    .fill(p.alert.opacity(isPressed ? 0.72 : 1.0))
            case .plain:
                Color.clear
            }
        } else {
            switch variant {
            case .primary:
                RoundedRectangle(cornerRadius: cornerRadius, style: .continuous)
                    .fill(Color.white)
                    .opacity(isPressed ? 0.85 : 1.0)
            case .secondary:
                RoundedRectangle(cornerRadius: cornerRadius, style: .continuous)
                    .fill(Color.white.opacity(isPressed ? 0.22 : 0.14))
                    .background(.ultraThinMaterial, in: RoundedRectangle(cornerRadius: cornerRadius, style: .continuous))
            case .destructive:
                RoundedRectangle(cornerRadius: cornerRadius, style: .continuous)
                    .fill(ThemeColors.error.opacity(isPressed ? 0.35 : 0.22))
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
                    .strokeBorder(LCARSPalette.forSkin(skin).quaternary, lineWidth: 1.5)
            }
        } else if variant == .secondary {
            RoundedRectangle(cornerRadius: cornerRadius, style: .continuous)
                .strokeBorder(ThemeColors.glassDarkBorder, lineWidth: 1)
        } else if variant == .destructive {
            RoundedRectangle(cornerRadius: cornerRadius, style: .continuous)
                .strokeBorder(ThemeColors.error.opacity(0.4), lineWidth: 1)
        }
    }
}
