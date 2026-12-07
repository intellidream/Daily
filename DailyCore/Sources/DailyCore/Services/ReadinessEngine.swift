import Foundation

/// Deterministic 3-Pillar / 10-Contributor Clinical Readiness Engine
/// 1:1 mathematical parity with `supabase/functions/health-engine/engine.ts` (`computeReadiness`),
/// Kotlin `ReadinessEngine.kt`, and C# `ReadinessEngine.cs`.
public enum ReadinessEngine {

    private static func lerpScore(_ x: Double, _ x0: Double, _ y0: Double, _ x1: Double, _ y1: Double) -> Double {
        if abs(x1 - x0) < 1e-9 { return y0 }
        let t = max(0.0, min(1.0, (x - x0) / (x1 - x0)))
        return y0 + t * (y1 - y0)
    }

    private static func formatHm(_ seconds: Double) -> String {
        let mins = max(0, Int((seconds / 60.0).rounded()))
        let h = mins / 60
        let m = mins % 60
        return h > 0 ? "\(h)h \(m)m" : "\(m)m"
    }

    private static func makeUnavailable(
        id: String,
        title: String,
        pillarId: String,
        baseWeight: Double
    ) -> ReadinessContributor {
        ReadinessContributor(
            id: id,
            title: title,
            pillarId: pillarId,
            score: nil,
            status: ReadinessStatus.unavailable.rawValue,
            formattedValue: "--",
            deltaText: nil,
            baselineText: nil,
            baseWeight: baseWeight,
            effectiveWeight: 0.0,
            isAvailable: false,
            sourceDevice: nil
        )
    }

