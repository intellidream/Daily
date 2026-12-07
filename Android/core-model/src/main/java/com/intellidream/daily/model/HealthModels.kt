package com.intellidream.daily.model

import kotlinx.serialization.ExperimentalSerializationApi
import kotlinx.serialization.KSerializer
import kotlinx.serialization.SerialName
import kotlinx.serialization.Serializable
import kotlinx.serialization.json.JsonNames
import kotlinx.serialization.descriptors.PrimitiveKind
import kotlinx.serialization.descriptors.PrimitiveSerialDescriptor
import kotlinx.serialization.descriptors.SerialDescriptor
import kotlinx.serialization.encoding.Decoder
import kotlinx.serialization.encoding.Encoder
import kotlinx.serialization.json.JsonDecoder
import kotlinx.serialization.json.JsonNull
import kotlinx.serialization.json.JsonPrimitive
import kotlinx.serialization.json.jsonPrimitive
import kotlinx.serialization.json.longOrNull
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale
import java.util.UUID
import kotlin.math.max
import kotlin.math.min
import kotlin.math.roundToInt

object FlexibleTimestampSerializer : KSerializer<Long> {
    override val descriptor: SerialDescriptor =
        PrimitiveSerialDescriptor("FlexibleTimestamp", PrimitiveKind.LONG)

    override fun serialize(encoder: Encoder, value: Long) {
        encoder.encodeLong(value)
    }

    override fun deserialize(decoder: Decoder): Long {
        return if (decoder is JsonDecoder) {
            val element = decoder.decodeJsonElement()
            if (element is JsonPrimitive) {
                element.longOrNull ?: run {
                    val str = element.content
                    TimestampSerializer.parseIsoToEpoch(str)
                }
            } else 0L
        } else {
            try {
                decoder.decodeLong()
            } catch (_: Exception) {
                try {
                    val str = decoder.decodeString()
                    TimestampSerializer.parseIsoToEpoch(str)
                } catch (_: Exception) {
                    0L
                }
            }
        }
    }
}

// MARK: - Health Sub Tabs

enum class HealthSubTab(val displayName: String) {
    OVERVIEW("Overview"),
    READINESS("Readiness"),
    SLEEP("Sleep Studio"),
    STRESS("Stress Studio"),
    VITALS("Heart & Vitals"),
    TRENDS("Trends");

    val shortTitle: String
        get() = when (this) {
            OVERVIEW -> "Overview"
            READINESS -> "Readiness"
            SLEEP -> "Sleep"
            STRESS -> "Stress"
            VITALS -> "Vitals"
            TRENDS -> "Trends"
        }
}

// MARK: - Health Metric Types

@Serializable
enum class HealthMetricType(val rawKey: String, val displayName: String, val defaultUnit: String) {
    // Activity
    @SerialName("steps") STEPS("steps", "Steps", "count"),
    @SerialName("active_energy") ACTIVE_ENERGY("active_energy", "Active Calories", "kcal"),
    @SerialName("basal_energy") BASAL_ENERGY("basal_energy", "Resting Energy", "kcal"),
    @SerialName("distance") DISTANCE("distance", "Distance", "km"),
    @SerialName("floors_climbed") FLOORS_CLIMBED("floors_climbed", "Floors Climbed", "count"),
    @SerialName("walking_speed") WALKING_SPEED("walking_speed", "Walking Speed", "km/h"),
    @SerialName("running_speed") RUNNING_SPEED("running_speed", "Running Speed", "km/h"),
    @SerialName("cycling_power") CYCLING_POWER("cycling_power", "Cycling Power", "W"),
    @SerialName("cycling_cadence") CYCLING_CADENCE("cycling_cadence", "Cycling Cadence", "rpm"),
    @SerialName("workout_duration") WORKOUT_DURATION("workout_duration", "Workout Duration", "min"),

    // Cardiovascular & Vitals
    @SerialName("heart_rate") HEART_RATE("heart_rate", "Heart Rate", "bpm"),
    @SerialName("resting_heart_rate") RESTING_HEART_RATE("resting_heart_rate", "Resting HR", "bpm"),
    @SerialName("hrv_sdnn") HRV_SDNN("hrv_sdnn", "HRV (SDNN)", "ms"),
    @SerialName("hrv_rmssd") HRV_RMSSD("hrv_rmssd", "HRV (RMSSD)", "ms"),
    @SerialName("respiratory_rate") RESPIRATORY_RATE("respiratory_rate", "Respiratory Rate", "br/min"),
    @SerialName("oxygen_saturation") OXYGEN_SATURATION("oxygen_saturation", "Blood Oxygen (SpO2)", "%"),
    @SerialName("blood_pressure_systolic") BLOOD_PRESSURE_SYSTOLIC("blood_pressure_systolic", "Systolic BP", "mmHg"),
    @SerialName("blood_pressure_diastolic") BLOOD_PRESSURE_DIASTOLIC("blood_pressure_diastolic", "Diastolic BP", "mmHg"),
    @SerialName("blood_glucose") BLOOD_GLUCOSE("blood_glucose", "Blood Glucose", "mg/dL"),
    @SerialName("body_temperature") BODY_TEMPERATURE("body_temperature", "Body Temperature", "°C"),

    // Sleep
    @SerialName("sleep_duration") SLEEP_DURATION("sleep_duration", "Sleep Duration", "min"),
    @SerialName("sleep_deep") SLEEP_DEEP("sleep_deep", "Deep Sleep", "min"),
    @SerialName("sleep_rem") SLEEP_REM("sleep_rem", "REM Sleep", "min"),
    @SerialName("sleep_light") SLEEP_LIGHT("sleep_light", "Light Sleep", "min"),
    @SerialName("sleep_awake") SLEEP_AWAKE("sleep_awake", "Awake Time", "min"),
    @SerialName("nap_duration") NAP_DURATION("nap_duration", "Daytime Naps", "min"),

