import Foundation

// MARK: - Core Enums

public enum FeedbackKind: String, Codable, CaseIterable, Identifiable, Sendable {
    case bug
    case idea
    case ux
    case performance
    case question
    case other

    public var id: String { rawValue }

    public var displayName: String {
        switch self {
        case .bug: return "Bug"
        case .idea: return "Idea"
        case .ux: return "UX / Polish"
        case .performance: return "Performance"
        case .question: return "Question"
        case .other: return "Other"
        }
    }

    public var iconName: String {
        switch self {
        case .bug: return "ladybug.fill"
        case .idea: return "lightbulb.fill"
        case .ux: return "sparkles"
        case .performance: return "gauge.with.dots.needle.67percent"
        case .question: return "questionmark.circle.fill"
        case .other: return "ellipsis.bubble.fill"
        }
    }
}

public enum FeedbackModule: String, Codable, CaseIterable, Identifiable, Sendable {
    case dashboard
    case health
    case habits
    case finances
    case tagdos
    case prism
    case cosmos
    case news
    case weather
    case constellation
    case settings
    case watch
    case other

    public var id: String { rawValue }

    public var displayName: String {
        switch self {
        case .dashboard: return "Dashboard"
        case .health: return "Health & Sleep"
        case .habits: return "Habits"
        case .finances: return "Finances"
        case .tagdos: return "TagDoS"
        case .prism: return "Prism"
        case .cosmos: return "Cosmos"
        case .news: return "News"
        case .weather: return "Weather"
        case .constellation: return "Constellation"
        case .settings: return "Settings"
        case .watch: return "Watch"
        case .other: return "General"
        }
    }
}

public enum FeedbackPlatform: String, Codable, CaseIterable, Identifiable, Sendable {
    case ios
    case macos
    case android
    case winui
    case watchos
    case wearos
    case web
    case other

    public var id: String { rawValue }

    public var displayName: String {
        switch self {
        case .ios: return "iOS"
        case .macos: return "macOS"
        case .android: return "Android"
        case .winui: return "Windows 11"
        case .watchos: return "watchOS"
        case .wearos: return "Wear OS"
        case .web: return "Web"
        case .other: return "Other"
        }
    }

    public static var currentApplePlatform: FeedbackPlatform {
        #if os(macOS)
        return .macos
        #elseif os(watchOS)
        return .watchos
        #else
        return .ios
        #endif
    }
}

public enum FeedbackStatus: String, Codable, CaseIterable, Identifiable, Sendable {
    case new
    case triaged
    case planned
    case inProgress = "in_progress"
    case resolved
    case wontFix = "wont_fix"
    case duplicate

    public var id: String { rawValue }

    public var displayName: String {
        switch self {
        case .new: return "New"
        case .triaged: return "Triaged"
        case .planned: return "Planned"
        case .inProgress: return "In Progress"
        case .resolved: return "Resolved"
        case .wontFix: return "Won't Fix"
        case .duplicate: return "Duplicate"
        }
    }
}

public enum FeedbackSeverity: String, Codable, CaseIterable, Identifiable, Sendable {
    case low
    case medium
    case high
    case critical

    public var id: String { rawValue }

    public var displayName: String {
        rawValue.capitalized
    }
}

public enum FeedbackInputMethod: String, Codable, Sendable {
    case text
    case voiceStt = "voice_stt"
    case voiceHybrid = "voice_hybrid"
}

public enum FeedbackAttachmentKind: String, Codable, Sendable {
    case screenshot
    case image
    case audio
}

public enum ProposalStatus: String, Codable, CaseIterable, Identifiable, Sendable {
    case underReview = "under_review"
    case planned
    case inProgress = "in_progress"
    case shipped
    case declined

    public var id: String { rawValue }

    public var displayName: String {
        switch self {
        case .underReview: return "Under Review"
        case .planned: return "Planned"
        case .inProgress: return "In Progress"
        case .shipped: return "Shipped"
        case .declined: return "Declined"
        }
    }
}

// MARK: - Submission & Draft Models

