using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Daily.Models.Health;

namespace Daily.Services.Health
{
    public sealed class ReadinessHrSample
    {
        public double Bpm { get; set; }
        public string? SourceDevice { get; set; }
    }

    /// <summary>
    /// Deterministic 3-Pillar / 10-Contributor Clinical Readiness Engine
    /// 1:1 mathematical parity with `supabase/functions/health-engine/engine.ts` (`computeReadiness`),
    /// Swift `ReadinessEngine.swift`, and Kotlin `ReadinessEngine.kt`.
    /// </summary>
    public static class ReadinessEngine
    {
        private static double LerpScore(double x, double x0, double y0, double x1, double y1)
        {
            if (Math.Abs(x1 - x0) < 1e-9) return y0;
            var t = Math.Clamp((x - x0) / (x1 - x0), 0.0, 1.0);
            return y0 + t * (y1 - y0);
        }

        private static string FormatHm(double seconds)
        {
            var mins = Math.Max(0, (int)Math.Round(seconds / 60.0, MidpointRounding.AwayFromZero));
            var h = mins / 60;
            var m = mins % 60;
            return h > 0 ? $"{h}h {m}m" : $"{m}m";
        }

        private static ReadinessContributor MakeUnavailable(string id, string title, string pillarId, double baseWeight) =>
            new()
            {
                Id = id,
                Title = title,
                PillarId = pillarId,
                Score = null,
                Status = "Unavailable",
                FormattedValue = "--",
                DeltaText = null,
                BaselineText = null,
                BaseWeight = baseWeight,
                EffectiveWeight = 0.0,
                IsAvailable = false,
                SourceDevice = null
            };

