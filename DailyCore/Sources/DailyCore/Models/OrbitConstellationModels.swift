import Foundation
#if canImport(CryptoKit)
import CryptoKit
#endif

// MARK: - Notifications

public extension Notification.Name {
    static let orbitConstellationNavigate = Notification.Name("com.intellidream.daily.orbitConstellationNavigate")
    static let orbitConstellationDropReceived = Notification.Name("com.intellidream.daily.orbitConstellationDropReceived")
    static let orbitConstellationLoreenChanged = Notification.Name("com.intellidream.daily.orbitConstellationLoreenChanged")
    static let orbitConstellationFindPingReceived = Notification.Name("com.intellidream.daily.orbitConstellationFindPingReceived")
    static let orbitConstellationFindRingStopped = Notification.Name("com.intellidream.daily.orbitConstellationFindRingStopped")
    static let orbitConstellationCameraInviteReceived = Notification.Name("com.intellidream.daily.orbitConstellationCameraInviteReceived")
    static let orbitConstellationCameraInviteCleared = Notification.Name("com.intellidream.daily.orbitConstellationCameraInviteCleared")
}

public struct OrbitFindRingAlert: Identifiable, Hashable, Sendable {
    public let id: String
    public let sourceDeviceKey: String
    public let sourceDeviceName: String
    public let startedAt: Date

    public init(id: String, sourceDeviceKey: String, sourceDeviceName: String, startedAt: Date = Date()) {
        self.id = id
        self.sourceDeviceKey = sourceDeviceKey
        self.sourceDeviceName = sourceDeviceName
        self.startedAt = startedAt
    }
}

public enum OrbitBatteryGuardianEvent: String, Codable, Sendable {
    case lowBattery = "low_battery"
    case chargedFull = "charged_full"
}

public struct OrbitBatteryGuardianState: Hashable, Sendable {
    public var lowAlertSent: Bool
    public var fullAlertSent: Bool
    public var lastSentAt: Date

    public init(lowAlertSent: Bool = false, fullAlertSent: Bool = false, lastSentAt: Date = .distantPast) {
        self.lowAlertSent = lowAlertSent
        self.fullAlertSent = fullAlertSent
        self.lastSentAt = lastSentAt
    }
}

public struct OrbitSyncedBreathingSession: Identifiable, Hashable, Sendable {
    public let id: String
    public let sourceDeviceName: String
    public let label: String
    public let durationSec: Int
    public let startedAt: Date

    public init(
        id: String,
        sourceDeviceName: String,
        label: String,
        durationSec: Int,
        startedAt: Date = Date()
    ) {
        self.id = id
        self.sourceDeviceName = sourceDeviceName
        self.label = label
        self.durationSec = durationSec
        self.startedAt = startedAt
    }
}

public struct OrbitAiOffloadResult: Identifiable, Hashable, Sendable {
    public let id: String
    public let requestCmdId: String
    public let sourceDeviceName: String
    public let engine: String
    public let text: String
    public let latencyMs: Int
    public let receivedAt: Date

    public init(
        id: String = UUID().uuidString.lowercased(),
        requestCmdId: String,
        sourceDeviceName: String,
        engine: String,
        text: String,
        latencyMs: Int = 0,
        receivedAt: Date = Date()
    ) {
        self.id = id
        self.requestCmdId = requestCmdId
        self.sourceDeviceName = sourceDeviceName
        self.engine = engine
        self.text = text
        self.latencyMs = latencyMs
        self.receivedAt = receivedAt
    }
}

public struct OrbitCameraShutterRequest: Identifiable, Hashable, Sendable {
    public let id: String
    public let sourceDeviceKey: String
    public let sourceDeviceName: String
    public let op: String
    public let delaySec: Int
    public let receivedAt: Date

    public init(
        id: String = UUID().uuidString.lowercased(),
        sourceDeviceKey: String,
        sourceDeviceName: String,
        op: String = "snap",
        delaySec: Int = 0,
        receivedAt: Date = Date()
    ) {
        self.id = id
        self.sourceDeviceKey = sourceDeviceKey
        self.sourceDeviceName = sourceDeviceName
        self.op = op
        self.delaySec = delaySec
        self.receivedAt = receivedAt
    }
}

public struct OrbitCameraShareInvite: Identifiable, Hashable, Sendable {
    public var id: String { sessionId }
    public let sessionId: String
    public let cameraToken: String
    public let sourceDeviceKey: String
    public let sourceDeviceName: String
    public let sourcePlatform: OrbitDevicePlatform
    public let facing: String
    public let availableZooms: [Double]
    public let receivedAt: Date

