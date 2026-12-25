import SwiftUI
import DailyCore
import AppKit

public struct RootView: View {
    @ObservedObject private var authService = AuthService.shared
    @ObservedObject private var settingsService = SettingsService.shared
    @ObservedObject private var constellation = OrbitConstellationService.shared
    @ObservedObject private var feedbackService = FeedbackService.shared
    @State private var selectedTab: NavigationTab = .dashboard
    @State private var isConstellationPopoverPresented: Bool = false
    @AppStorage("useDesktopSidebar") private var isSidebarVisible: Bool = false
    @AppStorage("useDualPaneWorkspace") private var isDualPaneEnabled: Bool = true
    @State private var isReadingArticleInNews: Bool = false
    @State private var isNavCapsuleExpandedWhileReading: Bool = false
    @State private var isHoveringNavBubble: Bool = false
    @State private var isPrismFullResearchMode: Bool = false
    @State private var isPoesisFullStudioMode: Bool = false
    @State private var showFeedbackCaptureSheet: Bool = false
    @State private var feedbackCaptureModuleOverride: FeedbackModule? = nil
    @State private var suggestedFeedbackSnapshot: Data? = nil
    @State private var showFeedbackUserHubSheet: Bool = false
    @State private var feedbackUserHubTab: FeedbackUserHubTab = .myFeedback
    @State private var showFeedbackAdminSheet: Bool = false
    @Environment(\.openWindow) private var openWindow
    @Environment(\.dismissWindow) private var dismissWindow
    
    public init() {
        let args = ProcessInfo.processInfo.arguments
        if args.contains("-startTabCosmos") {
            self._selectedTab = State(initialValue: .cosmos)
        } else if args.contains("-startTabPrism") {
            self._selectedTab = State(initialValue: .prism)
        } else if args.contains("-startTabPositron") {
            self._selectedTab = State(initialValue: .positron)
        } else if args.contains("-startTabNews") {
            self._selectedTab = State(initialValue: .news)
        } else if args.contains("-startTabSettings") {
            self._selectedTab = State(initialValue: .settings)
        } else if args.contains("-startTabHabits") {
            self._selectedTab = State(initialValue: .habits)
        } else if args.contains("-startTabHealth") {
            self._selectedTab = State(initialValue: .health)
        } else if args.contains("-startTabFinances") {
            self._selectedTab = State(initialValue: .finances)
        } else if args.contains("-startTabTagdos") {
            self._selectedTab = State(initialValue: .tagdos)
        }
    }
    
