import Foundation
import AppKit
import DailyCore
import CoreGraphics
import CoreAudio
import AudioToolbox
import IOKit.ps
import UserNotifications

private enum OrbitMacAudioController {
    private static var preMuteVolume: Float = 0.5

    private static func defaultOutputDeviceID() -> AudioDeviceID? {
        var deviceID = AudioDeviceID(0)
        var size = UInt32(MemoryLayout<AudioDeviceID>.size)
        var address = AudioObjectPropertyAddress(
            mSelector: kAudioHardwarePropertyDefaultOutputDevice,
            mScope: kAudioObjectPropertyScopeGlobal,
            mElement: kAudioObjectPropertyElementMain
        )
        let status = AudioObjectGetPropertyData(
            AudioObjectID(kAudioObjectSystemObject),
            &address,
            0,
            nil,
            &size,
            &deviceID
        )
        guard status == noErr, deviceID != 0 else { return nil }
        return deviceID
    }

    private static func volumeAddress(for deviceID: AudioDeviceID, element: AudioObjectPropertyElement) -> AudioObjectPropertyAddress {
        AudioObjectPropertyAddress(
            mSelector: kAudioDevicePropertyVolumeScalar,
            mScope: kAudioDevicePropertyScopeOutput,
            mElement: element
        )
    }

    private static func virtualMainVolumeAddress() -> AudioObjectPropertyAddress {
        AudioObjectPropertyAddress(
            mSelector: kAudioHardwareServiceDeviceProperty_VirtualMainVolume,
            mScope: kAudioDevicePropertyScopeOutput,
            mElement: kAudioObjectPropertyElementMain
        )
    }

    private static func muteAddress(element: AudioObjectPropertyElement) -> AudioObjectPropertyAddress {
        AudioObjectPropertyAddress(
            mSelector: kAudioDevicePropertyMute,
            mScope: kAudioDevicePropertyScopeOutput,
            mElement: element
        )
    }

    private static func isPropertySettable(_ deviceID: AudioDeviceID, address: inout AudioObjectPropertyAddress) -> Bool {
        guard AudioObjectHasProperty(deviceID, &address) else { return false }
        var settable: DarwinBoolean = false
        guard AudioObjectIsPropertySettable(deviceID, &address, &settable) == noErr else { return false }
        return settable.boolValue
    }

    private static func getVolumeScalar(_ deviceID: AudioDeviceID) -> Float? {
        var vAddr = virtualMainVolumeAddress()
        if AudioObjectHasProperty(deviceID, &vAddr) {
            var scalar: Float32 = 0
            var size = UInt32(MemoryLayout<Float32>.size)
            if AudioObjectGetPropertyData(deviceID, &vAddr, 0, nil, &size, &scalar) == noErr {
                return scalar
            }
        }
        for el: AudioObjectPropertyElement in [0, 1, 2] {
            var addr = volumeAddress(for: deviceID, element: el)
            if AudioObjectHasProperty(deviceID, &addr) {
                var scalar: Float32 = 0
                var size = UInt32(MemoryLayout<Float32>.size)
                if AudioObjectGetPropertyData(deviceID, &addr, 0, nil, &size, &scalar) == noErr {
                    return scalar
                }
            }
        }
        return nil
    }

    private static func setVolumeScalar(_ deviceID: AudioDeviceID, scalar: Float) -> Bool {
        var value = Float32(max(0.0, min(1.0, scalar)))
        let size = UInt32(MemoryLayout<Float32>.size)
        var vAddr = virtualMainVolumeAddress()
        if isPropertySettable(deviceID, address: &vAddr) {
            if AudioObjectSetPropertyData(deviceID, &vAddr, 0, nil, size, &value) == noErr {
                return true
            }
        }
        var applied = false
        for el: AudioObjectPropertyElement in [0, 1, 2] {
            var addr = volumeAddress(for: deviceID, element: el)
            if isPropertySettable(deviceID, address: &addr) {
                if AudioObjectSetPropertyData(deviceID, &addr, 0, nil, size, &value) == noErr {
                    applied = true
                }
            }
        }
        return applied
    }

    private static func getMuted(_ deviceID: AudioDeviceID) -> Bool? {
        for el: AudioObjectPropertyElement in [0, 1, 2] {
            var addr = muteAddress(element: el)
            guard AudioObjectHasProperty(deviceID, &addr) else { continue }
            var muted: UInt32 = 0
            var size = UInt32(MemoryLayout<UInt32>.size)
            if AudioObjectGetPropertyData(deviceID, &addr, 0, nil, &size, &muted) == noErr {
                return muted != 0
            }
        }
        return nil
    }

