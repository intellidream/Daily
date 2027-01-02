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
    public var canCameraShutter: Bool = false
    public var loreenVeilActive: Bool = false
    public var volumePct: Int? = nil
    public var isMuted: Bool? = nil
    public var canTorch: Bool = false
    public var torchOn: Bool? = nil
    public var canNudge: Bool = true
    public var canShortcuts: Bool = false
    public var canWatchDirector: Bool = false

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
        case loreenVeilActive = "loreen_veil_active"
        case volumePct = "volume_pct"
        case isMuted = "is_muted"
        case canTorch = "can_torch"
        case torchOn = "torch_on"
        case canNudge = "can_nudge"
        case canShortcuts = "can_shortcuts"
        case canWatchDirector = "can_watch_director"
    }

    public init(
        canBeam: Bool = false,
        canClipboard: Bool = true,
        canScreenDirector: Bool = false,
        canLoreenVeil: Bool = true,
        canVolume: Bool = false,
        canLock: Bool = false,
        canFindRing: Bool = true,
        canMedia: Bool = false,
        canSlides: Bool = false,
        canCameraShutter: Bool = false,
        loreenVeilActive: Bool = false,
        canTorch: Bool = false,
        canNudge: Bool = true,
        canShortcuts: Bool = false,
        canWatchDirector: Bool = false
    ) {
        self.canBeam = canBeam
        self.canClipboard = canClipboard
        self.canScreenDirector = canScreenDirector
        self.canLoreenVeil = canLoreenVeil
        self.canVolume = canVolume
        self.canLock = canLock
        self.canFindRing = canFindRing
        self.canMedia = canMedia
        self.canSlides = canSlides
        self.canCameraShutter = canCameraShutter
        self.loreenVeilActive = loreenVeilActive
        self.canTorch = canTorch
        self.canNudge = canNudge
        self.canShortcuts = canShortcuts
        self.canWatchDirector = canWatchDirector
    }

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
        loreenVeilActive = try c.decodeIfPresent(Bool.self, forKey: .loreenVeilActive) ?? false
        if let pct = try? c.decodeIfPresent(Int.self, forKey: .volumePct) {
            volumePct = max(0, min(100, pct))
        } else if let pctD = try? c.decodeIfPresent(Double.self, forKey: .volumePct) {
            volumePct = max(0, min(100, Int(pctD.rounded())))
        } else {
            volumePct = nil
        }
        isMuted = try? c.decodeIfPresent(Bool.self, forKey: .isMuted)
        canTorch = try c.decodeIfPresent(Bool.self, forKey: .canTorch) ?? false
        torchOn = try? c.decodeIfPresent(Bool.self, forKey: .torchOn)
        canNudge = try c.decodeIfPresent(Bool.self, forKey: .canNudge) ?? true
        canShortcuts = try c.decodeIfPresent(Bool.self, forKey: .canShortcuts) ?? false
        canWatchDirector = try c.decodeIfPresent(Bool.self, forKey: .canWatchDirector) ?? false
    }
}

public struct WatchOrbitHandoff: Codable, Hashable, Sendable {
    public var type: String
    public var title: String
    public var url: String?

    public init(type: String = "prism_tab", title: String = "", url: String? = nil) {
        self.type = type
        self.title = title
        self.url = url
    }

    public init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        type = try c.decodeIfPresent(String.self, forKey: .type) ?? "prism_tab"
        title = try c.decodeIfPresent(String.self, forKey: .title) ?? ""
        url = try c.decodeIfPresent(String.self, forKey: .url)
    }
}

public struct WatchOrbitNowPlaying: Codable, Hashable, Sendable {
    public var title: String
    public var artist: String?
    public var app: String?
    public var status: String
    public var updatedAtMs: Int64

    enum CodingKeys: String, CodingKey {
        case title
        case artist
        case app
        case status
        case updatedAtMs = "updated_at_ms"
    }

    public init(
        title: String = "",
        artist: String? = nil,
        app: String? = nil,
        status: String = "playing",
        updatedAtMs: Int64 = 0
    ) {
        self.title = title
        self.artist = artist
        self.app = app
        self.status = status
        self.updatedAtMs = updatedAtMs
    }

    public init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        title = try c.decodeIfPresent(String.self, forKey: .title) ?? ""
        artist = try c.decodeIfPresent(String.self, forKey: .artist)
        app = try c.decodeIfPresent(String.self, forKey: .app)
        status = try c.decodeIfPresent(String.self, forKey: .status) ?? "playing"
        if let ms = try? c.decodeIfPresent(Int64.self, forKey: .updatedAtMs) {
            updatedAtMs = ms
        } else if let msD = try? c.decodeIfPresent(Double.self, forKey: .updatedAtMs) {
            updatedAtMs = Int64(msD)
        } else {
            updatedAtMs = 0
        }
    }

    public var isPlaying: Bool { status.lowercased() == "playing" }
    public var hasContent: Bool { !title.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty }
    public var displayLine: String {
        let t = title.trimmingCharacters(in: .whitespacesAndNewlines)
        if let a = artist?.trimmingCharacters(in: .whitespacesAndNewlines), !a.isEmpty {
            return "\(t) — \(a)"
        }
        return t
    }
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
    public var nowPlaying: WatchOrbitNowPlaying?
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
        case nowPlaying = "now_playing"
        case loreenVeil = "loreen_veil"
        case lastInteractionMs = "last_interaction_ms"
        case capabilities
    }

    public init(
        deviceKey: String,
        displayName: String = "Orbit Device",
        platform: String = "ios",
        formFactor: String = "phone",
        state: String = "active",
        batteryPct: Int? = nil,
        batteryState: String = "unknown",
        activeModule: String? = nil,
        handoff: WatchOrbitHandoff? = nil,
        nowPlaying: WatchOrbitNowPlaying? = nil,
        loreenVeil: Bool = false,
        lastInteractionMs: Int64 = 0,
        capabilities: WatchOrbitCapabilities = WatchOrbitCapabilities()
    ) {
        self.deviceKey = deviceKey
        self.displayName = displayName
        self.platform = platform
        self.formFactor = formFactor
        self.state = state
        self.batteryPct = batteryPct
        self.batteryState = batteryState
        self.activeModule = activeModule
        self.handoff = handoff
        self.nowPlaying = nowPlaying
        self.loreenVeil = loreenVeil
        self.lastInteractionMs = lastInteractionMs
        self.capabilities = capabilities
    }

    public init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        deviceKey = try c.decodeIfPresent(String.self, forKey: .deviceKey) ?? ""
        displayName = try c.decodeIfPresent(String.self, forKey: .displayName) ?? "Orbit Device"
        platform = try c.decodeIfPresent(String.self, forKey: .platform) ?? "ios"
        formFactor = try c.decodeIfPresent(String.self, forKey: .formFactor) ?? "phone"
        state = try c.decodeIfPresent(String.self, forKey: .state) ?? "active"
        if let pct = try? c.decodeIfPresent(Int.self, forKey: .batteryPct) {
            batteryPct = pct
        } else if let pctD = try? c.decodeIfPresent(Double.self, forKey: .batteryPct) {
            batteryPct = Int(pctD.rounded())
        } else {
            batteryPct = nil
        }
        batteryState = try c.decodeIfPresent(String.self, forKey: .batteryState) ?? "unknown"
        activeModule = try c.decodeIfPresent(String.self, forKey: .activeModule)
        handoff = try? c.decodeIfPresent(WatchOrbitHandoff.self, forKey: .handoff)
        nowPlaying = try? c.decodeIfPresent(WatchOrbitNowPlaying.self, forKey: .nowPlaying)
        loreenVeil = (try? c.decodeIfPresent(Bool.self, forKey: .loreenVeil)) ?? false
        if let ms = try? c.decodeIfPresent(Int64.self, forKey: .lastInteractionMs) {
            lastInteractionMs = ms
        } else if let msD = try? c.decodeIfPresent(Double.self, forKey: .lastInteractionMs) {
            lastInteractionMs = Int64(msD)
        } else {
            lastInteractionMs = 0
        }
        capabilities = (try? c.decodeIfPresent(WatchOrbitCapabilities.self, forKey: .capabilities)) ?? WatchOrbitCapabilities()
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

