import Foundation

// MARK: - Health Sub Tabs

public enum HealthSubTab: String, CaseIterable, Identifiable, Sendable {
    case overview = "Overview"
    case readiness = "Readiness"
    case sleep = "Sleep Studio"
    case stress = "Stress Studio"
    case vitals = "Heart & Vitals"
    case trends = "Trends"
    
    public var id: String { rawValue }
    
    public var shortTitle: String {
        switch self {
        case .overview: return "Overview"
        case .readiness: return "Readiness"
        case .sleep: return "Sleep"
        case .stress: return "Stress"
        case .vitals: return "Vitals"
        case .trends: return "Trends"
        }
    }
}

// MARK: - Health Metric Types

/// Comprehensive metric taxonomy matching Supabase vitals and health_telemetry tables.
public enum HealthMetricType: String, Codable, CaseIterable, Hashable, Identifiable, Sendable {
    // Activity
    case steps = "steps"
    case activeEnergy = "active_energy"
    case basalEnergy = "basal_energy"
    case distance = "distance"
    case floorsClimbed = "floors_climbed"
    case walkingSpeed = "walking_speed"
    case runningSpeed = "running_speed"
    case cyclingPower = "cycling_power"
    case cyclingCadence = "cycling_cadence"
    case workoutDuration = "workout_duration"
    
    // Cardiovascular & Vitals
    case heartRate = "heart_rate"
    case restingHeartRate = "resting_heart_rate"
    case hrvSdnn = "hrv_sdnn"
    case hrvRmssd = "hrv_rmssd"
    case respiratoryRate = "respiratory_rate"
    case oxygenSaturation = "oxygen_saturation"
    case bloodPressureSystolic = "blood_pressure_systolic"
    case bloodPressureDiastolic = "blood_pressure_diastolic"
    case bloodGlucose = "blood_glucose"
    case bodyTemperature = "body_temperature"
    
    // Sleep
    case sleepDuration = "sleep_duration"
    case sleepDeep = "sleep_deep"
    case sleepRem = "sleep_rem"
    case sleepLight = "sleep_light"
    case sleepAwake = "sleep_awake"
    case napDuration = "nap_duration"
    
    // Body Composition
    case weight = "weight"
    case bodyFatPercentage = "body_fat_percentage"
    case leanBodyMass = "lean_body_mass"
    case height = "height"
    case bmi = "bmi"
    case boneMass = "bone_mass"
    
    // Wellness & Lifestyle
    case hydration = "hydration"
    case mindfulSession = "mindful_session"
    case stress = "stress"
    case pai = "pai"
    case readiness = "readiness"
    
    public var id: String { rawValue }
    
    public var displayName: String {
        switch self {
        case .steps: return "Steps"
        case .activeEnergy: return "Active Calories"
        case .basalEnergy: return "Resting Energy"
        case .distance: return "Distance"
        case .floorsClimbed: return "Floors Climbed"
        case .walkingSpeed: return "Walking Speed"
        case .runningSpeed: return "Running Speed"
        case .cyclingPower: return "Cycling Power"
        case .cyclingCadence: return "Cycling Cadence"
        case .workoutDuration: return "Workout Duration"
        case .heartRate: return "Heart Rate"
        case .restingHeartRate: return "Resting HR"
        case .hrvSdnn: return "HRV (SDNN)"
        case .hrvRmssd: return "HRV (RMSSD)"
        case .respiratoryRate: return "Respiratory Rate"
        case .oxygenSaturation: return "Blood Oxygen (SpO2)"
        case .bloodPressureSystolic: return "Systolic BP"
        case .bloodPressureDiastolic: return "Diastolic BP"
        case .bloodGlucose: return "Blood Glucose"
        case .bodyTemperature: return "Body Temperature"
        case .sleepDuration: return "Sleep Duration"
        case .sleepDeep: return "Deep Sleep"
        case .sleepRem: return "REM Sleep"
        case .sleepLight: return "Light Sleep"
        case .sleepAwake: return "Awake Time"
        case .napDuration: return "Daytime Naps"
        case .weight: return "Weight"
        case .bodyFatPercentage: return "Body Fat"
        case .leanBodyMass: return "Lean Mass"
        case .height: return "Height"
        case .bmi: return "BMI"
        case .boneMass: return "Bone Mass"
        case .hydration: return "Hydration"
        case .mindfulSession: return "Mindfulness"
        case .stress: return "Stress Score"
        case .pai: return "PAI Score"
        case .readiness: return "Readiness Score"
        }
    }
    
    public var defaultUnit: String {
        switch self {
        case .steps, .floorsClimbed: return "count"
        case .activeEnergy, .basalEnergy: return "kcal"
        case .distance: return "km"
        case .walkingSpeed, .runningSpeed: return "km/h"
        case .cyclingPower: return "W"
        case .cyclingCadence: return "rpm"
        case .workoutDuration, .sleepDuration, .sleepDeep, .sleepRem, .sleepLight, .sleepAwake, .napDuration, .mindfulSession: return "min"
        case .heartRate, .restingHeartRate: return "bpm"
        case .hrvSdnn, .hrvRmssd: return "ms"
        case .respiratoryRate: return "br/min"
        case .oxygenSaturation, .bodyFatPercentage: return "%"
        case .bloodPressureSystolic, .bloodPressureDiastolic: return "mmHg"
        case .bloodGlucose: return "mg/dL"
        case .bodyTemperature: return "°C"
        case .weight, .leanBodyMass, .boneMass: return "kg"
        case .height: return "cm"
        case .bmi: return "kg/m²"
        case .hydration: return "ml"
        case .stress, .pai, .readiness: return "pts"
        }
    }
    
    public var systemImage: String {
        switch self {
        case .steps: return "figure.walk"
        case .activeEnergy: return "flame.fill"
        case .basalEnergy: return "bolt.fill"
        case .distance: return "figure.walk.motion"
        case .floorsClimbed: return "stairs"
        case .walkingSpeed, .runningSpeed: return "speedometer"
        case .cyclingPower, .cyclingCadence: return "figure.outdoor.cycle"
        case .workoutDuration: return "stopwatch.fill"
        case .heartRate: return "heart.fill"
        case .restingHeartRate: return "heart.circle.fill"
        case .hrvSdnn, .hrvRmssd: return "waveform.path.ecg"
        case .respiratoryRate: return "lungs.fill"
        case .oxygenSaturation: return "drop.degreesign.fill"
        case .bloodPressureSystolic, .bloodPressureDiastolic: return "cross.case.fill"
        case .bloodGlucose: return "drop.fill"
        case .bodyTemperature: return "thermometer.medium"
        case .sleepDuration, .sleepDeep, .sleepRem, .sleepLight, .sleepAwake, .napDuration: return "bed.double.fill"
        case .weight, .bodyFatPercentage, .leanBodyMass, .bmi, .boneMass: return "scalemass.fill"
        case .height: return "ruler.fill"
        case .hydration: return "drop.fill"
        case .mindfulSession: return "brain.head.profile"
        case .stress: return "gauge.medium"
        case .pai: return "trophy.fill"
        case .readiness: return "bolt.heart.fill"
        }
    }
    