    public var body: some View {
        Group {
            switch authService.sessionState {
            case .initializing:
                if settingsService.settings.uiSkin.isLcars {
                    let p = ThemeColors.lcarsPalette
                    let lcarsLogoName = settingsService.settings.uiSkin == .lcarsPicard ? "AppLogoLcarsPicard" : "AppLogoLcarsClassic"
                    ZStack {
                        Color.black.ignoresSafeArea()
                        VStack(spacing: 20) {
                            Image(lcarsLogoName)
                                .resizable()
                                .scaledToFit()
                                .frame(width: 96, height: 96)
                                .clipShape(RoundedRectangle(cornerRadius: 22, style: .continuous))
                                .overlay(
                                    RoundedRectangle(cornerRadius: 22, style: .continuous)
                                        .strokeBorder(p.primary.opacity(0.75), lineWidth: 1.5)
                                )
                            
                            LCARSSegmentedRule(
                                palette: p,
                                height: 18,
                                label: "LCARS // INITIALIZING · \(LCARSStardate.string())",
                                rightEndCap: true
                            )
                            .frame(maxWidth: 420)
                            
                            Text("DAYONE")
                                .font(.lcars(size: 40, weight: .bold))
                                .tracking(3.0)
                                .foregroundColor(p.textBright)
                            
                            Text(LCARSStardate.string())
                                .font(.lcarsNumeric(size: 12, weight: .medium))
                                .foregroundColor(p.primary)
                            
                            ProgressView()
                                .tint(p.primary)
                                .scaleEffect(1.1)
                        }
                    }
                } else {
                    LiquidGlassBackground {
                        VStack(spacing: 24) {
                            Image("LaunchLogo")
                                .resizable()
                                .scaledToFit()
                                .frame(width: 100, height: 100)
                                .shadow(color: ThemeColors.accentCyan.opacity(0.35), radius: 24, x: 0, y: 6)
                            
                            ProgressView()
                                .tint(ThemeColors.accentCyan)
                                .scaleEffect(1.1)
                        }
                    }
                }
                
            case .unauthenticated:
                LoginView()
                    .transition(.asymmetric(
                        insertion: .opacity.combined(with: .scale(scale: 0.96)),
                        removal: .opacity.combined(with: .scale(scale: 1.04))
                    ))
                
            case .authenticated, .guest:
                LiquidGlassBackground {
                    HStack(spacing: 0) {
                        // Optional Desktop Sidebar
                        if isSidebarVisible {
                            MacOSSidebarView(selectedTab: $selectedTab, isSidebarVisible: $isSidebarVisible)
                                .transition(.move(edge: .leading).combined(with: .opacity))
                        }
                        
                        // Main Workspace Area (Full-surface Observatory when Cosmos is active or Prism Full Research Split is toggled, otherwise Dual-Pane or Single-Column)
                        VStack(spacing: 0) {
                            if settingsService.settings.uiSkin.isLcars && selectedTab != .cosmos {
                                lcarsTopTelemetryBar
                            }
                            
                            ZStack(alignment: .top) {
                                if isDualPaneEnabled && selectedTab != .cosmos && selectedTab != .positron && !(selectedTab == .prism && isPrismFullResearchMode) && !(selectedTab == .poesis && isPoesisFullStudioMode) {
                                    dualPaneWorkspaceView
                                } else {
                                    singleColumnView
                                }

                                ConstellationHandoffBanner { url, title in
                                    PrismStore.shared.requestOpenInPrism(url: url, title: title, openInNewTab: true)
                                    switchTab(.prism)
                                }
                                .padding(.top, 10)
                            }
                        }
                    }
                }
                .onChange(of: selectedTab) { _, newTab in
                    LCARSSoundEngine.shared.play(newTab == .dashboard ? .back : .tab)
                }
                .transition(.asymmetric(
                    insertion: .opacity.combined(with: .scale(scale: 1.03)),
                    removal: .opacity.combined(with: .scale(scale: 0.97))
                ))
            }
        }
        .toolbar {
            ToolbarItem(placement: .navigation) {
                HStack(spacing: 8) {
                    Button {
                        LCARSSoundEngine.shared.play(.tap)
                        withAnimation(.spring(response: 0.35, dampingFraction: 0.8)) {
                            isSidebarVisible.toggle()
                        }
                        NSHapticFeedbackManager.defaultPerformer.perform(.generic, performanceTime: .now)
                    } label: {
                        Image(systemName: "sidebar.left")
                            .font(.system(size: 13, weight: .semibold))
                    }
                    .help(isSidebarVisible ? "Hide Sidebar (⌘S)" : "Show Sidebar (⌘S)")
                    
                    // Dual-Pane Workspace Toggle Button
                    Button {
                        toggleDualPane()
                    } label: {
                        Image(systemName: isDualPaneEnabled ? "rectangle.split.2x1.fill" : "rectangle.split.2x1")
                            .font(.system(size: 13, weight: .semibold))
                            .foregroundColor(isDualPaneEnabled ? ThemeColors.accentCyan : .white.opacity(0.85))
                    }
                    .help(isDualPaneEnabled ? "Switch to Single-Column Mode (⌘D)" : "Expand to Dual-Pane Co-Pilot Workspace (⌘D)")

                    // Orbit Constellation Mesh Popover Button
                    Button {
                        LCARSSoundEngine.shared.play(.tap)
                        NSHapticFeedbackManager.defaultPerformer.perform(.generic, performanceTime: .now)
                        isConstellationPopoverPresented.toggle()
                    } label: {
                        HStack(spacing: 4) {
                            Image(systemName: "dot.radiowaves.left.and.right")
                                .font(.system(size: 12, weight: .semibold))
                                .foregroundColor(constellation.isConnected ? ThemeColors.accentCyan : .white.opacity(0.65))
                            let onlineCount = constellation.devices.filter(\.isOnline).count
                            if onlineCount > 0 {
                                Text("\(onlineCount)")
                                    .font(.system(size: 10.5, weight: .bold, design: .rounded))
                                    .foregroundColor(.white.opacity(0.9))
                            }
                            if !constellation.incomingDrops.isEmpty {
                                Text("· \(constellation.incomingDrops.count)")
                                    .font(.system(size: 10, weight: .bold, design: .rounded))
                                    .foregroundColor(ThemeColors.accentCyan)
                            }
                        }
                    }
                    .help("Orbit Constellation (Fleet Presence & Continuity)")
                    .popover(isPresented: $isConstellationPopoverPresented, arrowEdge: .bottom) {
                        ConstellationPopoverView { tab in
                            isConstellationPopoverPresented = false
                            switchTab(tab)
                        }
                    }

                    Button {
                        NSHapticFeedbackManager.defaultPerformer.perform(.generic, performanceTime: .now)
                        openQuickFeedbackCapture(moduleOverride: nil)
                    } label: {
                        Image(systemName: "exclamationmark.bubble")
                            .font(.system(size: 12.5, weight: .semibold))
                            .foregroundColor(.white.opacity(0.8))
                    }
                    .help("Send Feedback (⌘⇧F)")
                }
            }
        }
        .configureMacOSWindow(minWidth: 440, minHeight: 650)
        .animation(.easeInOut(duration: 0.3), value: authService.sessionState.isAuthenticatedOrGuest)
        // Global Keyboard Navigation Shortcuts (⌘1 - ⌘7, ⌘,, ⌘S, ⌘R)
        .background {
            Group {
                Button("") { switchTab(.dashboard) }.keyboardShortcut("1", modifiers: .command)
                Button("") { switchTab(.finances) }.keyboardShortcut("2", modifiers: .command)
                Button("") { switchTab(.tagdos) }.keyboardShortcut("3", modifiers: .command)
                Button("") { switchTab(.poesis) }.keyboardShortcut("l", modifiers: [.command, .shift])
                Button("") { switchTab(.health) }.keyboardShortcut("4", modifiers: .command)
                Button("") { switchTab(.habits) }.keyboardShortcut("5", modifiers: .command)
                Button("") { switchTab(.weather) }.keyboardShortcut("6", modifiers: .command)
                Button("") { switchTab(.news) }.keyboardShortcut("7", modifiers: .command)
                Button("") { switchTab(.cosmos) }.keyboardShortcut("8", modifiers: .command)
                Button("") { switchTab(.prism) }.keyboardShortcut("9", modifiers: .command)
                Button("") {
                    if SettingsService.shared.settings.positronEnabled {
                        switchTab(.positron)
                    }
                }.keyboardShortcut("p", modifiers: [.command, .shift])
                Button("") { MacOSWindowManager.shared.activateGlanceWindow() }.keyboardShortcut("0", modifiers: .command)
                Button("") { switchTab(.settings) }.keyboardShortcut(",", modifiers: .command)
                Button("") {
                    withAnimation(.spring(response: 0.35, dampingFraction: 0.8)) {
                        isSidebarVisible.toggle()
                    }
                }.keyboardShortcut("s", modifiers: .command)
                Button("") { toggleDualPane() }.keyboardShortcut("d", modifiers: .command)
                Button("") {
                    if isDualPaneEnabled && selectedTab != .dashboard {
                        switchTab(.dashboard)
                    }
                }.keyboardShortcut(.escape, modifiers: [])
                Button("") {
                    Task { @MainActor in
                        NSHapticFeedbackManager.defaultPerformer.perform(.generic, performanceTime: .now)
                        HabitsService.shared.reloadFromLocalStorage()
                        Task { @MainActor in
                            await NewsService.shared.loadFeed(NewsService.shared.selectedFeed, forceRefresh: true)
                        }
                        async let w: () = WeatherService.shared.refreshWeather(force: true)
                        async let h: () = HealthDataService.shared.loadDataForSelectedDate(forceRefresh: true)
                        async let hab: () = HabitsService.shared.loadDataForSelectedDate(forceRefresh: true)
                        async let f: () = FinanceService.shared.loadFinanceData(forceRefresh: true)
                        async let s: () = SavedArticlesService.shared.syncWithSupabase()
                        async let p: () = PrismStore.shared.syncWithSupabase(forceFullPull: true)
                        _ = await (w, h, hab, f, s, p)
                    }
                }.keyboardShortcut("r", modifiers: .command)
                Button("") {
                    openQuickFeedbackCapture(moduleOverride: nil)
                }.keyboardShortcut("f", modifiers: [.command, .shift])
            }
            .opacity(0)
            .allowsHitTesting(false)
        }
        // Deep Links Handling
        .onOpenURL { url in
            let fullPath = "\(url.host ?? "")/\(url.path)".trimmingCharacters(in: CharacterSet(charactersIn: "/")).lowercased()
            withAnimation(.spring(response: 0.35, dampingFraction: 0.75)) {
                if fullPath.contains("glance") {
                    openWindow(id: "glance")
                } else if fullPath.contains("bubble") || fullPath.contains("water") {
                    selectedTab = .habits
                    HabitsService.shared.activeHabit = .water
                } else if fullPath.contains("smoke") {
                    selectedTab = .habits
                    HabitsService.shared.activeHabit = .smokes
                } else if fullPath.contains("money") {
                    selectedTab = .finances
                    FinanceService.shared.activeSubTab = .money
                } else if fullPath.contains("stock") {
                    selectedTab = .finances
                    FinanceService.shared.activeSubTab = .stocks
                } else if fullPath.contains("world") {
                    selectedTab = .finances
                    FinanceService.shared.activeSubTab = .world
                } else if fullPath.contains("sleep") {
                    selectedTab = .health
                    HealthDataService.shared.activeSubTab = .sleep
                } else if fullPath.contains("stress") {
                    selectedTab = .health
                    HealthDataService.shared.activeSubTab = .stress
                } else if fullPath.contains("tagdos") {
                    TagdosStore.shared.handleDeepLink(url: url)
                    selectedTab = .tagdos
                } else if fullPath.contains("poesis") || fullPath.contains("personal-log") {
                    if let comps = URLComponents(url: url, resolvingAgainstBaseURL: false) {
                        let qMap = Dictionary(uniqueKeysWithValues: (comps.queryItems ?? []).compactMap { item in
                            item.value.map { (item.name, $0) }
                        })
                        if let idStr = qMap["entryId"], let uuid = UUID(uuidString: idStr) {
                            PoesisStore.shared.pendingOpenEntryId = uuid
                        }
                        if qMap["action"] == "dictate" {
                            PoesisStore.shared.pendingStartDictation = true
                        }
                    }
                    selectedTab = .poesis
                } else if fullPath.contains("cosmos") || fullPath.contains("sky") || fullPath.contains("astronomy") {
                    selectedTab = .cosmos
                } else if fullPath.contains("prism") || fullPath.contains("web") {
                    if let comps = URLComponents(url: url, resolvingAgainstBaseURL: false),
                       let targetUrl = comps.queryItems?.first(where: { $0.name == "url" })?.value,
                       !targetUrl.isEmpty {
                        PrismStore.shared.requestOpenInPrism(url: targetUrl)
                    }
                    selectedTab = .prism
                } else if fullPath.contains("positron") {
                    if let comps = URLComponents(url: url, resolvingAgainstBaseURL: false),
                       let qItems = comps.queryItems {
                        let qToken = qItems.first(where: { $0.name == "token" })?.value?.trimmingCharacters(in: .whitespacesAndNewlines) ?? ""
                        let qURL = qItems.first(where: { $0.name == "url" })?.value?.trimmingCharacters(in: .whitespacesAndNewlines) ?? ""
                        let qPrompt = qItems.first(where: { $0.name == "prompt" })?.value?.trimmingCharacters(in: .whitespacesAndNewlines) ?? ""
                        let qContext = qItems.first(where: { $0.name == "context" })?.value?.trimmingCharacters(in: .whitespacesAndNewlines)
                        if !qPrompt.isEmpty {
                            PositronStore.shared.stageDraft(prompt: qPrompt, contextLabel: qContext)
                        }
                        if !qToken.isEmpty {
                            SettingsService.shared.update {
                                $0.positronEnabled = true
                                $0.positronDaemonURL = qURL.isEmpty ? "http://127.0.0.1:19850" : qURL
                                $0.positronDaemonToken = qToken
                            }
                            Task { @MainActor in
                                await PositronStore.shared.refresh(forceQuotaRefresh: true)
                            }
                        }
                    }
                    selectedTab = .positron
                } else if fullPath.contains("summary") || fullPath.contains("briefing") {
                    selectedTab = .dashboard
                    Task { @MainActor in
                        try? await Task.sleep(nanoseconds: 120_000_000)
                        SmartBriefingService.shared.isBriefingPresented = true
                    }
                } else {
                    switch fullPath {
                    case "dashboard": selectedTab = .dashboard
                    case "weather": selectedTab = .weather
                    case "cosmos": selectedTab = .cosmos
                    case "news": selectedTab = .news
                    case "prism": selectedTab = .prism
                    case "positron": selectedTab = .positron
                    case "health": selectedTab = .health
                    case "habits": selectedTab = .habits
                    case "finances": selectedTab = .finances
                    case "tagdos": selectedTab = .tagdos
                    case "settings": selectedTab = .settings
                    default: break
                    }
                }
            }
        }
        .onAppear {
            MacOSWindowManager.shared.openWindowAction = openWindow
            MacOSWindowManager.shared.dismissWindowAction = dismissWindow
            _ = OrbitMultiCamFrameStore.shared
            if authService.isAuthenticated {
                Task { await FeedbackService.shared.refreshAdminStatus() }
            }
        }
        .onChange(of: constellation.isMultiCamDirectorPresented) { _, presented in
            if presented {
                OrbitMultiCamWindowController.shared.openOrFocus()
            } else {
                OrbitMultiCamWindowController.shared.close()
            }
        }
        .onChange(of: authService.isAuthenticated) { _, isAuth in
            if isAuth {
                Task { await FeedbackService.shared.refreshAdminStatus(force: true) }
            } else {
                FeedbackService.shared.resetOnSignOut()
            }
        }
        .onReceive(NotificationCenter.default.publisher(for: .dailyOpenFeedbackCapture)) { notification in
            openQuickFeedbackCapture(moduleOverride: notification.object as? FeedbackModule)
        }
        .sheet(isPresented: $showFeedbackCaptureSheet) {
            FeedbackQuickCaptureSheet(
                initialModule: feedbackCaptureModuleOverride ?? feedbackModule(for: selectedTab),
                suggestedSnapshotData: suggestedFeedbackSnapshot
            )
        }
        .sheet(isPresented: $showFeedbackUserHubSheet) {
            FeedbackHubUserSheet(initialTab: feedbackUserHubTab)
        }
        .sheet(isPresented: $showFeedbackAdminSheet) {
            FeedbackAdminConsoleView()
        }
        .onReceive(NotificationCenter.default.publisher(for: .dailySelectTab)) { notification in
            if let tab = notification.object as? NavigationTab {
                withAnimation(.spring(response: 0.35, dampingFraction: 0.75)) {
                    selectedTab = tab
                }
            }
        }
        .onReceive(NotificationCenter.default.publisher(for: .orbitConstellationNavigate)) { notification in
            if let module = (notification.userInfo?["module"] as? String)?.lowercased() {
                let mapped: NavigationTab? = switch module {
                case "dashboard": .dashboard
                case "finances", "money": .finances
                case "tagdos", "notes": .tagdos
                case "health": .health
                case "habits": .habits
                case "weather": .weather
                case "cosmos": .cosmos
                case "news": .news
                case "prism": .prism
                case "positron": .positron
                case "settings": .settings
                default: nil
                }
                if let mapped {
                    switchTab(mapped)
                    MacOSWindowManager.shared.activateMainWindow(selectingTab: mapped)
                }
            }
        }
        .onReceive(TagdosStore.shared.$pendingNavigation) { target in
            if target != nil && selectedTab != .tagdos {
                withAnimation(.spring(response: 0.35, dampingFraction: 0.75)) {
                    selectedTab = .tagdos
                }
            }
        }
        .onChange(of: isReadingArticleInNews) { _, isReading in
            if !isReading {
                withAnimation(.spring(response: 0.35, dampingFraction: 0.8)) {
                    isNavCapsuleExpandedWhileReading = false
                }
            }
        }
        .onChange(of: selectedTab) { _, newTab in
            if newTab != .news {
                isNavCapsuleExpandedWhileReading = false
            }
            if newTab != .prism {
                isPrismFullResearchMode = false
            }
            if newTab != .poesis {
                isPoesisFullStudioMode = false
            }
            OrbitPresenceMonitor.shared.refreshTelemetry(
                interaction: true,
                activeModule: newTab.rawValue.lowercased()
            )
        }
        .environment(\.openURL, OpenURLAction { url in
            if selectedTab != .prism && selectedTab != .settings,
               let scheme = url.scheme?.lowercased(),
               (scheme == "https" || scheme == "http") {
                PrismStore.shared.requestOpenInPrism(url: url.absoluteString, openInNewTab: true)
                withAnimation(.spring(response: 0.35, dampingFraction: 0.75)) {
                    selectedTab = .prism
                }
                return .handled
            }
            return .systemAction
        })
    }
    