    // Body Composition
    @SerialName("weight") WEIGHT("weight", "Weight", "kg"),
    @SerialName("body_fat_percentage") BODY_FAT_PERCENTAGE("body_fat_percentage", "Body Fat", "%"),
    @SerialName("lean_body_mass") LEAN_BODY_MASS("lean_body_mass", "Lean Mass", "kg"),
    @SerialName("height") HEIGHT("height", "Height", "cm"),
    @SerialName("bmi") BMI("bmi", "BMI", "kg/m²"),
    @SerialName("bone_mass") BONE_MASS("bone_mass", "Bone Mass", "kg"),

    // Wellness & Lifestyle
    @SerialName("hydration") HYDRATION("hydration", "Hydration", "ml"),
    @SerialName("mindful_session") MINDFUL_SESSION("mindful_session", "Mindfulness", "min"),
    @SerialName("stress") STRESS("stress", "Stress Score", "pts"),
    @SerialName("pai") PAI("pai", "PAI Score", "pts"),
    @SerialName("readiness") READINESS("readiness", "Readiness Score", "pts");

    companion object {
        fun from(rawString: String): HealthMetricType? {
            val norm = rawString.trim().lowercase()
                .replace("_", "")
                .replace(" ", "")
                .replace("-", "")

            return when (norm) {
                "steps", "stepcount" -> STEPS
                "activeenergy", "activecalories", "calories", "energy" -> ACTIVE_ENERGY
                "basalenergy", "basalenergyburned", "restingenergy", "restingcalories" -> BASAL_ENERGY
                "distance", "distancewalkingrunning" -> DISTANCE
                "floorsclimbed", "flightsclimbed", "floors" -> FLOORS_CLIMBED
                "walkingspeed" -> WALKING_SPEED
                "runningspeed" -> RUNNING_SPEED
                "cyclingpower" -> CYCLING_POWER
                "cyclingcadence" -> CYCLING_CADENCE
                "workoutduration" -> WORKOUT_DURATION
                "heartrate", "hr", "latestheartrate", "latesthr" -> HEART_RATE
                "restingheartrate", "rhr" -> RESTING_HEART_RATE
                "hrv", "hrvsdnn", "heartratevariabilitysdnn", "heartratevariability" -> HRV_SDNN
                "hrvrmssd", "heartratevariabilityrmssd" -> HRV_RMSSD
                "respiratoryrate", "resp", "respiration" -> RESPIRATORY_RATE
                "oxygensaturation", "spo2", "bloodoxygen" -> OXYGEN_SATURATION
                "bloodpressuresystolic", "systolic" -> BLOOD_PRESSURE_SYSTOLIC
                "bloodpressurediastolic", "diastolic" -> BLOOD_PRESSURE_DIASTOLIC
                "bloodglucose", "glucose" -> BLOOD_GLUCOSE
                "bodytemperature", "temperature", "temp" -> BODY_TEMPERATURE
                "sleepduration", "sleep" -> SLEEP_DURATION
                "sleepdeep", "sleepstagedeep" -> SLEEP_DEEP
                "sleeprem", "sleepstagerem" -> SLEEP_REM
                "sleeplight", "sleepcore", "sleepstagelight", "sleepstagecore" -> SLEEP_LIGHT
                "sleepawake", "sleepstageawake" -> SLEEP_AWAKE
                "napduration", "sleepnap", "nap" -> NAP_DURATION
                "weight", "bodymass" -> WEIGHT
                "bodyfatpercentage", "bodyfat" -> BODY_FAT_PERCENTAGE
                "leanbodymass", "leanmass" -> LEAN_BODY_MASS
                "height" -> HEIGHT
                "bmi", "bodymassindex" -> BMI
                "bonemass" -> BONE_MASS
                "hydration", "water", "dietarywater" -> HYDRATION
                "mindfulsession", "mindfulness" -> MINDFUL_SESSION
                "stress" -> STRESS
                "pai" -> PAI
                "readiness" -> READINESS
                else -> null
            }
        }
    }
}

@OptIn(kotlinx.serialization.ExperimentalSerializationApi::class)
object NullableTimestampSerializer : KSerializer<Long?> {
    override val descriptor: SerialDescriptor = PrimitiveSerialDescriptor("NullableTimestampSerializer", PrimitiveKind.STRING)

    override fun serialize(encoder: Encoder, value: Long?) {
        if (value != null) {
            encoder.encodeString(java.time.Instant.ofEpochMilli(value).toString())
        } else {
            encoder.encodeNull()
        }
    }

    override fun deserialize(decoder: Decoder): Long? {
        val jsonInput = decoder as? JsonDecoder
        if (jsonInput != null) {
            val element = jsonInput.decodeJsonElement()
            if (element is JsonNull) return null
            if (element is JsonPrimitive) {
                return element.content.toLongOrNull() ?: TimestampSerializer.parseIsoToEpoch(element.content)
            }
            return null
        }
        return try {
            decoder.decodeLong()
        } catch (_: Exception) {
            try {
                val str = decoder.decodeString()
                TimestampSerializer.parseIsoToEpoch(str)
            } catch (_: Exception) {
                null
            }
        }
    }
}

// MARK: - Supabase Raw Telemetry Record

