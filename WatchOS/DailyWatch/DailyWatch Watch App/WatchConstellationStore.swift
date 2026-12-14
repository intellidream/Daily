import Foundation
import SwiftUI
import Combine
import WatchKit

// MARK: - Canonical Wire & UI Models

public struct WatchOrbitCapabilities: Codable, Hashable, Sendable {
    public var canBeam: Bool = false
    public var canClipboard: Bool = true
    public var canScreenDirector: Bool = false
    public var canLoreenVeil: Bool = true
    public var canVolume: Bool = false
    public var canLock: Bool = false
    public var canFindRing: Bool = true
    public var canMedia: Bool = false
    public var canSlides: Bool = false
    public var canCameraShutter: Bool = false

    enum CodingKeys: String, CodingKey {
        case canBeam = "can_beam"
        case canClipboard = "can_clipboard"
        case canScreenDirector = "can_screen_director"
        case canLoreenVeil = "can_loreen_veil"
        case canVolume = "can_volume"
        case canLock = "can_lock"
        case canFindRing = "can_find_ring"
        case canMedia = "can_media"
        case canSlides = "can_slides"
        case canCameraShutter = "can_camera_shutter"
    }

    public init() {}

    public init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        canBeam = try c.decodeIfPresent(Bool.self, forKey: .canBeam) ?? false
        canClipboard = try c.decodeIfPresent(Bool.self, forKey: .canClipboard) ?? true
        canScreenDirector = try c.decodeIfPresent(Bool.self, forKey: .canScreenDirector) ?? false
        canLoreenVeil = try c.decodeIfPresent(Bool.self, forKey: .canLoreenVeil) ?? true
        canVolume = try c.decodeIfPresent(Bool.self, forKey: .canVolume) ?? false
        canLock = try c.decodeIfPresent(Bool.self, forKey: .canLock) ?? false
        canFindRing = try c.decodeIfPresent(Bool.self, forKey: .canFindRing) ?? true
        canMedia = try c.decodeIfPresent(Bool.self, forKey: .canMedia) ?? false
        canSlides = try c.decodeIfPresent(Bool.self, forKey: .canSlides) ?? false
        canCameraShutter = try c.decodeIfPresent(Bool.self, forKey: .canCameraShutter) ?? false
    }
}

public struct WatchOrbitHandoff: Codable, Hashable, Sendable {
    public var type: String
    public var title: String
    public var url: String?
}

public struct WatchOrbitPresencePayload: Codable, Hashable, Sendable {
    public var deviceKey: String
    public var displayName: String
    public var platform: String
    public var formFactor: String
    public var state: String
    public var batteryPct: Int?
    public var batteryState: String
    public var activeModule: String?
    public var handoff: WatchOrbitHandoff?
    public var loreenVeil: Bool
    public var lastInteractionMs: Int64
    public var capabilities: WatchOrbitCapabilities

    enum CodingKeys: String, CodingKey {
        case deviceKey = "device_key"
        case displayName = "display_name"
        case platform
        case formFactor = "form_factor"
        case state
        case batteryPct = "battery_pct"
        case batteryState = "battery_state"
        case activeModule = "active_module"
        case handoff
        case loreenVeil = "loreen_veil"
        case lastInteractionMs = "last_interaction_ms"
        case capabilities
    }
}

public struct WatchOrbitDeviceRecord: Codable, Hashable, Sendable {
    public var deviceKey: String
    public var displayName: String
    public var platform: String
    public var formFactor: String
    public var capabilities: WatchOrbitCapabilities?
    public var lastBatteryPct: Int?
    public var lastBatteryState: String?
    public var lastState: String
    public var lastActiveModule: String?
    public var lastSeenAt: String?
    public var isActive: Bool

    enum CodingKeys: String, CodingKey {
        case deviceKey = "device_key"
        case displayName = "display_name"
        case platform
        case formFactor = "form_factor"
        case capabilities
        case lastBatteryPct = "last_battery_pct"
        case lastBatteryState = "last_battery_state"
        case lastState = "last_state"
        case lastActiveModule = "last_active_module"
        case lastSeenAt = "last_seen_at"
        case isActive = "is_active"
    }

    public init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        deviceKey = try c.decode(String.self, forKey: .deviceKey)
        displayName = try c.decodeIfPresent(String.self, forKey: .displayName) ?? "Orbit Device"
        platform = try c.decodeIfPresent(String.self, forKey: .platform) ?? "ios"
        formFactor = try c.decodeIfPresent(String.self, forKey: .formFactor) ?? "phone"
        capabilities = try c.decodeIfPresent(WatchOrbitCapabilities.self, forKey: .capabilities)
        lastBatteryPct = try c.decodeIfPresent(Int.self, forKey: .lastBatteryPct)
        lastBatteryState = try c.decodeIfPresent(String.self, forKey: .lastBatteryState)
        lastState = try c.decodeIfPresent(String.self, forKey: .lastState) ?? "offline"
        lastActiveModule = try c.decodeIfPresent(String.self, forKey: .lastActiveModule)
        lastSeenAt = try c.decodeIfPresent(String.self, forKey: .lastSeenAt)
        isActive = try c.decodeIfPresent(Bool.self, forKey: .isActive) ?? true
    }
}