    public init(
        sessionId: String,
        cameraToken: String,
        sourceDeviceKey: String,
        sourceDeviceName: String,
        sourcePlatform: OrbitDevicePlatform = .ios,
        facing: String = "back",
        availableZooms: [Double] = [1.0, 2.0],
        receivedAt: Date = Date()
    ) {
        self.sessionId = sessionId
        self.cameraToken = cameraToken
        self.sourceDeviceKey = sourceDeviceKey
        self.sourceDeviceName = sourceDeviceName
        self.sourcePlatform = sourcePlatform
        self.facing = facing
        self.availableZooms = availableZooms
        self.receivedAt = receivedAt
    }
}

public struct OrbitCameraStreamSession: Identifiable, Hashable, Sendable {
    public var id: String { sessionId }
    public let sessionId: String
    public let cameraToken: String
    public let deviceKey: String
    public let deviceName: String
    public let platform: OrbitDevicePlatform
    public var facing: String
    public var zoom: Double
    public var availableZooms: [Double]
    public var torchOn: Bool
    public var isRecording: Bool
    public var recStartedAtMs: Int64?
    public var fps: Int
    public var isConnected: Bool
    public var statusText: String

    public init(
        sessionId: String,
        cameraToken: String,
        deviceKey: String,
        deviceName: String,
        platform: OrbitDevicePlatform,
        facing: String = "back",
        zoom: Double = 1.0,
        availableZooms: [Double] = [1.0, 2.0],
        torchOn: Bool = false,
        isRecording: Bool = false,
        recStartedAtMs: Int64? = nil,
        fps: Int = 0,
        isConnected: Bool = false,
        statusText: String = "Connecting LAN..."
    ) {
        self.sessionId = sessionId
        self.cameraToken = cameraToken
        self.deviceKey = deviceKey
        self.deviceName = deviceName
        self.platform = platform
        self.facing = facing
        self.zoom = zoom
        self.availableZooms = availableZooms
        self.torchOn = torchOn
        self.isRecording = isRecording
        self.recStartedAtMs = recStartedAtMs
        self.fps = fps
        self.isConnected = isConnected
        self.statusText = statusText
    }
}

public struct OrbitCameraShareControlRequest: Identifiable, Hashable, Sendable {
    public let id: String
    public let sessionId: String
    public let sourceDeviceKey: String
    public let sourceDeviceName: String
    public let cmd: String
    public let value: String?
    public let syncTsMs: Int64?

    public init(
        id: String = UUID().uuidString.lowercased(),
        sessionId: String,
        sourceDeviceKey: String,
        sourceDeviceName: String,
        cmd: String,
        value: String? = nil,
        syncTsMs: Int64? = nil
    ) {
        self.id = id
        self.sessionId = sessionId
        self.sourceDeviceKey = sourceDeviceKey
        self.sourceDeviceName = sourceDeviceName
        self.cmd = cmd
        self.value = value
        self.syncTsMs = syncTsMs
    }
}

public struct OrbitCameraShareSenderEvent: Identifiable, Hashable, Sendable {
    public let id: String
    public let sessionId: String
    public let op: String
    public let peerDeviceKey: String
    public let peerDeviceName: String

    public init(
        id: String = UUID().uuidString.lowercased(),
        sessionId: String,
        op: String,
        peerDeviceKey: String,
        peerDeviceName: String
    ) {
        self.id = id
        self.sessionId = sessionId
        self.op = op
        self.peerDeviceKey = peerDeviceKey
        self.peerDeviceName = peerDeviceName
    }
}

// MARK: - Canonical Platform & State Enums

public enum OrbitDevicePlatform: String, Codable, Sendable, CaseIterable {
    case ios
    case android
    case macos
    case windows
    case watchos
    case wearos
    case linux

    public init(from decoder: Decoder) throws {
        let container = try decoder.singleValueContainer()
        let raw = (try? container.decode(String.self))?.trimmingCharacters(in: .whitespacesAndNewlines).lowercased() ?? ""
        self = OrbitDevicePlatform(rawValue: raw) ?? .windows
    }

    public var displayLabel: String {
        switch self {
        case .ios: return "iOS"
        case .android: return "Android"
        case .macos: return "macOS"
        case .windows: return "Windows 11"
        case .watchos: return "watchOS"
        case .wearos: return "Wear OS"
        case .linux: return "Linux"
        }
    }

    public var sfSymbolName: String {
        switch self {
        case .ios: return "iphone"
        case .android: return "smartphone"
        case .macos: return "laptopcomputer"
        case .windows: return "pc"
        case .watchos: return "applewatch"
        case .wearos: return "watch.analog"
        case .linux: return "desktopcomputer"
        }
    }
}

public enum OrbitDeviceFormFactor: String, Codable, Sendable, CaseIterable {
    case phone
    case foldable
    case desktop
    case watch
}

public enum OrbitActivityState: String, Codable, Sendable, CaseIterable {
    case active
    case idle
    case locked
    case background
    case offline

    public var displayLabel: String {
        switch self {
        case .active: return "Active"
        case .idle: return "Idle"
        case .locked: return "Locked"
        case .background: return "Standby"
        case .offline: return "Offline"
        }
    }

