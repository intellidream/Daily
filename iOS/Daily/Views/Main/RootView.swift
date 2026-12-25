import SwiftUI
import DailyCore

public struct RootView: View {
    @Environment(\.horizontalSizeClass) private var horizontalSizeClass
    @Environment(\.scenePhase) private var scenePhase
    @ObservedObject private var authService = AuthService.shared
    @ObservedObject private var settingsService = SettingsService.shared
    @ObservedObject private var feedbackService = FeedbackService.shared
    @ObservedObject private var constellation = OrbitConstellationService.shared
    @State private var selectedTab: NavigationTab = .dashboard
    @State private var isCosmosNavExpanded: Bool = false
    @State private var isPrismFullResearchMode: Bool = false
    @State private var isPoesisFullStudioMode: Bool = false
    @State private var showFeedbackCaptureSheet: Bool = false
    @State private var feedbackCaptureModuleOverride: FeedbackModule? = nil
    @State private var pendingScreenshotData: Data? = nil
    @State private var suggestedFeedbackSnapshot: Data? = nil
    @State private var showScreenshotPromptBanner: Bool = false
    @State private var showFeedbackUserHubSheet: Bool = false
    @State private var feedbackUserHubTab: FeedbackUserHubTab = .myFeedback
    @State private var showFeedbackAdminSheet: Bool = false
    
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
        } else if args.contains("-startTabHealth") || args.contains("-testSleepStudio") || args.contains("-healthSubTabReadiness") || args.contains("-healthSubTabStress") || args.contains("-healthSubTabTrends") {
            self._selectedTab = State(initialValue: .health)
        } else if args.contains("-startTabFinances") {
            self._selectedTab = State(initialValue: .finances)
        } else if args.contains("-startTabTagdos") {
            self._selectedTab = State(initialValue: .tagdos)
        } else if args.contains("-startTabSettings") || args.contains("-testOrbit") {
            self._selectedTab = State(initialValue: .settings)
        }
        
        if args.contains("-testMixedDashboard") {
            AuthService.shared.continueAsGuest()
            SettingsService.shared.update { s in
                s.dashboardWidgets = [
                    DashboardWidgetConfig(id: "weather", size: .small),
                    DashboardWidgetConfig(id: "news", size: .small),
                    DashboardWidgetConfig(id: "health", size: .wide),
                    DashboardWidgetConfig(id: "habits", size: .wide),
                    DashboardWidgetConfig(id: "finances", size: .wide)
                ]
            }
        } else if args.contains("-testHealthTall") {
            AuthService.shared.continueAsGuest()
            SettingsService.shared.update { s in
                s.dashboardWidgets = [
                    DashboardWidgetConfig(id: "health", size: .tall),
                    DashboardWidgetConfig(id: "weather", size: .small),
                    DashboardWidgetConfig(id: "news", size: .small),
                    DashboardWidgetConfig(id: "finances", size: .wide)
                ]
            }
        } else if args.contains("-testHealthLarge") {
            AuthService.shared.continueAsGuest()
            SettingsService.shared.update { s in
                s.dashboardWidgets = [
                    DashboardWidgetConfig(id: "health", size: .large),
                    DashboardWidgetConfig(id: "weather", size: .small),
                    DashboardWidgetConfig(id: "news", size: .small)
                ]
            }
        } else if args.contains("-testHealthWidgetsAllSizes") {
            AuthService.shared.continueAsGuest()
            SettingsService.shared.update { s in
                s.dashboardWidgets = [
                    DashboardWidgetConfig(id: "health", size: .small),
                    DashboardWidgetConfig(id: "weather", size: .small),
                    DashboardWidgetConfig(id: "health", size: .wide),
                    DashboardWidgetConfig(id: "health", size: .large)
                ]
            }
        } else if args.contains("-testFinancesSmall") {
            AuthService.shared.continueAsGuest()
            SettingsService.shared.update { s in
                s.dashboardWidgets = [
                    DashboardWidgetConfig(id: "finances", size: .small),
                    DashboardWidgetConfig(id: "weather", size: .small),
                    DashboardWidgetConfig(id: "news", size: .wide),
                    DashboardWidgetConfig(id: "health", size: .wide),
                    DashboardWidgetConfig(id: "habits", size: .wide)
                ]
            }
        } else if args.contains("-testTallDashboard") || args.contains("-testFinancesTall") {
            AuthService.shared.continueAsGuest()
            SettingsService.shared.update { s in
                s.dashboardWidgets = [
                    DashboardWidgetConfig(id: "finances", size: .tall),
                    DashboardWidgetConfig(id: "weather", size: .small),
                    DashboardWidgetConfig(id: "news", size: .small),
                    DashboardWidgetConfig(id: "health", size: .wide),
                    DashboardWidgetConfig(id: "habits", size: .wide)
                ]
            }
        } else if args.contains("-testLargeDashboard") || args.contains("-testFinancesLarge") {
            AuthService.shared.continueAsGuest()
            SettingsService.shared.update { s in
                s.dashboardWidgets = [
                    DashboardWidgetConfig(id: "finances", size: .large),
                    DashboardWidgetConfig(id: "weather", size: .wide),
                    DashboardWidgetConfig(id: "news", size: .wide),
                    DashboardWidgetConfig(id: "health", size: .wide),
                    DashboardWidgetConfig(id: "habits", size: .wide)
                ]
            }
        } else if args.contains("-testDefaultDashboard") {
            AuthService.shared.continueAsGuest()
            SettingsService.shared.update { s in
                s.dashboardWidgets = DashboardWidgetConfig.defaultLayout
            }
        } else if args.contains("-testTagdosTop") {
            AuthService.shared.continueAsGuest()
            SettingsService.shared.update { s in
                s.dashboardWidgets = [
                    DashboardWidgetConfig(id: "tagdos_notes", size: .wide),
                    DashboardWidgetConfig(id: "weather", size: .small),
                    DashboardWidgetConfig(id: "news", size: .small),
                    DashboardWidgetConfig(id: "health", size: .wide),
                    DashboardWidgetConfig(id: "habits", size: .wide),
                    DashboardWidgetConfig(id: "finances", size: .wide)
                ]
            }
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
                                .frame(width: 108, height: 108)
                                .clipShape(RoundedRectangle(cornerRadius: 24, style: .continuous))
                                .overlay(
                                    RoundedRectangle(cornerRadius: 24, style: .continuous)
                                        .strokeBorder(p.primary.opacity(0.75), lineWidth: 1.5)
                                )
                            
                            LCARSSegmentedRule(
                                palette: p,
                                height: 18,
                                label: "LCARS // INITIALIZING · \(LCARSStardate.string())",
                                rightEndCap: true
                            )
                            .padding(.horizontal, 28)
                            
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
                                .frame(width: 120, height: 120)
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
                        insertion: .opacity.combined(with: .scale(scale: 0.95)),
                        removal: .opacity.combined(with: .scale(scale: 1.05))
                    ))
                
            case .authenticated, .guest:
                LiquidGlassBackground {
                    GeometryReader { geometry in
                        let isFoldable = horizontalSizeClass == .regular || geometry.size.width >= 600
                        ZStack(alignment: .top) {
                            if isFoldable {
                                if selectedTab == .cosmos {
                                    fullSurfaceCosmosView
                                } else if selectedTab == .prism && isPrismFullResearchMode {
                                    fullSurfacePrismView
                                } else if selectedTab == .poesis && isPoesisFullStudioMode {
                                    fullSurfacePoesisView
                                } else {
                                    foldableDualPaneView
                                }
                            } else {
                                standardCompactPhoneView
                            }

                            ConstellationHandoffBanner { url, title in
                                PrismStore.shared.requestOpenInPrism(url: url, title: title, openInNewTab: true)
                                withAnimation(.spring(response: 0.35, dampingFraction: 0.75)) {
                                    selectedTab = .prism
                                }
                            }
                            .padding(.top, 10)
                            .zIndex(50)

                            if showScreenshotPromptBanner {
                                Button {
                                    withAnimation { showScreenshotPromptBanner = false }
                                    feedbackCaptureModuleOverride = nil
                                    showFeedbackCaptureSheet = true
                                } label: {
                                    HStack(spacing: 8) {
                                        Image(systemName: "exclamationmark.bubble.fill")
                                            .foregroundColor(ThemeColors.accentCyan)
                                        Text("Report feedback with screenshot?")
                                            .font(.system(size: 12.5, weight: .semibold))
                                            .foregroundColor(.white)
                                    }
                                    .padding(.horizontal, 14)
                                    .padding(.vertical, 9)
                                    .background(
                                        Capsule()
                                            .fill(Color.black.opacity(0.75))
                                            .background(.ultraThinMaterial, in: Capsule())
                                            .overlay(Capsule().strokeBorder(ThemeColors.accentCyan.opacity(0.45), lineWidth: 1))
                                    )
                                }
                                .buttonStyle(.plain)
                                .padding(.top, 12)
                                .transition(.move(edge: .top).combined(with: .opacity))
                            }
                        }
                        .onAppear {
                            IOSPresenceMonitor.shared.configureIfNeeded(isFoldable: isFoldable)
                        }
                    }
                }
                .onChange(of: selectedTab) { _, newTab in
                    if newTab != .cosmos {
                        isCosmosNavExpanded = false
                    }
                    if newTab != .prism {
                        isPrismFullResearchMode = false
                    }
                    if newTab != .poesis {
                        isPoesisFullStudioMode = false
                    }
                    IOSPresenceMonitor.shared.refreshTelemetry(
                        interaction: true,
                        activeModule: newTab.rawValue.lowercased()
                    )
                }
                .onReceive(NotificationCenter.default.publisher(for: .dailySelectTab)) { notification in
                    if let tab = notification.object as? NavigationTab {
                        withAnimation(.spring(response: 0.35, dampingFraction: 0.75)) {
                            selectedTab = tab
                        }
                    }
                }
                .onReceive(NotificationCenter.default.publisher(for: .dailyOpenFeedbackCapture)) { notification in
                    feedbackCaptureModuleOverride = notification.object as? FeedbackModule
                    pendingScreenshotData = nil
                    suggestedFeedbackSnapshot = FeedbackQuickCaptureSheet.captureKeyWindowJPEG()
                    showFeedbackCaptureSheet = true
                }
                .onReceive(NotificationCenter.default.publisher(for: UIApplication.userDidTakeScreenshotNotification)) { _ in
                    pendingScreenshotData = FeedbackQuickCaptureSheet.captureKeyWindowJPEG()
                    suggestedFeedbackSnapshot = nil
                    withAnimation(.spring(response: 0.35, dampingFraction: 0.8)) {
                        showScreenshotPromptBanner = true
                    }
                    Task { @MainActor in
                        try? await Task.sleep(nanoseconds: 4_000_000_000)
                        withAnimation { showScreenshotPromptBanner = false }
                    }
                }
                .task {
                    if authService.isAuthenticated {
                        await FeedbackService.shared.refreshAdminStatus()
                    }
                }
                .onChange(of: selectedTab) { _, newTab in
                    LCARSSoundEngine.shared.play(newTab == .dashboard ? .back : .tab)
                }
                .onChange(of: authService.isAuthenticated) { _, isAuth in
                    if isAuth {
                        Task { await FeedbackService.shared.refreshAdminStatus(force: true) }
                    } else {
                        FeedbackService.shared.resetOnSignOut()
                    }
                }
                .onChange(of: scenePhase) { _, newPhase in
                    if newPhase == .background {
                        feedbackService.lockAdmin()
                        if feedbackService.requireAdminBiometrics {
                            showFeedbackAdminSheet = false
                        }
                    }
                }
                .sheet(isPresented: $showFeedbackCaptureSheet) {
                    FeedbackQuickCaptureSheet(
                        initialModule: feedbackCaptureModuleOverride ?? feedbackModule(for: selectedTab),
                        preattachedImageData: pendingScreenshotData,
                        suggestedSnapshotData: suggestedFeedbackSnapshot
                    )
                }
                .sheet(isPresented: $showFeedbackUserHubSheet) {
                    FeedbackHubUserSheet(initialTab: feedbackUserHubTab)
                }
                .fullScreenCover(isPresented: $showFeedbackAdminSheet) {
                    FeedbackAdminConsoleView()
                }
                .fullScreenCover(
                    isPresented: Binding(
                        get: { constellation.pendingCameraRequest != nil },
                        set: { if !$0 { constellation.clearPendingCameraRequest() } }
                    )
                ) {
                    OrbitRemoteCameraView(request: constellation.pendingCameraRequest) {
                        constellation.clearPendingCameraRequest()
                    }
                }
                .fullScreenCover(
                    isPresented: Binding(
                        get: { constellation.isMultiCamDirectorPresented },
                        set: { presented in
                            if !presented {
                                Task { await constellation.stopAllIncomingCameras() }
                            }
                        }
                    )
                ) {
                    OrbitCameraShareViewerView()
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
                            withAnimation(.spring(response: 0.35, dampingFraction: 0.75)) {
                                selectedTab = mapped
                            }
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
                .transition(.asymmetric(
                    insertion: .opacity.combined(with: .scale(scale: 1.05)),
                    removal: .opacity.combined(with: .scale(scale: 0.95))
                ))
            }
        }
        .animation(.easeInOut(duration: 0.3), value: authService.sessionState.isAuthenticatedOrGuest)
        .onOpenURL { url in
            let fullPath = "\(url.host ?? "")/\(url.path)".trimmingCharacters(in: CharacterSet(charactersIn: "/")).lowercased()
            withAnimation(.spring(response: 0.35, dampingFraction: 0.75)) {
                if fullPath.contains("bubble") || fullPath.contains("water") {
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
                } else if fullPath.contains("readiness") {
                    selectedTab = .health
                    HealthDataService.shared.activeSubTab = .readiness
                } else if fullPath.contains("sleep") {
                    selectedTab = .health
                    HealthDataService.shared.activeSubTab = .sleep
                } else if fullPath.contains("stress") {
                    selectedTab = .health
                    HealthDataService.shared.activeSubTab = .stress
                } else if fullPath.contains("tagdos") {
                    TagdosStore.shared.handleDeepLink(url: url)
                    selectedTab = .tagdos
                } else if fullPath.contains("poesis") || fullPath.contains("personal-log") || fullPath.contains("journal") {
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
                    if let comps = URLComponents(url: url, resolvingAgainstBaseURL: false) {
                        let qMap = Dictionary(uniqueKeysWithValues: (comps.queryItems ?? []).compactMap { item in
                            item.value.map { (item.name, $0) }
                        })
                        if let shareTypeRaw = qMap["share_type"], let clipType = PrismClipType(rawValue: shareTypeRaw) {
                            let sUrl = qMap["url"] ?? "https://shared.local"
                            let sTitle = qMap["title"] ?? ""
                            let sText = qMap["text"] ?? ""
                            switch clipType {
                            case .quote:
                                PrismStore.shared.saveQuoteClip(quoteText: sText, sourceUrl: sUrl, pageTitle: sTitle, tags: ["shared"])
                            case .image:
                                let imgData = UIPasteboard.general.image?.jpegData(compressionQuality: 0.85)
                                Task {
                                    _ = await PrismStore.shared.saveImageClip(rawImageData: imgData, sourceUrl: sUrl, title: sTitle, tags: ["shared"])
                                }
                            case .link, .aiSummary:
                                PrismStore.shared.saveLinkClip(url: sUrl, title: sTitle, userNote: sText, tags: ["shared"])
                                if qMap["open"] == "1" {
                                    PrismStore.shared.requestOpenInPrism(url: sUrl, title: sTitle, openInNewTab: true)
                                }
                            }
                        } else if let targetUrl = qMap["url"], !targetUrl.isEmpty {
                            PrismStore.shared.requestOpenInPrism(url: targetUrl)
                        }
                    }
                    PrismStore.shared.consumePendingSharedItems()
                    selectedTab = .prism
                } else if fullPath.contains("positron") {
                    if let comps = URLComponents(url: url, resolvingAgainstBaseURL: false),
                       let qItems = comps.queryItems {
                        let qToken = qItems.first(where: { $0.name == "token" })?.value?.trimmingCharacters(in: .whitespacesAndNewlines) ?? ""
                        let qURL = qItems.first(where: { $0.name == "url" })?.value?.trimmingCharacters(in: .whitespacesAndNewlines) ?? ""
                        let qPrompt = qItems.first(where: { $0.name == "prompt" })?.value?.trimmingCharacters(in: .whitespacesAndNewlines) ?? ""
                        let qContext = qItems.first(where: { $0.name == "context" })?.value?.trimmingCharacters(in: .whitespacesAndNewlines)
                        let qProvider = qItems.first(where: { $0.name == "provider" })?.value?.trimmingCharacters(in: .whitespacesAndNewlines)
                        let qVoice = qItems.first(where: { $0.name == "voice" })?.value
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
                        if !qPrompt.isEmpty {
                            PositronStore.shared.stageDraft(prompt: qPrompt, contextLabel: qContext, preferredProvider: qProvider)
                        }
                        if qVoice == "1" || qVoice?.lowercased() == "true" {
                            PositronStore.shared.requestAutoDictate()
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
                    case "poesis": selectedTab = .poesis
                    case "settings": selectedTab = .settings
                    default: break
                    }
                }
            }
        }
    }
    
    // MARK: - Standard Single-Screen Compact Layout (iPhone 16 Pro, standard phones, folded Duo)
    @ViewBuilder
    private var standardCompactPhoneView: some View {
        ZStack(alignment: .bottom) {
            // Active tab content
            Group {
                switch selectedTab {
                case .dashboard:
                    DashboardView(
                        onNavigateToWeather: {
                            withAnimation(.spring(response: 0.35, dampingFraction: 0.75)) {
                                selectedTab = .weather
                            }
                        },
                        onNavigateToCosmos: {
                            withAnimation(.spring(response: 0.35, dampingFraction: 0.75)) {
                                selectedTab = .cosmos
                            }
                        },
                        onNavigateToNews: {
                            withAnimation(.spring(response: 0.35, dampingFraction: 0.75)) {
                                selectedTab = .news
                            }
                        },
                        onNavigateToHealth: {
                            withAnimation(.spring(response: 0.35, dampingFraction: 0.75)) {
                                selectedTab = .health
                            }
                        },
                        onNavigateToHabits: {
                            withAnimation(.spring(response: 0.35, dampingFraction: 0.75)) {
                                selectedTab = .habits
                            }
                        },
                        onNavigateToFinances: {
                            withAnimation(.spring(response: 0.35, dampingFraction: 0.75)) {
                                selectedTab = .finances
                            }
                        },
                        onNavigateToSettings: {
                            withAnimation(.spring(response: 0.35, dampingFraction: 0.75)) {
                                selectedTab = .settings
                            }
                        },
                        onNavigateToTagdos: {
                            withAnimation(.spring(response: 0.35, dampingFraction: 0.75)) {
                                selectedTab = .tagdos
                            }
                        },
                        onNavigateToPoesis: {
                            withAnimation(.spring(response: 0.35, dampingFraction: 0.75)) {
                                selectedTab = .poesis
                            }
                        },
                        onNavigateToPrism: {
                            withAnimation(.spring(response: 0.35, dampingFraction: 0.75)) {
                                selectedTab = .prism
                            }
                        },
                        onNavigateToPositron: {
                            withAnimation(.spring(response: 0.35, dampingFraction: 0.75)) {
                                selectedTab = .positron
                            }
                        }
                    )
                case .weather:
                    WeatherDetailView(
                        onNavigateBack: navigateToDashboard,
                        onNavigateToCosmos: {
                            withAnimation(.spring(response: 0.35, dampingFraction: 0.75)) {
                                selectedTab = .cosmos
                            }
                        }
                    )
                case .cosmos:
                    CosmosDetailView(
                        onNavigateBack: navigateToDashboard,
                        onNavigateToWeather: {
                            withAnimation(.spring(response: 0.35, dampingFraction: 0.75)) {
                                selectedTab = .weather
                            }
                        }
                    )
                case .news:
                    NewsFeedView(onNavigateBack: navigateToDashboard)
                case .prism:
                    PrismMainView(onNavigateBack: navigateToDashboard)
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
                    PoesisMainView(onNavigateBack: navigateToDashboard)
                case .settings:
                    SettingsView(onNavigateBack: navigateToDashboard)
                }
            }
            .frame(maxWidth: .infinity, maxHeight: .infinity)
            .applyIf(selectedTab != .dashboard && selectedTab != .cosmos) { view in
                view.simultaneousGesture(
                    DragGesture(minimumDistance: 20, coordinateSpace: .global)
                        .onEnded { value in
                            let startX = value.startLocation.x
                            let translationX = value.translation.width
                            let translationY = value.translation.height
                            
                            // Edge swipe right: started within 50pt of left edge, dragged right > 60pt, horizontally dominant
                            if startX <= 50 && translationX > 60 && abs(translationX) > abs(translationY) * 1.3 {
                                #if canImport(UIKit)
                                UIImpactFeedbackGenerator(style: .light).impactOccurred()
                                #endif
                                navigateToDashboard()
                            }
                        }
                )
            }
            
            // Floating Liquid Glass Navigation Capsule (auto-retracted in Cosmos Observatory; hidden in Prism where Bottom Thumb Omnibox leads)
            if selectedTab == .cosmos {
                cosmosNavigationOverlay
            } else if selectedTab != .prism {
                HStack(spacing: 10) {
                    FloatingGlassCapsule(selectedTab: $selectedTab)
                    quickFeedbackOrb
                }
                .padding(.bottom, 24)
            }
        }
    }

    // MARK: - Full-Surface Unfolded Foldable Poesis Studio (List + Wide Folio Reader)
    @ViewBuilder
    private var fullSurfacePoesisView: some View {
        ZStack(alignment: .bottom) {
            PoesisMainView(
                isFullStudioModeExternal: true,
                onToggleFullStudioMode: {
                    withAnimation(.spring(response: 0.35, dampingFraction: 0.8)) {
                        isPoesisFullStudioMode = false
                    }
                },
                onNavigateBack: navigateToDashboard
            )
            .frame(maxWidth: .infinity, maxHeight: .infinity)

            cosmosNavigationOverlay
        }
    }

    // MARK: - Full-Surface Unfolded Foldable Research Split (65% Live Web / 35% Prism Studio)
    @ViewBuilder
    private var fullSurfacePrismView: some View {
        ZStack(alignment: .bottom) {
            PrismMainView(
                isFullResearchModeExternal: true,
                onToggleFullResearchMode: {
                    withAnimation(.spring(response: 0.35, dampingFraction: 0.8)) {
                        isPrismFullResearchMode = false
                    }
                },
                onNavigateBack: navigateToDashboard
            )
            .frame(maxWidth: .infinity, maxHeight: .infinity)

            cosmosNavigationOverlay
        }
    }
    
    // MARK: - Full-Surface Unfolded / Tablet Cosmos Observatory (58% Sky Dome / 42% Observatory Deck)
    @ViewBuilder
    private var fullSurfaceCosmosView: some View {
        ZStack(alignment: .bottom) {
            CosmosDetailView(
                onNavigateBack: navigateToDashboard,
                onNavigateToWeather: {
                    withAnimation(.spring(response: 0.35, dampingFraction: 0.75)) {
                        selectedTab = .weather
                    }
                },
                allowSplitDeckByDefault: true
            )
            .frame(maxWidth: .infinity, maxHeight: .infinity)
            
            cosmosNavigationOverlay
        }
    }
    
    @ViewBuilder
    private var cosmosNavigationOverlay: some View {
        let skin = settingsService.settings.uiSkin
        let isLcars = skin.isLcars
        let p = LCARSPalette.forSkin(skin)
        if isCosmosNavExpanded {
            HStack(spacing: 8) {
                FloatingGlassCapsule(selectedTab: $selectedTab)
                quickFeedbackOrb
                
                Button {
                    LCARSSoundEngine.shared.play(.back)
                    withAnimation(.spring(response: 0.35, dampingFraction: 0.8)) {
                        isCosmosNavExpanded = false
                    }
                } label: {
                    Image(systemName: "chevron.right.circle.fill")
                        .font(.system(size: 16, weight: .semibold))
                        .foregroundColor(isLcars ? p.textOnPill : .white.opacity(0.85))
                        .frame(width: 36, height: 36)
                        .background(Circle().fill(isLcars ? p.secondary : Color.black.opacity(0.65)))
                        .overlay(Circle().strokeBorder(isLcars ? Color.clear : Color.white.opacity(0.18), lineWidth: 1))
                }
                .buttonStyle(.plain)
            }
            .padding(.bottom, 22)
            .transition(.move(edge: .bottom).combined(with: .opacity))
        } else {
            Button {
                LCARSSoundEngine.shared.play(.tap)
                #if canImport(UIKit)
                UIImpactFeedbackGenerator(style: .light).impactOccurred()
                #endif
                withAnimation(.spring(response: 0.35, dampingFraction: 0.8)) {
                    isCosmosNavExpanded = true
                }
            } label: {
                Image(systemName: "square.grid.2x2.fill")
                    .font(.system(size: 14, weight: .semibold))
                    .foregroundColor(isLcars ? p.textOnPill : ThemeColors.accentCyan)
                    .frame(width: 42, height: 40)
                    .background(
                        Capsule()
                            .fill(isLcars ? p.primary : Color.black.opacity(0.72))
                            .overlay(Capsule().strokeBorder(isLcars ? Color.clear : ThemeColors.accentCyan.opacity(0.38), lineWidth: 1))
                    )
            }
            .buttonStyle(.plain)
            .accessibilityLabel("Expand Navigation Bar")
            .frame(maxWidth: .infinity, alignment: .bottomTrailing)
            .padding(.trailing, 16)
            .padding(.bottom, 22)
            .transition(.scale(scale: 0.85).combined(with: .opacity))
        }
    }
    
    // MARK: - Adaptive Dual-Pane Foldable Layout (iPhone Duo unfolded & expanded displays)
    @ViewBuilder
    private var foldableDualPaneView: some View {
        HStack(spacing: 0) {
            // --- 1. Master Pane (Left): Dashboard in single column & Anchored Capsule ---
            ZStack(alignment: .bottom) {
                DashboardView(
                    forceSingleColumn: true,
                    onNavigateToWeather: {
                        withAnimation(.spring(response: 0.35, dampingFraction: 0.75)) {
                            selectedTab = .weather
                        }
                    },
                    onNavigateToCosmos: {
                        withAnimation(.spring(response: 0.35, dampingFraction: 0.75)) {
                            selectedTab = .cosmos
                        }
                    },
                    onNavigateToNews: {
                        withAnimation(.spring(response: 0.35, dampingFraction: 0.75)) {
                            selectedTab = .news
                        }
                    },
                    onNavigateToHealth: {
                        withAnimation(.spring(response: 0.35, dampingFraction: 0.75)) {
                            selectedTab = .health
                        }
                    },
                    onNavigateToHabits: {
                        withAnimation(.spring(response: 0.35, dampingFraction: 0.75)) {
                            selectedTab = .habits
                        }
                    },
                    onNavigateToFinances: {
                        withAnimation(.spring(response: 0.35, dampingFraction: 0.75)) {
                            selectedTab = .finances
                        }
                    },
                    onNavigateToSettings: {
                        withAnimation(.spring(response: 0.35, dampingFraction: 0.75)) {
                            selectedTab = .settings
                        }
                    },
                    onNavigateToTagdos: {
                        withAnimation(.spring(response: 0.35, dampingFraction: 0.75)) {
                            selectedTab = .tagdos
                        }
                    },
                    onNavigateToPoesis: {
                        withAnimation(.spring(response: 0.35, dampingFraction: 0.75)) {
                            selectedTab = .poesis
                        }
                    },
                    onNavigateToPrism: {
                        withAnimation(.spring(response: 0.35, dampingFraction: 0.75)) {
                            selectedTab = .prism
                        }
                    },
                    onNavigateToPositron: {
                        withAnimation(.spring(response: 0.35, dampingFraction: 0.75)) {
                            selectedTab = .positron
                        }
                    }
                )
                
                // Option A: Floating Glass Capsule anchored at bottom of Master pane
                HStack(spacing: 10) {
                    FloatingGlassCapsule(selectedTab: $selectedTab)
                    quickFeedbackOrb
                }
                .padding(.bottom, 24)
            }
            .frame(maxWidth: .infinity, maxHeight: .infinity)
            .padding(.leading, 16)
            .padding(.trailing, 12)
            
            // --- 2. Subtle Crease / Hinge Divider (or LCARS Vertical Conduit) ---
            if settingsService.settings.uiSkin.isLcars {
                let p = LCARSPalette.forSkin(settingsService.settings.uiSkin)
                VStack(spacing: 3) {
                    Rectangle().fill(p.primary).frame(height: 60)
                    Rectangle().fill(p.secondary)
                    Rectangle().fill(p.tertiary).frame(height: 80)
                    Rectangle().fill(p.quaternary).frame(height: 36)
                }
                .frame(width: 4)
                .edgesIgnoringSafeArea(.vertical)
            } else {
                Rectangle()
                    .fill(Color.white.opacity(0.08))
                    .frame(width: 1)
                    .edgesIgnoringSafeArea(.vertical)
            }
            
            // --- 3. Detail Pane (Right): Companion or Embedded Hub ---
            VStack(spacing: 0) {
                if selectedTab != .dashboard {
                    FoldableDragHandle {
                        withAnimation(.spring(response: 0.35, dampingFraction: 0.75)) {
                            selectedTab = .dashboard
                        }
                    }
                }
                
                Group {
                    switch selectedTab {
                    case .dashboard:
                        DailyFoldableCompanionPane(
                            onOpenHub: { tab in
                                withAnimation(.spring(response: 0.35, dampingFraction: 0.75)) {
                                    selectedTab = tab
                                }
                            },
                            onOpenBriefing: {
                                SmartBriefingService.shared.isBriefingPresented = true
                            }
                        )
                    case .weather:
                        WeatherDetailView(
                            onNavigateBack: navigateToDashboard,
                            onNavigateToCosmos: {
                                withAnimation(.spring(response: 0.35, dampingFraction: 0.75)) {
                                    selectedTab = .cosmos
                                }
                            }
                        )
                    case .cosmos:
                        CosmosDetailView(
                            onNavigateBack: navigateToDashboard,
                            onNavigateToWeather: {
                                withAnimation(.spring(response: 0.35, dampingFraction: 0.75)) {
                                    selectedTab = .weather
                                }
                            }
                        )
                    case .news:
                        NewsFeedView(onNavigateBack: navigateToDashboard)
                    case .prism:
                        PrismMainView(
                            isFullResearchModeExternal: isPrismFullResearchMode,
                            onToggleFullResearchMode: {
                                withAnimation(.spring(response: 0.35, dampingFraction: 0.8)) {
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
                                withAnimation(.spring(response: 0.35, dampingFraction: 0.8)) {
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
                .applyIf(selectedTab != .dashboard) { view in
                    view.simultaneousGesture(
                        DragGesture(minimumDistance: 20, coordinateSpace: .global)
                            .onEnded { value in
                                let translationX = value.translation.width
                                let translationY = value.translation.height
                                
                                // Edge swipe right on detail pane: returns to Companion
                                if translationX > 60 && abs(translationX) > abs(translationY) * 1.3 {
                                    #if canImport(UIKit)
                                    UIImpactFeedbackGenerator(style: .light).impactOccurred()
                                    #endif
                                    navigateToDashboard()
                                }
                            }
                    )
                }
            }
            .frame(maxWidth: .infinity, maxHeight: .infinity)
            .padding(.leading, 12)
            .padding(.trailing, 16)
        }
    }
    
    @ViewBuilder
    private var quickFeedbackOrb: some View {
        if feedbackService.showQuickFeedbackButton {
            QuickFeedbackFloatingOrb(
                onQuickCapture: {
                    feedbackCaptureModuleOverride = nil
                    pendingScreenshotData = nil
                    suggestedFeedbackSnapshot = FeedbackQuickCaptureSheet.captureKeyWindowJPEG()
                    showFeedbackCaptureSheet = true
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

    private func navigateToDashboard() {
        withAnimation(.spring(response: 0.35, dampingFraction: 0.75)) {
            selectedTab = .dashboard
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
}

fileprivate extension View {
    @ViewBuilder
    func applyIf<T: View>(_ condition: Bool, transform: (Self) -> T) -> some View {
        if condition {
            transform(self)
        } else {
            self
        }
    }
}