public struct WatchOrbitDevice: Identifiable, Hashable {
    public var id: String { deviceKey }
    public var deviceKey: String
    public var displayName: String
    public var platform: String
    public var state: String
    public var batteryPct: Int?
    public var batteryState: String
    public var activeModule: String?
    public var handoffTitle: String?
    public var loreenVeil: Bool
    public var capabilities: WatchOrbitCapabilities = WatchOrbitCapabilities()
    public var isLocal: Bool
    public var isOnline: Bool
    public var sfSymbol: String {
        switch platform {
        case "ios": return "iphone"
        case "android": return "smartphone"
        case "macos": return "laptopcomputer"
        case "windows": return "pc"
        case "watchos": return "applewatch"
        case "wearos": return "watch.analog"
        default: return "dot.radiowaves.left.and.right"
        }
    }
}

public struct WatchOrbitCommand: Codable, Sendable {
    public var cmdId: String
    public var sourceDeviceKey: String
    public var sourceDeviceName: String
    public var targetDeviceKey: String
    public var action: String
    public var payload: [String: String]
    public var issuedAtMs: Int64
    public var ttlMs: Int64

    enum CodingKeys: String, CodingKey {
        case cmdId = "cmd_id"
        case sourceDeviceKey = "source_device_key"
        case sourceDeviceName = "source_device_name"
        case targetDeviceKey = "target_device_key"
        case action
        case payload
        case issuedAtMs = "issued_at_ms"
        case ttlMs = "ttl_ms"
    }
}

public struct WatchOrbitAck: Codable, Sendable {
    public var cmdId: String
    public var deviceKey: String
    public var deviceName: String
    public var ok: Bool
    public var message: String

    enum CodingKeys: String, CodingKey {
        case cmdId = "cmd_id"
        case deviceKey = "device_key"
        case deviceName = "device_name"
        case ok
        case message
    }
}

// MARK: - HTTPS-First Watch Constellation Store (Zero Background Socket, BT Proxy Safe)

@MainActor
public final class WatchConstellationStore: ObservableObject {
    public static let shared = WatchConstellationStore()

    @Published public private(set) var devices: [WatchOrbitDevice] = []
    @Published public private(set) var isConnected: Bool = false
    @Published public private(set) var statusBanner: String? = nil
    @Published public var globalLoreenVeilOn: Bool = false
    @Published public private(set) var mutedDevices: Set<String> = []
    @Published public private(set) var activeRingSource: String? = nil
    @Published public private(set) var activeBreathingPhase: String? = nil

    private let deviceKeyDefaultsKey = "watch_orbit_device_key_v1"
    private let fleetCacheDefaultsKey = "watch_orbit_fleet_cache_v1"
    public let localDeviceKey: String
    private let localDisplayName: String = "Apple Watch"

    private var pollingTask: Task<Void, Never>?
    private var idleDisconnectTask: Task<Void, Never>?
    private var ringTask: Task<Void, Never>?
    private var breathingTask: Task<Void, Never>?
    private var isConnecting: Bool = false
    private var lastUpsertDate: Date = .distantPast
    private var dbRecords: [WatchOrbitDeviceRecord] = []

    private let httpSession: URLSession = {
        let cfg = URLSessionConfiguration.default
        cfg.httpMaximumConnectionsPerHost = 4
        cfg.timeoutIntervalForRequest = 8
        cfg.timeoutIntervalForResource = 12
        cfg.waitsForConnectivity = false
        return URLSession(configuration: cfg)
    }()

    private static let isoFractionalFormatter: ISO8601DateFormatter = {
        let f = ISO8601DateFormatter()
        f.formatOptions = [.withInternetDateTime, .withFractionalSeconds]
        return f
    }()

    private static let isoBasicFormatter: ISO8601DateFormatter = {
        let f = ISO8601DateFormatter()
        f.formatOptions = [.withInternetDateTime]
        return f
    }()

    private var defaults: UserDefaults {
        UserDefaults(suiteName: "group.com.intellidream.daily") ?? UserDefaults.standard
    }

    private var localPushProvider: String = "none"
    private var localPushToken: String?
    private var localPushEnv: String = "production"
    private var localApnsTopic: String?

    private init() {
        if let saved = UserDefaults.standard.string(forKey: deviceKeyDefaultsKey), !saved.isEmpty {
            self.localDeviceKey = saved
        } else {
            let fresh = "orbit-watchos-\(UUID().uuidString.lowercased())"
            UserDefaults.standard.set(fresh, forKey: deviceKeyDefaultsKey)
            self.localDeviceKey = fresh
        }
        self.globalLoreenVeilOn = defaults.bool(forKey: "loreen_veil_enabled")
        self.localPushProvider = UserDefaults.standard.string(forKey: "watch_orbit_push_provider_v1") ?? "none"
        self.localPushToken = UserDefaults.standard.string(forKey: "watch_orbit_push_token_v1")
        self.localPushEnv = UserDefaults.standard.string(forKey: "watch_orbit_push_env_v1") ?? "production"
        self.localApnsTopic = UserDefaults.standard.string(forKey: "watch_orbit_apns_topic_v1")
        if let cachedData = UserDefaults.standard.data(forKey: fleetCacheDefaultsKey),
           let cachedRows = try? JSONDecoder().decode([WatchOrbitDeviceRecord].self, from: cachedData) {
            self.dbRecords = cachedRows
            rebuildDevices()
        }
    }