    public var isOnlineInConstellation: Bool {
        self != .offline
    }
}

public enum OrbitBatteryState: String, Codable, Sendable, CaseIterable {
    case charging
    case full
    case unplugged
    case unknown
}

// MARK: - Capabilities & Handoff Context

public struct OrbitDeviceCapabilities: Codable, Hashable, Sendable {
    public var canBeam: Bool
    public var canClipboard: Bool
    public var canScreenDirector: Bool
    public var canLoreenVeil: Bool
    public var canVolume: Bool
    public var canLock: Bool
    public var canFindRing: Bool
    public var canMedia: Bool
    public var canSlides: Bool
    public var canAiOffload: Bool
    public var canCameraShutter: Bool
    public var loreenVeilActive: Bool
    public var volumePct: Int?
    public var isMuted: Bool?
    public var canTorch: Bool
    public var torchOn: Bool?
    public var canNudge: Bool
    public var canShortcuts: Bool
    public var canWatchDirector: Bool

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
        case canAiOffload = "can_ai_offload"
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
        canBeam: Bool = true,
        canClipboard: Bool = true,
        canScreenDirector: Bool = true,
        canLoreenVeil: Bool = true,
        canVolume: Bool = false,
        canLock: Bool = false,
        canFindRing: Bool = true,
        canMedia: Bool = false,
        canSlides: Bool = false,
        canAiOffload: Bool = false,
        canCameraShutter: Bool = false,
        loreenVeilActive: Bool = false,
        volumePct: Int? = nil,
        isMuted: Bool? = nil,
        canTorch: Bool = false,
        torchOn: Bool? = nil,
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
        self.canAiOffload = canAiOffload
        self.canCameraShutter = canCameraShutter
        self.loreenVeilActive = loreenVeilActive
        self.volumePct = volumePct
        self.isMuted = isMuted
        self.canTorch = canTorch
        self.torchOn = torchOn
        self.canNudge = canNudge
        self.canShortcuts = canShortcuts
        self.canWatchDirector = canWatchDirector
    }

    public init(from decoder: Decoder) throws {
        let c = try decoder.container(keyedBy: CodingKeys.self)
        canBeam = try c.decodeIfPresent(Bool.self, forKey: .canBeam) ?? true
        canClipboard = try c.decodeIfPresent(Bool.self, forKey: .canClipboard) ?? true
        canScreenDirector = try c.decodeIfPresent(Bool.self, forKey: .canScreenDirector) ?? true
        canLoreenVeil = try c.decodeIfPresent(Bool.self, forKey: .canLoreenVeil) ?? true
        canVolume = try c.decodeIfPresent(Bool.self, forKey: .canVolume) ?? false
        canLock = try c.decodeIfPresent(Bool.self, forKey: .canLock) ?? false
        canFindRing = try c.decodeIfPresent(Bool.self, forKey: .canFindRing) ?? true
        canMedia = try c.decodeIfPresent(Bool.self, forKey: .canMedia) ?? false
        canSlides = try c.decodeIfPresent(Bool.self, forKey: .canSlides) ?? false
        canAiOffload = try c.decodeIfPresent(Bool.self, forKey: .canAiOffload) ?? false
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

public struct OrbitHandoffContext: Codable, Hashable, Sendable {
    public var type: String
    public var title: String
    public var url: String?

    public init(type: String = "prism_tab", title: String, url: String? = nil) {
        self.type = type
        self.title = title
        self.url = url
    }
}

public struct OrbitNowPlaying: Codable, Hashable, Sendable {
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
        title: String,
        artist: String? = nil,
        app: String? = nil,
        status: String = "playing",
        updatedAtMs: Int64 = Int64(Date().timeIntervalSince1970 * 1000)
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
        updatedAtMs = try c.decodeIfPresent(Int64.self, forKey: .updatedAtMs) ?? 0
    }

    public var isPlaying: Bool {
        status.lowercased() == "playing"
    }

    public var hasContent: Bool {
        !title.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty
    }

    public var displayLine: String {
        let t = title.trimmingCharacters(in: .whitespacesAndNewlines)
        if let a = artist?.trimmingCharacters(in: .whitespacesAndNewlines), !a.isEmpty {
            return "\(t) — \(a)"
        }
        return t
    }
}

// MARK: - Realtime Presence Wire Payload

