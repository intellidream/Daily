import SwiftUI
import DailyCore
import AppKit
import UserNotifications
#if canImport(WidgetKit)
import WidgetKit
#endif

@MainActor
private final class MacOSLifecycleCoordinator {
    static let shared = MacOSLifecycleCoordinator()
    private var isStarted = false
    private var activeSyncTask: Task<Void, Never>?
    private var morningCheckTask: Task<Void, Never>?
    private var lastLifecycleSyncAt: Date = .distantPast
    private var observerTokens: [NSObjectProtocol] = []
    private var workspaceObserverTokens: [NSObjectProtocol] = []

    func start() {
        guard !isStarted else { return }
        isStarted = true
        scheduleNextMorningNewsCheck()

        observerTokens.append(
            NotificationCenter.default.addObserver(
                forName: NSApplication.didBecomeActiveNotification,
                object: nil,
                queue: .main
            ) { [weak self] _ in
                Task { @MainActor in
                    await self?.syncIfNeeded(force: false)
                }
            }
        )
        observerTokens.append(
            NotificationCenter.default.addObserver(
                forName: .NSCalendarDayChanged,
                object: nil,
                queue: .main
            ) { [weak self] _ in
                Task { @MainActor in
                    await self?.syncIfNeeded(force: true)
                }
            }
        )
        workspaceObserverTokens.append(
            NSWorkspace.shared.notificationCenter.addObserver(
                forName: NSWorkspace.didWakeNotification,
                object: nil,
                queue: .main
            ) { [weak self] _ in
                Task { @MainActor in
                    await self?.syncIfNeeded(force: true)
                }
            }
        )
    }

    func syncIfNeeded(force: Bool = false, initialBoot: Bool = false) async {
        if let existing = activeSyncTask {
            await existing.value
            if !force { return }
        }

        let now = Date()
        let habitsRolledOver = HabitsService.shared.checkMidnightRolloverIfNeeded()
        let healthRolledOver = HealthDataService.shared.checkMidnightRolloverIfNeeded()
        let rolloverState = WidgetDataCoordinator.shared.consumePendingWidgetRolloverReload()
        let effectiveDayRollover = habitsRolledOver || healthRolledOver || rolloverState.dayChanged
        let shouldForceNetwork = force || effectiveDayRollover

        if !initialBoot && !shouldForceNetwork && !rolloverState.slotChanged && now.timeIntervalSince(lastLifecycleSyncAt) < 15 {
            return
        }

        let task = Task { @MainActor [weak self] in
            guard let self else { return }
            self.lastLifecycleSyncAt = Date()

            SmartLedgerStore.shared.reloadFromStorage()
            HabitsService.shared.reloadFromLocalStorage()
            TagdosStore.shared.loadFromStorage()
            TagdosStore.shared.syncWithWidgets()
            await HabitsService.shared.flushOfflineQueue()
            await HabitsService.shared.loadDataForSelectedDate(forceRefresh: shouldForceNetwork)
            if initialBoot || shouldForceNetwork {
                await TagdosStore.shared.syncWithSupabase()
                await PrismStore.shared.syncWithSupabase()
            }
            if force {
                await HealthDataService.shared.loadDataForSelectedDate(forceRefresh: true)
                await WeatherService.shared.refreshWeather(force: true)
            } else {
                await HealthDataService.shared.refreshIfStale()
                if initialBoot {
                    await WeatherService.shared.refreshWeather()
                } else {
                    await WeatherService.shared.refreshWeatherIfStale()
                }
            }
            // Decouple slow external RSS network fetches so they never hold activeSyncTask and block Habits/Health foreground syncs
            let forceNewsRefresh = shouldForceNetwork
            Task { @MainActor in
                if forceNewsRefresh {
                    await NewsService.shared.loadFeed(
                        NewsService.shared.selectedFeed,
                        forceRefresh: true,
                        silent: !NewsService.shared.articles.isEmpty
                    )
                } else {
                    await NewsService.shared.refreshIfStale()
                }
            }
            await SmartBriefingService.shared.syncForForegroundTransition(
                dayOrSlotChanged: effectiveDayRollover || rolloverState.slotChanged
            )
            scheduleNextMorningNewsCheck()

            #if canImport(WidgetKit)
            if initialBoot || effectiveDayRollover {
                WidgetCenter.shared.reloadAllTimelines()
            } else if rolloverState.slotChanged {
                WidgetDataCoordinator.shared.reloadTimelines(kinds: [WidgetDataCoordinator.WidgetKind.combined])
            }
            #endif
        }
        activeSyncTask = task
        await task.value
        if activeSyncTask == task {
            activeSyncTask = nil
        }
    }