    public func isMuted(_ deviceKey: String) -> Bool {
        mutedDevices.contains(deviceKey)
    }

    public func registerPushToken(tokenHex: String, env: String, topic: String?) async {
        let cleaned = tokenHex.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !cleaned.isEmpty else { return }
        localPushProvider = "apns"
        localPushToken = cleaned
        localPushEnv = env
        localApnsTopic = topic
        UserDefaults.standard.set("apns", forKey: "watch_orbit_push_provider_v1")
        UserDefaults.standard.set(cleaned, forKey: "watch_orbit_push_token_v1")
        UserDefaults.standard.set(env, forKey: "watch_orbit_push_env_v1")
        if let topic {
            UserDefaults.standard.set(topic, forKey: "watch_orbit_apns_topic_v1")
        }
        if let userId = resolvedUserId() {
            await upsertWatchRecord(userId: userId, force: true)
        }
    }

    public func triggerWristRingAlert(sourceDeviceName: String) {
        ringTask?.cancel()
        activeRingSource = sourceDeviceName
        statusBanner = "Ringing from \(sourceDeviceName)"
        ringTask = Task { @MainActor [weak self] in
            for _ in 0..<10 {
                if Task.isCancelled { break }
                WKInterfaceDevice.current().play(.notification)
                try? await Task.sleep(nanoseconds: 650_000_000)
            }
            if !Task.isCancelled {
                self?.activeRingSource = nil
            }
        }
    }

    public func stopWristRingAlert() {
        ringTask?.cancel()
        ringTask = nil
        activeRingSource = nil
        if statusBanner?.hasPrefix("Ringing from") == true {
            statusBanner = nil
        }
    }

    /// Connects ONLY while the Constellation tab is visible on wrist (pure HTTPS REST + 10s active poll).
    public func onViewAppear() {
        resetIdleDisconnectTimer()
        Task {
            await connectOnDemand()
        }
    }

    /// Immediately stops active polling when user swipes away or screen dims (0% background drain).
    public func onViewDisappear() {
        idleDisconnectTask?.cancel()
        idleDisconnectTask = nil
        Task {
            await disconnect()
        }
    }

    public func refreshNow() {
        resetIdleDisconnectTimer()
        Task {
            if !isConnected {
                await connectOnDemand()
            } else {
                _ = await fetchDurableFleet()
            }
        }
    }

    private func resetIdleDisconnectTimer() {
        idleDisconnectTask?.cancel()
        idleDisconnectTask = Task { [weak self] in
            try? await Task.sleep(nanoseconds: 30_000_000_000)
            guard !Task.isCancelled else { return }
            await self?.disconnect()
        }
    }

    private func resolvedAccessToken() -> String? {
        if let active = WatchSessionManager.shared.activeAccessToken, !active.isEmpty {
            return active
        }
        if let stored = UserDefaults.standard.string(forKey: "supabase_access_token"), !stored.isEmpty {
            return stored
        }
        return nil
    }

    private func resolvedUserId() -> String? {
        if let uid = WatchSessionManager.shared.currentUserId?.uuidString.lowercased(), !uid.isEmpty {
            return uid
        }
        if let token = resolvedAccessToken(),
           let extracted = WatchSessionManager.shared.extractUserId(from: token)?.uuidString.lowercased(),
           !extracted.isEmpty {
            return extracted
        }
        return nil
    }

    private func connectOnDemand() async {
        guard !isConnecting else { return }
        guard let userId = resolvedUserId(), resolvedAccessToken() != nil else {
            isConnected = false
            statusBanner = "Sign in to link Mesh"
            return
        }

        isConnecting = true
        defer { isConnecting = false }

        async let fleetTask: Bool = fetchDurableFleet(userIdOverride: userId)
        async let upsertTask: Void = upsertWatchRecord(userId: userId, force: false)
        let (fetched, _) = await (fleetTask, upsertTask)
        isConnected = fetched
        if fetched && (statusBanner?.hasPrefix("Mesh offline:") == true || statusBanner == "Sign in to link Mesh") {
            statusBanner = nil
        }

        startActivePolling(userId: userId)
    }

    private func startActivePolling(userId: String) {
        pollingTask?.cancel()
        pollingTask = Task { [weak self] in
            while !Task.isCancelled {
                try? await Task.sleep(nanoseconds: 10_000_000_000)
                guard !Task.isCancelled else { break }
                guard let self else { break }
                let ok = await self.fetchDurableFleet(userIdOverride: userId)
                self.isConnected = ok
            }
        }
    }

    public func disconnect() async {
        pollingTask?.cancel()
        pollingTask = nil
        isConnected = false
    }

    // MARK: - Wrist Continuity Actions

