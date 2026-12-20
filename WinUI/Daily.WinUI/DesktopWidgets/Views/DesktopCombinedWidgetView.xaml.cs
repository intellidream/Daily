using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Daily.Services;
using Daily.Services.Finances;
using Daily.Services.Health;
using Daily_WinUI.Services;
using Daily_WinUI.Services.Cosmos;
#if !WIDGETS_HOST
using Daily_WinUI.Controls;
#endif

namespace Daily_WinUI.DesktopWidgets.Views
{
    public sealed partial class DesktopCombinedWidgetView : UserControl, IDesktopWidgetView
    {
        private readonly DesktopWidgetModel _model;
        private readonly DesktopWidgetWindow _hostWindow;

        private IHabitsService? _habitsService;
        private IFinancesService? _financesService;
        private IHealthHubService? _healthHubService;
        private ITagdosService? _tagdosService;

        public DesktopCombinedWidgetView(DesktopWidgetModel model, DesktopWidgetWindow hostWindow)
        {
            _model = model;
            _hostWindow = hostWindow;
            this.InitializeComponent();

            ApplySizeLayout();
        }

        private void ApplySizeLayout()
        {
            if (_model.Size == DesktopWidgetSize.Large)
            {
                MediumLayout.Visibility = Visibility.Collapsed;
                LargeLayout.Visibility = Visibility.Visible;
            }
            else
            {
                MediumLayout.Visibility = Visibility.Visible;
                LargeLayout.Visibility = Visibility.Collapsed;
            }
        }

        private void UserControl_Loaded(object sender, RoutedEventArgs e)
        {
            try
            {
                _habitsService = App.Current.Services?.GetService<IHabitsService>();
                if (_habitsService != null)
                {
                    _habitsService.OnHabitsUpdated += OnServiceDataChanged;
                }

                _financesService = App.Current.Services?.GetService<IFinancesService>();
                if (_financesService != null)
                {
                    _financesService.OnSmartLedgerUpdated += OnServiceDataChanged;
                    _financesService.OnQuotesUpdated += OnServiceDataChanged;
                }

                _healthHubService = App.Current.Services?.GetService<IHealthHubService>();
                if (_healthHubService != null)
                {
                    _healthHubService.OnDailySummaryChanged += (s) => OnServiceDataChanged();
                }

                _tagdosService = App.Current.Services?.GetService<ITagdosService>();
                if (_tagdosService != null)
                {
                    _tagdosService.DataChanged += (s, ev) => OnServiceDataChanged();
                }
            }
            catch { }

            DesktopWidgetLcarsStyler.ApplyLcarsInterior(this, _model.Size, DesktopWidgetLcarsStyler.ActivePalette.Primary);
            RefreshData();
        }

        private void OnServiceDataChanged()
        {
            DispatcherQueue.TryEnqueue(RefreshData);
        }

        public void Detach()
        {
            if (_habitsService != null)
            {
                _habitsService.OnHabitsUpdated -= OnServiceDataChanged;
            }
            if (_financesService != null)
            {
                _financesService.OnSmartLedgerUpdated -= OnServiceDataChanged;
                _financesService.OnQuotesUpdated -= OnServiceDataChanged;
            }
        }