    private func scheduleNextMorningNewsCheck() {
        morningCheckTask?.cancel()
        let calendar = Calendar.current
        let now = Date()
        let todaySixAM = calendar.date(bySettingHour: 6, minute: 0, second: 0, of: now)
            ?? calendar.startOfDay(for: now).addingTimeInterval(6 * 3600)
        let nextTarget = now < todaySixAM
            ? todaySixAM
            : (calendar.date(byAdding: .day, value: 1, to: todaySixAM) ?? now.addingTimeInterval(24 * 3600))
        let delay = max(1, nextTarget.timeIntervalSince(now))

        morningCheckTask = Task { @MainActor [weak self] in
            try? await Task.sleep(nanoseconds: UInt64(delay * 1_000_000_000))
            guard !Task.isCancelled else { return }
            await NewsService.shared.refreshIfStale()
            await SmartBriefingService.shared.syncForForegroundTransition(dayOrSlotChanged: true)
            self?.scheduleNextMorningNewsCheck()
        }
    }
}

final class AppDelegate: NSObject, NSApplicationDelegate, UNUserNotificationCenterDelegate {
    fileprivate static func olderRunningInstance() -> NSRunningApplication? {
        guard let bundleId = Bundle.main.bundleIdentifier else { return nil }
        let current = NSRunningApplication.current
        let currentPid = current.processIdentifier
        let currentLaunch = current.launchDate ?? Date()

        return NSRunningApplication
            .runningApplications(withBundleIdentifier: bundleId)
            .first { other in
                guard other.processIdentifier != currentPid, !other.isTerminated else { return false }
                let otherLaunch = other.launchDate ?? .distantPast
                if otherLaunch != currentLaunch {
                    return otherLaunch < currentLaunch
                }
                return other.processIdentifier < currentPid
            }
    }

    private func terminateIfDuplicateInstance() -> Bool {
        guard let existing = Self.olderRunningInstance() else { return false }
        existing.activate(options: [.activateAllWindows])
        NSApp.terminate(nil)
        return true
    }

    func applicationWillFinishLaunching(_ notification: Notification) {
        _ = terminateIfDuplicateInstance()
    }

    func applicationDidFinishLaunching(_ notification: Notification) {
        if terminateIfDuplicateInstance() { return }
        let camAccept = UNNotificationAction(identifier: "ORBIT_CAM_ACCEPT", title: "Accept", options: [.foreground])
        let camDecline = UNNotificationAction(identifier: "ORBIT_CAM_DECLINE", title: "Decline", options: [.destructive])
        let camCategory = UNNotificationCategory(
            identifier: "ORBIT_CAMERA_INVITE",
            actions: [camAccept, camDecline],
            intentIdentifiers: []
        )
        UNUserNotificationCenter.current().setNotificationCategories([camCategory])
        UNUserNotificationCenter.current().delegate = self
        Task {
            _ = try? await UNUserNotificationCenter.current().requestAuthorization(options: [.alert, .sound, .badge])
            await MainActor.run {
                NSApp.registerForRemoteNotifications()
            }
        }
    }

    func application(_ application: NSApplication, didRegisterForRemoteNotificationsWithDeviceToken deviceToken: Data) {
        let hex = deviceToken.map { String(format: "%02x", $0) }.joined()
        #if DEBUG
        let pushEnv = "sandbox"
        #else
        let pushEnv = "production"
        #endif
        let topic = Bundle.main.bundleIdentifier
        Task { @MainActor in
            await OrbitConstellationService.shared.registerPushToken(
                tokenHex: hex,
                provider: "apns",
                env: pushEnv,
                topic: topic
            )
        }
    }

