import Foundation
import Combine
import Supabase

/// Cross-device Presence 2.0 & Continuity Command Bus (`orbit_remote:<user_id>`).
/// Designed for zero Keychain prompts (`GroupDefaults`), lean egress, and non-fatal DB fallbacks.
@MainActor
public final class OrbitConstellationService: ObservableObject {
    public static let shared = OrbitConstellationService()

    // MARK: - Published State

    @Published public private(set) var devices: [OrbitConstellationDevice] = []
    @Published public private(set) var incomingDrops: [OrbitDropItem] = []
    @Published public private(set) var activeHandoffCandidate: OrbitConstellationDevice?
    @Published public private(set) var isConnected: Bool = false
    @Published public private(set) var lastAckToast: String?
    @Published public private(set) var remoteLoreenVeilRequested: Bool?

    // MARK: - Local Device Identity

    private let deviceKeyDefaultsKey = "orbit_constellation_device_key_v1"
    public private(set) var localDeviceKey: String
    public private(set) var localDisplayName: String = "Orbit Device"
    public private(set) var localPlatform: OrbitDevicePlatform = .macos
    public private(set) var localFormFactor: OrbitDeviceFormFactor = .desktop
    public private(set) var localCapabilities = OrbitDeviceCapabilities()

    private var localState: OrbitActivityState = .active
    private var localBatteryPct: Int?
    private var localBatteryState: OrbitBatteryState = .unknown
    private var localActiveModule: String = "dashboard"
    private var localHandoff: OrbitHandoffContext?
    private var localLastInteractionMs: Int64 = Int64(Date().timeIntervalSince1970 * 1000)

    // MARK: - Runtime Channels & Buffers

    private var realtimeChannel: RealtimeChannelV2?
    private var dropsRealtimeChannel: RealtimeChannelV2?
    private var channelTasks: [Task<Void, Never>] = []
    private var livePresences: [String: OrbitPresencePayload] = [:]
    private var dbRecords: [OrbitDeviceRecord] = []
    private var activeUserId: String?

    private var processedCmdOrder: [String] = []
    private var processedCmdSet: Set<String> = []
    private let maxProcessedCmdHistory = 100

    private var pendingPresenceTask: Task<Void, Never>?
    private var lastDbUpsertDate: Date = .distantPast
    private var lastDbStateSignature: String = ""
    private var isConfigured = false

    private init() {
        let defaults = GroupDefaults.shared.userDefaults
        if let existing = defaults.string(forKey: deviceKeyDefaultsKey), !existing.isEmpty {
            self.localDeviceKey = existing
        } else {
            let fresh = "orbit-\(UUID().uuidString.lowercased())"
            defaults.set(fresh, forKey: deviceKeyDefaultsKey)
            self.localDeviceKey = fresh
        }
    }

    // MARK: - Lifecycle & Configuration

    public func configure(
        platform: OrbitDevicePlatform,
        formFactor: OrbitDeviceFormFactor,
        displayName: String,
        capabilities: OrbitDeviceCapabilities
    ) {
        self.localPlatform = platform
        self.localFormFactor = formFactor
        self.localDisplayName = displayName
        self.localCapabilities = capabilities
        self.isConfigured = true
        rebuildMergedDevices()
    }

