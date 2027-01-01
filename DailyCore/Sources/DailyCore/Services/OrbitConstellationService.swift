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
    @Published public private(set) var lastStatusIsError: Bool = false
    @Published public private(set) var lastStatusUpdatedAt: Date = .distantPast
    @Published public private(set) var remoteLoreenVeilRequested: Bool?
    @Published public private(set) var activeFindRingAlert: OrbitFindRingAlert?
    @Published public private(set) var activeBreathingSession: OrbitSyncedBreathingSession?
    @Published public private(set) var lastAiOffloadResult: OrbitAiOffloadResult?
    @Published public private(set) var isAiOffloadPending: Bool = false
    @Published public private(set) var pendingCameraRequest: OrbitCameraShutterRequest?
    @Published public var lanFastLaneEnabled: Bool = false
    @Published public private(set) var lanPeerCount: Int = 0
    @Published public private(set) var lanPeerKeys: Set<String> = []
    @Published public private(set) var dismissedHandoffKey: String?
    @Published public private(set) var downloadingDropIds: Set<UUID> = []
    @Published public private(set) var uploadingFileProgress: Double? = nil

    // MARK: - Live Camera Share / Multi-Cam Director State
    @Published public private(set) var pendingCameraInvite: OrbitCameraShareInvite?
    @Published public private(set) var activeIncomingCameras: [OrbitCameraStreamSession] = []
    @Published public var isMultiCamDirectorPresented: Bool = false
    @Published public private(set) var activeOutgoingCameraSessionId: String?
    @Published public private(set) var outgoingCameraTargetKey: String?
    @Published public private(set) var outgoingCameraViewers: Set<String> = []
    @Published public private(set) var incomingCameraControl: OrbitCameraShareControlRequest?
    @Published public private(set) var latestCameraSenderEvent: OrbitCameraShareSenderEvent?

    public var onVolumeCommand: ((_ level: Int?, _ delta: Int?, _ muted: String?) -> (ok: Bool, message: String))?
    public var onReadVolumeState: (@MainActor () -> (pct: Int?, muted: Bool?))?
    public var onMediaCommand: ((_ op: String) -> (ok: Bool, message: String))?
    public var onSlideCommand: ((_ direction: String) -> (ok: Bool, message: String))?
    public var onShortcutCommand: ((_ name: String) -> (ok: Bool, message: String))?
    public var onLockCommand: (() -> (ok: Bool, message: String))?
    public var onSyncedBreathingCommand: ((OrbitSyncedBreathingSession?) -> Void)?
    public var onCameraShutterCommand: ((OrbitCameraShutterRequest) -> Void)?
    public var onTorchCommand: ((_ mode: String) -> (ok: Bool, on: Bool, message: String))?
    public var onReadTorchState: (@MainActor () -> Bool?)?
    public var onHapticNudgeCommand: ((_ sourceDeviceName: String, _ label: String) -> Void)?
    public var onIncomingCameraFrame: (@Sendable (_ sessionId: String, _ jpegData: Data) -> Void)? {
        get { cameraFrameSink.get() }
        set { cameraFrameSink.set(newValue) }
    }
    public var onCameraSessionRemoved: ((_ sessionId: String) -> Void)?

    // MARK: - Local Device Identity

    private let deviceKeyDefaultsKey = "orbit_constellation_device_key_v1"
    private let lanFastLaneDefaultsKey = "orbit_lan_fast_lane_enabled_v1"
    private let lanFastLane = OrbitLanFastLaneService()
    private var lanCancellables: Set<AnyCancellable> = []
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
    private var localVolumePct: Int?
    private var localIsMuted: Bool?
    private var localTorchOn: Bool?
    private var localLastInteractionMs: Int64 = Int64(Date().timeIntervalSince1970 * 1000)
    private var localPushProvider: String = "none"
    private var localPushToken: String?
    private var localPushEnv: String = "production"
    private var localApnsTopic: String?
    private var guardianState = OrbitBatteryGuardianState()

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
    private var notifiedDropOrder: [String] = []
    private var notifiedDropSet: Set<String> = []
    private let maxNotifiedDropHistory = 200
    private var localHostedFileTokensByDropId: [UUID: String] = [:]
    private var lanAutoEnabledForCameraShare: Bool = false
    private var autoLanReleaseTask: Task<Void, Never>?
    private var outgoingCameraToken: String?
    private var incomingCameraTasks: [String: Task<Void, Never>] = [:]
    private var incomingCameraClientIds: [String: UUID] = [:]
    private var incomingCameraFpsTimer: Task<Void, Never>?
    private let cameraFrameCounters = CameraFrameCounterBox()
    private let cameraFrameSink = CameraFrameSinkBox()

    private static let isoFormatter = ISO8601DateFormatter()

    private var pendingPresenceTask: Task<Void, Never>?
    private var dropsRefetchTask: Task<Void, Never>?
    private var toastDismissTask: Task<Void, Never>?
    private var lastDbUpsertDate: Date = .distantPast
    private var lastDbStateSignature: String = ""
    private var lastPublishedPresenceSignature: String = ""
    private var lastPublishedPresenceDate: Date = .distantPast
    private var localDropPushGuardUntil: Date = .distantPast
    private var isConfigured = false
    private var isStarting = false

    private init() {
        let defaults = GroupDefaults.shared.userDefaults
        if let existing = defaults.string(forKey: deviceKeyDefaultsKey), !existing.isEmpty {
            self.localDeviceKey = existing
        } else {
            let fresh = "orbit-\(UUID().uuidString.lowercased())"
            defaults.set(fresh, forKey: deviceKeyDefaultsKey)
            self.localDeviceKey = fresh
        }
        self.localPushProvider = defaults.string(forKey: "orbit_constellation_push_provider_v1") ?? "none"
        self.localPushToken = defaults.string(forKey: "orbit_constellation_push_token_v1")
        self.localPushEnv = defaults.string(forKey: "orbit_constellation_push_env_v1") ?? "production"
        self.localApnsTopic = defaults.string(forKey: "orbit_constellation_apns_topic_v1")
        self.lanFastLaneEnabled = defaults.bool(forKey: lanFastLaneDefaultsKey)

        lanFastLane.$peerCount
            .receive(on: RunLoop.main)
            .sink { [weak self] count in
                self?.lanPeerCount = count
            }
            .store(in: &lanCancellables)

        lanFastLane.$lanPeerKeys
            .receive(on: RunLoop.main)
            .sink { [weak self] keys in
                self?.lanPeerKeys = keys
            }
            .store(in: &lanCancellables)

        lanFastLane.onIncomingMessage = { [weak self] event, payloadData in
            guard let self,
                  let jsonObj = try? JSONDecoder().decode(JSONObject.self, from: payloadData) else {
                return
            }
            Task { @MainActor in
                if event == "cmd" {
                    await self.handleIncomingBroadcastCommand(jsonObj)
                } else if event == "ack" {
                    self.handleIncomingAck(jsonObj)
                }
            }
        }
    }

    /// Registers a native APNs (hex) device token and persists it to `orbit_devices`.
    public func registerPushToken(
        tokenHex: String,
        provider: String = "apns",
        env: String,
        topic: String?
    ) async {
        let cleaned = tokenHex.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !cleaned.isEmpty else { return }
        localPushProvider = provider
        localPushToken = cleaned
        localPushEnv = env
        localApnsTopic = topic

        let defaults = GroupDefaults.shared.userDefaults
        defaults.set(provider, forKey: "orbit_constellation_push_provider_v1")
        defaults.set(cleaned, forKey: "orbit_constellation_push_token_v1")
        defaults.set(env, forKey: "orbit_constellation_push_env_v1")
        if let topic {
            defaults.set(topic, forKey: "orbit_constellation_apns_topic_v1")
        }
        await upsertLocalDeviceRecord(force: true)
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
        guard !isStarting else { return }
        isStarting = true
        defer { isStarting = false }
        guard let userId = await effectiveUserIdAsync() else { return }

        if realtimeChannel != nil && activeUserId == userId && isConnected {
            await publishPresenceNow()
            return
        }

        await stop(markOffline: false)
        activeUserId = userId

        let client = SupabaseService.shared.client
        let key = localDeviceKey
        let channel = client.channel("orbit_remote:\(userId)") { config in
            config.presence.key = key
        }

        let presenceStream = channel.presenceChange()
        let cmdStream = channel.broadcastStream(event: "cmd")
        let ackStream = channel.broadcastStream(event: "ack")

        // Fetch durable fleet immediately in parallel so UI populates without waiting for Realtime handshake
        async let initialFleetTask: Void = fetchDurableFleetAndDrops(userId: userId)

        do {
            try await withThrowingTaskGroup(of: Void.self) { group in
                group.addTask {
                    try await channel.subscribeWithError()
                }
                group.addTask {
                    try await Task.sleep(nanoseconds: 10_000_000_000)
                    throw CancellationError()
                }
                do {
                    _ = try await group.next()
                    group.cancelAll()
                } catch {
                    group.cancelAll()
                    throw error
                }
            }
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
            _ = await initialFleetTask
            await setupDropsRealtime(userId: userId)
            if lanFastLaneEnabled && !lanFastLane.isEnabled {
                lanFastLane.start(userId: userId, localDeviceKey: localDeviceKey, platform: localPlatform.rawValue)
            }
        } catch {
            self.isConnected = false
            await client.removeChannel(channel)
            client.realtimeV2.disconnect()
            _ = await initialFleetTask
            print("[OrbitConstellation] Failed to subscribe to orbit_remote:\(userId): \(error)")
        }
    }

    public func stop() async {
        await stop(markOffline: true)
    }

    private func stop(markOffline: Bool) async {
        pendingPresenceTask?.cancel()
        pendingPresenceTask = nil
        dropsRefetchTask?.cancel()
        dropsRefetchTask = nil
        toastDismissTask?.cancel()
        toastDismissTask = nil

        if markOffline, activeUserId != nil {
            localState = .offline
            await upsertLocalDeviceRecord(force: true)
        }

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
        if markOffline {
            cleanupAllCameraShareStateOnStop()
            lanFastLane.stop()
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
        volumePct: Int? = nil,
        isMuted: Bool? = nil,
        torchOn: Bool? = nil,
        interactionOccurred: Bool = false
    ) {
        if let state { localState = state }
        if let batteryPct { localBatteryPct = max(0, min(100, batteryPct)) }
        if let batteryState { localBatteryState = batteryState }
        if let activeModule { localActiveModule = activeModule }
        if let handoff { localHandoff = handoff }
        if let volumePct { localVolumePct = max(0, min(100, volumePct)) }
        if let isMuted { localIsMuted = isMuted }
        if let torchOn { localTorchOn = torchOn }
        if interactionOccurred {
            localLastInteractionMs = Int64(Date().timeIntervalSince1970 * 1000)
        }

        // Update local entry immediately for responsive UI
        let payload = buildPresencePayload()
        livePresences[localDeviceKey] = payload
        rebuildMergedDevices()

        guard isConnected else { return }
        let sig = presenceSignature(for: payload)
        let shouldPublishForHeartbeat = interactionOccurred && Date().timeIntervalSince(lastPublishedPresenceDate) >= 60
        let needsDbHeartbeat = localState != .offline && Date().timeIntervalSince(lastDbUpsertDate) >= 240
        if sig != lastPublishedPresenceSignature || shouldPublishForHeartbeat || needsDbHeartbeat {
            scheduleDebouncedPresencePublish()
        }
    }

    public func refreshFleetAndDrops() async {
        if !isConnected {
            await start()
        }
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
        let veilActive = SettingsService.shared.settings.isLoreenVeilActiveForTagdos
        var caps = localCapabilities
        caps.loreenVeilActive = veilActive
        caps.volumePct = localVolumePct
        caps.isMuted = localIsMuted
        caps.torchOn = localTorchOn
        return OrbitPresencePayload(
            deviceKey: localDeviceKey,
            displayName: localDisplayName,
            platform: localPlatform,
            formFactor: localFormFactor,
            state: localState,
            batteryPct: localBatteryPct,
            batteryState: localBatteryState,
            activeModule: localActiveModule,
            handoff: localHandoff,
            loreenVeil: veilActive,
            lastInteractionMs: localLastInteractionMs,
            capabilities: caps
        )
    }

    private func presenceSignature(for payload: OrbitPresencePayload) -> String {
        "\(payload.state.rawValue)|\(payload.batteryPct ?? -1)|\(payload.batteryState.rawValue)|\(payload.activeModule ?? "")|\(payload.handoff?.url ?? "")|\(payload.handoff?.title ?? "")|\(payload.loreenVeil)|\(localVolumePct ?? -1)|\(localIsMuted.map { $0 ? 1 : 0 } ?? -1)|\(localTorchOn.map { $0 ? 1 : 0 } ?? -1)"
    }

    private func publishPresenceNow() async {
        guard let channel = realtimeChannel else { return }
        let payload = buildPresencePayload()
        let sig = presenceSignature(for: payload)
        livePresences[localDeviceKey] = payload
        rebuildMergedDevices()
        do {
            try await channel.track(payload)
            lastPublishedPresenceSignature = sig
            lastPublishedPresenceDate = Date()
        } catch {
            print("[OrbitConstellation] Failed to track presence: \(error)")
        }
    }

    public func reportLocalNotice(_ message: String, isError: Bool = false) {
        lastStatusIsError = isError
        lastAckToast = message
        lastStatusUpdatedAt = Date()
        toastDismissTask?.cancel()
        toastDismissTask = Task { @MainActor [weak self] in
            try? await Task.sleep(nanoseconds: 5_000_000_000)
            guard !Task.isCancelled else { return }
            self?.clearAckToast()
        }
    }

    // MARK: - Outbound Continuity Actions

    public func broadcastLoreenVeilAll(enabled: Bool) async {
        if SettingsService.shared.settings.loreenVeilUnlocked {
            SettingsService.shared.update { s in
                s.loreenVeilEnabled = enabled
            }
            NotificationCenter.default.post(name: .orbitConstellationLoreenChanged, object: enabled)
            await publishPresenceNow()
            await upsertLocalDeviceRecord(force: true)
        }

        let cmd = OrbitRemoteCommand(
            sourceDeviceKey: localDeviceKey,
            sourceDeviceName: localDisplayName,
            targetDeviceKey: "all",
            action: .loreenVeilSet,
            payload: ["enabled": enabled ? "true" : "false"],
            ttlMs: 30_000
        )
        reportLocalNotice(enabled ? "Loreen Veil sent to fleet" : "Loreen Veil lifted across fleet")
        if !isConnected { await start() }
        await sendBroadcastCommand(cmd)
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
        reportLocalNotice("\(enabled ? "Veil" : "Unveil") sent → \(targetName(for: targetDeviceKey))")
        if !isConnected { await start() }
        await sendBroadcastCommand(cmd)
    }

    public func beamPrism(url: String, title: String?, targetDeviceKey: String?) async {
        let target = targetDeviceKey ?? "all"
        let dropId = UUID()
        let cmd = OrbitRemoteCommand(
            sourceDeviceKey: localDeviceKey,
            sourceDeviceName: localDisplayName,
            targetDeviceKey: target,
            action: .prismBeam,
            payload: [
                "url": url,
                "title": title ?? url,
                "drop_id": dropId.uuidString.lowercased()
            ],
            ttlMs: 30_000
        )

        let destLabel = destinationLabel(for: target)
        let shortTitle = Self.truncatedLabel(title ?? url)
        let onlineRemotes = onlineRemoteCount(for: targetDeviceKey)
        reportLocalNotice(
            onlineRemotes > 0
                ? "Beamed \"\(shortTitle)\" → \(destLabel)"
                : "Saved \"\(shortTitle)\" to 24h Inbox · \(destLabel) offline (delivers on wake)"
        )
        localDropPushGuardUntil = Date().addingTimeInterval(2.5)

        if !isConnected {
            await start()
        }
        async let broadcastTask: Void = sendBroadcastCommand(cmd)
        async let persistTask: Void = insertDurableDrop(
            id: dropId,
            targetDeviceKey: targetDeviceKey,
            dropType: .prismBeam,
            title: title,
            url: url,
            contentText: nil
        )
        _ = await (broadcastTask, persistTask)
    }

    public func sendDrop(
        text: String?,
        url: String? = nil,
        title: String? = nil,
        type: OrbitDropType = .clipboardText,
        targetDeviceKey: String? = nil
    ) async {
        let target = targetDeviceKey ?? "all"
        let dropId = UUID()
        let dropIdStr = dropId.uuidString.lowercased()
        let normalizedTitle: String? = {
            guard let t = title?.trimmingCharacters(in: .whitespacesAndNewlines), !t.isEmpty else { return nil }
            let generic: Set<String> = ["Quick Drop", "Shared Link", "Watch Link", "Watch Drop", "Clipboard Drop", "Clipboard"]
            return generic.contains(t) ? nil : t
        }()
        var payload: [String: String] = [
            "drop_type": type.rawValue,
            "drop_id": dropIdStr
        ]
        if let text, !text.isEmpty { payload["text"] = text }
        if let url, !url.isEmpty { payload["url"] = url }
        if let normalizedTitle { payload["title"] = normalizedTitle }

        let cmd = OrbitRemoteCommand(
            sourceDeviceKey: localDeviceKey,
            sourceDeviceName: localDisplayName,
            targetDeviceKey: target,
            action: .orbitDrop,
            payload: payload,
            ttlMs: 30_000
        )

        let previewItem = OrbitDropItem(
            id: dropId,
            userId: activeUserId ?? "",
            sourceDeviceKey: localDeviceKey,
            sourceDeviceName: localDisplayName,
            targetDeviceKey: targetDeviceKey,
            dropType: type,
            title: normalizedTitle,
            url: url,
            contentText: text
        )

        let destLabel = destinationLabel(for: target)
        let onlineRemotes = onlineRemoteCount(for: targetDeviceKey)
        reportLocalNotice(
            onlineRemotes > 0
                ? "Dropped \(type.displayLabel) → \(destLabel)"
                : "Sent \(type.displayLabel) → \(destLabel) (Push + 24h Inbox)"
        )
        localDropPushGuardUntil = Date().addingTimeInterval(2.5)

        if !isConnected {
            await start()
        }
        var pushExtra: [String: String] = [
            "drop_id": dropIdStr,
            "drop_type": type.rawValue
        ]
        if let text, !text.isEmpty { pushExtra["text"] = String(text.prefix(400)) }
        if let url, !url.isEmpty { pushExtra["url"] = url }
        if let normalizedTitle { pushExtra["title"] = normalizedTitle }

        async let broadcastTask: Void = sendBroadcastCommand(cmd)
        async let persistTask: Void = insertDurableDrop(
            id: dropId,
            targetDeviceKey: targetDeviceKey,
            dropType: type,
            title: normalizedTitle,
            url: url,
            contentText: text
        )
        async let pushTask: Int = invokeRemoteDispatch(
            action: "wake_drop",
            targetDeviceKey: target,
            title: previewItem.notificationTitle,
            body: previewItem.notificationBody,
            cmdId: dropIdStr,
            extra: pushExtra
        )
        _ = await (broadcastTask, persistTask, pushTask)
    }

    public func sendFileDrop(fileURL: URL, targetDeviceKey: String? = nil) async {
        let maxLanBytes: Int64 = 250 * 1024 * 1024
        let maxCloudBytes: Int64 = 25 * 1024 * 1024

        if let targetKey = targetDeviceKey,
           let dev = devices.first(where: { $0.deviceKey == targetKey }),
           dev.platform == .watchos || dev.platform == .wearos {
            reportLocalNotice("Watches only support Quick Note & URL drops", isError: true)
            return
        }

        let accessing = fileURL.startAccessingSecurityScopedResource()
        defer {
            if accessing { fileURL.stopAccessingSecurityScopedResource() }
        }

        let fileName = fileURL.lastPathComponent
        let mimeType = Self.mimeType(forExtension: fileURL.pathExtension)
        let asciiBlobName = Self.asciiStorageFileName(for: fileName)
        let dropId = UUID()
        let dropIdStr = dropId.uuidString.lowercased()

        // Stage a local readable copy while security scope is active so async uploads & LAN reads never hit EPERM.
        let stageDir = FileManager.default.temporaryDirectory
            .appendingPathComponent("OrbitHosted", isDirectory: true)
            .appendingPathComponent(dropIdStr, isDirectory: true)
        let stagedURL = stageDir.appendingPathComponent(asciiBlobName)
        do {
            try FileManager.default.createDirectory(at: stageDir, withIntermediateDirectories: true)
            if FileManager.default.fileExists(atPath: stagedURL.path) {
                try? FileManager.default.removeItem(at: stagedURL)
            }
            try FileManager.default.copyItem(at: fileURL, to: stagedURL)
        } catch {
            try? FileManager.default.removeItem(at: stageDir)
            reportLocalNotice("Cannot read file: \(error.localizedDescription)", isError: true)
            return
        }

        let attrs = (try? FileManager.default.attributesOfItem(atPath: stagedURL.path)) ?? [:]
        let fileSize = (attrs[.size] as? NSNumber)?.int64Value ?? 0
        guard fileSize > 0 else {
            try? FileManager.default.removeItem(at: stageDir)
            reportLocalNotice("Cannot send empty file", isError: true)
            return
        }

        let target = targetDeviceKey ?? "all"
        let useLan: Bool = if let targetKey = targetDeviceKey {
            await lanFastLane.probePeer(targetKey)
        } else {
            false
        }

        if useLan && fileSize > maxLanBytes {
            try? FileManager.default.removeItem(at: stageDir)
            reportLocalNotice("File exceeds 250 MB LAN limit", isError: true)
            return
        }
        if !useLan && fileSize > maxCloudBytes {
            try? FileManager.default.removeItem(at: stageDir)
            reportLocalNotice("File exceeds 25 MB Cloud limit (enable LAN for up to 250 MB)", isError: true)
            return
        }

        let formattedSize = Self.formatByteCount(fileSize)

        var transport = "cloud"
        var storagePath: String? = nil
        var lanToken: String? = nil

        if useLan {
            transport = "lan"
            let tok = UUID().uuidString.replacingOccurrences(of: "-", with: "").lowercased()
            lanToken = tok
            localHostedFileTokensByDropId[dropId] = tok
            lanFastLane.registerHostedFile(token: tok, url: stagedURL, fileName: fileName, fileSize: fileSize)
        } else {
            defer { try? FileManager.default.removeItem(at: stageDir) }
            guard let userId = await effectiveUserIdAsync() else {
                reportLocalNotice("Sign in required for Cloud File Drop", isError: true)
                return
            }
            let uidClean = userId.lowercased()
            let remotePath = "\(uidClean)/\(dropIdStr)/\(asciiBlobName)"
            uploadingFileProgress = 0.25
            defer { uploadingFileProgress = nil }
            guard let session = try? await SupabaseService.shared.client.auth.session else {
                reportLocalNotice("Session unavailable for upload", isError: true)
                return
            }
            let uploadURL = SupabaseService.shared.supabaseUrl
                .appendingPathComponent("storage")
                .appendingPathComponent("v1")
                .appendingPathComponent("object")
                .appendingPathComponent("orbit-drops")
                .appendingPathComponent(uidClean)
                .appendingPathComponent(dropIdStr)
                .appendingPathComponent(asciiBlobName)

            var req = URLRequest(url: uploadURL)
            req.httpMethod = "POST"
            req.timeoutInterval = 180
            req.setValue("Bearer \(session.accessToken)", forHTTPHeaderField: "Authorization")
            req.setValue(SupabaseService.shared.supabaseAnonKey, forHTTPHeaderField: "apikey")
            req.setValue("true", forHTTPHeaderField: "x-upsert")
            req.setValue(mimeType, forHTTPHeaderField: "Content-Type")

            do {
                let (respData, response) = try await URLSession.shared.upload(for: req, fromFile: stagedURL)
                guard let http = response as? HTTPURLResponse, (200...299).contains(http.statusCode) else {
                    let code = (response as? HTTPURLResponse)?.statusCode ?? 0
                    let detail = String(data: respData, encoding: .utf8)?.prefix(80) ?? ""
                    reportLocalNotice("Upload failed (HTTP \(code)) \(detail)", isError: true)
                    return
                }
                storagePath = remotePath
                uploadingFileProgress = 1.0
            } catch {
                reportLocalNotice("Upload failed: \(error.localizedDescription)", isError: true)
                return
            }
        }

        var payload: [String: String] = [
            "drop_type": OrbitDropType.file.rawValue,
            "drop_id": dropIdStr,
            "file_name": fileName,
            "file_size": "\(fileSize)",
            "mime_type": mimeType,
            "transport": transport
        ]
        if let storagePath { payload["storage_path"] = storagePath }
        if let lanToken { payload["lan_token"] = lanToken }

        let cmd = OrbitRemoteCommand(
            sourceDeviceKey: localDeviceKey,
            sourceDeviceName: localDisplayName,
            targetDeviceKey: target,
            action: .orbitDrop,
            payload: payload,
            ttlMs: 45_000
        )

        let previewBody = "\(fileName) · \(formattedSize)\(transport == "lan" ? " (LAN)" : "")"
        let pushExtra: [String: String] = [
            "drop_id": dropIdStr,
            "drop_type": OrbitDropType.file.rawValue,
            "file_name": fileName,
            "file_size": "\(fileSize)",
            "transport": transport,
            "exclude_watches": "true"
        ]

        localDropPushGuardUntil = Date().addingTimeInterval(2.5)
        if !isConnected { await start() }

        async let broadcastTask: Void = sendBroadcastCommand(cmd)
        async let persistTask: Void = insertDurableDrop(
            id: dropId,
            targetDeviceKey: targetDeviceKey,
            dropType: .file,
            title: fileName,
            url: nil,
            contentText: nil,
            fileName: fileName,
            fileSize: fileSize,
            mimeType: mimeType,
            storagePath: storagePath,
            lanToken: lanToken,
            transport: transport
        )
        async let pushTask: Int = invokeRemoteDispatch(
            action: "wake_drop",
            targetDeviceKey: target,
            title: "File · \(localDisplayName)",
            body: previewBody,
            cmdId: dropIdStr,
            extra: pushExtra
        )
        _ = await (broadcastTask, persistTask, pushTask)
        reportLocalNotice("Sent \(fileName) → \(destinationLabel(for: target)) (\(transport.uppercased()))")
    }

    public func downloadFileDrop(_ drop: OrbitDropItem) async throws -> URL {
        downloadingDropIds.insert(drop.id)
        defer { downloadingDropIds.remove(drop.id) }

        let safeName = (drop.fileName ?? drop.title ?? "OrbitDrop.bin")
            .replacingOccurrences(of: "/", with: "_")
        let dir = FileManager.default.temporaryDirectory
            .appendingPathComponent("OrbitDrops", isDirectory: true)
            .appendingPathComponent(drop.id.uuidString.lowercased(), isDirectory: true)
        try FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)
        let destURL = dir.appendingPathComponent(safeName)

        if FileManager.default.fileExists(atPath: destURL.path) {
            return destURL
        }

        if let lanToken = drop.lanToken, !lanToken.isEmpty, lanFastLane.hasPeer(drop.sourceDeviceKey) {
            let ok = await lanFastLane.downloadFile(
                lanToken: lanToken,
                fromDeviceKey: drop.sourceDeviceKey,
                destinationURL: destURL
            )
            if ok && FileManager.default.fileExists(atPath: destURL.path) {
                return destURL
            }
        }

        guard let storagePath = drop.storagePath, !storagePath.isEmpty else {
            throw NSError(
                domain: "OrbitConstellation",
                code: 404,
                userInfo: [NSLocalizedDescriptionKey: drop.transport == "lan" ? "Sender offline on LAN for direct transfer" : "File unavailable"]
            )
        }
        guard let session = try? await SupabaseService.shared.client.auth.session else {
            throw NSError(domain: "OrbitConstellation", code: 401, userInfo: [NSLocalizedDescriptionKey: "Auth session missing"])
        }

        var downloadURL = SupabaseService.shared.supabaseUrl
            .appendingPathComponent("storage")
            .appendingPathComponent("v1")
            .appendingPathComponent("object")
            .appendingPathComponent("authenticated")
            .appendingPathComponent("orbit-drops")
        for seg in storagePath.split(separator: "/") {
            downloadURL = downloadURL.appendingPathComponent(String(seg))
        }

        var req = URLRequest(url: downloadURL)
        req.timeoutInterval = 180
        req.setValue("Bearer \(session.accessToken)", forHTTPHeaderField: "Authorization")
        req.setValue(SupabaseService.shared.supabaseAnonKey, forHTTPHeaderField: "apikey")

        let (tempDownloadedURL, response) = try await URLSession.shared.download(for: req)
        guard let http = response as? HTTPURLResponse, (200...299).contains(http.statusCode) else {
            throw NSError(domain: "OrbitConstellation", code: 500, userInfo: [NSLocalizedDescriptionKey: "Cloud download failed"])
        }
        if FileManager.default.fileExists(atPath: destURL.path) {
            try? FileManager.default.removeItem(at: destURL)
        }
        try FileManager.default.moveItem(at: tempDownloadedURL, to: destURL)
        return destURL
    }

    public func sendScreenDirector(module: String, targetDeviceKey: String) async {
        let cmdId = UUID().uuidString.lowercased()
        let cmd = OrbitRemoteCommand(
            cmdId: cmdId,
            sourceDeviceKey: localDeviceKey,
            sourceDeviceName: localDisplayName,
            targetDeviceKey: targetDeviceKey,
            action: .screenDirector,
            payload: ["module": module],
            ttlMs: 15_000
        )
        reportLocalNotice("Directed \(targetName(for: targetDeviceKey)) → \(module.capitalized)")
        if !isConnected {
            await start()
        }
        let targetDev = devices.first(where: { $0.deviceKey == targetDeviceKey })
        let isWatchTarget = targetDev?.platform == .watchos || targetDev?.platform == .wearos
        if isWatchTarget {
            async let broadcastTask: Void = sendBroadcastCommand(cmd)
            async let pushTask: Int = invokeRemoteDispatch(
                action: "screen_director",
                targetDeviceKey: targetDeviceKey,
                title: "Open \(module.capitalized)",
                body: "\(localDisplayName) → \(module.capitalized)",
                cmdId: cmdId,
                extra: ["module": module]
            )
            _ = await (broadcastTask, pushTask)
        } else {
            await sendBroadcastCommand(cmd)
        }
    }

    public func sendFindPing(targetDeviceKey: String) async {
        let cmdId = UUID().uuidString.lowercased()
        let targetLabel = targetDeviceKey == "all" ? "All Devices" : targetName(for: targetDeviceKey)
        reportLocalNotice("Ringing \(targetLabel)...")

        let cmd = OrbitRemoteCommand(
            cmdId: cmdId,
            sourceDeviceKey: localDeviceKey,
            sourceDeviceName: localDisplayName,
            targetDeviceKey: targetDeviceKey,
            action: .findPing,
            payload: ["title": "Find My Device"],
            ttlMs: 30_000
        )

        if !isConnected {
            await start()
        }
        async let broadcastTask: Void = sendBroadcastCommand(cmd)
        async let pushTask: Int = invokeRemoteDispatch(
            action: "find_ping",
            targetDeviceKey: targetDeviceKey,
            title: "Find My Device",
            body: "\(localDisplayName) is ringing this device",
            cmdId: cmdId
        )
        _ = await broadcastTask
        let pushCount = await pushTask
        if pushCount > 0 {
            reportLocalNotice("Ring sent → \(targetLabel) (Push + Live)")
        }
    }

    public func handleIncomingFindPing(sourceDeviceKey: String, sourceDeviceName: String, cmdId: String) {
        guard sourceDeviceKey != localDeviceKey else { return }
        let alert = OrbitFindRingAlert(
            id: cmdId,
            sourceDeviceKey: sourceDeviceKey,
            sourceDeviceName: sourceDeviceName,
            startedAt: Date()
        )
        activeFindRingAlert = alert
        NotificationCenter.default.post(name: .orbitConstellationFindPingReceived, object: alert)
        reportLocalNotice("\(sourceDeviceName) is ringing this device")
    }

    public func stopFindRing() {
        guard activeFindRingAlert != nil else { return }
        activeFindRingAlert = nil
        NotificationCenter.default.post(name: .orbitConstellationFindRingStopped, object: nil)
    }

    public func sendVolume(level: Int? = nil, delta: Int? = nil, muted: String? = nil, targetDeviceKey: String) async {
        var payload: [String: String] = [:]
        if let level { payload["level"] = "\(max(0, min(100, level)))" }
        if let delta { payload["delta"] = "\(delta)" }
        if let muted, !muted.isEmpty { payload["muted"] = muted }

        let cmd = OrbitRemoteCommand(
            sourceDeviceKey: localDeviceKey,
            sourceDeviceName: localDisplayName,
            targetDeviceKey: targetDeviceKey,
            action: .volumeSet,
            payload: payload,
            ttlMs: 10_000
        )
        let label = muted != nil ? "Mute toggle" : (delta != nil ? "Vol \(delta! >= 0 ? "+" : "")\(delta!)%" : "Vol \(level ?? 0)%")
        reportLocalNotice("\(label) → \(targetName(for: targetDeviceKey))")
        if !isConnected { await start() }
        await sendBroadcastCommand(cmd)
    }

    public func sendMedia(op: String, targetDeviceKey: String) async {
        let cmd = OrbitRemoteCommand(
            sourceDeviceKey: localDeviceKey,
            sourceDeviceName: localDisplayName,
            targetDeviceKey: targetDeviceKey,
            action: .mediaToggle,
            payload: ["op": op],
            ttlMs: 10_000
        )
        reportLocalNotice("Media \(op) → \(targetName(for: targetDeviceKey))")
        if !isConnected { await start() }
        await sendBroadcastCommand(cmd)
    }

    public func sendSlide(direction: String, targetDeviceKey: String) async {
        let cmd = OrbitRemoteCommand(
            sourceDeviceKey: localDeviceKey,
            sourceDeviceName: localDisplayName,
            targetDeviceKey: targetDeviceKey,
            action: .slideStep,
            payload: ["direction": direction],
            ttlMs: 10_000
        )
        reportLocalNotice("Slide \(direction) → \(targetName(for: targetDeviceKey))")
        if !isConnected { await start() }
        await sendBroadcastCommand(cmd)
    }

    public func sendLockDevice(targetDeviceKey: String) async {
        let cmd = OrbitRemoteCommand(
            sourceDeviceKey: localDeviceKey,
            sourceDeviceName: localDisplayName,
            targetDeviceKey: targetDeviceKey,
            action: .lockDevice,
            payload: [:],
            ttlMs: 10_000
        )
        reportLocalNotice("Locking \(targetName(for: targetDeviceKey))...")
        if !isConnected { await start() }
        await sendBroadcastCommand(cmd)
    }

    public func sendShortcut(name: String, targetDeviceKey: String) async {
        let trimmed = name.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmed.isEmpty else { return }
        let cmd = OrbitRemoteCommand(
            sourceDeviceKey: localDeviceKey,
            sourceDeviceName: localDisplayName,
            targetDeviceKey: targetDeviceKey,
            action: .shortcutRun,
            payload: ["name": trimmed],
            ttlMs: 15_000
        )
        reportLocalNotice("Shortcut \"\(trimmed)\" → \(targetName(for: targetDeviceKey))")
        if !isConnected { await start() }
        await sendBroadcastCommand(cmd)
    }

    public func sendSyncedBreathing(
        active: Bool,
        durationSec: Int = 60,
        label: String = "Orbit Focus Breath",
        targetDeviceKey: String = "all"
    ) async {
        let cmdId = UUID().uuidString.lowercased()
        let session: OrbitSyncedBreathingSession? = active
            ? OrbitSyncedBreathingSession(
                id: cmdId,
                sourceDeviceName: localDisplayName,
                label: label,
                durationSec: durationSec
            )
            : nil
        activeBreathingSession = session
        onSyncedBreathingCommand?(session)

        let cmd = OrbitRemoteCommand(
            cmdId: cmdId,
            sourceDeviceKey: localDeviceKey,
            sourceDeviceName: localDisplayName,
            targetDeviceKey: targetDeviceKey,
            action: .syncedBreathing,
            payload: [
                "active": active ? "true" : "false",
                "duration_sec": "\(durationSec)",
                "label": label
            ],
            ttlMs: 15_000
        )
        reportLocalNotice(active ? "Started Focus Breath (\(durationSec)s)" : "Stopped Focus Breath")
        if !isConnected { await start() }
        await sendBroadcastCommand(cmd)
    }

    public func setLanFastLaneEnabled(_ enabled: Bool) async {
        autoLanReleaseTask?.cancel()
        autoLanReleaseTask = nil
        lanAutoEnabledForCameraShare = false
        lanFastLaneEnabled = enabled
        GroupDefaults.shared.userDefaults.set(enabled, forKey: lanFastLaneDefaultsKey)
        if enabled {
            if let userId = await effectiveUserIdAsync() {
                lanFastLane.start(userId: userId, localDeviceKey: localDeviceKey, platform: localPlatform.rawValue)
                reportLocalNotice("LAN Fast Lane enabled")
            }
        } else {
            lanFastLane.stop()
            reportLocalNotice("LAN Fast Lane off")
        }
    }

    // MARK: - Live Camera Share / Multi-Cam Director

    private func ensureRealtimeConnectedForCameraShare() async {
        for _ in 0..<30 {
            if !isStarting { break }
            try? await Task.sleep(nanoseconds: 100_000_000)
        }
        if !isConnected {
            await start()
        }
    }

    private func ensureLanFastLaneForCameraShare() async {
        autoLanReleaseTask?.cancel()
        autoLanReleaseTask = nil
        if lanFastLane.isEnabled {
            lanFastLaneEnabled = true
            return
        }
        let resolvedUserId: String?
        if let activeUserId {
            resolvedUserId = activeUserId
        } else {
            resolvedUserId = await effectiveUserIdAsync()
        }
        guard let userId = resolvedUserId else { return }
        lanAutoEnabledForCameraShare = true
        lanFastLaneEnabled = true
        lanFastLane.start(userId: userId, localDeviceKey: localDeviceKey, platform: localPlatform.rawValue)
    }

    private func releaseLanFastLaneIfAutoEnabled() {
        autoLanReleaseTask?.cancel()
        guard lanAutoEnabledForCameraShare,
              activeOutgoingCameraSessionId == nil,
              activeIncomingCameras.isEmpty else {
            autoLanReleaseTask = nil
            return
        }
        // Keep Auto-LAN warm for 45s so back-to-back Camera Share sessions reconnect immediately without mDNS cold start.
        autoLanReleaseTask = Task { @MainActor [weak self] in
            try? await Task.sleep(nanoseconds: 45_000_000_000)
            guard let self, !Task.isCancelled else { return }
            self.autoLanReleaseTask = nil
            guard self.lanAutoEnabledForCameraShare,
                  self.activeOutgoingCameraSessionId == nil,
                  self.activeIncomingCameras.isEmpty else {
                return
            }
            self.lanAutoEnabledForCameraShare = false
            self.lanFastLane.stop()
            self.lanFastLaneEnabled = GroupDefaults.shared.userDefaults.bool(forKey: self.lanFastLaneDefaultsKey)
        }
    }

    private func cleanupAllCameraShareStateOnStop() {
        autoLanReleaseTask?.cancel()
        autoLanReleaseTask = nil
        incomingCameraFpsTimer?.cancel()
        incomingCameraFpsTimer = nil
        for (_, task) in incomingCameraTasks { task.cancel() }
        incomingCameraTasks.removeAll()
        for (_, cid) in incomingCameraClientIds { lanFastLane.unsubscribeCameraStream(id: cid) }
        incomingCameraClientIds.removeAll()
        cameraFrameCounters.resetAll()
        if let tok = outgoingCameraToken {
            lanFastLane.unregisterCameraStream(token: tok)
        }
        outgoingCameraToken = nil
        activeOutgoingCameraSessionId = nil
        outgoingCameraTargetKey = nil
        outgoingCameraViewers.removeAll()
        activeIncomingCameras.removeAll()
        pendingCameraInvite = nil
        isMultiCamDirectorPresented = false
        if lanAutoEnabledForCameraShare {
            lanAutoEnabledForCameraShare = false
            lanFastLaneEnabled = GroupDefaults.shared.userDefaults.bool(forKey: lanFastLaneDefaultsKey)
        }
    }

    private var maxIncomingCameraSlots: Int {
        switch localPlatform {
        case .macos, .windows, .linux: return 3
        case .ios, .android: return localFormFactor == .foldable ? 2 : 1
        case .watchos, .wearos: return 0
        }
    }

    @discardableResult
    public func startCameraShare(
        targetDeviceKey: String,
        facing: String = "back",
        availableZooms: [Double] = [1.0, 2.0]
    ) async -> (sessionId: String, cameraToken: String)? {
        guard localPlatform == .ios || localPlatform == .android else { return nil }
        await ensureRealtimeConnectedForCameraShare()
        await ensureLanFastLaneForCameraShare()
        if let oldTok = outgoingCameraToken {
            lanFastLane.unregisterCameraStream(token: oldTok)
        }
        let sessionId = UUID().uuidString.lowercased()
        let cameraToken = UUID().uuidString.replacingOccurrences(of: "-", with: "").lowercased()
        let zoomStr = (availableZooms.isEmpty ? [1.0] : availableZooms)
            .map { String(format: "%.2f", $0) }
            .joined(separator: ",")
        outgoingCameraToken = cameraToken
        activeOutgoingCameraSessionId = sessionId
        outgoingCameraTargetKey = targetDeviceKey
        outgoingCameraViewers = []
        latestCameraSenderEvent = nil
        lastAckToast = nil
        lanFastLane.registerCameraStream(token: cameraToken)

        let targetLabel = targetDeviceKey == "all" ? "Fleet" : targetName(for: targetDeviceKey)
        let cmdId = UUID().uuidString.lowercased()
        let cmd = OrbitRemoteCommand(
            cmdId: cmdId,
            sourceDeviceKey: localDeviceKey,
            sourceDeviceName: localDisplayName,
            targetDeviceKey: targetDeviceKey,
            action: .cameraShare,
            payload: [
                "op": "invite",
                "session_id": sessionId,
                "camera_token": cameraToken,
                "facing": facing,
                "zoom_options": zoomStr,
                "platform": localPlatform.rawValue
            ],
            ttlMs: 45_000
        )
        reportLocalNotice("Camera Share invite → \(targetLabel)")
        await sendSignalingCommand(cmd)
        let senderName = localDisplayName
        let senderPlat = localPlatform.rawValue
        Task { [weak self] in
            guard let self else { return }
            _ = await self.invokeRemoteDispatch(
                action: "camera_share",
                targetDeviceKey: targetDeviceKey,
                title: "Camera Share · \(senderName)",
                body: "\(senderName) wants to share camera",
                cmdId: cmdId,
                extra: [
                    "session_id": sessionId,
                    "camera_token": cameraToken,
                    "facing": facing,
                    "zoom_options": zoomStr,
                    "platform": senderPlat,
                    "exclude_watches": "true"
                ]
            )
        }
        return (sessionId, cameraToken)
    }

    public func stopOutgoingCameraShare(notifyPeers: Bool = true) async {
        guard let sessionId = activeOutgoingCameraSessionId else {
            releaseLanFastLaneIfAutoEnabled()
            return
        }
        let targetKey = outgoingCameraTargetKey ?? "all"
        let viewers = outgoingCameraViewers
        if let tok = outgoingCameraToken {
            lanFastLane.unregisterCameraStream(token: tok)
        }
        outgoingCameraToken = nil
        activeOutgoingCameraSessionId = nil
        outgoingCameraTargetKey = nil
        outgoingCameraViewers.removeAll()

        if notifyPeers {
            let recipients: [String] = viewers.isEmpty ? [targetKey] : Array(viewers)
            for dest in recipients {
                let cmd = OrbitRemoteCommand(
                    sourceDeviceKey: localDeviceKey,
                    sourceDeviceName: localDisplayName,
                    targetDeviceKey: dest,
                    action: .cameraShare,
                    payload: ["op": "stop", "session_id": sessionId],
                    ttlMs: 15_000
                )
                await sendSignalingCommand(cmd)
            }
        }
        releaseLanFastLaneIfAutoEnabled()
        reportLocalNotice("Camera Share stopped")
    }

    public func pushOutgoingCameraFrame(jpegData: Data) {
        guard let tok = outgoingCameraToken else { return }
        lanFastLane.pushCameraFrame(token: tok, jpegData: jpegData)
    }

    public func acceptCameraShare(_ invite: OrbitCameraShareInvite) async {
        guard maxIncomingCameraSlots > 0 else { return }
        if pendingCameraInvite?.sessionId == invite.sessionId {
            pendingCameraInvite = nil
        }
        NotificationCenter.default.post(name: .orbitConstellationCameraInviteCleared, object: invite.sessionId)
        await ensureRealtimeConnectedForCameraShare()
        await ensureLanFastLaneForCameraShare()

        // Replace existing session from same device or enforce platform slot cap
        if let existingSameDevice = activeIncomingCameras.first(where: { $0.deviceKey == invite.sourceDeviceKey }) {
            removeIncomingCameraLocalState(sessionId: existingSameDevice.sessionId)
        }
        while activeIncomingCameras.count >= maxIncomingCameraSlots, let oldest = activeIncomingCameras.first {
            await disconnectIncomingCamera(sessionId: oldest.sessionId)
        }

        let session = OrbitCameraStreamSession(
            sessionId: invite.sessionId,
            cameraToken: invite.cameraToken,
            deviceKey: invite.sourceDeviceKey,
            deviceName: invite.sourceDeviceName,
            platform: invite.sourcePlatform,
            facing: invite.facing,
            availableZooms: invite.availableZooms,
            statusText: "Discovering LAN peer..."
        )
        activeIncomingCameras.append(session)
        isMultiCamDirectorPresented = true
        ensureIncomingCameraFpsTimer()

        let acceptCmd = OrbitRemoteCommand(
            sourceDeviceKey: localDeviceKey,
            sourceDeviceName: localDisplayName,
            targetDeviceKey: invite.sourceDeviceKey,
            action: .cameraShare,
            payload: [
                "op": "accept",
                "session_id": invite.sessionId,
                "camera_token": invite.cameraToken
            ],
            ttlMs: 20_000
        )
        await sendSignalingCommand(acceptCmd)
        startIncomingCameraConnectionLoop(session: session)
    }

    public func declineCameraShare(_ invite: OrbitCameraShareInvite) async {
        if pendingCameraInvite?.sessionId == invite.sessionId {
            pendingCameraInvite = nil
        }
        NotificationCenter.default.post(name: .orbitConstellationCameraInviteCleared, object: invite.sessionId)
        let cmd = OrbitRemoteCommand(
            sourceDeviceKey: localDeviceKey,
            sourceDeviceName: localDisplayName,
            targetDeviceKey: invite.sourceDeviceKey,
            action: .cameraShare,
            payload: ["op": "decline", "session_id": invite.sessionId],
            ttlMs: 15_000
        )
        await ensureRealtimeConnectedForCameraShare()
        await sendSignalingCommand(cmd)
    }

    public func disconnectIncomingCamera(sessionId: String) async {
        let targetKey = activeIncomingCameras.first(where: { $0.sessionId == sessionId })?.deviceKey
        removeIncomingCameraLocalState(sessionId: sessionId)
        if activeIncomingCameras.isEmpty {
            isMultiCamDirectorPresented = false
        }
        if let targetKey {
            let cmd = OrbitRemoteCommand(
                sourceDeviceKey: localDeviceKey,
                sourceDeviceName: localDisplayName,
                targetDeviceKey: targetKey,
                action: .cameraShare,
                payload: ["op": "stop", "session_id": sessionId],
                ttlMs: 15_000
            )
            await sendSignalingCommand(cmd)
        }
        releaseLanFastLaneIfAutoEnabled()
    }

    public func stopAllIncomingCameras() async {
        let sessions = activeIncomingCameras
        for s in sessions {
            removeIncomingCameraLocalState(sessionId: s.sessionId)
        }
        isMultiCamDirectorPresented = false
        for s in sessions {
            let cmd = OrbitRemoteCommand(
                sourceDeviceKey: localDeviceKey,
                sourceDeviceName: localDisplayName,
                targetDeviceKey: s.deviceKey,
                action: .cameraShare,
                payload: ["op": "stop", "session_id": s.sessionId],
                ttlMs: 15_000
            )
            await sendSignalingCommand(cmd)
        }
        releaseLanFastLaneIfAutoEnabled()
    }

    public func retryIncomingCamera(sessionId: String) {
        guard let idx = activeIncomingCameras.firstIndex(where: { $0.sessionId == sessionId }) else { return }
        activeIncomingCameras[idx].isConnected = false
        activeIncomingCameras[idx].fps = 0
        activeIncomingCameras[idx].statusText = "Reconnecting LAN..."
        let session = activeIncomingCameras[idx]
        Task { @MainActor [weak self] in
            guard let self else { return }
            await self.ensureLanFastLaneForCameraShare()
            self.startIncomingCameraConnectionLoop(session: session)
        }
    }

    public func sendCameraControl(
        sessionId: String,
        targetDeviceKey: String,
        cmd controlCmd: String,
        value: String? = nil,
        syncTsMs: Int64? = nil
    ) async {
        var payload: [String: String] = [
            "op": "control",
            "session_id": sessionId,
            "cmd": controlCmd
        ]
        if let value { payload["value"] = value }
        if let syncTsMs { payload["sync_ts_ms"] = "\(syncTsMs)" }
        let remote = OrbitRemoteCommand(
            sourceDeviceKey: localDeviceKey,
            sourceDeviceName: localDisplayName,
            targetDeviceKey: targetDeviceKey,
            action: .cameraShare,
            payload: payload,
            ttlMs: 15_000
        )
        await sendSignalingCommand(remote)
    }

    public func sendRecordAllCameras(start: Bool) async {
        let sessions = activeIncomingCameras
        guard !sessions.isEmpty else { return }
        let syncTs = Int64(Date().timeIntervalSince1970 * 1000) + 250
        let cmdName = start ? "rec_start" : "rec_stop"
        await withTaskGroup(of: Void.self) { group in
            for s in sessions {
                group.addTask {
                    await self.sendCameraControl(
                        sessionId: s.sessionId,
                        targetDeviceKey: s.deviceKey,
                        cmd: cmdName,
                        syncTsMs: syncTs
                    )
                }
            }
        }
    }

    public func publishCameraStatus(
        sessionId: String,
        targetDeviceKey: String,
        facing: String,
        zoom: Double,
        torchOn: Bool,
        isRecording: Bool,
        recStartedAtMs: Int64?,
        availableZooms: [Double]? = nil
    ) async {
        var payload: [String: String] = [
            "op": "status",
            "session_id": sessionId,
            "facing": facing,
            "zoom": String(format: "%.2f", zoom),
            "torch_on": torchOn ? "true" : "false",
            "is_recording": isRecording ? "true" : "false"
        ]
        if let recStartedAtMs { payload["rec_started_at_ms"] = "\(recStartedAtMs)" }
        if let availableZooms, !availableZooms.isEmpty {
            payload["zoom_options"] = availableZooms.map { String(format: "%.2f", $0) }.joined(separator: ",")
        }
        let cmd = OrbitRemoteCommand(
            sourceDeviceKey: localDeviceKey,
            sourceDeviceName: localDisplayName,
            targetDeviceKey: targetDeviceKey,
            action: .cameraShare,
            payload: payload,
            ttlMs: 15_000
        )
        await sendSignalingCommand(cmd)
    }

    public func handleIncomingPushCameraInvite(
        sessionId: String,
        cameraToken: String,
        sourceDeviceKey: String,
        sourceDeviceName: String,
        facing: String,
        platformRaw: String? = nil,
        zoomOptionsRaw: String? = nil,
        fromPush: Bool = false
    ) {
        guard maxIncomingCameraSlots > 0 else { return }
        guard sourceDeviceKey != localDeviceKey, !sessionId.isEmpty, !cameraToken.isEmpty else { return }
        guard !processedCmdSet.contains("cam_inv_\(sessionId)") else { return }
        recordProcessedCmdId("cam_inv_\(sessionId)")
        let platform = platformRaw.flatMap(OrbitDevicePlatform.init(rawValue:))
            ?? devices.first(where: { $0.deviceKey == sourceDeviceKey })?.platform
            ?? .ios
        lastAckToast = nil
        let invite = OrbitCameraShareInvite(
            sessionId: sessionId,
            cameraToken: cameraToken,
            sourceDeviceKey: sourceDeviceKey,
            sourceDeviceName: sourceDeviceName,
            sourcePlatform: platform,
            facing: facing,
            availableZooms: OrbitConstellationEngine.parseZoomOptions(zoomOptionsRaw)
        )
        pendingCameraInvite = invite
        if !fromPush {
            NotificationCenter.default.post(name: .orbitConstellationCameraInviteReceived, object: invite)
        }
        // Pre-warm Auto-LAN immediately upon invite so mDNS resolves before/during user tap on Accept.
        Task { @MainActor [weak self] in
            guard let self else { return }
            await self.ensureLanFastLaneForCameraShare()
            self.releaseLanFastLaneIfAutoEnabled()
        }
        reportLocalNotice("\(sourceDeviceName) wants to share camera")
    }

    private func removeIncomingCameraLocalState(sessionId: String) {
        incomingCameraTasks.removeValue(forKey: sessionId)?.cancel()
        if let cid = incomingCameraClientIds.removeValue(forKey: sessionId) {
            lanFastLane.unsubscribeCameraStream(id: cid)
        }
        cameraFrameCounters.remove(sessionId)
        activeIncomingCameras.removeAll(where: { $0.sessionId == sessionId })
        onCameraSessionRemoved?(sessionId)
        if activeIncomingCameras.isEmpty {
            incomingCameraFpsTimer?.cancel()
            incomingCameraFpsTimer = nil
        }
    }

    private func ensureIncomingCameraFpsTimer() {
        guard incomingCameraFpsTimer == nil else { return }
        incomingCameraFpsTimer = Task { @MainActor [weak self] in
            while !Task.isCancelled {
                try? await Task.sleep(nanoseconds: 1_000_000_000)
                guard let self, !Task.isCancelled else { return }
                let counts = self.cameraFrameCounters.drainAll()
                var changed = false
                for idx in self.activeIncomingCameras.indices {
                    let sid = self.activeIncomingCameras[idx].sessionId
                    let fps = counts[sid] ?? 0
                    if self.activeIncomingCameras[idx].fps != fps {
                        self.activeIncomingCameras[idx].fps = fps
                        changed = true
                    }
                }
                if !changed { continue }
            }
        }
    }

    private func startIncomingCameraConnectionLoop(session: OrbitCameraStreamSession, attempt: Int = 0) {
        let sid = session.sessionId
        incomingCameraTasks.removeValue(forKey: sid)?.cancel()
        if let oldCid = incomingCameraClientIds.removeValue(forKey: sid) {
            lanFastLane.unsubscribeCameraStream(id: oldCid)
        }
        let counters = cameraFrameCounters
        incomingCameraTasks[sid] = Task { @MainActor [weak self] in
            guard let self else { return }
            await self.ensureLanFastLaneForCameraShare()
            let deadline = Date().addingTimeInterval(15.0)
            var tick = 0
            while !Task.isCancelled && Date() < deadline {
                if self.lanFastLane.hasPeer(session.deviceKey) { break }
                tick += 1
                if tick == 13 || tick == 30 {
                    self.lanFastLane.refreshDiscovery()
                }
                try? await Task.sleep(nanoseconds: 300_000_000)
            }
            guard !Task.isCancelled else { return }
            guard let idx = self.activeIncomingCameras.firstIndex(where: { $0.sessionId == sid }) else { return }
            guard self.lanFastLane.hasPeer(session.deviceKey) else {
                self.activeIncomingCameras[idx].isConnected = false
                self.activeIncomingCameras[idx].statusText = "LAN peer not found (same Wi-Fi?)"
                return
            }
            self.activeIncomingCameras[idx].statusText = "Connecting LAN stream..."
            let sink = self.cameraFrameSink
            let connectStart = Date()
            let clientId = self.lanFastLane.subscribeCameraStream(
                cameraToken: session.cameraToken,
                fromDeviceKey: session.deviceKey,
                onFrame: { data in
                    counters.increment(sid)
                    sink.deliver(sid, data)
                },
                onStateChanged: { [weak self] connected in
                    Task { @MainActor [weak self] in
                        guard let self,
                              let sIdx = self.activeIncomingCameras.firstIndex(where: { $0.sessionId == sid }) else { return }
                        self.activeIncomingCameras[sIdx].isConnected = connected
                        if connected {
                            self.activeIncomingCameras[sIdx].statusText = "Live · LAN"
                        } else if attempt < 2, Date().timeIntervalSince(connectStart) < 3.0 {
                            self.activeIncomingCameras[sIdx].statusText = "Retrying stream..."
                            try? await Task.sleep(nanoseconds: 600_000_000)
                            guard !Task.isCancelled,
                                  let current = self.activeIncomingCameras.first(where: { $0.sessionId == sid }) else { return }
                            self.startIncomingCameraConnectionLoop(session: current, attempt: attempt + 1)
                        } else {
                            self.activeIncomingCameras[sIdx].statusText = "Stream disconnected"
                        }
                    }
                }
            )
            self.incomingCameraClientIds[sid] = clientId
        }
    }

    public func sendAiOffload(prompt: String, mode: String = "brief", targetDeviceKey: String) async {
        let cleanPrompt = OrbitConstellationEngine.sanitizeAiPrompt(prompt)
        guard !cleanPrompt.isEmpty else {
            reportLocalNotice("Enter a prompt for Windows 11 AI", isError: true)
            return
        }
        isAiOffloadPending = true
        let cmd = OrbitRemoteCommand(
            sourceDeviceKey: localDeviceKey,
            sourceDeviceName: localDisplayName,
            targetDeviceKey: targetDeviceKey,
            action: .aiOffloadRequest,
            payload: ["prompt": cleanPrompt, "mode": mode],
            ttlMs: 45_000
        )
        reportLocalNotice("Offloading to \(targetName(for: targetDeviceKey)) NPU...")
        if !isConnected { await start() }
        await sendBroadcastCommand(cmd)
    }

    public func sendCameraShutter(op: String = "snap", delaySec: Int = 0, targetDeviceKey: String) async {
        let clampedDelay = max(0, min(10, delaySec))
        let cmd = OrbitRemoteCommand(
            sourceDeviceKey: localDeviceKey,
            sourceDeviceName: localDisplayName,
            targetDeviceKey: targetDeviceKey,
            action: .cameraShutter,
            payload: ["op": op, "delay_sec": "\(clampedDelay)"],
            ttlMs: 15_000
        )
        reportLocalNotice("Shutter (\(op)) → \(targetName(for: targetDeviceKey))")
        if !isConnected { await start() }
        await sendBroadcastCommand(cmd)
    }

    public func sendTorchToggle(mode: String = "toggle", targetDeviceKey: String) async {
        let cmd = OrbitRemoteCommand(
            sourceDeviceKey: localDeviceKey,
            sourceDeviceName: localDisplayName,
            targetDeviceKey: targetDeviceKey,
            action: .torchToggle,
            payload: ["mode": mode],
            ttlMs: 10_000
        )
        reportLocalNotice("Torch → \(targetName(for: targetDeviceKey))")
        if !isConnected { await start() }
        await sendBroadcastCommand(cmd)
    }

    public func sendHapticNudge(label: String = "Ping", targetDeviceKey: String) async {
        let cmdId = UUID().uuidString.lowercased()
        let targetLabel = targetName(for: targetDeviceKey)
        let cmd = OrbitRemoteCommand(
            cmdId: cmdId,
            sourceDeviceKey: localDeviceKey,
            sourceDeviceName: localDisplayName,
            targetDeviceKey: targetDeviceKey,
            action: .hapticNudge,
            payload: ["label": label],
            ttlMs: 15_000
        )
        reportLocalNotice("Nudge → \(targetLabel)")
        if !isConnected { await start() }
        async let broadcastTask: Void = sendBroadcastCommand(cmd)
        async let pushTask: Int = invokeRemoteDispatch(
            action: "haptic_nudge",
            targetDeviceKey: targetDeviceKey,
            title: "Nudge · \(localDisplayName)",
            body: label,
            cmdId: cmdId
        )
        _ = await (broadcastTask, pushTask)
    }

    public func handleIncomingPushNudge(sourceDeviceKey: String, sourceDeviceName: String, label: String, cmdId: String) {
        guard sourceDeviceKey != localDeviceKey else { return }
        guard !processedCmdSet.contains(cmdId) else { return }
        recordProcessedCmdId(cmdId)
        onHapticNudgeCommand?(sourceDeviceName, label)
        reportLocalNotice("Nudge from \(sourceDeviceName)")
    }

    public func markDropNotified(_ dropId: String) -> Bool {
        let key = dropId.trimmingCharacters(in: .whitespacesAndNewlines).lowercased()
        guard !key.isEmpty else { return false }
        if notifiedDropSet.contains(key) { return false }
        notifiedDropSet.insert(key)
        notifiedDropOrder.append(key)
        if notifiedDropOrder.count > maxNotifiedDropHistory {
            let removed = notifiedDropOrder.removeFirst()
            notifiedDropSet.remove(removed)
        }
        return true
    }

    public func handleIncomingPushDrop(
        dropId: String,
        sourceDeviceKey: String,
        sourceDeviceName: String,
        dropTypeRaw: String,
        title: String?,
        body: String?,
        url: String?,
        fileName: String?,
        fileSize: Int64?,
        transport: String?
    ) {
        _ = markDropNotified(dropId)
        guard sourceDeviceKey != localDeviceKey else { return }
        let dropUUID = UUID(uuidString: dropId) ?? UUID()
        let dropType = OrbitDropType(rawValue: dropTypeRaw) ?? .quickNote
        if !(localPlatform == .watchos && dropType == .file) && !incomingDrops.contains(where: { $0.id == dropUUID }) {
            let item = OrbitDropItem(
                id: dropUUID,
                userId: activeUserId ?? "",
                sourceDeviceKey: sourceDeviceKey,
                sourceDeviceName: sourceDeviceName,
                targetDeviceKey: nil,
                dropType: dropType,
                title: title,
                url: url,
                contentText: dropType == .file ? nil : body,
                fileName: fileName,
                fileSize: fileSize,
                transport: transport
            )
            prependUniqueDrop(item)
            reportLocalNotice("\(sourceDeviceName): \(Self.truncatedLabel(item.displayPreview, limit: 48))")
        }
        Task { await refreshFleetAndDrops() }
    }

    public func dismissActiveHandoff() {
        if let candidate = activeHandoffCandidate, let url = candidate.handoff?.url, !url.isEmpty {
            dismissedHandoffKey = "\(candidate.deviceKey)|\(url)"
        }
    }

    public func clearPendingCameraRequest() {
        pendingCameraRequest = nil
    }

    public func clearAiOffloadResult() {
        lastAiOffloadResult = nil
        isAiOffloadPending = false
    }

    public func evaluateAndDispatchBatteryGuardian(batteryPct: Int?, batteryState: OrbitBatteryState) async {
        let result = OrbitConstellationEngine.evaluateBatteryGuardian(
            pct: batteryPct,
            batteryState: batteryState,
            state: guardianState
        )
        guardianState = result.nextState
        guard let event = result.event, let pct = batteryPct else { return }

        let title: String
        let body: String
        switch event {
        case .lowBattery:
            title = "\(localDisplayName) Battery Low (\(pct)%)"
            body = "Plug in \(localDisplayName) soon."
        case .chargedFull:
            title = "\(localDisplayName) Charged (\(pct)%)"
            body = "Battery is full and ready to unplug."
        }
        _ = await invokeRemoteDispatch(
            action: "battery_guardian",
            targetDeviceKey: "active",
            title: title,
            body: body,
            cmdId: UUID().uuidString.lowercased(),
            extra: ["guardian_event": event.rawValue, "battery_pct": "\(pct)"]
        )
    }

    public func consumeDrop(_ drop: OrbitDropItem) async {
        incomingDrops.removeAll { $0.id == drop.id }
        if let hostedToken = localHostedFileTokensByDropId.removeValue(forKey: drop.id) {
            lanFastLane.unregisterHostedFile(token: hostedToken)
        }
        guard let userId = await effectiveUserIdAsync() else { return }
        do {
            if let storagePath = drop.storagePath, !storagePath.isEmpty {
                _ = try? await SupabaseService.shared.client.storage
                    .from("orbit-drops")
                    .remove(paths: [storagePath])
            }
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
        lastStatusIsError = false
    }

    // MARK: - Inbound Presence & Command Bus Handlers

    private func handlePresenceAction(_ action: any PresenceAction) {
        let joins = (try? action.decodeJoins(as: OrbitPresencePayload.self, ignoreOtherTypes: true)) ?? []
        let leaves = (try? action.decodeLeaves(as: OrbitPresencePayload.self, ignoreOtherTypes: true)) ?? []
        livePresences = OrbitConstellationEngine.applyPresenceDiff(
            current: livePresences,
            joins: joins,
            leaves: leaves,
            localDeviceKey: localDeviceKey
        )
        livePresences[localDeviceKey] = buildPresencePayload()
        rebuildMergedDevices()
    }

    private func handleIncomingBroadcastCommand(_ raw: JSONObject) async {
        let inner = (raw["cmd_id"] != nil || raw["action"] != nil) ? raw : (raw["payload"]?.objectValue ?? raw)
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
                await publishPresenceNow()
                await upsertLocalDeviceRecord(force: true)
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
            let dropId = cmd.payload["drop_id"].flatMap(UUID.init(uuidString:)) ?? UUID()
            let item = OrbitDropItem(
                id: dropId,
                userId: activeUserId ?? "",
                sourceDeviceKey: cmd.sourceDeviceKey,
                sourceDeviceName: cmd.sourceDeviceName,
                targetDeviceKey: cmd.targetDeviceKey == "all" ? nil : cmd.targetDeviceKey,
                dropType: dropType,
                title: cmd.payload["title"],
                url: cmd.payload["url"],
                contentText: cmd.payload["text"],
                fileName: cmd.payload["file_name"],
                fileSize: cmd.payload["file_size"].flatMap(Int64.init),
                mimeType: cmd.payload["mime_type"],
                storagePath: cmd.payload["storage_path"],
                lanToken: cmd.payload["lan_token"],
                transport: cmd.payload["transport"]
            )
            prependUniqueDrop(item)
            NotificationCenter.default.post(name: .orbitConstellationDropReceived, object: item)
            reportLocalNotice("\(cmd.sourceDeviceName): \(Self.truncatedLabel(item.displayPreview, limit: 48))")
            await sendAck(for: cmd, ok: true, message: "Drop received")

        case .screenDirector:
            if let module = cmd.payload["module"], !module.isEmpty {
                NotificationCenter.default.post(
                    name: .orbitConstellationNavigate,
                    object: nil,
                    userInfo: ["module": module]
                )
                reportLocalNotice("\(cmd.sourceDeviceName) → \(module.capitalized)")
                await sendAck(for: cmd, ok: true, message: "Switched to \(module)")
            }

        case .findPing:
            handleIncomingFindPing(
                sourceDeviceKey: cmd.sourceDeviceKey,
                sourceDeviceName: cmd.sourceDeviceName,
                cmdId: cmd.cmdId
            )
            await sendAck(for: cmd, ok: true, message: "Ringing now")

        case .volumeSet:
            let level = cmd.payload["level"].flatMap(Int.init)
            let delta = cmd.payload["delta"].flatMap(Int.init)
            let muted = cmd.payload["muted"]
            if let handler = onVolumeCommand {
                let res = handler(level, delta, muted)
                await sendAck(for: cmd, ok: res.ok, message: res.message)
                if let read = onReadVolumeState?() {
                    if let pct = read.pct { localVolumePct = max(0, min(100, pct)) }
                    if let isM = read.muted { localIsMuted = isM }
                    await publishPresenceNow()
                    await upsertLocalDeviceRecord(force: false)
                }
            } else {
                await sendAck(for: cmd, ok: false, message: "Volume control unavailable on \(localDisplayName)")
            }

        case .mediaToggle:
            let op = cmd.payload["op"] ?? "play_pause"
            if let handler = onMediaCommand {
                let res = handler(op)
                await sendAck(for: cmd, ok: res.ok, message: res.message)
            } else {
                await sendAck(for: cmd, ok: false, message: "Media control unavailable on \(localDisplayName)")
            }

        case .slideStep:
            let dir = cmd.payload["direction"] ?? "next"
            if let handler = onSlideCommand {
                let res = handler(dir)
                await sendAck(for: cmd, ok: res.ok, message: res.message)
            } else {
                await sendAck(for: cmd, ok: false, message: "Slide control unavailable on \(localDisplayName)")
            }

        case .shortcutRun:
            let name = cmd.payload["name"] ?? ""
            if !name.isEmpty, let handler = onShortcutCommand {
                let res = handler(name)
                await sendAck(for: cmd, ok: res.ok, message: res.message)
            } else {
                await sendAck(for: cmd, ok: false, message: "Shortcuts unavailable on \(localDisplayName)")
            }

        case .lockDevice:
            if let handler = onLockCommand {
                let res = handler()
                await sendAck(for: cmd, ok: res.ok, message: res.message)
            } else {
                await sendAck(for: cmd, ok: false, message: "Lock requires Mac/Windows native handler")
            }

        case .syncedBreathing:
            let active = (cmd.payload["active"] ?? "false").lowercased() == "true"
            if active {
                let dur = Int(cmd.payload["duration_sec"] ?? "60") ?? 60
                let label = cmd.payload["label"] ?? "Orbit Focus Breath"
                let session = OrbitSyncedBreathingSession(
                    id: cmd.cmdId,
                    sourceDeviceName: cmd.sourceDeviceName,
                    label: label,
                    durationSec: dur
                )
                activeBreathingSession = session
                onSyncedBreathingCommand?(session)
                reportLocalNotice("Focus Breath started by \(cmd.sourceDeviceName)")
                await sendAck(for: cmd, ok: true, message: "Breathing synced")
            } else {
                activeBreathingSession = nil
                onSyncedBreathingCommand?(nil)
                await sendAck(for: cmd, ok: true, message: "Breathing stopped")
            }

        case .aiOffloadRequest:
            await sendAck(for: cmd, ok: false, message: "NPU AI offload runs on Windows 11")

        case .aiOffloadResult:
            let reqCmdId = cmd.payload["request_cmd_id"] ?? cmd.cmdId
            let engine = cmd.payload["engine"] ?? "Windows AI"
            let text = cmd.payload["text"] ?? ""
            let latency = Int(cmd.payload["latency_ms"] ?? "0") ?? 0
            isAiOffloadPending = false
            lastAiOffloadResult = OrbitAiOffloadResult(
                id: cmd.cmdId,
                requestCmdId: reqCmdId,
                sourceDeviceName: cmd.sourceDeviceName,
                engine: engine,
                text: text,
                latencyMs: latency
            )
            reportLocalNotice("AI ready (\(engine))")

        case .cameraShutter:
            let op = cmd.payload["op"] ?? "snap"
            let delaySec = Int(cmd.payload["delay_sec"] ?? "0") ?? 0
            let req = OrbitCameraShutterRequest(
                id: cmd.cmdId,
                sourceDeviceKey: cmd.sourceDeviceKey,
                sourceDeviceName: cmd.sourceDeviceName,
                op: op,
                delaySec: max(0, min(10, delaySec))
            )
            pendingCameraRequest = req
            onCameraShutterCommand?(req)
            reportLocalNotice("Camera (\(op)) from \(cmd.sourceDeviceName)")
            await sendAck(for: cmd, ok: true, message: "Camera triggered (\(op))")

        case .torchToggle:
            let mode = cmd.payload["mode"] ?? "toggle"
            if let handler = onTorchCommand {
                let res = handler(mode)
                localTorchOn = res.on
                await publishPresenceNow()
                await upsertLocalDeviceRecord(force: false)
                await sendAck(for: cmd, ok: res.ok, message: res.message)
            } else {
                await sendAck(for: cmd, ok: false, message: "Flashlight unavailable on \(localDisplayName)")
            }

        case .hapticNudge:
            let label = cmd.payload["label"] ?? "Ping"
            onHapticNudgeCommand?(cmd.sourceDeviceName, label)
            reportLocalNotice("Nudge from \(cmd.sourceDeviceName)")
            await sendAck(for: cmd, ok: true, message: "Nudged")

        case .cameraShare:
            await handleCameraShareCommand(cmd)
        }
    }

    private func handleCameraShareCommand(_ cmd: OrbitRemoteCommand) async {
        let op = cmd.payload["op"] ?? ""
        let sid = cmd.payload["session_id"] ?? ""
        switch op {
        case "invite":
            guard maxIncomingCameraSlots > 0 else { return }
            let token = cmd.payload["camera_token"] ?? ""
            guard !sid.isEmpty, !token.isEmpty else { return }
            let facing = cmd.payload["facing"] ?? "back"
            let plat = cmd.payload["platform"]
            let zoomOptionsRaw = cmd.payload["zoom_options"]
            handleIncomingPushCameraInvite(
                sessionId: sid,
                cameraToken: token,
                sourceDeviceKey: cmd.sourceDeviceKey,
                sourceDeviceName: cmd.sourceDeviceName,
                facing: facing,
                platformRaw: plat,
                zoomOptionsRaw: zoomOptionsRaw
            )

        case "accept":
            guard sid == activeOutgoingCameraSessionId else { return }
            outgoingCameraViewers.insert(cmd.sourceDeviceKey)
            latestCameraSenderEvent = OrbitCameraShareSenderEvent(
                sessionId: sid,
                op: "accept",
                peerDeviceKey: cmd.sourceDeviceKey,
                peerDeviceName: cmd.sourceDeviceName
            )
            reportLocalNotice("Live on \(cmd.sourceDeviceName)")

        case "decline":
            guard sid == activeOutgoingCameraSessionId else { return }
            latestCameraSenderEvent = OrbitCameraShareSenderEvent(
                sessionId: sid,
                op: "decline",
                peerDeviceKey: cmd.sourceDeviceKey,
                peerDeviceName: cmd.sourceDeviceName
            )
            reportLocalNotice("\(cmd.sourceDeviceName) declined camera share")
            if outgoingCameraViewers.isEmpty {
                await stopOutgoingCameraShare()
            }

        case "stop":
            if pendingCameraInvite?.sessionId == sid {
                pendingCameraInvite = nil
                NotificationCenter.default.post(name: .orbitConstellationCameraInviteCleared, object: sid)
            }
            if activeIncomingCameras.contains(where: { $0.sessionId == sid }) {
                removeIncomingCameraLocalState(sessionId: sid)
                if activeIncomingCameras.isEmpty {
                    isMultiCamDirectorPresented = false
                }
                releaseLanFastLaneIfAutoEnabled()
                reportLocalNotice("\(cmd.sourceDeviceName) stopped camera share")
            }
            if sid == activeOutgoingCameraSessionId {
                outgoingCameraViewers.remove(cmd.sourceDeviceKey)
                if outgoingCameraViewers.isEmpty {
                    latestCameraSenderEvent = OrbitCameraShareSenderEvent(
                        sessionId: sid,
                        op: "stop",
                        peerDeviceKey: cmd.sourceDeviceKey,
                        peerDeviceName: cmd.sourceDeviceName
                    )
                    await stopOutgoingCameraShare(notifyPeers: false)
                }
            }

        case "control":
            guard sid == activeOutgoingCameraSessionId else { return }
            incomingCameraControl = OrbitCameraShareControlRequest(
                id: cmd.cmdId,
                sessionId: sid,
                sourceDeviceKey: cmd.sourceDeviceKey,
                sourceDeviceName: cmd.sourceDeviceName,
                cmd: cmd.payload["cmd"] ?? "",
                value: cmd.payload["value"],
                syncTsMs: cmd.payload["sync_ts_ms"].flatMap(Int64.init)
            )

        case "status":
            guard let idx = activeIncomingCameras.firstIndex(where: { $0.sessionId == sid }) else { return }
            if let f = cmd.payload["facing"] { activeIncomingCameras[idx].facing = f }
            if let z = cmd.payload["zoom"].flatMap(Double.init) { activeIncomingCameras[idx].zoom = z }
            if let zo = cmd.payload["zoom_options"], !zo.isEmpty {
                activeIncomingCameras[idx].availableZooms = OrbitConstellationEngine.parseZoomOptions(zo)
            }
            if let t = cmd.payload["torch_on"] { activeIncomingCameras[idx].torchOn = (t == "true") }
            if let r = cmd.payload["is_recording"] { activeIncomingCameras[idx].isRecording = (r == "true") }
            if let ts = cmd.payload["rec_started_at_ms"].flatMap(Int64.init) {
                activeIncomingCameras[idx].recStartedAtMs = ts
            } else if activeIncomingCameras[idx].isRecording == false {
                activeIncomingCameras[idx].recStartedAtMs = nil
            }

        default:
            break
        }
    }

    private func handleIncomingAck(_ raw: JSONObject) {
        let inner = (raw["cmd_id"] != nil && raw["device_key"] != nil) ? raw : (raw["payload"]?.objectValue ?? raw)
        guard let data = try? JSONEncoder().encode(inner),
              let ack = try? JSONDecoder().decode(OrbitCommandAck.self, from: data) else {
            return
        }
        if ack.deviceKey != localDeviceKey {
            reportLocalNotice("\(ack.deviceName): \(ack.message)", isError: !ack.ok)
        }
    }

    /// Dual-path signaling for session-lifecycle messages (invite/accept/decline/stop/status/control):
    /// sends over both LAN (if peer present) AND Realtime so teardown/invites succeed even if one transport closes or lags.
    /// Receivers deduplicate by `cmdId` in `processedCmdSet`.
    private func sendSignalingCommand(_ cmd: OrbitRemoteCommand) async {
        if lanFastLaneEnabled,
           cmd.targetDeviceKey != "all",
           let data = try? JSONEncoder().encode(cmd) {
            _ = await lanFastLane.send(event: "cmd", payloadJSON: data, toDeviceKey: cmd.targetDeviceKey)
        }
        guard let channel = realtimeChannel else { return }
        do {
            try await channel.broadcast(event: "cmd", message: cmd)
        } catch {
            print("[OrbitConstellation] Signaling broadcast error: \(error)")
        }
    }

    private func sendBroadcastCommand(_ cmd: OrbitRemoteCommand) async {
        if lanFastLaneEnabled,
           cmd.targetDeviceKey != "all",
           let data = try? JSONEncoder().encode(cmd),
           await lanFastLane.send(event: "cmd", payloadJSON: data, toDeviceKey: cmd.targetDeviceKey) {
            return
        }
        guard let channel = realtimeChannel else { return }
        do {
            try await channel.broadcast(event: "cmd", message: cmd)
        } catch {
            print("[OrbitConstellation] Broadcast command error: \(error)")
        }
    }

    private func sendAck(for cmd: OrbitRemoteCommand, ok: Bool, message: String) async {
        let ack = OrbitCommandAck(
            cmdId: cmd.cmdId,
            deviceKey: localDeviceKey,
            deviceName: localDisplayName,
            ok: ok,
            message: message
        )
        if lanFastLaneEnabled,
           let data = try? JSONEncoder().encode(ack),
           await lanFastLane.send(event: "ack", payloadJSON: data, toDeviceKey: cmd.sourceDeviceKey) {
            return
        }
        guard let channel = realtimeChannel else { return }
        try? await channel.broadcast(event: "ack", message: ack)
    }

    // MARK: - Durable Supabase Persistence (Non-Fatal if Migration Not Applied Yet)

    private func upsertLocalDeviceRecord(force: Bool) async {
        guard let userId = await effectiveUserIdAsync() else { return }
        let veilActive = SettingsService.shared.settings.isLoreenVeilActiveForTagdos
        let sig = "\(localState.rawValue)-\(localBatteryPct ?? -1)-\(localBatteryState.rawValue)-\(localActiveModule)-\(veilActive)-\(localVolumePct ?? -1)-\(localIsMuted.map { $0 ? 1 : 0 } ?? -1)-\(localTorchOn.map { $0 ? 1 : 0 } ?? -1)"
        let elapsed = Date().timeIntervalSince(lastDbUpsertDate)
        if !force && elapsed < 240 && sig == lastDbStateSignature {
            return
        }

        lastDbUpsertDate = Date()
        lastDbStateSignature = sig

        var caps = localCapabilities
        caps.loreenVeilActive = veilActive
        caps.volumePct = localVolumePct
        caps.isMuted = localIsMuted
        caps.torchOn = localTorchOn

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
            push_provider: localPushProvider,
            push_token: localPushToken,
            push_env: localPushEnv,
            apns_topic: localApnsTopic,
            capabilities: caps,
            last_battery_pct: localBatteryPct,
            last_battery_state: localBatteryState.rawValue,
            last_state: localState.rawValue,
            last_active_module: localActiveModule,
            last_seen_at: Self.isoFormatter.string(from: Date()),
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
        async let fleetTask: Void = fetchDurableFleet(userId: userId)
        async let dropsTask: Void = fetchDurableDrops(userId: userId)
        _ = await (fleetTask, dropsTask)
    }

    private func fetchDurableFleet(userId: String) async {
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
    }

    private func fetchDurableDrops(userId: String) async {
        let client = SupabaseService.shared.client
        do {
            let nowIso = Self.isoFormatter.string(from: Date())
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
        id: UUID,
        targetDeviceKey: String?,
        dropType: OrbitDropType,
        title: String?,
        url: String?,
        contentText: String?,
        fileName: String? = nil,
        fileSize: Int64? = nil,
        mimeType: String? = nil,
        storagePath: String? = nil,
        lanToken: String? = nil,
        transport: String = "cloud"
    ) async {
        guard let userId = await effectiveUserIdAsync() else { return }
        struct InsertDrop: Encodable {
            let id: String
            let user_id: String
            let source_device_key: String
            let source_device_name: String
            let target_device_key: String?
            let drop_type: String
            let title: String?
            let url: String?
            let content_text: String?
            let file_name: String?
            let file_size: Int64?
            let mime_type: String?
            let storage_path: String?
            let lan_token: String?
            let transport: String
        }

        let row = InsertDrop(
            id: id.uuidString.lowercased(),
            user_id: userId,
            source_device_key: localDeviceKey,
            source_device_name: localDisplayName,
            target_device_key: targetDeviceKey == "all" ? nil : targetDeviceKey,
            drop_type: dropType.rawValue,
            title: title,
            url: url,
            content_text: contentText,
            file_name: fileName,
            file_size: fileSize,
            mime_type: mimeType,
            storage_path: storagePath,
            lan_token: lanToken,
            transport: transport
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
                    guard let self else { break }
                    if Date() < self.localDropPushGuardUntil {
                        continue
                    }
                    self.dropsRefetchTask?.cancel()
                    self.dropsRefetchTask = Task { @MainActor [weak self] in
                        try? await Task.sleep(nanoseconds: 300_000_000)
                        guard !Task.isCancelled else { return }
                        await self?.fetchDurableDrops(userId: userId)
                    }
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
        if self.devices != merged {
            self.devices = merged
        }
        let candidate = OrbitConstellationEngine.selectHandoffCandidate(
            from: merged,
            localDeviceKey: localDeviceKey
        )
        if self.activeHandoffCandidate != candidate {
            self.activeHandoffCandidate = candidate
        }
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

    private func destinationLabel(for target: String) -> String {
        if target == "all" {
            let count = onlineRemoteCount(for: nil)
            return count > 0 ? "Fleet (\(count) online)" : "Fleet"
        }
        return targetName(for: target)
    }

    private func onlineRemoteCount(for targetDeviceKey: String?) -> Int {
        if let key = targetDeviceKey, key != "all" {
            return devices.contains(where: { $0.deviceKey == key && $0.isOnline }) ? 1 : 0
        }
        return devices.filter { !$0.isLocalDevice && $0.isOnline }.count
    }

    private static func truncatedLabel(_ text: String, limit: Int = 26) -> String {
        let clean = text.trimmingCharacters(in: .whitespacesAndNewlines)
        guard clean.count > limit else { return clean }
        return String(clean.prefix(limit - 1)) + "…"
    }

    nonisolated static func asciiStorageFileName(for fileName: String) -> String {
        let rawExt = (fileName as NSString).pathExtension.lowercased()
        let filteredScalars = rawExt.unicodeScalars.filter {
            ($0.value >= 97 && $0.value <= 122) || ($0.value >= 48 && $0.value <= 57)
        }
        let cleanExt = String(String.UnicodeScalarView(filteredScalars)).prefix(10)
        return cleanExt.isEmpty ? "blob.bin" : "blob.\(cleanExt)"
    }

    private static func formatByteCount(_ bytes: Int64) -> String {
        let bcf = ByteCountFormatter()
        bcf.allowedUnits = [.useBytes, .useKB, .useMB, .useGB]
        bcf.countStyle = .file
        return bcf.string(fromByteCount: bytes)
    }

    private static func mimeType(forExtension ext: String) -> String {
        switch ext.trimmingCharacters(in: .whitespacesAndNewlines).lowercased() {
        case "pdf": return "application/pdf"
        case "png": return "image/png"
        case "jpg", "jpeg": return "image/jpeg"
        case "webp": return "image/webp"
        case "heic": return "image/heic"
        case "gif": return "image/gif"
        case "txt", "md", "log", "csv": return "text/plain"
        case "json": return "application/json"
        case "zip": return "application/zip"
        case "mp4", "m4v": return "video/mp4"
        case "mov": return "video/quicktime"
        case "mp3": return "audio/mpeg"
        case "m4a": return "audio/mp4"
        case "wav": return "audio/wav"
        default: return "application/octet-stream"
        }
    }

    @discardableResult
    private func invokeRemoteDispatch(
        action: String,
        targetDeviceKey: String,
        title: String,
        body: String,
        cmdId: String,
        extra: [String: String] = [:]
    ) async -> Int {
        guard let session = try? await SupabaseService.shared.client.auth.session else { return 0 }
        let endpoint = SupabaseService.shared.supabaseUrl
            .appendingPathComponent("functions")
            .appendingPathComponent("v1")
            .appendingPathComponent("orbit-remote-dispatch")

        struct BodyPayload: Encodable {
            let action: String
            let source_device_key: String
            let source_device_name: String
            let target_device_key: String
            let title: String
            let body: String
            let cmd_id: String
            let extra: [String: String]
        }

        struct DispatchResp: Decodable {
            let sent: Int?
        }

        var req = URLRequest(url: endpoint)
        req.httpMethod = "POST"
        req.timeoutInterval = 12
        req.setValue("application/json", forHTTPHeaderField: "Content-Type")
        req.setValue("Bearer \(session.accessToken)", forHTTPHeaderField: "Authorization")
        req.setValue(SupabaseService.shared.supabaseAnonKey, forHTTPHeaderField: "apikey")
        req.httpBody = try? JSONEncoder().encode(
            BodyPayload(
                action: action,
                source_device_key: localDeviceKey,
                source_device_name: localDisplayName,
                target_device_key: targetDeviceKey,
                title: title,
                body: body,
                cmd_id: cmdId,
                extra: extra
            )
        )

        do {
            let (data, response) = try await URLSession.shared.data(for: req)
            guard let http = response as? HTTPURLResponse, (200...299).contains(http.statusCode) else { return 0 }
            let decoded = try? JSONDecoder().decode(DispatchResp.self, from: data)
            return decoded?.sent ?? 0
        } catch {
            return 0
        }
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

private final class CameraFrameCounterBox: @unchecked Sendable {
    private let lock = NSLock()
    private var counts: [String: Int] = [:]

    func increment(_ sessionId: String) {
        lock.lock()
        counts[sessionId, default: 0] += 1
        lock.unlock()
    }

    func remove(_ sessionId: String) {
        lock.lock()
        counts.removeValue(forKey: sessionId)
        lock.unlock()
    }

    func drainAll() -> [String: Int] {
        lock.lock()
        let copy = counts
        counts.removeAll()
        lock.unlock()
        return copy
    }

    func resetAll() {
        lock.lock()
        counts.removeAll()
        lock.unlock()
    }
}

private final class CameraFrameSinkBox: @unchecked Sendable {
    private let lock = NSLock()
    private var handler: (@Sendable (String, Data) -> Void)?

    func get() -> (@Sendable (String, Data) -> Void)? {
        lock.lock()
        let h = handler
        lock.unlock()
        return h
    }

    func set(_ newValue: (@Sendable (String, Data) -> Void)?) {
        lock.lock()
        handler = newValue
        lock.unlock()
    }

    func deliver(_ sessionId: String, _ data: Data) {
        lock.lock()
        let h = handler
        lock.unlock()
        h?(sessionId, data)
    }
}