public struct WatchLastControlledDevice: Codable, Equatable, Sendable {
    public let deviceKey: String
    public let displayName: String
    public let platform: String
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
    public var nowPlaying: WatchOrbitNowPlaying? = nil
    public var loreenVeil: Bool
    public var volumePct: Int? = nil
    public var isMuted: Bool? = nil
    public var torchOn: Bool? = nil
    public var capabilities: WatchOrbitCapabilities = WatchOrbitCapabilities()
    public var isLocal: Bool
    public var isOnline: Bool
    public var sfSymbol: String {
        switch platform {
        case "ios": return "iphone"
        case "android": return "smartphone"
        case "macos": return "laptopcomputer"
        case "windows": return "pc"
        case "linux": return "desktopcomputer"
        case "watchos": return "applewatch"
        case "wearos": return "watch.analog"
        default: return "dot.radiowaves.left.and.right"
        }
    }
}

public struct WatchOrbitDrop: Identifiable, Codable, Hashable, Sendable {
    public var id: String
    public var sourceDeviceKey: String
    public var sourceDeviceName: String
    public var targetDeviceKey: String?
    public var dropType: String
    public var title: String?
    public var url: String?
    public var contentText: String?

    enum CodingKeys: String, CodingKey {
        case id
        case sourceDeviceKey = "source_device_key"
        case sourceDeviceName = "source_device_name"
        case targetDeviceKey = "target_device_key"
        case dropType = "drop_type"
        case title
        case url
        case contentText = "content_text"
    }

