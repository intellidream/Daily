import SwiftUI
import DailyCore
import AppKit

public enum NavigationTab: String, CaseIterable, Identifiable, Sendable {
    case dashboard = "Dashboard"
    case finances = "Money"
    case tagdos = "TagDoS"
    case poesis = "Poesis"
    case health = "Health"
    case habits = "Habits"
    case weather = "Weather"
    case cosmos = "Cosmos"
    case news = "News"
    case prism = "Prism"
    case positron = "Positron"
    case settings = "Settings"
    
    public var id: String { rawValue }
    
    public var iconName: String {
        switch self {
        case .dashboard: return "square.grid.2x2.fill"
        case .finances: return "wallet.bifold.fill"
        case .tagdos: return "checklist"
        case .poesis: return "text.book.closed.fill"
        case .health: return "heart.fill"
        case .habits: return "drop.fill"
        case .weather: return "cloud.sun.fill"
        case .cosmos: return "moon.stars.fill"
        case .news: return "newspaper.fill"
        case .prism: return "safari.fill"
        case .positron: return "cpu.fill"
        case .settings: return "gearshape.fill"
        }
    }
    
    public var shortcutNumber: String {
        switch self {
        case .dashboard: return "1"
        case .finances: return "2"
        case .tagdos: return "3"
        case .poesis: return "⇧L"
        case .health: return "4"
        case .habits: return "5"
        case .weather: return "6"
        case .news: return "7"
        case .cosmos: return "8"
        case .prism: return "9"
        case .positron: return "⇧P"
        case .settings: return ","
        }
    }
    
    public static let primaryTabs: [NavigationTab] = [.dashboard, .finances, .tagdos, .health, .habits]
    public static let allNavTabs: [NavigationTab] = [.dashboard, .finances, .tagdos, .poesis, .health, .habits, .weather, .cosmos, .news, .prism, .positron, .settings]
}

/// Floating Liquid Glass navigation capsule anchored at the bottom of the viewport on macOS.
public struct FloatingGlassCapsule: View {
    @Binding public var selectedTab: NavigationTab
    @Namespace private var capsuleNamespace
    @ObservedObject private var settingsService = SettingsService.shared
    
    @State private var hoveredTab: NavigationTab? = nil
    
    public init(selectedTab: Binding<NavigationTab>) {
        self._selectedTab = selectedTab
    }
    
    private func triggerHaptic() {
        LCARSSoundEngine.shared.play(.tab)
        if settingsService.settings.hapticsEnabled {
            NSHapticFeedbackManager.defaultPerformer.perform(.generic, performanceTime: .now)
        }
    }
    
