import Foundation

// MARK: - Health Daily Summary Database Record

/// Canonical daily summary record stored in `public.health_daily_summary`.
public struct HealthDailySummaryRecord: Codable, Identifiable, Sendable {
    public let id: String
    public let userId: String
    public let localDate: String
    public let computedAt: Date
    public let engineVersion: String
    public let rawWatermark: Date?
    public let steps: Int?
    public let activeKcal: Double?
    public let sleepAsleepS: Int?
    public let sleepScore: Int?
    public let stressAvg: Int?
    public let rhr: Double?
    public let hrvSdnn: Double?
    public let hrvRmssd: Double?
    public let weight: Double?
    public let spo2: Double?
    public let summary: DailyHealthSummaryPayload
    
    enum CodingKeys: String, CodingKey {
        case id
        case userId = "user_id"
        case localDate = "local_date"
        case computedAt = "computed_at"
        case engineVersion = "engine_version"
        case rawWatermark = "raw_watermark"
        case steps
        case activeKcal = "active_kcal"
        case sleepAsleepS = "sleep_asleep_s"
        case sleepScore = "sleep_score"
        case stressAvg = "stress_avg"
        case rhr
        case hrvSdnn = "hrv_sdnn"
        case hrvRmssd = "hrv_rmssd"
        case weight
        case spo2
        case summary
    }
    
    public init(
        id: String = UUID().uuidString,
        userId: String,
        localDate: String,
        computedAt: Date = Date(),
        engineVersion: String = "1.0",
        rawWatermark: Date? = nil,
        steps: Int? = nil,
        activeKcal: Double? = nil,
        sleepAsleepS: Int? = nil,
        sleepScore: Int? = nil,
        stressAvg: Int? = nil,
        rhr: Double? = nil,
        hrvSdnn: Double? = nil,
        hrvRmssd: Double? = nil,
        weight: Double? = nil,
        spo2: Double? = nil,
        summary: DailyHealthSummaryPayload
    ) {
        self.id = id
        self.userId = userId
        self.localDate = localDate
        self.computedAt = computedAt
        self.engineVersion = engineVersion
        self.rawWatermark = rawWatermark
        self.steps = steps
        self.activeKcal = activeKcal
        self.sleepAsleepS = sleepAsleepS
        self.sleepScore = sleepScore
        self.stressAvg = stressAvg
        self.rhr = rhr
        self.hrvSdnn = hrvSdnn
        self.hrvRmssd = hrvRmssd
        self.weight = weight
        self.spo2 = spo2
        self.summary = summary
    }
}

// MARK: - Device Metric Item

public struct DeviceMetricItem: Codable, Sendable, Equatable {
    public let value: Double?
    public let sourceKey: String?
    public let color: String?
    public let unit: String?
    public let score: Int?
    public let updatedAt: String?

    enum CodingKeys: String, CodingKey {
        case value
        case sourceKey = "source_key"
        case color
        case unit
        case score
        case updatedAt = "updated_at"
        case timestamp
    }

    public init(
        value: Double? = nil,
        sourceKey: String? = nil,
        color: String? = nil,
        unit: String? = nil,
        score: Int? = nil,
        updatedAt: String? = nil
    ) {
        self.value = value
        self.sourceKey = sourceKey
        self.color = color
        self.unit = unit
        self.score = score
        self.updatedAt = updatedAt
    }

    public init(from decoder: Decoder) throws {
        let container = try decoder.container(keyedBy: CodingKeys.self)
        self.value = try container.decodeIfPresent(Double.self, forKey: .value)
        self.sourceKey = try container.decodeIfPresent(String.self, forKey: .sourceKey)
        self.color = try container.decodeIfPresent(String.self, forKey: .color)
        self.unit = try container.decodeIfPresent(String.self, forKey: .unit)
        self.score = try container.decodeIfPresent(Int.self, forKey: .score)
        self.updatedAt = try container.decodeIfPresent(String.self, forKey: .updatedAt)
            ?? container.decodeIfPresent(String.self, forKey: .timestamp)
    }

    public func encode(to encoder: Encoder) throws {
        var container = encoder.container(keyedBy: CodingKeys.self)
        try container.encodeIfPresent(value, forKey: .value)
        try container.encodeIfPresent(sourceKey, forKey: .sourceKey)
        try container.encodeIfPresent(color, forKey: .color)
        try container.encodeIfPresent(unit, forKey: .unit)
        try container.encodeIfPresent(score, forKey: .score)
        try container.encodeIfPresent(updatedAt, forKey: .updatedAt)
    }
}

// MARK: - Daily Health Summary Payload (summary JSONB)

