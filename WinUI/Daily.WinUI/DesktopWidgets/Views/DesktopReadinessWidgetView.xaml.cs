using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Daily.Models.Health;
using Daily.Services.Health;
using Daily_WinUI.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace Daily_WinUI.DesktopWidgets.Views
{
    public sealed partial class DesktopReadinessWidgetView : UserControl, IDesktopWidgetView
    {
        private readonly DesktopWidgetModel _model;
        private readonly DesktopWidgetWindow _hostWindow;
        private IHealthHubService? _healthHubService;

        public DesktopReadinessWidgetView(DesktopWidgetModel model, DesktopWidgetWindow hostWindow)
        {
            _model = model;
            _hostWindow = hostWindow;
            this.InitializeComponent();
            ApplySizeLayout();
        }

        private void ApplySizeLayout()
        {
            if (_model.Size == DesktopWidgetSize.Small)
            {
                SmallLayout.Visibility = Visibility.Visible;
                MediumLayout.Visibility = Visibility.Collapsed;
                LargeLayout.Visibility = Visibility.Collapsed;
            }
            else if (_model.Size == DesktopWidgetSize.Large)
            {
                SmallLayout.Visibility = Visibility.Collapsed;
                MediumLayout.Visibility = Visibility.Collapsed;
                LargeLayout.Visibility = Visibility.Visible;
            }
            else
            {
                SmallLayout.Visibility = Visibility.Collapsed;
                MediumLayout.Visibility = Visibility.Visible;
                LargeLayout.Visibility = Visibility.Collapsed;
            }
        }

        private void UserControl_Loaded(object sender, RoutedEventArgs e)
        {
            try
            {
                _healthHubService = App.Current.Services?.GetService<IHealthHubService>();
            }
            catch { }

            DesktopWidgetLcarsStyler.ApplyLcarsInterior(this, _model.Size, Color.FromArgb(0xFF, 0x34, 0xC7, 0x59));
            RefreshData();
        }

        public void Detach()
        {
        }

        private static Color GetStatusColor(int score, bool hasData)
        {
            if (!hasData || score <= 0) return Color.FromArgb(200, 148, 163, 184);
            if (score >= 85) return Color.FromArgb(255, 52, 199, 89);
            if (score >= 70) return Color.FromArgb(255, 0, 199, 190);
            if (score >= 55) return Color.FromArgb(255, 255, 149, 0);
            return Color.FromArgb(255, 255, 69, 58);
        }

        public async void RefreshData()
        {
            if (_healthHubService == null)
            {
                try { _healthHubService = App.Current.Services?.GetService<IHealthHubService>(); } catch { }
            }

            try
            {
                ReadinessSummary? readiness = null;

                if (_healthHubService != null)
                {
                    var summary = await _healthHubService.GetDailySummaryAsync(DateTime.Today);
                    if (summary == null || (summary.SleepAsleepS == null && summary.Rhr == null && summary.HrvSdnn == null && summary.HrvRmssd == null))
                    {
                        var yesterday = await _healthHubService.GetDailySummaryAsync(DateTime.Today.AddDays(-1));
                        if (yesterday != null) summary = yesterday;
                    }

                    if (summary?.Summary?.Readiness is { HasData: true } srv && srv.Score > 0)
                    {
                        readiness = srv;
                    }
                    else if (summary != null)
                    {
                        double? hrv = (summary.HrvSdnn ?? 0) > 0 ? summary.HrvSdnn : summary.HrvRmssd;
                        int? paraPct = summary.Summary?.Stress?.ParasympatheticPercentV2
                            ?? (summary.StressAvg.HasValue ? Math.Clamp(100 - summary.StressAvg.Value, 10, 90) : null);

                        readiness = ReadinessEngine.Compute(
                            hrvMs: (hrv ?? 0) > 0 ? hrv : null,
                            baselineHrvMs: summary.Summary?.Stress?.BiometricDrivers?.BaselineHrvMs,
                            restingBpm: (summary.Rhr ?? 0) > 0 ? summary.Rhr : null,
                            parasympatheticPercent: paraPct,
                            primarySession: summary.Summary?.Sleep?.PrimarySession?.ToDomainSleepSession(),
                            spo2: (summary.Spo2 ?? 0) > 0 ? summary.Spo2 : null);
                    }
                }

                bool hasData = readiness?.HasData == true && readiness.Score > 0;
                int score = hasData ? readiness!.Score : 0;
                string status = hasData ? readiness!.Status : "Unavailable";
                string headline = readiness?.Headline ?? "Wear Device Tonight";
                string narrative = readiness?.Narrative ?? "Collecting baseline recovery, sleep, and body balance telemetry.";

                int rec = readiness?.Pillars.Recovery.HasData == true ? readiness.Pillars.Recovery.Score : 0;
                int slp = readiness?.Pillars.Sleep.HasData == true ? readiness.Pillars.Sleep.Score : 0;
                int bdy = readiness?.Pillars.BodyBalance.HasData == true ? readiness.Pillars.BodyBalance.Score : 0;

                var allContributors = new List<ReadinessContributor>();
                if (readiness != null)
                {
                    allContributors.AddRange(readiness.Pillars.Recovery.Contributors);
                    allContributors.AddRange(readiness.Pillars.Sleep.Contributors);
                    allContributors.AddRange(readiness.Pillars.BodyBalance.Contributors);
                }

                string hrvText = allContributors.FirstOrDefault(c => c.Id == "hrv_balance" && c.IsAvailable)?.FormattedValue ?? "--";
                string rhrText = allContributors.FirstOrDefault(c => c.Id == "resting_heart_rate" && c.IsAvailable)?.FormattedValue ?? "--";
                string sleepText = allContributors.FirstOrDefault(c => c.Id == "total_sleep" && c.IsAvailable)?.FormattedValue ?? "--";
                string tempText = allContributors.FirstOrDefault(c => c.Id == "body_temperature" && c.IsAvailable)?.FormattedValue ?? "--";

                var statusCol = GetStatusColor(score, hasData);
                var statusBrush = new SolidColorBrush(statusCol);
                var badgeBg = new SolidColorBrush(Color.FromArgb(36, statusCol.R, statusCol.G, statusCol.B));

                SmallProgressRing.Value = score;
                SmallProgressRing.Foreground = statusBrush;
                SmallScoreText.Text = hasData ? score.ToString() : "--";
                SmallStatusText.Text = status;
                SmallStatusText.Foreground = statusBrush;
                SmallPillarsText.Text = $"R {(rec > 0 ? rec : "--")} · S {(slp > 0 ? slp : "--")} · B {(bdy > 0 ? bdy : "--")}";
                SmallPillarsText.Foreground = statusBrush;

                MediumProgressRing.Value = score;
                MediumProgressRing.Foreground = statusBrush;
                MediumScoreText.Text = hasData ? score.ToString() : "--";
                MediumHeadlineText.Text = headline;
                MediumStatusText.Text = status;
                MediumStatusText.Foreground = statusBrush;
                MediumStatusBadge.Background = badgeBg;
                MediumRecoveryScoreText.Text = rec > 0 ? rec.ToString() : "--";
                MediumSleepScoreText.Text = slp > 0 ? slp.ToString() : "--";
                MediumBodyScoreText.Text = bdy > 0 ? bdy.ToString() : "--";
                MediumHrvText.Text = $"HRV {hrvText}";
                MediumRhrText.Text = $"RHR {rhrText}";
                MediumSleepText.Text = $"Sleep {sleepText}";

                LargeProgressRing.Value = score;
                LargeProgressRing.Foreground = statusBrush;
                LargeScoreText.Text = hasData ? score.ToString() : "--";
                LargeStatusText.Text = status;
                LargeStatusText.Foreground = statusBrush;
                LargeStatusBadge.Background = badgeBg;
                LargeSignalsText.Text = hasData
                    ? $"{readiness!.ActiveSignalsCount}/{readiness.TotalSignalsCount} signals · {readiness.PrimarySourceDevice ?? "Multi-Sensor"}"
                    : "0/10 signals · Waiting";
                LargeHeadlineText.Text = headline;
                LargeNarrativeText.Text = narrative;
                LargeRecoveryScoreText.Text = rec > 0 ? $"{rec}/100" : "--";
                LargeSleepScoreText.Text = slp > 0 ? $"{slp}/100" : "--";
                LargeBodyScoreText.Text = bdy > 0 ? $"{bdy}/100" : "--";
                LargeRecoveryBar.Value = rec;
                LargeSleepBar.Value = slp;
                LargeBodyBar.Value = bdy;
                LargeHrvText.Text = hrvText;
                LargeRhrText.Text = rhrText;
                LargeSleepTileText.Text = sleepText;
                LargeTempText.Text = tempText;

                _hostWindow.UpdateLcarsHeader("READINESS", status.ToUpperInvariant(), Color.FromArgb(0xFF, statusCol.R, statusCol.G, statusCol.B));
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[DesktopReadinessWidget] Error refreshing: {ex.Message}");
            }
        }
    }
}