    /// Normalizes raw string representations from PostgREST/Supabase into standard enum cases.
    public static func from(rawString: String) -> HealthMetricType? {
        let norm = rawString.trimmingCharacters(in: .whitespacesAndNewlines)
            .lowercased()
            .replacingOccurrences(of: "_", with: "")
            .replacingOccurrences(of: " ", with: "")
            .replacingOccurrences(of: "-", with: "")
        
        switch norm {
        case "steps", "stepcount": return .steps
        case "activeenergy", "activecalories", "calories", "energy": return .activeEnergy
        case "basalenergy", "basalenergyburned", "restingenergy", "restingcalories": return .basalEnergy
        case "distance", "distancewalkingrunning": return .distance
        case "floorsclimbed", "flightsclimbed", "floors": return .floorsClimbed
        case "walkingspeed": return .walkingSpeed
        case "runningspeed": return .runningSpeed
        case "cyclingpower": return .cyclingPower
        case "cyclingcadence": return .cyclingCadence
        case "workoutduration": return .workoutDuration
        case "heartrate", "hr": return .heartRate
        case "restingheartrate", "rhr": return .restingHeartRate
        case "hrv", "hrvsdnn", "heartratevariabilitysdnn", "heartratevariability": return .hrvSdnn
        case "hrvrmssd", "heartratevariabilityrmssd": return .hrvRmssd
        case "respiratoryrate", "resp", "respiration": return .respiratoryRate
        case "oxygensaturation", "spo2", "bloodoxygen": return .oxygenSaturation
        case "bloodpressuresystolic", "systolic": return .bloodPressureSystolic
        case "bloodpressurediastolic", "diastolic": return .bloodPressureDiastolic
        case "bloodglucose", "glucose": return .bloodGlucose
        case "bodytemperature", "temperature", "temp": return .bodyTemperature
        case "sleepduration", "sleep": return .sleepDuration
        case "sleepdeep", "sleepstagedeep": return .sleepDeep
        case "sleeprem", "sleepstagerem": return .sleepRem
        case "sleeplight", "sleepcore", "sleepstagelight", "sleepstagecore": return .sleepLight
        case "sleepawake", "sleepstageawake": return .sleepAwake
        case "napduration", "sleepnap", "nap": return .napDuration
        case "weight", "bodymass": return .weight
        case "bodyfatpercentage", "bodyfat": return .bodyFatPercentage
        case "leanbodymass", "leanmass": return .leanBodyMass
        case "height": return .height
        case "bmi", "bodymassindex": return .bmi
        case "bonemass": return .boneMass
        case "hydration", "water", "dietarywater": return .hydration
        case "mindfulsession", "mindfulness": return .mindfulSession
        case "stress": return .stress
        case "pai": return .pai
        case "readiness": return .readiness
        default: return nil
        }
    }
}

// MARK: - Supabase Raw Telemetry Record

/// High-frequency sensor sample stored in `public.health_telemetry`.
public struct HealthTelemetryRecord: Codable, Identifiable, Hashable, Sendable {
    public let id: String
    public let userId: String
    public let type: String
    public let value: Double?
    public let unit: String?
    public let startTime: Date
    public let endTime: Date?
    public let sourceDevice: String?
    public let createdAt: Date?
    public let externalId: String?
    public let sourceId: String?
    public let semantics: String?
    public let tzOffsetMin: Int?
    public let localDate: String?
    public let minValue: Double?
    public let maxValue: Double?
    public let sampleCount: Int?
    public var hostDeviceName: String? {
        guard let dev = sourceDevice, dev.contains(" - ") else { return sourceDevice }
        return String(dev.components(separatedBy: " - ").first ?? dev)
    }
    
    public var sensorSourceName: String? {
        guard let dev = sourceDevice, dev.contains(" - ") else { return sourceDevice }
        let parts = dev.components(separatedBy: " - ")
        return parts.dropFirst().joined(separator: " - ")
    }
    
    public var sourceDeviceKey: String? {
        sourceDevice
    }
    
    public var sourceColor: String? {
        guard let dev = sourceDevice else { return nil }
        return DeviceColorPalette.getColor(for: dev)
    }
    
    enum CodingKeys: String, CodingKey {
        case id
        case userId = "user_id"
        case type
        case value
        case unit
        case startTime = "start_time"
        case endTime = "end_time"
        case sourceDevice = "source_device"
        case createdAt = "created_at"
        case externalId = "external_id"
        case sourceId = "source_id"
        case semantics
        case tzOffsetMin = "tz_offset_min"
        case localDate = "local_date"
        case minValue = "min_value"
        case maxValue = "max_value"
        case sampleCount = "sample_count"
    }
    
    public init(
        id: String = UUID().uuidString,
        userId: String,
        type: String,
        value: Double?,
        unit: String?,
        startTime: Date,
        endTime: Date? = nil,
        sourceDevice: String? = nil,
        createdAt: Date? = nil,
        externalId: String? = nil,
        sourceId: String? = nil,
        semantics: String? = nil,
        tzOffsetMin: Int? = nil,
        localDate: String? = nil,
        hostDeviceName: String? = nil,
        sensorSourceName: String? = nil,
        sourceDeviceKey: String? = nil,
        sourceColor: String? = nil,
        minValue: Double? = nil,
        maxValue: Double? = nil,
        sampleCount: Int? = nil
    ) {
        self.id = id
        self.userId = userId
        self.type = type
        self.value = value
        self.unit = unit
        self.startTime = startTime
        self.endTime = endTime
        self.sourceDevice = sourceDeviceKey ?? sourceDevice
        self.createdAt = createdAt
        self.externalId = externalId
        self.sourceId = sourceId
        self.semantics = semantics
        self.tzOffsetMin = tzOffsetMin
        self.localDate = localDate
        self.minValue = minValue
        self.maxValue = maxValue
        self.sampleCount = sampleCount
    }
    
    public var effectiveSourceKey: String {
        if let key = sourceDeviceKey, !key.isEmpty { return key }
        return sourceDevice ?? "Unknown"
    }

    public var effectiveColor: String {
        if let c = sourceColor, !c.isEmpty { return c }
        return DeviceColorPalette.getColor(for: effectiveSourceKey)
    }
    
    public var normalizedType: String {
        type.trimmingCharacters(in: .whitespacesAndNewlines)
            .lowercased()
            .replacingOccurrences(of: "_", with: "")
            .replacingOccurrences(of: " ", with: "")
    }
    
    public var isHeartRate: Bool {
        normalizedType == "heartrate" || normalizedType == "hr"
    }
    
    public var isLatestHeartRate: Bool {
        normalizedType == "latestheartrate"
    }
    
    public var isSteps: Bool {
        normalizedType == "steps" || normalizedType == "stepcount"
    }
    
    public var isSleep: Bool {
        normalizedType.hasPrefix("sleep")
    }
    
    public var isSleepStage: Bool {
        normalizedType.hasPrefix("sleepstage") ||
        normalizedType == "sleepdeep" ||
        normalizedType == "sleeprem" ||
        normalizedType == "sleeplight" ||
        normalizedType == "sleepcore" ||
        normalizedType == "sleepawake"
    }
    
