import SwiftUI
import DailyCore
#if canImport(UIKit)
import UIKit
#endif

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
    
    public static let primaryTabs: [NavigationTab] = [.dashboard, .finances, .tagdos, .health, .habits]
}

public extension Notification.Name {
    static let dailySelectTab = Notification.Name("dailySelectTab")
}

/// Floating Liquid Glass navigation capsule anchored at the bottom of the viewport.
public struct FloatingGlassCapsule: View {
    @Binding public var selectedTab: NavigationTab
    @Namespace private var capsuleNamespace
    @ObservedObject private var settingsService = SettingsService.shared
    
    @State private var dragStartTab: NavigationTab? = nil
    @State private var totalCapsuleWidth: CGFloat = 0
    
    public init(selectedTab: Binding<NavigationTab>) {
        self._selectedTab = selectedTab
    }
    
    private func triggerHaptic() {
        LCARSSoundEngine.shared.play(.tab)
        if settingsService.settings.hapticsEnabled {
            #if canImport(UIKit)
            UIImpactFeedbackGenerator(style: .medium).impactOccurred()
            #endif
        }
    }
    
    public var body: some View {
        let skin = settingsService.settings.uiSkin
        let isLcars = skin.isLcars
        let isDockedRail = isLcars && settingsService.settings.lcarsDockedRailEnabled
        let p = LCARSPalette.forSkin(skin)
        
        if isDockedRail {
            dockedPaddRail(p: p)
        } else {
        HStack(spacing: isLcars ? 4 : 8) {
            if isLcars {
                UnevenRoundedRectangle(
                    topLeadingRadius: 16,
                    bottomLeadingRadius: 16,
                    bottomTrailingRadius: 2,
                    topTrailingRadius: 2,
                    style: .continuous
                )
                .fill(p.secondary)
                .frame(width: 10, height: 32)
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
                            .font(.system(size: isLcars ? 13 : 14, weight: .semibold))
                        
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
                        ? (isSelected ? p.textOnPill : tabColor)
                        : (isSelected ? .white : .white.opacity(0.6))
                    )
                    .padding(.vertical, isLcars ? 8 : 9)
                    .padding(.horizontal, isSelected ? (isLcars ? 12 : 14) : (isLcars ? 9 : 10))
                    .background {
                        if isLcars {
                            if isSelected {
                                RoundedRectangle(cornerRadius: 4, style: .continuous)
                                    .fill(tabColor)
                                    .matchedGeometryEffect(id: "ActiveTabIndicator", in: capsuleNamespace)
                            } else {
                                RoundedRectangle(cornerRadius: 4, style: .continuous)
                                    .fill(p.surfaceElevated)
                                    .overlay(
                                        RoundedRectangle(cornerRadius: 4, style: .continuous)
                                            .strokeBorder(tabColor.opacity(0.42), lineWidth: 1)
                                    )
                            }
                        } else if isSelected {
                            Capsule(style: .continuous)
                                .fill(
                                    LinearGradient(
                                        colors: [
                                            ThemeColors.accentBlue.opacity(0.65),
                                            ThemeColors.accentCyan.opacity(0.4)
                                        ],
                                        startPoint: .topLeading,
                                        endPoint: .bottomTrailing
                                    )
                                )
                                .matchedGeometryEffect(id: "ActiveTabIndicator", in: capsuleNamespace)
                                .overlay {
                                    Capsule(style: .continuous)
                                        .strokeBorder(Color.white.opacity(0.4), lineWidth: 1)
                                }
                                .shadow(color: ThemeColors.accentCyan.opacity(0.3), radius: 8, x: 0, y: 2)
                        }
                    }
                }
                .buttonStyle(.plain)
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
                .frame(width: 10, height: 32)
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
                    .fill(Color.white.opacity(0.12))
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
        .shadow(color: isLcars ? .clear : Color.black.opacity(0.4), radius: isLcars ? 0 : 18, x: 0, y: isLcars ? 0 : 8)
        .background(
            GeometryReader { geo in
                Color.clear.preference(key: CapsuleWidthKey.self, value: geo.size.width)
            }
        )
        .onPreferenceChange(CapsuleWidthKey.self) { newWidth in
            totalCapsuleWidth = newWidth
        }
        .simultaneousGesture(
            DragGesture(minimumDistance: 8)
                .onChanged { value in
                    if dragStartTab == nil {
                        dragStartTab = selectedTab
                    }
                    
                    let tabs = NavigationTab.primaryTabs
                    let tabCount = tabs.count
                    guard tabCount > 0 else { return }
                    
                    let targetIndex: Int
                    if totalCapsuleWidth > 60 {
                        let segmentWidth = totalCapsuleWidth / CGFloat(tabCount)
                        let rawIndex = Int(value.location.x / segmentWidth)
                        targetIndex = max(0, min(tabCount - 1, rawIndex))
                    } else if let startTab = dragStartTab, let startIndex = tabs.firstIndex(of: startTab) {
                        let step = Int(round(value.translation.width / 35.0))
                        targetIndex = max(0, min(tabCount - 1, startIndex + step))
                    } else {
                        return
                    }
                    
                    let newTab = tabs[targetIndex]
                    if newTab != selectedTab {
                        triggerHaptic()
                        withAnimation(.spring(response: 0.35, dampingFraction: 0.75)) {
                            selectedTab = newTab
                        }
                    }
                }
                .onEnded { value in
                    let tabs = NavigationTab.primaryTabs
                    let tabCount = tabs.count
                    
                    // Quick flick / swipe detection when scrub didn't change tab
                    let flickVelocity = value.predictedEndTranslation.width - value.translation.width
                    if let startTab = dragStartTab, let startIndex = tabs.firstIndex(of: startTab), selectedTab == startTab {
                        var targetIndex = startIndex
                        if value.translation.width > 20 || flickVelocity > 45 {
                            targetIndex = min(tabCount - 1, startIndex + 1)
                        } else if value.translation.width < -20 || flickVelocity < -45 {
                            targetIndex = max(0, startIndex - 1)
                        }
                        
                        let targetTab = tabs[targetIndex]
                        if targetTab != selectedTab {
                            triggerHaptic()
                            withAnimation(.spring(response: 0.35, dampingFraction: 0.75)) {
                                selectedTab = targetTab
                            }
                        }
                    }
                    
                    dragStartTab = nil
                }
        )
        }
    }
    