public struct DailyHealthSummaryPayload: Codable, Sendable, Equatable {
    public let date: String
    public let engineVersion: String
    public let computedAt: Date
    public let sleep: CanonicalSleepSummary
    public let activity: CanonicalActivitySummary
    public let cardiovascular: CanonicalCardiovascularSummary
    public let stress: CanonicalStressSummary?
    public let readiness: ReadinessSummary?
    public let vitals: [String: CanonicalVitalSummaryItem]
    public let sources: [String]
    public let allDevicesView: [String: DeviceMetricItem]?
    public let sourcesBreakdown: [String: [String: Double]]?
    
    enum CodingKeys: String, CodingKey {
        case date
        case engineVersion = "engine_version"
        case computedAt = "computed_at"
        case sleep
        case activity
        case cardiovascular
        case stress
        case readiness
        case vitals
        case sources
        case allDevicesView = "all_devices_view"
        case sourcesBreakdown = "sources_breakdown"
    }
    
    public init(
        date: String,
        engineVersion: String = "1.0",
        computedAt: Date = Date(),
        sleep: CanonicalSleepSummary,
        activity: CanonicalActivitySummary,
        cardiovascular: CanonicalCardiovascularSummary,
        stress: CanonicalStressSummary? = nil,
        readiness: ReadinessSummary? = nil,
        vitals: [String: CanonicalVitalSummaryItem] = [:],
        sources: [String] = [],
        allDevicesView: [String: DeviceMetricItem]? = nil,
        sourcesBreakdown: [String: [String: Double]]? = nil
    ) {
        self.date = date
        self.engineVersion = engineVersion
        self.computedAt = computedAt
        self.sleep = sleep
        self.activity = activity
        self.cardiovascular = cardiovascular
        self.stress = stress
        self.readiness = readiness
        self.vitals = vitals
        self.sources = sources
        self.allDevicesView = allDevicesView
        self.sourcesBreakdown = sourcesBreakdown
    }

    public init(from decoder: Decoder) throws {
        let container = try decoder.container(keyedBy: CodingKeys.self)
        self.date = try container.decode(String.self, forKey: .date)
        self.engineVersion = try container.decodeIfPresent(String.self, forKey: .engineVersion) ?? "1.0"
        self.computedAt = try container.decodeIfPresent(Date.self, forKey: .computedAt) ?? Date()
        self.sleep = try container.decodeIfPresent(CanonicalSleepSummary.self, forKey: .sleep) ?? CanonicalSleepSummary()
        self.activity = try container.decodeIfPresent(CanonicalActivitySummary.self, forKey: .activity) ?? CanonicalActivitySummary(totalSteps: 0, activeCalories: 0)
        self.cardiovascular = try container.decodeIfPresent(CanonicalCardiovascularSummary.self, forKey: .cardiovascular) ?? CanonicalCardiovascularSummary()
        self.stress = try container.decodeIfPresent(CanonicalStressSummary.self, forKey: .stress)
        self.readiness = try container.decodeIfPresent(ReadinessSummary.self, forKey: .readiness)
        self.vitals = try container.decodeIfPresent([String: CanonicalVitalSummaryItem].self, forKey: .vitals) ?? [:]
        self.sources = try container.decodeIfPresent([String].self, forKey: .sources) ?? []
        self.allDevicesView = try container.decodeIfPresent([String: DeviceMetricItem].self, forKey: .allDevicesView)
        self.sourcesBreakdown = try container.decodeIfPresent([String: [String: Double]].self, forKey: .sourcesBreakdown)
    }
    
    public var isEmpty: Bool {
        activity.totalSteps == 0 &&
        sleep.primarySession == nil &&
        vitals.isEmpty &&
        stress == nil &&
        (cardiovascular.latestBpm == nil || cardiovascular.latestBpm == 0) &&
        (cardiovascular.restingBpm == nil || cardiovascular.restingBpm == 0) &&
        cardiovascular.intradayPoints.isEmpty
    }
}

// MARK: - Canonical Sub-Payloads

public struct CanonicalSleepSummary: Codable, Sendable, Equatable {
    public let primarySession: SleepSession?
    public let allSessions: [SleepSession]
    public let naps: [NapSession]
    public let guidance: CanonicalSleepGuidance?
    
    enum CodingKeys: String, CodingKey {
        case primarySession = "primary_session"
        case allSessions = "all_sessions"
        case naps
        case guidance
    }
    