@Serializable
data class HealthTelemetryRecord(
    val id: String = UUID.randomUUID().toString(),
    @SerialName("user_id") val userId: String = "local_user",
    val type: String,
    val value: Double? = null,
    val unit: String? = null,
    @Serializable(with = TimestampSerializer::class)
    @SerialName("start_time") val startTime: Long, // Epoch ms
    @Serializable(with = NullableTimestampSerializer::class)
    @SerialName("end_time") val endTime: Long? = null, // Epoch ms
    @SerialName("source_device") val sourceDevice: String? = null,
    @Serializable(with = NullableTimestampSerializer::class)
    @SerialName("created_at") val createdAt: Long? = null,
    @SerialName("external_id") val externalId: String? = null,
    @SerialName("source_id") val sourceId: String? = null,
    val semantics: String? = null,
    @kotlinx.serialization.Transient
    val hostDeviceName: String? = null,
    @kotlinx.serialization.Transient
    val sensorSourceName: String? = null,
    @kotlinx.serialization.Transient
    val sourceDeviceKey: String? = null,
    @kotlinx.serialization.Transient
    val sourceColor: String? = null,
    @kotlinx.serialization.Transient
    val minValue: Double? = null,
    @kotlinx.serialization.Transient
    val maxValue: Double? = null,
    @kotlinx.serialization.Transient
    val sampleCount: Int? = null,
    @SerialName("tz_offset_min") val tzOffsetMin: Int? = null,
    @SerialName("local_date") val localDate: String? = null
) {
    val effectiveSourceKey: String
        get() = sourceDeviceKey?.takeIf { it.isNotEmpty() } ?: sourceDevice ?: "Unknown"

    val effectiveColor: String
        get() = sourceColor?.takeIf { it.isNotEmpty() } ?: DeviceColorPalette.getColorForSource(effectiveSourceKey)

    val normalizedType: String
        get() = type.trim().lowercase().replace("_", "").replace(" ", "")

    val isHeartRate: Boolean
        get() = normalizedType == "heartrate" || normalizedType == "hr"

    val isLatestHeartRate: Boolean
        get() = normalizedType == "latestheartrate" || normalizedType == "latesthr"

    val isSteps: Boolean
        get() = normalizedType == "steps" || normalizedType == "stepcount"

    val isSleep: Boolean
        get() = normalizedType.startsWith("sleep")

    val isSleepStage: Boolean
        get() = normalizedType.startsWith("sleepstage") ||
                normalizedType == "sleepdeep" ||
                normalizedType == "sleeprem" ||
                normalizedType == "sleeplight" ||
                normalizedType == "sleepcore" ||
                normalizedType == "sleepawake"

    val isNap: Boolean
        get() = normalizedType == "sleepnap" || normalizedType == "nap"

    val durationSeconds: Double
        get() {
            if (value != null && value > 0) {
                val u = unit?.trim()?.lowercase() ?: ""
                if (u in listOf("hours", "hour", "h", "hr")) return value * 3600.0
                if (u in listOf("minutes", "minute", "min", "m")) return value * 60.0
                if (u in listOf("seconds", "sec", "s")) return value
            }
            if (endTime != null && endTime > startTime) {
                return (endTime - startTime) / 1000.0
            }
            return 0.0
        }

    val effectiveEndTime: Long
        get() {
            if (durationSeconds > 0) {
                return startTime + (durationSeconds * 1000).toLong()
            }
            if (endTime != null && endTime > startTime) {
                return endTime
            }
            return startTime
        }

    val sleepStageType: SleepStageType
        get() {
            val norm = normalizedType
            return when {
                norm.contains("deep") -> SleepStageType.DEEP
                norm.contains("rem") -> SleepStageType.REM
                norm.contains("awake") || norm.contains("wake") -> SleepStageType.AWAKE
                norm.contains("light") || norm.contains("core") -> SleepStageType.LIGHT
                else -> SleepStageType.UNKNOWN
            }
        }
}

// MARK: - Supabase Daily Vital Metric Record

@Serializable
data class VitalMetricRecord(
    val id: String = UUID.randomUUID().toString(),
    @SerialName("user_id") val userId: String = "local_user",
    val type: String,
    val value: Double,
    val unit: String? = null,
    val date: String, // ISO date "yyyy-MM-dd"
    @SerialName("source_device") val sourceDevice: String? = null,
    @Serializable(with = NullableTimestampSerializer::class)
    @SerialName("created_at") val createdAt: Long? = null,
    @Serializable(with = NullableTimestampSerializer::class)
    @SerialName("updated_at") val updatedAt: Long? = null,
    @Serializable(with = NullableTimestampSerializer::class)
    @SerialName("synced_at") val syncedAt: Long? = null
) {
    val metricType: HealthMetricType?
        get() = HealthMetricType.from(type)
}

// MARK: - Sleep Stages & Sessions

object SleepStageTypeSerializer : KSerializer<SleepStageType> {
    override val descriptor: SerialDescriptor =
        PrimitiveSerialDescriptor("SleepStageType", PrimitiveKind.STRING)

    override fun serialize(encoder: Encoder, value: SleepStageType) {
        encoder.encodeString(value.rawValue)
    }

    override fun deserialize(decoder: Decoder): SleepStageType {
        val str = try {
            if (decoder is JsonDecoder) {
                decoder.decodeJsonElement().jsonPrimitive.content
            } else {
                decoder.decodeString()
            }
        } catch (_: Exception) {
            ""
        }
        return SleepStageType.from(str)
    }
}

@Serializable(with = SleepStageTypeSerializer::class)
enum class SleepStageType(val rawValue: String, val hexColor: String, val sortOrder: Int) {
    @SerialName("Awake") AWAKE("Awake", "#FF7043", 0), // Coral Orange
    @SerialName("REM") REM("REM", "#26C6DA", 1),       // Cyan Glow
    @SerialName("Light") LIGHT("Light", "#42A5F5", 2), // Sky Blue
    @SerialName("Deep") DEEP("Deep", "#3949AB", 3),    // Indigo Midnight
    @SerialName("Unknown") UNKNOWN("Unknown", "#78909C", 4); // Muted Slate