public struct OrbitPresencePayload: Codable, Hashable, Sendable {
    public var deviceKey: String
    public var displayName: String
    public var platform: OrbitDevicePlatform
    public var formFactor: OrbitDeviceFormFactor
    public var state: OrbitActivityState
    public var batteryPct: Int?
    public var batteryState: OrbitBatteryState
    public var activeModule: String?
    public var handoff: OrbitHandoffContext?
    public var nowPlaying: OrbitNowPlaying?
    public var loreenVeil: Bool
    public var lastInteractionMs: Int64
    public var capabilities: OrbitDeviceCapabilities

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
        displayName: String,
        platform: OrbitDevicePlatform,
        formFactor: OrbitDeviceFormFactor,
        state: OrbitActivityState,
        batteryPct: Int? = nil,
        batteryState: OrbitBatteryState = .unknown,
        activeModule: String? = nil,
        handoff: OrbitHandoffContext? = nil,
        nowPlaying: OrbitNowPlaying? = nil,
        loreenVeil: Bool = false,
        lastInteractionMs: Int64 = Int64(Date().timeIntervalSince1970 * 1000),
        capabilities: OrbitDeviceCapabilities = OrbitDeviceCapabilities()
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
        deviceKey = try c.decode(String.self, forKey: .deviceKey)
        displayName = try c.decodeIfPresent(String.self, forKey: .displayName) ?? "Orbit Device"
        platform = try c.decodeIfPresent(OrbitDevicePlatform.self, forKey: .platform) ?? .ios
        formFactor = try c.decodeIfPresent(OrbitDeviceFormFactor.self, forKey: .formFactor) ?? .phone
        state = try c.decodeIfPresent(OrbitActivityState.self, forKey: .state) ?? .active
        batteryPct = try c.decodeIfPresent(Int.self, forKey: .batteryPct)
        batteryState = try c.decodeIfPresent(OrbitBatteryState.self, forKey: .batteryState) ?? .unknown
        activeModule = try c.decodeIfPresent(String.self, forKey: .activeModule)
        handoff = try c.decodeIfPresent(OrbitHandoffContext.self, forKey: .handoff)
        nowPlaying = try? c.decodeIfPresent(OrbitNowPlaying.self, forKey: .nowPlaying)
        loreenVeil = try c.decodeIfPresent(Bool.self, forKey: .loreenVeil) ?? false
        lastInteractionMs = try c.decodeIfPresent(Int64.self, forKey: .lastInteractionMs) ?? 0
        capabilities = try c.decodeIfPresent(OrbitDeviceCapabilities.self, forKey: .capabilities) ?? OrbitDeviceCapabilities()
    }
}

// MARK: - Supabase Durable Table Models

public struct OrbitDeviceRecord: Codable, Hashable, Sendable, Identifiable {
    public var id: UUID
    public var userId: String
    public var deviceKey: String
    public var displayName: String
    public var platform: OrbitDevicePlatform
    public var formFactor: OrbitDeviceFormFactor
    public var pushProvider: String
    public var pushToken: String?
    public var pushEnv: String
    public var apnsTopic: String?
    public var liveActivityToken: String?
    public var capabilities: OrbitDeviceCapabilities
    public var lastBatteryPct: Int?
    public var lastBatteryState: OrbitBatteryState?
    public var lastState: OrbitActivityState
    public var lastActiveModule: String?
    public var lastSeenAt: Date
    public var isActive: Bool

    enum CodingKeys: String, CodingKey {
        case id
        case userId = "user_id"
        case deviceKey = "device_key"
        case displayName = "display_name"
        case platform
        case formFactor = "form_factor"
        case pushProvider = "push_provider"
        case pushToken = "push_token"
        case pushEnv = "push_env"
        case apnsTopic = "apns_topic"
        case liveActivityToken = "live_activity_token"
        case capabilities
        case lastBatteryPct = "last_battery_pct"
        case lastBatteryState = "last_battery_state"
        case lastState = "last_state"
        case lastActiveModule = "last_active_module"
        case lastSeenAt = "last_seen_at"
        case isActive = "is_active"
    }

    public init(
        id: UUID = UUID(),
        userId: String,
        deviceKey: String,
        displayName: String,
        platform: OrbitDevicePlatform,
        formFactor: OrbitDeviceFormFactor,
        pushProvider: String = "none",
        pushToken: String? = nil,
        pushEnv: String = "production",
        apnsTopic: String? = nil,
        liveActivityToken: String? = nil,
        capabilities: OrbitDeviceCapabilities = OrbitDeviceCapabilities(),
        lastBatteryPct: Int? = nil,
        lastBatteryState: OrbitBatteryState? = nil,
        lastState: OrbitActivityState = .active,
        lastActiveModule: String? = nil,
        lastSeenAt: Date = Date(),
        isActive: Bool = true
    ) {
        self.id = id
        self.userId = userId
        self.deviceKey = deviceKey
        self.displayName = displayName
        self.platform = platform
        self.formFactor = formFactor
        self.pushProvider = pushProvider
        self.pushToken = pushToken
        self.pushEnv = pushEnv
        self.apnsTopic = apnsTopic
        self.liveActivityToken = liveActivityToken
        self.capabilities = capabilities
        self.lastBatteryPct = lastBatteryPct
        self.lastBatteryState = lastBatteryState
        self.lastState = lastState
        self.lastActiveModule = lastActiveModule
        self.lastSeenAt = lastSeenAt
        self.isActive = isActive
    }
}