    public init(
        primarySession: SleepSession? = nil,
        allSessions: [SleepSession] = [],
        naps: [NapSession] = [],
        guidance: CanonicalSleepGuidance? = nil
    ) {
        self.primarySession = primarySession
        self.allSessions = allSessions
        self.naps = naps
        self.guidance = guidance
    }
}

public struct CanonicalSleepGuidance: Codable, Sendable, Equatable {
    public let verdict: SleepRecoveryVerdict
    public let tips: [SleepActionableTip]
    public let aiContext: SleepAIContext
    
    enum CodingKeys: String, CodingKey {
        case verdict
        case tips
        case aiContext = "ai_context"
    }
    
    public init(
        verdict: SleepRecoveryVerdict,
        tips: [SleepActionableTip] = [],
        aiContext: SleepAIContext
    ) {
        self.verdict = verdict
        self.tips = tips
        self.aiContext = aiContext
    }
}

public struct CanonicalActivitySummary: Codable, Sendable, Equatable {
    public let totalSteps: Int
    public let activeCalories: Double
    public let sourceDevice: String?
    public let hourlySteps: [HourlyStepBucket]
    
    enum CodingKeys: String, CodingKey {
        case totalSteps = "total_steps"
        case activeCalories = "active_calories"
        case sourceDevice = "source_device"
        case hourlySteps = "hourly_steps"
    }
    
    public init(
        totalSteps: Int,
        activeCalories: Double,
        sourceDevice: String? = nil,
        hourlySteps: [HourlyStepBucket] = []
    ) {
        self.totalSteps = totalSteps
        self.activeCalories = activeCalories
        self.sourceDevice = sourceDevice
        self.hourlySteps = hourlySteps
    }
}

public struct CanonicalCardiovascularSummary: Codable, Sendable, Equatable {
    public let latestBpm: Double?
    public let latestBpmAt: Date?
    public let latestSourceDevice: String?
    public let averageBpm: Double?
    public let restingBpm: Double?
    public let minBpm: Double?
    public let maxBpm: Double?
    public let zones: CanonicalHeartRateZones
    public let intradayPoints: [IntradayHeartRatePoint]
    
    enum CodingKeys: String, CodingKey {
        case latestBpm = "latest_bpm"
        case latestBpmAt = "latest_bpm_at"
        case latestSourceDevice = "latest_source_device"
        case averageBpm = "average_bpm"
        case restingBpm = "resting_bpm"
        case minBpm = "min_bpm"
        case maxBpm = "max_bpm"
        case zones
        case intradayPoints = "intraday_points"
    }
    
    public init(
        latestBpm: Double? = nil,
        latestBpmAt: Date? = nil,
        latestSourceDevice: String? = nil,
        averageBpm: Double? = nil,
        restingBpm: Double? = nil,
        minBpm: Double? = nil,
        maxBpm: Double? = nil,
        zones: CanonicalHeartRateZones = CanonicalHeartRateZones(),
        intradayPoints: [IntradayHeartRatePoint] = []
    ) {
        self.latestBpm = latestBpm
        self.latestBpmAt = latestBpmAt
        self.latestSourceDevice = latestSourceDevice
        self.averageBpm = averageBpm
        self.restingBpm = restingBpm
        self.minBpm = minBpm
        self.maxBpm = maxBpm
        self.zones = zones
        self.intradayPoints = intradayPoints
    }
    
    public init(from decoder: Decoder) throws {
        let container = try decoder.container(keyedBy: CodingKeys.self)
        self.latestBpm = try container.decodeIfPresent(Double.self, forKey: .latestBpm)
        self.latestBpmAt = try container.decodeIfPresent(Date.self, forKey: .latestBpmAt)
        self.latestSourceDevice = try container.decodeIfPresent(String.self, forKey: .latestSourceDevice)
        self.averageBpm = try container.decodeIfPresent(Double.self, forKey: .averageBpm)
        self.restingBpm = try container.decodeIfPresent(Double.self, forKey: .restingBpm)
        self.minBpm = try container.decodeIfPresent(Double.self, forKey: .minBpm)
        self.maxBpm = try container.decodeIfPresent(Double.self, forKey: .maxBpm)
        self.zones = try container.decodeIfPresent(CanonicalHeartRateZones.self, forKey: .zones) ?? CanonicalHeartRateZones()
        self.intradayPoints = try container.decodeIfPresent([IntradayHeartRatePoint].self, forKey: .intradayPoints) ?? []
    }
}

public struct CanonicalHeartRateZones: Codable, Sendable, Equatable {
    public let resting: Int
    public let fatBurn: Int
    public let cardio: Int
    public let peak: Int
    
    enum CodingKeys: String, CodingKey {
        case resting
        case fatBurn = "fat_burn"
        case cardio
        case peak
    }
    
