package com.intellidream.daily.health

import android.content.Context
import androidx.health.connect.client.HealthConnectClient
import androidx.health.connect.client.permission.HealthPermission
import androidx.health.connect.client.records.ActiveCaloriesBurnedRecord
import androidx.health.connect.client.records.HeartRateRecord
import androidx.health.connect.client.records.HeartRateVariabilityRmssdRecord
import androidx.health.connect.client.records.HydrationRecord
import androidx.health.connect.client.records.OxygenSaturationRecord
import androidx.health.connect.client.records.Record
import androidx.health.connect.client.records.RespiratoryRateRecord
import androidx.health.connect.client.records.RestingHeartRateRecord
import androidx.health.connect.client.records.SkinTemperatureRecord
import androidx.health.connect.client.records.SleepSessionRecord
import androidx.health.connect.client.records.StepsRecord
import androidx.health.connect.client.request.ReadRecordsRequest
import androidx.health.connect.client.time.TimeRangeFilter
import com.intellidream.daily.model.HealthTelemetryRecord
import com.intellidream.daily.model.SleepStageType
import androidx.health.connect.client.units.Volume
import java.time.Instant
import java.time.ZoneOffset
import java.time.temporal.ChronoUnit
import java.util.Calendar
import java.util.Date
import java.util.Locale
import kotlin.reflect.KClass

/**
 * Manages interactions with Android Health Connect SDK.
 * Gracefully handles scenarios where Health Connect is unavailable or unpermitted,
 * converting Health Connect records into unified [HealthTelemetryRecord] instances.
 */
class HealthConnectManager(private val context: Context) {

    private val healthConnectClient: HealthConnectClient? by lazy {
        if (HealthConnectClient.getSdkStatus(context) == HealthConnectClient.SDK_AVAILABLE) {
            HealthConnectClient.getOrCreate(context)
        } else {
            null
        }
    }

    val isAvailable: Boolean
        get() = HealthConnectClient.getSdkStatus(context) == HealthConnectClient.SDK_AVAILABLE

    val requiredPermissions: Set<String> = setOf(
        HealthPermission.getReadPermission(StepsRecord::class),
        HealthPermission.getReadPermission(HeartRateRecord::class),
        HealthPermission.getReadPermission(RestingHeartRateRecord::class),
        HealthPermission.getReadPermission(HeartRateVariabilityRmssdRecord::class),
        HealthPermission.getReadPermission(SleepSessionRecord::class),
        HealthPermission.getReadPermission(ActiveCaloriesBurnedRecord::class),
        HealthPermission.getReadPermission(OxygenSaturationRecord::class),
        HealthPermission.getReadPermission(HydrationRecord::class),
        HealthPermission.getWritePermission(HydrationRecord::class)
    )

    suspend fun writeHydrationRecord(amountMl: Double, timestamp: Long = System.currentTimeMillis()): Boolean {
        val client = healthConnectClient ?: return false
        return try {
            val instant = Instant.ofEpochMilli(timestamp)
            val record = HydrationRecord(
                startTime = instant,
                endTime = instant.plusSeconds(60),
                startZoneOffset = ZoneOffset.systemDefault().rules.getOffset(instant),
                endZoneOffset = ZoneOffset.systemDefault().rules.getOffset(instant),
                volume = Volume.milliliters(amountMl)
            )
            client.insertRecords(listOf(record))
            true
        } catch (e: Exception) {
            android.util.Log.w("HealthConnectManager", "Failed to write hydration to Health Connect", e)
            false
        }
    }

    suspend fun hasAllPermissions(): Boolean {
        val client = healthConnectClient ?: return false
        val granted = client.permissionController.getGrantedPermissions()
        return granted.containsAll(requiredPermissions)
    }

    suspend fun hasAnyPermissions(): Boolean {
        val client = healthConnectClient ?: return false
        val granted = client.permissionController.getGrantedPermissions()
        return granted.isNotEmpty()
    }

    suspend fun getGrantedPermissions(): Set<String> {
        val client = healthConnectClient ?: return emptySet()
        return client.permissionController.getGrantedPermissions()
    }

