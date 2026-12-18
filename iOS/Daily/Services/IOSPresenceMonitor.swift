import Foundation
import UIKit
import SwiftUI
import AudioToolbox
import AVFoundation
import UserNotifications
#if canImport(ActivityKit)
import ActivityKit
#endif
import DailyCore

@MainActor
private final class OrbitIOSFindRinger {
    static let shared = OrbitIOSFindRinger()
    private var ringTask: Task<Void, Never>?

    func startRinging(sourceDeviceName: String) {
        stop()
        try? AVAudioSession.sharedInstance().setCategory(.playback, options: [.duckOthers])
        try? AVAudioSession.sharedInstance().setActive(true)

        let content = UNMutableNotificationContent()
        content.title = "Find My Device"
        content.body = "\(sourceDeviceName) is ringing this device"
        content.sound = .default
        content.userInfo = ["orbit_action": "find_ping"]
        UNUserNotificationCenter.current().add(
            UNNotificationRequest(identifier: "orbit-find-ring", content: content, trigger: nil)
        )

        ringTask = Task { @MainActor in
            let feedback = UINotificationFeedbackGenerator()
            for _ in 0..<20 {
                guard !Task.isCancelled else { break }
                AudioServicesPlayAlertSound(1005)
                feedback.notificationOccurred(.warning)
                try? await Task.sleep(nanoseconds: 1_200_000_000)
            }
            try? AVAudioSession.sharedInstance().setActive(false, options: .notifyOthersOnDeactivation)
        }
    }

    func stop() {
        ringTask?.cancel()
        ringTask = nil
        UNUserNotificationCenter.current().removeDeliveredNotifications(withIdentifiers: ["orbit-find-ring"])
        try? AVAudioSession.sharedInstance().setActive(false, options: .notifyOthersOnDeactivation)
    }
}

@MainActor
private enum OrbitIOSTorchController {
    static func readTorchOn() -> Bool? {
        guard let device = AVCaptureDevice.default(for: .video), device.hasTorch else { return nil }
        return device.isTorchActive
    }

    static func handle(mode: String) -> (ok: Bool, on: Bool, message: String) {
        guard let device = AVCaptureDevice.default(for: .video), device.hasTorch, device.isTorchAvailable else {
            return (false, false, "Flashlight unavailable")
        }
        let targetOn: Bool = switch mode.lowercased() {
        case "on", "true": true
        case "off", "false": false
        default: !device.isTorchActive
        }
        do {
            try device.lockForConfiguration()
            device.torchMode = targetOn ? .on : .off
            device.unlockForConfiguration()
            return (true, targetOn, targetOn ? "Torch ON" : "Torch OFF")
        } catch {
            return (false, device.isTorchActive, "Torch busy")
        }
    }
}

/// Monitors iOS Presence telemetry (foreground/background, battery level & charging state)
/// and manages battery-safe Realtime lifecycle on scene transitions.
@MainActor
public final class IOSPresenceMonitor {
    public static let shared = IOSPresenceMonitor()

    private var isConfigured = false
    private var observers: [NSObjectProtocol] = []
    private static var breathingHapticsTask: Task<Void, Never>?

    private init() {}

