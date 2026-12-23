import SwiftUI
import DailyCore
import AppKit

public struct MacOSSidebarView: View {
    @Binding public var selectedTab: NavigationTab
    @Binding public var isSidebarVisible: Bool
    @ObservedObject private var settingsService = SettingsService.shared
    
    public init(selectedTab: Binding<NavigationTab>, isSidebarVisible: Binding<Bool>) {
        self._selectedTab = selectedTab
        self._isSidebarVisible = isSidebarVisible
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
        
        VStack(alignment: .leading, spacing: isLcars ? 10 : 16) {
            headerView(skin: skin, isLcars: isLcars, p: p)
            
            if isLcars {
                Rectangle()
                    .fill(p.primary.opacity(0.35))
                    .frame(height: 2)
                    .padding(.horizontal, 12)
            } else {
                Divider()
                    .background(Color.white.opacity(0.12))
                    .padding(.horizontal, 12)
            }
            
            navigationListView(isLcars: isLcars, p: p)
            
            Spacer()

            Button {
                triggerHaptic()
                NotificationCenter.default.post(name: .dailyOpenFeedbackCapture, object: nil)
            } label: {
                HStack(spacing: 10) {
                    Image(systemName: "bubble.left.and.exclamationmark.bubble.right.fill")
                        .font(.system(size: 13, weight: .semibold))
                        .foregroundColor(isLcars ? p.textOnPill : ThemeColors.accentCyan)
                        .frame(width: 20)
                    Text(isLcars ? "FEEDBACK HUB" : "Feedback Hub")
                        .font(isLcars ? .lcars(size: 14, weight: .bold) : .system(size: 13, weight: .medium))
                        .foregroundColor(isLcars ? p.textOnPill : .white.opacity(0.9))
                    Spacer()
                    Text("⌘⇧F")
                        .font(.system(size: 10, weight: .semibold, design: .monospaced))
                        .foregroundColor(isLcars ? p.textOnPill.opacity(0.75) : ThemeColors.fgMutedDark)
                }
                .padding(.horizontal, 12)
                .padding(.vertical, 8)
                .background {
                    if isLcars {
                        UnevenRoundedRectangle(
                            topLeadingRadius: 16,
                            bottomLeadingRadius: 16,
                            bottomTrailingRadius: 3,
                            topTrailingRadius: 3,
                            style: .continuous
                        )
                        .fill(p.tertiary)
                    } else {
                        RoundedRectangle(cornerRadius: 10, style: .continuous)
                            .fill(Color.white.opacity(0.06))
                            .overlay(
                                RoundedRectangle(cornerRadius: 10, style: .continuous)
                                    .strokeBorder(ThemeColors.accentCyan.opacity(0.22), lineWidth: 1)
                            )
                    }
                }
            }
            .buttonStyle(.plain)
            .padding(.horizontal, 12)
            .help("Send Feedback (⌘⇧F)")
            
            userFooterView(isLcars: isLcars, p: p)
        }
        .frame(width: 220)
        .background {
            if isLcars {
                Color.black
            } else {
                sidebarBackground
            }
        }
        .overlay(alignment: .trailing) {
            Rectangle()
                .fill(isLcars ? p.primary.opacity(0.35) : Color.white.opacity(0.10))
                .frame(width: isLcars ? 2 : 1)
        }
    }
    
