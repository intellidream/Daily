package com.intellidream.daily.health

import com.intellidream.daily.model.IntradayHeartRatePoint
import com.intellidream.daily.model.ReadinessContributor
import com.intellidream.daily.model.ReadinessPillarScore
import com.intellidream.daily.model.ReadinessPillarsContainer
import com.intellidream.daily.model.ReadinessStatus
import com.intellidream.daily.model.ReadinessSummary
import com.intellidream.daily.model.SleepSession
import java.util.Locale
import kotlin.math.abs
import kotlin.math.max
import kotlin.math.min
import kotlin.math.roundToInt

/**
 * Deterministic 3-Pillar / 10-Contributor Clinical Readiness Engine
 * 1:1 mathematical parity with `supabase/functions/health-engine/engine.ts` (`computeReadiness`),
 * Swift `ReadinessEngine.swift`, and C# `ReadinessEngine.cs`.
 */
object ReadinessEngine {

    private fun lerpScore(x: Double, x0: Double, y0: Double, x1: Double, y1: Double): Double {
        if (abs(x1 - x0) < 1e-9) return y0
        val t = max(0.0, min(1.0, (x - x0) / (x1 - x0)))
        return y0 + t * (y1 - y0)
    }

    private fun formatHm(seconds: Double): String {
        val mins = max(0, (seconds / 60.0).roundToInt())
        val h = mins / 60
        val m = mins % 60
        return if (h > 0) "${h}h ${m}m" else "${m}m"
    }

    private fun makeUnavailable(
        id: String,
        title: String,
        pillarId: String,
        baseWeight: Double
    ) = ReadinessContributor(
        id = id,
        title = title,
        pillarId = pillarId,
        score = null,
        status = ReadinessStatus.UNAVAILABLE.rawValue,
        formattedValue = "--",
        deltaText = null,
        baselineText = null,
        baseWeight = baseWeight,
        effectiveWeight = 0.0,
        isAvailable = false,
        sourceDevice = null
    )