    fun getHostPhoneName(): String = getHostPhoneName(context)

    companion object {
        fun getHostPhoneName(context: Context): String {
            val model = android.os.Build.MODEL?.trim().orEmpty()
            val manufacturer = android.os.Build.MANUFACTURER?.trim().orEmpty()
            val isSamsungFold = model.startsWith("SM-F9", ignoreCase = true) ||
                    model.contains("Fold", ignoreCase = true) ||
                    manufacturer.equals("samsung", ignoreCase = true)

            try {
                val prefs = context.getSharedPreferences("daily_health_prefs", Context.MODE_PRIVATE)
                val nickname = prefs.getString("device_nickname", null)?.trim()
                if (!nickname.isNullOrEmpty()) return nickname
            } catch (_: Exception) {}

            try {
                val deviceName = android.provider.Settings.Global.getString(context.contentResolver, "device_name")?.trim()
                if (!deviceName.isNullOrEmpty()) {
                    if (deviceName.contains("radar", ignoreCase = true) || deviceName.contains("fold", ignoreCase = true)) {
                        return "Radar"
                    }
                    if (deviceName.contains("trapper", ignoreCase = true) || deviceName.contains("pixel", ignoreCase = true)) {
                        return "Trapper"
                    }
                    return deviceName
                }
            } catch (_: Exception) {}

            if (isSamsungFold) return "Radar"
            if (model.contains("Pixel", ignoreCase = true)) return "Trapper"
            return if (model.isNotEmpty()) model else "Trapper"
        }

        fun resolveCanonicalPhoneKey(hostName: String): String {
            val h = hostName.lowercase(Locale.ROOT)
            val model = android.os.Build.MODEL?.lowercase(Locale.ROOT).orEmpty()
            val manufacturer = android.os.Build.MANUFACTURER?.lowercase(Locale.ROOT).orEmpty()
            return if (h.contains("radar") || h.contains("fold") || model.startsWith("sm-f9") || manufacturer == "samsung") {
                "Radar (Galaxy Z Fold 8)"
            } else {
                "Trapper (Pixel 9 Pro)"
            }
        }

        /**
         * Resolves a Health Connect dataOrigin package name into a bare canonical hardware device key,
         * or returns null for aggregator mirrors (e.g. Google Fit, loopback Daily package) that must be skipped.
         */
        fun resolveCanonicalSourceKey(packageName: String, hostName: String = "Trapper"): String? {
            val pkg = packageName.trim().lowercase(Locale.ROOT)
            // Skip Google Fit aggregator mirrors & our own app package to prevent echo duplicates
            if (pkg == "com.google.android.apps.fitness" || pkg.startsWith("com.intellidream.daily")) {
                return null
            }
            return when {
                pkg.contains("oura") -> "Oura Ring"
                pkg.contains("fitbit") ||
                    pkg.contains("wear.companion") ||
                    pkg.contains("google.android.wearable") ||
                    pkg.contains("pixelwatch") -> "Pixel Watch 5"
                pkg.contains("oneplus") ||
                    pkg.contains("heytap") ||
                    pkg.contains("ohealth") ||
                    pkg.contains("oplus") -> "OnePlus Watch 3"
                pkg.contains("huami") || pkg.contains("zepp") || pkg.contains("amazfit") -> "Amazfit Balance"
                pkg.contains("huawei") -> "Huawei Watch GT 5 Pro"
                pkg.contains("garmin") -> "Garmin"
                pkg.contains("whoop") -> "Whoop"
                pkg.contains("withings") -> "Withings"
                pkg.contains("polar") -> "Polar"
                else -> resolveCanonicalPhoneKey(hostName)
            }
        }

        fun resolveSensorSourceName(packageName: String): String {
            return resolveCanonicalSourceKey(packageName) ?: "Trapper (Pixel 9 Pro)"
        }
    }

    private fun deterministicId(userId: String, uniqueKey: String): String =
        java.util.UUID.nameUUIDFromBytes("$userId:$uniqueKey".toByteArray(Charsets.UTF_8)).toString()