    public func start() async {
        guard isConfigured else { return }
        guard SettingsService.shared.settings.cloudSyncEnabled else { return }
        guard let userId = await effectiveUserIdAsync() else { return }

        if realtimeChannel != nil && activeUserId == userId {
            await publishPresenceNow()
            return
        }

        await stop()
        activeUserId = userId

        let client = SupabaseService.shared.client
        let key = localDeviceKey
        let channel = client.channel("orbit_remote:\(userId)") { config in
            config.presence.key = key
        }

        let presenceStream = channel.presenceChange()
        let cmdStream = channel.broadcastStream(event: "cmd")
        let ackStream = channel.broadcastStream(event: "ack")

        do {
            try await channel.subscribeWithError()
            self.realtimeChannel = channel
            self.isConnected = true

            let pTask = Task { [weak self] in
                for await action in presenceStream {
                    self?.handlePresenceAction(action)
                }
            }
            let cTask = Task { [weak self] in
                for await raw in cmdStream {
                    await self?.handleIncomingBroadcastCommand(raw)
                }
            }
            let aTask = Task { [weak self] in
                for await raw in ackStream {
                    self?.handleIncomingAck(raw)
                }
            }
            channelTasks = [pTask, cTask, aTask]

            await publishPresenceNow()
            await upsertLocalDeviceRecord(force: true)
            await fetchDurableFleetAndDrops(userId: userId)
            await setupDropsRealtime(userId: userId)
        } catch {
            self.isConnected = false
            print("[OrbitConstellation] Failed to subscribe to orbit_remote:\(userId): \(error)")
        }
    }

    public func stop() async {
        pendingPresenceTask?.cancel()
        pendingPresenceTask = nil

        for task in channelTasks {
            task.cancel()
        }
        channelTasks.removeAll()

        if let ch = realtimeChannel {
            await ch.untrack()
            await SupabaseService.shared.client.removeChannel(ch)
            realtimeChannel = nil
        }
        if let dropsCh = dropsRealtimeChannel {
            await SupabaseService.shared.client.removeChannel(dropsCh)
            dropsRealtimeChannel = nil
        }
        isConnected = false
    }

    // MARK: - Presence Telemetry Updates

    public func updateLocalState(
        state: OrbitActivityState? = nil,
        batteryPct: Int? = nil,
        batteryState: OrbitBatteryState? = nil,
        activeModule: String? = nil,
        handoff: OrbitHandoffContext?? = nil,
        interactionOccurred: Bool = false
    ) {
        if let state { localState = state }
        if let batteryPct { localBatteryPct = max(0, min(100, batteryPct)) }
        if let batteryState { localBatteryState = batteryState }
        if let activeModule { localActiveModule = activeModule }
        if let handoff { localHandoff = handoff }
        if interactionOccurred {
            localLastInteractionMs = Int64(Date().timeIntervalSince1970 * 1000)
        }

        // Update local entry immediately for responsive UI
        livePresences[localDeviceKey] = buildPresencePayload()
        rebuildMergedDevices()

        guard isConnected else { return }
        scheduleDebouncedPresencePublish()
    }

    public func refreshFleetAndDrops() async {
        guard let userId = await effectiveUserIdAsync() else { return }
        await fetchDurableFleetAndDrops(userId: userId)
    }

    private func scheduleDebouncedPresencePublish() {
        pendingPresenceTask?.cancel()
        pendingPresenceTask = Task { [weak self] in
            try? await Task.sleep(nanoseconds: 1_500_000_000)
            guard !Task.isCancelled else { return }
            await self?.publishPresenceNow()
            await self?.upsertLocalDeviceRecord(force: false)
        }
    }

    private func buildPresencePayload() -> OrbitPresencePayload {
        OrbitPresencePayload(
            deviceKey: localDeviceKey,
            displayName: localDisplayName,
            platform: localPlatform,
            formFactor: localFormFactor,
            state: localState,
            batteryPct: localBatteryPct,
            batteryState: localBatteryState,
            activeModule: localActiveModule,
            handoff: localHandoff,
            loreenVeil: SettingsService.shared.settings.isLoreenVeilActiveForTagdos,
            lastInteractionMs: localLastInteractionMs,
            capabilities: localCapabilities
        )
    }

    private func publishPresenceNow() async {
        guard let channel = realtimeChannel else { return }
        let payload = buildPresencePayload()
        livePresences[localDeviceKey] = payload
        rebuildMergedDevices()
        do {
            try await channel.track(payload)
        } catch {
            print("[OrbitConstellation] Failed to track presence: \(error)")
        }
    }

    // MARK: - Outbound Continuity Actions