    public var isNap: Bool {
        normalizedType == "sleepnap" || normalizedType == "nap"
    }
    
    /// Normalizes duration into seconds regardless of whether the raw value is hours, minutes, or seconds.
    public var durationSeconds: Double {
        if let v = value, v > 0 {
            let u = unit?.trimmingCharacters(in: .whitespacesAndNewlines).lowercased() ?? ""
            if u == "hours" || u == "hour" || u == "h" || u == "hr" { return v * 3600.0 }
            if u == "minutes" || u == "minute" || u == "min" || u == "m" { return v * 60.0 }
            if u == "seconds" || u == "sec" || u == "s" { return v }
        }
        if let end = endTime, end > startTime {
            return end.timeIntervalSince(startTime)
        }
        return 0
    }
    
    public var effectiveEndTime: Date {
        if durationSeconds > 0 {
            return startTime.addingTimeInterval(durationSeconds)
        }
        if let end = endTime, end > startTime {
            return end
        }
        return startTime
    }
    
    public var sleepStageType: SleepStageType {
        let norm = normalizedType
        if norm.contains("deep") { return .deep }
        if norm.contains("rem") { return .rem }
        if norm.contains("awake") || norm.contains("wake") { return .awake }
        if norm.contains("light") || norm.contains("core") { return .light }
        return .unknown
    }
}

// MARK: - Supabase Daily Vital Metric Record

/// Daily aggregate row stored in `public.vitals` or `public.health_vitals`.
public struct VitalMetricRecord: Codable, Identifiable, Hashable, Sendable {
    public let id: String
    public let userId: String
    public let type: String
    public let value: Double
    public let unit: String?
    public let date: String // ISO date "yyyy-MM-dd"
    public let sourceDevice: String?
    public let createdAt: Date?
    public let updatedAt: Date?
    public let syncedAt: Date?
    
    enum CodingKeys: String, CodingKey {
        case id
        case userId = "user_id"
        case type
        case value
        case unit
        case date
        case sourceDevice = "source_device"
        case createdAt = "created_at"
        case updatedAt = "updated_at"
        case syncedAt = "synced_at"
    }
    
    public init(
        id: String = UUID().uuidString,
        userId: String,
        type: String,
        value: Double,
        unit: String? = nil,
        date: String,
        sourceDevice: String? = nil,
        createdAt: Date? = nil,
        updatedAt: Date? = nil,
        syncedAt: Date? = nil
    ) {
        self.id = id
        self.userId = userId
        self.type = type
        self.value = value
        self.unit = unit
        self.date = date
        self.sourceDevice = sourceDevice
        self.createdAt = createdAt
        self.updatedAt = updatedAt
        self.syncedAt = syncedAt
    }
    
    public var metricType: HealthMetricType? {
        HealthMetricType.from(rawString: type)
    }
}

// MARK: - Sleep Stages & Sessions

public enum SleepStageType: String, Codable, CaseIterable, Hashable, Sendable {
    case awake = "Awake"
    case rem = "REM"
    case light = "Light"
    case deep = "Deep"
    case unknown = "Unknown"
    
    public var hexColor: String {
        switch self {
        case .awake: return "#FF7043" // Coral Orange
        case .rem: return "#26C6DA"   // Cyan Glow
        case .light: return "#42A5F5" // Sky Blue
        case .deep: return "#3949AB"  // Indigo Midnight
        case .unknown: return "#78909C" // Muted Slate
        }
    }
    
    public var sortOrder: Int {
        switch self {
        case .awake: return 0
        case .rem: return 1
        case .light: return 2
        case .deep: return 3
        case .unknown: return 4
        }
    }
}

/// A discrete chronological sleep stage block with exact start and end boundaries.
public struct SleepStageRecord: Identifiable, Codable, Hashable, Sendable {
    public let id: String
    public let stageType: SleepStageType
    public let startTime: Date
    public let endTime: Date
    public let durationSeconds: Double
    public let sourceDevice: String?
    
    enum CodingKeys: String, CodingKey {
        case id
        case stageType = "stage_type"
        case stageTypeCamel = "stageType"
        case startTime = "start_time"
        case startTimeCamel = "startTime"
        case endTime = "end_time"
        case endTimeCamel = "endTime"
        case durationSeconds = "duration_seconds"
        case durationSecondsCamel = "durationSeconds"
        case sourceDevice = "source_device"
        case sourceDeviceCamel = "sourceDevice"
    }
    
    nonisolated(unsafe) private static let utcIsoFractional: ISO8601DateFormatter = {
        let f = ISO8601DateFormatter()
        f.formatOptions = [.withInternetDateTime, .withFractionalSeconds]
        f.timeZone = TimeZone(secondsFromGMT: 0)
        return f
    }()

    nonisolated(unsafe) private static let utcIsoStandard: ISO8601DateFormatter = {
        let f = ISO8601DateFormatter()
        f.formatOptions = [.withInternetDateTime]
        f.timeZone = TimeZone(secondsFromGMT: 0)
        return f
    }()

    private static let naiveUtcMillis: DateFormatter = {
        let f = DateFormatter()
        f.locale = Locale(identifier: "en_US_POSIX")
        f.timeZone = TimeZone(secondsFromGMT: 0)
        f.dateFormat = "yyyy-MM-dd'T'HH:mm:ss.SSS"
        return f
    }()

    private static let naiveUtcStandard: DateFormatter = {
        let f = DateFormatter()
        f.locale = Locale(identifier: "en_US_POSIX")
        f.timeZone = TimeZone(secondsFromGMT: 0)
        f.dateFormat = "yyyy-MM-dd'T'HH:mm:ss"
        return f
    }()

    private static func parseStageDate(_ raw: String) -> Date? {
        let trimmed = raw.trimmingCharacters(in: .whitespacesAndNewlines)
        if let d = utcIsoFractional.date(from: trimmed) ?? utcIsoStandard.date(from: trimmed) {
            return d
        }
        // Normalize space separator or microseconds (6+ fractional digits -> 3) for UTC fallback
        let normalized = trimmed.replacingOccurrences(of: " ", with: "T")
        if let dotIdx = normalized.firstIndex(of: ".") {
            let afterDot = normalized[normalized.index(after: dotIdx)...]
            let digits = afterDot.prefix(while: { $0.isNumber })
            let rest = afterDot.dropFirst(digits.count)
            if digits.count > 3 {
                let truncated = "\(normalized[..<dotIdx]).\(digits.prefix(3))\(rest)"
                if let d = utcIsoFractional.date(from: truncated) ?? naiveUtcMillis.date(from: truncated) {
                    return d
                }
            }
        }
        return naiveUtcMillis.date(from: normalized) ?? naiveUtcStandard.date(from: normalized)
    }

    private static func decodeStageDate(
        from container: KeyedDecodingContainer<CodingKeys>,
        primaryKey: CodingKeys,
        fallbackKey: CodingKeys
    ) throws -> Date {
        if let raw = try? container.decode(String.self, forKey: primaryKey),
           let parsed = parseStageDate(raw) {
            return parsed
        }
        if let raw = try? container.decode(String.self, forKey: fallbackKey),
           let parsed = parseStageDate(raw) {
            return parsed
        }
        if let d = try? container.decode(Date.self, forKey: primaryKey) {
            return d
        }
        return try container.decode(Date.self, forKey: fallbackKey)
    }