    /**
     * Reads all local health telemetry from Health Connect for a specific target date.
     * Uses strictly split query filters (00:00-23:59 for daytime activity/vitals, D-1 18:00 for sleep)
     * and tags all records with compound source attributes ([Host Phone] - [Sensor/Wearable]).
     */
    suspend fun fetchTelemetryForDate(targetDate: Date, userId: String = "local_user"): List<HealthTelemetryRecord> {
        val client = healthConnectClient ?: return emptyList()

        val cal = Calendar.getInstance().apply {
            time = targetDate
            set(Calendar.HOUR_OF_DAY, 0)
            set(Calendar.MINUTE, 0)
            set(Calendar.SECOND, 0)
            set(Calendar.MILLISECOND, 0)
        }

        val tz = java.util.TimeZone.getDefault()
        val tzOffsetMin = tz.getOffset(targetDate.time) / 60000
        val recordDateFormatter = java.text.SimpleDateFormat("yyyy-MM-dd", Locale.US).apply {
            timeZone = tz
        }

        // 1. Daytime filter: strictly D 00:00:00 to D 23:59:59 (for activity, vitals, steps, energy, hydration)
        val dayStart = Instant.ofEpochMilli(cal.timeInMillis)
        val dayEnd = Instant.ofEpochMilli(cal.timeInMillis).plus(1, ChronoUnit.DAYS)
        val daytimeFilter = TimeRangeFilter.between(dayStart, dayEnd)

        // 2. Sleep filter: D-1 18:00 to D 18:00 (to catch nocturnal sleep onset from the previous evening)
        val sleepStart = Instant.ofEpochMilli(cal.timeInMillis).minus(6, ChronoUnit.HOURS)
        val sleepEnd = Instant.ofEpochMilli(cal.timeInMillis).plus(18, ChronoUnit.HOURS)
        val sleepFilter = TimeRangeFilter.between(sleepStart, sleepEnd)

        val targetDateStr = recordDateFormatter.format(targetDate)
        val hostName = getHostPhoneName(context)
        val telemetry = mutableListOf<HealthTelemetryRecord>()

        fun buildRecord(
            type: String,
            value: Double?,
            unit: String?,
            startTime: Long,
            endTime: Long?,
            rawPackage: String,
            extId: String?,
            semantics: String?,
            overrideLocalDate: String? = null,
            createdAt: Long? = null,
            minValue: Double? = null,
            maxValue: Double? = null,
            sampleCount: Int? = null
        ): HealthTelemetryRecord? {
            val sourceKey = resolveCanonicalSourceKey(rawPackage, hostName) ?: return null
            val sourceColor = com.intellidream.daily.model.DeviceColorPalette.getColorForSource(sourceKey)
            val recordLocalDate = overrideLocalDate ?: recordDateFormatter.format(Date(startTime))
            val deterministicExtId = extId ?: "${type}_${userId}_${sourceKey}_$startTime"
            return HealthTelemetryRecord(
                id = deterministicId(userId, "${type}_$deterministicExtId"),
                userId = userId,
                type = type,
                value = value,
                unit = unit,
                startTime = startTime,
                endTime = endTime,
                sourceDevice = sourceKey,
                createdAt = createdAt,
                externalId = deterministicExtId,
                sourceId = rawPackage,
                semantics = semantics,
                hostDeviceName = hostName,
                sensorSourceName = sourceKey,
                sourceDeviceKey = sourceKey,
                sourceColor = sourceColor,
                minValue = minValue,
                maxValue = maxValue,
                sampleCount = sampleCount,
                tzOffsetMin = tzOffsetMin,
                localDate = recordLocalDate
            )
        }

        try {
            // 1. Steps (strictly daytime window)
            val stepsResponse = client.readRecords(
                ReadRecordsRequest(
                    recordType = StepsRecord::class,
                    timeRangeFilter = daytimeFilter
                )
            )
            for (record in stepsResponse.records) {
                buildRecord(
                    type = "steps",
                    value = record.count.toDouble(),
                    unit = "count",
                    startTime = record.startTime.toEpochMilli(),
                    endTime = record.endTime.toEpochMilli(),
                    rawPackage = record.metadata.dataOrigin.packageName,
                    extId = record.metadata.id,
                    semantics = "interval_delta",
                    overrideLocalDate = targetDateStr
                )?.let { telemetry.add(it) }
            }

            // 2. Heart Rate (strictly daytime window, downsampled to 5-minute buckets PER canonical device)
            val hrResponse = client.readRecords(
                ReadRecordsRequest(
                    recordType = HeartRateRecord::class,
                    timeRangeFilter = daytimeFilter
                )
            )
            val fiveMinMs = 5 * 60 * 1000L
            data class RawHrSample(val epochMs: Long, val bpm: Double, val rawPkg: String, val canonKey: String)
            val rawHrSamples = mutableListOf<RawHrSample>()

            for (record in hrResponse.records) {
                val pkg = record.metadata.dataOrigin.packageName
                val canon = resolveCanonicalSourceKey(pkg, hostName) ?: continue
                for (sample in record.samples) {
                    val bpm = sample.beatsPerMinute.toDouble()
                    if (bpm in 30.0..240.0) {
                        rawHrSamples.add(RawHrSample(sample.time.toEpochMilli(), bpm, pkg, canon))
                    }
                }
            }

            val hrBuckets = rawHrSamples.groupBy {
                Pair((it.epochMs / fiveMinMs) * fiveMinMs, it.canonKey)
            }

            for ((bucketKey, samplesInBucket) in hrBuckets) {
                val (bucketEpoch, canonKey) = bucketKey
                val primaryRawDevice = samplesInBucket.first().rawPkg
                val avgBpm = Math.round((samplesInBucket.map { it.bpm }.average()) * 10.0) / 10.0
                val minBpm = samplesInBucket.minOf { it.bpm }
                val maxBpm = samplesInBucket.maxOf { it.bpm }
                val extId = "hr_${userId}_${canonKey}_$bucketEpoch"
                buildRecord(
                    type = "heart_rate",
                    value = avgBpm,
                    unit = "bpm",
                    startTime = bucketEpoch,
                    endTime = bucketEpoch + fiveMinMs,
                    rawPackage = primaryRawDevice,
                    extId = extId,
                    semantics = "interval_avg",
                    overrideLocalDate = targetDateStr,
                    minValue = minBpm,
                    maxValue = maxBpm,
                    sampleCount = samplesInBucket.size
                )?.let { telemetry.add(it) }
            }

            // Emit one exact "latest_heart_rate" spot record per canonical wearable/device with exact sample.time
            val latestByCanon = rawHrSamples.groupBy { it.canonKey }
            for ((canonKey, deviceSamples) in latestByCanon) {
                val newest = deviceSamples.maxByOrNull { it.epochMs } ?: continue
                buildRecord(
                    type = "latest_heart_rate",
                    value = newest.bpm,
                    unit = "bpm",
                    startTime = newest.epochMs,
                    endTime = newest.epochMs,
                    rawPackage = newest.rawPkg,
                    extId = "latest_hr_${userId}_${canonKey}_$targetDateStr",
                    semantics = "spot",
                    overrideLocalDate = targetDateStr
                )?.let { telemetry.add(it) }
            }

            // 3. Resting Heart Rate (strictly daytime calendar window 00:00..24:00 to prevent D-1 unworn device bleed)
            val rhrResponse = client.readRecords(
                ReadRecordsRequest(
                    recordType = RestingHeartRateRecord::class,
                    timeRangeFilter = daytimeFilter
                )
            )
            for (record in rhrResponse.records) {
                buildRecord(
                    type = "resting_heart_rate",
                    value = record.beatsPerMinute.toDouble(),
                    unit = "bpm",
                    startTime = record.time.toEpochMilli(),
                    endTime = record.time.toEpochMilli(),
                    rawPackage = record.metadata.dataOrigin.packageName,
                    extId = record.metadata.id,
                    semantics = "spot",
                    overrideLocalDate = targetDateStr
                )?.let { telemetry.add(it) }
            }

            // 4. Sleep Sessions & Granular Stages (uses sleepFilter: D-1 18:00 to D 18:00, attributed to wake-up day targetDateStr)
            val sleepResponse = client.readRecords(
                ReadRecordsRequest(
                    recordType = SleepSessionRecord::class,
                    timeRangeFilter = sleepFilter
                )
            )
            for (record in sleepResponse.records) {
                if (!record.endTime.isAfter(sleepStart) || record.endTime.isAfter(sleepEnd)) continue
                val dev = record.metadata.dataOrigin.packageName
                val modifiedMs = record.metadata.lastModifiedTime.toEpochMilli()
                if (record.stages.isNotEmpty()) {
                    val sortedStages = record.stages.sortedBy { it.startTime }
                    val sessionStartMs = record.startTime.toEpochMilli()
                    val sessionEndMs = record.endTime.toEpochMilli()
                    var cursorMs = sessionStartMs

                    for (stage in sortedStages) {
                        val stageStartEpoch = stage.startTime.toEpochMilli()
                        val stageEndEpoch = stage.endTime.toEpochMilli()
                        if (stageEndEpoch <= stageStartEpoch) continue

                        // Fill uncovered >= 60s gaps inside the same SleepSessionRecord envelope as Awake
                        val clampedStart = maxOf(sessionStartMs, stageStartEpoch)
                        if (clampedStart - cursorMs >= 60_000L) {
                            val gapSec = (clampedStart - cursorMs) / 1000.0
                            buildRecord(
                                type = "sleep_stage_awake",
                                value = gapSec,
                                unit = "seconds",
                                startTime = cursorMs,
                                endTime = clampedStart,
                                rawPackage = dev,
                                extId = "${record.metadata.id}_gap_$cursorMs",
                                semantics = "session_stage",
                                overrideLocalDate = targetDateStr,
                                createdAt = modifiedMs - 1L
                            )?.let { telemetry.add(it) }
                        }

                        val stageTypeStr = when (stage.stage) {
                            SleepSessionRecord.STAGE_TYPE_DEEP -> "sleep_stage_deep"
                            SleepSessionRecord.STAGE_TYPE_REM -> "sleep_stage_rem"
                            SleepSessionRecord.STAGE_TYPE_LIGHT -> "sleep_stage_light"
                            SleepSessionRecord.STAGE_TYPE_AWAKE,
                            SleepSessionRecord.STAGE_TYPE_AWAKE_IN_BED,
                            SleepSessionRecord.STAGE_TYPE_OUT_OF_BED -> "sleep_stage_awake"
                            else -> "sleep_stage_light"
                        }
                        val durSec = ChronoUnit.SECONDS.between(stage.startTime, stage.endTime).toDouble()
                        if (durSec > 0) {
                            val stageExtId = "${record.metadata.id}_$stageStartEpoch"
                            buildRecord(
                                type = stageTypeStr,
                                value = durSec,
                                unit = "seconds",
                                startTime = stageStartEpoch,
                                endTime = stageEndEpoch,
                                rawPackage = dev,
                                extId = stageExtId,
                                semantics = "session_stage",
                                overrideLocalDate = targetDateStr,
                                createdAt = modifiedMs
                            )?.let { telemetry.add(it) }
                        }

                        if (stageEndEpoch > cursorMs) {
                            cursorMs = stageEndEpoch
                        }
                    }

                    if (sessionEndMs - cursorMs >= 60_000L) {
                        val gapSec = (sessionEndMs - cursorMs) / 1000.0
                        buildRecord(
                            type = "sleep_stage_awake",
                            value = gapSec,
                            unit = "seconds",
                            startTime = cursorMs,
                            endTime = sessionEndMs,
                            rawPackage = dev,
                            extId = "${record.metadata.id}_gap_$cursorMs",
                            semantics = "session_stage",
                            overrideLocalDate = targetDateStr,
                            createdAt = modifiedMs - 1L
                        )?.let { telemetry.add(it) }
                    }
                } else {
                    val durSec = ChronoUnit.SECONDS.between(record.startTime, record.endTime).toDouble()
                    if (durSec <= 0) continue
                    buildRecord(
                        type = "sleep_duration",
                        value = durSec,
                        unit = "seconds",
                        startTime = record.startTime.toEpochMilli(),
                        endTime = record.endTime.toEpochMilli(),
                        rawPackage = dev,
                        extId = record.metadata.id,
                        semantics = "session_stage",
                        overrideLocalDate = targetDateStr,
                        createdAt = modifiedMs
                    )?.let { telemetry.add(it) }
                }
            }

            // 5. Active Calories Burned (strictly daytime window)
            val calResponse = client.readRecords(
                ReadRecordsRequest(
                    recordType = ActiveCaloriesBurnedRecord::class,
                    timeRangeFilter = daytimeFilter
                )
            )
            for (record in calResponse.records) {
                buildRecord(
                    type = "active_energy",
                    value = record.energy.inKilocalories,
                    unit = "kcal",
                    startTime = record.startTime.toEpochMilli(),
                    endTime = record.endTime.toEpochMilli(),
                    rawPackage = record.metadata.dataOrigin.packageName,
                    extId = record.metadata.id,
                    semantics = "interval_delta",
                    overrideLocalDate = targetDateStr
                )?.let { telemetry.add(it) }
            }

            // 6. Oxygen Saturation (SpO2) (strictly daytime calendar window 00:00..24:00)
            val spo2Response = client.readRecords(
                ReadRecordsRequest(
                    recordType = OxygenSaturationRecord::class,
                    timeRangeFilter = daytimeFilter
                )
            )
            for (record in spo2Response.records) {
                buildRecord(
                    type = "oxygen_saturation",
                    value = record.percentage.value,
                    unit = "%",
                    startTime = record.time.toEpochMilli(),
                    endTime = record.time.toEpochMilli(),
                    rawPackage = record.metadata.dataOrigin.packageName,
                    extId = record.metadata.id,
                    semantics = "spot",
                    overrideLocalDate = targetDateStr
                )?.let { telemetry.add(it) }
            }

            // 7. Heart Rate Variability (RMSSD) (strictly daytime calendar window 00:00..24:00)
            val hrvResponse = client.readRecords(
                ReadRecordsRequest(
                    recordType = HeartRateVariabilityRmssdRecord::class,
                    timeRangeFilter = daytimeFilter
                )
            )
            for (record in hrvResponse.records) {
                buildRecord(
                    type = "hrv_rmssd",
                    value = record.heartRateVariabilityMillis,
                    unit = "ms",
                    startTime = record.time.toEpochMilli(),
                    endTime = record.time.toEpochMilli(),
                    rawPackage = record.metadata.dataOrigin.packageName,
                    extId = record.metadata.id,
                    semantics = "spot",
                    overrideLocalDate = targetDateStr
                )?.let { telemetry.add(it) }
            }

            // 8. Hydration (strictly daytime window)
            val hydResponse = client.readRecords(
                ReadRecordsRequest(
                    recordType = HydrationRecord::class,
                    timeRangeFilter = daytimeFilter
                )
            )
            for (record in hydResponse.records) {
                buildRecord(
                    type = "hydration",
                    value = record.volume.inMilliliters,
                    unit = "ml",
                    startTime = record.startTime.toEpochMilli(),
                    endTime = record.endTime.toEpochMilli(),
                    rawPackage = record.metadata.dataOrigin.packageName,
                    extId = record.metadata.id,
                    semantics = "interval_delta",
                    overrideLocalDate = targetDateStr
                )?.let { telemetry.add(it) }
            }

            // 9. Optional non-blocking Respiratory Rate & Skin Temperature (only if already granted)
            val grantedPerms = runCatching { client.permissionController.getGrantedPermissions() }.getOrDefault(emptySet())
            if (grantedPerms.contains(HealthPermission.getReadPermission(RespiratoryRateRecord::class))) {
                runCatching {
                    val rrResponse = client.readRecords(
                        ReadRecordsRequest(recordType = RespiratoryRateRecord::class, timeRangeFilter = daytimeFilter)
                    )
                    for (record in rrResponse.records) {
                        buildRecord(
                            type = "respiratory_rate",
                            value = record.rate,
                            unit = "br/min",
                            startTime = record.time.toEpochMilli(),
                            endTime = record.time.toEpochMilli(),
                            rawPackage = record.metadata.dataOrigin.packageName,
                            extId = record.metadata.id,
                            semantics = "spot",
                            overrideLocalDate = targetDateStr
                        )?.let { telemetry.add(it) }
                    }
                }
            }
            if (grantedPerms.contains(HealthPermission.getReadPermission(SkinTemperatureRecord::class))) {
                runCatching {
                    val tempResponse = client.readRecords(
                        ReadRecordsRequest(recordType = SkinTemperatureRecord::class, timeRangeFilter = daytimeFilter)
                    )
                    for (record in tempResponse.records) {
                        val deltaVal = record.deltas.lastOrNull()?.delta?.inCelsius
                        val absVal = record.baseline?.inCelsius
                        val tempCelsius = deltaVal ?: absVal ?: continue
                        buildRecord(
                            type = "body_temperature",
                            value = tempCelsius,
                            unit = "°C",
                            startTime = record.startTime.toEpochMilli(),
                            endTime = record.endTime.toEpochMilli(),
                            rawPackage = record.metadata.dataOrigin.packageName,
                            extId = record.metadata.id,
                            semantics = "spot",
                            overrideLocalDate = targetDateStr
                        )?.let { telemetry.add(it) }
                    }
                }
            }
        } catch (e: Exception) {
            android.util.Log.w("HealthConnectManager", "Error querying Health Connect records", e)
        }

        return telemetry
    }

