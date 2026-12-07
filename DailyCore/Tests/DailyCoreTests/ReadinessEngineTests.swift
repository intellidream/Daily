import Testing
import Foundation
@testable import DailyCore

struct ReadinessEngineTests {

    private func makeSession(
        asleepHours: Double = 8.0,
        efficiency: Int = 92,
        remMinutes: Double = 105,
        deepMinutes: Double = 95,
        awakeCount: Int = 2,
        source: String = "Oura Ring"
    ) -> SleepSession {
        let asleep = asleepHours * 3600.0
        let awakeTotal = max(0.0, asleep * (Double(100 - efficiency) / Double(max(1, efficiency))))
        let rem = remMinutes * 60.0
        let deep = deepMinutes * 60.0
        let light = max(0.0, asleep - rem - deep)
        let start = Date().addingTimeInterval(-(asleep + awakeTotal))
        var cursor = start
        var stages: [SleepStageRecord] = []

        func addStage(_ type: SleepStageType, _ secs: Double) {
            guard secs > 0 else { return }
            let next = cursor.addingTimeInterval(secs)
            stages.append(SleepStageRecord(stageType: type, startTime: cursor, endTime: next, durationSeconds: secs, sourceDevice: source))
            cursor = next
        }

        addStage(.deep, deep)
        addStage(.light, light * 0.5)
        let wakes = max(0, awakeCount)
        if wakes > 0 && awakeTotal > 0 {
            let perWake = awakeTotal / Double(wakes)
            for _ in 0..<wakes {
                addStage(.awake, perWake)
                addStage(.light, (light * 0.5) / Double(wakes))
            }
        } else {
            addStage(.light, light * 0.5)
            addStage(.awake, awakeTotal)
        }
        addStage(.rem, rem)

        return SleepSession(
            startTime: start,
            endTime: cursor,
            stages: stages,
            sourceDevice: source,
            hasGranularHypnogram: true
        )
    }

    @Test func testFullTenSignalOptimalReadinessAndJsonRoundtrip() async throws {
        let session = makeSession(asleepHours: 8.1, efficiency: 94, remMinutes: 110, deepMinutes: 100, awakeCount: 1)
        let hrPts = (0..<12).map { i in
            IntradayHeartRatePoint(timestamp: Date().addingTimeInterval(Double(i) * -1800), bpm: 54.0 + Double(i % 4), sourceDevice: "Oura Ring")
        }

        let summary = ReadinessEngine.compute(
            hrvMs: 62.0,
            hrvSourceDevice: "Oura Ring",
            baselineHrvMs: 52.0,
            restingBpm: 53.0,
            rhrSourceDevice: "Oura Ring",
            baselineRhrBpm: 56.0,
            hrPoints: hrPts,
            parasympatheticPercent: 78,
            stressSourceDevice: "Oura Ring",
            primarySession: session,
            recentSleep7dSeconds: [7.8 * 3600, 7.9 * 3600, 8.0 * 3600],
            bodyTempC: 0.1,
            bodyTempSourceDevice: "Oura Ring",
            baselineBodyTempC: 0.0,
            respRate: 14.4,
            respSourceDevice: "Oura Ring",
            baselineRespRate: 14.5,
            spo2: 98.0,
            spo2SourceDevice: "Oura Ring",
            baselineSpo2: 98.0,
            primarySourceDevice: "Oura Ring"
        )

        #expect(summary.hasData == true)
        #expect(summary.activeSignalsCount == 10)
        #expect(summary.score >= 85)
        #expect(summary.statusEnum == .optimal)
        let weightSum = summary.pillars.recovery.effectiveWeight + summary.pillars.sleep.effectiveWeight + summary.pillars.bodyBalance.effectiveWeight
        #expect(abs(weightSum - 1.0) < 0.01)

        // JSON Roundtrip parity
        let data = try JSONEncoder().encode(summary)
        let decoded = try JSONDecoder().decode(ReadinessSummary.self, from: data)
        #expect(decoded == summary)
    }

    @Test func testMissingBodyBalanceDynamicReweighting() async throws {
        let session = makeSession(asleepHours: 7.4, efficiency: 89, remMinutes: 90, deepMinutes: 80, awakeCount: 4, source: "Pixel Watch 5")

        let summary = ReadinessEngine.compute(
            hrvMs: 49.0,
            hrvSourceDevice: "Pixel Watch 5",
            baselineHrvMs: 48.0,
            restingBpm: 60.0,
            rhrSourceDevice: "Pixel Watch 5",
            baselineRhrBpm: 59.0,
            hrPoints: [],
            parasympatheticPercent: 64,
            stressSourceDevice: "Pixel Watch 5",
            primarySession: session,
            recentSleep7dSeconds: [7.2 * 3600, 7.5 * 3600],
            bodyTempC: nil,
            respRate: nil,
            spo2: 97.0,
            spo2SourceDevice: "Pixel Watch 5",
            primarySourceDevice: "Pixel Watch 5"
        )

        #expect(summary.hasData == true)
        #expect(summary.activeSignalsCount == 8)
        #expect(summary.score >= 70)
        #expect(summary.pillars.recovery.hasData == true)
        #expect(summary.pillars.sleep.hasData == true)
        #expect(summary.pillars.bodyBalance.hasData == true)
        let weightSum = summary.pillars.recovery.effectiveWeight + summary.pillars.sleep.effectiveWeight + summary.pillars.bodyBalance.effectiveWeight
        #expect(abs(weightSum - 1.0) < 0.01)

        // Also test complete Body Balance missing (7/10 signals)
        let summaryNoBody = ReadinessEngine.compute(
            hrvMs: 50.0,
            baselineHrvMs: 48.0,
            restingBpm: 58.0,
            baselineRhrBpm: 59.0,
            parasympatheticPercent: 66,
            primarySession: session,
            recentSleep7dSeconds: [],
            bodyTempC: nil,
            respRate: nil,
            spo2: nil
        )
        #expect(summaryNoBody.activeSignalsCount == 7)
        #expect(summaryNoBody.pillars.bodyBalance.hasData == false)
        let twoPillarSum = summaryNoBody.pillars.recovery.effectiveWeight + summaryNoBody.pillars.sleep.effectiveWeight
        #expect(abs(twoPillarSum - 1.0) < 0.01)
    }

    @Test func testIllnessGuardFeverCapAndLowRecovery() async throws {
        let session = makeSession(asleepHours: 7.5, efficiency: 90, remMinutes: 90, deepMinutes: 90, awakeCount: 2)
        let summary = ReadinessEngine.compute(
            hrvMs: 31.0,
            baselineHrvMs: 50.0,
            restingBpm: 68.0,
            baselineRhrBpm: 58.0,
            parasympatheticPercent: 32,
            primarySession: session,
            bodyTempC: 37.8,
            baselineBodyTempC: 36.5,
            respRate: 18.2,
            baselineRespRate: 14.5,
            spo2: 95.0
        )

        #expect(summary.hasData == true)
        #expect(summary.score <= 55)
        #expect(summary.statusEnum == .payAttention || summary.statusEnum == .fair)
        #expect(summary.headline == "Body Under Strain")
    }

    @Test func testEmptyInputsProduceUnavailableSummary() async throws {
        let empty = ReadinessEngine.compute()
        #expect(empty.hasData == false)
        #expect(empty.score == 0)
        #expect(empty.activeSignalsCount == 0)
        #expect(empty.statusEnum == .unavailable)
    }
}