    public init(from decoder: Decoder) throws {
        let container = try decoder.container(keyedBy: CodingKeys.self)
        self.id = (try? container.decode(String.self, forKey: .id)) ?? UUID().uuidString
        if let st = try? container.decode(SleepStageType.self, forKey: .stageType) {
            self.stageType = st
        } else if let st = try? container.decode(SleepStageType.self, forKey: .stageTypeCamel) {
            self.stageType = st
        } else {
            self.stageType = .unknown
        }
        self.startTime = try Self.decodeStageDate(from: container, primaryKey: .startTime, fallbackKey: .startTimeCamel)
        self.endTime = try Self.decodeStageDate(from: container, primaryKey: .endTime, fallbackKey: .endTimeCamel)
        if let d = try? container.decode(Double.self, forKey: .durationSeconds) {
            self.durationSeconds = d
        } else if let d = try? container.decode(Double.self, forKey: .durationSecondsCamel) {
            self.durationSeconds = d
        } else {
            self.durationSeconds = max(0, self.endTime.timeIntervalSince(self.startTime))
        }
        self.sourceDevice = (try? container.decode(String.self, forKey: .sourceDevice)) ?? (try? container.decode(String.self, forKey: .sourceDeviceCamel))
    }
    
    public func encode(to encoder: Encoder) throws {
        var container = encoder.container(keyedBy: CodingKeys.self)
        try container.encode(id, forKey: .id)
        try container.encode(stageType, forKey: .stageType)
        try container.encode(Self.utcIsoFractional.string(from: startTime), forKey: .startTime)
        try container.encode(Self.utcIsoFractional.string(from: endTime), forKey: .endTime)
        try container.encode(durationSeconds, forKey: .durationSeconds)
        try container.encodeIfPresent(sourceDevice, forKey: .sourceDevice)
    }
    
    public init(
        id: String = UUID().uuidString,
        stageType: SleepStageType,
        startTime: Date,
        endTime: Date,
        durationSeconds: Double? = nil,
        sourceDevice: String? = nil
    ) {
        self.id = id
        self.stageType = stageType
        self.startTime = startTime
        self.endTime = endTime
        self.durationSeconds = durationSeconds ?? max(0, endTime.timeIntervalSince(startTime))
        self.sourceDevice = sourceDevice
    }
    
    public var durationMinutes: Double {
        durationSeconds / 60.0
    }
}

/// Complete nocturnal sleep or nap session.
public struct SleepSession: Identifiable, Codable, Hashable, Sendable {
    public let id: String
    public let startTime: Date
    public let endTime: Date
    public let isNap: Bool
    public let stages: [SleepStageRecord]
    public let sourceDevice: String
    public let hasGranularHypnogram: Bool
    
    enum CodingKeys: String, CodingKey {
        case id
        case startTime = "start_time"
        case startTimeCamel = "startTime"
        case endTime = "end_time"
        case endTimeCamel = "endTime"
        case isNap = "is_nap"
        case isNapCamel = "isNap"
        case stages
        case sourceDevice = "source_device"
        case sourceDeviceCamel = "sourceDevice"
        case hasGranularHypnogram = "has_granular_hypnogram"
        case hasGranularHypnogramCamel = "hasGranularHypnogram"
    }
    
    public init(from decoder: Decoder) throws {
        let container = try decoder.container(keyedBy: CodingKeys.self)
        self.id = (try? container.decode(String.self, forKey: .id)) ?? UUID().uuidString
        if let s = try? container.decode(Date.self, forKey: .startTime) {
            self.startTime = s
        } else {
            self.startTime = try container.decode(Date.self, forKey: .startTimeCamel)
        }
        if let e = try? container.decode(Date.self, forKey: .endTime) {
            self.endTime = e
        } else {
            self.endTime = try container.decode(Date.self, forKey: .endTimeCamel)
        }
        self.isNap = (try? container.decode(Bool.self, forKey: .isNap)) ?? (try? container.decode(Bool.self, forKey: .isNapCamel)) ?? false
        self.stages = (try? container.decode([SleepStageRecord].self, forKey: .stages)) ?? []
        self.sourceDevice = (try? container.decode(String.self, forKey: .sourceDevice)) ?? (try? container.decode(String.self, forKey: .sourceDeviceCamel)) ?? "Unknown"
        self.hasGranularHypnogram = (try? container.decode(Bool.self, forKey: .hasGranularHypnogram)) ?? (try? container.decode(Bool.self, forKey: .hasGranularHypnogramCamel)) ?? !self.stages.isEmpty
    }
    
    public func encode(to encoder: Encoder) throws {
        var container = encoder.container(keyedBy: CodingKeys.self)
        try container.encode(id, forKey: .id)
        try container.encode(startTime, forKey: .startTime)
        try container.encode(endTime, forKey: .endTime)
        try container.encode(isNap, forKey: .isNap)
        try container.encode(stages, forKey: .stages)
        try container.encode(sourceDevice, forKey: .sourceDevice)
        try container.encode(hasGranularHypnogram, forKey: .hasGranularHypnogram)
    }
    
    public init(
        id: String = UUID().uuidString,
        startTime: Date,
        endTime: Date,
        isNap: Bool = false,
        stages: [SleepStageRecord] = [],
        sourceDevice: String = "Unknown",
        hasGranularHypnogram: Bool = false
    ) {
        self.id = id
        self.startTime = startTime
        self.endTime = endTime
        self.isNap = isNap
        self.stages = stages
        self.sourceDevice = sourceDevice
        self.hasGranularHypnogram = hasGranularHypnogram
    }
    
    // Duration Computations
    public var deepSeconds: Double {
        stages.filter { $0.stageType == .deep }.reduce(0) { $0 + $1.durationSeconds }
    }
    
    public var remSeconds: Double {
        stages.filter { $0.stageType == .rem }.reduce(0) { $0 + $1.durationSeconds }
    }
    
    public var lightSeconds: Double {
        stages.filter { $0.stageType == .light }.reduce(0) { $0 + $1.durationSeconds }
    }
    
    public var awakeSeconds: Double {
        stages.filter { $0.stageType == .awake }.reduce(0) { $0 + $1.durationSeconds }
    }
    
    public var asleepSeconds: Double {
        let asleepStages = deepSeconds + remSeconds + lightSeconds
        if asleepStages > 0 { return asleepStages }
        return max(0, durationSeconds - awakeSeconds)
    }
    
    public var durationSeconds: Double {
        let totalStages = deepSeconds + remSeconds + lightSeconds + awakeSeconds
        let span = max(0, endTime.timeIntervalSince(startTime))
        guard !stages.isEmpty, totalStages > 0 else {
            return max(span, totalStages)
        }
        let untrackedBreaks = Self.computeUntrackedBreakSeconds(
            stages: stages,
            sessionStart: startTime,
            sessionEnd: endTime
        )
        let effectiveSpan = max(0, span - untrackedBreaks)
        if effectiveSpan > totalStages * 1.35 {
            return totalStages
        }
        return max(effectiveSpan, totalStages)
    }
    