        public async void RefreshData()
        {
            try
            {
                var now = DateTime.Now;
                string greeting = now.Hour < 12 ? "Good Morning" : (now.Hour < 18 ? "Good Afternoon" : "Good Evening");
                GreetingText.Text = $"DayOne {greeting}";
                DateSubtitleText.Text = $"{now:dddd, MMM d} · Daily Highlights";

                LargeGreetingText.Text = $"DayOne {greeting}";
                LargeDateSubtitleText.Text = $"{now:dddd, MMMM d} · Full Day Intelligence";

                // 1. Weather
                try
                {
                    var settings = Daily_WinUI.Services.SettingsService.Load();
                    double lat = settings.LastLatitude ?? 44.4323;
                    double lon = settings.LastLongitude ?? 26.1063;
                    var client = new WeatherClient();
                    var weather = await client.GetCurrentWeatherAsync(lat, lon, settings.UnitSystem ?? "metric");
                    if (weather != null)
                    {
                        int temp = (int)Math.Round(weather.Temperature);
                        string weatherStr = $"{temp}°C · {weather.Description ?? "Partly Cloudy"}";
                        WeatherHeaderBadge.Text = weatherStr;
                        LargeWeatherHeaderBadge.Text = weatherStr;
                        _hostWindow.UpdateLcarsHeader("DAYONE", $"{temp}°C", DesktopWidgetLcarsStyler.ActivePalette.Secondary);
                    }
                }
                catch { }

                // 2. Hydration & Smokes
                try
                {
                    if (_habitsService == null)
                    {
                        _habitsService = App.Current.Services?.GetService<IHabitsService>();
                    }

                    if (_habitsService != null)
                    {
                        var water = await _habitsService.GetDailyProgressAsync("water", DateTime.Today);
                        var goal = await _habitsService.GetGoalAsync("water");
                        var target = goal?.TargetValue > 0 ? goal.TargetValue : 2500;
                        string waterStr = $"{(int)water:N0} / {(int)target:N0} ml";
                        HydrationMetricText.Text = waterStr;
                        LargeHydrationMetricText.Text = waterStr;

                        double waterPct = target > 0 ? Math.Min(100.0, (water / target) * 100.0) : 0;
                        LargeHydrationPercentText.Text = $"{(int)waterPct}% of daily goal";

                        var smokes = await _habitsService.GetLogsAsync("smokes", DateTime.Today);
                        int smokeCount = smokes?.Sum(l => (int)Math.Max(1, Math.Round(l.Value))) ?? 0;
                        var settingsService = App.Current.Services?.GetService<Daily.Services.ISettingsService>();
                        int maxSmokes = (settingsService?.Settings?.SmokesBaselineDaily > 0) ? settingsService.Settings.SmokesBaselineDaily : 40;
                        
                        string smokesStr = smokeCount == 0 ? "Smoke-Free 🌟" : $"{smokeCount} / {maxSmokes} smokes";
                        SmokesMetricText.Text = smokesStr;
                        LargeSmokesMetricText.Text = smokeCount == 0 ? "Smoke-Free Today 🌟" : $"{smokeCount} smokes logged";
                        LargeSmokesSubtitleText.Text = smokeCount == 0 ? "Clean air: All day" : $"Limit: {maxSmokes} smokes";
                    }
                }
                catch { }

                // 3. Money
                try
                {
                    decimal totalNet = 0;
#if !WIDGETS_HOST
                    var snapshot = FinancesWidgetControl.SharedSnapshot;
                    if (snapshot != null && snapshot.NetWorth > 0)
                    {
                        totalNet = snapshot.NetWorth;
                    }
#endif
                    if (totalNet <= 0)
                    {
                        if (_financesService == null)
                        {
                            _financesService = App.Current.Services?.GetService<IFinancesService>();
                        }
                        if (_financesService != null)
                        {
                            var ledger = await _financesService.GetSmartLedgerAsync();
                            if (ledger != null && !string.IsNullOrWhiteSpace(ledger.LedgerText))
                            {
                                var parsed = SmartLedgerParser.Parse(ledger.LedgerText);
                                totalNet = parsed.NetWorth;
                            }
                            else
                            {
                                var net = await _financesService.GetNetWorthAsync();
                                if (net > 0) totalNet = net;
                            }
                        }
                    }

                    decimal eurEst = totalNet > 0 ? totalNet / 4.97m : 0;
                    string moneyStr = totalNet > 0 ? $"{totalNet:N0} Lei" : "0 Lei";
                    MoneyMetricText.Text = moneyStr;
                    LargeMoneyMetricText.Text = moneyStr;
                    LargeMoneyEurText.Text = $"~{eurEst:N0} € balance";
                }
                catch { }

                // 4. Sleep & Vitals
                try
                {
                    if (_healthHubService == null)
                    {
                        _healthHubService = App.Current.Services?.GetService<IHealthHubService>();
                    }

                    if (_healthHubService != null)
                    {
                        var summary = await _healthHubService.GetDailySummaryAsync(DateTime.Today);
                        if (summary == null || ((summary.SleepScore == null || summary.SleepScore == 0) && (summary.SleepAsleepS == null || summary.SleepAsleepS == 0)))
                        {
                            var yesterday = await _healthHubService.GetDailySummaryAsync(DateTime.Today.AddDays(-1));
                            if (yesterday != null && ((yesterday.SleepScore > 0) || (yesterday.SleepAsleepS > 0)))
                            {
                                summary = yesterday;
                            }
                        }

                        int score = summary?.SleepScore ?? 85;
                        int durationMins = ((summary?.SleepAsleepS ?? 0) / 60);
                        if (durationMins <= 0) durationMins = 465;
                        string sleepStr = $"{score}/100 · {durationMins / 60}h {durationMins % 60}m";
                        SleepMetricText.Text = sleepStr;
                        LargeSleepMetricText.Text = sleepStr;

                        var ps = summary?.Summary?.Sleep?.PrimarySession;
                        if (ps != null && (ps.RemSeconds > 0 || ps.DeepSeconds > 0))
                        {
                            int rMins = (int)Math.Round(ps.RemSeconds / 60.0);
                            int dMins = (int)Math.Round(ps.DeepSeconds / 60.0);
                            string rStr = rMins >= 60 ? $"{rMins / 60}h {rMins % 60}m" : $"{rMins}m";
                            string dStr = dMins >= 60 ? $"{dMins / 60}h {dMins % 60}m" : $"{dMins}m";
                            LargeSleepStageText.Text = $"REM {rStr} · Deep {dStr}";
                        }

                        int stress = summary?.StressAvg ?? 22;
                        int pulse = (int)Math.Round(summary?.Rhr ?? 62);
                        string stressLabel = stress < 30 ? "Low" : (stress < 60 ? "Balanced" : "High");
                        LargeVitalsText.Text = $"{stressLabel} ({stress}) · {pulse} bpm";

                        int readinessScore = summary?.Summary?.Readiness?.Score ?? 0;
                        if (readinessScore <= 0 && summary != null)
                        {
                            double? hrv = (summary.HrvSdnn ?? 0) > 0 ? summary.HrvSdnn : summary.HrvRmssd;
                            int? para = summary.Summary?.Stress?.ParasympatheticPercentV2
                                ?? (summary.StressAvg.HasValue ? Math.Clamp(100 - summary.StressAvg.Value, 10, 90) : null);
                            var fallbackR = ReadinessEngine.Compute(
                                hrvMs: (hrv ?? 0) > 0 ? hrv : null,
                                baselineHrvMs: summary.Summary?.Stress?.BiometricDrivers?.BaselineHrvMs,
                                restingBpm: (summary.Rhr ?? 0) > 0 ? summary.Rhr : null,
                                parasympatheticPercent: para,
                                primarySession: ps?.ToDomainSleepSession(),
                                spo2: (summary.Spo2 ?? 0) > 0 ? summary.Spo2 : null);
                            if (fallbackR.HasData) readinessScore = fallbackR.Score;
                        }

                        if (readinessScore > 0)
                        {
                            var col = readinessScore >= 85
                                ? Windows.UI.Color.FromArgb(255, 52, 199, 89)
                                : (readinessScore >= 70
                                    ? Windows.UI.Color.FromArgb(255, 0, 199, 190)
                                    : (readinessScore >= 55
                                        ? Windows.UI.Color.FromArgb(255, 255, 149, 0)
                                        : Windows.UI.Color.FromArgb(255, 255, 69, 58)));
                            var fgBrush = new Microsoft.UI.Xaml.Media.SolidColorBrush(col);
                            var bgBrush = new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(36, col.R, col.G, col.B));
                            MediumReadinessText.Text = $"⚡ {readinessScore}";
                            MediumReadinessText.Foreground = fgBrush;
                            MediumReadinessPill.Background = bgBrush;
                            MediumReadinessPill.Visibility = Visibility.Visible;

                            LargeReadinessText.Text = $"⚡ {readinessScore} Ready";
                            LargeReadinessText.Foreground = fgBrush;
                            LargeReadinessPill.Background = bgBrush;
                            LargeReadinessPill.Visibility = Visibility.Visible;
                            _hostWindow.UpdateLcarsHeader("DAYONE", $"R {readinessScore}", col);
                        }
                        else
                        {
                            MediumReadinessPill.Visibility = Visibility.Collapsed;
                            LargeReadinessPill.Visibility = Visibility.Collapsed;
                        }
                    }
                }
                catch { }

                // 5. Large Extra: TagDoS & Cosmos
                if (_model.Size == DesktopWidgetSize.Large)
                {
                    try
                    {
                        if (_tagdosService == null)
                        {
                            _tagdosService = App.Current.Services?.GetService<ITagdosService>();
                        }
                        if (_tagdosService != null)
                        {
                            var streams = await _tagdosService.GetStreamsAsync() ?? new System.Collections.Generic.List<Daily.Models.TagDoStream>();
                            var activePills = streams.SelectMany(s => s.AllPills.Where(p => !p.IsCompleted)).ToList();
                            LargeTagdosTasksText.Text = $"{activePills.Count} tasks open";
                        }
                    }
                    catch { }

                    try
                    {
                        double lat = 44.4323;
                        double lon = 26.1063;
                        int bortle = 5;
                        try
                        {
                            var settings = Daily_WinUI.Services.SettingsService.Load();
                            if (settings.LastLatitude.HasValue && settings.LastLatitude.Value != 0)
                            {
                                lat = settings.LastLatitude.Value;
                                lon = settings.LastLongitude ?? 26.1063;
                            }
                        }
                        catch { }

                        var astro = AstronomyService.Shared;
                        var moonPhase = astro.GetMoonPhase(now, lat, lon);
                        string glyph = GetMoonGlyph(moonPhase.IlluminatedFraction);
                        string phaseDesc = !string.IsNullOrWhiteSpace(moonPhase.Description) ? moonPhase.Description : "Moon";
                        LargeMoonIcon.Text = glyph;

                        CosmosLiveBundle? bundle = null;
                        try
                        {
                            bundle = await CosmosLiveService.Shared.FetchLiveBundleAsync(lat, lon);
                        }
                        catch { }

                        var w = bundle?.WeatherOverlay;
                        var conditions = astro.EvaluateStargazingConditions(
                            lat, lon, now,
                            cloudCoverTotal: w?.CloudTotalPercent,
                            cloudCoverLow: w?.CloudLowPercent,
                            cloudCoverMid: w?.CloudMidPercent,
                            cloudCoverHigh: w?.CloudHighPercent,
                            bortleClass: bortle,
                            seeingArcseconds: w?.SeeingArcseconds,
                            transparencyLabel: w?.TransparencyLabel,
                            temperatureCelsius: w?.TemperatureCelsius,
                            dewPointCelsius: w?.DewPointCelsius);
                        int skyScore = conditions.Score;

                        LargeCosmosText.Text = $"{phaseDesc} · {skyScore} Sky";
                    }
                    catch { }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[DesktopCombinedWidget] Error refreshing: {ex.Message}");
            }
        }

        private static string GetMoonGlyph(double fraction)
        {
            if (fraction < 0.05) return "🌑";
            if (fraction < 0.25) return "🌒";
            if (fraction < 0.45) return "🌓";
            if (fraction < 0.75) return "🌔";
            if (fraction < 0.95) return "🌕";
            return "🌖";
        }
    }
}