    func application(_ application: NSApplication, didFailToRegisterForRemoteNotificationsWithError error: Error) {
        print("[APNs macOS] Registration notice: \(error.localizedDescription)")
    }

    func application(_ application: NSApplication, didReceiveRemoteNotification userInfo: [String: Any]) {
        if let action = userInfo["orbit_action"] as? String {
            let sourceKey = (userInfo["source_device_key"] as? String) ?? "remote"
            let sourceName = (userInfo["source_device_name"] as? String) ?? "Orbit Device"
            let cmdId = (userInfo["cmd_id"] as? String) ?? UUID().uuidString.lowercased()
            if action == "find_ping" {
                Task { @MainActor in
                    OrbitConstellationService.shared.handleIncomingFindPing(
                        sourceDeviceKey: sourceKey,
                        sourceDeviceName: sourceName,
                        cmdId: cmdId
                    )
                }
            } else if action == "haptic_nudge" {
                Task { @MainActor in
                    OrbitConstellationService.shared.handleIncomingPushNudge(
                        sourceDeviceKey: sourceKey,
                        sourceDeviceName: sourceName,
                        label: "Ping",
                        cmdId: cmdId
                    )
                }
            } else if action == "camera_share" {
                let sid = (userInfo["session_id"] as? String) ?? cmdId
                let token = (userInfo["camera_token"] as? String) ?? ""
                let facing = (userInfo["facing"] as? String) ?? "back"
                let plat = userInfo["platform"] as? String
                let zoomOpts = userInfo["zoom_options"] as? String
                Task { @MainActor in
                    OrbitConstellationService.shared.handleIncomingPushCameraInvite(
                        sessionId: sid,
                        cameraToken: token,
                        sourceDeviceKey: sourceKey,
                        sourceDeviceName: sourceName,
                        facing: facing,
                        platformRaw: plat,
                        zoomOptionsRaw: zoomOpts,
                        fromPush: true
                    )
                }
            } else if action == "wake_drop" {
                let dropId = (userInfo["drop_id"] as? String) ?? cmdId
                let dropType = (userInfo["drop_type"] as? String) ?? "quick_note"
                let aps = userInfo["aps"] as? [String: Any]
                let alert = aps?["alert"] as? [String: Any]
                let title = (userInfo["title"] as? String) ?? (alert?["title"] as? String)
                let body = (userInfo["text"] as? String) ?? (alert?["body"] as? String)
                let url = userInfo["url"] as? String
                let fileName = userInfo["file_name"] as? String
                let fileSize = (userInfo["file_size"] as? String).flatMap(Int64.init)
                let transport = userInfo["transport"] as? String
                Task { @MainActor in
                    OrbitConstellationService.shared.handleIncomingPushDrop(
                        dropId: dropId,
                        sourceDeviceKey: sourceKey,
                        sourceDeviceName: sourceName,
                        dropTypeRaw: dropType,
                        title: title,
                        body: body,
                        url: url,
                        fileName: fileName,
                        fileSize: fileSize,
                        transport: transport
                    )
                }
            }
        }
    }

    func applicationShouldTerminate(_ sender: NSApplication) -> NSApplication.TerminateReply {
        return .terminateNow
    }
    
    func applicationShouldHandleReopen(_ sender: NSApplication, hasVisibleWindows flag: Bool) -> Bool {
        MacOSWindowManager.shared.activateMainWindow()
        return true
    }

    func userNotificationCenter(
        _ center: UNUserNotificationCenter,
        willPresent notification: UNNotification,
        withCompletionHandler completionHandler: @escaping (UNNotificationPresentationOptions) -> Void
    ) {
        completionHandler([.banner, .list, .sound])
    }