    companion object {
        fun from(raw: String?): SleepStageType {
            val clean = raw?.trim()?.lowercase() ?: return UNKNOWN
            return when {
                clean == "awake" || clean == "wake" || clean == "out_of_bed" -> AWAKE
                clean == "rem" -> REM
                clean == "light" || clean == "core" -> LIGHT
                clean == "deep" -> DEEP
                else -> UNKNOWN
            }
        }
    }
}

@OptIn(ExperimentalSerializationApi::class)
@Serializable
data class SleepStageRecord(
    val id: String = UUID.randomUUID().toString(),
    @SerialName("stage_type") @JsonNames("stage_type", "stageType")
    val stageType: SleepStageType,
    @Serializable(with = TimestampSerializer::class)
    @SerialName("start_time") @JsonNames("start_time", "startTime")
    val startTime: Long, // Epoch ms
    @Serializable(with = TimestampSerializer::class)
    @SerialName("end_time") @JsonNames("end_time", "endTime")
    val endTime: Long,   // Epoch ms
    @SerialName("duration_seconds") @JsonNames("duration_seconds", "durationSeconds")
    val durationSeconds: Double = max(0.0, (endTime - startTime) / 1000.0),
    @SerialName("source_device") @JsonNames("source_device", "sourceDevice")
    val sourceDevice: String? = null
) {
    val durationMinutes: Double
        get() = durationSeconds / 60.0
}

