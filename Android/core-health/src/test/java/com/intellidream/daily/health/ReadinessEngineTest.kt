package com.intellidream.daily.health

import com.intellidream.daily.model.IntradayHeartRatePoint
import com.intellidream.daily.model.ReadinessStatus
import com.intellidream.daily.model.ReadinessSummary
import com.intellidream.daily.model.SleepSession
import com.intellidream.daily.model.SleepStageRecord
import com.intellidream.daily.model.SleepStageType
import kotlinx.serialization.encodeToString
import kotlinx.serialization.json.Json
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test
import kotlin.math.abs

class ReadinessEngineTest {

    private fun makeSession(
        asleepHours: Double = 8.0,
        efficiency: Int = 92,
        remMinutes: Double = 105.0,
        deepMinutes: Double = 95.0,
        awakeCount: Int = 2,
        source: String = "Oura Ring"
    ): SleepSession {
        val asleepMs = (asleepHours * 3600.0 * 1000.0).toLong()
        val awakeMs = ((asleepHours * 3600.0) * (100 - efficiency) / efficiency.coerceAtLeast(1) * 1000.0).toLong()
        val remSecs = remMinutes * 60.0
        val deepSecs = deepMinutes * 60.0
        val lightSecs = (asleepHours * 3600.0 - remSecs - deepSecs).coerceAtLeast(0.0)
        val endMs = 1_765_100_000_000L
        val startMs = endMs - asleepMs - awakeMs
        var cursor = startMs
        val stages = mutableListOf<SleepStageRecord>()

        fun addStage(type: SleepStageType, secs: Double) {
            if (secs <= 0.0) return
            val next = cursor + (secs * 1000.0).toLong()
            stages.add(
                SleepStageRecord(
                    stageType = type,
                    startTime = cursor,
                    endTime = next,
                    durationSeconds = secs,
                    sourceDevice = source
                )
            )
            cursor = next
        }

        addStage(SleepStageType.DEEP, deepSecs)
        addStage(SleepStageType.LIGHT, lightSecs * 0.5)
        val awakeTotalSecs = awakeMs / 1000.0
        if (awakeCount > 0 && awakeTotalSecs > 0.0) {
            val perWake = awakeTotalSecs / awakeCount
            for (i in 0 until awakeCount) {
                addStage(SleepStageType.AWAKE, perWake)
                addStage(SleepStageType.LIGHT, (lightSecs * 0.5) / awakeCount)
            }
        } else {
            addStage(SleepStageType.LIGHT, lightSecs * 0.5)
            addStage(SleepStageType.AWAKE, awakeTotalSecs)
        }
        addStage(SleepStageType.REM, remSecs)

        return SleepSession(
            startTime = startMs,
            endTime = cursor,
            stages = stages,
            sourceDevice = source,
            hasGranularHypnogram = true
        )
    }

    @Test
    fun testFullTenSignalOptimalReadinessAndJsonRoundtrip() {
        val session = makeSession(asleepHours = 8.1, efficiency = 94, remMinutes = 110.0, deepMinutes = 100.0, awakeCount = 1)
        val hrPts = (0 until 12).map { i ->
            IntradayHeartRatePoint(timestamp = 1_765_100_000_000L - i * 1_800_000L, bpm = 54.0 + (i % 4), sourceDevice = "Oura Ring")
        }

        val summary = ReadinessEngine.compute(
            hrvMs = 62.0,
            hrvSourceDevice = "Oura Ring",
            baselineHrvMs = 52.0,
            restingBpm = 53.0,
            rhrSourceDevice = "Oura Ring",
            baselineRhrBpm = 56.0,
            hrPoints = hrPts,
            parasympatheticPercent = 78,
            stressSourceDevice = "Oura Ring",
            primarySession = session,
            recentSleep7dSeconds = listOf(7.8 * 3600, 7.9 * 3600, 8.0 * 3600),
            bodyTempC = 0.1,
            bodyTempSourceDevice = "Oura Ring",
            baselineBodyTempC = 0.0,
            respRate = 14.4,
            respSourceDevice = "Oura Ring",
            baselineRespRate = 14.5,
            spo2 = 98.0,
            spo2SourceDevice = "Oura Ring",
            baselineSpo2 = 98.0,
            primarySourceDevice = "Oura Ring"
        )

        assertTrue(summary.hasData)
        assertEquals(10, summary.activeSignalsCount)
        assertTrue(summary.score >= 85)
        assertEquals(ReadinessStatus.OPTIMAL, summary.statusEnum)
        val weightSum = summary.pillars.recovery.effectiveWeight + summary.pillars.sleep.effectiveWeight + summary.pillars.bodyBalance.effectiveWeight
        assertTrue(abs(weightSum - 1.0) < 0.01)

        val json = Json.encodeToString(summary)
        val decoded = Json.decodeFromString<ReadinessSummary>(json)
        assertEquals(summary, decoded)
    }

