import Foundation

// MARK: - Clinical Readiness Domain Models (Oura 2026 + Google Health 3-Pillar / 10-Contributor)

public enum ReadinessStatus: String, Codable, Sendable, Equatable {
    case optimal = "Optimal"
    case good = "Good"
    case fair = "Fair"
    case payAttention = "Pay Attention"
    case unavailable = "Unavailable"

    public static func from(score: Int) -> ReadinessStatus {
        if score >= 85 { return .optimal }
        if score >= 70 { return .good }
        if score >= 55 { return .fair }
        return .payAttention
    }

    public var colorHex: String {
        switch self {
        case .optimal: return "#00D09C"
        case .good: return "#3897F0"
        case .fair: return "#FF9500"
        case .payAttention: return "#FF5E57"
        case .unavailable: return "#8E8E93"
        }
    }

    public var systemImage: String {
        switch self {
        case .optimal: return "bolt.heart.fill"
        case .good: return "checkmark.seal.fill"
        case .fair: return "waveform.path.ecg"
        case .payAttention: return "exclamationmark.triangle.fill"
        case .unavailable: return "circle.dashed"
        }
    }
}

public struct ReadinessContributor: Codable, Sendable, Equatable, Identifiable {
    public let id: String
    public let title: String
    public let pillarId: String
    public let score: Int?
    public let status: String
    public let formattedValue: String
    public let deltaText: String?
    public let baselineText: String?
    public let baseWeight: Double
    public let effectiveWeight: Double
    public let isAvailable: Bool
    public let sourceDevice: String?

    enum CodingKeys: String, CodingKey {
        case id
        case title
        case pillarId = "pillar_id"
        case score
        case status
        case formattedValue = "formatted_value"
        case deltaText = "delta_text"
        case baselineText = "baseline_text"
        case baseWeight = "base_weight"
        case effectiveWeight = "effective_weight"
        case isAvailable = "is_available"
        case sourceDevice = "source_device"
    }

    public var statusEnum: ReadinessStatus {
        ReadinessStatus(rawValue: status) ?? (score.map { ReadinessStatus.from(score: $0) } ?? .unavailable)
    }

    public init(
        id: String,
        title: String,
        pillarId: String,
        score: Int? = nil,
        status: String = "Unavailable",
        formattedValue: String = "--",
        deltaText: String? = nil,
        baselineText: String? = nil,
        baseWeight: Double,
        effectiveWeight: Double = 0,
        isAvailable: Bool = false,
        sourceDevice: String? = nil
    ) {
        self.id = id
        self.title = title
        self.pillarId = pillarId
        self.score = score
        self.status = status
        self.formattedValue = formattedValue
        self.deltaText = deltaText
        self.baselineText = baselineText
        self.baseWeight = baseWeight
        self.effectiveWeight = effectiveWeight
        self.isAvailable = isAvailable
        self.sourceDevice = sourceDevice
    }
}

public struct ReadinessPillarScore: Codable, Sendable, Equatable, Identifiable {
    public let id: String
    public let title: String
    public let score: Int
    public let status: String
    public let baseWeight: Double
    public let effectiveWeight: Double
    public let hasData: Bool
    public let contributors: [ReadinessContributor]

    enum CodingKeys: String, CodingKey {
        case id
        case title
        case score
        case status
        case baseWeight = "base_weight"
        case effectiveWeight = "effective_weight"
        case hasData = "has_data"
        case contributors
    }

    public var statusEnum: ReadinessStatus {
        if !hasData { return .unavailable }
        return ReadinessStatus(rawValue: status) ?? ReadinessStatus.from(score: score)
    }

    public init(
        id: String,
        title: String,
        score: Int = 0,
        status: String = "Unavailable",
        baseWeight: Double,
        effectiveWeight: Double = 0,
        hasData: Bool = false,
        contributors: [ReadinessContributor] = []
    ) {
        self.id = id
        self.title = title
        self.score = score
        self.status = status
        self.baseWeight = baseWeight
        self.effectiveWeight = effectiveWeight
        self.hasData = hasData
        self.contributors = contributors
    }
}

public struct ReadinessPillarsContainer: Codable, Sendable, Equatable {
    public let recovery: ReadinessPillarScore
    public let sleep: ReadinessPillarScore
    public let bodyBalance: ReadinessPillarScore

    enum CodingKeys: String, CodingKey {
        case recovery
        case sleep
        case bodyBalance = "body_balance"
    }

    public init(
        recovery: ReadinessPillarScore,
        sleep: ReadinessPillarScore,
        bodyBalance: ReadinessPillarScore
    ) {
        self.recovery = recovery
        self.sleep = sleep
        self.bodyBalance = bodyBalance
    }

    public var allPillars: [ReadinessPillarScore] {
        [recovery, sleep, bodyBalance]
    }
}

public struct ReadinessSummary: Codable, Sendable, Equatable {
    public let score: Int
    public let hasData: Bool
    public let status: String
    public let headline: String
    public let narrative: String
    public let activeSignalsCount: Int
    public let totalSignalsCount: Int
    public let confidence: String
    public let primarySourceDevice: String?
    public let pillars: ReadinessPillarsContainer

    enum CodingKeys: String, CodingKey {
        case score
        case hasData = "has_data"
        case status
        case headline
        case narrative
        case activeSignalsCount = "active_signals_count"
        case totalSignalsCount = "total_signals_count"
        case confidence
        case primarySourceDevice = "primary_source_device"
        case pillars
    }

    public var statusEnum: ReadinessStatus {
        if !hasData { return .unavailable }
        return ReadinessStatus(rawValue: status) ?? ReadinessStatus.from(score: score)
    }

    public init(
        score: Int = 0,
        hasData: Bool = false,
        status: String = "Unavailable",
        headline: String = "Wear Your Device Tonight",
        narrative: String = "Collecting baseline recovery, sleep, and body balance telemetry.",
        activeSignalsCount: Int = 0,
        totalSignalsCount: Int = 10,
        confidence: String = "Unavailable",
        primarySourceDevice: String? = nil,
        pillars: ReadinessPillarsContainer
    ) {
        self.score = score
        self.hasData = hasData
        self.status = status
        self.headline = headline
        self.narrative = narrative
        self.activeSignalsCount = activeSignalsCount
        self.totalSignalsCount = totalSignalsCount
        self.confidence = confidence
        self.primarySourceDevice = primarySourceDevice
        self.pillars = pillars
    }
}