public enum OrbitDropType: String, Codable, Sendable {
    case prismBeam = "prism_beam"
    case clipboardText = "clipboard_text"
    case link = "link"
    case quickNote = "quick_note"
    case file = "file"

    public var displayLabel: String {
        switch self {
        case .prismBeam: return "Prism Beam"
        case .clipboardText: return "Clipboard Drop"
        case .link: return "Link Drop"
        case .quickNote: return "Quick Note"
        case .file: return "File Drop"
        }
    }
}

public struct OrbitDropItem: Codable, Hashable, Sendable, Identifiable {
    public var id: UUID
    public var userId: String
    public var sourceDeviceKey: String
    public var sourceDeviceName: String
    public var targetDeviceKey: String?
    public var dropType: OrbitDropType
    public var title: String?
    public var url: String?
    public var contentText: String?
    public var fileName: String?
    public var fileSize: Int64?
    public var mimeType: String?
    public var storagePath: String?
    public var lanToken: String?
    public var transport: String?
    public var isConsumed: Bool
    public var createdAt: Date
    public var expiresAt: Date

    enum CodingKeys: String, CodingKey {
        case id
        case userId = "user_id"
        case sourceDeviceKey = "source_device_key"
        case sourceDeviceName = "source_device_name"
        case targetDeviceKey = "target_device_key"
        case dropType = "drop_type"
        case title
        case url
        case contentText = "content_text"
        case fileName = "file_name"
        case fileSize = "file_size"
        case mimeType = "mime_type"
        case storagePath = "storage_path"
        case lanToken = "lan_token"
        case transport
        case isConsumed = "is_consumed"
        case createdAt = "created_at"
        case expiresAt = "expires_at"
    }

    public init(
        id: UUID = UUID(),
        userId: String,
        sourceDeviceKey: String,
        sourceDeviceName: String,
        targetDeviceKey: String? = nil,
        dropType: OrbitDropType,
        title: String? = nil,
        url: String? = nil,
        contentText: String? = nil,
        fileName: String? = nil,
        fileSize: Int64? = nil,
        mimeType: String? = nil,
        storagePath: String? = nil,
        lanToken: String? = nil,
        transport: String? = nil,
        isConsumed: Bool = false,
        createdAt: Date = Date(),
        expiresAt: Date = Date().addingTimeInterval(86400)
    ) {
        self.id = id
        self.userId = userId
        self.sourceDeviceKey = sourceDeviceKey
        self.sourceDeviceName = sourceDeviceName
        self.targetDeviceKey = targetDeviceKey
        self.dropType = dropType
        self.title = title
        self.url = url
        self.contentText = contentText
        self.fileName = fileName
        self.fileSize = fileSize
        self.mimeType = mimeType
        self.storagePath = storagePath
        self.lanToken = lanToken
        self.transport = transport
        self.isConsumed = isConsumed
        self.createdAt = createdAt
        self.expiresAt = expiresAt
    }

    public var formattedFileSize: String {
        guard let bytes = fileSize, bytes > 0 else { return "0 B" }
        let bcf = ByteCountFormatter()
        bcf.allowedUnits = [.useBytes, .useKB, .useMB, .useGB]
        bcf.countStyle = .file
        return bcf.string(fromByteCount: bytes)
    }

    public var displayPreview: String {
        let genericTitles: Set<String> = ["Quick Drop", "Shared Link", "Watch Link", "Watch Drop", "Clipboard Drop", "Clipboard"]
        switch dropType {
        case .file:
            let name = fileName?.trimmingCharacters(in: .whitespacesAndNewlines)
                .nilIfEmpty ?? title?.trimmingCharacters(in: .whitespacesAndNewlines).nilIfEmpty ?? "File"
            let sizeStr = (fileSize ?? 0) > 0 ? " · \(formattedFileSize)" : ""
            let viaStr = transport == "lan" ? " · LAN" : (transport == "cloud" ? " · Cloud" : "")
            return "\(name)\(sizeStr)\(viaStr)"
        case .quickNote, .clipboardText:
            if let txt = contentText?.trimmingCharacters(in: .whitespacesAndNewlines), !txt.isEmpty {
                return txt
            }
            if let u = url?.trimmingCharacters(in: .whitespacesAndNewlines), !u.isEmpty {
                return u
            }
            return title?.trimmingCharacters(in: .whitespacesAndNewlines) ?? ""
        case .link, .prismBeam:
            let t = title?.trimmingCharacters(in: .whitespacesAndNewlines)
            let u = url?.trimmingCharacters(in: .whitespacesAndNewlines)
            if let t, !t.isEmpty, !genericTitles.contains(t), let u, !u.isEmpty, t != u {
                return "\(t) · \(u)"
            }
            if let u, !u.isEmpty { return u }
            if let txt = contentText?.trimmingCharacters(in: .whitespacesAndNewlines), !txt.isEmpty { return txt }
            return t ?? ""
        }
    }