    /// Computes uncovered time gaps (>= 45 minutes) between consecutive stages or session bounds
    /// so split-night sleep episodes do not inflate Time in Bed or penalize Sleep Efficiency.
    private static func computeUntrackedBreakSeconds(
        stages: [SleepStageRecord],
        sessionStart: Date,
        sessionEnd: Date,
        minBreakSeconds: Double = 45 * 60
    ) -> Double {
        let sorted = stages.sorted { $0.startTime < $1.startTime }
        guard let first = sorted.first else { return 0 }
        
        var untracked: Double = 0
        let leadingGap = first.startTime.timeIntervalSince(sessionStart)
        if leadingGap >= minBreakSeconds {
            untracked += leadingGap
        }
        
        var cursorEnd = first.endTime
        for i in 1..<sorted.count {
            let curr = sorted[i]
            let gap = curr.startTime.timeIntervalSince(cursorEnd)
            if gap >= minBreakSeconds {
                untracked += gap
            }
            if curr.endTime > cursorEnd {
                cursorEnd = curr.endTime
            }
        }
        
        let trailingGap = sessionEnd.timeIntervalSince(cursorEnd)
        if trailingGap >= minBreakSeconds {
            untracked += trailingGap
        }
        return untracked
    }
    
    /// Derives explorable sleep segments (`Stage 1`, `Stage 2`, ...) on-the-fly when a nocturnal
    /// session contains 2+ sleep episodes separated either by an untracked break (>= 45m) or a
    /// sustained wake interval (>= 45m) flanked by >= 20m of real sleep on each side.
    /// Returns an empty array for standard single-segment nights.
    public var sleepSegments: [SleepSession] {
        guard !isNap, stages.count >= 2 else { return [] }
        let minBreakSeconds: Double = 45 * 60
        let minSegmentAsleepSeconds: Double = 20 * 60
        
        let sorted = stages.sorted { $0.startTime < $1.startTime }
        
        // 1. Split on untracked gaps >= 45 minutes
        var contiguousRuns: [[SleepStageRecord]] = []
        var currentRun: [SleepStageRecord] = [sorted[0]]
        var runCursorEnd = sorted[0].endTime
        
        for i in 1..<sorted.count {
            let st = sorted[i]
            let gap = st.startTime.timeIntervalSince(runCursorEnd)
            if gap >= minBreakSeconds {
                contiguousRuns.append(currentRun)
                currentRun = [st]
                runCursorEnd = st.endTime
            } else {
                currentRun.append(st)
                if st.endTime > runCursorEnd {
                    runCursorEnd = st.endTime
                }
            }
        }
        contiguousRuns.append(currentRun)
        
        // 2. Within each contiguous run, split on sustained Awake blocks >= 45m flanked by >= 20m sleep
        func splitOnSustainedAwake(_ run: [SleepStageRecord]) -> [[SleepStageRecord]] {
            var idx = 0
            while idx < run.count {
                if run[idx].stageType == .awake {
                    var endIdx = idx
                    var awakeDur = run[idx].durationSeconds
                    while endIdx + 1 < run.count && run[endIdx + 1].stageType == .awake {
                        endIdx += 1
                        awakeDur += run[endIdx].durationSeconds
                    }
                    if awakeDur >= minBreakSeconds {
                        let before = Array(run[0..<idx])
                        let after = Array(run[(endIdx + 1)..<run.count])
                        let beforeAsleep = before.filter { $0.stageType != .awake }.reduce(0.0) { $0 + $1.durationSeconds }
                        let afterAsleep = after.filter { $0.stageType != .awake }.reduce(0.0) { $0 + $1.durationSeconds }
                        if beforeAsleep >= minSegmentAsleepSeconds && afterAsleep >= minSegmentAsleepSeconds {
                            return [before] + splitOnSustainedAwake(after)
                        }
                    }
                    idx = endIdx + 1
                } else {
                    idx += 1
                }
            }
            return [run]
        }
        
        let candidateStageLists = contiguousRuns
            .flatMap { splitOnSustainedAwake($0) }
            .filter { list in
                let asleep = list.filter { $0.stageType != .awake }.reduce(0.0) { $0 + $1.durationSeconds }
                return asleep >= minSegmentAsleepSeconds
            }
        
        guard candidateStageLists.count >= 2 else { return [] }
        
        return candidateStageLists.enumerated().compactMap { index, segStages in
            guard let segStart = segStages.first?.startTime,
                  let segEnd = segStages.map(\.endTime).max()
            else { return nil }
            return SleepSession(
                id: "\(id)_seg_\(index + 1)",
                startTime: segStart,
                endTime: segEnd,
                isNap: false,
                stages: segStages,
                sourceDevice: sourceDevice,
                hasGranularHypnogram: hasGranularHypnogram
            )
        }
    }
    
    public var awakeCount: Int {
        stages.filter { $0.stageType == .awake }.count
    }
    
    // Proportions
    public var deepPercent: Int {
        asleepSeconds > 0 ? Int(round((deepSeconds / asleepSeconds) * 100)) : 0
    }
    
    public var remPercent: Int {
        asleepSeconds > 0 ? Int(round((remSeconds / asleepSeconds) * 100)) : 0
    }
    
    public var lightPercent: Int {
        asleepSeconds > 0 ? Int(round((lightSeconds / asleepSeconds) * 100)) : 0
    }
    
    public var awakePercent: Int {
        durationSeconds > 0 ? Int(round((awakeSeconds / durationSeconds) * 100)) : 0
    }
    
    public var restorativePercent: Int {
        deepPercent + remPercent
    }
    
    public var efficiencyPercent: Int {
        guard durationSeconds > 0 else { return 85 }
        let raw = Int(round((asleepSeconds / durationSeconds) * 100))
        return min(max(raw, 10), 100)
    }
    