    @ViewBuilder
    private func dockedPaddRail(p: LCARSPalette) -> some View {
        let tabs = NavigationTab.primaryTabs
        VStack(spacing: 3) {
            HStack(spacing: 3) {
                Capsule().fill(p.primary).frame(width: 28, height: 3)
                Rectangle().fill(p.secondary).frame(height: 3)
                Rectangle().fill(p.tertiary).frame(width: 22, height: 3)
                Capsule().fill(p.quaternary).frame(width: 14, height: 3)
            }
            .padding(.horizontal, 6)
            
            HStack(spacing: 3) {
                ForEach(Array(tabs.enumerated()), id: \.element.id) { idx, tab in
                    let isSelected = selectedTab == tab
                    let isFirst = idx == 0
                    let isLast = idx == tabs.count - 1
                    let tabColor = p.pillColor(forIndex: idx)
                    Button {
                        withAnimation(.spring(response: 0.28, dampingFraction: 0.82)) {
                            selectedTab = tab
                        }
                        triggerHaptic()
                    } label: {
                        VStack(spacing: 2) {
                            Image(systemName: tab.iconName)
                                .font(.system(size: 12, weight: .bold))
                            Text("\(String(format: "%02d", idx + 1)) \(tab.rawValue.uppercased())")
                                .font(.lcars(size: 9.5, weight: .bold))
                                .lineLimit(1)
                                .minimumScaleFactor(0.7)
                        }
                        .foregroundColor(isSelected ? p.textOnPill : tabColor)
                        .frame(maxWidth: .infinity)
                        .padding(.vertical, 7)
                        .padding(.horizontal, 2)
                        .background {
                            UnevenRoundedRectangle(
                                topLeadingRadius: isFirst ? 12 : 2,
                                bottomLeadingRadius: isFirst ? 12 : 2,
                                bottomTrailingRadius: isLast ? 12 : 2,
                                topTrailingRadius: isLast ? 12 : 2,
                                style: .continuous
                            )
                            .fill(isSelected ? tabColor : p.surfaceElevated)
                            .overlay(alignment: .bottom) {
                                if !isSelected {
                                    Rectangle()
                                        .fill(tabColor)
                                        .frame(height: 2)
                                }
                            }
                        }
                    }
                    .buttonStyle(.plain)
                }
            }
            .padding(.horizontal, 6)
        }
        .padding(.vertical, 5)
        .background(Color.black)
        .overlay(
            RoundedRectangle(cornerRadius: 14, style: .continuous)
                .strokeBorder(p.primary.opacity(0.35), lineWidth: 1)
        )
        .padding(.horizontal, 6)
    }
}

private struct CapsuleWidthKey: PreferenceKey {
    static var defaultValue: CGFloat = 0
    static func reduce(value: inout CGFloat, nextValue: () -> CGFloat) {
        value = nextValue()
    }
}