    public func configureIfNeeded(isFoldable: Bool = false) {
        guard !isConfigured else { return }
        isConfigured = true

        UIDevice.current.isBatteryMonitoringEnabled = true
        let name = UIDevice.current.name.trimmingCharacters(in: .whitespacesAndNewlines)
        let displayName = name.isEmpty ? "iPhone" : name
        let formFactor: OrbitDeviceFormFactor = isFoldable ? .foldable : .phone

        OrbitConstellationService.shared.configure(
            platform: .ios,
            formFactor: formFactor,
            displayName: displayName,
            capabilities: OrbitDeviceCapabilities(
                canBeam: true,
                canClipboard: true,
                canScreenDirector: true,
                canLoreenVeil: true,
                canVolume: false,
                canLock: false,
                canFindRing: true,
                canMedia: false,
                canSlides: false,
                canCameraShutter: true,
                canTorch: true,
                canNudge: true,
                canShortcuts: true
            )
        )

        OrbitConstellationService.shared.onTorchCommand = { mode in
            OrbitIOSTorchController.handle(mode: mode)
        }
        OrbitConstellationService.shared.onReadTorchState = {
            OrbitIOSTorchController.readTorchOn()
        }
        OrbitConstellationService.shared.onHapticNudgeCommand = { _, _ in
            Task { @MainActor in
                let gen = UIImpactFeedbackGenerator(style: .heavy)
                gen.prepare()
                gen.impactOccurred(intensity: 1.0)
                try? await Task.sleep(nanoseconds: 160_000_000)
                gen.impactOccurred(intensity: 0.85)
            }
        }
        OrbitConstellationService.shared.onShortcutCommand = { name in
            guard let encoded = name.addingPercentEncoding(withAllowedCharacters: .urlQueryAllowed),
                  let url = URL(string: "shortcuts://run-shortcut?name=\(encoded)") else {
                return (false, "Invalid shortcut name")
            }
            Task { @MainActor in
                UIApplication.shared.open(url)
            }
            return (true, "Running \(name)")
        }

        let center = NotificationCenter.default
        observers.append(
            center.addObserver(forName: UIDevice.batteryLevelDidChangeNotification, object: nil, queue: .main) { [weak self] _ in
                Task { @MainActor in self?.refreshTelemetry(interaction: false) }
            }
        )
        observers.append(
            center.addObserver(forName: UIDevice.batteryStateDidChangeNotification, object: nil, queue: .main) { [weak self] _ in
                Task { @MainActor in self?.refreshTelemetry(interaction: false) }
            }
        )
        observers.append(
            center.addObserver(forName: .orbitConstellationFindPingReceived, object: nil, queue: .main) { notification in
                let alert = notification.object as? OrbitFindRingAlert
                Task { @MainActor in
                    OrbitIOSFindRinger.shared.startRinging(sourceDeviceName: alert?.sourceDeviceName ?? "Orbit Device")
                }
            }
        )
        observers.append(
            center.addObserver(forName: .orbitConstellationFindRingStopped, object: nil, queue: .main) { _ in
                Task { @MainActor in
                    OrbitIOSFindRinger.shared.stop()
                }
            }
        )
        observers.append(
            center.addObserver(forName: .orbitConstellationDropReceived, object: nil, queue: .main) { notification in
                guard let drop = notification.object as? OrbitDropItem else { return }
                Task { @MainActor in
                    guard OrbitConstellationService.shared.markDropNotified(drop.id.uuidString.lowercased()) else { return }
                    let content = UNMutableNotificationContent()
                    content.title = drop.notificationTitle
                    content.body = drop.notificationBody
                    content.sound = .default
                    if let url = drop.url, !url.isEmpty,
                       let encoded = url.addingPercentEncoding(withAllowedCharacters: .urlQueryAllowed) {
                        content.userInfo = ["deepLink": "daily://prism?url=\(encoded)"]
                    } else {
                        content.userInfo = ["deepLink": "daily://constellation"]
                    }
                    let req = UNNotificationRequest(
                        identifier: "orbit-drop-\(drop.id.uuidString.lowercased())",
                        content: content,
                        trigger: nil
                    )
                    try? await UNUserNotificationCenter.current().add(req)
                }
            }
        )
        observers.append(
            center.addObserver(forName: .orbitConstellationCameraInviteReceived, object: nil, queue: .main) { notification in
                guard let invite = notification.object as? OrbitCameraShareInvite else { return }
                Task { @MainActor in
                    let content = UNMutableNotificationContent()
                    content.title = "Camera Share · \(invite.sourceDeviceName)"
                    content.body = "\(invite.sourceDeviceName) wants to share camera"
                    content.sound = .default
                    content.interruptionLevel = .timeSensitive
                    content.categoryIdentifier = "ORBIT_CAMERA_INVITE"
                    content.userInfo = [
                        "orbit_action": "camera_share",
                        "session_id": invite.sessionId,
                        "camera_token": invite.cameraToken,
                        "source_device_key": invite.sourceDeviceKey,
                        "source_device_name": invite.sourceDeviceName,
                        "facing": invite.facing,
                        "platform": invite.sourcePlatform.rawValue,
                        "zoom_options": invite.availableZooms.map { String(format: "%.2f", $0) }.joined(separator: ",")
                    ]
                    let req = UNNotificationRequest(
                        identifier: "orbit-cam-inv-\(invite.sessionId)",
                        content: content,
                        trigger: nil
                    )
                    try? await UNUserNotificationCenter.current().add(req)
                }
            }
        )
        observers.append(
            center.addObserver(forName: .orbitConstellationCameraInviteCleared, object: nil, queue: .main) { notification in
                guard let sid = notification.object as? String, !sid.isEmpty else { return }
                UNUserNotificationCenter.current().removeDeliveredNotifications(withIdentifiers: ["orbit-cam-inv-\(sid)"])
            }
        )

        OrbitConstellationService.shared.onSyncedBreathingCommand = { session in
            Task { @MainActor in
                Self.handleBreathingLiveActivity(session: session)
            }
        }
    }