public struct FeedbackAttachmentDraft: Identifiable, Sendable {
    public let id: UUID
    public let kind: FeedbackAttachmentKind
    public let data: Data
    public let thumbnailData: Data?
    public let mimeType: String
    public let width: Int?
    public let height: Int?
    public let durationSec: Double?
    public let isRedacted: Bool

    public init(
        id: UUID = UUID(),
        kind: FeedbackAttachmentKind,
        data: Data,
        thumbnailData: Data? = nil,
        mimeType: String,
        width: Int? = nil,
        height: Int? = nil,
        durationSec: Double? = nil,
        isRedacted: Bool = false
    ) {
        self.id = id
        self.kind = kind
        self.data = data
        self.thumbnailData = thumbnailData
        self.mimeType = mimeType
        self.width = width
        self.height = height
        self.durationSec = durationSec
        self.isRedacted = isRedacted
    }
}

public struct FeedbackSubmissionDraft: Sendable {
    public var kind: FeedbackKind
    public var module: FeedbackModule
    public var title: String
    public var body: String
    public var inputMethod: FeedbackInputMethod
    public var isAnonymous: Bool
    public var allowFollowup: Bool
    public var allowPublicPromotion: Bool
    public var aiConsent: Bool
    public var includeBasicContext: Bool
    public var includeDiagnostics: Bool
    public var attachments: [FeedbackAttachmentDraft]

    public init(
        kind: FeedbackKind = .bug,
        module: FeedbackModule = .dashboard,
        title: String = "",
        body: String = "",
        inputMethod: FeedbackInputMethod = .text,
        isAnonymous: Bool = false,
        allowFollowup: Bool = true,
        allowPublicPromotion: Bool = false,
        aiConsent: Bool = true,
        includeBasicContext: Bool = true,
        includeDiagnostics: Bool = false,
        attachments: [FeedbackAttachmentDraft] = []
    ) {
        self.kind = kind
        self.module = module
        self.title = title
        self.body = body
        self.inputMethod = inputMethod
        self.isAnonymous = isAnonymous
        self.allowFollowup = allowFollowup
        self.allowPublicPromotion = allowPublicPromotion
        self.aiConsent = aiConsent
        self.includeBasicContext = includeBasicContext
        self.includeDiagnostics = includeDiagnostics
        self.attachments = attachments
    }
}

public struct FeedbackSignedUpload: Codable, Sendable {
    public let attachmentId: String
    public let clientId: String
    public let kind: String
    public let storagePath: String
    public let signedUploadUrl: String
    public let token: String?
    public let thumbPath: String?
    public let thumbSignedUploadUrl: String?
    public let thumbToken: String?

    enum CodingKeys: String, CodingKey {
        case attachmentId = "attachment_id"
        case clientId = "client_id"
        case kind
        case storagePath = "storage_path"
        case signedUploadUrl = "signed_upload_url"
        case token
        case thumbPath = "thumb_path"
        case thumbSignedUploadUrl = "thumb_signed_upload_url"
        case thumbToken = "thumb_token"
    }
}

public struct FeedbackIngestResponse: Codable, Sendable {
    public let ok: Bool
    public let feedbackId: String
    public let status: String
    public let title: String
    public let aiEngine: String
    public let geminiConfigured: Bool
    public let aiSummary: String?
    public let aiTags: [String]
    public let aiSentiment: String?
    public let aiSuggestedSeverity: String?
    public let uploadUrls: [FeedbackSignedUpload]

    enum CodingKeys: String, CodingKey {
        case ok
        case feedbackId = "feedback_id"
        case status
        case title
        case aiEngine = "ai_engine"
        case geminiConfigured = "gemini_configured"
        case aiSummary = "ai_summary"
        case aiTags = "ai_tags"
        case aiSentiment = "ai_sentiment"
        case aiSuggestedSeverity = "ai_suggested_severity"
        case uploadUrls = "upload_urls"
    }
}

// MARK: - User-Facing Models