    public static func compute(
        hrvMs: Double? = nil,
        hrvSourceDevice: String? = nil,
        baselineHrvMs: Double? = nil,
        restingBpm: Double? = nil,
        rhrSourceDevice: String? = nil,
        baselineRhrBpm: Double? = nil,
        hrPoints: [IntradayHeartRatePoint] = [],
        parasympatheticPercent: Int? = nil,
        stressSourceDevice: String? = nil,
        primarySession: SleepSession? = nil,
        recentSleep7dSeconds: [Double] = [],
        bodyTempC: Double? = nil,
        bodyTempSourceDevice: String? = nil,
        baselineBodyTempC: Double? = nil,
        respRate: Double? = nil,
        respSourceDevice: String? = nil,
        baselineRespRate: Double? = nil,
        spo2: Double? = nil,
        spo2SourceDevice: String? = nil,
        baselineSpo2: Double? = nil,
        primarySourceDevice: String? = nil
    ) -> ReadinessSummary {
        // --- PILLAR 1: RECOVERY (40%) ---
        let cHrv: ReadinessContributor
        if let hrv = hrvMs, hrv > 0 {
            let base = (baselineHrvMs ?? 0) > 0 ? baselineHrvMs! : 48.0
            let ratio = hrv / base
            let raw: Double
            if ratio >= 1.10 {
                raw = lerpScore(ratio, 1.10, 96.0, 1.35, 100.0)
            } else if ratio >= 0.95 {
                raw = lerpScore(ratio, 0.95, 80.0, 1.10, 96.0)
            } else if ratio >= 0.80 {
                raw = lerpScore(ratio, 0.80, 60.0, 0.95, 80.0)
            } else if ratio >= 0.65 {
                raw = lerpScore(ratio, 0.65, 40.0, 0.80, 60.0)
            } else {
                raw = lerpScore(ratio, 0.35, 18.0, 0.65, 40.0)
            }
            let sc = max(15, min(100, Int(raw.rounded())))
            let pctDiff = Int((((hrv - base) / base) * 100.0).rounded())
            cHrv = ReadinessContributor(
                id: "hrv_balance",
                title: "HRV Balance",
                pillarId: "recovery",
                score: sc,
                status: ReadinessStatus.from(score: sc).rawValue,
                formattedValue: "\(Int(hrv.rounded())) ms",
                deltaText: "\(pctDiff >= 0 ? "+" : "")\(pctDiff)% vs 28d",
                baselineText: "28d avg \(Int(base.rounded())) ms",
                baseWeight: 0.16,
                effectiveWeight: 0.16,
                isAvailable: true,
                sourceDevice: hrvSourceDevice
            )
        } else {
            cHrv = makeUnavailable(id: "hrv_balance", title: "HRV Balance", pillarId: "recovery", baseWeight: 0.16)
        }

        let cRhr: ReadinessContributor
        if let rhr = restingBpm, rhr > 25 {
            let base = (baselineRhrBpm ?? 0) > 30 ? baselineRhrBpm! : 60.0
            let d = rhr - base
            let raw: Double
            if d <= -2 {
                raw = rhr < 38 ? 85.0 : lerpScore(d, -8.0, 100.0, -2.0, 95.0)
            } else if d <= 1 {
                raw = lerpScore(d, -2.0, 95.0, 1.0, 85.0)
            } else if d <= 4 {
                raw = lerpScore(d, 1.0, 85.0, 4.0, 68.0)
            } else if d <= 8 {
                raw = lerpScore(d, 4.0, 68.0, 8.0, 45.0)
            } else {
                raw = lerpScore(d, 8.0, 45.0, 15.0, 20.0)
            }
            let sc = max(15, min(100, Int(raw.rounded())))
            let dInt = Int(d.rounded())
            cRhr = ReadinessContributor(
                id: "resting_heart_rate",
                title: "Resting Heart Rate",
                pillarId: "recovery",
                score: sc,
                status: ReadinessStatus.from(score: sc).rawValue,
                formattedValue: "\(Int(rhr.rounded())) bpm",
                deltaText: "\(dInt > 0 ? "+" : "")\(dInt) bpm vs 28d",
                baselineText: "28d avg \(Int(base.rounded())) bpm",
                baseWeight: 0.14,
                effectiveWeight: 0.14,
                isAvailable: true,
                sourceDevice: rhrSourceDevice
            )
        } else {
            cRhr = makeUnavailable(id: "resting_heart_rate", title: "Resting Heart Rate", pillarId: "recovery", baseWeight: 0.14)
        }

        let cRecTime: ReadinessContributor
        if hrPoints.count >= 6 {
            let effRhr = (restingBpm ?? 0) > 30 ? restingBpm! : 62.0
            let recCount = hrPoints.filter { $0.bpm <= effRhr + 8.0 }.count
            let pct = (Double(recCount) / Double(hrPoints.count)) * 100.0
            let raw: Double
            if pct >= 75 {
                raw = lerpScore(pct, 75.0, 90.0, 98.0, 100.0)
            } else if pct >= 55 {
                raw = lerpScore(pct, 55.0, 75.0, 75.0, 90.0)
            } else if pct >= 35 {
                raw = lerpScore(pct, 35.0, 55.0, 55.0, 75.0)
            } else {
                raw = lerpScore(pct, 10.0, 25.0, 35.0, 55.0)
            }
            let sc = max(20, min(100, Int(raw.rounded())))
            cRecTime = ReadinessContributor(
                id: "recovery_state_time",
                title: "Time in Recovery State",
                pillarId: "recovery",
                score: sc,
                status: ReadinessStatus.from(score: sc).rawValue,
                formattedValue: "\(Int(pct.rounded()))%",
                deltaText: "HR recovery zone",
                baselineText: "Target ≥ 65%",
                baseWeight: 0.10,
                effectiveWeight: 0.10,
                isAvailable: true,
                sourceDevice: hrPoints.last?.sourceDevice ?? stressSourceDevice
            )
        } else if let para = parasympatheticPercent, para > 0 {
            let pct = Double(max(10, min(95, para)))
            let raw: Double
            if pct >= 75 {
                raw = lerpScore(pct, 75.0, 90.0, 95.0, 100.0)
            } else if pct >= 55 {
                raw = lerpScore(pct, 55.0, 75.0, 75.0, 90.0)
            } else if pct >= 35 {
                raw = lerpScore(pct, 35.0, 55.0, 55.0, 75.0)
            } else {
                raw = lerpScore(pct, 10.0, 25.0, 35.0, 55.0)
            }
            let sc = max(20, min(100, Int(raw.rounded())))
            cRecTime = ReadinessContributor(
                id: "recovery_state_time",
                title: "Time in Recovery State",
                pillarId: "recovery",
                score: sc,
                status: ReadinessStatus.from(score: sc).rawValue,
                formattedValue: "\(Int(pct.rounded()))%",
                deltaText: "Parasympathetic balance",
                baselineText: "Target ≥ 65%",
                baseWeight: 0.10,
                effectiveWeight: 0.10,
                isAvailable: true,
                sourceDevice: stressSourceDevice
            )
        } else {
            cRecTime = makeUnavailable(id: "recovery_state_time", title: "Time in Recovery State", pillarId: "recovery", baseWeight: 0.10)
        }

        // --- PILLAR 2: SLEEP (35%) ---
        let cTotalSleep: ReadinessContributor
        let cRestorative: ReadinessContributor
        let cTimeAwake: ReadinessContributor
        let cFrag: ReadinessContributor

        if let session = primarySession, session.asleepSeconds > 0 {
            func scoreSleepHrs(_ h: Double) -> Double {
                if h >= 7.5 { return lerpScore(h, 7.5, 92.0, 9.0, 100.0) }
                if h >= 6.5 { return lerpScore(h, 6.5, 78.0, 7.5, 92.0) }
                if h >= 5.5 { return lerpScore(h, 5.5, 60.0, 6.5, 78.0) }
                if h >= 4.5 { return lerpScore(h, 4.5, 42.0, 5.5, 60.0) }
                return lerpScore(h, 2.0, 20.0, 4.5, 42.0)
            }
            let todayH = session.asleepSeconds / 3600.0
            let valid7d = recentSleep7dSeconds.filter { $0 > 0 }
            let avg7d = valid7d.isEmpty ? nil : valid7d.reduce(0, +) / Double(valid7d.count)
            let rawSleepScore = avg7d != nil
                ? (0.65 * scoreSleepHrs(todayH) + 0.35 * scoreSleepHrs(avg7d! / 3600.0))
                : scoreSleepHrs(todayH)
            let scTotal = max(15, min(100, Int(rawSleepScore.rounded())))
            cTotalSleep = ReadinessContributor(
                id: "total_sleep_trend",
                title: "Total Sleep & 7d Trend",
                pillarId: "sleep",
                score: scTotal,
                status: ReadinessStatus.from(score: scTotal).rawValue,
                formattedValue: formatHm(session.asleepSeconds),
                deltaText: avg7d != nil ? "7d avg \(formatHm(avg7d!))" : "Target 7h 30m+",
                baselineText: "65% night • 35% 7d trend",
                baseWeight: 0.12,
                effectiveWeight: 0.12,
                isAvailable: true,
                sourceDevice: session.sourceDevice
            )

            let restSecs = session.remSeconds + session.deepSeconds
            let restPct = restSecs > 0
                ? (restSecs / max(1.0, session.asleepSeconds)) * 100.0
                : Double(session.restorativePercent)
            if restPct > 0 {
                let rawRest: Double
                if restPct >= 38 {
                    rawRest = lerpScore(restPct, 38.0, 90.0, 52.0, 100.0)
                } else if restPct >= 30 {
                    rawRest = lerpScore(restPct, 30.0, 75.0, 38.0, 90.0)
                } else if restPct >= 22 {
                    rawRest = lerpScore(restPct, 22.0, 55.0, 30.0, 75.0)
                } else {
                    rawRest = lerpScore(restPct, 8.0, 25.0, 22.0, 55.0)
                }
                let scRest = max(20, min(100, Int(rawRest.rounded())))
                cRestorative = ReadinessContributor(
                    id: "restorative_sleep",
                    title: "Restorative Sleep (REM + Deep)",
                    pillarId: "sleep",
                    score: scRest,
                    status: ReadinessStatus.from(score: scRest).rawValue,
                    formattedValue: "\(Int(restPct.rounded()))%",
                    deltaText: restSecs > 0 ? formatHm(restSecs) : "REM + Deep",
                    baselineText: "Optimal ≥ 35%",
                    baseWeight: 0.10,
                    effectiveWeight: 0.10,
                    isAvailable: true,
                    sourceDevice: session.sourceDevice
                )
            } else {
                cRestorative = makeUnavailable(id: "restorative_sleep", title: "Restorative Sleep (REM + Deep)", pillarId: "sleep", baseWeight: 0.10)
            }

            let rawEff = session.efficiencyPercent > 0
                ? session.efficiencyPercent
                : Int(((session.asleepSeconds / max(session.asleepSeconds, max(1.0, session.durationSeconds))) * 100.0).rounded())
            let eff = Double(max(15, min(100, rawEff)))
            let rawAwake: Double
            if eff >= 90 {
                rawAwake = lerpScore(eff, 90.0, 92.0, 99.0, 100.0)
            } else if eff >= 82 {
                rawAwake = lerpScore(eff, 82.0, 76.0, 90.0, 92.0)
            } else if eff >= 72 {
                rawAwake = lerpScore(eff, 72.0, 58.0, 82.0, 76.0)
            } else {
                rawAwake = lerpScore(eff, 45.0, 25.0, 72.0, 58.0)
            }
            let scAwake = max(20, min(100, Int(rawAwake.rounded())))
            let effInt = Int(eff.rounded())
            cTimeAwake = ReadinessContributor(
                id: "time_awake",
                title: "Time Awake & Efficiency",
                pillarId: "sleep",
                score: scAwake,
                status: ReadinessStatus.from(score: scAwake).rawValue,
                formattedValue: session.awakeSeconds > 0 ? formatHm(session.awakeSeconds) : "\(effInt)% eff",
                deltaText: "\(effInt)% efficiency",
                baselineText: "Optimal ≥ 90% eff",
                baseWeight: 0.06,
                effectiveWeight: 0.06,
                isAvailable: true,
                sourceDevice: session.sourceDevice
            )

            let sleepHours = max(1.0, session.asleepSeconds / 3600.0)
            let hasWakeEvents = session.awakeCount > 0 || (session.hasGranularHypnogram && !session.stages.isEmpty)
            let scFrag: Int
            let fragValText: String
            let fragDeltaText: String
            if hasWakeEvents {
                let wakes = max(0, session.awakeCount)
                let wph = Double(wakes) / sleepHours
                let rawFrag: Double
                if wph <= 0.8 {
                    rawFrag = lerpScore(wph, 0.0, 100.0, 0.8, 92.0)
                } else if wph <= 1.8 {
                    rawFrag = lerpScore(wph, 0.8, 92.0, 1.8, 74.0)
                } else if wph <= 3.2 {
                    rawFrag = lerpScore(wph, 1.8, 74.0, 3.2, 52.0)
                } else {
                    rawFrag = lerpScore(wph, 3.2, 52.0, 6.0, 25.0)
                }
                scFrag = max(20, min(100, Int(rawFrag.rounded())))
                fragValText = wakes == 1 ? "1 wake" : "\(wakes) wakes"
                fragDeltaText = String(format: "%.1f/hr", wph)
            } else {
                scFrag = effInt >= 90 ? 90 : effInt >= 82 ? 78 : effInt >= 72 ? 60 : 42
                fragValText = "\(effInt)% steady"
                fragDeltaText = "Estimated from efficiency"
            }
            cFrag = ReadinessContributor(
                id: "sleep_fragmentation",
                title: "Sleep Fragmentation",
                pillarId: "sleep",
                score: scFrag,
                status: ReadinessStatus.from(score: scFrag).rawValue,
                formattedValue: fragValText,
                deltaText: fragDeltaText,
                baselineText: "Optimal ≤ 1.0/hr",
                baseWeight: 0.07,
                effectiveWeight: 0.07,
                isAvailable: true,
                sourceDevice: session.sourceDevice
            )
        } else {
            cTotalSleep = makeUnavailable(id: "total_sleep_trend", title: "Total Sleep & 7d Trend", pillarId: "sleep", baseWeight: 0.12)
            cRestorative = makeUnavailable(id: "restorative_sleep", title: "Restorative Sleep (REM + Deep)", pillarId: "sleep", baseWeight: 0.10)
            cTimeAwake = makeUnavailable(id: "time_awake", title: "Time Awake & Efficiency", pillarId: "sleep", baseWeight: 0.06)
            cFrag = makeUnavailable(id: "sleep_fragmentation", title: "Sleep Fragmentation", pillarId: "sleep", baseWeight: 0.07)
        }

        // --- PILLAR 3: BODY BALANCE (25%) ---
        let cTemp: ReadinessContributor
        var tempDeltaC: Double? = nil
        if let temp = bodyTempC, temp.isFinite, ((temp >= -4.0 && temp <= 4.0) || (temp >= 33.0 && temp <= 42.0)) {
            let isAbsolute = temp >= 30.0
            let baseTemp: Double
            if isAbsolute {
                if let b = baselineBodyTempC, b >= 33.0, b <= 41.0 { baseTemp = b } else { baseTemp = 36.5 }
            } else {
                if let b = baselineBodyTempC, abs(b) <= 4.0 { baseTemp = b } else { baseTemp = 0.0 }
            }
            let d = temp - baseTemp
            tempDeltaC = d
            let absD = abs(d)
            let rawTemp: Double
            if absD <= 0.3 {
                rawTemp = lerpScore(absD, 0.0, 100.0, 0.3, 92.0)
            } else if absD <= 0.6 {
                rawTemp = lerpScore(absD, 0.3, 92.0, 0.6, 74.0)
            } else if absD <= 1.0 {
                rawTemp = lerpScore(absD, 0.6, 74.0, 1.0, 48.0)
            } else {
                rawTemp = lerpScore(absD, 1.0, 48.0, 2.0, 18.0)
            }
            let scTemp = max(15, min(100, Int(rawTemp.rounded())))
            let dStr = String(format: "%@%.1f°C", d >= 0 ? "+" : "", d)
            cTemp = ReadinessContributor(
                id: "body_temperature",
                title: "Body Temperature",
                pillarId: "body_balance",
                score: scTemp,
                status: ReadinessStatus.from(score: scTemp).rawValue,
                formattedValue: isAbsolute ? String(format: "%.1f°C", temp) : dStr,
                deltaText: "\(dStr) vs 28d",
                baselineText: isAbsolute ? String(format: "28d avg %.1f°C", baseTemp) : "Baseline ±0.3°C",
                baseWeight: 0.11,
                effectiveWeight: 0.11,
                isAvailable: true,
                sourceDevice: bodyTempSourceDevice
            )
        } else {
            cTemp = makeUnavailable(id: "body_temperature", title: "Body Temperature", pillarId: "body_balance", baseWeight: 0.11)
        }

        let cResp: ReadinessContributor
        if let rr = respRate, rr > 4.0, rr < 45.0 {
            let baseResp = (baselineRespRate ?? 0) > 6.0 && (baselineRespRate ?? 0) < 35.0 ? baselineRespRate! : 14.5
            let d = rr - baseResp
            let absD = abs(d)
            let rawResp: Double
            if absD <= 0.8 {
                rawResp = lerpScore(absD, 0.0, 100.0, 0.8, 92.0)
            } else if absD <= 1.8 {
                rawResp = lerpScore(absD, 0.8, 92.0, 1.8, 72.0)
            } else if absD <= 3.0 {
                rawResp = lerpScore(absD, 1.8, 72.0, 3.0, 48.0)
            } else {
                rawResp = lerpScore(absD, 3.0, 48.0, 5.5, 22.0)
            }
            let scResp = max(20, min(100, Int(rawResp.rounded())))
            let dStr = String(format: "%@%.1f br/m", d >= 0 ? "+" : "", d)
            cResp = ReadinessContributor(
                id: "respiratory_rate",
                title: "Respiratory Rate",
                pillarId: "body_balance",
                score: scResp,
                status: ReadinessStatus.from(score: scResp).rawValue,
                formattedValue: String(format: "%.1f br/m", rr),
                deltaText: "\(dStr) vs 28d",
                baselineText: String(format: "28d avg %.1f br/m", baseResp),
                baseWeight: 0.08,
                effectiveWeight: 0.08,
                isAvailable: true,
                sourceDevice: respSourceDevice
            )
        } else {
            cResp = makeUnavailable(id: "respiratory_rate", title: "Respiratory Rate", pillarId: "body_balance", baseWeight: 0.08)
        }

        let cSpo2: ReadinessContributor
        if let sp = spo2, sp >= 75.0, sp <= 100.0 {
            var rawSpo2: Double
            if sp >= 97.0 {
                rawSpo2 = lerpScore(sp, 97.0, 95.0, 100.0, 100.0)
            } else if sp >= 95.0 {
                rawSpo2 = lerpScore(sp, 95.0, 82.0, 97.0, 95.0)
            } else if sp >= 92.0 {
                rawSpo2 = lerpScore(sp, 92.0, 55.0, 95.0, 82.0)
            } else {
                rawSpo2 = lerpScore(sp, 85.0, 20.0, 92.0, 55.0)
            }
            let baseSp: Double? = (baselineSpo2 ?? 0) >= 88.0 && (baselineSpo2 ?? 0) <= 100.0 ? baselineSpo2 : nil
            if let bSp = baseSp, sp < bSp - 1.5 {
                rawSpo2 -= 8.0
            }
            let scSpo2 = max(20, min(100, Int(rawSpo2.rounded())))
            let valText = sp.truncatingRemainder(dividingBy: 1.0) == 0
                ? "\(Int(sp.rounded()))%"
                : String(format: "%.1f%%", sp)
            let deltaStr: String
            if let bSp = baseSp {
                let diff = sp - bSp
                deltaStr = String(format: "%@%.1f%% vs 28d", diff >= 0 ? "+" : "", diff)
            } else {
                deltaStr = "Steady oxygenation"
            }
            cSpo2 = ReadinessContributor(
                id: "nighttime_breathing",
                title: "Nighttime Breathing (SpO2)",
                pillarId: "body_balance",
                score: scSpo2,
                status: ReadinessStatus.from(score: scSpo2).rawValue,
                formattedValue: valText,
                deltaText: deltaStr,
                baselineText: baseSp != nil ? String(format: "28d avg %.1f%%", baseSp!) : "Optimal ≥ 96%",
                baseWeight: 0.06,
                effectiveWeight: 0.06,
                isAvailable: true,
                sourceDevice: spo2SourceDevice
            )
        } else {
            cSpo2 = makeUnavailable(id: "nighttime_breathing", title: "Nighttime Breathing (SpO2)", pillarId: "body_balance", baseWeight: 0.06)
        }

        // --- FINALIZE PILLARS ---
        func finalizePillar(
            id: String,
            title: String,
            baseWeight: Double,
            contributors: [ReadinessContributor]
        ) -> ReadinessPillarScore {
            let avail = contributors.filter { $0.isAvailable && $0.score != nil }
            if avail.isEmpty {
                return ReadinessPillarScore(
                    id: id,
                    title: title,
                    score: 0,
                    status: ReadinessStatus.unavailable.rawValue,
                    baseWeight: baseWeight,
                    effectiveWeight: 0.0,
                    hasData: false,
                    contributors: contributors
                )
            }
            let sumWeights = avail.reduce(0.0) { $0 + $1.baseWeight }
            var weightedSum = 0.0
            let normalized = contributors.map { c -> ReadinessContributor in
                guard c.isAvailable, let sc = c.score else { return c }
                let ew = ((c.baseWeight / sumWeights) * 1000.0).rounded() / 1000.0
                weightedSum += Double(sc) * (c.baseWeight / sumWeights)
                return ReadinessContributor(
                    id: c.id,
                    title: c.title,
                    pillarId: c.pillarId,
                    score: c.score,
                    status: c.status,
                    formattedValue: c.formattedValue,
                    deltaText: c.deltaText,
                    baselineText: c.baselineText,
                    baseWeight: c.baseWeight,
                    effectiveWeight: ew,
                    isAvailable: true,
                    sourceDevice: c.sourceDevice
                )
            }
            let pillarScore = max(1, min(100, Int(weightedSum.rounded())))
            return ReadinessPillarScore(
                id: id,
                title: title,
                score: pillarScore,
                status: ReadinessStatus.from(score: pillarScore).rawValue,
                baseWeight: baseWeight,
                effectiveWeight: baseWeight,
                hasData: true,
                contributors: normalized
            )
        }

        var pRecovery = finalizePillar(id: "recovery", title: "Recovery", baseWeight: 0.40, contributors: [cHrv, cRhr, cRecTime])
        var pSleep = finalizePillar(id: "sleep", title: "Sleep", baseWeight: 0.35, contributors: [cTotalSleep, cRestorative, cTimeAwake, cFrag])
        var pBody = finalizePillar(id: "body_balance", title: "Body Balance", baseWeight: 0.25, contributors: [cTemp, cResp, cSpo2])

        let allContributors = pRecovery.contributors + pSleep.contributors + pBody.contributors
        let activeSignalsCount = allContributors.filter(\.isAvailable).count
        let activePillars = [pRecovery, pSleep, pBody].filter(\.hasData)

        guard activeSignalsCount > 0, !activePillars.isEmpty else {
            return ReadinessSummary(
                primarySourceDevice: primarySourceDevice,
                pillars: ReadinessPillarsContainer(recovery: pRecovery, sleep: pSleep, bodyBalance: pBody)
            )
        }

        let totalPillarWeight = activePillars.reduce(0.0) { $0 + $1.baseWeight }
        func withEffectiveWeight(_ p: ReadinessPillarScore) -> ReadinessPillarScore {
            let ew = p.hasData ? (((p.baseWeight / totalPillarWeight) * 1000.0).rounded() / 1000.0) : 0.0
            return ReadinessPillarScore(
                id: p.id,
                title: p.title,
                score: p.score,
                status: p.status,
                baseWeight: p.baseWeight,
                effectiveWeight: ew,
                hasData: p.hasData,
                contributors: p.contributors
            )
        }
        pRecovery = withEffectiveWeight(pRecovery)
        pSleep = withEffectiveWeight(pSleep)
        pBody = withEffectiveWeight(pBody)

        let rawOverall = activePillars.reduce(0.0) { $0 + Double($1.score) * ($1.baseWeight / totalPillarWeight) }
        var overallScore = max(1, min(100, Int(rawOverall.rounded())))

        let illnessGuard = (tempDeltaC ?? -99.0) >= 1.0
        if illnessGuard && overallScore > 55 {
            overallScore = 55
        }

        let status = ReadinessStatus.from(score: overallScore)
        let confidence = activeSignalsCount >= 7 ? "High" : (activeSignalsCount >= 4 ? "Moderate" : "Limited")
        let availSorted = allContributors.filter { $0.isAvailable && $0.score != nil }.sorted { ($0.score ?? 0) > ($1.score ?? 0) }
        let strongest = availSorted.first
        let weakest = availSorted.last

        let headline: String
        let narrative: String
        if illnessGuard {
            headline = "Body Under Strain"
            narrative = String(format: "Body temperature is elevated (+%.1f°C vs baseline). Prioritize rest and hydration today.", tempDeltaC ?? 1.0)
        } else {
            switch status {
            case .optimal:
                headline = "Primed for Peak Output"
                narrative = strongest != nil
                    ? "\(strongest!.title) (\(strongest!.formattedValue)) and overnight recovery are aligned near your personal best."
                    : "Autonomic balance, sleep architecture, and body stability are firing cleanly."
            case .good:
                headline = "Ready to Perform"
                narrative = (weakest != nil && (weakest!.score ?? 100) < 72)
                    ? "Solid baseline overall; keep an eye on \(weakest!.title.lowercased()) (\(weakest!.formattedValue)) later today."
                    : "Strong overall recovery with balanced nervous system and sleep metrics."
            case .fair:
                headline = "Pace Yourself Today"
                narrative = weakest != nil
                    ? "\(weakest!.title) (\(weakest!.formattedValue)) is trailing your 28d baseline. Mix lighter effort with recovery breaks."
                    : "Signs of moderate recovery demand. Keep strain balanced today."
            case .payAttention, .unavailable:
                headline = "Prioritize Recovery"
                narrative = weakest != nil
                    ? "\(weakest!.title) (\(weakest!.formattedValue)) signals elevated physiological load. Favor gentle movement and an early bedtime."
                    : "Physiological recovery markers are depressed. Focus on rest and low strain today."
            }
        }

        return ReadinessSummary(
            score: overallScore,
            hasData: true,
            status: status.rawValue,
            headline: headline,
            narrative: narrative,
            activeSignalsCount: activeSignalsCount,
            totalSignalsCount: 10,
            confidence: confidence,
            primarySourceDevice: primarySourceDevice,
            pillars: ReadinessPillarsContainer(recovery: pRecovery, sleep: pSleep, bodyBalance: pBody)
        )
    }

    public static func computeMedian(_ values: [Double]) -> Double? {
        let valid = values.filter(\.isFinite)
        guard valid.count >= 2 else { return nil }
        let sorted = valid.sorted()
        let mid = sorted.count / 2
        let median = sorted.count % 2 == 1 ? sorted[mid] : (sorted[mid - 1] + sorted[mid]) / 2.0
        return (median * 100.0).rounded() / 100.0
    }
}