    public func broadcastLoreenVeilAll(enabled: Bool) async {
        resetIdleDisconnectTimer()
        globalLoreenVeilOn = enabled
        defaults.set(enabled, forKey: "loreen_veil_enabled")
        WKInterfaceDevice.current().play(.click)
        statusBanner = enabled ? "Veil → fleet..." : "Unveil → fleet..."

        let cmd = WatchOrbitCommand(
            cmdId: UUID().uuidString.lowercased(),
            sourceDeviceKey: localDeviceKey,
            sourceDeviceName: localDisplayName,
            targetDeviceKey: "all",
            action: "loreen_veil_set",
            payload: ["enabled": enabled ? "true" : "false"],
            issuedAtMs: Int64(Date().timeIntervalSince1970 * 1000),
            ttlMs: 30_000
        )
        let ok = await sendBroadcast(cmd)
        if ok {
            statusBanner = enabled ? "Veil sent to fleet ✓" : "Unveiled fleet ✓"
        } else {
            WKInterfaceDevice.current().play(.failure)
        }
    }

    public func toggleLoreenVeilOnDevice(_ targetKey: String, enabled: Bool) async {
        resetIdleDisconnectTimer()
        WKInterfaceDevice.current().play(.click)
        statusBanner = enabled ? "Enabling Veil..." : "Lifting Veil..."
        let cmd = WatchOrbitCommand(
            cmdId: UUID().uuidString.lowercased(),
            sourceDeviceKey: localDeviceKey,
            sourceDeviceName: localDisplayName,
            targetDeviceKey: targetKey,
            action: "loreen_veil_set",
            payload: ["enabled": enabled ? "true" : "false"],
            issuedAtMs: Int64(Date().timeIntervalSince1970 * 1000),
            ttlMs: 30_000
        )
        let ok = await sendBroadcast(cmd)
        if ok {
            statusBanner = enabled ? "Veil sent ✓" : "Unveil sent ✓"
        } else {
            WKInterfaceDevice.current().play(.failure)
        }
    }

    public func sendScreenDirector(module: String, targetKey: String) async {
        resetIdleDisconnectTimer()
        WKInterfaceDevice.current().play(.click)
        statusBanner = "Directing → \(module.capitalized)..."
        let cmd = WatchOrbitCommand(
            cmdId: UUID().uuidString.lowercased(),
            sourceDeviceKey: localDeviceKey,
            sourceDeviceName: localDisplayName,
            targetDeviceKey: targetKey,
            action: "screen_director",
            payload: ["module": module],
            issuedAtMs: Int64(Date().timeIntervalSince1970 * 1000),
            ttlMs: 15_000
        )
        let ok = await sendBroadcast(cmd)
        if ok {
            statusBanner = "Directed → \(module.capitalized) ✓"
        } else {
            WKInterfaceDevice.current().play(.failure)
        }
    }

    public func sendQuickDrop(text: String, targetKey: String?) async {
        let trimmed = text.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmed.isEmpty else { return }
        resetIdleDisconnectTimer()
        WKInterfaceDevice.current().play(.click)
        statusBanner = "Sending drop..."

        let target = targetKey ?? "all"
        let isUrl = trimmed.lowercased().hasPrefix("http://") || trimmed.lowercased().hasPrefix("https://")
        let dropType = isUrl ? "link" : "quick_note"
        var payload: [String: String] = [
            "drop_type": dropType,
            "text": trimmed,
            "title": isUrl ? "Watch Link" : "Watch Drop"
        ]
        if isUrl { payload["url"] = trimmed }

        let cmd = WatchOrbitCommand(
            cmdId: UUID().uuidString.lowercased(),
            sourceDeviceKey: localDeviceKey,
            sourceDeviceName: localDisplayName,
            targetDeviceKey: target,
            action: "orbit_drop",
            payload: payload,
            issuedAtMs: Int64(Date().timeIntervalSince1970 * 1000),
            ttlMs: 30_000
        )
        async let broadcastOk = sendBroadcast(cmd)
        async let dropTask: Void = insertDurableDrop(targetKey: targetKey, dropType: dropType, title: payload["title"], url: isUrl ? trimmed : nil, text: trimmed)
        let (ok, _) = await (broadcastOk, dropTask)
        WKInterfaceDevice.current().play(ok ? .success : .failure)
        if ok {
            statusBanner = "Drop sent ✓"
        }
    }

    public func sendFindPing(targetKey: String) async {
        resetIdleDisconnectTimer()
        let cmdId = UUID().uuidString.lowercased()
        let cmd = WatchOrbitCommand(
            cmdId: cmdId,
            sourceDeviceKey: localDeviceKey,
            sourceDeviceName: localDisplayName,
            targetDeviceKey: targetKey,
            action: "find_ping",
            payload: ["title": "Find My Device"],
            issuedAtMs: Int64(Date().timeIntervalSince1970 * 1000),
            ttlMs: 30_000
        )
        WKInterfaceDevice.current().play(.click)
        statusBanner = "Ringing device..."
        async let b: Bool = sendBroadcast(cmd)
        async let p: (sent: Int, failed: Int, reason: String?)? = invokeRemoteDispatch(
            action: "find_ping",
            targetKey: targetKey,
            title: "Find My Device",
            body: "\(localDisplayName) is ringing this device",
            cmdId: cmdId
        )
        let (ok, pushResult) = await (b, p)
        let pushSent = pushResult?.sent ?? 0
        WKInterfaceDevice.current().play((ok || pushSent > 0) ? .success : .failure)
        if pushSent > 0 {
            statusBanner = "Ring sent (Push ✓)"
        } else if ok {
            statusBanner = "Ring sent (Live)"
        } else {
            statusBanner = "Ring failed"
        }
    }