public struct MyFeedbackItem: Codable, Identifiable, Sendable {
    public let id: String
    public let createdAt: String
    public let updatedAt: String
    public let kind: String
    public let module: String
    public let platform: String
    public let title: String
    public let body: String
    public let inputMethod: String
    public let status: String
    public let severity: String
    public let publicReply: String?
    public let publicReplyAt: String?
    public let aiSummary: String?
    public let aiTags: [String]?
    public let linkedProposalId: String?

    enum CodingKeys: String, CodingKey {
        case id
        case createdAt = "created_at"
        case updatedAt = "updated_at"
        case kind
        case module
        case platform
        case title
        case body
        case inputMethod = "input_method"
        case status
        case severity
        case publicReply = "public_reply"
        case publicReplyAt = "public_reply_at"
        case aiSummary = "ai_summary"
        case aiTags = "ai_tags"
        case linkedProposalId = "linked_proposal_id"
    }

    public var feedbackStatus: FeedbackStatus {
        FeedbackStatus(rawValue: status) ?? .new
    }

    public var feedbackKind: FeedbackKind {
        FeedbackKind(rawValue: kind) ?? .other
    }

    public var feedbackModule: FeedbackModule {
        FeedbackModule(rawValue: module) ?? .other
    }
}

public struct FeatureProposal: Codable, Identifiable, Sendable {
    public let id: String
    public let title: String
    public let description: String
    public let module: String
    public let status: String
    public var voteCount: Int
    public let sourceFeedbackCount: Int?
    public let createdAt: String
    public let updatedAt: String
    public let shippedAt: String?
    public var hasUserVoted: Bool = false

    enum CodingKeys: String, CodingKey {
        case id
        case title
        case description
        case module
        case status
        case voteCount = "vote_count"
        case sourceFeedbackCount = "source_feedback_count"
        case createdAt = "created_at"
        case updatedAt = "updated_at"
        case shippedAt = "shipped_at"
    }

    public var proposalStatus: ProposalStatus {
        ProposalStatus(rawValue: status) ?? .underReview
    }

    public var feedbackModule: FeedbackModule {
        FeedbackModule(rawValue: module) ?? .other
    }
}

public struct FeatureProposalVoteRow: Codable, Sendable {
    public let proposalId: String

    enum CodingKeys: String, CodingKey {
        case proposalId = "proposal_id"
    }
}

public struct VoteToggleResponse: Codable, Sendable {
    public let proposalId: String
    public let voted: Bool
    public let voteCount: Int

    enum CodingKeys: String, CodingKey {
        case proposalId = "proposal_id"
        case voted
        case voteCount = "vote_count"
    }
}

// MARK: - Admin Models

public struct AdminFeedbackSummary: Codable, Identifiable, Sendable {
    public let id: String
    public let createdAt: String
    public let updatedAt: String
    public let userId: String?
    public let isAnonymous: Bool
    public let allowFollowup: Bool
    public let allowPublicPromotion: Bool
    public let kind: String
    public let module: String
    public let platform: String
    public let appVersion: String
    public let osVersion: String
    public let deviceClass: String
    public let title: String
    public let body: String
    public let inputMethod: String
    public let status: String
    public let severity: String
    public let linkedProposalId: String?
    public let publicReply: String?
    public let publicReplyAt: String?
    public let aiSummary: String?
    public let aiTags: [String]?
    public let aiSentiment: String?
    public let aiClusterKey: String?
    public let attachmentCount: Int?
    public let hasAudio: Bool?

    enum CodingKeys: String, CodingKey {
        case id
        case createdAt = "created_at"
        case updatedAt = "updated_at"
        case userId = "user_id"
        case isAnonymous = "is_anonymous"
        case allowFollowup = "allow_followup"
        case allowPublicPromotion = "allow_public_promotion"
        case kind, module, platform
        case appVersion = "app_version"
        case osVersion = "os_version"
        case deviceClass = "device_class"
        case title, body
        case inputMethod = "input_method"
        case status, severity
        case linkedProposalId = "linked_proposal_id"
        case publicReply = "public_reply"
        case publicReplyAt = "public_reply_at"
        case aiSummary = "ai_summary"
        case aiTags = "ai_tags"
        case aiSentiment = "ai_sentiment"
        case aiClusterKey = "ai_cluster_key"
        case attachmentCount = "attachment_count"
        case hasAudio = "has_audio"
    }

