using System;
using System.Collections.Generic;
using Daily.Models.Health;
using Daily.Services.Health;
using Xunit;

namespace Daily.Health.Tests
{
    public class ReadinessEngineTests
    {
        private static SleepSession MakeSession(
            double asleepHours = 8.0,
            int efficiency = 92,
            double remMinutes = 105,
            double deepMinutes = 95,
            int awakeCount = 2,
            string source = "Oura Ring")
        {
            var asleepSecs = asleepHours * 3600.0;
            var awakeTotal = Math.Max(0.0, asleepSecs * ((100.0 - efficiency) / Math.Max(1, efficiency)));
            var remSecs = remMinutes * 60.0;
            var deepSecs = deepMinutes * 60.0;
            var lightSecs = Math.Max(0.0, asleepSecs - remSecs - deepSecs);
            var end = DateTime.UtcNow;
            var start = end.AddSeconds(-(asleepSecs + awakeTotal));
            var cursor = start;
            var stages = new List<HealthTelemetry>();

            void AddStage(string type, double secs)
            {
                if (secs <= 0) return;
                var next = cursor.AddSeconds(secs);
                stages.Add(new HealthTelemetry
                {
                    TypeString = type,
                    StartTime = cursor,
                    EndTime = next,
                    SourceDevice = source
                });
                cursor = next;
            }

            AddStage("sleep_stage_deep", deepSecs);
            AddStage("sleep_stage_light", lightSecs * 0.5);
            if (awakeCount > 0 && awakeTotal > 0)
            {
                var perWake = awakeTotal / awakeCount;
                for (int i = 0; i < awakeCount; i++)
                {
                    AddStage("sleep_stage_awake", perWake);
                    AddStage("sleep_stage_light", (lightSecs * 0.5) / awakeCount);
                }
            }
            else
            {
                AddStage("sleep_stage_light", lightSecs * 0.5);
                AddStage("sleep_stage_awake", awakeTotal);
            }
            AddStage("sleep_stage_rem", remSecs);

            return new SleepSession
            {
                StartTime = start,
                EndTime = cursor,
                Stages = stages,
                SourceDevice = source,
                HasGranularHypnogram = true
            };
        }

        [Fact]
        public void TestFullTenSignalOptimalReadinessAndJsonRoundtrip()
        {
            var session = MakeSession(asleepHours: 8.1, efficiency: 94, remMinutes: 110, deepMinutes: 100, awakeCount: 1);
            var hrPts = new List<ReadinessHrSample>();
            for (int i = 0; i < 12; i++)
            {
                hrPts.Add(new ReadinessHrSample { Bpm = 54.0 + (i % 4), SourceDevice = "Oura Ring" });
            }

            var summary = ReadinessEngine.Compute(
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
                recentSleep7dSeconds: new[] { 7.8 * 3600, 7.9 * 3600, 8.0 * 3600 },
                bodyTempC: 0.1,
                bodyTempSourceDevice: "Oura Ring",
                baselineBodyTempC: 0.0,
                respRate: 14.4,
                respSourceDevice: "Oura Ring",
                baselineRespRate: 14.5,
                spo2: 98.0,
                spo2SourceDevice: "Oura Ring",
                baselineSpo2: 98.0,
                primarySourceDevice: "Oura Ring");

            Assert.True(summary.HasData);
            Assert.Equal(10, summary.ActiveSignalsCount);
            Assert.True(summary.Score >= 85);
            Assert.Equal("Optimal", summary.Status);
            var weightSum = summary.Pillars.Recovery.EffectiveWeight + summary.Pillars.Sleep.EffectiveWeight + summary.Pillars.BodyBalance.EffectiveWeight;
            Assert.True(Math.Abs(weightSum - 1.0) < 0.01);

            var payload = new DailyHealthSummaryPayload { Date = "2026-12-07", Readiness = summary };
            var json = HealthJsonSerializer.Serialize(payload, indented: false);
            var decoded = HealthJsonSerializer.Deserialize<DailyHealthSummaryPayload>(json);
            Assert.NotNull(decoded?.Readiness);
            Assert.Equal(summary.Score, decoded!.Readiness!.Score);
            Assert.Equal(summary.ActiveSignalsCount, decoded.Readiness.ActiveSignalsCount);
        }

        [Fact]
        public void TestMissingBodyBalanceDynamicReweighting()
        {
            var session = MakeSession(asleepHours: 7.4, efficiency: 89, remMinutes: 90, deepMinutes: 80, awakeCount: 4, source: "Pixel Watch 5");

            var summary = ReadinessEngine.Compute(
                hrvMs: 49.0,
                hrvSourceDevice: "Pixel Watch 5",
                baselineHrvMs: 48.0,
                restingBpm: 60.0,
                rhrSourceDevice: "Pixel Watch 5",
                baselineRhrBpm: 59.0,
                parasympatheticPercent: 64,
                stressSourceDevice: "Pixel Watch 5",
                primarySession: session,
                recentSleep7dSeconds: new[] { 7.2 * 3600, 7.5 * 3600 },
                spo2: 97.0,
                spo2SourceDevice: "Pixel Watch 5",
                primarySourceDevice: "Pixel Watch 5");

            Assert.Equal(8, summary.ActiveSignalsCount);
            Assert.True(summary.Score >= 70);
            Assert.True(Math.Abs(summary.Pillars.Recovery.EffectiveWeight + summary.Pillars.Sleep.EffectiveWeight + summary.Pillars.BodyBalance.EffectiveWeight - 1.0) < 0.01);

            var noBody = ReadinessEngine.Compute(
                hrvMs: 50.0,
                baselineHrvMs: 48.0,
                restingBpm: 58.0,
                baselineRhrBpm: 59.0,
                parasympatheticPercent: 66,
                primarySession: session);
            Assert.Equal(7, noBody.ActiveSignalsCount);
            Assert.False(noBody.Pillars.BodyBalance.HasData);
            Assert.True(Math.Abs(noBody.Pillars.Recovery.EffectiveWeight + noBody.Pillars.Sleep.EffectiveWeight - 1.0) < 0.01);
        }

        [Fact]
        public void TestIllnessGuardFeverCapAndLowRecovery()
        {
            var session = MakeSession(asleepHours: 7.5, efficiency: 90, remMinutes: 90, deepMinutes: 90, awakeCount: 2);
            var summary = ReadinessEngine.Compute(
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
                spo2: 95.0);

            Assert.True(summary.HasData);
            Assert.True(summary.Score <= 55);
            Assert.Equal("Body Under Strain", summary.Headline);
        }

        [Fact]
        public void TestEmptyInputsProduceUnavailableSummary()
        {
            var empty = ReadinessEngine.Compute();
            Assert.False(empty.HasData);
            Assert.Equal(0, empty.Score);
            Assert.Equal(0, empty.ActiveSignalsCount);
            Assert.Equal("Unavailable", empty.Status);
        }
    }
}