    private func openQuickFeedbackCapture(moduleOverride: FeedbackModule?) {
        feedbackCaptureModuleOverride = moduleOverride
        suggestedFeedbackSnapshot = nil
        showFeedbackCaptureSheet = true
    }

    @ViewBuilder
    private var quickFeedbackOrb: some View {
        if feedbackService.showQuickFeedbackButton {
            QuickFeedbackFloatingOrb(
                onQuickCapture: {
                    openQuickFeedbackCapture(moduleOverride: nil)
                },
                onOpenMyFeedback: {
                    feedbackUserHubTab = .myFeedback
                    showFeedbackUserHubSheet = true
                },
                onOpenFeatureBoard: {
                    feedbackUserHubTab = .featureBoard
                    showFeedbackUserHubSheet = true
                },
                onOpenAdminHub: {
                    Task {
                        if await feedbackService.unlockAdminIfNeeded() {
                            showFeedbackAdminSheet = true
                        }
                    }
                }
            )
        }
    }

    private func feedbackModule(for tab: NavigationTab) -> FeedbackModule {
        switch tab {
        case .dashboard: return .dashboard
        case .finances: return .finances
        case .tagdos: return .tagdos
        case .poesis: return .other
        case .health: return .health
        case .habits: return .habits
        case .weather: return .weather
        case .cosmos: return .cosmos
        case .news: return .news
        case .prism: return .prism
        case .positron: return .other
        case .settings: return .settings
        }
    }