    public func broadcastLoreenVeilAll(enabled: Bool) async {
        if SettingsService.shared.settings.loreenVeilUnlocked {
            SettingsService.shared.update { s in
                s.loreenVeilEnabled = enabled
            }
            NotificationCenter.default.post(name: .orbitConstellationLoreenChanged, object: enabled)
            scheduleDebouncedPresencePublish()
        }

        let cmd = OrbitRemoteCommand(
            sourceDeviceKey: localDeviceKey,
            sourceDeviceName: localDisplayName,
            targetDeviceKey: "all",
            action: .loreenVeilSet,
            payload: ["enabled": enabled ? "true" : "false"],
            ttlMs: 30_000
        )
        await sendBroadcastCommand(cmd)
        lastAckToast = enabled ? "Loreen Veil sent to fleet" : "Loreen Veil lifted across fleet"
    }

    public func toggleLoreenVeilOnDevice(_ targetDeviceKey: String, enabled: Bool) async {
        let cmd = OrbitRemoteCommand(
            sourceDeviceKey: localDeviceKey,
            sourceDeviceName: localDisplayName,
            targetDeviceKey: targetDeviceKey,
            action: .loreenVeilSet,
            payload: ["enabled": enabled ? "true" : "false"],
            ttlMs: 30_000
        )
        await sendBroadcastCommand(cmd)
    }

    public func beamPrism(url: String, title: String?, targetDeviceKey: String?) async {
        let target = targetDeviceKey ?? "all"
        let cmd = OrbitRemoteCommand(
            sourceDeviceKey: localDeviceKey,
            sourceDeviceName: localDisplayName,
            targetDeviceKey: target,
            action: .prismBeam,
            payload: [
                "url": url,
                "title": title ?? url
            ],
            ttlMs: 30_000
        )
        await sendBroadcastCommand(cmd)

        // Also persist in 24h inbox so sleeping/offline targets receive it upon wake
        await insertDurableDrop(
            targetDeviceKey: targetDeviceKey,
            dropType: .prismBeam,
            title: title,
            url: url,
            contentText: nil
        )
        lastAckToast = "Beamed to \(target == "all" ? "Constellation" : targetName(for: target))"
    }

    public func sendDrop(
        text: String?,
        url: String? = nil,
        title: String? = nil,
        type: OrbitDropType = .clipboardText,
        targetDeviceKey: String? = nil
    ) async {
        let target = targetDeviceKey ?? "all"
        var payload: [String: String] = ["drop_type": type.rawValue]
        if let text, !text.isEmpty { payload["text"] = text }
        if let url, !url.isEmpty { payload["url"] = url }
        if let title, !title.isEmpty { payload["title"] = title }

        let cmd = OrbitRemoteCommand(
            sourceDeviceKey: localDeviceKey,
            sourceDeviceName: localDisplayName,
            targetDeviceKey: target,
            action: .orbitDrop,
            payload: payload,
            ttlMs: 30_000
        )
        await sendBroadcastCommand(cmd)
        await insertDurableDrop(
            targetDeviceKey: targetDeviceKey,
            dropType: type,
            title: title,
            url: url,
            contentText: text
        )
        lastAckToast = "Drop sent to \(target == "all" ? "Constellation" : targetName(for: target))"
    }

    public func sendScreenDirector(module: String, targetDeviceKey: String) async {
        let cmd = OrbitRemoteCommand(
            sourceDeviceKey: localDeviceKey,
            sourceDeviceName: localDisplayName,
            targetDeviceKey: targetDeviceKey,
            action: .screenDirector,
            payload: ["module": module],
            ttlMs: 15_000
        )
        await sendBroadcastCommand(cmd)
        lastAckToast = "Directed \(targetName(for: targetDeviceKey)) → \(module.capitalized)"
    }