@OptIn(ExperimentalSerializationApi::class)
@Serializable
data class SleepSession(
    val id: String = UUID.randomUUID().toString(),
    @Serializable(with = FlexibleTimestampSerializer::class)
    @JsonNames("start_time", "startTime")
    val startTime: Long,
    @Serializable(with = FlexibleTimestampSerializer::class)
    @JsonNames("end_time", "endTime")
    val endTime: Long,
    @JsonNames("is_nap", "isNap")
    val isNap: Boolean = false,
    val stages: List<SleepStageRecord> = emptyList(),
    @JsonNames("source_device", "sourceDevice")
    val sourceDevice: String = "Unknown",
    @JsonNames("has_granular_hypnogram", "hasGranularHypnogram")
    val hasGranularHypnogram: Boolean = false
) {
    val deepSeconds: Double
        get() = stages.filter { it.stageType == SleepStageType.DEEP }.sumOf { it.durationSeconds }

    val remSeconds: Double
        get() = stages.filter { it.stageType == SleepStageType.REM }.sumOf { it.durationSeconds }

    val lightSeconds: Double
        get() = stages.filter { it.stageType == SleepStageType.LIGHT }.sumOf { it.durationSeconds }

    val awakeSeconds: Double
        get() = stages.filter { it.stageType == SleepStageType.AWAKE }.sumOf { it.durationSeconds }

    val asleepSeconds: Double
        get() {
            val asleepStages = deepSeconds + remSeconds + lightSeconds
            if (asleepStages > 0) return asleepStages
            return max(0.0, durationSeconds - awakeSeconds)
        }

    val durationSeconds: Double
        get() {
            val totalStages = deepSeconds + remSeconds + lightSeconds + awakeSeconds
            val span = max(0.0, (endTime - startTime) / 1000.0)
            if (stages.isEmpty() || totalStages <= 0.0) {
                return max(span, totalStages)
            }
            val untrackedBreaks = computeUntrackedBreakSeconds(stages, startTime, endTime)
            val effectiveSpan = max(0.0, span - untrackedBreaks)
            if (effectiveSpan > totalStages * 1.35) {
                return totalStages
            }
            return max(effectiveSpan, totalStages)
        }

    /**
     * Derives explorable sleep segments (`Stage 1`, `Stage 2`, ...) on-the-fly when a nocturnal
     * session contains 2+ sleep episodes separated either by an untracked break (>= 45m) or a
     * sustained wake interval (>= 45m) flanked by >= 20m of real sleep on each side.
     * Returns an empty list for standard single-segment nights.
     */
    val sleepSegments: List<SleepSession>
        get() {
            if (isNap || stages.size < 2) return emptyList()
            val minBreakMs = 45L * 60L * 1000L
            val minBreakSec = 45.0 * 60.0
            val minSegmentAsleepSec = 20.0 * 60.0

            val sorted = stages.sortedBy { it.startTime }

            // 1. Split on untracked gaps >= 45 minutes
            val contiguousRuns = mutableListOf<MutableList<SleepStageRecord>>()
            var currentRun = mutableListOf(sorted[0])
            var runCursorEnd = sorted[0].endTime

            for (i in 1 until sorted.size) {
                val st = sorted[i]
                val gapMs = st.startTime - runCursorEnd
                if (gapMs >= minBreakMs) {
                    contiguousRuns.add(currentRun)
                    currentRun = mutableListOf(st)
                    runCursorEnd = st.endTime
                } else {
                    currentRun.add(st)
                    if (st.endTime > runCursorEnd) {
                        runCursorEnd = st.endTime
                    }
                }
            }
            contiguousRuns.add(currentRun)

            // 2. Within each contiguous run, split on sustained Awake blocks >= 45m flanked by >= 20m sleep
            fun splitOnSustainedAwake(run: List<SleepStageRecord>): List<List<SleepStageRecord>> {
                var idx = 0
                while (idx < run.size) {
                    if (run[idx].stageType == SleepStageType.AWAKE) {
                        var endIdx = idx
                        var awakeDur = run[idx].durationSeconds
                        while (endIdx + 1 < run.size && run[endIdx + 1].stageType == SleepStageType.AWAKE) {
                            endIdx += 1
                            awakeDur += run[endIdx].durationSeconds
                        }
                        if (awakeDur >= minBreakSec) {
                            val before = run.subList(0, idx)
                            val after = run.subList(endIdx + 1, run.size)
                            val beforeAsleep = before.filter { it.stageType != SleepStageType.AWAKE }.sumOf { it.durationSeconds }
                            val afterAsleep = after.filter { it.stageType != SleepStageType.AWAKE }.sumOf { it.durationSeconds }
                            if (beforeAsleep >= minSegmentAsleepSec && afterAsleep >= minSegmentAsleepSec) {
                                return listOf(before) + splitOnSustainedAwake(after)
                            }
                        }
                        idx = endIdx + 1
                    } else {
                        idx += 1
                    }
                }
                return listOf(run)
            }

            val candidateLists = contiguousRuns
                .flatMap { splitOnSustainedAwake(it) }
                .filter { list ->
                    val asleep = list.filter { it.stageType != SleepStageType.AWAKE }.sumOf { it.durationSeconds }
                    asleep >= minSegmentAsleepSec
                }

            if (candidateLists.size < 2) return emptyList()

            return candidateLists.mapIndexedNotNull { index, segStages ->
                val segStart = segStages.firstOrNull()?.startTime ?: return@mapIndexedNotNull null
                val segEnd = segStages.maxOfOrNull { it.endTime } ?: return@mapIndexedNotNull null
                SleepSession(
                    id = "${id}_seg_${index + 1}",
                    startTime = segStart,
                    endTime = segEnd,
                    isNap = false,
                    stages = segStages,
                    sourceDevice = sourceDevice,
                    hasGranularHypnogram = hasGranularHypnogram
                )
            }
        }

    val awakeCount: Int
        get() = stages.count { it.stageType == SleepStageType.AWAKE }

    val deepPercent: Int
        get() = if (asleepSeconds > 0) ((deepSeconds / asleepSeconds) * 100).roundToInt() else 0

    val remPercent: Int
        get() = if (asleepSeconds > 0) ((remSeconds / asleepSeconds) * 100).roundToInt() else 0

    val lightPercent: Int
        get() = if (asleepSeconds > 0) ((lightSeconds / asleepSeconds) * 100).roundToInt() else 0

    val awakePercent: Int
        get() = if (durationSeconds > 0) ((awakeSeconds / durationSeconds) * 100).roundToInt() else 0

    val restorativePercent: Int
        get() = deepPercent + remPercent

    val efficiencyPercent: Int
        get() {
            if (durationSeconds <= 0) return 85
            val raw = ((asleepSeconds / durationSeconds) * 100).roundToInt()
            return min(max(raw, 10), 100)
        }

    val sleepScore: Int
        get() {
            if (asleepSeconds <= 0) return 0
            val asleepHours = asleepSeconds / 3600.0

            // 1. Duration score (max 40 pts, benchmark 7.5h - 9.0h)
            val durationScore = when {
                asleepHours in 7.5..9.0 -> 38.0 + min((asleepHours - 7.5) / 1.5 * 2.0, 2.0)
                asleepHours > 9.0 -> max(34.0, 40.0 - (asleepHours - 9.0) * 2.0)
                asleepHours >= 7.0 -> 34.0 + (asleepHours - 7.0) / 0.5 * 4.0
                asleepHours >= 6.0 -> 24.0 + (asleepHours - 6.0) * 10.0
                asleepHours >= 5.0 -> 14.0 + (asleepHours - 5.0) * 10.0
                else -> max(0.0, (asleepHours / 5.0) * 14.0)
            }

            // 2. Efficiency score (max 25 pts, clinical baseline >= 88%)
            val eff = efficiencyPercent.toDouble()
            val effScore = when {
                eff >= 95.0 -> 25.0
                eff >= 90.0 -> 21.0 + ((eff - 90.0) / 5.0) * 4.0
                eff >= 85.0 -> 16.0 + ((eff - 85.0) / 5.0) * 5.0
                eff >= 80.0 -> 10.0 + ((eff - 80.0) / 5.0) * 6.0
                else -> max(0.0, (eff / 80.0) * 10.0)
            }

            // 3. Restorative Architecture (max 25 pts: Deep up to 13, REM up to 12)
            val dp = deepPercent.toDouble()
            val deepScore = when {
                dp >= 16.0 -> 11.0 + min(((dp - 16.0) / 6.0) * 2.0, 2.0)
                dp >= 10.0 -> 6.0 + ((dp - 10.0) / 6.0) * 5.0
                else -> max(0.0, (dp / 10.0) * 6.0)
            }

            val rp = remPercent.toDouble()
            val remScore = when {
                rp >= 20.0 -> 10.0 + min(((rp - 20.0) / 5.0) * 2.0, 2.0)
                rp >= 14.0 -> 5.0 + ((rp - 14.0) / 6.0) * 5.0
                else -> max(0.0, (rp / 14.0) * 5.0)
            }
            val qualScore = deepScore + remScore

            // 4. Restfulness & Sleep Continuity (max 10 pts)
            val awakeCount = stages.count { it.stageType == SleepStageType.AWAKE }
            val awakeMinutes = awakeSeconds / 60.0

            val awakeCountPenalty = when {
                awakeCount <= 2 -> 0.0
                awakeCount <= 4 -> 1.5
                else -> min(1.5 + (awakeCount - 4) * 0.75, 5.0)
            }

            val awakeDurationPenalty = if (awakeMinutes <= 25.0) {
                0.0
            } else {
                min(((awakeMinutes - 25.0) / 10.0) * 1.0, 5.0)
            }

            val restfulnessScore = max(1.0, 10.0 - awakeCountPenalty - awakeDurationPenalty)

            val total = (durationScore + effScore + qualScore + restfulnessScore).roundToInt()
            return min(max(total, 0), 100)
        }

    val sleepQualityRating: String
        get() = when (sleepScore) {
            in 85..100 -> "Optimal"
            in 75 until 85 -> "Good"
            in 60 until 75 -> "Fair"
            in 1 until 60 -> "Restless"
            else -> "No Data"
        }

    val totalAsleepFormatted: String
        get() = formatTimeSpan(asleepSeconds)

    val timeInBedFormatted: String
        get() = formatTimeSpan(durationSeconds)

    val deepFormatted: String
        get() = formatTimeSpan(deepSeconds)

    val remFormatted: String
        get() = formatTimeSpan(remSeconds)

    val lightFormatted: String
        get() = formatTimeSpan(lightSeconds)

    val awakeFormatted: String
        get() = formatTimeSpan(awakeSeconds)

    val bedtimeFormatted: String
        get() = timeFormatter.format(Date(startTime))

    val wakeTimeFormatted: String
        get() = timeFormatter.format(Date(endTime))

    companion object {
        private val timeFormatter = SimpleDateFormat("HH:mm", Locale.getDefault())

        private fun computeUntrackedBreakSeconds(
            stages: List<SleepStageRecord>,
            sessionStartMs: Long,
            sessionEndMs: Long,
            minBreakMs: Long = 45L * 60L * 1000L
        ): Double {
            val sorted = stages.sortedBy { it.startTime }
            val first = sorted.firstOrNull() ?: return 0.0
            var untrackedMs = 0L

            val leadingGap = first.startTime - sessionStartMs
            if (leadingGap >= minBreakMs) {
                untrackedMs += leadingGap
            }

            var cursorEnd = first.endTime
            for (i in 1 until sorted.size) {
                val curr = sorted[i]
                val gap = curr.startTime - cursorEnd
                if (gap >= minBreakMs) {
                    untrackedMs += gap
                }
                if (curr.endTime > cursorEnd) {
                    cursorEnd = curr.endTime
                }
            }

            val trailingGap = sessionEndMs - cursorEnd
            if (trailingGap >= minBreakMs) {
                untrackedMs += trailingGap
            }

            return untrackedMs / 1000.0
        }

        fun formatTimeSpan(seconds: Double): String {
            if (seconds <= 0) return "--"
            val totalMin = (seconds / 60.0).roundToInt()
            val hours = totalMin / 60
            val mins = totalMin % 60
            return if (hours > 0) "${hours}h ${mins}m" else "${mins}m"
        }
    }
}

