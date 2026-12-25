import SwiftUI
import UIKit
import UserNotifications
import DailyCore
#if canImport(WidgetKit)
import WidgetKit
#endif

private final class DailyAppDelegate: NSObject, UIApplicationDelegate {
    func application(
        _ application: UIApplication,
        didFinishLaunchingWithOptions launchOptions: [UIApplication.LaunchOptionsKey: Any]? = nil
    ) -> Bool {
        let camAccept = UNNotificationAction(identifier: "ORBIT_CAM_ACCEPT", title: "Accept", options: [.foreground])
        let camDecline = UNNotificationAction(identifier: "ORBIT_CAM_DECLINE", title: "Decline", options: [.destructive])
        let camCategory = UNNotificationCategory(
            identifier: "ORBIT_CAMERA_INVITE",
            actions: [camAccept, camDecline],
            intentIdentifiers: []
        )
        let posAllow = UNNotificationAction(identifier: "POSITRON_ALLOW", title: "Approve", options: [])
        let posDeny = UNNotificationAction(identifier: "POSITRON_DENY", title: "Deny", options: [.destructive])
        let posCategory = UNNotificationCategory(
            identifier: "POSITRON_APPROVAL",
            actions: [posAllow, posDeny],
            intentIdentifiers: []
        )
        UNUserNotificationCenter.current().setNotificationCategories([camCategory, posCategory])
        Task {
            _ = try? await UNUserNotificationCenter.current().requestAuthorization(options: [.alert, .sound, .badge])
            await MainActor.run {
                application.registerForRemoteNotifications()
            }
        }
        return true
    }

    func application(_ application: UIApplication, didRegisterForRemoteNotificationsWithDeviceToken deviceToken: Data) {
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

    func application(
        _ application: UIApplication,
        didFailToRegisterForRemoteNotificationsWithError error: Error
    ) {
        print("[APNs iOS] Registration notice: \(error.localizedDescription)")
    }

    func application(
        _ application: UIApplication,
        didReceiveRemoteNotification userInfo: [AnyHashable: Any],
        fetchCompletionHandler completionHandler: @escaping (UIBackgroundFetchResult) -> Void
    ) {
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
                completionHandler(.newData)
                return
            } else if action == "haptic_nudge" {
                Task { @MainActor in
                    OrbitConstellationService.shared.handleIncomingPushNudge(
                        sourceDeviceKey: sourceKey,
                        sourceDeviceName: sourceName,
                        label: "Ping",
                        cmdId: cmdId
                    )
                }
                completionHandler(.newData)
                return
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
                completionHandler(.newData)
                return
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
                completionHandler(.newData)
                return
            }
        }
        completionHandler(.noData)
    }
}

private final class DailyNotificationDelegate: NSObject, UNUserNotificationCenterDelegate, @unchecked Sendable {
    static let shared = DailyNotificationDelegate()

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
                    await service.acceptCameraShare(invite)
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
                }
            }
            completionHandler()
            return
        }
        if let action = userInfo["orbit_action"] as? String, action == "positron_approval_needed" {
            let missionId = (userInfo["mission_id"] as? String) ?? ""
            let requestId = (userInfo["request_id"] as? String) ?? ""
            let actionId = response.actionIdentifier
            if !missionId.isEmpty && (actionId == "POSITRON_ALLOW" || actionId == "POSITRON_DENY") {
                let decision = actionId == "POSITRON_ALLOW" ? "allow" : "deny"
                Task { @MainActor in
                    await PositronStore.shared.submitCloudApproval(missionId: missionId, requestId: requestId, decision: decision)
                }
            } else {
                NotificationCenter.default.post(name: .dailySelectTab, object: NavigationTab.positron)
            }
            completionHandler()
            return
        }
        if let action = userInfo["orbit_action"] as? String, action == "positron_mission_done" {
            NotificationCenter.default.post(name: .dailySelectTab, object: NavigationTab.positron)
            completionHandler()
            return
        }
        let deepLink = userInfo["deepLink"] as? String
        if let deepLink, let url = URL(string: deepLink) {
            Task { @MainActor in
                if deepLink.lowercased().contains("tagdos") {
                    TagdosStore.shared.handleDeepLink(url: url)
                    NotificationCenter.default.post(name: .dailySelectTab, object: NavigationTab.tagdos)
                }
            }
        }
        completionHandler()
    }
}