    public func consumeDrop(_ drop: OrbitDropItem) async {
        incomingDrops.removeAll { $0.id == drop.id }
        guard let userId = await effectiveUserIdAsync() else { return }
        do {
            struct UpdatePayload: Encodable {
                let is_consumed: Bool
            }
            try await SupabaseService.shared.client
                .from("orbit_drops")
                .update(UpdatePayload(is_consumed: true), returning: .minimal)
                .eq("id", value: drop.id.uuidString.lowercased())
                .eq("user_id", value: userId)
                .execute()
        } catch {
            // Non-fatal if migration not yet applied or ephemeral broadcast-only drop
        }
    }

    public func clearAckToast() {
        lastAckToast = nil
    }

    // MARK: - Inbound Presence & Command Bus Handlers

    private func handlePresenceAction(_ action: any PresenceAction) {
        if let joins = try? action.decodeJoins(as: OrbitPresencePayload.self, ignoreOtherTypes: true) {
            for payload in joins where !payload.deviceKey.isEmpty {
                livePresences[payload.deviceKey] = payload
            }
        }
        if let leaves = try? action.decodeLeaves(as: OrbitPresencePayload.self, ignoreOtherTypes: true) {
            for payload in leaves where !payload.deviceKey.isEmpty {
                if payload.deviceKey != localDeviceKey {
                    livePresences.removeValue(forKey: payload.deviceKey)
                }
            }
        }
        livePresences[localDeviceKey] = buildPresencePayload()
        rebuildMergedDevices()
    }

    private func handleIncomingBroadcastCommand(_ raw: JSONObject) async {
        let inner = raw["payload"]?.objectValue ?? raw
        guard let data = try? JSONEncoder().encode(inner),
              let cmd = try? JSONDecoder().decode(OrbitRemoteCommand.self, from: data) else {
            return
        }

        let nowMs = Int64(Date().timeIntervalSince1970 * 1000)
        guard OrbitConstellationEngine.shouldProcessCommand(
            cmd,
            localDeviceKey: localDeviceKey,
            nowMs: nowMs,
            processedCmdIds: processedCmdSet
        ) else {
            return
        }

        recordProcessedCmdId(cmd.cmdId)

        switch cmd.action {
        case .loreenVeilSet:
            let enabled = (cmd.payload["enabled"] ?? "false").lowercased() == "true"
            if SettingsService.shared.settings.loreenVeilUnlocked {
                SettingsService.shared.update { s in
                    s.loreenVeilEnabled = enabled
                }
                remoteLoreenVeilRequested = enabled
                NotificationCenter.default.post(name: .orbitConstellationLoreenChanged, object: enabled)
                scheduleDebouncedPresencePublish()
                await sendAck(for: cmd, ok: true, message: enabled ? "Loreen Veil enabled" : "Loreen Veil lifted")
            } else {
                await sendAck(for: cmd, ok: false, message: "Loreen Veil not unlocked on \(localDisplayName)")
            }

        case .prismBeam:
            if let url = cmd.payload["url"], !url.isEmpty {
                let title = cmd.payload["title"]
                PrismStore.shared.requestOpenInPrism(url: url, title: title, openInNewTab: true)
                NotificationCenter.default.post(
                    name: .orbitConstellationNavigate,
                    object: nil,
                    userInfo: ["module": "prism", "url": url, "title": title ?? url]
                )
                lastAckToast = "Prism Beam from \(cmd.sourceDeviceName)"
                await sendAck(for: cmd, ok: true, message: "Opened in Prism")
            }

        case .orbitDrop:
            let typeRaw = cmd.payload["drop_type"] ?? OrbitDropType.clipboardText.rawValue
            let dropType = OrbitDropType(rawValue: typeRaw) ?? .clipboardText
            let item = OrbitDropItem(
                userId: activeUserId ?? "",
                sourceDeviceKey: cmd.sourceDeviceKey,
                sourceDeviceName: cmd.sourceDeviceName,
                targetDeviceKey: cmd.targetDeviceKey == "all" ? nil : cmd.targetDeviceKey,
                dropType: dropType,
                title: cmd.payload["title"],
                url: cmd.payload["url"],
                contentText: cmd.payload["text"]
            )
            prependUniqueDrop(item)
            NotificationCenter.default.post(name: .orbitConstellationDropReceived, object: item)
            lastAckToast = "Drop from \(cmd.sourceDeviceName)"
            await sendAck(for: cmd, ok: true, message: "Drop received")

        case .screenDirector:
            if let module = cmd.payload["module"], !module.isEmpty {
                NotificationCenter.default.post(
                    name: .orbitConstellationNavigate,
                    object: nil,
                    userInfo: ["module": module]
                )
                lastAckToast = "\(cmd.sourceDeviceName) → \(module.capitalized)"
                await sendAck(for: cmd, ok: true, message: "Switched to \(module)")
            }

        default:
            break
        }
    }