    public var notificationTitle: String {
        let label = dropType == .file ? "File" : dropType.displayLabel
        return "\(label) · \(sourceDeviceName)"
    }

    public var notificationBody: String {
        let body = displayPreview.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !body.isEmpty else { return "New item from \(sourceDeviceName)" }
        return body.count > 240 ? String(body.prefix(239)) + "…" : body
    }
}

private extension String {
    var nilIfEmpty: String? {
        isEmpty ? nil : self
    }
}

// MARK: - Merged Fleet Device View Model

public struct OrbitConstellationDevice: Identifiable, Hashable, Sendable {
    public var id: String { deviceKey }
    public var deviceKey: String
    public var displayName: String
    public var platform: OrbitDevicePlatform
    public var formFactor: OrbitDeviceFormFactor
    public var state: OrbitActivityState
    public var batteryPct: Int?
    public var batteryState: OrbitBatteryState
    public var activeModule: String?
    public var handoff: OrbitHandoffContext?
    public var nowPlaying: OrbitNowPlaying?
    public var loreenVeil: Bool
    public var lastInteractionMs: Int64
    public var lastSeenAt: Date
    public var capabilities: OrbitDeviceCapabilities
    public var isLocalDevice: Bool
    public var isLiveConnected: Bool

    public var isOnline: Bool {
        isLiveConnected && state.isOnlineInConstellation
    }

    public var isActiveNow: Bool {
        isLiveConnected && state == .active
    }

    public var statusBadgeSymbol: String {
        switch state {
        case .active: return "circle.fill"
        case .idle: return "moon.fill"
        case .locked: return "lock.fill"
        case .background: return "dot.circle"
        case .offline: return "circle"
        }
    }
}

// MARK: - Broadcast Command Bus Wire Contracts

public enum OrbitRemoteAction: String, Codable, Sendable {
    case loreenVeilSet = "loreen_veil_set"
    case prismBeam = "prism_beam"
    case orbitDrop = "orbit_drop"
    case screenDirector = "screen_director"
    case syncedBreathing = "synced_breathing"
    case findPing = "find_ping"
    case volumeSet = "volume_set"
    case mediaToggle = "media_toggle"
    case lockDevice = "lock_device"
    case slideStep = "slide_step"
    case shortcutRun = "shortcut_run"
    case aiOffloadRequest = "ai_offload_request"
    case aiOffloadResult = "ai_offload_result"
    case cameraShutter = "camera_shutter"
    case torchToggle = "torch_toggle"
    case hapticNudge = "haptic_nudge"
    case cameraShare = "camera_share"
}

public struct OrbitRemoteCommand: Codable, Hashable, Sendable {
    public var cmdId: String
    public var sourceDeviceKey: String
    public var sourceDeviceName: String
    public var targetDeviceKey: String
    public var action: OrbitRemoteAction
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

    public init(
        cmdId: String = UUID().uuidString.lowercased(),
        sourceDeviceKey: String,
        sourceDeviceName: String,
        targetDeviceKey: String = "all",
        action: OrbitRemoteAction,
        payload: [String: String] = [:],
        issuedAtMs: Int64 = Int64(Date().timeIntervalSince1970 * 1000),
        ttlMs: Int64 = 15_000
    ) {
        self.cmdId = cmdId
        self.sourceDeviceKey = sourceDeviceKey
        self.sourceDeviceName = sourceDeviceName
        self.targetDeviceKey = targetDeviceKey
        self.action = action
        self.payload = payload
        self.issuedAtMs = issuedAtMs
        self.ttlMs = ttlMs
    }
}

public struct OrbitCommandAck: Codable, Hashable, Sendable {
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

    public init(
        cmdId: String,
        deviceKey: String,
        deviceName: String,
        ok: Bool,
        message: String
    ) {
        self.cmdId = cmdId
        self.deviceKey = deviceKey
        self.deviceName = deviceName
        self.ok = ok
        self.message = message
    }
}

// MARK: - Pure Deterministic Logic Engine (Unit-Testable)

public enum OrbitConstellationEngine {
    /// Validates whether an incoming command should execute on `localDeviceKey`.
    public static func shouldProcessCommand(
        _ command: OrbitRemoteCommand,
        localDeviceKey: String,
        nowMs: Int64,
        processedCmdIds: Set<String>
    ) -> Bool {
        // 1. Prevent echo-loop from self-originated broadcast
        if command.sourceDeviceKey == localDeviceKey {
            return false
        }
        // 2. Target filter ("all" or exact deviceKey)
        if command.targetDeviceKey != "all" && command.targetDeviceKey != localDeviceKey {
            return false
        }
        // 3. Deduplication guard
        if processedCmdIds.contains(command.cmdId) {
            return false
        }
        // 4. Strict TTL guard (prevent stale commands executing after wake)
        let ageMs = nowMs - command.issuedAtMs
        if ageMs > command.ttlMs || ageMs < -60_000 {
            return false
        }
        return true
    }

