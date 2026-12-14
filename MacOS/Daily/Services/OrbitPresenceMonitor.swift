import Foundation
import AppKit
import DailyCore
import CoreGraphics
import IOKit.ps
import UserNotifications

@MainActor
private final class OrbitMacFindRinger {
    static let shared = OrbitMacFindRinger()
    private var ringTask: Task<Void, Never>?

    func startRinging(sourceDeviceName: String) {
        stop()

        let content = UNMutableNotificationContent()
        content.title = "Find My Mac"
        content.body = "\(sourceDeviceName) is ringing this Mac"
        content.sound = .default
        content.userInfo = ["orbit_action": "find_ping", "deepLink": "daily://constellation"]
        UNUserNotificationCenter.current().add(
            UNNotificationRequest(identifier: "orbit-find-ring-mac", content: content, trigger: nil)
        )

        ringTask = Task { @MainActor in
            for _ in 0..<20 {
                guard !Task.isCancelled else { break }
                if let sound = NSSound(named: "Glass") ?? NSSound(named: "Ping") {
                    sound.play()
                } else {
                    NSSound.beep()
                }
                try? await Task.sleep(nanoseconds: 1_200_000_000)
            }
        }
    }

    func stop() {
        ringTask?.cancel()
        ringTask = nil
        UNUserNotificationCenter.current().removeDeliveredNotifications(withIdentifiers: ["orbit-find-ring-mac"])
    }
}

/// Monitors macOS Presence state (active / idle / locked / sleeping) and battery telemetry
/// strictly within App Sandbox boundaries (zero private APIs, 0.0% idle CPU).
@MainActor
public final class OrbitPresenceMonitor {
    public static let shared = OrbitPresenceMonitor()

    private var isStarted = false
    private var isLocked = false
    private var isScreenAsleep = false
    private var heartbeatTimer: Timer?
    private var workspaceObservers: [NSObjectProtocol] = []
    private var distributedObservers: [NSObjectProtocol] = []

    private init() {}

    public func start() {
        guard !isStarted else { return }
        isStarted = true

        let hostName = Host.current().localizedName?.trimmingCharacters(in: .whitespacesAndNewlines)
        let displayName = (hostName?.isEmpty == false ? hostName! : "Mac")
        OrbitConstellationService.shared.configure(
            platform: .macos,
            formFactor: .desktop,
            displayName: displayName,
            capabilities: OrbitDeviceCapabilities(
                canBeam: true,
                canClipboard: true,
                canScreenDirector: true,
                canLoreenVeil: true,
                canVolume: true,
                canLock: false,
                canFindRing: true
            )
        )

        let wsCenter = NSWorkspace.shared.notificationCenter
        workspaceObservers.append(
            wsCenter.addObserver(forName: NSWorkspace.screensDidSleepNotification, object: nil, queue: .main) { [weak self] _ in
                Task { @MainActor in
                    self?.isScreenAsleep = true
                    self?.refreshTelemetry(interaction: false)
                }
            }
        )
        workspaceObservers.append(
            wsCenter.addObserver(forName: NSWorkspace.screensDidWakeNotification, object: nil, queue: .main) { [weak self] _ in
                Task { @MainActor in
                    self?.isScreenAsleep = false
                    self?.refreshTelemetry(interaction: true)
                }
            }
        )

        let distCenter = DistributedNotificationCenter.default()
        distributedObservers.append(
            distCenter.addObserver(forName: NSNotification.Name("com.apple.screenIsLocked"), object: nil, queue: .main) { [weak self] _ in
                Task { @MainActor in
                    self?.isLocked = true
                    self?.refreshTelemetry(interaction: false)
                }
            }
        )
        distributedObservers.append(
            distCenter.addObserver(forName: NSNotification.Name("com.apple.screenIsUnlocked"), object: nil, queue: .main) { [weak self] _ in
                Task { @MainActor in
                    self?.isLocked = false
                    self?.refreshTelemetry(interaction: true)
                }
            }
        )

        // Surface local notification when an Orbit Drop arrives while Mac Daily is inactive
        NotificationCenter.default.addObserver(
            forName: .orbitConstellationDropReceived,
            object: nil,
            queue: .main
        ) { [weak self] notification in
            guard let drop = notification.object as? OrbitDropItem else { return }
            Task { @MainActor in
                self?.postDropNotificationIfInactive(drop)
            }
        }

        NotificationCenter.default.addObserver(
            forName: .orbitConstellationFindPingReceived,
            object: nil,
            queue: .main
        ) { notification in
            let alert = notification.object as? OrbitFindRingAlert
            Task { @MainActor in
                OrbitMacFindRinger.shared.startRinging(sourceDeviceName: alert?.sourceDeviceName ?? "Orbit Device")
            }
        }

        NotificationCenter.default.addObserver(
            forName: .orbitConstellationFindRingStopped,
            object: nil,
            queue: .main
        ) { _ in
            Task { @MainActor in
                OrbitMacFindRinger.shared.stop()
            }
        }

        // Lean 30s heartbeat check (only updates when state/battery changes)
        heartbeatTimer = Timer.scheduledTimer(withTimeInterval: 30, repeats: true) { [weak self] _ in
            Task { @MainActor in
                self?.refreshTelemetry(interaction: false)
            }
        }

        Task {
            await OrbitConstellationService.shared.start()
            refreshTelemetry(interaction: true)
        }
    }