    func userNotificationCenter(
        _ center: UNUserNotificationCenter,
        didReceive response: UNNotificationResponse,
        withCompletionHandler completionHandler: @escaping () -> Void
    ) {
        let userInfo = response.notification.request.content.userInfo
        if let action = userInfo["orbit_action"] as? String, action == "find_ping" {
            Task { @MainActor in
                OrbitConstellationService.shared.stopFindRing()
                MacOSWindowManager.shared.activateMainWindow()
            }
            completionHandler()
            return
        }
        if let action = userInfo["orbit_action"] as? String, action == "camera_share" {
            let sid = (userInfo["session_id"] as? String) ?? ""
            let token = (userInfo["camera_token"] as? String) ?? ""
            let sourceKey = (userInfo["source_device_key"] as? String) ?? "remote"
            let sourceName = (userInfo["source_device_name"] as? String) ?? "Orbit Device"
            let facing = (userInfo["facing"] as? String) ?? "back"
            let platRaw = userInfo["platform"] as? String
            let zoomRaw = userInfo["zoom_options"] as? String
            let actionId = response.actionIdentifier
            Task { @MainActor in
                let service = OrbitConstellationService.shared
                let invite: OrbitCameraShareInvite? = {
                    if let existing = service.pendingCameraInvite, existing.sessionId == sid {
                        return existing
                    }
                    guard !sid.isEmpty, !token.isEmpty else { return service.pendingCameraInvite }
                    let platform = platRaw.flatMap(OrbitDevicePlatform.init(rawValue:)) ?? .ios
                    return OrbitCameraShareInvite(
                        sessionId: sid,
                        cameraToken: token,
                        sourceDeviceKey: sourceKey,
                        sourceDeviceName: sourceName,
                        sourcePlatform: platform,
                        facing: facing,
                        availableZooms: OrbitConstellationEngine.parseZoomOptions(zoomRaw)
                    )
                }()
                if actionId == "ORBIT_CAM_DECLINE", let invite {
                    await service.declineCameraShare(invite)
                } else if actionId == "ORBIT_CAM_ACCEPT", let invite {
                    MacOSWindowManager.shared.activateMainWindow()
                    await service.acceptCameraShare(invite)
                    OrbitMultiCamWindowController.shared.openOrFocus()
                } else {
                    service.handleIncomingPushCameraInvite(
                        sessionId: sid,
                        cameraToken: token,
                        sourceDeviceKey: sourceKey,
                        sourceDeviceName: sourceName,
                        facing: facing,
                        platformRaw: platRaw,
                        zoomOptionsRaw: zoomRaw,
                        fromPush: true
                    )
                    MacOSWindowManager.shared.activateMainWindow()
                }
            }
            completionHandler()
            return
        }
        let deepLink = userInfo["deepLink"] as? String
        if let deepLink, let url = URL(string: deepLink) {
            Task { @MainActor in
                let lower = deepLink.lowercased()
                if lower.contains("tagdos") {
                    TagdosStore.shared.handleDeepLink(url: url)
                    MacOSWindowManager.shared.activateMainWindow(selectingTab: .tagdos)
                } else if lower.contains("prism") {
                    if let comps = URLComponents(url: url, resolvingAgainstBaseURL: false),
                       let targetUrl = comps.queryItems?.first(where: { $0.name == "url" })?.value,
                       !targetUrl.isEmpty {
                        PrismStore.shared.requestOpenInPrism(url: targetUrl, openInNewTab: true)
                    }
                    MacOSWindowManager.shared.activateMainWindow(selectingTab: .prism)
                } else if lower.contains("constellation") {
                    MacOSWindowManager.shared.activateMainWindow()
                }
            }
        }
        completionHandler()
    }
}

@main
struct DailyMacOSApp: App {
    @NSApplicationDelegateAdaptor(AppDelegate.self) private var appDelegate
    @ObservedObject private var settingsService = SettingsService.shared
    @ObservedObject private var weatherService = WeatherService.shared
    @ObservedObject private var healthService = HealthDataService.shared
    @AppStorage("menuBarDisplayMode") private var menuBarDisplayModeRaw: String = MenuBarDisplayMode.iconAndWeather.rawValue
    @Environment(\.scenePhase) private var scenePhase
    @Environment(\.openWindow) private var openWindow
    