@OptIn(ExperimentalSerializationApi::class)
@Serializable
data class NapSession(
    val id: String = UUID.randomUUID().toString(),
    @Serializable(with = FlexibleTimestampSerializer::class)
    @JsonNames("start_time", "startTime")
    val startTime: Long,
    @Serializable(with = FlexibleTimestampSerializer::class)
    @JsonNames("end_time", "endTime")
    val endTime: Long,
    @JsonNames("duration_seconds", "durationSeconds")
    val durationSeconds: Double = max(0.0, (endTime - startTime) / 1000.0),
    @JsonNames("source_device", "sourceDevice")
    val sourceDevice: String = "Unknown"
) {
    val formattedDuration: String
        get() = SleepSession.formatTimeSpan(durationSeconds)

    val timeRangeFormatted: String
        get() {
            val f = SimpleDateFormat("HH:mm", Locale.getDefault())
            return "${f.format(Date(startTime))} - ${f.format(Date(endTime))}"
        }
}

// MARK: - Cardiovascular & Zones

object HeartRateZoneSerializer : KSerializer<HeartRateZone> {
    override val descriptor: SerialDescriptor = PrimitiveSerialDescriptor("HeartRateZone", PrimitiveKind.STRING)

    override fun serialize(encoder: Encoder, value: HeartRateZone) {
        encoder.encodeString(value.displayName)
    }

    override fun deserialize(decoder: Decoder): HeartRateZone {
        val name = try {
            decoder.decodeString()
        } catch (_: Exception) {
            return HeartRateZone.RESTING
        }
        return HeartRateZone.entries.firstOrNull {
            it.name.equals(name, ignoreCase = true) ||
            it.displayName.equals(name, ignoreCase = true) ||
            it.name.replace("_", "").equals(name.replace(" ", ""), ignoreCase = true)
        } ?: HeartRateZone.RESTING
    }
}

@Serializable(with = HeartRateZoneSerializer::class)
enum class HeartRateZone(val displayName: String, val bpmRangeText: String, val hexColor: String) {
    RESTING("Resting", "< 100 bpm", "#42A5F5"), // Blue
    FAT_BURN("Fat Burn", "100 - 119 bpm", "#66BB6A"), // Green
    CARDIO("Cardio", "120 - 149 bpm", "#FFA726"), // Orange
    PEAK("Peak", "≥ 150 bpm", "#EF5350"); // Red

    companion object {
        fun zoneFor(bpm: Double): HeartRateZone = when {
            bpm < 100 -> RESTING
            bpm < 120 -> FAT_BURN
            bpm < 150 -> CARDIO
            else -> PEAK
        }
    }
}