    public func refreshTelemetry(interaction: Bool = false, activeModule: String? = nil) {
        let idleSeconds = CGEventSource.secondsSinceLastEventType(.combinedSessionState, eventType: .null)
        let derivedState: OrbitActivityState
        if isLocked {
            derivedState = .locked
        } else if isScreenAsleep {
            derivedState = .background
        } else if idleSeconds >= 180 {
            derivedState = .idle
        } else {
            derivedState = .active
        }

        let (pct, batState) = readMacBattery()
        let activeTab = PrismStore.shared.activeTab
        let handoff: OrbitHandoffContext? = {
            if let tab = activeTab, !tab.isPrivate, !tab.url.isEmpty, tab.url != "about:blank" {
                return OrbitHandoffContext(type: "prism_tab", title: tab.title.isEmpty ? tab.domain : tab.title, url: tab.url)
            }
            return nil
        }()

        OrbitConstellationService.shared.updateLocalState(
            state: derivedState,
            batteryPct: pct,
            batteryState: batState,
            activeModule: activeModule,
            handoff: .some(handoff),
            interactionOccurred: interaction || (derivedState == .active && idleSeconds < 15)
        )
        Task {
            await OrbitConstellationService.shared.evaluateAndDispatchBatteryGuardian(
                batteryPct: pct,
                batteryState: batState
            )
        }
    }

    private func postDropNotificationIfInactive(_ drop: OrbitDropItem) {
        guard !NSApp.isActive else { return }
        let content = UNMutableNotificationContent()
        content.title = "\(drop.dropType.displayLabel) · \(drop.sourceDeviceName)"
        content.body = drop.title ?? drop.contentText ?? drop.url ?? "New Orbit Drop"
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
        UNUserNotificationCenter.current().add(req)
    }

    private func readMacBattery() -> (Int?, OrbitBatteryState) {
        guard let snapshot = IOPSCopyPowerSourcesInfo()?.takeRetainedValue(),
              let list = IOPSCopyPowerSourcesList(snapshot)?.takeRetainedValue() as? [CFTypeRef],
              let first = list.first,
              let desc = IOPSGetPowerSourceDescription(snapshot, first)?.takeUnretainedValue() as? [String: Any] else {
            return (nil, .full)
        }

        let current = desc[kIOPSCurrentCapacityKey as String] as? Int
        let maxCap = desc[kIOPSMaxCapacityKey as String] as? Int
        let pct: Int? = if let current, let maxCap, maxCap > 0 {
            Int((Double(current) / Double(maxCap) * 100.0).rounded())
        } else {
            nil
        }

        let isCharging = (desc[kIOPSIsChargingKey as String] as? Bool) ?? false
        let isCharged = (desc[kIOPSIsChargedKey as String] as? Bool) ?? false
        let powerSource = desc[kIOPSPowerSourceStateKey as String] as? String

        let state: OrbitBatteryState
        if isCharging {
            state = .charging
        } else if isCharged || powerSource == kIOPSACPowerValue {
            state = .full
        } else {
            state = .unplugged
        }

        return (pct, state)
    }
}