    public init() {
        // Prevent a second macOS instance from opening duplicate sockets/timers before AppDelegate terminates it
        if AppDelegate.olderRunningInstance() != nil {
            return
        }

        LoreenFontRegistry.registerIfNeeded()
        LCARSFontRegistry.registerIfNeeded()
        if SettingsService.shared.settings.uiSkin.isLcars && SettingsService.shared.settings.lcarsSoundEffectsEnabled {
            LCARSSoundEngine.shared.warmUpIfNeeded()
        }
        // macOS operates in 100% remote consumer mode for health vitals
        // (no local HealthKit daemon on macOS; telemetry arrives via Supabase sync)
        HealthDataService.shared.localDataProvider = nil
        
        // Start cross-process Darwin notification listener for widget quick logging
        WidgetDarwinMutationListener.shared.startListening()
        MacOSLifecycleCoordinator.shared.start()
        
        // Eagerly trigger initial sync from Supabase and hydrate widget snapshots
        Task { @MainActor in
            await MacOSLifecycleCoordinator.shared.syncIfNeeded(force: false, initialBoot: true)
            await LoreenCustomScriptStore.shared.syncIfNeeded()
            OrbitPresenceMonitor.shared.start()
        }
    }
    
    var body: some Scene {
        // Primary Liquid Glass Window (Single-instance window)
        Window("DayOne", id: "main") {
            RootView()
                .preferredColorScheme(colorScheme)
                .environment(\.dailyUISkin, settingsService.settings.uiSkin)
                .frame(minWidth: 440, minHeight: 650)
                .onOpenURL { url in
                    handleIncomingURL(url)
                }
                .onAppear {
                    MacAppIconManager.shared.syncIcon(force: true)
                }
                .onChange(of: settingsService.settings.uiSkin) { _, newSkin in
                    MacAppIconManager.shared.syncIcon(for: newSkin)
                }
                .onChange(of: settingsService.settings.syncAppIconWithSkin) { _, enabled in
                    MacAppIconManager.shared.syncIcon(syncEnabled: enabled)
                }
                .onChange(of: scenePhase) { _, newPhase in
                    if newPhase == .active {
                        Task { @MainActor in
                            await MacOSLifecycleCoordinator.shared.syncIfNeeded(force: false)
                        }
                    }
                }
        }
        .windowStyle(.hiddenTitleBar)
        .windowToolbarStyle(.unifiedCompact)
        .commands {
            SidebarCommands()
            CommandGroup(replacing: .newItem) {
                Button("Quick Note in TagDoS") {
                    MacOSWindowManager.shared.activateMainWindow(selectingTab: .tagdos)
                }
                .keyboardShortcut("n", modifiers: .command)
            }
            CommandMenu("Navigate") {
                Button("Dashboard") {
                    MacOSWindowManager.shared.activateMainWindow(selectingTab: .dashboard)
                }
                .keyboardShortcut("1", modifiers: .command)
                
                Button("Finances & Markets") {
                    MacOSWindowManager.shared.activateMainWindow(selectingTab: .finances)
                }
                .keyboardShortcut("2", modifiers: .command)
                
                Button("TagDoS Notes & Tasks") {
                    MacOSWindowManager.shared.activateMainWindow(selectingTab: .tagdos)
                }
                .keyboardShortcut("3", modifiers: .command)
                
                Button("Health & Vitals") {
                    MacOSWindowManager.shared.activateMainWindow(selectingTab: .health)
                }
                .keyboardShortcut("4", modifiers: .command)
                
                Button("Habits & Cravings") {
                    MacOSWindowManager.shared.activateMainWindow(selectingTab: .habits)
                }
                .keyboardShortcut("5", modifiers: .command)
                
                Button("Weather & Forecast") {
                    MacOSWindowManager.shared.activateMainWindow(selectingTab: .weather)
                }
                .keyboardShortcut("6", modifiers: .command)
                
                Button("News & Articles") {
                    MacOSWindowManager.shared.activateMainWindow(selectingTab: .news)
                }
                .keyboardShortcut("7", modifiers: .command)
                
                Button("Cosmos & Night Sky") {
                    MacOSWindowManager.shared.activateMainWindow(selectingTab: .cosmos)
                }
                .keyboardShortcut("8", modifiers: .command)
                
                Button("Open Cosmos Observatory Window...") {
                    openWindow(id: "cosmos")
                }
                .keyboardShortcut("8", modifiers: [.command, .option])

                Button("Prism & Web Studio") {
                    MacOSWindowManager.shared.activateMainWindow(selectingTab: .prism)
                }
                .keyboardShortcut("9", modifiers: .command)

                Button("Open Prism Pop-Out Window...") {
                    PrismWindowManager.shared.openPopOutWindow()
                }
                .keyboardShortcut("9", modifiers: [.command, .option])
                
                Divider()
                
                Button("DayOne Glance Companion") {
                    MacOSWindowManager.shared.activateGlanceWindow()
                }
                .keyboardShortcut("0", modifiers: .command)
                
                Button("Sync with Cloud") {
                    Task { @MainActor in
                        await MacOSLifecycleCoordinator.shared.syncIfNeeded(force: true)
                    }
                }
                .keyboardShortcut("r", modifiers: .command)

                if settingsService.settings.loreenVeilUnlocked {
                    Divider()

                    Button(settingsService.settings.loreenVeilEnabled ? "Disable Loreen Veil" : "Enable Loreen Veil") {
                        settingsService.update { $0.loreenVeilEnabled.toggle() }
                        #if canImport(WidgetKit)
                        WidgetCenter.shared.reloadTimelines(ofKind: WidgetDataCoordinator.WidgetKind.tagdos)
                        #endif
                    }
                    .keyboardShortcut("l", modifiers: [.command, .shift])
                }
            }
        }
        
        // On-demand Glance Floating Window (Accessible via ⌘0, Menu Bar, or Navigate menu)
        Window("DayOne Glance", id: "glance") {
            MenuBarCompanionView(
                onOpenFullApp: { requestedTab in
                    MacOSWindowManager.shared.closeGlanceWindow()
                    MacOSWindowManager.shared.activateMainWindow(selectingTab: requestedTab)
                },
                onExitApp: {
                    NSApplication.shared.terminate(nil)
                    DispatchQueue.main.asyncAfter(deadline: .now() + 0.15) {
                        exit(0)
                    }
                }
            )
            .preferredColorScheme(colorScheme)
            .environment(\.dailyUISkin, settingsService.settings.uiSkin)
        }
        .windowStyle(.hiddenTitleBar)
        .windowResizability(.contentSize)

        // Dedicated Cosmos Observatory Window (Can be detached to secondary monitor or full-screen observation)
        Window("Cosmos Observatory", id: "cosmos") {
            CosmosDetailView()
                .preferredColorScheme(.dark)
                .environment(\.dailyUISkin, settingsService.settings.uiSkin)
                .frame(minWidth: 800, minHeight: 600)
        }
        .windowStyle(.hiddenTitleBar)

        // Persistent MenuBarExtra Companion (Quick Drop-down)
        MenuBarExtra {
            MenuBarCompanionView(
                onOpenFullApp: { requestedTab in
                    MacOSWindowManager.shared.closeGlanceWindow()
                    MacOSWindowManager.shared.activateMainWindow(selectingTab: requestedTab)
                },
                onExitApp: {
                    NSApplication.shared.terminate(nil)
                    DispatchQueue.main.asyncAfter(deadline: .now() + 0.15) {
                        exit(0)
                    }
                }
            )
            .preferredColorScheme(colorScheme)
            .environment(\.dailyUISkin, settingsService.settings.uiSkin)
        } label: {
            menuBarLabel
        }
        .menuBarExtraStyle(.window)
    }
    