    // Calibrated Clinical Sleep Score (0 - 100)
    public var sleepScore: Int {
        guard asleepSeconds > 0 else { return 0 }
        
        let asleepHours = asleepSeconds / 3600.0
        
        // 1. Duration score (max 40 pts, benchmark 7.5h - 9.0h)
        let durationScore: Double
        if asleepHours >= 7.5 && asleepHours <= 9.0 {
            durationScore = 38.0 + min((asleepHours - 7.5) / 1.5 * 2.0, 2.0)
        } else if asleepHours > 9.0 {
            // Slight taper for excessive sleep (> 10h)
            durationScore = max(34.0, 40.0 - (asleepHours - 9.0) * 2.0)
        } else if asleepHours >= 7.0 {
            durationScore = 34.0 + (asleepHours - 7.0) / 0.5 * 4.0 // 34 - 38
        } else if asleepHours >= 6.0 {
            durationScore = 24.0 + (asleepHours - 6.0) * 10.0      // 24 - 34
        } else if asleepHours >= 5.0 {
            durationScore = 14.0 + (asleepHours - 5.0) * 10.0      // 14 - 24
        } else {
            durationScore = max(0.0, (asleepHours / 5.0) * 14.0)   // 0 - 14
        }
        
        // 2. Efficiency score (max 25 pts, clinical baseline >= 88%)
        let eff = Double(efficiencyPercent)
        let effScore: Double
        if eff >= 95.0 {
            effScore = 25.0
        } else if eff >= 90.0 {
            effScore = 21.0 + ((eff - 90.0) / 5.0) * 4.0 // 21 - 25
        } else if eff >= 85.0 {
            effScore = 16.0 + ((eff - 85.0) / 5.0) * 5.0 // 16 - 21
        } else if eff >= 80.0 {
            effScore = 10.0 + ((eff - 80.0) / 5.0) * 6.0 // 10 - 16
        } else {
            effScore = max(0.0, (eff / 80.0) * 10.0)     // 0 - 10
        }
        
        // 3. Restorative Architecture (max 25 pts: Deep up to 13, REM up to 12)
        // Deep sleep target: 16% - 22% (or >= 60m)
        let deepScore: Double
        let dp = Double(deepPercent)
        if dp >= 16.0 {
            deepScore = 11.0 + min(((dp - 16.0) / 6.0) * 2.0, 2.0) // 11 - 13
        } else if dp >= 10.0 {
            deepScore = 6.0 + ((dp - 10.0) / 6.0) * 5.0            // 6 - 11
        } else {
            deepScore = max(0.0, (dp / 10.0) * 6.0)                // 0 - 6
        }
        
        // REM sleep target: 20% - 25% (or >= 80m)
        let remScore: Double
        let rp = Double(remPercent)
        if rp >= 20.0 {
            remScore = 10.0 + min(((rp - 20.0) / 5.0) * 2.0, 2.0)  // 10 - 12
        } else if rp >= 14.0 {
            remScore = 5.0 + ((rp - 14.0) / 6.0) * 5.0             // 5 - 10
        } else {
            remScore = max(0.0, (rp / 14.0) * 5.0)                 // 0 - 5
        }
        let qualScore = deepScore + remScore // Max 25
        
        // 4. Restfulness & Sleep Continuity (max 10 pts)
        let awakeCount = stages.filter { $0.stageType == .awake }.count
        let awakeMinutes = awakeSeconds / 60.0
        
        let awakeCountPenalty: Double
        if awakeCount <= 2 {
            awakeCountPenalty = 0.0
        } else if awakeCount <= 4 {
            awakeCountPenalty = 1.5
        } else {
            awakeCountPenalty = min(1.5 + Double(awakeCount - 4) * 0.75, 5.0)
        }
        
        let awakeDurationPenalty: Double
        if awakeMinutes <= 25.0 {
            awakeDurationPenalty = 0.0
        } else {
            awakeDurationPenalty = min(((awakeMinutes - 25.0) / 10.0) * 1.0, 5.0)
        }
        
        let restfulnessScore = max(1.0, 10.0 - awakeCountPenalty - awakeDurationPenalty)
        
        let total = Int(round(durationScore + effScore + qualScore + restfulnessScore))
        return min(max(total, 0), 100)
    }
    
    public var sleepQualityRating: String {
        switch sleepScore {
        case 85...100: return "Optimal"
        case 75..<85: return "Good"
        case 60..<75: return "Fair"
        case 1..<60: return "Restless"
        default: return "No Data"
        }
    }
    
    // Formatted Strings
    public var totalAsleepFormatted: String { Self.formatTimeSpan(asleepSeconds) }
    public var timeInBedFormatted: String { Self.formatTimeSpan(durationSeconds) }
    public var deepFormatted: String { Self.formatTimeSpan(deepSeconds) }
    public var remFormatted: String { Self.formatTimeSpan(remSeconds) }
    public var lightFormatted: String { Self.formatTimeSpan(lightSeconds) }
    public var awakeFormatted: String { Self.formatTimeSpan(awakeSeconds) }
    
    public var bedtimeFormatted: String {
        Self.timeFormatter.string(from: startTime)
    }
    
    public var wakeTimeFormatted: String {
        Self.timeFormatter.string(from: endTime)
    }
    
    private static let timeFormatter: DateFormatter = {
        let f = DateFormatter()
        f.dateFormat = "HH:mm"
        return f
    }()
    
    public static func formatTimeSpan(_ seconds: Double) -> String {
        guard seconds > 0 else { return "--" }
        let totalMin = Int(round(seconds / 60.0))
        let hours = totalMin / 60
        let mins = totalMin % 60
        if hours > 0 {
            return "\(hours)h \(mins)m"
        } else {
            return "\(mins)m"
        }
    }
}

/// Independent daytime nap session.
public struct NapSession: Identifiable, Codable, Hashable, Sendable {
    public let id: String
    public let startTime: Date
    public let endTime: Date
    public let durationSeconds: Double
    public let sourceDevice: String
    
    enum CodingKeys: String, CodingKey {
        case id
        case startTime = "start_time"
        case startTimeCamel = "startTime"
        case endTime = "end_time"
        case endTimeCamel = "endTime"
        case durationSeconds = "duration_seconds"
        case durationSecondsCamel = "durationSeconds"
        case sourceDevice = "source_device"
        case sourceDeviceCamel = "sourceDevice"
    }
    
    public init(from decoder: Decoder) throws {
        let container = try decoder.container(keyedBy: CodingKeys.self)
        self.id = (try? container.decode(String.self, forKey: .id)) ?? UUID().uuidString
        if let s = try? container.decode(Date.self, forKey: .startTime) {
            self.startTime = s
        } else {
            self.startTime = try container.decode(Date.self, forKey: .startTimeCamel)
        }
        if let e = try? container.decode(Date.self, forKey: .endTime) {
            self.endTime = e
        } else {
            self.endTime = try container.decode(Date.self, forKey: .endTimeCamel)
        }
        if let d = try? container.decode(Double.self, forKey: .durationSeconds) {
            self.durationSeconds = d
        } else if let d = try? container.decode(Double.self, forKey: .durationSecondsCamel) {
            self.durationSeconds = d
        } else {
            self.durationSeconds = max(0, self.endTime.timeIntervalSince(self.startTime))
        }
        self.sourceDevice = (try? container.decode(String.self, forKey: .sourceDevice)) ?? (try? container.decode(String.self, forKey: .sourceDeviceCamel)) ?? "Unknown"
    }
    
    public func encode(to encoder: Encoder) throws {
        var container = encoder.container(keyedBy: CodingKeys.self)
        try container.encode(id, forKey: .id)
        try container.encode(startTime, forKey: .startTime)
        try container.encode(endTime, forKey: .endTime)
        try container.encode(durationSeconds, forKey: .durationSeconds)
        try container.encode(sourceDevice, forKey: .sourceDevice)
    }
    
    public init(
        id: String = UUID().uuidString,
        startTime: Date,
        endTime: Date,
        durationSeconds: Double? = nil,
        sourceDevice: String = "Unknown"
    ) {
        self.id = id
        self.startTime = startTime
        self.endTime = endTime
        self.durationSeconds = durationSeconds ?? max(0, endTime.timeIntervalSince(startTime))
        self.sourceDevice = sourceDevice
    }
    