    @ViewBuilder
    private func headerView(skin: AppUISkin, isLcars: Bool, p: LCARSPalette) -> some View {
        if isLcars {
            VStack(alignment: .leading, spacing: 6) {
                HStack(spacing: 3) {
                    LCARSElbowShape(corner: .topLeft, armWidth: 20, barHeight: 20, outerRadius: 18, innerRadius: 9)
                        .fill(p.primary)
                        .frame(width: 58, height: 32)
                    
                    Rectangle()
                        .fill(p.secondary)
                        .frame(maxWidth: .infinity)
                        .frame(height: 20)
                        .frame(maxHeight: .infinity, alignment: .top)
                    
                    Button {
                        withAnimation(.spring(response: 0.3, dampingFraction: 0.8)) {
                            isSidebarVisible.toggle()
                        }
                        triggerHaptic()
                    } label: {
                        Image(systemName: "sidebar.left")
                            .font(.system(size: 11, weight: .bold))
                            .foregroundColor(p.textOnPill)
                            .frame(width: 28, height: 20)
                            .background(p.tertiary)
                    }
                    .buttonStyle(.plain)
                    .frame(maxHeight: .infinity, alignment: .top)
                    .help("Collapse Sidebar (⌘S)")
                }
                .padding(.top, 30)
                .padding(.horizontal, 10)
                
                HStack(spacing: 6) {
                    Rectangle().fill(p.primary).frame(width: 20, height: 18)
                    Text("DAYONE // \(skin.shortTag)")
                        .font(.lcars(size: 17, weight: .bold))
                        .foregroundColor(p.primary)
                        .lineLimit(1)
                    Spacer()
                }
                .padding(.horizontal, 10)
            }
        } else {
            HStack(spacing: 10) {
                ZStack {
                    Circle()
                        .fill(
                            RadialGradient(
                                colors: [ThemeColors.accentCyan.opacity(0.4), ThemeColors.accentBlue.opacity(0.1), Color.clear],
                                center: .center,
                                startRadius: 2,
                                endRadius: 18
                            )
                        )
                        .frame(width: 32, height: 32)
                    
                    Image(systemName: "sparkles")
                        .font(.system(size: 16, weight: .bold))
                        .foregroundStyle(
                            LinearGradient(
                                colors: [ThemeColors.accentCyan, ThemeColors.accentBlue],
                                startPoint: .topLeading,
                                endPoint: .bottomTrailing
                            )
                        )
                }
                
                Text("DayOne")
                    .font(.system(size: 17, weight: .bold, design: .rounded))
                    .foregroundColor(.white)
                
                Spacer()
                
                Button {
                    withAnimation(.spring(response: 0.3, dampingFraction: 0.8)) {
                        isSidebarVisible.toggle()
                    }
                    triggerHaptic()
                } label: {
                    Image(systemName: "sidebar.left")
                        .font(.system(size: 14, weight: .medium))
                        .foregroundColor(Color.white.opacity(0.7))
                        .padding(6)
                        .background(Color.white.opacity(0.08), in: Circle())
                }
                .buttonStyle(.plain)
                .help("Collapse Sidebar (⌘S)")
            }
            .padding(.horizontal, 16)
            .padding(.top, 28)
        }
    }
    
    @ViewBuilder
    private func navigationListView(isLcars: Bool, p: LCARSPalette) -> some View {
        let tabs = NavigationTab.allNavTabs.filter { $0 != .positron || settingsService.settings.positronEnabled }
        ScrollView(.vertical, showsIndicators: false) {
            VStack(spacing: isLcars ? 3 : 4) {
                ForEach(Array(tabs.enumerated()), id: \.element.id) { idx, tab in
                    sidebarItem(for: tab, index: idx, isLcars: isLcars, p: p)
                }
            }
            .padding(.horizontal, 10)
        }
    }
    
    @ViewBuilder
    private func userFooterView(isLcars: Bool, p: LCARSPalette) -> some View {
        if let user = AuthService.shared.currentUser {
            HStack(spacing: 10) {
                Circle()
                    .fill(
                        isLcars
                        ? LinearGradient(colors: [p.secondary, p.primary], startPoint: .topLeading, endPoint: .bottomTrailing)
                        : LinearGradient(colors: [ThemeColors.accentBlue, ThemeColors.accentCyan], startPoint: .topLeading, endPoint: .bottomTrailing)
                    )
                    .frame(width: 28, height: 28)
                    .overlay {
                        Text(String((user.fullName ?? user.email ?? "U").prefix(1)).uppercased())
                            .font(isLcars ? .lcars(size: 13, weight: .bold) : .system(size: 12, weight: .bold))
                            .foregroundColor(isLcars ? p.textOnPill : .white)
                    }
                
                VStack(alignment: .leading, spacing: 2) {
                    Text(isLcars ? (user.fullName ?? "USER").uppercased() : (user.fullName ?? "User"))
                        .font(isLcars ? .lcars(size: 13, weight: .bold) : .system(size: 12, weight: .semibold))
                        .foregroundColor(isLcars ? p.textPrimary : .white)
                        .lineLimit(1)
                    
                    if let email = user.email, !email.isEmpty {
                        Text(email)
                            .font(.system(size: 10, weight: .regular))
                            .foregroundColor(isLcars ? p.textMuted : ThemeColors.fgMutedDark)
                            .lineLimit(1)
                    }
                }
                
                Spacer()
            }
            .padding(10)
            .background {
                if isLcars {
                    UnevenRoundedRectangle(
                        topLeadingRadius: 3,
                        bottomLeadingRadius: 16,
                        bottomTrailingRadius: 3,
                        topTrailingRadius: 3,
                        style: .continuous
                    )
                    .fill(p.surfaceElevated)
                    .overlay(
                        UnevenRoundedRectangle(
                            topLeadingRadius: 3,
                            bottomLeadingRadius: 16,
                            bottomTrailingRadius: 3,
                            topTrailingRadius: 3,
                            style: .continuous
                        )
                        .strokeBorder(p.quaternary.opacity(0.45), lineWidth: 1)
                    )
                } else {
                    RoundedRectangle(cornerRadius: 10, style: .continuous)
                        .fill(Color.white.opacity(0.06))
                }
            }
            .padding(.horizontal, 12)
            .padding(.bottom, 14)
        }
    }
    