    private static func setMuted(_ deviceID: AudioDeviceID, muted: Bool) -> Bool {
        var val: UInt32 = muted ? 1 : 0
        let size = UInt32(MemoryLayout<UInt32>.size)
        var mainAddr = muteAddress(element: 0)
        if isPropertySettable(deviceID, address: &mainAddr) {
            if AudioObjectSetPropertyData(deviceID, &mainAddr, 0, nil, size, &val) == noErr {
                return true
            }
        }
        var channelApplied = false
        for el: AudioObjectPropertyElement in [1, 2] {
            var addr = muteAddress(element: el)
            if isPropertySettable(deviceID, address: &addr) {
                if AudioObjectSetPropertyData(deviceID, &addr, 0, nil, size, &val) == noErr {
                    channelApplied = true
                }
            }
        }
        if channelApplied {
            return true
        }
        // Fallback for Bluetooth/HDMI devices that expose volume scalar without settable hardware mute
        if muted {
            if let current = getVolumeScalar(deviceID), current > 0.01 {
                preMuteVolume = current
            }
            return setVolumeScalar(deviceID, scalar: 0.0)
        } else {
            let restore = preMuteVolume > 0.01 ? preMuteVolume : 0.5
            return setVolumeScalar(deviceID, scalar: restore)
        }
    }

    static func readCurrentVolumeAndMute() -> (pct: Int?, muted: Bool?) {
        guard let dev = defaultOutputDeviceID() else { return (nil, nil) }
        let scalar = getVolumeScalar(dev)
        let pct = scalar.map { Int(($0 * 100.0).rounded()) }
        let hwMuted = getMuted(dev)
        let muted = hwMuted ?? scalar.map { $0 <= 0.005 }
        return (pct, muted)
    }

    static func handle(level: Int?, delta: Int?, muted: String?) -> (ok: Bool, message: String) {
        guard let dev = defaultOutputDeviceID() else {
            return (false, "No audio output device")
        }
        if let muted, !muted.isEmpty {
            let hwMuted = getMuted(dev)
            let isCurrentlyMuted = hwMuted ?? ((getVolumeScalar(dev) ?? 0.5) <= 0.005)
            let nextMute = muted.lowercased() == "toggle" ? !isCurrentlyMuted : (muted.lowercased() == "true")
            let ok = setMuted(dev, muted: nextMute)
            return (ok, ok ? (nextMute ? "Mac Muted" : "Mac Unmuted") : "Mute unsupported on output")
        }
        let currentPct = Int(((getVolumeScalar(dev) ?? 0.5) * 100.0).rounded())
        let targetPct = OrbitConstellationEngine.clampVolumePercent(level: level, delta: delta, current: currentPct)
        if targetPct > 0 {
            preMuteVolume = Float(targetPct) / 100.0
            if getMuted(dev) == true {
                _ = setMuted(dev, muted: false)
            }
        }
        let ok = setVolumeScalar(dev, scalar: Float(targetPct) / 100.0)
        return (ok, ok ? "Volume \(targetPct)%" : "Volume adjustment unsupported")
    }
}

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
                canFindRing: true,
                canMedia: false,
                canSlides: false,
                canTorch: false,
                canNudge: true,
                canShortcuts: true
            )
        )

        OrbitConstellationService.shared.onVolumeCommand = { level, delta, muted in
            OrbitMacAudioController.handle(level: level, delta: delta, muted: muted)
        }
        OrbitConstellationService.shared.onReadVolumeState = {
            OrbitMacAudioController.readCurrentVolumeAndMute()
        }
        OrbitConstellationService.shared.onShortcutCommand = { name in
            guard let encoded = name.addingPercentEncoding(withAllowedCharacters: .urlQueryAllowed),
                  let url = URL(string: "shortcuts://run-shortcut?name=\(encoded)") else {
                return (false, "Invalid shortcut name")
            }
            let opened = NSWorkspace.shared.open(url)
            return (opened, opened ? "Running \(name)" : "Failed to open Shortcuts")
        }
        OrbitConstellationService.shared.onHapticNudgeCommand = { sourceName, label in
            NSHapticFeedbackManager.defaultPerformer.perform(.generic, performanceTime: .now)
            let content = UNMutableNotificationContent()
            content.title = "Orbit Nudge · \(sourceName)"
            content.body = label
            content.sound = nil
            let req = UNNotificationRequest(
                identifier: "orbit-nudge-\(UUID().uuidString.lowercased())",
                content: content,
                trigger: nil
            )
            UNUserNotificationCenter.current().add(req)
        }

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
            forName: .orbitConstellationCameraInviteReceived,
            object: nil,
            queue: .main
        ) { notification in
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

        NotificationCenter.default.addObserver(
            forName: .orbitConstellationCameraInviteCleared,
            object: nil,
            queue: .main
        ) { notification in
            guard let sid = notification.object as? String, !sid.isEmpty else { return }
            UNUserNotificationCenter.current().removeDeliveredNotifications(withIdentifiers: ["orbit-cam-inv-\(sid)"])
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

        let (volPct, volMuted) = OrbitMacAudioController.readCurrentVolumeAndMute()
        OrbitConstellationService.shared.updateLocalState(
            state: derivedState,
            batteryPct: pct,
            batteryState: batState,
            activeModule: activeModule,
            handoff: .some(handoff),
            volumePct: volPct,
            isMuted: volMuted,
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