@OptIn(ExperimentalSerializationApi::class)
@Serializable
data class IntradayHeartRatePoint(
    val id: String = UUID.randomUUID().toString(),
    @Serializable(with = FlexibleTimestampSerializer::class)
    val timestamp: Long,
    val bpm: Double,
    val zone: HeartRateZone = HeartRateZone.zoneFor(bpm),
    @JsonNames("source_device", "sourceDevice")
    val sourceDevice: String? = null
)

// MARK: - Activity & Trends

@Serializable
data class HourlyStepBucket(
    val id: Int = 0, // 0 - 23 hour of day
    val hour: Int,
    val steps: Int
) {
    val hourFormatted: String
        get() = String.format(Locale.getDefault(), "%02d:00", hour)
}

@Serializable
data class DailyMetricTrendPoint(
    val id: String = UUID.randomUUID().toString(),
    val date: Long,
    val value: Double,
    val target: Double? = null,
    val isCompleteDay: Boolean = true
) {
    val dayName: String
        get() = SimpleDateFormat("EEE", Locale.getDefault()).format(Date(date))

    val shortDateFormatted: String
        get() = SimpleDateFormat("d MMM", Locale.getDefault()).format(Date(date))
}

// MARK: - Device Classification

sealed class DeviceSource(val displayName: String, val identifier: String) {
    object Oura : DeviceSource("Oura Ring", "oura_ring")
    object AppleWatch : DeviceSource("Apple Watch Ultra 2", "apple_watch_ultra_2")
    object PixelWatch : DeviceSource("Pixel Watch 5", "pixel_watch_5")
    object Fitbit : DeviceSource("Pixel Watch 5", "pixel_watch_5")
    object OnePlus : DeviceSource("OnePlus Watch 3", "oneplus_watch_3")
    object Amazfit : DeviceSource("Amazfit Balance", "amazfit")
    object Huawei : DeviceSource("Huawei Watch GT 5 Pro", "huawei")
    object Garmin : DeviceSource("Garmin", "garmin")
    object Whoop : DeviceSource("Whoop", "whoop")
    object Withings : DeviceSource("Withings", "withings")
    object Polar : DeviceSource("Polar", "polar")
    object HealthKit : DeviceSource("Schmitz (iPhone)", "schmitz_iphone")
    object HealthConnect : DeviceSource("Trapper (Pixel 9 Pro)", "trapper_pixel9")
    object SamsungHealth : DeviceSource("Radar (Galaxy Z Fold 8)", "radar_fold8")
    object Manual : DeviceSource("Manual Entry", "manual")
    data class Other(val name: String) : DeviceSource(name, name)

    val sortPriority: Int
        get() = when (this) {
            is Oura -> 1
            is AppleWatch -> 2
            is PixelWatch, is Fitbit -> 3
            is OnePlus -> 4
            is Amazfit, is Huawei, is Garmin, is Whoop, is Withings, is Polar -> 5
            is HealthKit, is HealthConnect, is SamsungHealth -> 10
            is Manual -> 20
            is Other -> 15
        }

    val isWearable: Boolean
        get() = when (this) {
            is Oura, is AppleWatch, is PixelWatch, is Fitbit, is OnePlus,
            is Amazfit, is Huawei, is Garmin, is Whoop, is Withings, is Polar -> true
            is HealthKit, is HealthConnect, is SamsungHealth, is Manual -> false
            is Other -> {
                val lower = name.lowercase()
                lower.contains("watch") || lower.contains("oura") || lower.contains("ring") || lower.contains("fitbit")
            }
        }

    val colorHex: String
        get() = DeviceColorPalette.getColorForSource(displayName)

    val iconType: DeviceIconType
        get() = when (this) {
            is AppleWatch, is Amazfit, is OnePlus, is Huawei, is Fitbit, is PixelWatch, is Garmin, is Whoop, is Polar, is Withings -> DeviceIconType.WATCH
            is Oura -> DeviceIconType.RING
            is HealthKit, is HealthConnect, is SamsungHealth -> DeviceIconType.PHONE
            is Manual -> DeviceIconType.MANUAL
            is Other -> {
                val lower = name.lowercase()
                when {
                    lower.contains("oura") || lower.contains("ring") -> DeviceIconType.RING
                    lower.contains("watch") || lower.contains("fitbit") || lower.contains("band") -> DeviceIconType.WATCH
                    lower.contains("phone") || lower.contains("pixel") || lower.contains("samsung") || lower.contains("fold") || lower.contains("iphone") || lower.contains("schmitz") || lower.contains("trapper") || lower.contains("radar") -> DeviceIconType.PHONE
                    else -> DeviceIconType.SENSOR
                }
            }
        }

    val isVirtualEngine: Boolean
        get() = when (this) {
            is Manual -> true
            is Other -> {
                val lower = name.lowercase().trim()
                lower.isEmpty() ||
                lower == "unknown" ||
                lower == "canonical" ||
                lower.contains("canonical engine") ||
                lower.contains("stresswatch") ||
                lower.contains("stress-engine") ||
                lower.contains("daily biometric") ||
                lower.contains("biometric engine") ||
                lower.contains("computed") ||
                lower.contains("bubbles") ||
                lower.contains("macos") ||
                lower == "mac" ||
                lower.contains("windows") ||
                lower.contains("desktop")
            }
            else -> false
        }