    public init(resting: Int = 0, fatBurn: Int = 0, cardio: Int = 0, peak: Int = 0) {
        self.resting = resting
        self.fatBurn = fatBurn
        self.cardio = cardio
        self.peak = peak
    }
}

public struct CanonicalStressSummary: Codable, Sendable, Equatable {
    public let currentScore: Int
    public let currentLevel: StressLevel
    public let dailyAverage: Int
    public let peakHour: Int?
    public let peakScore: Int?
    public let lowestHour: Int?
    public let lowestScore: Int?
    public let parasympatheticPercent: Int
    public let sympatheticPercent: Int
    public let baselineHrvMs: Double
    public let currentHrvMs: Double?
    public let hrvDeltaPercent: Double?
    public let restingHeartRateBpm: Double?
    public let currentSedentaryBpm: Double?
    public let heartRateElevationBpm: Double?
    public let monkeyMood: MonkeyMood
    public let adviceQuote: String
    public let recommendedBreathing: String
    public let sourceDevice: String?
    public let intradayPoints: [IntradayStressPoint]
    
    enum CodingKeys: String, CodingKey {
        case currentScore = "current_score"
        case currentLevel = "current_level"
        case dailyAverage = "daily_average"
        case peakHour = "peak_hour"
        case peakScore = "peak_score"
        case lowestHour = "lowest_hour"
        case lowestScore = "lowest_score"
        case parasympatheticPercent = "parasympathetic_percent"
        case sympatheticPercent = "sympathetic_percent"
        case baselineHrvMs = "baseline_hrv_ms"
        case currentHrvMs = "current_hrv_ms"
        case hrvDeltaPercent = "hrv_delta_percent"
        case restingHeartRateBpm = "resting_heart_rate_bpm"
        case currentSedentaryBpm = "current_sedentary_bpm"
        case heartRateElevationBpm = "heart_rate_elevation_bpm"
        case monkeyMood = "monkey_mood"
        case adviceQuote = "advice_quote"
        case recommendedBreathing = "recommended_breathing"
        case sourceDevice = "source_device"
        case intradayPoints = "intraday_points"
    }
    
    public init(
        currentScore: Int,
        currentLevel: StressLevel,
        dailyAverage: Int,
        peakHour: Int? = nil,
        peakScore: Int? = nil,
        lowestHour: Int? = nil,
        lowestScore: Int? = nil,
        parasympatheticPercent: Int,
        sympatheticPercent: Int,
        baselineHrvMs: Double,
        currentHrvMs: Double? = nil,
        hrvDeltaPercent: Double? = nil,
        restingHeartRateBpm: Double? = nil,
        currentSedentaryBpm: Double? = nil,
        heartRateElevationBpm: Double? = nil,
        monkeyMood: MonkeyMood,
        adviceQuote: String,
        recommendedBreathing: String,
        sourceDevice: String? = nil,
        intradayPoints: [IntradayStressPoint] = []
    ) {
        self.currentScore = currentScore
        self.currentLevel = currentLevel
        self.dailyAverage = dailyAverage
        self.peakHour = peakHour
        self.peakScore = peakScore
        self.lowestHour = lowestHour
        self.lowestScore = lowestScore
        self.parasympatheticPercent = parasympatheticPercent
        self.sympatheticPercent = sympatheticPercent
        self.baselineHrvMs = baselineHrvMs
        self.currentHrvMs = currentHrvMs
        self.hrvDeltaPercent = hrvDeltaPercent
        self.restingHeartRateBpm = restingHeartRateBpm
        self.currentSedentaryBpm = currentSedentaryBpm
        self.heartRateElevationBpm = heartRateElevationBpm
        self.monkeyMood = monkeyMood
        self.adviceQuote = adviceQuote
        self.recommendedBreathing = recommendedBreathing
        self.sourceDevice = sourceDevice
        self.intradayPoints = intradayPoints
    }
}

public struct CanonicalVitalSummaryItem: Codable, Sendable, Equatable {
    public let type: String
    public let value: Double
    public let unit: String
    public let sourceDevice: String?
    public let timestamp: Date
    
    enum CodingKeys: String, CodingKey {
        case type
        case value
        case unit
        case sourceDevice = "source_device"
        case timestamp
    }
    
    public init(
        type: String,
        value: Double,
        unit: String,
        sourceDevice: String? = nil,
        timestamp: Date = Date()
    ) {
        self.type = type
        self.value = value
        self.unit = unit
        self.sourceDevice = sourceDevice
        self.timestamp = timestamp
    }
}