    // MARK: - Retracted Navigation Bubble (shown when reading news)
    
    private var navigationBubble: some View {
        Button {
            withAnimation(.spring(response: 0.38, dampingFraction: 0.8)) {
                isNavCapsuleExpandedWhileReading = true
            }
            NSHapticFeedbackManager.defaultPerformer.perform(.generic, performanceTime: .now)
        } label: {
            HStack(spacing: 6) {
                Image(systemName: selectedTab.iconName)
                    .font(.system(size: 13, weight: .semibold))
                    .foregroundColor(ThemeColors.accentBlue)
                
                if isHoveringNavBubble {
                    Text(selectedTab.rawValue)
                        .font(.system(size: 12, weight: .semibold, design: .rounded))
                        .foregroundColor(.white.opacity(0.9))
                        .transition(.opacity.combined(with: .move(edge: .leading)))
                }
            }
            .padding(.horizontal, isHoveringNavBubble ? 14 : 11)
            .padding(.vertical, 8)
            .background {
                if settingsService.settings.uiSkin.isLcars {
                    Capsule()
                        .fill(Color.black)
                        .overlay(
                            Capsule()
                                .strokeBorder(LCARSPalette.forSkin(settingsService.settings.uiSkin).primary, lineWidth: 1.5)
                        )
                } else {
                    Capsule()
                        .fill(Color.black.opacity(0.60))
                        .background(.ultraThinMaterial, in: Capsule())
                        .overlay(
                            Capsule()
                                .strokeBorder(ThemeColors.accentBlue.opacity(0.4), lineWidth: 1)
                        )
                        .shadow(color: Color.black.opacity(0.45), radius: 10, x: 0, y: 4)
                }
            }
        }
        .buttonStyle(.plain)
        .onHover { isHovering in
            withAnimation(.easeInOut(duration: 0.2)) {
                isHoveringNavBubble = isHovering
            }
        }
        .help("Show Navigation Capsule (⌘1-7)")
        .frame(maxWidth: .infinity, alignment: .bottomTrailing)
        .padding(.trailing, 20)
        .padding(.bottom, 24)
    }
    