    public func toggleMute(targetKey: String) async {
        let wasMuted = mutedDevices.contains(targetKey)
        let nextMuted = !wasMuted
        if nextMuted {
            mutedDevices.insert(targetKey)
        } else {
            mutedDevices.remove(targetKey)
        }
        WKInterfaceDevice.current().play(.click)
        statusBanner = nextMuted ? "Muting..." : "Unmuting..."
        let ok = await sendVolumeInternal(muted: nextMuted ? "true" : "false", targetKey: targetKey)
        if !ok {
            if wasMuted {
                mutedDevices.insert(targetKey)
            } else {
                mutedDevices.remove(targetKey)
            }
            WKInterfaceDevice.current().play(.failure)
        }
    }

    public func sendVolume(level: Int? = nil, delta: Int? = nil, muted: String? = nil, targetKey: String) async {
        _ = await sendVolumeInternal(level: level, delta: delta, muted: muted, targetKey: targetKey)
    }

    @discardableResult
    private func sendVolumeInternal(level: Int? = nil, delta: Int? = nil, muted: String? = nil, targetKey: String) async -> Bool {
        resetIdleDisconnectTimer()
        if let muted = muted?.lowercased() {
            if muted == "true" {
                mutedDevices.insert(targetKey)
            } else if muted == "false" {
                mutedDevices.remove(targetKey)
            }
        } else if (delta ?? 0) > 0 || (level ?? 0) > 0 {
            mutedDevices.remove(targetKey)
        }

        WKInterfaceDevice.current().play(.click)
        statusBanner = muted == "true" ? "Muting..." : (muted == "false" ? "Unmuting..." : (delta != nil ? "Vol \(delta! >= 0 ? "+" : "")\(delta!)%..." : "Vol \(level ?? 0)%..."))

        var payload: [String: String] = [:]
        if let level { payload["level"] = "\(max(0, min(100, level)))" }
        if let delta { payload["delta"] = "\(delta)" }
        if let muted, !muted.isEmpty { payload["muted"] = muted }
        let cmd = WatchOrbitCommand(
            cmdId: UUID().uuidString.lowercased(),
            sourceDeviceKey: localDeviceKey,
            sourceDeviceName: localDisplayName,
            targetDeviceKey: targetKey,
            action: "volume_set",
            payload: payload,
            issuedAtMs: Int64(Date().timeIntervalSince1970 * 1000),
            ttlMs: 10_000
        )
        let ok = await sendBroadcast(cmd)
        if ok {
            if let muted = muted?.lowercased() {
                statusBanner = muted == "true" ? "Muted ✓" : (muted == "false" ? "Unmuted ✓" : "Mute toggled ✓")
            } else {
                statusBanner = delta != nil ? "Vol \(delta! >= 0 ? "+" : "")\(delta!)% ✓" : "Vol \(level ?? 0)% ✓"
            }
        } else {
            WKInterfaceDevice.current().play(.failure)
        }
        return ok
    }

    public func sendMedia(op: String, targetKey: String) async {
        resetIdleDisconnectTimer()
        WKInterfaceDevice.current().play(.click)
        statusBanner = "Media \(op)..."
        let cmd = WatchOrbitCommand(
            cmdId: UUID().uuidString.lowercased(),
            sourceDeviceKey: localDeviceKey,
            sourceDeviceName: localDisplayName,
            targetDeviceKey: targetKey,
            action: "media_toggle",
            payload: ["op": op],
            issuedAtMs: Int64(Date().timeIntervalSince1970 * 1000),
            ttlMs: 10_000
        )
        let ok = await sendBroadcast(cmd)
        if ok {
            statusBanner = "Media \(op) ✓"
        } else {
            WKInterfaceDevice.current().play(.failure)
        }
    }

    public func sendSlide(direction: String, targetKey: String) async {
        resetIdleDisconnectTimer()
        WKInterfaceDevice.current().play(.click)
        statusBanner = "Slide \(direction)..."
        let cmd = WatchOrbitCommand(
            cmdId: UUID().uuidString.lowercased(),
            sourceDeviceKey: localDeviceKey,
            sourceDeviceName: localDisplayName,
            targetDeviceKey: targetKey,
            action: "slide_step",
            payload: ["direction": direction],
            issuedAtMs: Int64(Date().timeIntervalSince1970 * 1000),
            ttlMs: 10_000
        )
        let ok = await sendBroadcast(cmd)
        if ok {
            statusBanner = "Slide \(direction) ✓"
        } else {
            WKInterfaceDevice.current().play(.failure)
        }
    }

    public func sendLockDevice(targetKey: String) async {
        resetIdleDisconnectTimer()
        WKInterfaceDevice.current().play(.notification)
        statusBanner = "Locking device..."
        let cmd = WatchOrbitCommand(
            cmdId: UUID().uuidString.lowercased(),
            sourceDeviceKey: localDeviceKey,
            sourceDeviceName: localDisplayName,
            targetDeviceKey: targetKey,
            action: "lock_device",
            payload: [:],
            issuedAtMs: Int64(Date().timeIntervalSince1970 * 1000),
            ttlMs: 10_000
        )
        let ok = await sendBroadcast(cmd)
        if ok {
            statusBanner = "Lock sent ✓"
        } else {
            WKInterfaceDevice.current().play(.failure)
        }
    }