    public var feedbackStatus: FeedbackStatus { FeedbackStatus(rawValue: status) ?? .new }
    public var feedbackSeverity: FeedbackSeverity { FeedbackSeverity(rawValue: severity) ?? .medium }
    public var feedbackKind: FeedbackKind { FeedbackKind(rawValue: kind) ?? .other }
    public var feedbackModule: FeedbackModule { FeedbackModule(rawValue: module) ?? .other }
    public var feedbackPlatform: FeedbackPlatform { FeedbackPlatform(rawValue: platform) ?? .other }
}

public struct AdminFeedbackInboxPage: Codable, Sendable {
    public let items: [AdminFeedbackSummary]
    public let totalCount: Int
    public let newCount: Int
    public let criticalCount: Int
    public let geminiConfigured: Bool

    enum CodingKeys: String, CodingKey {
        case items
        case totalCount = "total_count"
        case newCount = "new_count"
        case criticalCount = "critical_count"
        case geminiConfigured = "gemini_configured"
    }
}

public struct AdminFeedbackAttachment: Codable, Identifiable, Sendable {
    public let id: String
    public let feedbackId: String
    public let kind: String
    public let storagePath: String
    public let thumbPath: String?
    public let mimeType: String
    public let sizeBytes: Int
    public let width: Int?
    public let height: Int?
    public let durationSec: Double?
    public let isRedacted: Bool
    public let expiresAt: String
    public let purgedAt: String?

    enum CodingKeys: String, CodingKey {
        case id
        case feedbackId = "feedback_id"
        case kind
        case storagePath = "storage_path"
        case thumbPath = "thumb_path"
        case mimeType = "mime_type"
        case sizeBytes = "size_bytes"
        case width, height
        case durationSec = "duration_sec"
        case isRedacted = "is_redacted"
        case expiresAt = "expires_at"
        case purgedAt = "purged_at"
    }
}

public struct AdminSignedMediaItem: Codable, Identifiable, Sendable {
    public var id: String { attachmentId }
    public let attachmentId: String
    public let kind: String
    public let mimeType: String
    public let sizeBytes: Int
    public let durationSec: Double?
    public let signedUrl: String?
    public let thumbSignedUrl: String?

    enum CodingKeys: String, CodingKey {
        case attachmentId = "attachment_id"
        case kind
        case mimeType = "mime_type"
        case sizeBytes = "size_bytes"
        case durationSec = "duration_sec"
        case signedUrl = "signed_url"
        case thumbSignedUrl = "thumb_signed_url"
    }
}

public struct AdminSignedMediaResponse: Codable, Sendable {
    public let feedbackId: String
    public let media: [AdminSignedMediaItem]

    enum CodingKeys: String, CodingKey {
        case feedbackId = "feedback_id"
        case media
    }
}

public struct AdminFeedbackDetailItem: Codable, Identifiable, Sendable {
    public let id: String
    public let createdAt: String
    public let updatedAt: String
    public let userId: String?
    public let isAnonymous: Bool
    public let allowFollowup: Bool
    public let allowPublicPromotion: Bool
    public let aiConsent: Bool
    public let kind: String
    public let module: String
    public let platform: String
    public let appVersion: String
    public let osVersion: String
    public let deviceClass: String
    public let title: String
    public let body: String
    public let inputMethod: String
    public let diagnosticsJson: [String: AnyCodableValue]?
    public let status: String
    public let severity: String
    public let duplicateOf: String?
    public let linkedProposalId: String?
    public let adminNotes: String?
    public let publicReply: String?
    public let publicReplyAt: String?
    public let aiSummary: String?
    public let aiTags: [String]?
    public let aiSentiment: String?
    public let aiClusterKey: String?