    private func handleIncomingAck(_ raw: JSONObject) {
        let inner = raw["payload"]?.objectValue ?? raw
        guard let data = try? JSONEncoder().encode(inner),
              let ack = try? JSONDecoder().decode(OrbitCommandAck.self, from: data) else {
            return
        }
        if ack.deviceKey != localDeviceKey {
            lastAckToast = "\(ack.deviceName): \(ack.message)"
        }
    }

    private func sendBroadcastCommand(_ cmd: OrbitRemoteCommand) async {
        guard let channel = realtimeChannel else { return }
        do {
            try await channel.broadcast(event: "cmd", message: cmd)
        } catch {
            print("[OrbitConstellation] Broadcast command error: \(error)")
        }
    }

    private func sendAck(for cmd: OrbitRemoteCommand, ok: Bool, message: String) async {
        guard let channel = realtimeChannel else { return }
        let ack = OrbitCommandAck(
            cmdId: cmd.cmdId,
            deviceKey: localDeviceKey,
            deviceName: localDisplayName,
            ok: ok,
            message: message
        )
        try? await channel.broadcast(event: "ack", message: ack)
    }

    // MARK: - Durable Supabase Persistence (Non-Fatal if Migration Not Applied Yet)

    private func upsertLocalDeviceRecord(force: Bool) async {
        guard let userId = await effectiveUserIdAsync() else { return }
        let sig = "\(localState.rawValue)-\(localBatteryPct ?? -1)-\(localBatteryState.rawValue)-\(localActiveModule)"
        let elapsed = Date().timeIntervalSince(lastDbUpsertDate)
        if !force && elapsed < 300 && sig == lastDbStateSignature {
            return
        }

        lastDbUpsertDate = Date()
        lastDbStateSignature = sig

        struct UpsertRow: Encodable {
            let user_id: String
            let device_key: String
            let display_name: String
            let platform: String
            let form_factor: String
            let capabilities: OrbitDeviceCapabilities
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
            platform: localPlatform.rawValue,
            form_factor: localFormFactor.rawValue,
            capabilities: localCapabilities,
            last_battery_pct: localBatteryPct,
            last_battery_state: localBatteryState.rawValue,
            last_state: localState.rawValue,
            last_active_module: localActiveModule,
            last_seen_at: ISO8601DateFormatter().string(from: Date()),
            is_active: true
        )

        do {
            try await SupabaseService.shared.client
                .from("orbit_devices")
                .upsert(row, onConflict: "user_id,device_key", returning: .minimal)
                .execute()
        } catch {
            // Non-fatal when migration isn't pushed yet or offline
        }
    }

    private func fetchDurableFleetAndDrops(userId: String) async {
        let client = SupabaseService.shared.client
        do {
            let fetchedDevices: [OrbitDeviceRecord] = try await client
                .from("orbit_devices")
                .select()
                .eq("user_id", value: userId)
                .eq("is_active", value: true)
                .order("last_seen_at", ascending: false)
                .execute()
                .value
            self.dbRecords = fetchedDevices
            rebuildMergedDevices()
        } catch {
            // Non-fatal before SQL migration
        }

        do {
            let nowIso = ISO8601DateFormatter().string(from: Date())
            let fetchedDrops: [OrbitDropItem] = try await client
                .from("orbit_drops")
                .select()
                .eq("user_id", value: userId)
                .eq("is_consumed", value: false)
                .gt("expires_at", value: nowIso)
                .order("created_at", ascending: false)
                .limit(20)
                .execute()
                .value

            let filtered = fetchedDrops.filter { drop in
                drop.sourceDeviceKey != localDeviceKey
                && (drop.targetDeviceKey == nil || drop.targetDeviceKey == "all" || drop.targetDeviceKey == localDeviceKey)
            }
            for item in filtered.reversed() {
                prependUniqueDrop(item)
            }
        } catch {
            // Non-fatal before SQL migration
        }
    }