    public func sendSyncedBreathing(active: Bool, durationSec: Int = 64) async {
        resetIdleDisconnectTimer()
        if active {
            startLocalBreathingCadence(durationSec: durationSec)
        } else {
            stopLocalBreathing()
        }
        WKInterfaceDevice.current().play(.click)
        statusBanner = active ? "Focus Breath (\(durationSec)s)..." : "Stopping Breath..."
        let cmd = WatchOrbitCommand(
            cmdId: UUID().uuidString.lowercased(),
            sourceDeviceKey: localDeviceKey,
            sourceDeviceName: localDisplayName,
            targetDeviceKey: "all",
            action: "synced_breathing",
            payload: [
                "active": active ? "true" : "false",
                "duration_sec": "\(durationSec)",
                "label": "Orbit Focus Breath"
            ],
            issuedAtMs: Int64(Date().timeIntervalSince1970 * 1000),
            ttlMs: 15_000
        )
        let ok = await sendBroadcast(cmd)
        if ok {
            statusBanner = active ? "Focus Breath synced ✓" : "Breath stopped ✓"
        }
    }

    public func stopLocalBreathing() {
        breathingTask?.cancel()
        breathingTask = nil
        activeBreathingPhase = nil
    }

    private func startLocalBreathingCadence(durationSec: Int) {
        stopLocalBreathing()
        let cycles = max(1, max(16, durationSec) / 16)
        breathingTask = Task { @MainActor [weak self] in
            let phases: [(String, WKHapticType)] = [
                ("Inhale · 4s", .directionUp),
                ("Hold · 4s", .click),
                ("Exhale · 4s", .directionDown),
                ("Hold · 4s", .click)
            ]
            for _ in 0..<cycles {
                for (label, haptic) in phases {
                    if Task.isCancelled { break }
                    self?.activeBreathingPhase = label
                    WKInterfaceDevice.current().play(haptic)
                    try? await Task.sleep(nanoseconds: 4_000_000_000)
                }
            }
            if !Task.isCancelled {
                self?.activeBreathingPhase = nil
            }
        }
    }

    public func sendCameraShutter(op: String, delaySec: Int, targetKey: String) async {
        resetIdleDisconnectTimer()
        WKInterfaceDevice.current().play(.click)
        statusBanner = "Shutter (\(op))..."
        let cmd = WatchOrbitCommand(
            cmdId: UUID().uuidString.lowercased(),
            sourceDeviceKey: localDeviceKey,
            sourceDeviceName: localDisplayName,
            targetDeviceKey: targetKey,
            action: "camera_shutter",
            payload: ["op": op, "delay_sec": "\(max(0, min(10, delaySec)))"],
            issuedAtMs: Int64(Date().timeIntervalSince1970 * 1000),
            ttlMs: 15_000
        )
        let ok = await sendBroadcast(cmd)
        if ok {
            statusBanner = "Shutter sent ✓"
        } else {
            WKInterfaceDevice.current().play(.failure)
        }
    }

    // MARK: - Internals

    private func buildPresencePayload() -> WatchOrbitPresencePayload {
        let dev = WKInterfaceDevice.current()
        dev.isBatteryMonitoringEnabled = true
        let level = dev.batteryLevel
        let pct: Int? = level >= 0 ? Int((level * 100.0).rounded()) : nil
        let batState: String = switch dev.batteryState {
        case .charging: "charging"
        case .full: "full"
        case .unplugged: "unplugged"
        default: "unknown"
        }

        return WatchOrbitPresencePayload(
            deviceKey: localDeviceKey,
            displayName: localDisplayName,
            platform: "watchos",
            formFactor: "watch",
            state: "active",
            batteryPct: pct,
            batteryState: batState,
            activeModule: "constellation",
            handoff: nil,
            loreenVeil: globalLoreenVeilOn,
            lastInteractionMs: Int64(Date().timeIntervalSince1970 * 1000),
            capabilities: WatchOrbitCapabilities()
        )
    }

    private func sendBroadcast(_ cmd: WatchOrbitCommand) async -> Bool {
        guard let userId = resolvedUserId(),
              let token = resolvedAccessToken() else {
            statusBanner = "Send failed (no auth)"
            return false
        }

        struct RestBroadcastEnvelope: Encodable {
            struct Msg: Encodable {
                let topic: String
                let event: String
                let payload: WatchOrbitCommand
                let `private`: Bool
            }
            let messages: [Msg]
        }

        let endpoint = WatchSessionManager.shared.supabaseUrl
            .appendingPathComponent("realtime")
            .appendingPathComponent("v1")
            .appendingPathComponent("api")
            .appendingPathComponent("broadcast")

        var req = URLRequest(url: endpoint)
        req.httpMethod = "POST"
        req.timeoutInterval = 10
        req.setValue("application/json", forHTTPHeaderField: "Content-Type")
        req.setValue("Bearer \(token)", forHTTPHeaderField: "Authorization")
        req.setValue(WatchSessionManager.shared.supabaseAnonKey, forHTTPHeaderField: "apikey")
        req.httpBody = try? JSONEncoder().encode(
            RestBroadcastEnvelope(
                messages: [
                    RestBroadcastEnvelope.Msg(
                        topic: "orbit_remote:\(userId)",
                        event: "cmd",
                        payload: cmd,
                        private: false
                    )
                ]
            )
        )

        do {
            let (_, resp) = try await httpSession.data(for: req)
            if let http = resp as? HTTPURLResponse {
                if (200...299).contains(http.statusCode) {
                    isConnected = true
                    return true
                }
                statusBanner = "Send failed (\(http.statusCode))"
                return false
            }
            statusBanner = "Send failed (bad response)"
            return false
        } catch {
            statusBanner = "Send failed: \(String(error.localizedDescription.prefix(36)))"
            return false
        }
    }