    @ViewBuilder
    private var menuBarIconImage: some View {
        if settingsService.settings.uiSkin.isLcars {
            Image("MenuBarLcarsIcon")
                .renderingMode(.template)
                .resizable()
                .scaledToFit()
                .frame(width: 16, height: 16)
        } else {
            Image(systemName: "sparkles")
        }
    }

    @ViewBuilder
    private var menuBarLabel: some View {
        switch menuBarDisplayModeRaw {
        case MenuBarDisplayMode.monochrome.rawValue, MenuBarDisplayMode.iconOnly.rawValue:
            menuBarIconImage
        case MenuBarDisplayMode.weather.rawValue:
            let iconName = WeatherConditionHelper.sfSymbol(for: weatherService.currentWeather?.weather.first?.icon ?? "01d")
            HStack(spacing: 3) {
                Image(systemName: iconName)
                if let temp = weatherService.currentWeather?.main.temp {
                    Text("\(Int(round(temp)))°")
                }
            }
        case MenuBarDisplayMode.heartRate.rawValue:
            HStack(spacing: 3) {
                Image(systemName: "heart.fill")
                if let bpm = healthService.latestBpm ?? (healthService.restingBpm > 0 ? healthService.restingBpm : nil) {
                    Text("\(Int(round(bpm)))")
                }
            }
        case MenuBarDisplayMode.iconAndVitals.rawValue:
            HStack(spacing: 3) {
                menuBarIconImage
                if let bpm = healthService.latestBpm ?? (healthService.restingBpm > 0 ? healthService.restingBpm : nil) {
                    Text("♥\(Int(round(bpm)))")
                }
            }
        case MenuBarDisplayMode.iconAndCosmos.rawValue:
            let lat = weatherService.currentWeather?.coord?.lat ?? 44.4323
            let lon = weatherService.currentWeather?.coord?.lon ?? 26.1063
            let moon = AstronomyService.shared.moonPhase(observer: (lat, lon))
            let cond = AstronomyService.shared.evaluateStargazingConditions(
                observer: (lat, lon),
                cloudCoverTotal: weatherService.currentWeather?.clouds?.all,
                cloudCoverLow: nil,
                cloudCoverMid: nil,
                cloudCoverHigh: nil,
                bortleClass: CosmosCatalogService.shared.bortleClass(latitude: lat, longitude: lon)
            )
            HStack(spacing: 3) {
                Image(systemName: moon.quarter.sfSymbol)
                Text("\(cond.score)")
            }
        case MenuBarDisplayMode.iconAndWeather.rawValue, _:
            HStack(spacing: 3) {
                menuBarIconImage
                if let temp = weatherService.currentWeather?.main.temp {
                    Text("\(Int(round(temp)))°")
                }
            }
        }
    }
    