    public var body: some View {
        let skin = settingsService.settings.uiSkin
        let isLcars = skin.isLcars
        let p = LCARSPalette.forSkin(skin)
        
        HStack(spacing: isLcars ? 4 : 6) {
            if isLcars {
                UnevenRoundedRectangle(
                    topLeadingRadius: 16,
                    bottomLeadingRadius: 16,
                    bottomTrailingRadius: 2,
                    topTrailingRadius: 2,
                    style: .continuous
                )
                .fill(p.secondary)
                .frame(width: 10, height: 30)
            }
            
            ForEach(Array(NavigationTab.primaryTabs.enumerated()), id: \.element.id) { idx, tab in
                let tabColor = p.pillColor(forIndex: idx)
                let isSelected = selectedTab == tab
                Button {
                    withAnimation(.spring(response: 0.35, dampingFraction: 0.75)) {
                        selectedTab = tab
                    }
                    triggerHaptic()
                } label: {
                    HStack(spacing: 5) {
                        Image(systemName: tab.iconName)
                            .font(.system(size: isLcars ? 12.5 : 13, weight: .semibold))
                        
                        if isSelected {
                            Text(isLcars ? tab.rawValue.uppercased() : tab.rawValue)
                                .font(isLcars ? .lcars(size: 13.5, weight: .bold) : .system(size: 13, weight: .semibold))
                                .fixedSize(horizontal: true, vertical: false)
                                .lineLimit(1)
                                .transition(.opacity.combined(with: .scale(scale: 0.9)))
                        }
                    }
                    .foregroundColor(
                        isLcars
                        ? (isSelected ? p.textOnPill : (hoveredTab == tab ? tabColor : tabColor.opacity(0.85)))
                        : (isSelected ? .white : (hoveredTab == tab ? .white.opacity(0.9) : .white.opacity(0.6)))
                    )
                    .padding(.vertical, isLcars ? 7 : 8)
                    .padding(.horizontal, isSelected ? (isLcars ? 12 : 14) : (isLcars ? 9 : 10))
                    .background {
                        if isLcars {
                            if isSelected {
                                RoundedRectangle(cornerRadius: 4, style: .continuous)
                                    .fill(tabColor)
                                    .matchedGeometryEffect(id: "ActiveTabIndicator", in: capsuleNamespace)
                            } else {
                                RoundedRectangle(cornerRadius: 4, style: .continuous)
                                    .fill(hoveredTab == tab ? tabColor.opacity(0.22) : p.surfaceElevated)
                                    .overlay(
                                        RoundedRectangle(cornerRadius: 4, style: .continuous)
                                            .strokeBorder(tabColor.opacity(hoveredTab == tab ? 0.75 : 0.42), lineWidth: 1)
                                    )
                            }
                        } else if isSelected {
                            Capsule(style: .continuous)
                                .fill(
                                    LinearGradient(
                                        colors: [
                                            ThemeColors.accentBlue.opacity(0.70),
                                            ThemeColors.accentCyan.opacity(0.45)
                                        ],
                                        startPoint: .topLeading,
                                        endPoint: .bottomTrailing
                                    )
                                )
                                .matchedGeometryEffect(id: "ActiveTabIndicator", in: capsuleNamespace)
                                .overlay {
                                    Capsule(style: .continuous)
                                        .strokeBorder(Color.white.opacity(0.45), lineWidth: 1)
                                }
                                .shadow(color: ThemeColors.accentCyan.opacity(0.35), radius: 8, x: 0, y: 2)
                        } else if hoveredTab == tab {
                            Capsule(style: .continuous)
                                .fill(Color.white.opacity(0.08))
                        }
                    }
                    .contentShape(Capsule(style: .continuous))
                }
                .buttonStyle(.plain)
                .onHover { isHovering in
                    hoveredTab = isHovering ? tab : nil
                }
                .help("\(tab.rawValue) (⌘\(tab.shortcutNumber))")
            }
            
            if isLcars {
                UnevenRoundedRectangle(
                    topLeadingRadius: 2,
                    bottomLeadingRadius: 2,
                    bottomTrailingRadius: 16,
                    topTrailingRadius: 16,
                    style: .continuous
                )
                .fill(p.tertiary)
                .frame(width: 10, height: 30)
            }
        }
        .padding(.horizontal, isLcars ? 6 : 8)
        .padding(.vertical, isLcars ? 5 : 6)
        .background {
            if isLcars {
                Capsule(style: .continuous)
                    .fill(Color.black)
            } else {
                Capsule(style: .continuous)
                    .fill(Color.black.opacity(0.35))
                    .background(.ultraThinMaterial, in: Capsule(style: .continuous))
            }
        }
        .overlay {
            if isLcars {
                Capsule(style: .continuous)
                    .strokeBorder(p.primary.opacity(0.55), lineWidth: 1.5)
            } else {
                Capsule(style: .continuous)
                    .strokeBorder(ThemeColors.glassDarkBorder, lineWidth: 1)
            }
        }
        .shadow(color: isLcars ? .clear : Color.black.opacity(0.45), radius: isLcars ? 0 : 18, x: 0, y: isLcars ? 0 : 8)
    }
}