@main
struct DailyApp: App {
    @UIApplicationDelegateAdaptor(DailyAppDelegate.self) private var appDelegate
    @ObservedObject private var settingsService = SettingsService.shared
    @Environment(\.scenePhase) private var scenePhase
    
    public init() {
        LoreenFontRegistry.registerIfNeeded()
        LCARSFontRegistry.registerIfNeeded()
        if SettingsService.shared.settings.uiSkin.isLcars && SettingsService.shared.settings.lcarsSoundEffectsEnabled {
            LCARSSoundEngine.shared.warmUpIfNeeded()
        }
        UNUserNotificationCenter.current().delegate = DailyNotificationDelegate.shared

        // Wire native Apple HealthKit provider into HealthDataService
        HealthDataService.shared.localDataProvider = HealthKitManager.shared

        // Listen for interactive WidgetKit mutations across processes on iOS
        WidgetDarwinMutationListener.shared.startListening()
        IOSPresenceMonitor.shared.configureIfNeeded()
        
        // Eagerly initiate HealthKit authorization, custom scripts, and Constellation mesh in parallel
        Task {
            await OrbitConstellationService.shared.start()
        }
        Task {
            _ = await HealthKitManager.shared.ensureAuthorized()
            await LoreenCustomScriptStore.shared.syncIfNeeded()
        }
    }
    
    var body: some Scene {
        WindowGroup {
            RootView()
                .preferredColorScheme(colorScheme)
                .environment(\.dailyUISkin, settingsService.settings.uiSkin)
                .onAppear {
                    AppIconManager.shared.syncIcon()
                }
                .onChange(of: settingsService.settings.uiSkin) { _, newSkin in
                    AppIconManager.shared.syncIcon(for: newSkin)
                }
                .onChange(of: settingsService.settings.syncAppIconWithSkin) { _, enabled in
                    AppIconManager.shared.syncIcon(syncEnabled: enabled)
                }
        }
        .onChange(of: scenePhase) { _, newPhase in
            IOSPresenceMonitor.shared.handleScenePhase(newPhase)
            if newPhase == .active {
                Task { @MainActor in
                    SmartLedgerStore.shared.reloadFromStorage()
                    TagdosStore.shared.loadFromStorage()
                    TagdosStore.shared.syncWithWidgets()
                    let habitsRolledOver = HabitsService.shared.checkMidnightRolloverIfNeeded()
                    let healthRolledOver = HealthDataService.shared.checkMidnightRolloverIfNeeded()
                    let rolloverState = WidgetDataCoordinator.shared.consumePendingWidgetRolloverReload()
                    let effectiveDayRollover = habitsRolledOver || healthRolledOver || rolloverState.dayChanged
                    await HabitsService.shared.syncForForegroundTransition(dayRolledOver: effectiveDayRollover)
                    await HealthDataService.shared.refreshIfStale()
                    await WeatherService.shared.refreshWeatherIfStale()
                    await NewsService.shared.refreshIfStale()
                    await SmartBriefingService.shared.syncForForegroundTransition(dayOrSlotChanged: effectiveDayRollover || rolloverState.slotChanged)
                    #if canImport(WidgetKit)
                    if effectiveDayRollover {
                        WidgetCenter.shared.reloadAllTimelines()
                    } else if rolloverState.slotChanged {
                        WidgetDataCoordinator.shared.reloadTimelines(kinds: [WidgetDataCoordinator.WidgetKind.combined])
                    }
                    #endif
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
}