    private var lcarsTopTelemetryBar: some View {
        let skin = settingsService.settings.uiSkin
        let p = LCARSPalette.forSkin(skin)
        return HStack(spacing: 4) {
            if !isSidebarVisible {
                Color.clear.frame(width: 248, height: 1) // Safe zone for macOS traffic lights + .toolbar buttons
            }
            Text(selectedTab.rawValue.uppercased())
                .font(.lcars(size: 12, weight: .bold))
                .foregroundColor(p.textOnPill)
                .padding(.horizontal, 10)
                .frame(height: 16)
                .background(p.primary, in: Capsule())
            
            LCARSSegmentedRule(
                palette: p,
                height: 12,
                label: "\(LCARSStardate.string()) · \(skin.shortTag)",
                rightEndCap: true
            )
        }
        .padding(.horizontal, 12)
        .padding(.top, 8)
        .padding(.bottom, 4)
        .background(Color.black)
    }
    
    private func switchTab(_ tab: NavigationTab) {
        LCARSSoundEngine.shared.play(tab == .dashboard ? .back : .tab)
        withAnimation(.spring(response: 0.35, dampingFraction: 0.75)) {
            selectedTab = tab
        }
    }
    
    private func navigateToDashboard() {
        LCARSSoundEngine.shared.play(.back)
        withAnimation(.spring(response: 0.35, dampingFraction: 0.75)) {
            selectedTab = .dashboard
        }
    }
    