    enum CodingKeys: String, CodingKey {
        case id
        case createdAt = "created_at"
        case updatedAt = "updated_at"
        case userId = "user_id"
        case isAnonymous = "is_anonymous"
        case allowFollowup = "allow_followup"
        case allowPublicPromotion = "allow_public_promotion"
        case aiConsent = "ai_consent"
        case kind, module, platform
        case appVersion = "app_version"
        case osVersion = "os_version"
        case deviceClass = "device_class"
        case title, body
        case inputMethod = "input_method"
        case diagnosticsJson = "diagnostics_json"
        case status, severity
        case duplicateOf = "duplicate_of"
        case linkedProposalId = "linked_proposal_id"
        case adminNotes = "admin_notes"
        case publicReply = "public_reply"
        case publicReplyAt = "public_reply_at"
        case aiSummary = "ai_summary"
        case aiTags = "ai_tags"
        case aiSentiment = "ai_sentiment"
        case aiClusterKey = "ai_cluster_key"
    }

    public var prettyDiagnosticsJson: String? {
        guard let diagnosticsJson else { return nil }
        let encoder = JSONEncoder()
        encoder.outputFormatting = [.prettyPrinted, .sortedKeys]
        guard let data = try? encoder.encode(diagnosticsJson) else { return nil }
        return String(data: data, encoding: .utf8)
    }
}

public struct AdminFeedbackDetailResponse: Codable, Sendable {
    public let item: AdminFeedbackDetailItem
    public let attachments: [AdminFeedbackAttachment]
    public let geminiConfigured: Bool

    enum CodingKeys: String, CodingKey {
        case item
        case attachments
        case geminiConfigured = "gemini_configured"
    }
}

public struct AdminDigestTheme: Codable, Identifiable, Sendable {
    public var id: String { "\(module)-\(clusterTitle)" }
    public let clusterTitle: String
    public let count: Int
    public let severity: String
    public let module: String
    public let feedbackIds: [String]
    public let recommendation: String

    enum CodingKeys: String, CodingKey {
        case clusterTitle = "cluster_title"
        case count
        case severity
        case module
        case feedbackIds = "feedback_ids"
        case recommendation
    }
}

public struct AdminFeedbackDigest: Codable, Sendable {
    public let aiEngine: String
    public let geminiConfigured: Bool
    public let generatedAt: String
    public let executiveSummary: String
    public let themes: [AdminDigestTheme]
    public let topActions: [String]
    public let markdownReport: String

    enum CodingKeys: String, CodingKey {
        case aiEngine = "ai_engine"
        case geminiConfigured = "gemini_configured"
        case generatedAt = "generated_at"
        case executiveSummary = "executive_summary"
        case themes
        case topActions = "top_actions"
        case markdownReport = "markdown_report"
    }
}

// MARK: - Lightweight Sendable JSON Wrapper

public enum AnyCodableValue: Codable, Sendable, Equatable {
    case string(String)
    case int(Int)
    case double(Double)
    case bool(Bool)
    case array([AnyCodableValue])
    case object([String: AnyCodableValue])
    case null

    public init(from decoder: Decoder) throws {
        let container = try decoder.singleValueContainer()
        if container.decodeNil() {
            self = .null
        } else if let b = try? container.decode(Bool.self) {
            self = .bool(b)
        } else if let i = try? container.decode(Int.self) {
            self = .int(i)
        } else if let d = try? container.decode(Double.self) {
            self = .double(d)
        } else if let s = try? container.decode(String.self) {
            self = .string(s)
        } else if let arr = try? container.decode([AnyCodableValue].self) {
            self = .array(arr)
        } else if let obj = try? container.decode([String: AnyCodableValue].self) {
            self = .object(obj)
        } else {
            self = .null
        }
    }

    public func encode(to encoder: Encoder) throws {
        var container = encoder.singleValueContainer()
        switch self {
        case .string(let s): try container.encode(s)
        case .int(let i): try container.encode(i)
        case .double(let d): try container.encode(d)
        case .bool(let b): try container.encode(b)
        case .array(let arr): try container.encode(arr)
        case .object(let obj): try container.encode(obj)
        case .null: try container.encodeNil()
        }
    }
}