    public var formattedDuration: String {
        SleepSession.formatTimeSpan(durationSeconds)
    }
    
    public var timeRangeFormatted: String {
        let f = DateFormatter()
        f.dateFormat = "HH:mm"
        return "\(f.string(from: startTime)) - \(f.string(from: endTime))"
    }
}

// MARK: - Cardiovascular & Zones

public enum HeartRateZone: String, Codable, CaseIterable, Hashable, Sendable {
    case resting = "Resting"
    case fatBurn = "Fat Burn"
    case cardio = "Cardio"
    case peak = "Peak"
    
    public var bpmRangeText: String {
        switch self {
        case .resting: return "< 100 bpm"
        case .fatBurn: return "100 - 119 bpm"
        case .cardio: return "120 - 149 bpm"
        case .peak: return "≥ 150 bpm"
        }
    }
    
    public var hexColor: String {
        switch self {
        case .resting: return "#42A5F5" // Blue
        case .fatBurn: return "#66BB6A" // Green
        case .cardio: return "#FFA726"  // Orange
        case .peak: return "#EF5350"    // Red
        }
    }
    
    public static func zone(for bpm: Double) -> HeartRateZone {
        if bpm < 100 { return .resting }
        if bpm < 120 { return .fatBurn }
        if bpm < 150 { return .cardio }
        return .peak
    }
}

public struct IntradayHeartRatePoint: Identifiable, Codable, Hashable, Sendable {
    public let id: String
    public let timestamp: Date
    public let bpm: Double
    public let zone: HeartRateZone
    public let sourceDevice: String?
    
    enum CodingKeys: String, CodingKey {
        case id
        case timestamp
        case bpm
        case zone
        case sourceDevice = "source_device"
        case sourceDeviceCamel = "sourceDevice"
    }
    
    public init(from decoder: Decoder) throws {
        let container = try decoder.container(keyedBy: CodingKeys.self)
        self.id = (try? container.decode(String.self, forKey: .id)) ?? UUID().uuidString
        self.timestamp = try container.decode(Date.self, forKey: .timestamp)
        self.bpm = try container.decode(Double.self, forKey: .bpm)
        if let z = try? container.decode(HeartRateZone.self, forKey: .zone) {
            self.zone = z
        } else {
            self.zone = HeartRateZone.zone(for: self.bpm)
        }
        self.sourceDevice = (try? container.decode(String.self, forKey: .sourceDevice)) ?? (try? container.decode(String.self, forKey: .sourceDeviceCamel))
    }
    
    public func encode(to encoder: Encoder) throws {
        var container = encoder.container(keyedBy: CodingKeys.self)
        try container.encode(id, forKey: .id)
        try container.encode(timestamp, forKey: .timestamp)
        try container.encode(bpm, forKey: .bpm)
        try container.encode(zone, forKey: .zone)
        try container.encodeIfPresent(sourceDevice, forKey: .sourceDevice)
    }
    
    public init(
        id: String = UUID().uuidString,
        timestamp: Date,
        bpm: Double,
        sourceDevice: String? = nil
    ) {
        self.id = id
        self.timestamp = timestamp
        self.bpm = bpm
        self.zone = HeartRateZone.zone(for: bpm)
        self.sourceDevice = sourceDevice
    }
}

// MARK: - Activity & Trends

public struct HourlyStepBucket: Identifiable, Codable, Hashable, Sendable {
    public let id: Int // 0 - 23 hour of day
    public let hour: Int
    public let steps: Int
    
    enum CodingKeys: String, CodingKey {
        case id, hour, steps
    }
    
    public init(hour: Int, steps: Int) {
        self.id = hour
        self.hour = hour
        self.steps = steps
    }
    
    public init(from decoder: Decoder) throws {
        let container = try decoder.container(keyedBy: CodingKeys.self)
        let h = try container.decode(Int.self, forKey: .hour)
        self.hour = h
        self.steps = try container.decode(Int.self, forKey: .steps)
        self.id = (try? container.decode(Int.self, forKey: .id)) ?? h
    }
    
    public func encode(to encoder: Encoder) throws {
        var container = encoder.container(keyedBy: CodingKeys.self)
        try container.encode(id, forKey: .id)
        try container.encode(hour, forKey: .hour)
        try container.encode(steps, forKey: .steps)
    }
    
    public var hourFormatted: String {
        String(format: "%02d:00", hour)
    }
}

public struct DailyMetricTrendPoint: Identifiable, Codable, Hashable, Sendable {
    public let id: String
    public let date: Date
    public let value: Double
    public let target: Double?
    public let isCompleteDay: Bool
    
    public init(
        id: String = UUID().uuidString,
        date: Date,
        value: Double,
        target: Double? = nil,
        isCompleteDay: Bool = true
    ) {
        self.id = id
        self.date = date
        self.value = value
        self.target = target
        self.isCompleteDay = isCompleteDay
    }
    
    public var dayName: String {
        let f = DateFormatter()
        f.dateFormat = "EEE"
        return f.string(from: date)
    }
    
    public var shortDateFormatted: String {
        let f = DateFormatter()
        f.dateFormat = "d MMM"
        return f.string(from: date)
    }
}

// MARK: - Device Classification

public enum DeviceSource: Hashable, Sendable, Identifiable, Comparable {
    case appleWatch
    case amazfit
    case oneplus
    case huawei
    case oura
    case healthKit
    case healthConnect
    case fitbit
    case pixelWatch
    case samsungHealth
    case garmin
    case whoop
    case withings
    case polar
    case manual
    case other(String)
    
    public var id: String { displayName }
    
    public static func < (lhs: DeviceSource, rhs: DeviceSource) -> Bool {
        if lhs.sortPriority != rhs.sortPriority {
            return lhs.sortPriority < rhs.sortPriority
        }
        return lhs.displayName < rhs.displayName
    }
    
    public var sortPriority: Int {
        switch self {
        case .oura: return 1
        case .appleWatch: return 2
        case .pixelWatch, .fitbit: return 3
        case .oneplus: return 4
        case .amazfit, .huawei, .garmin, .whoop, .withings, .polar, .samsungHealth: return 5
        case .other(let name):
            let l = name.lowercased()
            if l.contains("schmitz") || l.contains("iphone") { return 10 }
            if l.contains("trapper") || l.contains("pixel 9") { return 11 }
            if l.contains("radar") || l.contains("fold") { return 12 }
            return 20
        case .healthKit, .healthConnect, .manual: return 50
        }
    }
    
    public var isWearable: Bool {
        switch self {
        case .oura, .appleWatch, .pixelWatch, .fitbit, .oneplus, .amazfit, .huawei, .garmin, .whoop, .withings, .polar:
            return true
        case .other(let name):
            let l = name.lowercased()
            return l.contains("oura") || l.contains("ring") || l.contains("watch") || l.contains("ultra")
        default:
            return false
        }
    }
    
    public var colorHex: String {
        DeviceColorPalette.getColor(for: displayName)
    }