    /// Merges durable DB records with live Realtime Presence payloads.
    public static func mergeFleet(
        dbRecords: [OrbitDeviceRecord],
        livePresences: [String: OrbitPresencePayload],
        localDeviceKey: String
    ) -> [OrbitConstellationDevice] {
        var merged: [String: OrbitConstellationDevice] = [:]

        for record in dbRecords where record.isActive {
            merged[record.deviceKey] = OrbitConstellationDevice(
                deviceKey: record.deviceKey,
                displayName: record.displayName,
                platform: record.platform,
                formFactor: record.formFactor,
                state: record.deviceKey == localDeviceKey ? .active : .offline,
                batteryPct: record.lastBatteryPct,
                batteryState: record.lastBatteryState ?? .unknown,
                activeModule: record.lastActiveModule,
                handoff: nil,
                nowPlaying: nil,
                loreenVeil: record.capabilities.loreenVeilActive,
                lastInteractionMs: Int64(record.lastSeenAt.timeIntervalSince1970 * 1000),
                lastSeenAt: record.lastSeenAt,
                capabilities: record.capabilities,
                isLocalDevice: record.deviceKey == localDeviceKey,
                isLiveConnected: false
            )
        }

        for (key, presence) in livePresences {
            let deviceKey = presence.deviceKey.isEmpty ? key : presence.deviceKey
            let interactionDate = presence.lastInteractionMs > 0
                ? Date(timeIntervalSince1970: Double(presence.lastInteractionMs) / 1000.0)
                : Date()

            merged[deviceKey] = OrbitConstellationDevice(
                deviceKey: deviceKey,
                displayName: presence.displayName,
                platform: presence.platform,
                formFactor: presence.formFactor,
                state: presence.state,
                batteryPct: presence.batteryPct,
                batteryState: presence.batteryState,
                activeModule: presence.activeModule,
                handoff: presence.handoff,
                nowPlaying: presence.nowPlaying,
                loreenVeil: presence.loreenVeil,
                lastInteractionMs: presence.lastInteractionMs,
                lastSeenAt: interactionDate,
                capabilities: presence.capabilities,
                isLocalDevice: deviceKey == localDeviceKey,
                isLiveConnected: true
            )
        }

        return merged.values.sorted { lhs, rhs in
            if lhs.isLocalDevice != rhs.isLocalDevice {
                return lhs.isLocalDevice
            }
            if lhs.isOnline != rhs.isOnline {
                return lhs.isOnline
            }
            if lhs.state == .active && rhs.state != .active {
                return true
            }
            if rhs.state == .active && lhs.state != .active {
                return false
            }
            if lhs.lastInteractionMs != rhs.lastInteractionMs {
                return lhs.lastInteractionMs > rhs.lastInteractionMs
            }
            return lhs.deviceKey < rhs.deviceKey
        }
    }

    /// Applies a Phoenix Presence diff (`joins` + `leaves`) without dropping devices
    /// that simultaneously leave an old ref and join a new ref on heartbeat/update.
    public static func applyPresenceDiff(
        current: [String: OrbitPresencePayload],
        joins: [OrbitPresencePayload],
        leaves: [OrbitPresencePayload],
        localDeviceKey: String
    ) -> [String: OrbitPresencePayload] {
        let joinedKeys = Set(joins.map(\.deviceKey).filter { !$0.isEmpty })
        var next = current
        for leave in leaves where !leave.deviceKey.isEmpty && leave.deviceKey != localDeviceKey && !joinedKeys.contains(leave.deviceKey) {
            next.removeValue(forKey: leave.deviceKey)
        }
        for join in joins where !join.deviceKey.isEmpty {
            next[join.deviceKey] = join
        }
        return next
    }

    public static func selectActiveMediaDevice(
        from devices: [OrbitConstellationDevice],
        preferredDeviceKey: String? = nil
    ) -> OrbitConstellationDevice? {
        let active = devices.filter { $0.isOnline && ($0.nowPlaying?.hasContent == true) }
        guard !active.isEmpty else { return nil }

        if let preferredKey = preferredDeviceKey, !preferredKey.isEmpty,
           let preferred = active.first(where: { $0.deviceKey.caseInsensitiveCompare(preferredKey) == .orderedSame }) {
            return preferred
        }

        return active.sorted { lhs, rhs in
            let lp = lhs.nowPlaying?.isPlaying ?? false
            let rp = rhs.nowPlaying?.isPlaying ?? false
            if lp != rp { return lp }
            let lt = lhs.nowPlaying?.updatedAtMs ?? 0
            let rt = rhs.nowPlaying?.updatedAtMs ?? 0
            if lt != rt { return lt > rt }
            return lhs.isLocalDevice && !rhs.isLocalDevice
        }.first
    }

