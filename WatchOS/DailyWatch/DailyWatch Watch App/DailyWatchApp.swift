import SwiftUI
import WatchKit
import UserNotifications

class ExtensionDelegate: NSObject, WKApplicationDelegate, UNUserNotificationCenterDelegate {
    func applicationDidFinishLaunching() {
        UNUserNotificationCenter.current().delegate = self
        let approveAction = UNNotificationAction(identifier: "POSITRON_ALLOW", title: "Approve", options: [])
        let denyAction = UNNotificationAction(identifier: "POSITRON_DENY", title: "Deny", options: [.destructive])
        let posCategory = UNNotificationCategory(identifier: "POSITRON_APPROVAL", actions: [approveAction, denyAction], intentIdentifiers: [])
        UNUserNotificationCenter.current().setNotificationCategories([posCategory])
        Task {
            _ = try? await UNUserNotificationCenter.current().requestAuthorization(options: [.alert, .sound, .badge])
            await MainActor.run {
                WKApplication.shared().registerForRemoteNotifications()
            }
        }
    }

    private func detectApnsEnvironment() -> String {
        if let profileURL = Bundle.main.url(forResource: "embedded", withExtension: "mobileprovision"),
           let content = try? String(contentsOf: profileURL, encoding: .isoLatin1),
           let keyRange = content.range(of: "<key>aps-environment</key>") {
            let tail = content[keyRange.upperBound...]
            let window = tail.prefix(160)
            if window.contains("<string>development</string>") {
                return "sandbox"
            }
            if window.contains("<string>production</string>") {
                return "production"
            }
        }
        #if DEBUG
        return "sandbox"
        #else
        return "production"
        #endif
    }

    func didRegisterForRemoteNotifications(withDeviceToken deviceToken: Data) {
        let hex = deviceToken.map { String(format: "%02x", $0) }.joined()
        let pushEnv = detectApnsEnvironment()
        let topic = Bundle.main.bundleIdentifier
        Task { @MainActor in
            await WatchConstellationStore.shared.registerPushToken(
                tokenHex: hex,
                env: pushEnv,
                topic: topic
            )
        }
    }

    func didFailToRegisterForRemoteNotificationsWithError(_ error: Error) {
        print("[APNs watchOS] Registration notice: \(error.localizedDescription)")
    }

    func userNotificationCenter(
        _ center: UNUserNotificationCenter,
        willPresent notification: UNNotification
    ) async -> UNNotificationPresentationOptions {
        let userInfo = notification.request.content.userInfo
        if let action = userInfo["orbit_action"] as? String {
            let sourceName = (userInfo["source_device_name"] as? String) ?? "Orbit Device"
            let cmdId = (userInfo["cmd_id"] as? String) ?? UUID().uuidString.lowercased()
            if action == "find_ping" {
                await MainActor.run {
                    WatchConstellationStore.shared.triggerWristRingAlert(sourceDeviceName: sourceName)
                }
            } else if action == "haptic_nudge" {
                await MainActor.run {
                    WatchConstellationStore.shared.handleIncomingPushNudge(sourceDeviceName: sourceName, label: "Ping", cmdId: cmdId)
                }
                return [.banner, .list]
            } else if action == "screen_director", let mod = userInfo["module"] as? String {
                await MainActor.run {
                    WatchConstellationStore.shared.applyRemoteScreenDirector(module: mod, sourceDeviceName: sourceName, cmdId: cmdId)
                }
                return []
            } else if action == "wake_drop" {
                let sourceKey = (userInfo["source_device_key"] as? String) ?? "remote"
                let dropId = (userInfo["drop_id"] as? String) ?? cmdId
                let dropType = (userInfo["drop_type"] as? String) ?? "quick_note"
                let aps = userInfo["aps"] as? [String: Any]
                let alert = aps?["alert"] as? [String: Any]
                let title = (userInfo["title"] as? String) ?? (alert?["title"] as? String)
                let body = (userInfo["text"] as? String) ?? (alert?["body"] as? String)
                let url = userInfo["url"] as? String
                await MainActor.run {
                    WatchConstellationStore.shared.handleIncomingPushDrop(
                        dropId: dropId,
                        sourceDeviceKey: sourceKey,
                        sourceDeviceName: sourceName,
                        dropType: dropType,
                        title: title,
                        body: body,
                        url: url
                    )
                }
                return [.banner, .sound, .list]
            }
        }
        return [.banner, .sound, .list]
    }

    func userNotificationCenter(
        _ center: UNUserNotificationCenter,
        didReceive response: UNNotificationResponse
    ) async {
        let userInfo = response.notification.request.content.userInfo
        if let action = userInfo["orbit_action"] as? String {
            let sourceName = (userInfo["source_device_name"] as? String) ?? "Orbit Device"
            let cmdId = (userInfo["cmd_id"] as? String) ?? UUID().uuidString.lowercased()
            if action == "find_ping" {
                await MainActor.run {
                    WatchConstellationStore.shared.stopWristRingAlert()
                }
            } else if action == "screen_director", let mod = userInfo["module"] as? String {
                await MainActor.run {
                    WatchConstellationStore.shared.applyRemoteScreenDirector(module: mod, sourceDeviceName: sourceName, cmdId: cmdId)
                }
            } else if action == "positron_approval_needed" {
                let missionId = (userInfo["mission_id"] as? String) ?? ""
                let requestId = (userInfo["request_id"] as? String) ?? ""
                if !missionId.isEmpty && (response.actionIdentifier == "POSITRON_ALLOW" || response.actionIdentifier == "POSITRON_DENY") {
                    let decision = response.actionIdentifier == "POSITRON_ALLOW" ? "allow" : "deny"
                    await WatchPositronStore.shared.submitApproval(missionId: missionId, requestId: requestId, decision: decision)
                } else {
                    await MainActor.run {
                        WatchConstellationStore.shared.pendingNavigateTab = 7
                    }
                }
            } else if action == "positron_mission_done" {
                await MainActor.run {
                    WatchConstellationStore.shared.pendingNavigateTab = 7
                }
            }
        }
    }