    public static func from(name: String?) -> DeviceSource {
        guard let raw = name?.trimmingCharacters(in: .whitespacesAndNewlines), !raw.isEmpty else {
            return .other("Unknown")
        }
        let lower = raw.lowercased()
        
        // 1. Virtual / Desktop / Computational engines first
        if lower.contains("stresswatch") ||
           lower.contains("stress-engine") ||
           lower.contains("daily biometric") ||
           lower.contains("biometric engine") ||
           lower.contains("canonical") ||
           lower.contains("computed") ||
           lower.contains("bubbles") ||
           lower.contains("macos") ||
           lower.contains("mac (") ||
           lower == "mac" ||
           lower.contains("windows") ||
           lower.contains("winui") ||
           lower.contains("desktop") ||
           lower.contains("google fit") ||
           lower.contains("apps.fitness") ||
           lower.contains("google health") ||
           lower == "unknown" {
            return .other("Virtual Engine")
        }
        
        // 2. Smart Rings & Smartwatches (checked BEFORE host phone names!)
        if lower.contains("oura") { return .oura }
        if lower.contains("pixel watch") || lower.contains("fitbit") || lower.contains("wear.companion") || lower.contains("google.android.wearable") || lower == "trapper_pw5" {
            return .pixelWatch
        }
        if lower.contains("oneplus") || lower.contains("heytap") || lower.contains("international") || lower.contains("ohealth") || lower.contains("oplus") {
            return .oneplus
        }
        if lower.contains("apple watch") || lower.contains("watchos") || lower.contains("ultra 2") || lower == "schmitz_ultra2" || (lower.contains("watch") && !lower.contains("galaxy") && !lower.contains("pixel") && !lower.contains("oneplus") && !lower.contains("huawei")) {
            return .appleWatch
        }
        if lower.contains("zepp") || lower.contains("amazfit") || lower.contains("huami") || lower.contains("balance") {
            return .amazfit
        }
        if lower.contains("huawei") || lower.contains("harmony") || lower.contains("gt 5") || lower.contains("gt5") {
            return .huawei
        }
        if lower.contains("garmin") { return .garmin }
        if lower.contains("whoop") { return .whoop }
        if lower.contains("withings") { return .withings }
        if lower.contains("polar") { return .polar }
        if lower.contains("galaxy watch") { return .samsungHealth }
        
        // 3. Canonical Host Phones
        if lower.contains("radar") || lower.contains("fold") || lower.contains("sm-f9") || lower.contains("shealth") || lower.contains("samsung") {
            return .other("Radar (Galaxy Z Fold 8)")
        }
        if lower.contains("trapper") || lower.contains("pixel 9") || lower.contains("j97428") {
            return .other("Trapper (Pixel 9 Pro)")
        }
        if lower.contains("schmitz") || lower.contains("iphone") || lower.contains("apple health") || lower.contains("healthkit") || lower == "ios" {
            return .other("Schmitz (iPhone)")
        }
        if lower.contains("health connect") || lower.contains("healthconnect") || lower == "android" {
            return .healthConnect
        }
        if lower.contains("manual") { return .manual }
        return .other(raw)
    }
    
    public var displayName: String {
        switch self {
        case .appleWatch: return "Apple Watch Ultra 2"
        case .amazfit: return "Amazfit Balance"
        case .oneplus: return "OnePlus Watch 3"
        case .huawei: return "Huawei Watch GT 5 Pro"
        case .oura: return "Oura Ring"
        case .healthKit: return "Schmitz (iPhone)"
        case .healthConnect: return "Health Connect"
        case .fitbit, .pixelWatch: return "Pixel Watch 5"
        case .samsungHealth: return "Galaxy Watch"
        case .garmin: return "Garmin"
        case .whoop: return "WHOOP"
        case .withings: return "Withings"
        case .polar: return "Polar"
        case .manual: return "Manual Entry"
        case .other(let name): return name
        }
    }
    
    public var systemImage: String {
        switch self {
        case .appleWatch, .amazfit, .oneplus, .huawei, .fitbit, .pixelWatch, .samsungHealth, .garmin, .whoop, .withings, .polar: return "applewatch"
        case .oura: return "circle.circle"
        case .healthKit: return "iphone"
        case .healthConnect: return "heart.text.square.fill"
        case .manual: return "hand.tap.fill"
        case .other(let name):
            let lower = name.lowercased()
            if lower.contains("oura") || lower.contains("ring") {
                return "circle.circle"
            }
            if lower.contains("watch") || lower.contains("fitbit") || lower.contains("band") {
                return "applewatch"
            }
            if lower.contains("schmitz") || lower.contains("trapper") || lower.contains("radar") || lower.contains("phone") || lower.contains("iphone") || lower.contains("pixel") || lower.contains("fold") || lower.contains("samsung") {
                return "iphone"
            }
            return "sensor.fill"
        }
    }
    
    /// Identifies computational/software engines or placeholder strings that are not real physical wearables/phones.
    public var isVirtualEngine: Bool {
        switch self {
        case .healthConnect, .manual:
            return true
        case .other(let name):
            let lower = name.lowercased()
            return lower == "virtual engine" ||
                   lower.contains("stresswatch") ||
                   lower.contains("stress-engine") ||
                   lower.contains("daily biometric") ||
                   lower.contains("biometric engine") ||
                   lower.contains("canonical") ||
                   lower.contains("computed") ||
                   lower.contains("bubbles") ||
                   lower.contains("macos") ||
                   lower.contains("windows") ||
                   lower.contains("desktop") ||
                   lower == "unknown"
        default:
            return false
        }
    }
}

// MARK: - Deterministic Color Palette

public struct DeviceColorPalette: Sendable {
    public static let palette: [String] = [
        "#00D09C", // Emerald (Oura green)
        "#3897F0", // Electric Blue (Pixel / Google)
        "#FF6B4A", // Coral / Orange (OnePlus / Activity)
        "#AF52DE", // Violet / Purple (Schmitz iPhone)
        "#FF2D55", // Rose / Crimson
        "#34C759", // Apple Green (Apple Watch Ultra 2)
        "#FF9500", // Amber
        "#5856D6", // Indigo (Trapper Pixel 9 Pro)
        "#00C7BE"  // Cyan / Teal (Radar Galaxy Z Fold 8)
    ]

    public static func getColor(for sourceKey: String) -> String {
        guard !sourceKey.isEmpty else { return "#3897F0" }
        let canon = DeviceSource.from(name: sourceKey).displayName
        switch canon {
        case "Oura Ring": return "#00D09C"
        case "Apple Watch Ultra 2": return "#34C759"
        case "Pixel Watch 5": return "#3897F0"
        case "OnePlus Watch 3": return "#FF6B4A"
        case "Schmitz (iPhone)": return "#AF52DE"
        case "Trapper (Pixel 9 Pro)": return "#5856D6"
        case "Radar (Galaxy Z Fold 8)": return "#00C7BE"
        default: break
        }
        // Deterministic 31-multiplier hash matching standard Java/Kotlin String.hashCode()
        var hash: Int32 = 0
        for byte in canon.utf8 {
            hash = 31 &* hash &+ Int32(byte)
        }
        let positiveHash = abs(Int64(hash))
        return palette[Int(positiveHash % Int64(palette.count))]
    }
}