    fun compute(
        hrvMs: Double? = null,
        hrvSourceDevice: String? = null,
        baselineHrvMs: Double? = null,
        restingBpm: Double? = null,
        rhrSourceDevice: String? = null,
        baselineRhrBpm: Double? = null,
        hrPoints: List<IntradayHeartRatePoint> = emptyList(),
        parasympatheticPercent: Int? = null,
        stressSourceDevice: String? = null,
        primarySession: SleepSession? = null,
        recentSleep7dSeconds: List<Double> = emptyList(),
        bodyTempC: Double? = null,
        bodyTempSourceDevice: String? = null,
        baselineBodyTempC: Double? = null,
        respRate: Double? = null,
        respSourceDevice: String? = null,
        baselineRespRate: Double? = null,
        spo2: Double? = null,
        spo2SourceDevice: String? = null,
        baselineSpo2: Double? = null,
        primarySourceDevice: String? = null
    ): ReadinessSummary {
        // --- PILLAR 1: RECOVERY (40%) ---
        val cHrv = if (hrvMs != null && hrvMs > 0.0) {
            val base = if (baselineHrvMs != null && baselineHrvMs > 0.0) baselineHrvMs else 48.0
            val ratio = hrvMs / base
            val raw = when {
                ratio >= 1.10 -> lerpScore(ratio, 1.10, 96.0, 1.35, 100.0)
                ratio >= 0.95 -> lerpScore(ratio, 0.95, 80.0, 1.10, 96.0)
                ratio >= 0.80 -> lerpScore(ratio, 0.80, 60.0, 0.95, 80.0)
                ratio >= 0.65 -> lerpScore(ratio, 0.65, 40.0, 0.80, 60.0)
                else -> lerpScore(ratio, 0.35, 18.0, 0.65, 40.0)
            }
            val sc = raw.roundToInt().coerceIn(15, 100)
            val pctDiff = (((hrvMs - base) / base) * 100.0).roundToInt()
            ReadinessContributor(
                id = "hrv_balance",
                title = "HRV Balance",
                pillarId = "recovery",
                score = sc,
                status = ReadinessStatus.fromScore(sc).rawValue,
                formattedValue = "${hrvMs.roundToInt()} ms",
                deltaText = "${if (pctDiff >= 0) "+" else ""}$pctDiff% vs 28d",
                baselineText = "28d avg ${base.roundToInt()} ms",
                baseWeight = 0.16,
                effectiveWeight = 0.16,
                isAvailable = true,
                sourceDevice = hrvSourceDevice
            )
        } else {
            makeUnavailable("hrv_balance", "HRV Balance", "recovery", 0.16)
        }

        val cRhr = if (restingBpm != null && restingBpm > 25.0) {
            val base = if (baselineRhrBpm != null && baselineRhrBpm > 30.0) baselineRhrBpm else 60.0
            val d = restingBpm - base
            val raw = when {
                d <= -2.0 -> if (restingBpm < 38.0) 85.0 else lerpScore(d, -8.0, 100.0, -2.0, 95.0)
                d <= 1.0 -> lerpScore(d, -2.0, 95.0, 1.0, 85.0)
                d <= 4.0 -> lerpScore(d, 1.0, 85.0, 4.0, 68.0)
                d <= 8.0 -> lerpScore(d, 4.0, 68.0, 8.0, 45.0)
                else -> lerpScore(d, 8.0, 45.0, 15.0, 20.0)
            }
            val sc = raw.roundToInt().coerceIn(15, 100)
            val dInt = d.roundToInt()
            ReadinessContributor(
                id = "resting_heart_rate",
                title = "Resting Heart Rate",
                pillarId = "recovery",
                score = sc,
                status = ReadinessStatus.fromScore(sc).rawValue,
                formattedValue = "${restingBpm.roundToInt()} bpm",
                deltaText = "${if (dInt > 0) "+" else ""}$dInt bpm vs 28d",
                baselineText = "28d avg ${base.roundToInt()} bpm",
                baseWeight = 0.14,
                effectiveWeight = 0.14,
                isAvailable = true,
                sourceDevice = rhrSourceDevice
            )
        } else {
            makeUnavailable("resting_heart_rate", "Resting Heart Rate", "recovery", 0.14)
        }

        val cRecTime = if (hrPoints.size >= 6) {
            val effRhr = if (restingBpm != null && restingBpm > 30.0) restingBpm else 62.0
            val recCount = hrPoints.count { it.bpm <= effRhr + 8.0 }
            val pct = (recCount.toDouble() / hrPoints.size.toDouble()) * 100.0
            val raw = when {
                pct >= 75.0 -> lerpScore(pct, 75.0, 90.0, 98.0, 100.0)
                pct >= 55.0 -> lerpScore(pct, 55.0, 75.0, 75.0, 90.0)
                pct >= 35.0 -> lerpScore(pct, 35.0, 55.0, 55.0, 75.0)
                else -> lerpScore(pct, 10.0, 25.0, 35.0, 55.0)
            }
            val sc = raw.roundToInt().coerceIn(20, 100)
            ReadinessContributor(
                id = "recovery_state_time",
                title = "Time in Recovery State",
                pillarId = "recovery",
                score = sc,
                status = ReadinessStatus.fromScore(sc).rawValue,
                formattedValue = "${pct.roundToInt()}%",
                deltaText = "HR recovery zone",
                baselineText = "Target ≥ 65%",
                baseWeight = 0.10,
                effectiveWeight = 0.10,
                isAvailable = true,
                sourceDevice = hrPoints.lastOrNull()?.sourceDevice ?: stressSourceDevice
            )
        } else if (parasympatheticPercent != null && parasympatheticPercent > 0) {
            val pct = parasympatheticPercent.coerceIn(10, 95).toDouble()
            val raw = when {
                pct >= 75.0 -> lerpScore(pct, 75.0, 90.0, 95.0, 100.0)
                pct >= 55.0 -> lerpScore(pct, 55.0, 75.0, 75.0, 90.0)
                pct >= 35.0 -> lerpScore(pct, 35.0, 55.0, 55.0, 75.0)
                else -> lerpScore(pct, 10.0, 25.0, 35.0, 55.0)
            }
            val sc = raw.roundToInt().coerceIn(20, 100)
            ReadinessContributor(
                id = "recovery_state_time",
                title = "Time in Recovery State",
                pillarId = "recovery",
                score = sc,
                status = ReadinessStatus.fromScore(sc).rawValue,
                formattedValue = "${pct.roundToInt()}%",
                deltaText = "Parasympathetic balance",
                baselineText = "Target ≥ 65%",
                baseWeight = 0.10,
                effectiveWeight = 0.10,
                isAvailable = true,
                sourceDevice = stressSourceDevice
            )
        } else {
            makeUnavailable("recovery_state_time", "Time in Recovery State", "recovery", 0.10)
        }

        // --- PILLAR 2: SLEEP (35%) ---
        val cTotalSleep: ReadinessContributor
        val cRestorative: ReadinessContributor
        val cTimeAwake: ReadinessContributor
        val cFrag: ReadinessContributor

        if (primarySession != null && primarySession.asleepSeconds > 0.0) {
            fun scoreSleepHrs(h: Double): Double = when {
                h >= 7.5 -> lerpScore(h, 7.5, 92.0, 9.0, 100.0)
                h >= 6.5 -> lerpScore(h, 6.5, 78.0, 7.5, 92.0)
                h >= 5.5 -> lerpScore(h, 5.5, 60.0, 6.5, 78.0)
                h >= 4.5 -> lerpScore(h, 4.5, 42.0, 5.5, 60.0)
                else -> lerpScore(h, 2.0, 20.0, 4.5, 42.0)
            }
            val todayH = primarySession.asleepSeconds / 3600.0
            val valid7d = recentSleep7dSeconds.filter { it > 0.0 }
            val avg7d = if (valid7d.isNotEmpty()) valid7d.average() else null
            val rawSleepScore = if (avg7d != null) {
                0.65 * scoreSleepHrs(todayH) + 0.35 * scoreSleepHrs(avg7d / 3600.0)
            } else {
                scoreSleepHrs(todayH)
            }
            val scTotal = rawSleepScore.roundToInt().coerceIn(15, 100)
            cTotalSleep = ReadinessContributor(
                id = "total_sleep_trend",
                title = "Total Sleep & 7d Trend",
                pillarId = "sleep",
                score = scTotal,
                status = ReadinessStatus.fromScore(scTotal).rawValue,
                formattedValue = formatHm(primarySession.asleepSeconds),
                deltaText = if (avg7d != null) "7d avg ${formatHm(avg7d)}" else "Target 7h 30m+",
                baselineText = "65% night • 35% 7d trend",
                baseWeight = 0.12,
                effectiveWeight = 0.12,
                isAvailable = true,
                sourceDevice = primarySession.sourceDevice
            )

            val restSecs = primarySession.remSeconds + primarySession.deepSeconds
            val restPct = if (restSecs > 0.0) {
                (restSecs / max(1.0, primarySession.asleepSeconds)) * 100.0
            } else {
                primarySession.restorativePercent.toDouble()
            }
            cRestorative = if (restPct > 0.0) {
                val rawRest = when {
                    restPct >= 38.0 -> lerpScore(restPct, 38.0, 90.0, 52.0, 100.0)
                    restPct >= 30.0 -> lerpScore(restPct, 30.0, 75.0, 38.0, 90.0)
                    restPct >= 22.0 -> lerpScore(restPct, 22.0, 55.0, 30.0, 75.0)
                    else -> lerpScore(restPct, 8.0, 25.0, 22.0, 55.0)
                }
                val scRest = rawRest.roundToInt().coerceIn(20, 100)
                ReadinessContributor(
                    id = "restorative_sleep",
                    title = "Restorative Sleep (REM + Deep)",
                    pillarId = "sleep",
                    score = scRest,
                    status = ReadinessStatus.fromScore(scRest).rawValue,
                    formattedValue = "${restPct.roundToInt()}%",
                    deltaText = if (restSecs > 0.0) formatHm(restSecs) else "REM + Deep",
                    baselineText = "Optimal ≥ 35%",
                    baseWeight = 0.10,
                    effectiveWeight = 0.10,
                    isAvailable = true,
                    sourceDevice = primarySession.sourceDevice
                )
            } else {
                makeUnavailable("restorative_sleep", "Restorative Sleep (REM + Deep)", "sleep", 0.10)
            }

            val rawEff = if (primarySession.efficiencyPercent > 0) {
                primarySession.efficiencyPercent
            } else {
                ((primarySession.asleepSeconds / max(primarySession.asleepSeconds, max(1.0, primarySession.durationSeconds))) * 100.0).roundToInt()
            }
            val eff = rawEff.coerceIn(15, 100).toDouble()
            val rawAwake = when {
                eff >= 90.0 -> lerpScore(eff, 90.0, 92.0, 99.0, 100.0)
                eff >= 82.0 -> lerpScore(eff, 82.0, 76.0, 90.0, 92.0)
                eff >= 72.0 -> lerpScore(eff, 72.0, 58.0, 82.0, 76.0)
                else -> lerpScore(eff, 45.0, 25.0, 72.0, 58.0)
            }
            val scAwake = rawAwake.roundToInt().coerceIn(20, 100)
            val effInt = eff.roundToInt()
            cTimeAwake = ReadinessContributor(
                id = "time_awake",
                title = "Time Awake & Efficiency",
                pillarId = "sleep",
                score = scAwake,
                status = ReadinessStatus.fromScore(scAwake).rawValue,
                formattedValue = if (primarySession.awakeSeconds > 0.0) formatHm(primarySession.awakeSeconds) else "$effInt% eff",
                deltaText = "$effInt% efficiency",
                baselineText = "Optimal ≥ 90% eff",
                baseWeight = 0.06,
                effectiveWeight = 0.06,
                isAvailable = true,
                sourceDevice = primarySession.sourceDevice
            )

            val sleepHours = max(1.0, primarySession.asleepSeconds / 3600.0)
            val hasWakeEvents = primarySession.awakeCount > 0 || (primarySession.hasGranularHypnogram && primarySession.stages.isNotEmpty())
            val scFrag: Int
            val fragValText: String
            val fragDeltaText: String
            if (hasWakeEvents) {
                val wakes = max(0, primarySession.awakeCount)
                val wph = wakes.toDouble() / sleepHours
                val rawFrag = when {
                    wph <= 0.8 -> lerpScore(wph, 0.0, 100.0, 0.8, 92.0)
                    wph <= 1.8 -> lerpScore(wph, 0.8, 92.0, 1.8, 74.0)
                    wph <= 3.2 -> lerpScore(wph, 1.8, 74.0, 3.2, 52.0)
                    else -> lerpScore(wph, 3.2, 52.0, 6.0, 25.0)
                }
                scFrag = rawFrag.roundToInt().coerceIn(20, 100)
                fragValText = if (wakes == 1) "1 wake" else "$wakes wakes"
                fragDeltaText = String.format(Locale.US, "%.1f/hr", wph)
            } else {
                scFrag = when {
                    effInt >= 90 -> 90
                    effInt >= 82 -> 78
                    effInt >= 72 -> 60
                    else -> 42
                }
                fragValText = "$effInt% steady"
                fragDeltaText = "Estimated from efficiency"
            }
            cFrag = ReadinessContributor(
                id = "sleep_fragmentation",
                title = "Sleep Fragmentation",
                pillarId = "sleep",
                score = scFrag,
                status = ReadinessStatus.fromScore(scFrag).rawValue,
                formattedValue = fragValText,
                deltaText = fragDeltaText,
                baselineText = "Optimal ≤ 1.0/hr",
                baseWeight = 0.07,
                effectiveWeight = 0.07,
                isAvailable = true,
                sourceDevice = primarySession.sourceDevice
            )
        } else {
            cTotalSleep = makeUnavailable("total_sleep_trend", "Total Sleep & 7d Trend", "sleep", 0.12)
            cRestorative = makeUnavailable("restorative_sleep", "Restorative Sleep (REM + Deep)", "sleep", 0.10)
            cTimeAwake = makeUnavailable("time_awake", "Time Awake & Efficiency", "sleep", 0.06)
            cFrag = makeUnavailable("sleep_fragmentation", "Sleep Fragmentation", "sleep", 0.07)
        }

        // --- PILLAR 3: BODY BALANCE (25%) ---
        var tempDeltaC: Double? = null
        val cTemp = if (bodyTempC != null && bodyTempC.isFinite() && ((bodyTempC in -4.0..4.0) || (bodyTempC in 33.0..42.0))) {
            val isAbsolute = bodyTempC >= 30.0
            val baseTemp = if (isAbsolute) {
                if (baselineBodyTempC != null && baselineBodyTempC in 33.0..41.0) baselineBodyTempC else 36.5
            } else {
                if (baselineBodyTempC != null && abs(baselineBodyTempC) <= 4.0) baselineBodyTempC else 0.0
            }
            val d = bodyTempC - baseTemp
            tempDeltaC = d
            val absD = abs(d)
            val rawTemp = when {
                absD <= 0.3 -> lerpScore(absD, 0.0, 100.0, 0.3, 92.0)
                absD <= 0.6 -> lerpScore(absD, 0.3, 92.0, 0.6, 74.0)
                absD <= 1.0 -> lerpScore(absD, 0.6, 74.0, 1.0, 48.0)
                else -> lerpScore(absD, 1.0, 48.0, 2.0, 18.0)
            }
            val scTemp = rawTemp.roundToInt().coerceIn(15, 100)
            val dStr = String.format(Locale.US, "%s%.1f°C", if (d >= 0) "+" else "", d)
            ReadinessContributor(
                id = "body_temperature",
                title = "Body Temperature",
                pillarId = "body_balance",
                score = scTemp,
                status = ReadinessStatus.fromScore(scTemp).rawValue,
                formattedValue = if (isAbsolute) String.format(Locale.US, "%.1f°C", bodyTempC) else dStr,
                deltaText = "$dStr vs 28d",
                baselineText = if (isAbsolute) String.format(Locale.US, "28d avg %.1f°C", baseTemp) else "Baseline ±0.3°C",
                baseWeight = 0.11,
                effectiveWeight = 0.11,
                isAvailable = true,
                sourceDevice = bodyTempSourceDevice
            )
        } else {
            makeUnavailable("body_temperature", "Body Temperature", "body_balance", 0.11)
        }

        val cResp = if (respRate != null && respRate > 4.0 && respRate < 45.0) {
            val baseResp = if (baselineRespRate != null && baselineRespRate > 6.0 && baselineRespRate < 35.0) baselineRespRate else 14.5
            val d = respRate - baseResp
            val absD = abs(d)
            val rawResp = when {
                absD <= 0.8 -> lerpScore(absD, 0.0, 100.0, 0.8, 92.0)
                absD <= 1.8 -> lerpScore(absD, 0.8, 92.0, 1.8, 72.0)
                absD <= 3.0 -> lerpScore(absD, 1.8, 72.0, 3.0, 48.0)
                else -> lerpScore(absD, 3.0, 48.0, 5.5, 22.0)
            }
            val scResp = rawResp.roundToInt().coerceIn(20, 100)
            val dStr = String.format(Locale.US, "%s%.1f br/m", if (d >= 0) "+" else "", d)
            ReadinessContributor(
                id = "respiratory_rate",
                title = "Respiratory Rate",
                pillarId = "body_balance",
                score = scResp,
                status = ReadinessStatus.fromScore(scResp).rawValue,
                formattedValue = String.format(Locale.US, "%.1f br/m", respRate),
                deltaText = "$dStr vs 28d",
                baselineText = String.format(Locale.US, "28d avg %.1f br/m", baseResp),
                baseWeight = 0.08,
                effectiveWeight = 0.08,
                isAvailable = true,
                sourceDevice = respSourceDevice
            )
        } else {
            makeUnavailable("respiratory_rate", "Respiratory Rate", "body_balance", 0.08)
        }

        val cSpo2 = if (spo2 != null && spo2 in 75.0..100.0) {
            var rawSpo2 = when {
                spo2 >= 97.0 -> lerpScore(spo2, 97.0, 95.0, 100.0, 100.0)
                spo2 >= 95.0 -> lerpScore(spo2, 95.0, 82.0, 97.0, 95.0)
                spo2 >= 92.0 -> lerpScore(spo2, 92.0, 55.0, 95.0, 82.0)
                else -> lerpScore(spo2, 85.0, 20.0, 92.0, 55.0)
            }
            val baseSp = if (baselineSpo2 != null && baselineSpo2 in 88.0..100.0) baselineSpo2 else null
            if (baseSp != null && spo2 < baseSp - 1.5) {
                rawSpo2 -= 8.0
            }
            val scSpo2 = rawSpo2.roundToInt().coerceIn(20, 100)
            val valText = if (spo2 % 1.0 == 0.0) "${spo2.roundToInt()}%" else String.format(Locale.US, "%.1f%%", spo2)
            val deltaStr = if (baseSp != null) {
                val diff = spo2 - baseSp
                String.format(Locale.US, "%s%.1f%% vs 28d", if (diff >= 0) "+" else "", diff)
            } else {
                "Steady oxygenation"
            }
            ReadinessContributor(
                id = "nighttime_breathing",
                title = "Nighttime Breathing (SpO2)",
                pillarId = "body_balance",
                score = scSpo2,
                status = ReadinessStatus.fromScore(scSpo2).rawValue,
                formattedValue = valText,
                deltaText = deltaStr,
                baselineText = if (baseSp != null) String.format(Locale.US, "28d avg %.1f%%", baseSp) else "Optimal ≥ 96%",
                baseWeight = 0.06,
                effectiveWeight = 0.06,
                isAvailable = true,
                sourceDevice = spo2SourceDevice
            )
        } else {
            makeUnavailable("nighttime_breathing", "Nighttime Breathing (SpO2)", "body_balance", 0.06)
        }

        // --- FINALIZE PILLARS ---
        fun finalizePillar(
            id: String,
            title: String,
            baseWeight: Double,
            contributors: List<ReadinessContributor>
        ): ReadinessPillarScore {
            val avail = contributors.filter { it.isAvailable && it.score != null }
            if (avail.isEmpty()) {
                return ReadinessPillarScore(
                    id = id,
                    title = title,
                    score = 0,
                    status = ReadinessStatus.UNAVAILABLE.rawValue,
                    baseWeight = baseWeight,
                    effectiveWeight = 0.0,
                    hasData = false,
                    contributors = contributors
                )
            }
            val sumWeights = avail.sumOf { it.baseWeight }
            var weightedSum = 0.0
            val normalized = contributors.map { c ->
                val sc = c.score
                if (!c.isAvailable || sc == null) c else {
                    val ew = (((c.baseWeight / sumWeights) * 1000.0).roundToInt()) / 1000.0
                    weightedSum += sc.toDouble() * (c.baseWeight / sumWeights)
                    c.copy(effectiveWeight = ew)
                }
            }
            val pillarScore = weightedSum.roundToInt().coerceIn(1, 100)
            return ReadinessPillarScore(
                id = id,
                title = title,
                score = pillarScore,
                status = ReadinessStatus.fromScore(pillarScore).rawValue,
                baseWeight = baseWeight,
                effectiveWeight = baseWeight,
                hasData = true,
                contributors = normalized
            )
        }

        var pRecovery = finalizePillar("recovery", "Recovery", 0.40, listOf(cHrv, cRhr, cRecTime))
        var pSleep = finalizePillar("sleep", "Sleep", 0.35, listOf(cTotalSleep, cRestorative, cTimeAwake, cFrag))
        var pBody = finalizePillar("body_balance", "Body Balance", 0.25, listOf(cTemp, cResp, cSpo2))

        val allContributors = pRecovery.contributors + pSleep.contributors + pBody.contributors
        val activeSignalsCount = allContributors.count { it.isAvailable }
        val activePillars = listOf(pRecovery, pSleep, pBody).filter { it.hasData }

        if (activeSignalsCount == 0 || activePillars.isEmpty()) {
            return ReadinessSummary(
                primarySourceDevice = primarySourceDevice,
                pillars = ReadinessPillarsContainer(recovery = pRecovery, sleep = pSleep, bodyBalance = pBody)
            )
        }

        val totalPillarWeight = activePillars.sumOf { it.baseWeight }
        fun ReadinessPillarScore.withEffectiveWeight(): ReadinessPillarScore {
            val ew = if (hasData) (((baseWeight / totalPillarWeight) * 1000.0).roundToInt()) / 1000.0 else 0.0
            return copy(effectiveWeight = ew)
        }
        pRecovery = pRecovery.withEffectiveWeight()
        pSleep = pSleep.withEffectiveWeight()
        pBody = pBody.withEffectiveWeight()

        val rawOverall = activePillars.sumOf { it.score.toDouble() * (it.baseWeight / totalPillarWeight) }
        var overallScore = rawOverall.roundToInt().coerceIn(1, 100)

        val illnessGuard = (tempDeltaC ?: -99.0) >= 1.0
        if (illnessGuard && overallScore > 55) {
            overallScore = 55
        }

        val status = ReadinessStatus.fromScore(overallScore)
        val confidence = when {
            activeSignalsCount >= 7 -> "High"
            activeSignalsCount >= 4 -> "Moderate"
            else -> "Limited"
        }
        val availSorted = allContributors.filter { it.isAvailable && it.score != null }.sortedByDescending { it.score ?: 0 }
        val strongest = availSorted.firstOrNull()
        val weakest = availSorted.lastOrNull()

        val headline: String
        val narrative: String
        if (illnessGuard) {
            headline = "Body Under Strain"
            narrative = String.format(Locale.US, "Body temperature is elevated (+%.1f°C vs baseline). Prioritize rest and hydration today.", tempDeltaC ?: 1.0)
        } else {
            when (status) {
                ReadinessStatus.OPTIMAL -> {
                    headline = "Primed for Peak Output"
                    narrative = if (strongest != null) {
                        "${strongest.title} (${strongest.formattedValue}) and overnight recovery are aligned near your personal best."
                    } else {
                        "Autonomic balance, sleep architecture, and body stability are firing cleanly."
                    }
                }
                ReadinessStatus.GOOD -> {
                    headline = "Ready to Perform"
                    narrative = if (weakest != null && (weakest.score ?: 100) < 72) {
                        "Solid baseline overall; keep an eye on ${weakest.title.lowercase(Locale.US)} (${weakest.formattedValue}) later today."
                    } else {
                        "Strong overall recovery with balanced nervous system and sleep metrics."
                    }
                }
                ReadinessStatus.FAIR -> {
                    headline = "Pace Yourself Today"
                    narrative = if (weakest != null) {
                        "${weakest.title} (${weakest.formattedValue}) is trailing your 28d baseline. Mix lighter effort with recovery breaks."
                    } else {
                        "Signs of moderate recovery demand. Keep strain balanced today."
                    }
                }
                ReadinessStatus.PAY_ATTENTION, ReadinessStatus.UNAVAILABLE -> {
                    headline = "Prioritize Recovery"
                    narrative = if (weakest != null) {
                        "${weakest.title} (${weakest.formattedValue}) signals elevated physiological load. Favor gentle movement and an early bedtime."
                    } else {
                        "Physiological recovery markers are depressed. Focus on rest and low strain today."
                    }
                }
            }
        }

        return ReadinessSummary(
            score = overallScore,
            hasData = true,
            status = status.rawValue,
            headline = headline,
            narrative = narrative,
            activeSignalsCount = activeSignalsCount,
            totalSignalsCount = 10,
            confidence = confidence,
            primarySourceDevice = primarySourceDevice,
            pillars = ReadinessPillarsContainer(recovery = pRecovery, sleep = pSleep, bodyBalance = pBody)
        )
    }

    fun computeMedian(values: List<Double>): Double? {
        val valid = values.filter { it.isFinite() }
        if (valid.size < 2) return null
        val sorted = valid.sorted()
        val mid = sorted.size / 2
        val median = if (sorted.size % 2 == 1) sorted[mid] else (sorted[mid - 1] + sorted[mid]) / 2.0
        return ((median * 100.0).roundToInt()) / 100.0
    }
}
