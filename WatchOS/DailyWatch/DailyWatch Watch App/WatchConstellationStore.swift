import Foundation
import SwiftUI
import Combine
import Supabase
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
    public var lastBatteryPct: Int?
    public var lastBatteryState: String?
    public var lastState: String
    public var lastActiveModule: String?
    public var isActive: Bool

    enum CodingKeys: String, CodingKey {
        case deviceKey = "device_key"
        case displayName = "display_name"
        case platform
        case formFactor = "form_factor"
        case lastBatteryPct = "last_battery_pct"
        case lastBatteryState = "last_battery_state"
        case lastState = "last_state"
        case lastActiveModule = "last_active_module"
        case isActive = "is_active"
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

// MARK: - Strictly On-Demand Watch Constellation Store (Zero Background Socket)

@MainActor
public final class WatchConstellationStore: ObservableObject {
    public static let shared = WatchConstellationStore()

    @Published public private(set) var devices: [WatchOrbitDevice] = []
    @Published public private(set) var isConnected: Bool = false
    @Published public private(set) var statusBanner: String? = nil
    @Published public var globalLoreenVeilOn: Bool = false

    private let deviceKeyDefaultsKey = "watch_orbit_device_key_v1"
    public let localDeviceKey: String
    private let localDisplayName: String = "Apple Watch"

    private var realtimeChannel: RealtimeChannelV2?
    private var channelTasks: [Task<Void, Never>] = []
    private var idleDisconnectTask: Task<Void, Never>?
    private var isConnecting: Bool = false
    private var livePresences: [String: WatchOrbitPresencePayload] = [:]
    private var dbRecords: [WatchOrbitDeviceRecord] = []

    private var processedCmdOrder: [String] = []
    private var processedCmdSet: Set<String> = []
    private let maxCmdHistory = 50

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
        if let client = WatchSessionManager.shared.supabaseClient,
           let userId = WatchSessionManager.shared.currentUserId?.uuidString.lowercased() {
            await upsertWatchRecord(client: client, userId: userId)
        }
    }

    public func triggerWristRingAlert(sourceDeviceName: String) {
        statusBanner = "Ringing from \(sourceDeviceName)"
        Task { @MainActor in
            for _ in 0..<6 {
                WKInterfaceDevice.current().play(.notification)
                try? await Task.sleep(nanoseconds: 700_000_000)
            }
        }
    }

    /// Connects ONLY while the Constellation tab is visible on wrist.
    public func onViewAppear() {
        resetIdleDisconnectTimer()
        Task {
            await connectOnDemand()
        }
    }

    /// Immediately disconnects when user swipes away or screen dims (0% background drain).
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
                await fetchDurableFleet()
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

    private func resolvedUserId() -> String? {
        if let uid = WatchSessionManager.shared.currentUserId?.uuidString.lowercased(), !uid.isEmpty {
            return uid
        }
        if let token = WatchSessionManager.shared.activeAccessToken,
           let extracted = WatchSessionManager.shared.extractUserId(from: token)?.uuidString.lowercased(),
           !extracted.isEmpty {
            return extracted
        }
        return nil
    }

    private func connectOnDemand() async {
        guard !isConnecting else { return }
        guard let client = WatchSessionManager.shared.supabaseClient,
              let userId = resolvedUserId() else {
            statusBanner = "Sign in to link Mesh"
            return
        }

        if realtimeChannel != nil && isConnected {
            await publishPresence(channel: realtimeChannel!)
            return
        }

        isConnecting = true
        defer { isConnecting = false }

        await disconnect()
        await fetchDurableFleet(userIdOverride: userId)

        let key = localDeviceKey
        if let token = WatchSessionManager.shared.activeAccessToken, !token.isEmpty {
            await client.realtimeV2.setAuth(token)
        }

        let channel = client.channel("orbit_remote:\(userId)") { config in
            config.presence.key = key
        }

        let presenceStream = channel.presenceChange()
        let cmdStream = channel.broadcastStream(event: "cmd")
        let ackStream = channel.broadcastStream(event: "ack")

        do {
            try await channel.subscribeWithError()
            realtimeChannel = channel
            isConnected = true
            if statusBanner?.hasPrefix("Mesh offline:") == true || statusBanner == "Sign in to link Mesh" {
                statusBanner = nil
            }

            let pTask = Task { [weak self] in
                for await action in presenceStream {
                    self?.handlePresenceAction(action)
                }
            }
            let cTask = Task { [weak self] in
                for await raw in cmdStream {
                    await self?.handleIncomingCommand(raw)
                }
            }
            let aTask = Task { [weak self] in
                for await raw in ackStream {
                    self?.handleIncomingAck(raw)
                }
            }
            channelTasks = [pTask, cTask, aTask]

            await publishPresence(channel: channel)
            await upsertWatchRecord(client: client, userId: userId)
            await fetchDurableFleet(userIdOverride: userId)
        } catch {
            isConnected = false
            statusBanner = "Mesh offline: \(String(error.localizedDescription.prefix(48)))"
        }
    }

    public func disconnect() async {
        for t in channelTasks { t.cancel() }
        channelTasks.removeAll()

        if let ch = realtimeChannel, let client = WatchSessionManager.shared.supabaseClient {
            await ch.untrack()
            await client.removeChannel(ch)
        }
        realtimeChannel = nil
        isConnected = false
    }

    // MARK: - Wrist Continuity Actions

    public func broadcastLoreenVeilAll(enabled: Bool) async {
        resetIdleDisconnectTimer()
        globalLoreenVeilOn = enabled
        defaults.set(enabled, forKey: "loreen_veil_enabled")

        if !isConnected { await connectOnDemand() }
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
        await sendBroadcast(cmd)
        WKInterfaceDevice.current().play(.click)
        statusBanner = enabled ? "Veil sent to fleet" : "Unveiled fleet"
    }

    public func toggleLoreenVeilOnDevice(_ targetKey: String, enabled: Bool) async {
        resetIdleDisconnectTimer()
        if !isConnected { await connectOnDemand() }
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
        await sendBroadcast(cmd)
        WKInterfaceDevice.current().play(.click)
    }

    public func sendScreenDirector(module: String, targetKey: String) async {
        resetIdleDisconnectTimer()
        if !isConnected { await connectOnDemand() }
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
        await sendBroadcast(cmd)
        WKInterfaceDevice.current().play(.click)
        statusBanner = "Directed → \(module.capitalized)"
    }

    public func sendQuickDrop(text: String, targetKey: String?) async {
        let trimmed = text.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmed.isEmpty else { return }
        resetIdleDisconnectTimer()
        if !isConnected { await connectOnDemand() }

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
        await sendBroadcast(cmd)
        await insertDurableDrop(targetKey: targetKey, dropType: dropType, title: payload["title"], url: isUrl ? trimmed : nil, text: trimmed)
        WKInterfaceDevice.current().play(.success)
        statusBanner = "Drop sent"
    }

    public func sendFindPing(targetKey: String) async {
        resetIdleDisconnectTimer()
        if !isConnected { await connectOnDemand() }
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
        async let b: Void = sendBroadcast(cmd)
        async let p: Void = invokeRemoteDispatch(
            action: "find_ping",
            targetKey: targetKey,
            title: "Find My Device",
            body: "\(localDisplayName) is ringing this device",
            cmdId: cmdId
        )
        _ = await (b, p)
        statusBanner = "Ring sent ✓"
    }

    public func sendVolume(level: Int? = nil, delta: Int? = nil, muted: String? = nil, targetKey: String) async {
        resetIdleDisconnectTimer()
        if !isConnected { await connectOnDemand() }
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
        await sendBroadcast(cmd)
        WKInterfaceDevice.current().play(.click)
        statusBanner = muted != nil ? "Mute toggled" : (delta != nil ? "Vol \(delta! >= 0 ? "+" : "")\(delta!)%" : "Vol \(level ?? 0)%")
    }

    public func sendMedia(op: String, targetKey: String) async {
        resetIdleDisconnectTimer()
        if !isConnected { await connectOnDemand() }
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
        await sendBroadcast(cmd)
        WKInterfaceDevice.current().play(.click)
        statusBanner = "Media \(op)"
    }

    public func sendSlide(direction: String, targetKey: String) async {
        resetIdleDisconnectTimer()
        if !isConnected { await connectOnDemand() }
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
        await sendBroadcast(cmd)
        WKInterfaceDevice.current().play(.click)
        statusBanner = "Slide \(direction)"
    }

    public func sendLockDevice(targetKey: String) async {
        resetIdleDisconnectTimer()
        if !isConnected { await connectOnDemand() }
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
        await sendBroadcast(cmd)
        WKInterfaceDevice.current().play(.notification)
        statusBanner = "Lock sent"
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

    private func publishPresence(channel: RealtimeChannelV2) async {
        let payload = buildPresencePayload()
        livePresences[localDeviceKey] = payload
        rebuildDevices()
        try? await channel.track(payload)
    }

    private func handlePresenceAction(_ action: any PresenceAction) {
        let joins = (try? action.decodeJoins(as: WatchOrbitPresencePayload.self, ignoreOtherTypes: true)) ?? []
        let leaves = (try? action.decodeLeaves(as: WatchOrbitPresencePayload.self, ignoreOtherTypes: true)) ?? []
        let joinedKeys = Set(joins.map(\.deviceKey).filter { !$0.isEmpty })
        for p in leaves where !p.deviceKey.isEmpty && p.deviceKey != localDeviceKey && !joinedKeys.contains(p.deviceKey) {
            livePresences.removeValue(forKey: p.deviceKey)
        }
        for p in joins where !p.deviceKey.isEmpty {
            livePresences[p.deviceKey] = p
        }
        rebuildDevices()
    }

    private func handleIncomingCommand(_ raw: JSONObject) async {
        let inner = (raw["cmd_id"] != nil || raw["action"] != nil) ? raw : (raw["payload"]?.objectValue ?? raw)
        guard let data = try? JSONEncoder().encode(inner),
              let cmd = try? JSONDecoder().decode(WatchOrbitCommand.self, from: data) else {
            return
        }
        let nowMs = Int64(Date().timeIntervalSince1970 * 1000)
        guard cmd.sourceDeviceKey != localDeviceKey,
              cmd.targetDeviceKey == "all" || cmd.targetDeviceKey == localDeviceKey,
              !processedCmdSet.contains(cmd.cmdId),
              (nowMs - cmd.issuedAtMs) <= cmd.ttlMs else {
            return
        }
        processedCmdSet.insert(cmd.cmdId)
        processedCmdOrder.append(cmd.cmdId)
        if processedCmdOrder.count > maxCmdHistory {
            processedCmdSet.remove(processedCmdOrder.removeFirst())
        }

        if cmd.action == "loreen_veil_set" {
            let enabled = (cmd.payload["enabled"] ?? "false").lowercased() == "true"
            globalLoreenVeilOn = enabled
            defaults.set(enabled, forKey: "loreen_veil_enabled")
            if let ch = realtimeChannel {
                let ack = WatchOrbitAck(
                    cmdId: cmd.cmdId,
                    deviceKey: localDeviceKey,
                    deviceName: localDisplayName,
                    ok: true,
                    message: enabled ? "Veiled" : "Unveiled"
                )
                try? await ch.broadcast(event: "ack", message: ack)
            }
        } else if cmd.action == "find_ping" {
            triggerWristRingAlert(sourceDeviceName: cmd.sourceDeviceName)
            if let ch = realtimeChannel {
                let ack = WatchOrbitAck(
                    cmdId: cmd.cmdId,
                    deviceKey: localDeviceKey,
                    deviceName: localDisplayName,
                    ok: true,
                    message: "Ringing Watch"
                )
                try? await ch.broadcast(event: "ack", message: ack)
            }
        }
    }

    private func handleIncomingAck(_ raw: JSONObject) {
        let inner = (raw["cmd_id"] != nil && raw["device_key"] != nil) ? raw : (raw["payload"]?.objectValue ?? raw)
        guard let data = try? JSONEncoder().encode(inner),
              let ack = try? JSONDecoder().decode(WatchOrbitAck.self, from: data) else {
            return
        }
        if ack.deviceKey != localDeviceKey {
            WKInterfaceDevice.current().play(ack.ok ? .success : .failure)
            statusBanner = "\(ack.deviceName): \(ack.message)"
        }
    }

    private func sendBroadcast(_ cmd: WatchOrbitCommand) async {
        guard let ch = realtimeChannel else { return }
        try? await ch.broadcast(event: "cmd", message: cmd)
    }

    private func invokeRemoteDispatch(
        action: String,
        targetKey: String,
        title: String,
        body: String,
        cmdId: String
    ) async {
        guard let token = WatchSessionManager.shared.activeAccessToken, !token.isEmpty else { return }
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
        _ = try? await URLSession.shared.data(for: req)
    }

    private func upsertWatchRecord(client: SupabaseClient, userId: String) async {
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
            last_seen_at: ISO8601DateFormatter().string(from: Date()),
            is_active: true
        )
        do {
            try await client.from("orbit_devices")
                .upsert(row, onConflict: "user_id,device_key", returning: .minimal)
                .execute()
        } catch {
            guard let token = WatchSessionManager.shared.activeAccessToken, !token.isEmpty else { return }
            var comps = URLComponents(url: WatchSessionManager.shared.supabaseUrl.appendingPathComponent("rest/v1/orbit_devices"), resolvingAgainstBaseURL: false)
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
            _ = try? await URLSession.shared.data(for: req)
        }
    }

    private func fetchDurableFleet(userIdOverride: String? = nil) async {
        guard let userId = userIdOverride ?? resolvedUserId() else {
            return
        }
        if let client = WatchSessionManager.shared.supabaseClient,
           let rows: [WatchOrbitDeviceRecord] = try? await client.from("orbit_devices")
            .select()
            .eq("user_id", value: userId)
            .eq("is_active", value: true)
            .order("last_seen_at", ascending: false)
            .execute()
            .value {
            dbRecords = rows
            rebuildDevices()
            return
        }
        guard let token = WatchSessionManager.shared.activeAccessToken, !token.isEmpty else { return }
        var comps = URLComponents(url: WatchSessionManager.shared.supabaseUrl.appendingPathComponent("rest/v1/orbit_devices"), resolvingAgainstBaseURL: false)
        comps?.queryItems = [
            URLQueryItem(name: "select", value: "*"),
            URLQueryItem(name: "user_id", value: "eq.\(userId)"),
            URLQueryItem(name: "is_active", value: "eq.true"),
            URLQueryItem(name: "order", value: "last_seen_at.desc")
        ]
        guard let url = comps?.url else { return }
        var req = URLRequest(url: url)
        req.httpMethod = "GET"
        req.timeoutInterval = 10
        req.setValue("Bearer \(token)", forHTTPHeaderField: "Authorization")
        req.setValue(WatchSessionManager.shared.supabaseAnonKey, forHTTPHeaderField: "apikey")
        req.setValue("application/json", forHTTPHeaderField: "Accept")
        if let (data, resp) = try? await URLSession.shared.data(for: req),
           let http = resp as? HTTPURLResponse, (200...299).contains(http.statusCode),
           let rows = try? JSONDecoder().decode([WatchOrbitDeviceRecord].self, from: data) {
            dbRecords = rows
            rebuildDevices()
        }
    }

    private func insertDurableDrop(targetKey: String?, dropType: String, title: String?, url: String?, text: String?) async {
        guard let client = WatchSessionManager.shared.supabaseClient,
              let userId = WatchSessionManager.shared.currentUserId?.uuidString.lowercased() else {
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
        try? await client.from("orbit_drops")
            .insert(row, returning: .minimal)
            .execute()
    }

    private func rebuildDevices() {
        var map: [String: WatchOrbitDevice] = [:]
        for r in dbRecords where r.isActive {
            map[r.deviceKey] = WatchOrbitDevice(
                deviceKey: r.deviceKey,
                displayName: r.displayName,
                platform: r.platform,
                state: r.deviceKey == localDeviceKey ? "active" : "offline",
                batteryPct: r.lastBatteryPct,
                batteryState: r.lastBatteryState ?? "unknown",
                activeModule: r.lastActiveModule,
                handoffTitle: nil,
                loreenVeil: false,
                isLocal: r.deviceKey == localDeviceKey,
                isOnline: false
            )
        }
        for (key, p) in livePresences {
            let dk = p.deviceKey.isEmpty ? key : p.deviceKey
            map[dk] = WatchOrbitDevice(
                deviceKey: dk,
                displayName: p.displayName,
                platform: p.platform,
                state: p.state,
                batteryPct: p.batteryPct,
                batteryState: p.batteryState,
                activeModule: p.activeModule,
                handoffTitle: p.handoff?.title,
                loreenVeil: p.loreenVeil,
                isLocal: dk == localDeviceKey,
                isOnline: p.state != "offline"
            )
        }
        devices = map.values.sorted { lhs, rhs in
            if lhs.isLocal != rhs.isLocal { return lhs.isLocal }
            if lhs.isOnline != rhs.isOnline { return lhs.isOnline }
            return lhs.displayName < rhs.displayName
        }
    }
}