    private var colorScheme: ColorScheme? {
        if settingsService.settings.uiSkin.isLcars {
            return .dark
        }
        switch settingsService.settings.theme {
        case .system: return nil
        case .dark: return .dark
        case .light: return .light
        }
    }
    
    private func handleIncomingURL(_ url: URL) {
        guard url.scheme == "daily" else { return }
        let host = url.host ?? ""
        let path = url.path.lowercased()
        
        let targetTab: NavigationTab
        if host == "habits" || path.contains("habits") {
            targetTab = .habits
        } else if host == "finances" || path.contains("finances") || path.contains("money") {
            targetTab = .finances
        } else if host == "health" || path.contains("health") || path.contains("readiness") || path.contains("sleep") || path.contains("stress") {
            if path.contains("readiness") {
                HealthDataService.shared.activeSubTab = .readiness
            } else if path.contains("sleep") {
                HealthDataService.shared.activeSubTab = .sleep
            } else if path.contains("stress") {
                HealthDataService.shared.activeSubTab = .stress
            }
            targetTab = .health
        } else if host == "weather" || path.contains("weather") {
            targetTab = .weather
        } else if host == "cosmos" || path.contains("cosmos") {
            targetTab = .cosmos
        } else if host == "tagdos" || path.contains("tagdos") {
            TagdosStore.shared.handleDeepLink(url: url)
            targetTab = .tagdos
        } else if host == "poesis" || path.contains("poesis") || host == "personal-log" {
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
            targetTab = .poesis
        } else if host == "news" || path.contains("news") {
            targetTab = .news
        } else if host == "prism" || path.contains("prism") {
            if let comps = URLComponents(url: url, resolvingAgainstBaseURL: false),
               let targetUrl = comps.queryItems?.first(where: { $0.name == "url" })?.value,
               !targetUrl.isEmpty {
                PrismStore.shared.requestOpenInPrism(url: targetUrl)
            }
            targetTab = .prism
        } else {
            targetTab = .dashboard
        }
        
        MacOSWindowManager.shared.activateMainWindow(selectingTab: targetTab)
    }
}