    private func insertDurableDrop(
        targetDeviceKey: String?,
        dropType: OrbitDropType,
        title: String?,
        url: String?,
        contentText: String?
    ) async {
        guard let userId = await effectiveUserIdAsync() else { return }
        struct InsertDrop: Encodable {
            let user_id: String
            let source_device_key: String
            let source_device_name: String
            let target_device_key: String?
            let drop_type: String
            let title: String?
            let url: String?
            let content_text: String?
        }

        let row = InsertDrop(
            user_id: userId,
            source_device_key: localDeviceKey,
            source_device_name: localDisplayName,
            target_device_key: targetDeviceKey == "all" ? nil : targetDeviceKey,
            drop_type: dropType.rawValue,
            title: title,
            url: url,
            content_text: contentText
        )

        do {
            try await SupabaseService.shared.client
                .from("orbit_drops")
                .insert(row, returning: .minimal)
                .execute()
        } catch {
            // Non-fatal before SQL migration
        }
    }

    private func setupDropsRealtime(userId: String) async {
        if dropsRealtimeChannel != nil { return }
        let client = SupabaseService.shared.client
        let ch = client.channel("orbit_drops_\(userId)")
        let changes = ch.postgresChange(
            AnyAction.self,
            schema: "public",
            table: "orbit_drops",
            filter: .eq("user_id", value: userId)
        )
        do {
            try await ch.subscribeWithError()
            dropsRealtimeChannel = ch
            let task = Task { [weak self] in
                for await _ in changes {
                    await self?.fetchDurableFleetAndDrops(userId: userId)
                }
            }
            channelTasks.append(task)
        } catch {
            // Non-fatal before SQL migration
        }
    }

    // MARK: - Helpers

    private func rebuildMergedDevices() {
        let merged = OrbitConstellationEngine.mergeFleet(
            dbRecords: dbRecords,
            livePresences: livePresences,
            localDeviceKey: localDeviceKey
        )
        self.devices = merged
        self.activeHandoffCandidate = OrbitConstellationEngine.selectHandoffCandidate(
            from: merged,
            localDeviceKey: localDeviceKey
        )
    }

    private func recordProcessedCmdId(_ cmdId: String) {
        processedCmdSet.insert(cmdId)
        processedCmdOrder.append(cmdId)
        if processedCmdOrder.count > maxProcessedCmdHistory {
            let removed = processedCmdOrder.removeFirst()
            processedCmdSet.remove(removed)
        }
    }

    private func prependUniqueDrop(_ item: OrbitDropItem) {
        if !incomingDrops.contains(where: { $0.id == item.id }) {
            incomingDrops.insert(item, at: 0)
            if incomingDrops.count > 25 {
                incomingDrops = Array(incomingDrops.prefix(25))
            }
        }
    }

    private func targetName(for deviceKey: String) -> String {
        devices.first(where: { $0.deviceKey == deviceKey })?.displayName ?? "Device"
    }

    private func effectiveUserIdAsync() async -> String? {
        if let id = AuthService.shared.currentUser?.id, id != "guest" {
            return id.lowercased()
        }
        if let stored = GroupDefaults.shared.userDefaults.string(forKey: "supabase_user_id"), stored != "guest" {
            return stored.lowercased()
        }
        if let session = try? await SupabaseService.shared.client.auth.session {
            let uid = session.user.id.uuidString.lowercased()
            if uid != "guest" { return uid }
        }
        return nil
    }
}