    companion object {
        fun from(name: String?): DeviceSource {
            val clean = name?.trim() ?: return Other("Unknown")
            if (clean.isEmpty()) return Other("Unknown")
            val lower = clean.lowercase()

            // 1. Virtual / Desktop / Non-Hardware Filters
            if (lower == "unknown" || lower == "canonical" || lower.contains("canonical engine") ||
                lower.contains("stresswatch") || lower.contains("stress-engine") ||
                lower.contains("biometric engine") || lower.contains("daily biometric") ||
                lower.contains("computed") || lower.contains("bubbles") ||
                lower == "mac" || lower.contains("macos") || lower.contains("windows") || lower.contains("desktop")
            ) {
                return Other(clean)
            }

            // 2. Smart Rings & Smartwatches (checked BEFORE host phone names like Trapper/Pixel/Schmitz/Radar!)
            return when {
                lower.contains("oura") -> Oura
                lower.contains("pixel watch") || lower.contains("fitbit") || lower.contains("google health") ||
                    lower.contains("wear.companion") || lower.contains("google.android.wearable") || lower == "trapper_pw5" -> PixelWatch
                lower.contains("oneplus") || lower.contains("heytap") || lower.contains("international") ||
                    lower.contains("ohealth") || lower.contains("oplus") -> OnePlus
                lower.contains("apple watch") || lower.contains("watchos") || lower.contains("ultra 2") || lower == "schmitz_ultra2" -> AppleWatch
                lower.contains("zepp") || lower.contains("amazfit") || lower.contains("huami") || lower.contains("balance") -> Amazfit
                lower.contains("huawei") || lower.contains("harmony") || lower.contains("gt 5") || lower.contains("gt5") -> Huawei
                lower.contains("garmin") -> Garmin
                lower.contains("whoop") -> Whoop
                lower.contains("withings") -> Withings
                lower.contains("polar") -> Polar

                // 3. Phones & On-Device System Sensors
                lower.contains("radar") || lower.contains("fold") || lower.contains("sm-f9") ||
                    lower.contains("shealth") || lower.contains("samsung") -> SamsungHealth
                lower.contains("trapper") || lower.contains("pixel 9") || lower.contains("j97428") ||
                    lower.contains("health connect") || lower.contains("healthconnect") ||
                    lower.contains("google.android.apps.fitness") || lower.contains("google fit") ||
                    lower == "android" -> HealthConnect
                lower.contains("schmitz") || lower.contains("iphone") || lower.contains("healthkit") ||
                    lower.contains("apple health") || lower == "ios" -> HealthKit
                lower.contains("manual") -> Manual
                else -> Other(clean)
            }
        }
    }
}

enum class DeviceIconType {
    WATCH,
    RING,
    HEALTH,
    PHONE,
    MANUAL,
    SENSOR
}

// MARK: - Sleep Recovery Status & Guidance

@Serializable
enum class SleepRecoveryStatus(val displayName: String, val hexColor: String) {
    OPTIMAL("Optimal Recovery", "#00E5FF"), // Electric Cyan
    GREAT("Great Recharging", "#00E676"),   // Emerald Green
    FAIR("Moderate Recovery", "#FFD600"),   // Amber Gold
    DEFICIT("Recovery Deficit", "#FF5252")  // Coral Crimson
}

data class SleepRecoveryVerdict(
    val id: String = UUID.randomUUID().toString(),
    val status: SleepRecoveryStatus,
    val headline: String,
    val narrative: String,
    val readinessScore: Int, // 0 - 100
    val physicalRepairRating: String, // "High", "Adequate", "Low"
    val cognitiveRestoreRating: String, // "High", "Adequate", "Low"
    val sleepContinuityRating: String // "Continuous", "Fragmented"
)

enum class SleepTipCategory(val displayName: String, val hexColor: String) {
    CIRCADIAN("Circadian Rhythm", "#FFB300"), // Amber Sun
    ENVIRONMENT("Bedroom Climate", "#40C4FF"), // Ice Blue
    NUTRITION("Evening Nutrition", "#FF8A80"), // Warm Coral
    WIND_DOWN("Vagal Wind-Down", "#B388FF")    // Soft Lavender
}

data class SleepActionableTip(
    val id: String = UUID.randomUUID().toString(),
    val category: SleepTipCategory,
    val title: String,
    val advice: String,
    val scientificRationale: String
)

data class SleepAIContext(
    val narrativeSynthesis: String,
    val suggestedPrompts: List<String>
)

object DeviceColorPalette {
    val PALETTE = listOf(
        "#00D09C", // Emerald (Oura green)
        "#3897F0", // Electric Blue (Pixel / Google)
        "#FF6B4A", // Coral / Orange (Activity)
        "#AF52DE", // Violet / Purple (HealthKit)
        "#FF2D55", // Rose / Crimson
        "#34C759", // Apple Green
        "#FF9500", // Amber
        "#5856D6", // Indigo
        "#00C7BE"  // Cyan / Teal
    )

    fun getColorForSource(sourceKey: String): String {
        val lower = sourceKey.lowercase().trim()
        if (lower.isEmpty()) return "#3897F0"
        return when {
            lower.contains("oura") -> "#00D09C"
            lower.contains("apple watch") || lower.contains("ultra 2") -> "#34C759"
            lower.contains("pixel watch") || lower.contains("fitbit") -> "#3897F0"
            lower.contains("oneplus") -> "#FF6B4A"
            lower.contains("schmitz") || lower.contains("iphone") -> "#AF52DE"
            lower.contains("trapper") || lower.contains("pixel 9") -> "#5856D6"
            lower.contains("radar") || lower.contains("fold") -> "#00C7BE"
            lower.contains("amazfit") || lower.contains("balance") -> "#FF9500"
            lower.contains("huawei") || lower.contains("gt 5") -> "#FF2D55"
            else -> {
                var hash = 0
                for (byte in sourceKey.toByteArray(Charsets.UTF_8)) {
                    hash = 31 * hash + byte.toInt()
                }
                val positiveHash = kotlin.math.abs(hash.toLong())
                PALETTE[(positiveHash % PALETTE.size).toInt()]
            }
        }
    }
}