    private func invokeRemoteDispatch(
        action: String,
        targetKey: String,
        title: String,
        body: String,
        cmdId: String
    ) async -> (sent: Int, failed: Int, reason: String?)? {
        guard let token = resolvedAccessToken() else { return nil }
        let endpoint = WatchSessionManager.shared.supabaseUrl
            .appendingPathComponent("functions")
            .appendingPathComponent("v1")
            .appendingPathComponent("orbit-remote-dispatch")

        struct DispatchPayload: Encodable {
            let action: String
            let source_device_key: String
            let source_device_name: String
            let target_device_key: String
            let title: String
            let body: String
            let cmd_id: String
        }

        struct DispatchResponse: Decodable {
            let sent: Int?
            let failed: Int?
            let reason: String?
        }

        var req = URLRequest(url: endpoint)
        req.httpMethod = "POST"
        req.timeoutInterval = 12
        req.setValue("application/json", forHTTPHeaderField: "Content-Type")
        req.setValue("Bearer \(token)", forHTTPHeaderField: "Authorization")
        req.setValue(WatchSessionManager.shared.supabaseAnonKey, forHTTPHeaderField: "apikey")
        req.httpBody = try? JSONEncoder().encode(
            DispatchPayload(
                action: action,
                source_device_key: localDeviceKey,
                source_device_name: localDisplayName,
                target_device_key: targetKey,
                title: title,
                body: body,
                cmd_id: cmdId
            )
        )
        guard let (data, resp) = try? await httpSession.data(for: req),
              let http = resp as? HTTPURLResponse,
              (200...299).contains(http.statusCode),
              let decoded = try? JSONDecoder().decode(DispatchResponse.self, from: data) else {
            return nil
        }
        return (decoded.sent ?? 0, decoded.failed ?? 0, decoded.reason)
    }

    private func upsertWatchRecord(userId: String, force: Bool = false) async {
        guard force || Date().timeIntervalSince(lastUpsertDate) >= 120 else { return }
        guard let token = resolvedAccessToken() else { return }
        lastUpsertDate = Date()
        let p = buildPresencePayload()
        struct UpsertRow: Encodable {
            let user_id: String
            let device_key: String
            let display_name: String
            let platform: String
            let form_factor: String
            let push_provider: String
            let push_token: String?
            let push_env: String
            let apns_topic: String?
            let capabilities: WatchOrbitCapabilities
            let last_battery_pct: Int?
            let last_battery_state: String
            let last_state: String
            let last_active_module: String
            let last_seen_at: String
            let is_active: Bool
        }
        let row = UpsertRow(
            user_id: userId,
            device_key: localDeviceKey,
            display_name: localDisplayName,
            platform: "watchos",
            form_factor: "watch",
            push_provider: localPushProvider,
            push_token: localPushToken,
            push_env: localPushEnv,
            apns_topic: localApnsTopic,
            capabilities: p.capabilities,
            last_battery_pct: p.batteryPct,
            last_battery_state: p.batteryState,
            last_state: "active",
            last_active_module: "constellation",
            last_seen_at: Self.isoBasicFormatter.string(from: Date()),
            is_active: true
        )
        var comps = URLComponents(
            url: WatchSessionManager.shared.supabaseUrl.appendingPathComponent("rest/v1/orbit_devices"),
            resolvingAgainstBaseURL: false
        )
        comps?.queryItems = [URLQueryItem(name: "on_conflict", value: "user_id,device_key")]
        guard let url = comps?.url else { return }
        var req = URLRequest(url: url)
        req.httpMethod = "POST"
        req.timeoutInterval = 10
        req.setValue("Bearer \(token)", forHTTPHeaderField: "Authorization")
        req.setValue(WatchSessionManager.shared.supabaseAnonKey, forHTTPHeaderField: "apikey")
        req.setValue("application/json", forHTTPHeaderField: "Content-Type")
        req.setValue("resolution=merge-duplicates,return=minimal", forHTTPHeaderField: "Prefer")
        req.httpBody = try? JSONEncoder().encode(row)
        _ = try? await httpSession.data(for: req)
    }