    @Test
    fun testMissingBodyBalanceDynamicReweighting() {
        val session = makeSession(asleepHours = 7.4, efficiency = 89, remMinutes = 90.0, deepMinutes = 80.0, awakeCount = 4, source = "Pixel Watch 5")

        val summary = ReadinessEngine.compute(
            hrvMs = 49.0,
            hrvSourceDevice = "Pixel Watch 5",
            baselineHrvMs = 48.0,
            restingBpm = 60.0,
            rhrSourceDevice = "Pixel Watch 5",
            baselineRhrBpm = 59.0,
            parasympatheticPercent = 64,
            stressSourceDevice = "Pixel Watch 5",
            primarySession = session,
            recentSleep7dSeconds = listOf(7.2 * 3600, 7.5 * 3600),
            spo2 = 97.0,
            spo2SourceDevice = "Pixel Watch 5",
            primarySourceDevice = "Pixel Watch 5"
        )
        assertEquals(8, summary.activeSignalsCount)
        assertTrue(summary.score >= 70)
        assertTrue(abs(summary.pillars.recovery.effectiveWeight + summary.pillars.sleep.effectiveWeight + summary.pillars.bodyBalance.effectiveWeight - 1.0) < 0.01)

        val summaryNoBody = ReadinessEngine.compute(
            hrvMs = 50.0,
            baselineHrvMs = 48.0,
            restingBpm = 58.0,
            baselineRhrBpm = 59.0,
            parasympatheticPercent = 66,
            primarySession = session
        )
        assertEquals(7, summaryNoBody.activeSignalsCount)
        assertFalse(summaryNoBody.pillars.bodyBalance.hasData)
        assertTrue(abs(summaryNoBody.pillars.recovery.effectiveWeight + summaryNoBody.pillars.sleep.effectiveWeight - 1.0) < 0.01)
    }

    @Test
    fun testIllnessGuardFeverCapAndLowRecovery() {
        val session = makeSession(asleepHours = 7.5, efficiency = 90, remMinutes = 90.0, deepMinutes = 90.0, awakeCount = 2)
        val summary = ReadinessEngine.compute(
            hrvMs = 31.0,
            baselineHrvMs = 50.0,
            restingBpm = 68.0,
            baselineRhrBpm = 58.0,
            parasympatheticPercent = 32,
            primarySession = session,
            bodyTempC = 37.8,
            baselineBodyTempC = 36.5,
            respRate = 18.2,
            baselineRespRate = 14.5,
            spo2 = 95.0
        )
        assertTrue(summary.hasData)
        assertTrue(summary.score <= 55)
        assertEquals("Body Under Strain", summary.headline)
    }

    @Test
    fun testEmptyInputsProduceUnavailableSummary() {
        val empty = ReadinessEngine.compute()
        assertFalse(empty.hasData)
        assertEquals(0, empty.score)
        assertEquals(0, empty.activeSignalsCount)
        assertEquals(ReadinessStatus.UNAVAILABLE, empty.statusEnum)
    }
}
