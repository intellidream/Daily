import SwiftUI
import DailyCore

public struct LiquidGlassModifier: ViewModifier {
    @Environment(\.colorScheme) private var systemColorScheme
    @ObservedObject private var settingsService = SettingsService.shared
    
    public var cornerRadius: CGFloat
    public var padding: CGFloat
    public var useLiveMaterial: Bool
    public var panelCode: String?
    
    public init(cornerRadius: CGFloat = 16, padding: CGFloat = 16, useLiveMaterial: Bool = false, panelCode: String? = nil) {
        self.cornerRadius = cornerRadius
        self.padding = padding
        self.useLiveMaterial = useLiveMaterial
        self.panelCode = panelCode
    }
    
    private var isDark: Bool {
        switch settingsService.settings.theme {
        case .system: return systemColorScheme == .dark
        case .dark: return true
        case .light: return false
        }
    }
    
    private var fillOpacity: Double {
        let intensity = settingsService.settings.glassIntensity.blurOpacity
        return isDark ? intensity : intensity * 0.8
    }
    
    public func body(content: Content) -> some View {
        let skin = settingsService.settings.uiSkin
        if skin.isLcars {
            let p = LCARSPalette.forSkin(skin)
            let leftRadius = min(cornerRadius, 18)
            let shape = UnevenRoundedRectangle(
                topLeadingRadius: leftRadius,
                bottomLeadingRadius: leftRadius,
                bottomTrailingRadius: 4,
                topTrailingRadius: 4,
                style: .continuous
            )
            content
                .padding(.leading, padding + 6)
                .padding(.trailing, padding)
                .padding(.vertical, padding)
                .background {
                    shape
                        .fill(p.surface)
                        .overlay(alignment: .leading) {
                            VStack(spacing: 2) {
                                Rectangle().fill(p.primary)
                                Rectangle().fill(p.tertiary).frame(height: 10)
                            }
                            .frame(width: 5)
                        }
                        .clipShape(shape)
                        .overlay {
                            shape.strokeBorder(p.borderSubtle, lineWidth: 1)
                        }
                        .overlay(alignment: .topTrailing) {
                            if settingsService.settings.lcarsPanelCodesEnabled, let code = panelCode, !code.isEmpty {
                                Text(code)
                                    .font(.lcars(size: 9, weight: .semibold))
                                    .foregroundColor(p.textMuted.opacity(0.65))
                                    .padding(.trailing, 8)
                                    .padding(.top, 5)
                                    .allowsHitTesting(false)
                            }
                        }
                }
        } else {
            content
                .padding(padding)
                .background {
                    if useLiveMaterial {
                        RoundedRectangle(cornerRadius: cornerRadius, style: .continuous)
                            .fill(
                                isDark
                                ? Color.white.opacity(fillOpacity)
                                : Color.black.opacity(fillOpacity)
                            )
                            .background(
                                .ultraThinMaterial,
                                in: RoundedRectangle(cornerRadius: cornerRadius, style: .continuous)
                            )
                            .overlay {
                                RoundedRectangle(cornerRadius: cornerRadius, style: .continuous)
                                    .strokeBorder(
                                        isDark ? ThemeColors.glassDarkBorder : ThemeColors.glassLightBorder,
                                        lineWidth: 1
                                    )
                            }
                            .shadow(
                                color: isDark ? Color.black.opacity(0.35) : Color.black.opacity(0.08),
                                radius: 12,
                                x: 0,
                                y: 6
                            )
                    } else {
                        // High-performance Acrylic Glass Surface (Zero offscreen blurs, 120 FPS hardware-composited)
                        ZStack {
                            // Base dark/light tinted acrylic foundation
                            RoundedRectangle(cornerRadius: cornerRadius, style: .continuous)
                                .fill(
                                    isDark
                                    ? Color(hex: "080F1E").opacity(0.72)
                                    : Color.white.opacity(0.85)
                                )
                            
                            // Specular translucent surface wash matching user's glass intensity setting
                            RoundedRectangle(cornerRadius: cornerRadius, style: .continuous)
                                .fill(
                                    LinearGradient(
                                        colors: isDark
                                        ? [Color.white.opacity(fillOpacity * 0.75), Color.white.opacity(fillOpacity * 0.35)]
                                        : [Color.black.opacity(fillOpacity * 0.08), Color.black.opacity(fillOpacity * 0.02)],
                                        startPoint: .topLeading,
                                        endPoint: .bottomTrailing
                                    )
                                )
                        }
                        .overlay {
                            RoundedRectangle(cornerRadius: cornerRadius, style: .continuous)
                                .strokeBorder(
                                    isDark ? ThemeColors.glassDarkBorder : ThemeColors.glassLightBorder,
                                    lineWidth: 1
                                )
                        }
                        // Direct vector shape shadow (CoreAnimation hardware shadow path without offscreen rasterization)
                        .shadow(
                            color: isDark ? Color.black.opacity(0.28) : Color.black.opacity(0.06),
                            radius: 8,
                            x: 0,
                            y: 4
                        )
                    }
                }
        }
    }
}

public extension View {
    func liquidGlass(cornerRadius: CGFloat = 16, padding: CGFloat = 16, useLiveMaterial: Bool = false, panelCode: String? = nil) -> some View {
        self.modifier(LiquidGlassModifier(cornerRadius: cornerRadius, padding: padding, useLiveMaterial: useLiveMaterial, panelCode: panelCode))
    }
}

public struct GlassCard<Content: View>: View {
    private let cornerRadius: CGFloat
    private let padding: CGFloat
    private let useLiveMaterial: Bool
    private let panelCode: String?
    private let content: Content
    
    public init(
        cornerRadius: CGFloat = 16,
        padding: CGFloat = 16,
        useLiveMaterial: Bool = false,
        panelCode: String? = nil,
        @ViewBuilder content: () -> Content
    ) {
        self.cornerRadius = cornerRadius
        self.padding = padding
        self.useLiveMaterial = useLiveMaterial
        self.panelCode = panelCode
        self.content = content()
    }
    
    public var body: some View {
        content
            .liquidGlass(cornerRadius: cornerRadius, padding: padding, useLiveMaterial: useLiveMaterial, panelCode: panelCode)
    }
}