    /**
     * Reads local health telemetry from Health Connect between two dates.
     * Efficiently captures steps, sleep, active energy, heart rate, and hydration across multi-day ranges for Trends.
     */
    suspend fun fetchTelemetryForDateRange(startDate: Date, endDate: Date): List<HealthTelemetryRecord> {
        val client = healthConnectClient ?: return emptyList()
        val startTime = Instant.ofEpochMilli(startDate.time)
        val endTime = Instant.ofEpochMilli(endDate.time)
        val timeFilter = TimeRangeFilter.between(startTime, endTime)
        val telemetry = mutableListOf<HealthTelemetryRecord>()

        val hostName = getHostPhoneName(context)
        val tz = java.util.TimeZone.getDefault()
        val tzOffsetMin = tz.getOffset(startDate.time) / 60000
        val recordDateFormatter = java.text.SimpleDateFormat("yyyy-MM-dd", Locale.US).apply {
            timeZone = tz
        }

        fun buildRangeRecord(
            type: String,
            value: Double?,
            unit: String?,
            recStartTime: Long,
            recEndTime: Long?,
            rawPackage: String,
            extId: String?,
            semantics: String? = null
        ): HealthTelemetryRecord? {
            val sourceKey = resolveCanonicalSourceKey(rawPackage, hostName) ?: return null
            val sourceColor = com.intellidream.daily.model.DeviceColorPalette.getColorForSource(sourceKey)
            val recordLocalDate = recordDateFormatter.format(Date(recEndTime ?: recStartTime))
            val deterministicExtId = extId ?: "range_${type}_${sourceKey}_$recStartTime"
            return HealthTelemetryRecord(
                id = deterministicId("local_health_connect", "range_${type}_$deterministicExtId"),
                userId = "local_health_connect",
                type = type,
                value = value,
                unit = unit,
                startTime = recStartTime,
                endTime = recEndTime,
                sourceDevice = sourceKey,
                externalId = deterministicExtId,
                semantics = semantics,
                hostDeviceName = hostName,
                sensorSourceName = sourceKey,
                sourceDeviceKey = sourceKey,
                sourceColor = sourceColor,
                tzOffsetMin = tzOffsetMin,
                localDate = recordLocalDate
            )
        }

        try {
            // Steps
            val steps = client.readRecords(ReadRecordsRequest(StepsRecord::class, timeFilter))
            for (record in steps.records) {
                buildRangeRecord(
                    type = "steps",
                    value = record.count.toDouble(),
                    unit = "count",
                    recStartTime = record.startTime.toEpochMilli(),
                    recEndTime = record.endTime.toEpochMilli(),
                    rawPackage = record.metadata.dataOrigin.packageName,
                    extId = record.metadata.id,
                    semantics = "interval_delta"
                )?.let { telemetry.add(it) }
            }
            // Sleep Sessions
            val sleep = client.readRecords(ReadRecordsRequest(SleepSessionRecord::class, timeFilter))
            for (record in sleep.records) {
                val durSec = ChronoUnit.SECONDS.between(record.startTime, record.endTime).toDouble()
                buildRangeRecord(
                    type = "sleep_duration",
                    value = durSec,
                    unit = "seconds",
                    recStartTime = record.startTime.toEpochMilli(),
                    recEndTime = record.endTime.toEpochMilli(),
                    rawPackage = record.metadata.dataOrigin.packageName,
                    extId = record.metadata.id,
                    semantics = "session_stage"
                )?.let { telemetry.add(it) }
            }
            // Active Calories
            val cals = client.readRecords(ReadRecordsRequest(ActiveCaloriesBurnedRecord::class, timeFilter))
            for (record in cals.records) {
                buildRangeRecord(
                    type = "active_energy",
                    value = record.energy.inKilocalories,
                    unit = "kcal",
                    recStartTime = record.startTime.toEpochMilli(),
                    recEndTime = record.endTime.toEpochMilli(),
                    rawPackage = record.metadata.dataOrigin.packageName,
                    extId = record.metadata.id,
                    semantics = "interval_delta"
                )?.let { telemetry.add(it) }
            }
            // Heart Rate (5-minute downsampled per canonical device)
            val hr = client.readRecords(ReadRecordsRequest(HeartRateRecord::class, timeFilter))
            data class LocalRangeHr(val epochMs: Long, val bpm: Double, val rawPkg: String, val canonKey: String)
            val rawLocalHr = mutableListOf<LocalRangeHr>()
            for (record in hr.records) {
                val pkg = record.metadata.dataOrigin.packageName
                val canon = resolveCanonicalSourceKey(pkg, hostName) ?: continue
                for (sample in record.samples) {
                    val bpm = sample.beatsPerMinute.toDouble()
                    if (bpm in 30.0..240.0) {
                        rawLocalHr.add(LocalRangeHr(sample.time.toEpochMilli(), bpm, pkg, canon))
                    }
                }
            }
            val fiveMinMs = 5 * 60 * 1000L
            val localHrBuckets = rawLocalHr.groupBy {
                Pair((it.epochMs / fiveMinMs) * fiveMinMs, it.canonKey)
            }
            for ((bucketKey, samplesInBucket) in localHrBuckets) {
                val (bucketEpoch, canonKey) = bucketKey
                val primaryRawDevice = samplesInBucket.first().rawPkg
                val avgBpm = Math.round((samplesInBucket.map { it.bpm }.average()) * 10.0) / 10.0
                val extId = "hr_local_${canonKey}_$bucketEpoch"
                buildRangeRecord(
                    type = "heart_rate",
                    value = avgBpm,
                    unit = "bpm",
                    recStartTime = bucketEpoch,
                    recEndTime = bucketEpoch + fiveMinMs,
                    rawPackage = primaryRawDevice,
                    extId = extId,
                    semantics = "interval_avg"
                )?.let { telemetry.add(it) }
            }
            // Hydration
            val hyd = client.readRecords(ReadRecordsRequest(HydrationRecord::class, timeFilter))
            for (record in hyd.records) {
                buildRangeRecord(
                    type = "hydration",
                    value = record.volume.inMilliliters,
                    unit = "ml",
                    recStartTime = record.startTime.toEpochMilli(),
                    recEndTime = record.endTime.toEpochMilli(),
                    rawPackage = record.metadata.dataOrigin.packageName,
                    extId = record.metadata.id,
                    semantics = "interval_delta"
                )?.let { telemetry.add(it) }
            }
        } catch (e: Exception) {
            android.util.Log.w("HealthConnectManager", "Error querying date range Health Connect records", e)
        }
        return telemetry
    }
}