    func didReceiveRemoteNotification(_ userInfo: [AnyHashable: Any]) async -> WKBackgroundFetchResult {
        if let action = userInfo["orbit_action"] as? String {
            let sourceName = (userInfo["source_device_name"] as? String) ?? "Orbit Device"
            let cmdId = (userInfo["cmd_id"] as? String) ?? UUID().uuidString.lowercased()
            if action == "find_ping" {
                await MainActor.run {
                    WatchConstellationStore.shared.triggerWristRingAlert(sourceDeviceName: sourceName)
                }
                return .newData
            } else if action == "haptic_nudge" {
                await MainActor.run {
                    WatchConstellationStore.shared.handleIncomingPushNudge(sourceDeviceName: sourceName, label: "Ping", cmdId: cmdId)
                }
                return .newData
            } else if action == "screen_director", let mod = userInfo["module"] as? String {
                await MainActor.run {
                    WatchConstellationStore.shared.applyRemoteScreenDirector(module: mod, sourceDeviceName: sourceName, cmdId: cmdId)
                }
                return .newData
            } else if action == "wake_drop" {
                let sourceKey = (userInfo["source_device_key"] as? String) ?? "remote"
                let dropId = (userInfo["drop_id"] as? String) ?? cmdId
                let dropType = (userInfo["drop_type"] as? String) ?? "quick_note"
                let aps = userInfo["aps"] as? [String: Any]
                let alert = aps?["alert"] as? [String: Any]
                let title = (userInfo["title"] as? String) ?? (alert?["title"] as? String)
                let body = (userInfo["text"] as? String) ?? (alert?["body"] as? String)
                let url = userInfo["url"] as? String
                await MainActor.run {
                    WatchConstellationStore.shared.handleIncomingPushDrop(
                        dropId: dropId,
                        sourceDeviceKey: sourceKey,
                        sourceDeviceName: sourceName,
                        dropType: dropType,
                        title: title,
                        body: body,
                        url: url
                    )
                }
                return .newData
            }
        }
        return .noData
    }

    func handle(_ backgroundTasks: Set<WKRefreshBackgroundTask>) {
        for task in backgroundTasks {
            switch task {
            case let backgroundTask as WKApplicationRefreshBackgroundTask:
                Task {
                    // Flush any offline habit actions (Health is 100% consumer-only via companion iPhone BLE)
                    await OfflineSyncManager.shared.processQueue()
                    
                    // Schedule next task (respects the user's setting, defaults to 30 mins)
                    let syncFreq = UserDefaults.standard.integer(forKey: "WatchSyncFrequency")
                    let intervalMinutes = syncFreq > 0 ? syncFreq : 30
                    let nextDate = Date().addingTimeInterval(TimeInterval(intervalMinutes * 60))
                    
                    WKExtension.shared().scheduleBackgroundRefresh(withPreferredDate: nextDate, userInfo: nil) { error in
                        if let error = error {
                            print("Error scheduling next refresh: \(error)")
                        }
                    }
                    
                    backgroundTask.setTaskCompletedWithSnapshot(false)
                }
            default:
                task.setTaskCompletedWithSnapshot(false)
            }
        }
    }
}

@main
struct DailyWatchApp: App {
    @WKApplicationDelegateAdaptor(ExtensionDelegate.self) var extensionDelegate
    
    // Initialize our WCSessionManager and WatchHabitStore on app start
    @StateObject private var sessionManager = WatchSessionManager.shared
    @StateObject private var habitStore = WatchHabitStore.shared
    @StateObject private var themeManager = WatchThemeManager.shared
    @Environment(\.scenePhase) private var scenePhase
    
    init() {
        WatchLCARSFontRegistry.registerIfNeeded()
        // Force evaluation of singletons immediately on launch
        _ = WatchSessionManager.shared
        _ = WatchHabitStore.shared
        _ = WatchThemeManager.shared
    }
    
    var body: some Scene {
        WindowGroup {
            ContentView()
                .environmentObject(themeManager)
        }
        .onChange(of: scenePhase) { oldPhase, newPhase in
            if newPhase == .active {
                // Proactively refresh the Supabase session after watchOS sleep
                sessionManager.onAppBecameActive()
                WKApplication.shared().registerForRemoteNotifications()
                
                // Eagerly flush any offline habits and refresh throttled habit state
                // (Health telemetry is synced exclusively through the companion iPhone over BLE)
                Task {
                    await OfflineSyncManager.shared.processQueue()
                    habitStore.fetchFullSync(force: false)
                }
                
                // Ensure the background refresh loop is running
                let syncFreq = UserDefaults.standard.integer(forKey: "WatchSyncFrequency")
                let intervalMinutes = syncFreq > 0 ? syncFreq : 30
                let nextDate = Date().addingTimeInterval(TimeInterval(intervalMinutes * 60))
                WKExtension.shared().scheduleBackgroundRefresh(withPreferredDate: nextDate, userInfo: nil) { _ in }
            }
        }
    }
}