    @discardableResult
    private func fetchDurableFleet(userIdOverride: String? = nil) async -> Bool {
        guard let userId = userIdOverride ?? resolvedUserId(),
              let token = resolvedAccessToken() else {
            return false
        }
        var comps = URLComponents(
            url: WatchSessionManager.shared.supabaseUrl.appendingPathComponent("rest/v1/orbit_devices"),
            resolvingAgainstBaseURL: false
        )
        comps?.queryItems = [
            URLQueryItem(name: "select", value: "*"),
            URLQueryItem(name: "user_id", value: "eq.\(userId)"),
            URLQueryItem(name: "is_active", value: "eq.true"),
            URLQueryItem(name: "order", value: "last_seen_at.desc")
        ]
        guard let url = comps?.url else { return false }
        var req = URLRequest(url: url)
        req.httpMethod = "GET"
        req.timeoutInterval = 8
        req.cachePolicy = .reloadIgnoringLocalCacheData
        req.setValue("Bearer \(token)", forHTTPHeaderField: "Authorization")
        req.setValue(WatchSessionManager.shared.supabaseAnonKey, forHTTPHeaderField: "apikey")
        req.setValue("application/json", forHTTPHeaderField: "Accept")
        do {
            let (data, resp) = try await httpSession.data(for: req)
            guard let http = resp as? HTTPURLResponse else { return false }
            guard (200...299).contains(http.statusCode) else {
                statusBanner = "Mesh offline (HTTP \(http.statusCode))"
                return false
            }
            let rows = try JSONDecoder().decode([WatchOrbitDeviceRecord].self, from: data)
            UserDefaults.standard.set(data, forKey: fleetCacheDefaultsKey)
            dbRecords = rows
            rebuildDevices()
            return true
        } catch {
            statusBanner = "Mesh offline: \(String(error.localizedDescription.prefix(38)))"
            return false
        }
    }

    private func insertDurableDrop(targetKey: String?, dropType: String, title: String?, url: String?, text: String?) async {
        guard let userId = resolvedUserId(),
              let token = resolvedAccessToken() else {
            return
        }
        struct InsertRow: Encodable {
            let user_id: String
            let source_device_key: String
            let source_device_name: String
            let target_device_key: String?
            let drop_type: String
            let title: String?
            let url: String?
            let content_text: String?
        }
        let row = InsertRow(
            user_id: userId,
            source_device_key: localDeviceKey,
            source_device_name: localDisplayName,
            target_device_key: targetKey == "all" ? nil : targetKey,
            drop_type: dropType,
            title: title,
            url: url,
            content_text: text
        )
        var req = URLRequest(url: WatchSessionManager.shared.supabaseUrl.appendingPathComponent("rest/v1/orbit_drops"))
        req.httpMethod = "POST"
        req.timeoutInterval = 8
        req.setValue("Bearer \(token)", forHTTPHeaderField: "Authorization")
        req.setValue(WatchSessionManager.shared.supabaseAnonKey, forHTTPHeaderField: "apikey")
        req.setValue("application/json", forHTTPHeaderField: "Content-Type")
        req.setValue("return=minimal", forHTTPHeaderField: "Prefer")
        req.httpBody = try? JSONEncoder().encode(row)
        _ = try? await httpSession.data(for: req)
    }

    private static func parseIsoDate(_ value: String?) -> Date? {
        guard let value, !value.isEmpty else { return nil }
        return isoFractionalFormatter.date(from: value) ?? isoBasicFormatter.date(from: value)
    }

    private func rebuildDevices() {
        let now = Date()
        var built: [WatchOrbitDevice] = []
        var seenLocal = false

        for r in dbRecords where r.isActive {
            let isLocal = r.deviceKey == localDeviceKey
            if isLocal { seenLocal = true }
            let seenDate = Self.parseIsoDate(r.lastSeenAt)
            let isRecentlySeen = seenDate.map { now.timeIntervalSince($0) <= 600 } ?? false
            let online = isLocal || (r.lastState != "offline" && isRecentlySeen)
            let state = isLocal ? "active" : (online ? r.lastState : "offline")
            built.append(
                WatchOrbitDevice(
                    deviceKey: r.deviceKey,
                    displayName: r.displayName,
                    platform: r.platform,
                    state: state,
                    batteryPct: r.lastBatteryPct,
                    batteryState: r.lastBatteryState ?? "unknown",
                    activeModule: r.lastActiveModule,
                    handoffTitle: nil,
                    loreenVeil: isLocal ? globalLoreenVeilOn : false,
                    capabilities: r.capabilities ?? WatchOrbitCapabilities(),
                    isLocal: isLocal,
                    isOnline: online
                )
            )
        }

        if !seenLocal {
            let p = buildPresencePayload()
            built.append(
                WatchOrbitDevice(
                    deviceKey: localDeviceKey,
                    displayName: localDisplayName,
                    platform: "watchos",
                    state: "active",
                    batteryPct: p.batteryPct,
                    batteryState: p.batteryState,
                    activeModule: "constellation",
                    handoffTitle: nil,
                    loreenVeil: globalLoreenVeilOn,
                    capabilities: p.capabilities,
                    isLocal: true,
                    isOnline: true
                )
            )
        }

        let sorted = built.sorted { lhs, rhs in
            if lhs.isLocal != rhs.isLocal { return lhs.isLocal }
            if lhs.isOnline != rhs.isOnline { return lhs.isOnline }
            return lhs.displayName < rhs.displayName
        }
        if devices != sorted {
            devices = sorted
        }
    }
}