    private func toggleDualPane() {
        LCARSSoundEngine.shared.play(.confirm)
        withAnimation(.spring(response: 0.38, dampingFraction: 0.78)) {
            isDualPaneEnabled.toggle()
        }
        NSHapticFeedbackManager.defaultPerformer.perform(.generic, performanceTime: .now)
        MacOSWindowManager.shared.setMainWindowDualPane(enabled: isDualPaneEnabled)
    }
    
    // MARK: - Dual-Pane Co-Pilot Workspace Layout
    
    private var dualPaneWorkspaceView: some View {
        HStack(spacing: 0) {
            // 1. Master Cockpit (Left Column: 420-500pt)
            ZStack(alignment: .bottom) {
                DashboardView(
                    onNavigateToWeather: { switchTab(.weather) },
                    onNavigateToCosmos: { switchTab(.cosmos) },
                    onNavigateToNews: { switchTab(.news) },
                    onNavigateToHealth: { switchTab(.health) },
                    onNavigateToHabits: { switchTab(.habits) },
                    onNavigateToFinances: { switchTab(.finances) },
                    onNavigateToSettings: { switchTab(.settings) },
                    onNavigateToTagdos: { switchTab(.tagdos) },
                    onNavigateToPoesis: { switchTab(.poesis) },
                    onNavigateToPrism: { switchTab(.prism) },
                    onNavigateToPositron: { switchTab(.positron) }
                )
                .frame(maxWidth: .infinity, maxHeight: .infinity)
                
                // Floating Navigation Capsule in Master Cockpit
                if !isSidebarVisible {
                    HStack(spacing: 10) {
                        FloatingGlassCapsule(selectedTab: $selectedTab)
                        quickFeedbackOrb
                    }
                    .padding(.bottom, 20)
                    .transition(.asymmetric(
                        insertion: .move(edge: .bottom).combined(with: .opacity),
                        removal: .move(edge: .bottom).combined(with: .opacity)
                    ))
                }
            }
            .frame(minWidth: 420, maxWidth: 500)
            
            // 2. Subtle Glass Crease / Vertical Divider (or LCARS Vertical Conduit)
            if settingsService.settings.uiSkin.isLcars {
                let p = LCARSPalette.forSkin(settingsService.settings.uiSkin)
                VStack(spacing: 3) {
                    Rectangle().fill(p.primary).frame(height: 60)
                    Rectangle().fill(p.secondary)
                    Rectangle().fill(p.tertiary).frame(height: 80)
                    Rectangle().fill(p.quaternary).frame(height: 36)
                }
                .frame(width: 3)
                .edgesIgnoringSafeArea(.vertical)
            } else {
                Rectangle()
                    .fill(Color.white.opacity(0.08))
                    .frame(width: 1)
                    .edgesIgnoringSafeArea(.vertical)
            }
            
            // 3. Detail Pane (Right Column: The Hybrid Co-Pilot or Selected Hub)
            Group {
                switch selectedTab {
                case .dashboard:
                    DailyFoldableCompanionPane(
                        onOpenHub: { tab in
                            switchTab(tab)
                        },
                        onOpenBriefing: {
                            SmartBriefingService.shared.isBriefingPresented = true
                        }
                    )
                case .weather:
                    WeatherDetailView(
                        onNavigateBack: navigateToDashboard,
                        onNavigateToCosmos: { switchTab(.cosmos) }
                    )
                case .cosmos:
                    CosmosDetailView(
                        onNavigateBack: navigateToDashboard,
                        onNavigateToWeather: { switchTab(.weather) }
                    )
                case .news:
                    NewsFeedView(
                        onNavigateBack: navigateToDashboard,
                        isReadingArticle: $isReadingArticleInNews
                    )
                case .prism:
                    PrismMainView(
                        isFullResearchModeExternal: isPrismFullResearchMode,
                        onToggleFullResearchMode: {
                            withAnimation(.spring(response: 0.36, dampingFraction: 0.8)) {
                                isPrismFullResearchMode.toggle()
                            }
                        },
                        onNavigateBack: navigateToDashboard
                    )
                case .positron:
                    PositronMainView(onNavigateBack: navigateToDashboard)
                case .health:
                    HealthMainView(onNavigateBack: navigateToDashboard)
                case .habits:
                    HabitsMainView(onNavigateBack: navigateToDashboard)
                case .finances:
                    FinancesMainView(onNavigateBack: navigateToDashboard)
                case .tagdos:
                    TagdosNotesHubView(onNavigateBack: navigateToDashboard)
                case .poesis:
                    PoesisMainView(
                        isFullStudioModeExternal: isPoesisFullStudioMode,
                        onToggleFullStudioMode: {
                            withAnimation(.spring(response: 0.35, dampingFraction: 0.82)) {
                                isPoesisFullStudioMode.toggle()
                            }
                        },
                        onNavigateBack: navigateToDashboard
                    )
                case .settings:
                    SettingsView(onNavigateBack: navigateToDashboard)
                }
            }
            .frame(minWidth: 440, maxWidth: .infinity, maxHeight: .infinity)
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity)
    }
    