        public static ReadinessSummary Compute(
            double? hrvMs = null,
            string? hrvSourceDevice = null,
            double? baselineHrvMs = null,
            double? restingBpm = null,
            string? rhrSourceDevice = null,
            double? baselineRhrBpm = null,
            IReadOnlyList<ReadinessHrSample>? hrPoints = null,
            int? parasympatheticPercent = null,
            string? stressSourceDevice = null,
            SleepSession? primarySession = null,
            IReadOnlyList<double>? recentSleep7dSeconds = null,
            double? bodyTempC = null,
            string? bodyTempSourceDevice = null,
            double? baselineBodyTempC = null,
            double? respRate = null,
            string? respSourceDevice = null,
            double? baselineRespRate = null,
            double? spo2 = null,
            string? spo2SourceDevice = null,
            double? baselineSpo2 = null,
            string? primarySourceDevice = null)
        {
            var pts = hrPoints ?? Array.Empty<ReadinessHrSample>();
            var sleep7d = recentSleep7dSeconds ?? Array.Empty<double>();

            // --- PILLAR 1: RECOVERY (40%) ---
            ReadinessContributor cHrv;
            if (hrvMs.HasValue && hrvMs.Value > 0)
            {
                var hrv = hrvMs.Value;
                var baseVal = (baselineHrvMs ?? 0) > 0 ? baselineHrvMs!.Value : 48.0;
                var ratio = hrv / baseVal;
                double raw = ratio >= 1.10 ? LerpScore(ratio, 1.10, 96.0, 1.35, 100.0)
                    : ratio >= 0.95 ? LerpScore(ratio, 0.95, 80.0, 1.10, 96.0)
                    : ratio >= 0.80 ? LerpScore(ratio, 0.80, 60.0, 0.95, 80.0)
                    : ratio >= 0.65 ? LerpScore(ratio, 0.65, 40.0, 0.80, 60.0)
                    : LerpScore(ratio, 0.35, 18.0, 0.65, 40.0);
                var sc = Math.Clamp((int)Math.Round(raw, MidpointRounding.AwayFromZero), 15, 100);
                var pctDiff = (int)Math.Round(((hrv - baseVal) / baseVal) * 100.0, MidpointRounding.AwayFromZero);
                cHrv = new ReadinessContributor
                {
                    Id = "hrv_balance",
                    Title = "HRV Balance",
                    PillarId = "recovery",
                    Score = sc,
                    Status = ReadinessStatusHelper.FromScore(sc),
                    FormattedValue = $"{(int)Math.Round(hrv, MidpointRounding.AwayFromZero)} ms",
                    DeltaText = $"{(pctDiff >= 0 ? "+" : "")}{pctDiff}% vs 28d",
                    BaselineText = $"28d avg {(int)Math.Round(baseVal, MidpointRounding.AwayFromZero)} ms",
                    BaseWeight = 0.16,
                    EffectiveWeight = 0.16,
                    IsAvailable = true,
                    SourceDevice = hrvSourceDevice
                };
            }
            else
            {
                cHrv = MakeUnavailable("hrv_balance", "HRV Balance", "recovery", 0.16);
            }

            ReadinessContributor cRhr;
            if (restingBpm.HasValue && restingBpm.Value > 25)
            {
                var rhr = restingBpm.Value;
                var baseVal = (baselineRhrBpm ?? 0) > 30 ? baselineRhrBpm!.Value : 60.0;
                var d = rhr - baseVal;
                double raw = d <= -2 ? (rhr < 38 ? 85.0 : LerpScore(d, -8.0, 100.0, -2.0, 95.0))
                    : d <= 1 ? LerpScore(d, -2.0, 95.0, 1.0, 85.0)
                    : d <= 4 ? LerpScore(d, 1.0, 85.0, 4.0, 68.0)
                    : d <= 8 ? LerpScore(d, 4.0, 68.0, 8.0, 45.0)
                    : LerpScore(d, 8.0, 45.0, 15.0, 20.0);
                var sc = Math.Clamp((int)Math.Round(raw, MidpointRounding.AwayFromZero), 15, 100);
                var dInt = (int)Math.Round(d, MidpointRounding.AwayFromZero);
                cRhr = new ReadinessContributor
                {
                    Id = "resting_heart_rate",
                    Title = "Resting Heart Rate",
                    PillarId = "recovery",
                    Score = sc,
                    Status = ReadinessStatusHelper.FromScore(sc),
                    FormattedValue = $"{(int)Math.Round(rhr, MidpointRounding.AwayFromZero)} bpm",
                    DeltaText = $"{(dInt > 0 ? "+" : "")}{dInt} bpm vs 28d",
                    BaselineText = $"28d avg {(int)Math.Round(baseVal, MidpointRounding.AwayFromZero)} bpm",
                    BaseWeight = 0.14,
                    EffectiveWeight = 0.14,
                    IsAvailable = true,
                    SourceDevice = rhrSourceDevice
                };
            }
            else
            {
                cRhr = MakeUnavailable("resting_heart_rate", "Resting Heart Rate", "recovery", 0.14);
            }

            ReadinessContributor cRecTime;
            if (pts.Count >= 6)
            {
                var effRhr = (restingBpm ?? 0) > 30 ? restingBpm!.Value : 62.0;
                var recCount = pts.Count(p => p.Bpm <= effRhr + 8.0);
                var pct = ((double)recCount / pts.Count) * 100.0;
                double raw = pct >= 75 ? LerpScore(pct, 75.0, 90.0, 98.0, 100.0)
                    : pct >= 55 ? LerpScore(pct, 55.0, 75.0, 75.0, 90.0)
                    : pct >= 35 ? LerpScore(pct, 35.0, 55.0, 55.0, 75.0)
                    : LerpScore(pct, 10.0, 25.0, 35.0, 55.0);
                var sc = Math.Clamp((int)Math.Round(raw, MidpointRounding.AwayFromZero), 20, 100);
                cRecTime = new ReadinessContributor
                {
                    Id = "recovery_state_time",
                    Title = "Time in Recovery State",
                    PillarId = "recovery",
                    Score = sc,
                    Status = ReadinessStatusHelper.FromScore(sc),
                    FormattedValue = $"{(int)Math.Round(pct, MidpointRounding.AwayFromZero)}%",
                    DeltaText = "HR recovery zone",
                    BaselineText = "Target ≥ 65%",
                    BaseWeight = 0.10,
                    EffectiveWeight = 0.10,
                    IsAvailable = true,
                    SourceDevice = pts.LastOrDefault()?.SourceDevice ?? stressSourceDevice
                };
            }
            else if (parasympatheticPercent.HasValue && parasympatheticPercent.Value > 0)
            {
                var pct = Math.Clamp(parasympatheticPercent.Value, 10, 95);
                double raw = pct >= 75 ? LerpScore(pct, 75.0, 90.0, 95.0, 100.0)
                    : pct >= 55 ? LerpScore(pct, 55.0, 75.0, 75.0, 90.0)
                    : pct >= 35 ? LerpScore(pct, 35.0, 55.0, 55.0, 75.0)
                    : LerpScore(pct, 10.0, 25.0, 35.0, 55.0);
                var sc = Math.Clamp((int)Math.Round(raw, MidpointRounding.AwayFromZero), 20, 100);
                cRecTime = new ReadinessContributor
                {
                    Id = "recovery_state_time",
                    Title = "Time in Recovery State",
                    PillarId = "recovery",
                    Score = sc,
                    Status = ReadinessStatusHelper.FromScore(sc),
                    FormattedValue = $"{pct}%",
                    DeltaText = "Parasympathetic balance",
                    BaselineText = "Target ≥ 65%",
                    BaseWeight = 0.10,
                    EffectiveWeight = 0.10,
                    IsAvailable = true,
                    SourceDevice = stressSourceDevice
                };
            }
            else
            {
                cRecTime = MakeUnavailable("recovery_state_time", "Time in Recovery State", "recovery", 0.10);
            }

            // --- PILLAR 2: SLEEP (35%) ---
            ReadinessContributor cTotalSleep, cRestorative, cTimeAwake, cFrag;
            if (primarySession != null && primarySession.AsleepSeconds > 0)
            {
                static double ScoreSleepHrs(double h) =>
                    h >= 7.5 ? LerpScore(h, 7.5, 92.0, 9.0, 100.0)
                    : h >= 6.5 ? LerpScore(h, 6.5, 78.0, 7.5, 92.0)
                    : h >= 5.5 ? LerpScore(h, 5.5, 60.0, 6.5, 78.0)
                    : h >= 4.5 ? LerpScore(h, 4.5, 42.0, 5.5, 60.0)
                    : LerpScore(h, 2.0, 20.0, 4.5, 42.0);

                var todayH = primarySession.AsleepSeconds / 3600.0;
                var valid7d = sleep7d.Where(s => s > 0).ToList();
                double? avg7d = valid7d.Count > 0 ? valid7d.Average() : null;
                var rawSleepScore = avg7d.HasValue
                    ? 0.65 * ScoreSleepHrs(todayH) + 0.35 * ScoreSleepHrs(avg7d.Value / 3600.0)
                    : ScoreSleepHrs(todayH);
                var scTotal = Math.Clamp((int)Math.Round(rawSleepScore, MidpointRounding.AwayFromZero), 15, 100);
                cTotalSleep = new ReadinessContributor
                {
                    Id = "total_sleep_trend",
                    Title = "Total Sleep & 7d Trend",
                    PillarId = "sleep",
                    Score = scTotal,
                    Status = ReadinessStatusHelper.FromScore(scTotal),
                    FormattedValue = FormatHm(primarySession.AsleepSeconds),
                    DeltaText = avg7d.HasValue ? $"7d avg {FormatHm(avg7d.Value)}" : "Target 7h 30m+",
                    BaselineText = "65% night • 35% 7d trend",
                    BaseWeight = 0.12,
                    EffectiveWeight = 0.12,
                    IsAvailable = true,
                    SourceDevice = primarySession.SourceDevice
                };

                var restSecs = primarySession.RemSeconds + primarySession.DeepSeconds;
                var restPct = restSecs > 0
                    ? (restSecs / Math.Max(1.0, primarySession.AsleepSeconds)) * 100.0
                    : primarySession.RestorativePercent;
                if (restPct > 0)
                {
                    double rawRest = restPct >= 38 ? LerpScore(restPct, 38.0, 90.0, 52.0, 100.0)
                        : restPct >= 30 ? LerpScore(restPct, 30.0, 75.0, 38.0, 90.0)
                        : restPct >= 22 ? LerpScore(restPct, 22.0, 55.0, 30.0, 75.0)
                        : LerpScore(restPct, 8.0, 25.0, 22.0, 55.0);
                    var scRest = Math.Clamp((int)Math.Round(rawRest, MidpointRounding.AwayFromZero), 20, 100);
                    cRestorative = new ReadinessContributor
                    {
                        Id = "restorative_sleep",
                        Title = "Restorative Sleep (REM + Deep)",
                        PillarId = "sleep",
                        Score = scRest,
                        Status = ReadinessStatusHelper.FromScore(scRest),
                        FormattedValue = $"{(int)Math.Round(restPct, MidpointRounding.AwayFromZero)}%",
                        DeltaText = restSecs > 0 ? FormatHm(restSecs) : "REM + Deep",
                        BaselineText = "Optimal ≥ 35%",
                        BaseWeight = 0.10,
                        EffectiveWeight = 0.10,
                        IsAvailable = true,
                        SourceDevice = primarySession.SourceDevice
                    };
                }
                else
                {
                    cRestorative = MakeUnavailable("restorative_sleep", "Restorative Sleep (REM + Deep)", "sleep", 0.10);
                }

                var rawEff = primarySession.EfficiencyPercent > 0
                    ? primarySession.EfficiencyPercent
                    : (int)Math.Round((primarySession.AsleepSeconds / Math.Max(primarySession.AsleepSeconds, Math.Max(1.0, primarySession.DurationSeconds))) * 100.0, MidpointRounding.AwayFromZero);
                var eff = Math.Clamp(rawEff, 15, 100);
                double rawAwake = eff >= 90 ? LerpScore(eff, 90.0, 92.0, 99.0, 100.0)
                    : eff >= 82 ? LerpScore(eff, 82.0, 76.0, 90.0, 92.0)
                    : eff >= 72 ? LerpScore(eff, 72.0, 58.0, 82.0, 76.0)
                    : LerpScore(eff, 45.0, 25.0, 72.0, 58.0);
                var scAwake = Math.Clamp((int)Math.Round(rawAwake, MidpointRounding.AwayFromZero), 20, 100);
                cTimeAwake = new ReadinessContributor
                {
                    Id = "time_awake",
                    Title = "Time Awake & Efficiency",
                    PillarId = "sleep",
                    Score = scAwake,
                    Status = ReadinessStatusHelper.FromScore(scAwake),
                    FormattedValue = primarySession.AwakeSeconds > 0 ? FormatHm(primarySession.AwakeSeconds) : $"{eff}% eff",
                    DeltaText = $"{eff}% efficiency",
                    BaselineText = "Optimal ≥ 90% eff",
                    BaseWeight = 0.06,
                    EffectiveWeight = 0.06,
                    IsAvailable = true,
                    SourceDevice = primarySession.SourceDevice
                };

                var sleepHours = Math.Max(1.0, primarySession.AsleepSeconds / 3600.0);
                var hasWakeEvents = primarySession.AwakeCount > 0 || (primarySession.HasGranularHypnogram && primarySession.Stages.Count > 0);
                int scFrag;
                string fragValText, fragDeltaText;
                if (hasWakeEvents)
                {
                    var wakes = Math.Max(0, primarySession.AwakeCount);
                    var wph = wakes / sleepHours;
                    double rawFrag = wph <= 0.8 ? LerpScore(wph, 0.0, 100.0, 0.8, 92.0)
                        : wph <= 1.8 ? LerpScore(wph, 0.8, 92.0, 1.8, 74.0)
                        : wph <= 3.2 ? LerpScore(wph, 1.8, 74.0, 3.2, 52.0)
                        : LerpScore(wph, 3.2, 52.0, 6.0, 25.0);
                    scFrag = Math.Clamp((int)Math.Round(rawFrag, MidpointRounding.AwayFromZero), 20, 100);
                    fragValText = wakes == 1 ? "1 wake" : $"{wakes} wakes";
                    fragDeltaText = string.Create(CultureInfo.InvariantCulture, $"{wph:F1}/hr");
                }
                else
                {
                    scFrag = eff >= 90 ? 90 : eff >= 82 ? 78 : eff >= 72 ? 60 : 42;
                    fragValText = $"{eff}% steady";
                    fragDeltaText = "Estimated from efficiency";
                }
                cFrag = new ReadinessContributor
                {
                    Id = "sleep_fragmentation",
                    Title = "Sleep Fragmentation",
                    PillarId = "sleep",
                    Score = scFrag,
                    Status = ReadinessStatusHelper.FromScore(scFrag),
                    FormattedValue = fragValText,
                    DeltaText = fragDeltaText,
                    BaselineText = "Optimal ≤ 1.0/hr",
                    BaseWeight = 0.07,
                    EffectiveWeight = 0.07,
                    IsAvailable = true,
                    SourceDevice = primarySession.SourceDevice
                };
            }
            else
            {
                cTotalSleep = MakeUnavailable("total_sleep_trend", "Total Sleep & 7d Trend", "sleep", 0.12);
                cRestorative = MakeUnavailable("restorative_sleep", "Restorative Sleep (REM + Deep)", "sleep", 0.10);
                cTimeAwake = MakeUnavailable("time_awake", "Time Awake & Efficiency", "sleep", 0.06);
                cFrag = MakeUnavailable("sleep_fragmentation", "Sleep Fragmentation", "sleep", 0.07);
            }

            // --- PILLAR 3: BODY BALANCE (25%) ---
            ReadinessContributor cTemp;
            double? tempDeltaC = null;
            if (bodyTempC.HasValue && double.IsFinite(bodyTempC.Value) &&
                ((bodyTempC.Value >= -4.0 && bodyTempC.Value <= 4.0) || (bodyTempC.Value >= 33.0 && bodyTempC.Value <= 42.0)))
            {
                var t = bodyTempC.Value;
                var isAbsolute = t >= 30.0;
                var baseTemp = isAbsolute
                    ? (baselineBodyTempC.HasValue && baselineBodyTempC.Value >= 33.0 && baselineBodyTempC.Value <= 41.0 ? baselineBodyTempC.Value : 36.5)
                    : (baselineBodyTempC.HasValue && Math.Abs(baselineBodyTempC.Value) <= 4.0 ? baselineBodyTempC.Value : 0.0);
                var d = t - baseTemp;
                tempDeltaC = d;
                var absD = Math.Abs(d);
                double rawTemp = absD <= 0.3 ? LerpScore(absD, 0.0, 100.0, 0.3, 92.0)
                    : absD <= 0.6 ? LerpScore(absD, 0.3, 92.0, 0.6, 74.0)
                    : absD <= 1.0 ? LerpScore(absD, 0.6, 74.0, 1.0, 48.0)
                    : LerpScore(absD, 1.0, 48.0, 2.0, 18.0);
                var scTemp = Math.Clamp((int)Math.Round(rawTemp, MidpointRounding.AwayFromZero), 15, 100);
                var dStr = string.Create(CultureInfo.InvariantCulture, $"{(d >= 0 ? "+" : "")}{d:F1}°C");
                cTemp = new ReadinessContributor
                {
                    Id = "body_temperature",
                    Title = "Body Temperature",
                    PillarId = "body_balance",
                    Score = scTemp,
                    Status = ReadinessStatusHelper.FromScore(scTemp),
                    FormattedValue = isAbsolute ? string.Create(CultureInfo.InvariantCulture, $"{t:F1}°C") : dStr,
                    DeltaText = $"{dStr} vs 28d",
                    BaselineText = isAbsolute ? string.Create(CultureInfo.InvariantCulture, $"28d avg {baseTemp:F1}°C") : "Baseline ±0.3°C",
                    BaseWeight = 0.11,
                    EffectiveWeight = 0.11,
                    IsAvailable = true,
                    SourceDevice = bodyTempSourceDevice
                };
            }
            else
            {
                cTemp = MakeUnavailable("body_temperature", "Body Temperature", "body_balance", 0.11);
            }

            ReadinessContributor cResp;
            if (respRate.HasValue && respRate.Value > 4.0 && respRate.Value < 45.0)
            {
                var rr = respRate.Value;
                var baseResp = baselineRespRate.HasValue && baselineRespRate.Value > 6.0 && baselineRespRate.Value < 35.0 ? baselineRespRate.Value : 14.5;
                var d = rr - baseResp;
                var absD = Math.Abs(d);
                double rawResp = absD <= 0.8 ? LerpScore(absD, 0.0, 100.0, 0.8, 92.0)
                    : absD <= 1.8 ? LerpScore(absD, 0.8, 92.0, 1.8, 72.0)
                    : absD <= 3.0 ? LerpScore(absD, 1.8, 72.0, 3.0, 48.0)
                    : LerpScore(absD, 3.0, 48.0, 5.5, 22.0);
                var scResp = Math.Clamp((int)Math.Round(rawResp, MidpointRounding.AwayFromZero), 20, 100);
                var dStr = string.Create(CultureInfo.InvariantCulture, $"{(d >= 0 ? "+" : "")}{d:F1} br/m");
                cResp = new ReadinessContributor
                {
                    Id = "respiratory_rate",
                    Title = "Respiratory Rate",
                    PillarId = "body_balance",
                    Score = scResp,
                    Status = ReadinessStatusHelper.FromScore(scResp),
                    FormattedValue = string.Create(CultureInfo.InvariantCulture, $"{rr:F1} br/m"),
                    DeltaText = $"{dStr} vs 28d",
                    BaselineText = string.Create(CultureInfo.InvariantCulture, $"28d avg {baseResp:F1} br/m"),
                    BaseWeight = 0.08,
                    EffectiveWeight = 0.08,
                    IsAvailable = true,
                    SourceDevice = respSourceDevice
                };
            }
            else
            {
                cResp = MakeUnavailable("respiratory_rate", "Respiratory Rate", "body_balance", 0.08);
            }

            ReadinessContributor cSpo2;
            if (spo2.HasValue && spo2.Value >= 75.0 && spo2.Value <= 100.0)
            {
                var sp = spo2.Value;
                double rawSpo2 = sp >= 97.0 ? LerpScore(sp, 97.0, 95.0, 100.0, 100.0)
                    : sp >= 95.0 ? LerpScore(sp, 95.0, 82.0, 97.0, 95.0)
                    : sp >= 92.0 ? LerpScore(sp, 92.0, 55.0, 95.0, 82.0)
                    : LerpScore(sp, 85.0, 20.0, 92.0, 55.0);
                double? baseSp = baselineSpo2.HasValue && baselineSpo2.Value >= 88.0 && baselineSpo2.Value <= 100.0 ? baselineSpo2.Value : null;
                if (baseSp.HasValue && sp < baseSp.Value - 1.5) rawSpo2 -= 8.0;
                var scSpo2 = Math.Clamp((int)Math.Round(rawSpo2, MidpointRounding.AwayFromZero), 20, 100);
                var valText = Math.Abs(sp % 1.0) < 1e-6 ? $"{(int)Math.Round(sp)}%" : string.Create(CultureInfo.InvariantCulture, $"{sp:F1}%");
                var deltaStr = baseSp.HasValue
                    ? string.Create(CultureInfo.InvariantCulture, $"{(sp - baseSp.Value >= 0 ? "+" : "")}{(sp - baseSp.Value):F1}% vs 28d")
                    : "Steady oxygenation";
                cSpo2 = new ReadinessContributor
                {
                    Id = "nighttime_breathing",
                    Title = "Nighttime Breathing (SpO2)",
                    PillarId = "body_balance",
                    Score = scSpo2,
                    Status = ReadinessStatusHelper.FromScore(scSpo2),
                    FormattedValue = valText,
                    DeltaText = deltaStr,
                    BaselineText = baseSp.HasValue ? string.Create(CultureInfo.InvariantCulture, $"28d avg {baseSp.Value:F1}%") : "Optimal ≥ 96%",
                    BaseWeight = 0.06,
                    EffectiveWeight = 0.06,
                    IsAvailable = true,
                    SourceDevice = spo2SourceDevice
                };
            }
            else
            {
                cSpo2 = MakeUnavailable("nighttime_breathing", "Nighttime Breathing (SpO2)", "body_balance", 0.06);
            }

            // --- FINALIZE PILLARS ---
            static ReadinessPillarScore FinalizePillar(string id, string title, double baseWeight, List<ReadinessContributor> contributors)
            {
                var avail = contributors.Where(c => c.IsAvailable && c.Score.HasValue).ToList();
                if (avail.Count == 0)
                {
                    return new ReadinessPillarScore
                    {
                        Id = id,
                        Title = title,
                        Score = 0,
                        Status = "Unavailable",
                        BaseWeight = baseWeight,
                        EffectiveWeight = 0.0,
                        HasData = false,
                        Contributors = contributors
                    };
                }
                var sumWeights = avail.Sum(c => c.BaseWeight);
                double weightedSum = 0.0;
                foreach (var c in contributors)
                {
                    if (!c.IsAvailable || !c.Score.HasValue) continue;
                    c.EffectiveWeight = Math.Round((c.BaseWeight / sumWeights) * 1000.0) / 1000.0;
                    weightedSum += c.Score.Value * (c.BaseWeight / sumWeights);
                }
                var pillarScore = Math.Clamp((int)Math.Round(weightedSum, MidpointRounding.AwayFromZero), 1, 100);
                return new ReadinessPillarScore
                {
                    Id = id,
                    Title = title,
                    Score = pillarScore,
                    Status = ReadinessStatusHelper.FromScore(pillarScore),
                    BaseWeight = baseWeight,
                    EffectiveWeight = baseWeight,
                    HasData = true,
                    Contributors = contributors
                };
            }

            var pRecovery = FinalizePillar("recovery", "Recovery", 0.40, new() { cHrv, cRhr, cRecTime });
            var pSleep = FinalizePillar("sleep", "Sleep", 0.35, new() { cTotalSleep, cRestorative, cTimeAwake, cFrag });
            var pBody = FinalizePillar("body_balance", "Body Balance", 0.25, new() { cTemp, cResp, cSpo2 });

            var allContributors = pRecovery.Contributors.Concat(pSleep.Contributors).Concat(pBody.Contributors).ToList();
            var activeSignalsCount = allContributors.Count(c => c.IsAvailable);
            var activePillars = new[] { pRecovery, pSleep, pBody }.Where(p => p.HasData).ToList();

            if (activeSignalsCount == 0 || activePillars.Count == 0)
            {
                return new ReadinessSummary
                {
                    PrimarySourceDevice = primarySourceDevice,
                    Pillars = new ReadinessPillarsContainer { Recovery = pRecovery, Sleep = pSleep, BodyBalance = pBody }
                };
            }

            var totalPillarWeight = activePillars.Sum(p => p.BaseWeight);
            pRecovery.EffectiveWeight = pRecovery.HasData ? Math.Round((pRecovery.BaseWeight / totalPillarWeight) * 1000.0) / 1000.0 : 0.0;
            pSleep.EffectiveWeight = pSleep.HasData ? Math.Round((pSleep.BaseWeight / totalPillarWeight) * 1000.0) / 1000.0 : 0.0;
            pBody.EffectiveWeight = pBody.HasData ? Math.Round((pBody.BaseWeight / totalPillarWeight) * 1000.0) / 1000.0 : 0.0;

            var rawOverall = activePillars.Sum(p => p.Score * (p.BaseWeight / totalPillarWeight));
            var overallScore = Math.Clamp((int)Math.Round(rawOverall, MidpointRounding.AwayFromZero), 1, 100);

            var illnessGuard = tempDeltaC.HasValue && tempDeltaC.Value >= 1.0;
            if (illnessGuard && overallScore > 55) overallScore = 55;

            var status = ReadinessStatusHelper.FromScore(overallScore);
            var confidence = activeSignalsCount >= 7 ? "High" : activeSignalsCount >= 4 ? "Moderate" : "Limited";
            var availSorted = allContributors.Where(c => c.IsAvailable && c.Score.HasValue).OrderByDescending(c => c.Score!.Value).ToList();
            var strongest = availSorted.FirstOrDefault();
            var weakest = availSorted.LastOrDefault();

            string headline, narrative;
            if (illnessGuard)
            {
                headline = "Body Under Strain";
                narrative = string.Create(CultureInfo.InvariantCulture, $"Body temperature is elevated (+{tempDeltaC!.Value:F1}°C vs baseline). Prioritize rest and hydration today.");
            }
            else if (status == "Optimal")
            {
                headline = "Primed for Peak Output";
                narrative = strongest != null
                    ? $"{strongest.Title} ({strongest.FormattedValue}) and overnight recovery are aligned near your personal best."
                    : "Autonomic balance, sleep architecture, and body stability are firing cleanly.";
            }
            else if (status == "Good")
            {
                headline = "Ready to Perform";
                narrative = (weakest != null && weakest.Score < 72)
                    ? $"Solid baseline overall; keep an eye on {weakest.Title.ToLowerInvariant()} ({weakest.FormattedValue}) later today."
                    : "Strong overall recovery with balanced nervous system and sleep metrics.";
            }
            else if (status == "Fair")
            {
                headline = "Pace Yourself Today";
                narrative = weakest != null
                    ? $"{weakest.Title} ({weakest.FormattedValue}) is trailing your 28d baseline. Mix lighter effort with recovery breaks."
                    : "Signs of moderate recovery demand. Keep strain balanced today.";
            }
            else
            {
                headline = "Prioritize Recovery";
                narrative = weakest != null
                    ? $"{weakest.Title} ({weakest.FormattedValue}) signals elevated physiological load. Favor gentle movement and an early bedtime."
                    : "Physiological recovery markers are depressed. Focus on rest and low strain today.";
            }

            return new ReadinessSummary
            {
                Score = overallScore,
                HasData = true,
                Status = status,
                Headline = headline,
                Narrative = narrative,
                ActiveSignalsCount = activeSignalsCount,
                TotalSignalsCount = 10,
                Confidence = confidence,
                PrimarySourceDevice = primarySourceDevice,
                Pillars = new ReadinessPillarsContainer { Recovery = pRecovery, Sleep = pSleep, BodyBalance = pBody }
            };
        }

        public static double? ComputeMedian(IEnumerable<double> values)
        {
            var sorted = values.Where(double.IsFinite).OrderBy(v => v).ToList();
            if (sorted.Count < 2) return null;
            var mid = sorted.Count / 2;
            var median = sorted.Count % 2 == 1 ? sorted[mid] : (sorted[mid - 1] + sorted[mid]) / 2.0;
            return Math.Round(median * 100.0) / 100.0;
        }
    }
}