    @ViewBuilder
    private var sidebarBackground: some View {
        RoundedRectangle(cornerRadius: 0)
            .fill(ThemeColors.panelSurface.opacity(0.85))
            .background(.ultraThinMaterial)
    }
    
    @ViewBuilder
    private func sidebarItem(for tab: NavigationTab, index: Int, isLcars: Bool, p: LCARSPalette) -> some View {
        let isSelected = selectedTab == tab
        let pillColor = p.pillColor(forIndex: index)
        Button {
            withAnimation(.spring(response: 0.3, dampingFraction: 0.75)) {
                selectedTab = tab
            }
            triggerHaptic()
        } label: {
            if isLcars {
                HStack(spacing: 8) {
                    Text(String(format: "%02d", index + 1))
                        .font(.lcarsNumeric(size: 11, weight: .bold))
                        .foregroundColor(isSelected ? p.textOnPill.opacity(0.85) : pillColor)
                        .frame(width: 18, alignment: .trailing)

                    Image(systemName: tab.iconName)
                        .font(.system(size: 12, weight: .bold))
                        .foregroundColor(isSelected ? p.textOnPill : pillColor)
                        .frame(width: 18, alignment: .center)
                    
                    Text(tab == .poesis ? "PERSONAL LOG" : tab.rawValue.uppercased())
                        .font(.lcars(size: 14, weight: .bold))
                        .foregroundColor(isSelected ? p.textOnPill : p.textPrimary)
                        .lineLimit(1)
                    
                    Spacer()
                    
                    Text("⌘\(tab.shortcutNumber)")
                        .font(.system(size: 9.5, weight: .semibold, design: .monospaced))
                        .foregroundColor(isSelected ? p.textOnPill.opacity(0.75) : p.textMuted.opacity(0.75))
                }
                .padding(.vertical, 7)
                .padding(.horizontal, 10)
                .background {
                    UnevenRoundedRectangle(
                        topLeadingRadius: 14,
                        bottomLeadingRadius: 14,
                        bottomTrailingRadius: 2,
                        topTrailingRadius: 2,
                        style: .continuous
                    )
                    .fill(isSelected ? pillColor : p.surfaceElevated)
                    .overlay(alignment: .leading) {
                        if !isSelected {
                            UnevenRoundedRectangle(
                                topLeadingRadius: 14,
                                bottomLeadingRadius: 14,
                                bottomTrailingRadius: 0,
                                topTrailingRadius: 0,
                                style: .continuous
                            )
                            .fill(pillColor)
                            .frame(width: 6)
                        }
                    }
                }
                .contentShape(Rectangle())
            } else {
                HStack(spacing: 10) {
                    Image(systemName: tab.iconName)
                        .font(.system(size: 15, weight: .semibold))
                        .foregroundColor(isSelected ? ThemeColors.accentCyan : Color.white.opacity(0.7))
                        .frame(width: 22, alignment: .center)
                    
                    Text(tab.rawValue)
                        .font(.system(size: 13, weight: isSelected ? .bold : .medium))
                        .foregroundColor(isSelected ? .white : Color.white.opacity(0.8))
                    
                    Spacer()
                    
                    Text("⌘\(tab.shortcutNumber)")
                        .font(.system(size: 10, weight: .semibold, design: .monospaced))
                        .foregroundColor(Color.white.opacity(0.35))
                        .padding(.horizontal, 5)
                        .padding(.vertical, 2)
                        .background(Color.white.opacity(0.06), in: RoundedRectangle(cornerRadius: 4))
                }
                .padding(.vertical, 8)
                .padding(.horizontal, 10)
                .background {
                    if isSelected {
                        RoundedRectangle(cornerRadius: 8, style: .continuous)
                            .fill(
                                LinearGradient(
                                    colors: [ThemeColors.accentBlue.opacity(0.35), ThemeColors.accentCyan.opacity(0.2)],
                                    startPoint: .leading,
                                    endPoint: .trailing
                                )
                            )
                            .overlay {
                                RoundedRectangle(cornerRadius: 8, style: .continuous)
                                    .strokeBorder(ThemeColors.accentCyan.opacity(0.4), lineWidth: 1)
                            }
                    }
                }
                .contentShape(Rectangle())
            }
        }
        .buttonStyle(.plain)
    }
}