    public var displayPreview: String {
        let generic: Set<String> = ["Quick Drop", "Shared Link", "Watch Link", "Watch Drop", "Clipboard Drop", "Clipboard", "Clipboard Link", "Clipboard Text"]
        if let txt = contentText?.trimmingCharacters(in: .whitespacesAndNewlines), !txt.isEmpty {
            return txt
        }
        if let u = url?.trimmingCharacters(in: .whitespacesAndNewlines), !u.isEmpty {
            if let t = title?.trimmingCharacters(in: .whitespacesAndNewlines), !t.isEmpty, !generic.contains(t), t != u {
                return "\(t) · \(u)"
            }
            return u
        }
        return title?.trimmingCharacters(in: .whitespacesAndNewlines) ?? ""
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
    @Published public private(set) var incomingDrops: [WatchOrbitDrop] = []
    @Published public private(set) var isConnected: Bool = false
    @Published public private(set) var isRealtimeLive: Bool = false
    @Published public private(set) var statusBanner: String? = nil
    @Published public var globalLoreenVeilOn: Bool = false
    @Published public private(set) var mutedDevices: Set<String> = []
    @Published public private(set) var activeRingSource: String? = nil
    @Published public private(set) var activeBreathingPhase: String? = nil
    @Published public private(set) var lastControlledDevice: WatchLastControlledDevice? = nil
    @Published public var pendingAutoOpenDevice: WatchOrbitDevice? = nil
    @Published public var pendingNavigateTab: Int? = nil

    private let deviceKeyDefaultsKey = "watch_orbit_device_key_v1"
    private let fleetCacheDefaultsKey = "watch_orbit_fleet_cache_v1"
    private let lastControlledDefaultsKey = "watch_orbit_last_controlled_device_v1"
    public let localDeviceKey: String
    private let localDisplayName: String = "Apple Watch"

    private var pollingTask: Task<Void, Never>?
    private var realtimeConnectTask: Task<Void, Never>?
    private var realtimeChannel: RealtimeChannelV2?
    private var channelTasks: [Task<Void, Never>] = []
    private var idleDisconnectTask: Task<Void, Never>?
    private var ringTask: Task<Void, Never>?
    private var breathingTask: Task<Void, Never>?
    private var isConnecting: Bool = false
    private var lastUpsertDate: Date = .distantPast
    private var dbRecords: [WatchOrbitDeviceRecord] = []
    private var livePresences: [String: WatchOrbitPresencePayload] = [:]
    private var hasLivePresenceSnapshot: Bool = false
    private var loreenVeilOverrides: [String: Bool] = [:]
    private var loreenOverrideTimestamps: [String: Date] = [:]
    private var lastManualGlobalVeilDate: Date = .distantPast
    private var processedCmdOrder: [String] = []
    private var processedCmdSet: Set<String> = []
    private var latestMuteCmdId: [String: String] = [:]
    private var lastMuteTapAt: [String: Date] = [:]
    private var volumeOverrides: [String: Int] = [:]
    private var volumeOverrideTimestamps: [String: Date] = [:]
    private var lastRealtimeFailureDate: Date = .distantPast
    private var lastCommandSentDate: Date = .distantPast
    private var lastCachedFleetData: Data?

    private let httpSession: URLSession = {
        let cfg = URLSessionConfiguration.default
        cfg.networkServiceType = .responsiveData
        cfg.urlCache = nil
        cfg.requestCachePolicy = .reloadIgnoringLocalCacheData
        cfg.httpShouldUsePipelining = true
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
        if let cachedLastData = UserDefaults.standard.data(forKey: lastControlledDefaultsKey),
           let cachedLast = try? JSONDecoder().decode(WatchLastControlledDevice.self, from: cachedLastData),
           !cachedLast.deviceKey.isEmpty,
           cachedLast.deviceKey != self.localDeviceKey {
            self.lastControlledDevice = cachedLast
        }
        if let cachedData = UserDefaults.standard.data(forKey: fleetCacheDefaultsKey),
           let cachedRows = try? JSONDecoder().decode([WatchOrbitDeviceRecord].self, from: cachedData) {
            self.dbRecords = cachedRows
            rebuildDevices()
        }
    }

    public func recordLastControlledDevice(_ device: WatchOrbitDevice) {
        guard !device.isLocal,
              !device.deviceKey.isEmpty,
              device.deviceKey != localDeviceKey else { return }
        let record = WatchLastControlledDevice(
            deviceKey: device.deviceKey,
            displayName: device.displayName,
            platform: device.platform
        )
        if lastControlledDevice != record {
            lastControlledDevice = record
            if let encoded = try? JSONEncoder().encode(record) {
                UserDefaults.standard.set(encoded, forKey: lastControlledDefaultsKey)
            }
        }
    }

    public var resolvedLastControlledDevice: WatchOrbitDevice? {
        if let last = lastControlledDevice {
            if let live = devices.first(where: { $0.deviceKey == last.deviceKey }) {
                return live
            }
            return WatchOrbitDevice(
                deviceKey: last.deviceKey,
                displayName: last.displayName,
                platform: last.platform,
                state: "offline",
                batteryPct: nil,
                batteryState: "unknown",
                activeModule: nil,
                handoffTitle: nil,
                loreenVeil: false,
                isLocal: false,
                isOnline: false
            )
        }
        return devices.first(where: { !$0.isLocal })
    }

    public func consumePendingAutoOpenDevice() -> WatchOrbitDevice? {
        let pending = pendingAutoOpenDevice
        pendingAutoOpenDevice = nil
        return pending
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

    /// Connects while the Watch app is active; keeps Realtime alive across all tabs (0–7) and only polls on Constellation tab.
    public func onAppActive(isConstellationTab: Bool) {
        resetIdleDisconnectTimer()
        if isConstellationTab {
            Task {
                await connectOnDemand()
            }
        } else {
            pollingTask?.cancel()
            pollingTask = nil
            if realtimeChannel == nil && realtimeConnectTask == nil,
               let userId = resolvedUserId(),
               resolvedAccessToken() != nil {
                realtimeConnectTask = Task { [weak self] in
                    await self?.startRealtimePresence(userId: userId)
                }
            }
        }
    }

    /// Connects ONLY while the Constellation tab is visible on wrist (pure HTTPS REST + 10s active poll).
    public func onViewAppear() {
        onAppActive(isConstellationTab: true)
    }

    /// Stops polling & disconnects socket when app backgrounds (`scenePhase != .active`).
    public func onViewDisappear() {
        idleDisconnectTask?.cancel()
        idleDisconnectTask = nil
        Task {
            await disconnect()
        }
    }

    public func keepControlSessionAlive() {
        resetIdleDisconnectTimer()
        if !isConnected {
            Task {
                await connectOnDemand()
            }
        } else if realtimeChannel == nil && realtimeConnectTask == nil, let userId = resolvedUserId() {
            realtimeConnectTask = Task { [weak self] in
                await self?.startRealtimePresence(userId: userId)
            }
        }
    }

    public func refreshNow() {
        resetIdleDisconnectTimer()
        lastRealtimeFailureDate = .distantPast
        Task {
            if !isConnected {
                await connectOnDemand()
            } else {
                _ = await fetchDurableFleet()
                await fetchDurableDrops()
                if realtimeChannel == nil && realtimeConnectTask == nil, let userId = resolvedUserId() {
                    realtimeConnectTask = Task { [weak self] in
                        await self?.startRealtimePresence(userId: userId, bypassCooldown: true)
                    }
                }
            }
        }
    }

    private func resetIdleDisconnectTimer() {
        idleDisconnectTask?.cancel()
        idleDisconnectTask = Task { [weak self] in
            try? await Task.sleep(nanoseconds: 120_000_000_000)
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

        if let ch = realtimeChannel, isConnected {
            try? await ch.track(buildPresencePayload())
            _ = await fetchDurableFleet(userIdOverride: userId)
            await fetchDurableDrops(userIdOverride: userId)
            return
        }

        isConnecting = true
        defer { isConnecting = false }

        startActivePolling(userId: userId)
        if realtimeChannel == nil && realtimeConnectTask == nil {
            realtimeConnectTask = Task { [weak self] in
                await self?.startRealtimePresence(userId: userId)
            }
        }

        async let fleetTask: Bool = fetchDurableFleet(userIdOverride: userId)
        async let dropsTask: Void = fetchDurableDrops(userIdOverride: userId)
        async let upsertTask: Void = upsertWatchRecord(userId: userId, force: false)
        let (fetched, _, _) = await (fleetTask, dropsTask, upsertTask)
        isConnected = fetched || realtimeChannel != nil
        if fetched && (statusBanner?.hasPrefix("Mesh offline:") == true || statusBanner == "Sign in to link Mesh") {
            statusBanner = nil
        }
    }

    private func startRealtimePresence(userId: String, bypassCooldown: Bool = false) async {
        defer { realtimeConnectTask = nil }
        if !bypassCooldown && Date().timeIntervalSince(lastRealtimeFailureDate) < 60 {
            return
        }
        guard let client = WatchSessionManager.shared.supabaseClient,
              let token = resolvedAccessToken(), !token.isEmpty else {
            return
        }

        await teardownRealtimeChannel(disconnectSocket: false)

        await client.realtimeV2.setAuth(token)
        guard !Task.isCancelled else { return }

        let key = localDeviceKey
        let channel = client.channel("orbit_remote:\(userId)") { config in
            config.presence.key = key
        }

        let presenceStream = channel.presenceChange()
        let cmdStream = channel.broadcastStream(event: "cmd")
        let ackStream = channel.broadcastStream(event: "ack")

        let pTask = Task { @MainActor [weak self] in
            for await action in presenceStream {
                self?.handlePresenceAction(action)
            }
        }
        let cTask = Task { @MainActor [weak self] in
            for await raw in cmdStream {
                await self?.handleIncomingCommand(raw)
            }
        }
        let aTask = Task { @MainActor [weak self] in
            for await raw in ackStream {
                self?.handleIncomingAck(raw)
            }
        }
        channelTasks = [pTask, cTask, aTask]

        do {
            try await withThrowingTaskGroup(of: Void.self) { group in
                group.addTask {
                    try await channel.subscribeWithError()
                }
                group.addTask {
                    try await Task.sleep(nanoseconds: 5_000_000_000)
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
            guard !Task.isCancelled else {
                for t in channelTasks { t.cancel() }
                channelTasks.removeAll()
                await client.removeChannel(channel)
                client.realtimeV2.disconnect()
                return
            }
            realtimeChannel = channel
            lastRealtimeFailureDate = .distantPast
            isConnected = true
            if statusBanner?.hasPrefix("Mesh offline:") == true || statusBanner == "Sign in to link Mesh" {
                statusBanner = nil
            }
            let payload = buildPresencePayload()
            try? await channel.track(payload)
        } catch {
            lastRealtimeFailureDate = Date()
            for t in channelTasks { t.cancel() }
            channelTasks.removeAll()
            await client.removeChannel(channel)
            client.realtimeV2.disconnect()
            realtimeChannel = nil
            hasLivePresenceSnapshot = false
            isRealtimeLive = false
        }
    }

    private func teardownRealtimeChannel(disconnectSocket: Bool = true) async {
        for t in channelTasks { t.cancel() }
        channelTasks.removeAll()

        if let ch = realtimeChannel, let client = WatchSessionManager.shared.supabaseClient {
            await ch.untrack()
            await client.removeChannel(ch)
        }
        if disconnectSocket, let client = WatchSessionManager.shared.supabaseClient {
            client.realtimeV2.disconnect()
        }
        realtimeChannel = nil
        hasLivePresenceSnapshot = false
        isRealtimeLive = false
    }

    private func startActivePolling(userId: String) {
        pollingTask?.cancel()
        pollingTask = Task { [weak self] in
            while !Task.isCancelled {
                guard let self else { break }
                let intervalNs: UInt64 = self.hasLivePresenceSnapshot ? 20_000_000_000 : 10_000_000_000
                try? await Task.sleep(nanoseconds: intervalNs)
                guard !Task.isCancelled else { break }
                if Date().timeIntervalSince(self.lastCommandSentDate) < 8 {
                    continue
                }
                let ok = await self.fetchDurableFleet(userIdOverride: userId)
                self.isConnected = ok || self.realtimeChannel != nil
            }
        }
    }

    public func disconnect() async {
        pollingTask?.cancel()
        pollingTask = nil
        realtimeConnectTask?.cancel()
        realtimeConnectTask = nil
        await teardownRealtimeChannel()
        livePresences.removeAll()
        isConnected = false
    }

    // MARK: - Wrist Continuity Actions

    public func broadcastLoreenVeilAll(enabled: Bool) async {
        resetIdleDisconnectTimer()
        let now = Date()
        lastManualGlobalVeilDate = now
        globalLoreenVeilOn = enabled
        defaults.set(enabled, forKey: "loreen_veil_enabled")
        for d in devices where !d.isLocal {
            loreenVeilOverrides[d.deviceKey] = enabled
            loreenOverrideTimestamps[d.deviceKey] = now
        }
        for key in Array(livePresences.keys) {
            livePresences[key]?.loreenVeil = enabled
        }
        rebuildDevices()
        if let ch = realtimeChannel {
            try? await ch.track(buildPresencePayload())
        }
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
            Task { [weak self] in
                try? await Task.sleep(nanoseconds: 1_800_000_000)
                _ = await self?.fetchDurableFleet()
            }
        } else {
            WKInterfaceDevice.current().play(.failure)
        }
    }

    public func toggleLoreenVeilOnDevice(_ targetKey: String, enabled: Bool) async {
        resetIdleDisconnectTimer()
        let now = Date()
        loreenVeilOverrides[targetKey] = enabled
        loreenOverrideTimestamps[targetKey] = now
        livePresences[targetKey]?.loreenVeil = enabled
        rebuildDevices()
        WKInterfaceDevice.current().play(.click)
        if realtimeChannel?.status != .subscribed {
            statusBanner = enabled ? "Enabling Veil..." : "Lifting Veil..."
        }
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
            Task { [weak self] in
                try? await Task.sleep(nanoseconds: 1_800_000_000)
                _ = await self?.fetchDurableFleet()
            }
        } else {
            loreenVeilOverrides.removeValue(forKey: targetKey)
            loreenOverrideTimestamps.removeValue(forKey: targetKey)
            rebuildDevices()
            WKInterfaceDevice.current().play(.failure)
        }
    }

    public func sendScreenDirector(module: String, targetKey: String) async {
        resetIdleDisconnectTimer()
        WKInterfaceDevice.current().play(.click)
        let cmdId = UUID().uuidString.lowercased()
        let cmd = WatchOrbitCommand(
            cmdId: cmdId,
            sourceDeviceKey: localDeviceKey,
            sourceDeviceName: localDisplayName,
            targetDeviceKey: targetKey,
            action: "screen_director",
            payload: ["module": module],
            issuedAtMs: Int64(Date().timeIntervalSince1970 * 1000),
            ttlMs: 15_000
        )
        let targetDev = devices.first(where: { $0.deviceKey == targetKey })
        let isWatchTarget = targetDev?.platform == "watchos" || targetDev?.platform == "wearos"
        if isWatchTarget {
            async let b: Bool = sendBroadcast(cmd)
            async let p = invokeRemoteDispatch(
                action: "screen_director",
                targetKey: targetKey,
                title: "Open \(module.capitalized)",
                body: "\(localDisplayName) → \(module.capitalized)",
                cmdId: cmdId,
                extra: ["module": module]
            )
            let (ok, pushRes) = await (b, p)
            if ok || (pushRes?.sent ?? 0) > 0 {
                statusBanner = "→ \(module.capitalized) ✓"
            } else {
                WKInterfaceDevice.current().play(.failure)
            }
        } else {
            let ok = await sendBroadcast(cmd)
            if ok {
                statusBanner = "→ \(module.capitalized) ✓"
            } else {
                WKInterfaceDevice.current().play(.failure)
            }
        }
    }

    public func sendQuickDrop(text: String, targetKey: String?) async {
        let trimmed = text.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmed.isEmpty else { return }
        resetIdleDisconnectTimer()
        WKInterfaceDevice.current().play(.click)
        statusBanner = "Sending drop..."

        let target = targetKey ?? "all"
        let dropId = UUID().uuidString.lowercased()
        let isUrl = trimmed.lowercased().hasPrefix("http://") || trimmed.lowercased().hasPrefix("https://")
        let dropType = isUrl ? "link" : "quick_note"
        var payload: [String: String] = [
            "drop_type": dropType,
            "drop_id": dropId
        ]
        if isUrl {
            payload["url"] = trimmed
        } else {
            payload["text"] = trimmed
        }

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
        let notifTitle = "\(isUrl ? "Link Drop" : "Quick Note") · \(localDisplayName)"
        let notifBody = trimmed.count > 240 ? String(trimmed.prefix(239)) + "…" : trimmed
        var pushExtra: [String: String] = [
            "drop_id": dropId,
            "drop_type": dropType
        ]
        if isUrl {
            pushExtra["url"] = trimmed
        } else {
            pushExtra["text"] = String(trimmed.prefix(400))
        }

        async let broadcastOk = sendBroadcast(cmd)
        async let dropTask: Void = insertDurableDrop(id: dropId, targetKey: targetKey, dropType: dropType, title: nil, url: isUrl ? trimmed : nil, text: isUrl ? nil : trimmed)
        async let pushTask = invokeRemoteDispatch(
            action: "wake_drop",
            targetKey: target,
            title: notifTitle,
            body: notifBody,
            cmdId: dropId,
            extra: pushExtra
        )
        let (ok, _, pushRes) = await (broadcastOk, dropTask, pushTask)
        let pushSent = pushRes?.sent ?? 0
        WKInterfaceDevice.current().play((ok || pushSent > 0) ? .success : .failure)
        if pushSent > 0 {
            statusBanner = "Drop sent (Push ✓)"
        } else if ok {
            statusBanner = "Drop sent ✓"
        }
    }

    public func consumeDrop(_ drop: WatchOrbitDrop) async {
        incomingDrops.removeAll { $0.id == drop.id }
        guard let userId = resolvedUserId(),
              let token = resolvedAccessToken() else { return }
        var comps = URLComponents(
            url: WatchSessionManager.shared.supabaseUrl.appendingPathComponent("rest/v1/orbit_drops"),
            resolvingAgainstBaseURL: false
        )
        comps?.queryItems = [
            URLQueryItem(name: "id", value: "eq.\(drop.id)"),
            URLQueryItem(name: "user_id", value: "eq.\(userId)")
        ]
        guard let url = comps?.url else { return }
        var req = URLRequest(url: url)
        req.httpMethod = "PATCH"
        req.timeoutInterval = 8
        req.setValue("Bearer \(token)", forHTTPHeaderField: "Authorization")
        req.setValue(WatchSessionManager.shared.supabaseAnonKey, forHTTPHeaderField: "apikey")
        req.setValue("application/json", forHTTPHeaderField: "Content-Type")
        req.httpBody = "{\"is_consumed\":true}".data(using: .utf8)
        _ = try? await httpSession.data(for: req)
    }

    public func handleIncomingPushDrop(
        dropId: String,
        sourceDeviceKey: String,
        sourceDeviceName: String,
        dropType: String,
        title: String?,
        body: String?,
        url: String?
    ) {
        guard sourceDeviceKey != localDeviceKey else { return }
        guard dropType != "file" else { return }
        if !incomingDrops.contains(where: { $0.id == dropId }) {
            let item = WatchOrbitDrop(
                id: dropId,
                sourceDeviceKey: sourceDeviceKey,
                sourceDeviceName: sourceDeviceName,
                targetDeviceKey: nil,
                dropType: dropType,
                title: title,
                url: url,
                contentText: body
            )
            incomingDrops.insert(item, at: 0)
            if incomingDrops.count > 12 {
                incomingDrops = Array(incomingDrops.prefix(12))
            }
            statusBanner = "\(sourceDeviceName): \(String(item.displayPreview.prefix(40)))"
        }
        Task { await fetchDurableDrops() }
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
        let cmdId = UUID().uuidString.lowercased()
        latestMuteCmdId[targetKey] = cmdId
        lastMuteTapAt[targetKey] = Date()
        if nextMuted {
            mutedDevices.insert(targetKey)
        } else {
            mutedDevices.remove(targetKey)
        }
        let ok = await sendVolumeInternal(
            muted: nextMuted ? "true" : "false",
            targetKey: targetKey,
            cmdIdOverride: cmdId
        )
        if !ok && latestMuteCmdId[targetKey] == cmdId {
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
    private func sendVolumeInternal(
        level: Int? = nil,
        delta: Int? = nil,
        muted: String? = nil,
        targetKey: String,
        cmdIdOverride: String? = nil
    ) async -> Bool {
        resetIdleDisconnectTimer()
        let cmdId = cmdIdOverride ?? UUID().uuidString.lowercased()
        if let muted = muted?.lowercased() {
            if cmdIdOverride == nil {
                latestMuteCmdId[targetKey] = cmdId
                lastMuteTapAt[targetKey] = Date()
            }
            if muted == "true" {
                mutedDevices.insert(targetKey)
            } else if muted == "false" {
                mutedDevices.remove(targetKey)
            }
        } else if (delta ?? 0) > 0 || (level ?? 0) > 0 {
            latestMuteCmdId[targetKey] = cmdId
            lastMuteTapAt[targetKey] = Date()
            mutedDevices.remove(targetKey)
        }

        if let lvl = level {
            let clamped = max(0, min(100, lvl))
            volumeOverrides[targetKey] = clamped
            volumeOverrideTimestamps[targetKey] = Date()
        }

        WKInterfaceDevice.current().play(.click)
        let isFastSocket = realtimeChannel?.status == .subscribed
        if !isFastSocket {
            statusBanner = muted == "true" ? "Muting..." : (muted == "false" ? "Unmuting..." : (delta != nil ? "Vol \(delta! >= 0 ? "+" : "")\(delta!)%..." : "Vol \(level ?? 0)%..."))
        }

        var payload: [String: String] = [:]
        if let level { payload["level"] = "\(max(0, min(100, level)))" }
        if let delta { payload["delta"] = "\(delta)" }
        if let muted, !muted.isEmpty { payload["muted"] = muted }
        let cmd = WatchOrbitCommand(
            cmdId: cmdId,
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
        if realtimeChannel?.status != .subscribed {
            statusBanner = "Media \(op)..."
        }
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
        if realtimeChannel?.status != .subscribed {
            statusBanner = "Slide \(direction)..."
        }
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
        if realtimeChannel?.status != .subscribed {
            statusBanner = "Locking device..."
        }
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
        if realtimeChannel?.status != .subscribed {
            statusBanner = "Shutter (\(op))..."
        }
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

    public func sendTorchToggle(mode: String = "toggle", targetKey: String) async {
        resetIdleDisconnectTimer()
        WKInterfaceDevice.current().play(.click)
        let cmd = WatchOrbitCommand(
            cmdId: UUID().uuidString.lowercased(),
            sourceDeviceKey: localDeviceKey,
            sourceDeviceName: localDisplayName,
            targetDeviceKey: targetKey,
            action: "torch_toggle",
            payload: ["mode": mode],
            issuedAtMs: Int64(Date().timeIntervalSince1970 * 1000),
            ttlMs: 10_000
        )
        let ok = await sendBroadcast(cmd)
        if ok {
            statusBanner = "Torch sent ✓"
        } else {
            WKInterfaceDevice.current().play(.failure)
        }
    }

    public func sendHapticNudge(label: String = "Ping", targetKey: String) async {
        resetIdleDisconnectTimer()
        WKInterfaceDevice.current().play(.click)
        let cmdId = UUID().uuidString.lowercased()
        let cmd = WatchOrbitCommand(
            cmdId: cmdId,
            sourceDeviceKey: localDeviceKey,
            sourceDeviceName: localDisplayName,
            targetDeviceKey: targetKey,
            action: "haptic_nudge",
            payload: ["label": label],
            issuedAtMs: Int64(Date().timeIntervalSince1970 * 1000),
            ttlMs: 15_000
        )
        async let b: Bool = sendBroadcast(cmd)
        async let p = invokeRemoteDispatch(
            action: "haptic_nudge",
            targetKey: targetKey,
            title: "Nudge · \(localDisplayName)",
            body: label,
            cmdId: cmdId
        )
        let (ok, pushRes) = await (b, p)
        let pushSent = pushRes?.sent ?? 0
        if pushSent > 0 {
            statusBanner = "Nudge sent (Push ✓)"
        } else if ok {
            statusBanner = "Nudge sent ✓"
        } else {
            WKInterfaceDevice.current().play(.failure)
        }
    }

    public func handleIncomingPushNudge(sourceDeviceName: String, label: String, cmdId: String) {
        guard !processedCmdSet.contains(cmdId) else { return }
        processedCmdSet.insert(cmdId)
        processedCmdOrder.append(cmdId)
        if processedCmdOrder.count > 50 {
            let removed = processedCmdOrder.removeFirst()
            processedCmdSet.remove(removed)
        }
        statusBanner = "Nudge: \(sourceDeviceName)"
        WKInterfaceDevice.current().play(.directionUp)
        Task { @MainActor in
            try? await Task.sleep(nanoseconds: 150_000_000)
            WKInterfaceDevice.current().play(.directionUp)
        }
    }

    @discardableResult
    public func applyRemoteScreenDirector(module: String, sourceDeviceName: String, cmdId: String) -> Bool {
        let mod = module.lowercased()
        let mapped: Int? = switch mod {
        case "dashboard", "home": 0
        case "bubbles": 1
        case "smokes": 2
        case "tagdos", "notes": 3
        case "pulse", "health": 4
        case "orbit", "hub": 5
        case "constellation", "mesh": 6
        case "about": 7
        default: nil
        }
        guard let mapped else { return false }
        if !processedCmdSet.contains(cmdId) {
            processedCmdSet.insert(cmdId)
            processedCmdOrder.append(cmdId)
            if processedCmdOrder.count > 50 {
                let removed = processedCmdOrder.removeFirst()
                processedCmdSet.remove(removed)
            }
        }
        pendingNavigateTab = mapped
        statusBanner = "\(sourceDeviceName) → \(mod)"
        WKInterfaceDevice.current().play(.click)
        return true
    }

    public func sendShortcutRun(name: String, targetKey: String) async {
        let trimmed = name.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmed.isEmpty else { return }
        resetIdleDisconnectTimer()
        WKInterfaceDevice.current().play(.click)
        let cmd = WatchOrbitCommand(
            cmdId: UUID().uuidString.lowercased(),
            sourceDeviceKey: localDeviceKey,
            sourceDeviceName: localDisplayName,
            targetDeviceKey: targetKey,
            action: "shortcut_run",
            payload: ["name": trimmed],
            issuedAtMs: Int64(Date().timeIntervalSince1970 * 1000),
            ttlMs: 15_000
        )
        let ok = await sendBroadcast(cmd)
        if ok {
            statusBanner = "\(trimmed) ✓"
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
            capabilities: WatchOrbitCapabilities(
                canBeam: false,
                canClipboard: false,
                canScreenDirector: false,
                canLoreenVeil: false,
                canVolume: false,
                canLock: false,
                canFindRing: true,
                canMedia: false,
                canSlides: false,
                canCameraShutter: false,
                loreenVeilActive: globalLoreenVeilOn,
                canTorch: false,
                canNudge: true,
                canShortcuts: false,
                canWatchDirector: true
            )
        )
    }

    private func sendBroadcast(_ cmd: WatchOrbitCommand) async -> Bool {
        lastCommandSentDate = Date()
        if cmd.targetDeviceKey != "all",
           cmd.targetDeviceKey != localDeviceKey,
           let dev = devices.first(where: { $0.deviceKey == cmd.targetDeviceKey }) {
            recordLastControlledDevice(dev)
        }

        if let ch = realtimeChannel, ch.status == .subscribed {
            do {
                try await ch.broadcast(event: "cmd", message: cmd)
                isConnected = true
                return true
            } catch {
                // Fall back to HTTPS REST broadcast
            }
        }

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
        req.networkServiceType = .responsiveData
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
        cmdId: String,
        extra: [String: String] = [:]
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
            let extra: [String: String]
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
                cmd_id: cmdId,
                extra: extra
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
            if data != lastCachedFleetData {
                lastCachedFleetData = data
                UserDefaults.standard.set(data, forKey: fleetCacheDefaultsKey)
            }
            dbRecords = rows
            rebuildDevices()
            return true
        } catch {
            statusBanner = "Mesh offline: \(String(error.localizedDescription.prefix(38)))"
            return false
        }
    }

    private func fetchDurableDrops(userIdOverride: String? = nil) async {
        guard let userId = userIdOverride ?? resolvedUserId(),
              let token = resolvedAccessToken() else {
            return
        }
        var comps = URLComponents(
            url: WatchSessionManager.shared.supabaseUrl.appendingPathComponent("rest/v1/orbit_drops"),
            resolvingAgainstBaseURL: false
        )
        comps?.queryItems = [
            URLQueryItem(name: "select", value: "id,source_device_key,source_device_name,target_device_key,drop_type,title,url,content_text"),
            URLQueryItem(name: "user_id", value: "eq.\(userId)"),
            URLQueryItem(name: "is_consumed", value: "eq.false"),
            URLQueryItem(name: "drop_type", value: "neq.file"),
            URLQueryItem(name: "order", value: "created_at.desc"),
            URLQueryItem(name: "limit", value: "10")
        ]
        guard let url = comps?.url else { return }
        var req = URLRequest(url: url)
        req.httpMethod = "GET"
        req.timeoutInterval = 8
        req.cachePolicy = .reloadIgnoringLocalCacheData
        req.setValue("Bearer \(token)", forHTTPHeaderField: "Authorization")
        req.setValue(WatchSessionManager.shared.supabaseAnonKey, forHTTPHeaderField: "apikey")
        req.setValue("application/json", forHTTPHeaderField: "Accept")
        guard let (data, resp) = try? await httpSession.data(for: req),
              let http = resp as? HTTPURLResponse,
              (200...299).contains(http.statusCode),
              let rows = try? JSONDecoder().decode([WatchOrbitDrop].self, from: data) else {
            return
        }
        let filtered = rows.filter { drop in
            drop.sourceDeviceKey != localDeviceKey
                && (drop.targetDeviceKey == nil || drop.targetDeviceKey == "all" || drop.targetDeviceKey == localDeviceKey)
                && !drop.displayPreview.isEmpty
        }
        for drop in filtered.reversed() where !incomingDrops.contains(where: { $0.id == drop.id }) {
            incomingDrops.insert(drop, at: 0)
        }
        if incomingDrops.count > 12 {
            incomingDrops = Array(incomingDrops.prefix(12))
        }
    }

    private func insertDurableDrop(id: String, targetKey: String?, dropType: String, title: String?, url: String?, text: String?) async {
        guard let userId = resolvedUserId(),
              let token = resolvedAccessToken() else {
            return
        }
        struct InsertRow: Encodable {
            let id: String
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
            id: id,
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

    private func handlePresenceAction(_ action: any PresenceAction) {
        let joins = ((try? action.decodeJoins(as: WatchOrbitPresencePayload.self, ignoreOtherTypes: true)) ?? [])
            .filter { !$0.deviceKey.isEmpty }
        let leaves = ((try? action.decodeLeaves(as: WatchOrbitPresencePayload.self, ignoreOtherTypes: true)) ?? [])
            .filter { !$0.deviceKey.isEmpty }

        let joinedKeys = Set(joins.map(\.deviceKey))
        for leave in leaves where leave.deviceKey != localDeviceKey && !joinedKeys.contains(leave.deviceKey) {
            livePresences.removeValue(forKey: leave.deviceKey)
        }
        for join in joins {
            livePresences[join.deviceKey] = join
            loreenVeilOverrides.removeValue(forKey: join.deviceKey)
            loreenOverrideTimestamps.removeValue(forKey: join.deviceKey)
        }
        livePresences[localDeviceKey] = buildPresencePayload()
        hasLivePresenceSnapshot = true
        isRealtimeLive = true
        rebuildDevices()
    }

    private func handleIncomingAck(_ raw: JSONObject) {
        let inner = (raw["cmd_id"] != nil && raw["device_key"] != nil) ? raw : (raw["payload"]?.objectValue ?? raw)
        guard let data = try? JSONEncoder().encode(inner),
              let ack = try? JSONDecoder().decode(WatchOrbitAck.self, from: data) else {
            return
        }
        guard ack.deviceKey != localDeviceKey else { return }

        if ack.ok {
            let msg = ack.message.lowercased()
            let canApplyMuteAck = latestMuteCmdId[ack.deviceKey] == ack.cmdId
                || (lastMuteTapAt[ack.deviceKey].map { Date().timeIntervalSince($0) >= 2.5 } ?? true)
            if canApplyMuteAck {
                if msg.contains("unmuted") {
                    mutedDevices.remove(ack.deviceKey)
                } else if msg.contains("muted") {
                    mutedDevices.insert(ack.deviceKey)
                }
            }
            if msg.hasPrefix("volume "),
               let numPart = msg.replacingOccurrences(of: "volume ", with: "").split(separator: "%").first,
               let parsedVol = Int(numPart.trimmingCharacters(in: .whitespaces)) {
                let clamped = max(0, min(100, parsedVol))
                volumeOverrides[ack.deviceKey] = clamped
                volumeOverrideTimestamps[ack.deviceKey] = Date()
                rebuildDevices()
            }
            if msg.contains("unveiled") || msg.contains("veil lifted") {
                loreenVeilOverrides[ack.deviceKey] = false
                loreenOverrideTimestamps[ack.deviceKey] = Date()
                livePresences[ack.deviceKey]?.loreenVeil = false
                rebuildDevices()
            } else if msg.contains("veiled") || msg.contains("veil enabled") {
                loreenVeilOverrides[ack.deviceKey] = true
                loreenOverrideTimestamps[ack.deviceKey] = Date()
                livePresences[ack.deviceKey]?.loreenVeil = true
                rebuildDevices()
            }
        }
        statusBanner = "\(ack.deviceName): \(ack.message)"
        if Date().timeIntervalSince(lastCommandSentDate) >= 1.5 {
            WKInterfaceDevice.current().play(.click)
        }
    }

    private func handleIncomingCommand(_ raw: JSONObject) async {
        let inner = (raw["cmd_id"] != nil || raw["action"] != nil) ? raw : (raw["payload"]?.objectValue ?? raw)
        guard let data = try? JSONEncoder().encode(inner),
              let cmd = try? JSONDecoder().decode(WatchOrbitCommand.self, from: data) else {
            return
        }
        let nowMs = Int64(Date().timeIntervalSince1970 * 1000)
        guard cmd.sourceDeviceKey != localDeviceKey else { return }
        guard cmd.targetDeviceKey == "all" || cmd.targetDeviceKey == localDeviceKey else { return }
        guard !processedCmdSet.contains(cmd.cmdId), (nowMs - cmd.issuedAtMs) <= cmd.ttlMs else { return }

        processedCmdSet.insert(cmd.cmdId)
        processedCmdOrder.append(cmd.cmdId)
        if processedCmdOrder.count > 50 {
            let removed = processedCmdOrder.removeFirst()
            processedCmdSet.remove(removed)
        }

        if cmd.action == "loreen_veil_set" {
            let enabled = (cmd.payload["enabled"] ?? "false").lowercased() == "true"
            globalLoreenVeilOn = enabled
            defaults.set(enabled, forKey: "loreen_veil_enabled")
            livePresences[localDeviceKey] = buildPresencePayload()
            rebuildDevices()
            if let ch = realtimeChannel {
                try? await ch.track(buildPresencePayload())
            }
            await sendBroadcastAck(for: cmd, ok: true, message: enabled ? "Veiled" : "Unveiled")
        } else if cmd.action == "find_ping" {
            triggerWristRingAlert(sourceDeviceName: cmd.sourceDeviceName)
            await sendBroadcastAck(for: cmd, ok: true, message: "Ringing Watch")
        } else if cmd.action == "synced_breathing" {
            let active = (cmd.payload["active"] ?? "false").lowercased() == "true"
            if active {
                let dur = Int(cmd.payload["duration_sec"] ?? "64") ?? 64
                startLocalBreathingCadence(durationSec: dur)
                statusBanner = "Breath: \(cmd.sourceDeviceName)"
            } else {
                stopLocalBreathing()
            }
            await sendBroadcastAck(for: cmd, ok: true, message: active ? "Breathing synced" : "Breathing stopped")
        } else if cmd.action == "screen_director" {
            let mod = (cmd.payload["module"] ?? "").lowercased()
            let switched = applyRemoteScreenDirector(module: mod, sourceDeviceName: cmd.sourceDeviceName, cmdId: cmd.cmdId)
            await sendBroadcastAck(for: cmd, ok: switched, message: switched ? "Switched to \(mod)" : "Unsupported on watch")
        } else if cmd.action == "haptic_nudge" {
            handleIncomingPushNudge(sourceDeviceName: cmd.sourceDeviceName, label: cmd.payload["label"] ?? "Ping", cmdId: cmd.cmdId)
            await sendBroadcastAck(for: cmd, ok: true, message: "Nudged")
        } else if cmd.action == "orbit_drop" {
            let dropType = cmd.payload["drop_type"] ?? "quick_note"
            guard dropType != "file" else { return }
            let dropId = cmd.payload["drop_id"] ?? UUID().uuidString.lowercased()
            let item = WatchOrbitDrop(
                id: dropId,
                sourceDeviceKey: cmd.sourceDeviceKey,
                sourceDeviceName: cmd.sourceDeviceName,
                targetDeviceKey: cmd.targetDeviceKey == "all" ? nil : cmd.targetDeviceKey,
                dropType: dropType,
                title: cmd.payload["title"],
                url: cmd.payload["url"],
                contentText: cmd.payload["text"]
            )
            if !incomingDrops.contains(where: { $0.id == item.id }) && !item.displayPreview.isEmpty {
                incomingDrops.insert(item, at: 0)
                if incomingDrops.count > 12 {
                    incomingDrops = Array(incomingDrops.prefix(12))
                }
            }
            WKInterfaceDevice.current().play(.notification)
            statusBanner = "\(cmd.sourceDeviceName): \(String(item.displayPreview.prefix(40)))"
            await sendBroadcastAck(for: cmd, ok: true, message: "Drop received")
        }
    }

    private func sendBroadcastAck(for cmd: WatchOrbitCommand, ok: Bool, message: String) async {
        let ack = WatchOrbitAck(
            cmdId: cmd.cmdId,
            deviceKey: localDeviceKey,
            deviceName: localDisplayName,
            ok: ok,
            message: message
        )
        if let ch = realtimeChannel {
            try? await ch.broadcast(event: "ack", message: ack)
        }
    }

    private func rebuildDevices() {
        let now = Date()
        var merged: [String: WatchOrbitDevice] = [:]

        for r in dbRecords where r.isActive {
            let isLocal = r.deviceKey == localDeviceKey
            let seenDate = Self.parseIsoDate(r.lastSeenAt)
            let isRecentlySeen = seenDate.map { now.timeIntervalSince($0) <= 600 } ?? false
            let online = isLocal || (!hasLivePresenceSnapshot && r.lastState != "offline" && isRecentlySeen)
            let state = isLocal ? "active" : (online ? r.lastState : "offline")
            let dbVeil = r.capabilities?.loreenVeilActive ?? false
            let hasFreshOverride = loreenOverrideTimestamps[r.deviceKey].map { now.timeIntervalSince($0) < 10 } ?? false
            let resolvedVeil = isLocal ? globalLoreenVeilOn : (hasFreshOverride ? (loreenVeilOverrides[r.deviceKey] ?? dbVeil) : dbVeil)
            let dbVol = r.capabilities?.volumePct
            let hasFreshVolOverride = volumeOverrideTimestamps[r.deviceKey].map { now.timeIntervalSince($0) < 10 } ?? false
            let resolvedVol = hasFreshVolOverride ? (volumeOverrides[r.deviceKey] ?? dbVol) : dbVol
            let resolvedMuted = r.capabilities?.isMuted
            if !isLocal,
               let remoteMuted = resolvedMuted,
               (lastMuteTapAt[r.deviceKey].map { now.timeIntervalSince($0) >= 2.5 } ?? true) {
                if remoteMuted {
                    mutedDevices.insert(r.deviceKey)
                } else {
                    mutedDevices.remove(r.deviceKey)
                }
            }
            merged[r.deviceKey] = WatchOrbitDevice(
                deviceKey: r.deviceKey,
                displayName: r.displayName,
                platform: r.platform,
                state: state,
                batteryPct: r.lastBatteryPct,
                batteryState: r.lastBatteryState ?? "unknown",
                activeModule: r.lastActiveModule,
                handoffTitle: nil,
                loreenVeil: resolvedVeil,
                volumePct: resolvedVol,
                isMuted: resolvedMuted,
                torchOn: r.capabilities?.torchOn,
                capabilities: r.capabilities ?? WatchOrbitCapabilities(),
                isLocal: isLocal,
                isOnline: online
            )
        }

        for (key, p) in livePresences {
            let dk = p.deviceKey.isEmpty ? key : p.deviceKey
            let isLocal = dk == localDeviceKey
            let existing = merged[dk]
            let online = isLocal || p.state != "offline"
            let state = isLocal ? "active" : p.state
            let hasFreshOverride = loreenOverrideTimestamps[dk].map { now.timeIntervalSince($0) < 10 } ?? false
            let resolvedVeil = isLocal ? globalLoreenVeilOn : (hasFreshOverride ? (loreenVeilOverrides[dk] ?? p.loreenVeil) : p.loreenVeil)
            let liveVol = p.capabilities.volumePct ?? existing?.volumePct
            let hasFreshVolOverride = volumeOverrideTimestamps[dk].map { now.timeIntervalSince($0) < 10 } ?? false
            let resolvedVol = hasFreshVolOverride ? (volumeOverrides[dk] ?? liveVol) : liveVol
            let resolvedMuted = p.capabilities.isMuted ?? existing?.isMuted
            if !isLocal,
               let remoteMuted = resolvedMuted,
               (lastMuteTapAt[dk].map { now.timeIntervalSince($0) >= 2.5 } ?? true) {
                if remoteMuted {
                    mutedDevices.insert(dk)
                } else {
                    mutedDevices.remove(dk)
                }
            }
            merged[dk] = WatchOrbitDevice(
                deviceKey: dk,
                displayName: p.displayName.isEmpty ? (existing?.displayName ?? "Orbit Device") : p.displayName,
                platform: p.platform.isEmpty ? (existing?.platform ?? "ios") : p.platform,
                state: state,
                batteryPct: p.batteryPct ?? existing?.batteryPct,
                batteryState: p.batteryState == "unknown" ? (existing?.batteryState ?? "unknown") : p.batteryState,
                activeModule: p.activeModule ?? existing?.activeModule,
                handoffTitle: p.handoff?.title,
                nowPlaying: p.nowPlaying,
                loreenVeil: resolvedVeil,
                volumePct: resolvedVol,
                isMuted: resolvedMuted,
                torchOn: p.capabilities.torchOn ?? existing?.torchOn,
                capabilities: p.capabilities,
                isLocal: isLocal,
                isOnline: online
            )
        }

        if merged[localDeviceKey] == nil {
            let p = buildPresencePayload()
            merged[localDeviceKey] = WatchOrbitDevice(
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
        }

        let sorted = merged.values.sorted { lhs, rhs in
            if lhs.isLocal != rhs.isLocal { return lhs.isLocal }
            if lhs.isOnline != rhs.isOnline { return lhs.isOnline }
            if lhs.state == "active" && rhs.state != "active" { return true }
            if rhs.state == "active" && lhs.state != "active" { return false }
            return lhs.displayName < rhs.displayName
        }
        if devices != sorted {
            devices = sorted
        }
        if now.timeIntervalSince(lastManualGlobalVeilDate) >= 8 {
            let onlineNonWatch = sorted.filter { !$0.isLocal && $0.isOnline && $0.platform != "watchos" && $0.platform != "wearos" }
            if !onlineNonWatch.isEmpty {
                let fleetAllVeiled = onlineNonWatch.allSatisfy(\.loreenVeil)
                if globalLoreenVeilOn != fleetAllVeiled {
                    globalLoreenVeilOn = fleetAllVeiled
                    defaults.set(fleetAllVeiled, forKey: "loreen_veil_enabled")
                }
            }
        }
    }

    public func selectActiveMediaDevice(preferredDeviceKey: String? = nil) -> WatchOrbitDevice? {
        let active = devices.filter { $0.isOnline && ($0.nowPlaying?.hasContent == true) }
        guard !active.isEmpty else { return nil }
        if let pref = preferredDeviceKey, !pref.isEmpty,
           let match = active.first(where: { $0.deviceKey.caseInsensitiveCompare(pref) == .orderedSame }) {
            return match
        }
        return active.sorted { lhs, rhs in
            let lp = lhs.nowPlaying?.isPlaying ?? false
            let rp = rhs.nowPlaying?.isPlaying ?? false
            if lp != rp { return lp }
            let lt = lhs.nowPlaying?.updatedAtMs ?? 0
            let rt = rhs.nowPlaying?.updatedAtMs ?? 0
            if lt != rt { return lt > rt }
            return lhs.displayName < rhs.displayName
        }.first
    }
}