    // MARK: - Classic Single-Column Layout
    
    private var singleColumnView: some View {
        ZStack(alignment: .bottom) {
            // Active Tab View Canvas
            Group {
                switch selectedTab {
                case .dashboard:
                    DashboardView(
                        onNavigateToWeather: { switchTab(.weather) },
                        onNavigateToCosmos: { switchTab(.cosmos) },
                        onNavigateToNews: { switchTab(.news) },
                        onNavigateToHealth: { switchTab(.health) },
                        onNavigateToHabits: { switchTab(.habits) },
                        onNavigateToFinances: { switchTab(.finances) },
                        onNavigateToSettings: { switchTab(.settings) },
                        onNavigateToTagdos: { switchTab(.tagdos) },
                    onNavigateToPoesis: { switchTab(.poesis) },
                        onNavigateToPrism: { switchTab(.prism) },
                    onNavigateToPositron: { switchTab(.positron) }
                    )
                case .weather:
                    WeatherDetailView(
                        onNavigateBack: navigateToDashboard,
                        onNavigateToCosmos: { switchTab(.cosmos) }
                    )
                case .cosmos:
                    CosmosDetailView(
                        onNavigateBack: navigateToDashboard,
                        onNavigateToWeather: { switchTab(.weather) }
                    )
                case .news:
                    NewsFeedView(
                        onNavigateBack: navigateToDashboard,
                        isReadingArticle: $isReadingArticleInNews
                    )
                case .prism:
                    PrismMainView(
                        isFullResearchModeExternal: isPrismFullResearchMode,
                        onToggleFullResearchMode: {
                            withAnimation(.spring(response: 0.36, dampingFraction: 0.8)) {
                                isPrismFullResearchMode.toggle()
                            }
                        },
                        onNavigateBack: navigateToDashboard
                    )
                case .positron:
                    PositronMainView(onNavigateBack: navigateToDashboard)
                case .health:
                    HealthMainView(onNavigateBack: navigateToDashboard)
                case .habits:
                    HabitsMainView(onNavigateBack: navigateToDashboard)
                case .finances:
                    FinancesMainView(onNavigateBack: navigateToDashboard)
                case .tagdos:
                    TagdosNotesHubView(onNavigateBack: navigateToDashboard)
                case .poesis:
                    PoesisMainView(
                        isFullStudioModeExternal: isPoesisFullStudioMode,
                        onToggleFullStudioMode: {
                            withAnimation(.spring(response: 0.35, dampingFraction: 0.82)) {
                                isPoesisFullStudioMode.toggle()
                            }
                        },
                        onNavigateBack: navigateToDashboard
                    )
                case .settings:
                    SettingsView(onNavigateBack: navigateToDashboard)
                }
            }
            .frame(maxWidth: .infinity, maxHeight: .infinity)
            
            // Floating Liquid Glass Navigation Capsule (Shown when sidebar is collapsed or preferred)
            if !isSidebarVisible {
                if (selectedTab == .news && isReadingArticleInNews) || selectedTab == .cosmos || selectedTab == .prism || selectedTab == .positron {
                    if isNavCapsuleExpandedWhileReading {
                        HStack(spacing: 8) {
                            FloatingGlassCapsule(selectedTab: $selectedTab)
                            quickFeedbackOrb
                            
                            // Collapse / Retract Button while reading
                            Button {
                                withAnimation(.spring(response: 0.38, dampingFraction: 0.8)) {
                                    isNavCapsuleExpandedWhileReading = false
                                }
                                NSHapticFeedbackManager.defaultPerformer.perform(.generic, performanceTime: .now)
                            } label: {
                                HStack(spacing: 4) {
                                    Text("Retract")
                                        .font(.system(size: 11, weight: .semibold))
                                    Image(systemName: "chevron.right.circle.fill")
                                        .font(.system(size: 13, weight: .semibold))
                                }
                                .foregroundColor(ThemeColors.fgMutedDark)
                                .padding(.horizontal, 9)
                                .padding(.vertical, 7)
                                .background(
                                    Capsule()
                                        .fill(Color.black.opacity(0.55))
                                        .background(.ultraThinMaterial, in: Capsule())
                                        .overlay(Capsule().strokeBorder(ThemeColors.glassDarkBorder, lineWidth: 1))
                                )
                            }
                            .buttonStyle(.plain)
                            .help("Retract Navigation Capsule")
                        }
                        .padding(.bottom, 20)
                        .transition(.asymmetric(
                            insertion: .move(edge: .bottom).combined(with: .opacity),
                            removal: .move(edge: .bottom).combined(with: .opacity)
                        ))
                    } else {
                        navigationBubble
                            .transition(.asymmetric(
                                insertion: .scale(scale: 0.85).combined(with: .opacity),
                                removal: .scale(scale: 0.85).combined(with: .opacity)
                            ))
                    }
                } else {
                    HStack(spacing: 10) {
                        FloatingGlassCapsule(selectedTab: $selectedTab)
                        quickFeedbackOrb
                    }
                    .padding(.bottom, 20)
                    .transition(.asymmetric(
                        insertion: .move(edge: .bottom).combined(with: .opacity),
                        removal: .move(edge: .bottom).combined(with: .opacity)
                    ))
                }
            }
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity)
    }
}