    private static func handleBreathingLiveActivity(session: OrbitSyncedBreathingSession?) {
        breathingHapticsTask?.cancel()
        breathingHapticsTask = nil

        if let session {
            let totalSec = max(16, session.durationSec)
            breathingHapticsTask = Task { @MainActor in
                let soft = UIImpactFeedbackGenerator(style: .soft)
                let light = UIImpactFeedbackGenerator(style: .light)
                let rigid = UIImpactFeedbackGenerator(style: .rigid)
                let cycles = max(1, totalSec / 16)
                for _ in 0..<cycles {
                    if Task.isCancelled { break }
                    soft.impactOccurred(intensity: 0.9)
                    try? await Task.sleep(nanoseconds: 4_000_000_000)
                    if Task.isCancelled { break }
                    light.impactOccurred(intensity: 0.55)
                    try? await Task.sleep(nanoseconds: 4_000_000_000)
                    if Task.isCancelled { break }
                    rigid.impactOccurred(intensity: 0.8)
                    try? await Task.sleep(nanoseconds: 4_000_000_000)
                    if Task.isCancelled { break }
                    light.impactOccurred(intensity: 0.45)
                    try? await Task.sleep(nanoseconds: 4_000_000_000)
                }
            }
        }

        #if canImport(ActivityKit)
        if #available(iOS 16.2, *) {
            Task {
                for existing in Activity<OrbitBreathingActivityAttributes>.activities {
                    await existing.end(nil, dismissalPolicy: .immediate)
                }
                guard let session, ActivityAuthorizationInfo().areActivitiesEnabled else { return }
                let endsAt = Date().addingTimeInterval(TimeInterval(max(10, session.durationSec)))
                let attrs = OrbitBreathingActivityAttributes(sessionId: session.id, title: session.label)
                let state = OrbitBreathingActivityAttributes.ContentState(
                    phaseLabel: "Inhale · Exhale 4-4",
                    endsAt: endsAt,
                    sourceDeviceName: session.sourceDeviceName
                )
                let content = ActivityContent(state: state, staleDate: endsAt)
                _ = try? Activity.request(attributes: attrs, content: content, pushType: nil)
            }
        }
        #endif
    }

    public func handleScenePhase(_ phase: ScenePhase) {
        configureIfNeeded()
        switch phase {
        case .active:
            Task {
                await OrbitConstellationService.shared.start()
                refreshTelemetry(interaction: true)
            }
        case .inactive:
            refreshTelemetry(interaction: false)
        case .background:
            OrbitConstellationService.shared.updateLocalState(state: .background, interactionOccurred: false)
            var bgTask: UIBackgroundTaskIdentifier = .invalid
            bgTask = UIApplication.shared.beginBackgroundTask(withName: "OrbitConstellationStop") {
                if bgTask != .invalid {
                    UIApplication.shared.endBackgroundTask(bgTask)
                    bgTask = .invalid
                }
            }
            Task {
                await OrbitConstellationService.shared.stop()
                if bgTask != .invalid {
                    UIApplication.shared.endBackgroundTask(bgTask)
                    bgTask = .invalid
                }
            }
        @unknown default:
            break
        }
    }

    public func refreshTelemetry(interaction: Bool = false, activeModule: String? = nil) {
        let level = UIDevice.current.batteryLevel
        let pct: Int? = level >= 0 ? Int((level * 100.0).rounded()) : nil

        let batState: OrbitBatteryState = switch UIDevice.current.batteryState {
        case .charging: .charging
        case .full: .full
        case .unplugged: .unplugged
        default: .unknown
        }

        let activeTab = PrismStore.shared.activeTab
        let handoff: OrbitHandoffContext? = {
            if let tab = activeTab, !tab.isPrivate, !tab.url.isEmpty, tab.url != "about:blank" {
                return OrbitHandoffContext(type: "prism_tab", title: tab.title.isEmpty ? tab.domain : tab.title, url: tab.url)
            }
            return nil
        }()

        OrbitConstellationService.shared.updateLocalState(
            state: .active,
            batteryPct: pct,
            batteryState: batState,
            activeModule: activeModule,
            handoff: .some(handoff),
            torchOn: OrbitIOSTorchController.readTorchOn(),
            interactionOccurred: interaction
        )
        Task {
            await OrbitConstellationService.shared.evaluateAndDispatchBatteryGuardian(
                batteryPct: pct,
                batteryState: batState
            )
        }
    }
}