    /// Evaluates battery telemetry with hysteresis + 45-minute cooldown to prevent alert spam.
    public static func evaluateBatteryGuardian(
        pct: Int?,
        batteryState: OrbitBatteryState,
        state: OrbitBatteryGuardianState,
        now: Date = Date(),
        cooldownSeconds: TimeInterval = 2700
    ) -> (event: OrbitBatteryGuardianEvent?, nextState: OrbitBatteryGuardianState) {
        guard let pct else { return (nil, state) }
        var next = state

        // Reset hysteresis thresholds once battery recovers or unplugs
        if pct >= 25 || batteryState == .charging || batteryState == .full {
            next.lowAlertSent = false
        }
        if batteryState == .unplugged && pct <= 92 {
            next.fullAlertSent = false
        }

        let cooldownElapsed = now.timeIntervalSince(next.lastSentAt) >= cooldownSeconds
        if batteryState == .unplugged && pct <= 15 && !next.lowAlertSent && cooldownElapsed {
            next.lowAlertSent = true
            next.lastSentAt = now
            return (.lowBattery, next)
        }
        if (batteryState == .charging || batteryState == .full) && pct >= 99 && !next.fullAlertSent && cooldownElapsed {
            next.fullAlertSent = true
            next.lastSentAt = now
            return (.chargedFull, next)
        }
        return (nil, next)
    }

    /// Computes clamped system volume percentage (0...100) from absolute `level` or relative `delta`.
    public static func clampVolumePercent(level: Int?, delta: Int?, current: Int) -> Int {
        if let level {
            return max(0, min(100, level))
        }
        return max(0, min(100, current + (delta ?? 0)))
    }

    /// Selects the most recently active remote device offering a non-empty Handoff context.
    public static func selectHandoffCandidate(
        from devices: [OrbitConstellationDevice],
        localDeviceKey: String
    ) -> OrbitConstellationDevice? {
        devices
            .filter {
                $0.deviceKey != localDeviceKey
                && $0.isOnline
                && $0.handoff != nil
                && !($0.handoff?.title.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty ?? true)
            }
            .sorted { $0.lastInteractionMs > $1.lastInteractionMs }
            .first
    }

    /// Computes a deterministic 32-char hex auth token for same-account LAN Fast Lane peers.
    public static func computeLanAuthToken(userId: String) -> String {
        let input = "\(userId.trimmingCharacters(in: .whitespacesAndNewlines).lowercased()):orbit-lan-v1"
        #if canImport(CryptoKit)
        let digest = SHA256.hash(data: Data(input.utf8))
        return digest.map { String(format: "%02x", $0) }.joined().prefix(32).description
        #else
        var hash: UInt64 = 14695981039346656037
        for b in input.utf8 {
            hash ^= UInt64(b)
            hash &*= 1099511628211
        }
        return String(format: "%016llx%016llx", hash, ~hash)
        #endif
    }

    /// Trims and caps an AI Offload prompt to 600 characters so Realtime/LAN payloads remain lean.
    public static func sanitizeAiPrompt(_ raw: String) -> String {
        let trimmed = raw.trimmingCharacters(in: .whitespacesAndNewlines)
        guard trimmed.count > 600 else { return trimmed }
        return String(trimmed.prefix(600))
    }

    /// Produces a deterministic lowercase ASCII slug (max 24 chars, fallback `"cam"`) for OBS localhost URLs.
    public static func cameraFeedSlug(for displayName: String) -> String {
        let folded = displayName.folding(options: .diacriticInsensitive, locale: Locale(identifier: "en_US_POSIX"))
            .lowercased()
        var out = ""
        var prevDash = false
        for scalar in folded.unicodeScalars {
            let isAlnum = (scalar.value >= 97 && scalar.value <= 122) || (scalar.value >= 48 && scalar.value <= 57)
            if isAlnum {
                out.unicodeScalars.append(scalar)
                prevDash = false
            } else if !out.isEmpty && !prevDash {
                out.append("-")
                prevDash = true
            }
            if out.count >= 24 { break }
        }
        while out.hasSuffix("-") { out.removeLast() }
        return out.isEmpty ? "cam" : out
    }

    public static func parseZoomOptions(_ raw: String?) -> [Double] {
        guard let raw, !raw.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty else {
            return [1.0, 2.0]
        }
        let parsed = raw.split(separator: ",")
            .compactMap { Double($0.trimmingCharacters(in: .whitespacesAndNewlines)) }
            .filter { $0 >= 0.4 && $0 <= 10.0 }
        return parsed.isEmpty ? [1.0] : parsed
    }

    public static func formatZoomLabel(_ factor: Double) -> String {
        let rounded = (factor * 10.0).rounded() / 10.0
        if abs(rounded - rounded.rounded()) < 0.05 {
            return "\(Int(rounded.rounded()))x"
        }
        return String(format: "%.1fx", rounded)
    }
}
