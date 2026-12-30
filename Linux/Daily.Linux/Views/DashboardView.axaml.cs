using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Daily.Linux.Controls;
using Daily.Linux.Services;
using Daily.Models;
using Daily.Models.Health;
using Daily.Services;
using Daily.Services.Finances;
using Daily_WinUI.Services.Cosmos;
using Microsoft.Extensions.DependencyInjection;

namespace Daily.Linux.Views;

public partial class DashboardView : UserControl
{
    private readonly LinuxAuthService _auth;
    private readonly LinuxUserAvatarService _avatar;
    private readonly IHabitsService _habits;
    private readonly LinuxWeatherService _weather;
    private readonly LinuxHealthService _health;
    private readonly IFinancesService _finances;
    private readonly ITagdosService _tagdos;
    private readonly IRssFeedService _rss;
    private readonly IPoesisService _poesis;
    private readonly LinuxPrismService _prism;
    private readonly LinuxSystemControlService _sysControl;
    private readonly LinuxOrbitConstellationService _orbit;
    private readonly LinuxPositronService _positron;
    private readonly IAstronomyService _astro = AstronomyService.Shared;
    private readonly CosmosCatalogRepository _catalog = CosmosCatalogRepository.Shared;

    public event Action<string>? NavigateRequested;
    public event Action? SyncRequested;
    public event Action? VeilToggleRequested;
    public event Action? SettingsRequested;
    public event Action? OpenBriefingRequested;

    public DashboardView()
    {
        InitializeComponent();

        _auth = App.Services.GetRequiredService<LinuxAuthService>();
        _avatar = App.Services.GetRequiredService<LinuxUserAvatarService>();
        _habits = App.Services.GetRequiredService<IHabitsService>();
        _weather = App.Services.GetRequiredService<LinuxWeatherService>();
        _health = App.Services.GetRequiredService<LinuxHealthService>();
        _finances = App.Services.GetRequiredService<IFinancesService>();
        _tagdos = App.Services.GetRequiredService<ITagdosService>();
        _rss = App.Services.GetRequiredService<IRssFeedService>();
        _poesis = App.Services.GetRequiredService<IPoesisService>();
        _prism = App.Services.GetRequiredService<LinuxPrismService>();
        _sysControl = App.Services.GetRequiredService<LinuxSystemControlService>();
        _orbit = App.Services.GetRequiredService<LinuxOrbitConstellationService>();
        _positron = App.Services.GetRequiredService<LinuxPositronService>();

        MountVectorIcons();

        _habits.OnHabitsUpdated += () => Dispatcher.UIThread.Post(() => _ = RefreshHabitsCardAsync());
        _tagdos.DataChanged += (_, _) => Dispatcher.UIThread.Post(() => _ = RefreshTagdosCardAsync());
        _rss.OnItemsUpdated += () => Dispatcher.UIThread.Post(RefreshNewsCard);
        _orbit.StateChanged += () => Dispatcher.UIThread.Post(() => _ = RefreshSystemCardAsync());
        _positron.StateChanged += () => Dispatcher.UIThread.Post(RefreshPositronCard);
        _avatar.AvatarChanged += bmp => Dispatcher.UIThread.Post(() => ApplyHeroAvatar(bmp));
        ApplyHeroAvatar(_avatar.CurrentAvatar);
        ApplyDashboardVisibility();
    }

    private void MountVectorIcons()
    {
        HeroSyncBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Sync, 16, Brushes.White);
        HeroVeilBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Veil, 16, Brushes.White);
        HeroSettingsBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Settings, 16, Brushes.White);
        QuickPlayBtn.Content = VectorIcons.CreateFillIcon(VectorIcons.Play, 12, new SolidColorBrush(Color.Parse("#00E5FF")));

        WeatherIconHost.Child = VectorIcons.CreateStrokeIcon(VectorIcons.Weather, 14, new SolidColorBrush(Color.Parse("#00E5FF")));
        WeatherChevronHost.Child = VectorIcons.CreateStrokeIcon(VectorIcons.ChevronRight, 11, new SolidColorBrush(Color.Parse("#88FFFFFF")));

        HabitsIconHost.Child = VectorIcons.CreateFillIcon(VectorIcons.Drop, 13, new SolidColorBrush(Color.Parse("#00E5FF")));
        HabitsChevronHost.Child = VectorIcons.CreateStrokeIcon(VectorIcons.ChevronRight, 11, new SolidColorBrush(Color.Parse("#00E5FF")));
        WaterRingIconHost.Child = VectorIcons.CreateFillIcon(VectorIcons.Drop, 12, new SolidColorBrush(Color.Parse("#00E5FF")));
        SmokesRingIconHost.Child = VectorIcons.CreateFillIcon(VectorIcons.Flame, 12, new SolidColorBrush(Color.Parse("#00FFB2")));

        HealthIconHost.Child = VectorIcons.CreateFillIcon(VectorIcons.Heart, 13, new SolidColorBrush(Color.Parse("#FF2D55")));
        MoneyIconHost.Child = VectorIcons.CreateStrokeIcon(VectorIcons.Finances, 13, new SolidColorBrush(Color.Parse("#00E676")));
        TagdosIconHost.Child = VectorIcons.CreateStrokeIcon(VectorIcons.Tagdos, 13, new SolidColorBrush(Color.Parse("#AF52DE")));
        CosmosIconHost.Child = VectorIcons.CreateFillIcon(VectorIcons.Moon, 13, new SolidColorBrush(Color.Parse("#FDE047")));
        NewsIconHost.Child = VectorIcons.CreateStrokeIcon(VectorIcons.News, 13, new SolidColorBrush(Color.Parse("#4A9EFF")));
        PoesisIconHost.Child = VectorIcons.CreateStrokeIcon(VectorIcons.Poesis, 13, new SolidColorBrush(Color.Parse("#C084FC")));
        PrismIconHost.Child = VectorIcons.CreateStrokeIcon(VectorIcons.Prism, 13, new SolidColorBrush(Color.Parse("#38BDF8")));
        StressIconHost.Child = VectorIcons.CreateStrokeIcon(VectorIcons.Health, 13, new SolidColorBrush(Color.Parse("#A78BFA")));
        PositronIconHost.Child = VectorIcons.CreateStrokeIcon(VectorIcons.Positron, 13, new SolidColorBrush(Color.Parse("#38BDF8")));
        OrbitIconHost.Child = VectorIcons.CreateStrokeIcon(VectorIcons.Orbit, 13, new SolidColorBrush(Color.Parse("#00E5FF")));
        BriefingSparkleHost.Child = VectorIcons.CreateFillIcon(VectorIcons.Sparkles, 13, new SolidColorBrush(Color.Parse("#00E5FF")));
    }

    private void ApplyHeroAvatar(Avalonia.Media.Imaging.Bitmap? bmp)
    {
        if (bmp != null)
        {
            HeroAvatarImage.Source = bmp;
            HeroAvatarImage.IsVisible = true;
            HeroAvatarInitial.IsVisible = false;
        }
        else
        {
            HeroAvatarImage.IsVisible = false;
            HeroAvatarInitial.IsVisible = true;
        }
    }

    public void ApplyDashboardVisibility()
    {
        var s = LinuxSettingsService.Load();
        SmartBriefingStripBtn.IsVisible = s.SmartBriefingEnabled;
        BriefingStripTitle.Text = $"{LinuxSmartBriefingService.CurrentSlot().ToString().ToUpperInvariant()} BRIEFING";
        WeatherCardBtn.IsVisible = s.ShowDashboardWeather;
        HabitsCard.IsVisible = s.ShowDashboardHabits;
        HealthCardBtn.IsVisible = s.ShowDashboardHealth;
        MoneyCardBtn.IsVisible = s.ShowDashboardFinances;
        PairRowHealthMoney.IsVisible = s.ShowDashboardHealth || s.ShowDashboardFinances;
        TagdosCardBtn.IsVisible = s.ShowDashboardTagdos;
        CosmosCardBtn.IsVisible = s.ShowDashboardCosmos;
        NewsCardBtn.IsVisible = s.ShowDashboardNews;
        PairRowCosmosNews.IsVisible = s.ShowDashboardCosmos || s.ShowDashboardNews;
        PoesisCardBtn.IsVisible = s.ShowDashboardPoesis;
        StressCardBtn.IsVisible = s.ShowDashboardStress;
        PositronCardBtn.IsVisible = s.ShowDashboardPositron;
        PairRowStressPositron.IsVisible = s.ShowDashboardStress || s.ShowDashboardPositron;
        UpdateLcarsDecorations(LcarsHeroPanel.IsVisible, s);
    }

    private void UpdateLcarsDecorations(bool isLcars, LinuxAppSettings s)
    {
        LcarsCommandDeckStrip.IsVisible = isLcars && s.LcarsCommandDeckEnabled;
        bool showCodes = isLcars && s.LcarsPanelCodesEnabled;
        foreach (var tb in new[]
                 {
                     WeatherCodeText, HabitsCodeText, HealthCodeText, MoneyCodeText,
                     TagdosCodeText, CosmosCodeText, NewsCodeText, PoesisCodeText,
                     PrismCodeText, StressCodeText, PositronCodeText, OrbitCodeText
                 })
        {
            tb.IsVisible = showCodes;
        }
    }

    public void UpdateGreeting()
    {
        var dateUpper = DateTime.Now.ToString("ddd, MMM d").ToUpperInvariant();
        var first = _auth.CurrentUserFirstName;
        var name = string.IsNullOrWhiteSpace(first) ? "Friend" : first;

        HeroDatePillText.Text = dateUpper;
        HeroGreetingText.Text = $"Hi, {name}!";
        HeroAvatarInitial.Text = name[..1].ToUpperInvariant();
        ApplyHeroAvatar(_avatar.CurrentAvatar);
        HeroStatusDot.Background = new SolidColorBrush(Color.Parse(_auth.IsAuthenticated ? "#00E676" : "#64748B"));

        LcarsHeroDateText.Text = dateUpper;
        LcarsHeroGreetingText.Text = $"HI, {name.ToUpperInvariant()}";
        LcarsHeroStardateText.Text = $"STARDATE {LcarsStardate.NowString()} · LCARS";
    }

    public void ApplySkin(AppUiSkin skin)
    {
        var isLcars = skin.IsLcars();
        GlassHeroBanner.IsVisible = !isLcars;
        LcarsHeroPanel.IsVisible = isLcars;
        UpdateLcarsDecorations(isLcars, LinuxSettingsService.Load());

        if (isLcars)
        {
            var p = LcarsPalette.ForSkin(skin);
            LcarsHeroElbow.Background = new SolidColorBrush(p.Primary);
            LcarsHeroTopRule.Background = new SolidColorBrush(p.Accent);
            LcarsHeroLeftBar.Background = new SolidColorBrush(p.Highlight);
            LcarsHeroDateText.Foreground = new SolidColorBrush(p.Primary);
            LcarsHeroGreetingText.Foreground = new SolidColorBrush(p.TextPrimary);
            LcarsHeroStardateText.Text = $"STARDATE {LcarsStardate.NowString()} · {skin.ShortLabel()}";
        }

        var cards = new[] { WeatherCard, HabitsCard, HealthCard, MoneyCard, TagdosCard, CosmosCard, NewsCard, PoesisCard, PrismCard, StressCard, PositronCard, SystemOrbitCard };
        foreach (var c in cards)
            LiquidGlassCardStyle.ApplyTo(c, skin, 20, keepPadding: true);

        UpdateGreeting();
    }

    public void ApplyLoreenVeil()
    {
        _ = RefreshTagdosCardAsync();
        _ = RefreshPoesisCardAsync();
    }

    public async Task RefreshAllCardsAsync(bool forceNetwork = false)
    {
        UpdateGreeting();
        await Task.WhenAll(
            RefreshHabitsCardAsync(),
            RefreshWeatherCardAsync(forceNetwork),
            RefreshHealthCardAsync(forceNetwork),
            RefreshFinancesCardAsync(),
            RefreshTagdosCardAsync(),
            RefreshCosmosCardAsync(),
            RefreshPoesisCardAsync(),
            RefreshPrismCardAsync(),
            RefreshSystemCardAsync());
        RefreshNewsCard();
        RefreshPositronCard();
    }

    public async Task RefreshHabitsCardAsync()
    {
        try
        {
            var today = DateTime.Today;
            var waterGoal = await _habits.GetGoalAsync("water");
            var waterLogs = await _habits.GetLogsAsync("water", today);
            var smokeGoal = await _habits.GetGoalAsync("smokes");
            var smokeLogs = await _habits.GetLogsAsync("smokes", today);

            var targetMl = waterGoal.TargetValue > 0
                ? (waterGoal.Unit?.Equals("L", StringComparison.OrdinalIgnoreCase) == true ? waterGoal.TargetValue * 1000 : waterGoal.TargetValue)
                : LinuxSettingsService.Load().HabitsWaterTargetLiters * 1000;
            // Sum per-log converting only logs explicitly saved in "L" (fixes 1000x multiplication bug)
            var waterMl = waterLogs.Sum(l =>
                string.Equals(l.Unit, "L", StringComparison.OrdinalIgnoreCase) ? l.Value * 1000.0 : l.Value);

            var waterPct = Math.Clamp(waterMl / Math.Max(targetMl, 1), 0, 1);
            var waterMet = waterMl >= targetMl;
            WaterValueText.Text = $"{waterMl:0}";
            WaterGoalText.Text = $"/ {targetMl:0} ml";
            WaterRing.Progress = waterPct;
            WaterRing.StartColor = Color.Parse(waterMet ? "#00FFB2" : "#00E5FF");
            WaterRing.EndColor = Color.Parse(waterMet ? "#00E5FF" : "#0077B6");
            WaterRingIconHost.Child = VectorIcons.CreateFillIcon(
                waterMet ? VectorIcons.Check : VectorIcons.Drop, 12,
                new SolidColorBrush(Color.Parse(waterMet ? "#00FFB2" : "#00E5FF")));

            var baseline = smokeGoal.TargetValue > 0
                ? smokeGoal.TargetValue
                : Math.Max(1.0, LinuxSettingsService.Load().HabitsSmokesBaseline);
            var smokes = smokeLogs.Sum(l => Math.Max(1.0, l.Value));
            var smokePct = Math.Clamp(smokes / baseline, 0, 1);
            var over = smokes > baseline;
            var warn = !over && smokes >= baseline * 0.8;
            var sStart = over ? "#FF3B30" : (warn ? "#FFB800" : "#00FFB2");
            var sEnd = over ? "#FF9500" : (warn ? "#FF9500" : "#00E5FF");

            SmokesValueText.Text = $"{smokes}";
            SmokesValueText.Foreground = new SolidColorBrush(Color.Parse(sStart));
            SmokesGoalText.Text = $"/ {baseline:0} max";
            SmokesRing.Progress = smokePct;
            SmokesRing.StartColor = Color.Parse(sStart);
            SmokesRing.EndColor = Color.Parse(sEnd);
            SmokesRingIconHost.Child = VectorIcons.CreateFillIcon(
                VectorIcons.Flame, 12, new SolidColorBrush(Color.Parse(sStart)));
        }
        catch { }
    }

    private async Task RefreshWeatherCardAsync(bool force)
    {
        try
        {
            var snap = await _weather.GetWeatherForSavedOrDetectedAsync(force);
            if (snap == null) return;
            WeatherLocText.Text = snap.CityName;
            WeatherTempText.Text = $"{snap.Temperature:0}";
            WeatherDescText.Text = snap.Description;
            if (snap.Daily.Count > 0)
            {
                var d0 = snap.Daily[0];
                WeatherHiLoText.Text = $"H: {d0.TempMax:0}°  L: {d0.TempMin:0}° · Feels {snap.FeelsLike:0}°";
            }
            else
            {
                WeatherHiLoText.Text = $"Feels {snap.FeelsLike:0}{snap.TempUnitSymbol} | Clouds {snap.Clouds}%";
            }
            WeatherHumidityText.Text = $"Humidity {snap.Humidity}%";
            WeatherWindText.Text = $"{snap.WindSpeed:0.0} {snap.WindUnitLabel}";
        }
        catch { }
    }

    private async Task RefreshHealthCardAsync(bool force)
    {
        try
        {
            var sum = await _health.GetDailySummaryAsync(DateTime.Today, forceRefresh: force);
            if (sum == null) return;
            var steps = (int)Math.Round((double)(sum.Steps ?? 0));
            StepsValueText.Text = steps > 0 ? $"{steps:N0}" : "--";
            var pct = Math.Clamp(steps / 10000.0, 0, 1);
            var trackW = StepsProgressTrack.Bounds.Width > 20 ? StepsProgressTrack.Bounds.Width : 150.0;
            StepsProgressFill.Width = Math.Max(4, pct * trackW);

            if (sum.SleepAsleepS.HasValue && sum.SleepAsleepS.Value > 0)
            {
                var ts = TimeSpan.FromSeconds(sum.SleepAsleepS.Value);
                SleepValueText.Text = $"{(int)ts.TotalHours}h {ts.Minutes}m";
            }
            if (sum.ActiveKcal.HasValue && sum.ActiveKcal.Value > 0)
                KcalValueText.Text = $"{sum.ActiveKcal.Value:0} kcal";

            var readinessScore = sum.Summary?.Readiness?.Score;
            if (readinessScore.HasValue)
            {
                var score = (int)Math.Round((double)readinessScore.Value);
                ReadinessText.Text = $"{score}";
                var col = score >= 80 ? "#00E676" : (score >= 60 ? "#FFD166" : "#FF6B6B");
                ReadinessText.Foreground = new SolidColorBrush(Color.Parse(col));
                ReadinessPill.Background = new SolidColorBrush(Color.Parse(col)) { Opacity = 0.16 };
            }
            else if (sum.SleepScore.HasValue)
            {
                var score = (int)Math.Round((double)sum.SleepScore.Value);
                ReadinessText.Text = $"S {score}";
                var col = score >= 80 ? "#00E676" : (score >= 60 ? "#FFD166" : "#FF6B6B");
                ReadinessText.Foreground = new SolidColorBrush(Color.Parse(col));
                ReadinessPill.Background = new SolidColorBrush(Color.Parse(col)) { Opacity = 0.16 };
            }

            if (sum.StressAvg.HasValue)
            {
                var st = sum.StressAvg.Value;
                var band = st <= 35 ? "Calm" : (st <= 65 ? "Balanced" : "Elevated");
                var sCol = st <= 35 ? "#34D399" : (st <= 65 ? "#FBBF24" : "#FF453A");
                StressValueText.Text = $"{st} / 100";
                StressBandText.Text = band;
                StressBandText.Foreground = new SolidColorBrush(Color.Parse(sCol));
                StressBandPill.Background = new SolidColorBrush(Color.Parse(sCol)) { Opacity = 0.18 };
            }
            var hrvStr = sum.HrvSdnn.HasValue ? $"{sum.HrvSdnn:0} ms" : "-- ms";
            var rhrStr = sum.Rhr.HasValue ? $"{sum.Rhr:0} bpm" : "-- bpm";
            StressSubText.Text = $"HRV {hrvStr} · RHR {rhrStr}";
        }
        catch { }
    }

    private void RefreshPositronCard()
    {
        try
        {
            var conn = _positron.ConnectionLabel;
            var active = _positron.Missions.Count(m => m.IsActive);
            var awaiting = _positron.Missions.Count(m => m.IsWaitingApproval);
            var cHex = _positron.LanConnected ? "#34D399" : (conn == "Cloud" ? "#38BDF8" : "#94A3B8");
            PositronConnText.Text = conn.Contains("LAN") ? "LAN" : conn;
            PositronConnText.Foreground = new SolidColorBrush(Color.Parse(cHex));
            PositronConnPill.Background = new SolidColorBrush(Color.Parse(cHex)) { Opacity = 0.18 };
            PositronValueText.Text = awaiting > 0 ? $"{awaiting} approval!" : $"{active} active";

            int? minQuota = null;
            if (_positron.Quotas != null)
            {
                var vals = new[] { _positron.Quotas.GeminiFiveHourPct, _positron.Quotas.GeminiWeeklyPct, _positron.Quotas.ThirdPartyFiveHourPct, _positron.Quotas.ThirdPartyWeeklyPct }
                    .Where(v => v.HasValue).Select(v => v!.Value).ToList();
                if (vals.Count > 0) minQuota = vals.Min();
            }
            PositronSubText.Text = minQuota.HasValue
                ? $"{_positron.Missions.Count} missions · min quota {minQuota}% left"
                : $"OAP/1 · {_positron.Missions.Count} missions";
        }
        catch { }
    }

    private async Task RefreshFinancesCardAsync()
    {
        try
        {
            var latest = await _finances.GetSmartLedgerAsync(false);
            if (latest == null || string.IsNullOrWhiteSpace(latest.LedgerText)) return;
            var parsed = SmartLedgerParser.Parse(latest.LedgerText);
            NetWorthValueText.Text = $"{parsed.NetWorth:N0} RON";
            NetWorthEurText.Text = $"{parsed.NetWorthEUR:N0} EUR";
            MoneyFooterText.Text = $"In {parsed.IncomingTotal:N0} | Out {parsed.OutgoingTotal:N0}";
        }
        catch { }
    }

    private async Task RefreshTagdosCardAsync()
    {
        try
        {
            var streams = await _tagdos.GetStreamsAsync();
            var s1 = streams.FirstOrDefault();
            if (s1 == null) return;
            var activePills = s1.Clusters.SelectMany(c => c.Pills).Where(p => !p.IsCompleted).ToList();
            TagdosCountBadge.Text = $"{activePills.Count} tags";

            var s = LinuxSettingsService.Load();
            var veiled = s.IsLoreenVeilActive && s.LoreenVeilApplyToTagdos;
            var veilFont = Application.Current?.Resources["LoreenFont"] as FontFamily;

            var focus = activePills.FirstOrDefault();
            if (focus != null)
            {
                TagdosFocusText.Text = focus.Text;
                TagdosFocusText.FontFamily = (veiled && veilFont != null) ? veilFont : FontFamily.Default;
                var hex = focus.Type switch
                {
                    TagDoPillType.Financial => "#00E676",
                    TagDoPillType.Urgent => "#FF2D55",
                    TagDoPillType.TemporalOrMetric => "#FF9500",
                    _ => "#00E5FF"
                };
                TagdosFocusText.Foreground = new SolidColorBrush(Color.Parse(hex));
                TagdosFocusPill.BorderBrush = new SolidColorBrush(Color.Parse(hex)) { Opacity = 0.45 };
                TagdosFocusPill.Background = new SolidColorBrush(Color.Parse(hex)) { Opacity = 0.14 };

                var next = activePills.Skip(1).FirstOrDefault();
                TagdosNextText.Text = next != null ? $"Then: {next.Text}" : "Focus stream active";
                TagdosNextText.FontFamily = (veiled && veilFont != null) ? veilFont : FontFamily.Default;
            }
            else
            {
                TagdosFocusText.Text = "All Done!";
                TagdosNextText.Text = "Zero pending tags in primary stream.";
            }
        }
        catch { }
    }

    private async Task RefreshCosmosCardAsync()
    {
        try
        {
            var settings = LinuxSettingsService.Load();
            var lat = settings.LastLatitude ?? 44.4323;
            var lon = settings.LastLongitude ?? 26.1063;
            var moon = _astro.GetMoonPhase(DateTime.UtcNow, lat, lon);
            var bortle = _catalog.IsLoaded ? _catalog.GetBortleClass(lat, lon) : 5;
            CosmosMoonText.Text = $"{moon.Description}";
            CosmosSubText.Text = $"{moon.IlluminationPercent}% lit · Bortle {bortle} · 15.5k stars";
        }
        catch { }
    }

    private void RefreshNewsCard()
    {
        var item = _rss.Items.FirstOrDefault();
        if (item == null) return;
        NewsHeadlineText.Text = item.Title ?? "Latest News";
        NewsSubText.Text = $"{item.PublicationName ?? _rss.CurrentFeed?.Name ?? "RSS"}";
    }

    private async Task RefreshPoesisCardAsync()
    {
        try
        {
            var entries = await _poesis.GetActiveEntriesAsync();
            var latest = entries.FirstOrDefault();
            if (latest == null) return;
            var s = LinuxSettingsService.Load();
            var veiled = (s.IsLoreenVeilActive && s.LoreenVeilApplyToPoesis) || latest.IsVeiled;
            var veilFont = Application.Current?.Resources["LoreenFont"] as FontFamily;
            PoesisTitleText.Text = latest.DisplayTitle;
            PoesisTitleText.FontFamily = (veiled && veilFont != null) ? veilFont : FontFamily.Default;
            PoesisSubText.Text = $"{entries.Count} entries · STARDATE {latest.Stardate}";
        }
        catch { }
    }

    private async Task RefreshPrismCardAsync()
    {
        try
        {
            var clips = await _prism.GetClipsAsync();
            PrismValueText.Text = $"{clips.Count} saved clip{(clips.Count == 1 ? "" : "s")}";
            PrismSubText.Text = "WebKitGTK · Ollama Co-Pilot";
        }
        catch { }
    }

    private async Task RefreshSystemCardAsync()
    {
        try
        {
            var bat = await _sysControl.GetBatteryStatusAsync();
            var audio = await _sysControl.GetAudioStateAsync();
            var players = await _sysControl.GetActivePlayersAsync();
            var online = _orbit.FleetDevices.Count(d => d.IsOnline);

            SystemBatteryText.Text = $"{bat.Summary} | Orbit: {online} online";
            var p = players.FirstOrDefault();
            SystemMediaText.Text = p != null && !string.IsNullOrWhiteSpace(p.Title)
                ? $"{p.Identity}: {p.Title} | Audio {(audio.IsMuted ? "Muted" : audio.VolumePct + "%")}"
                : $"PipeWire: {(audio.IsMuted ? "Muted" : audio.VolumePct + "%")} | MPRIS2 standby";
        }
        catch { }
    }

    private async Task LogHabitAsync(string type, double value, string unit, string metadataJson)
    {
        await _habits.AddLogAsync(type, value, unit, DateTime.UtcNow, metadataJson);
        LinuxLcarsSoundEngine.Play(type == "smokes" ? LcarsSoundEffect.Alert : LcarsSoundEffect.Confirm);
        await RefreshHabitsCardAsync();
    }

    private void OnSyncClick(object? sender, RoutedEventArgs e) => SyncRequested?.Invoke();
    private void OnVeilClick(object? sender, RoutedEventArgs e) => VeilToggleRequested?.Invoke();
    private void OnSettingsClick(object? sender, RoutedEventArgs e) => SettingsRequested?.Invoke();
    private void OnOpenBriefingClick(object? sender, RoutedEventArgs e) => OpenBriefingRequested?.Invoke();

    private void OnOpenWeatherClick(object? sender, RoutedEventArgs e) => NavigateRequested?.Invoke("weather");
    private void OnOpenHabitsClick(object? sender, RoutedEventArgs e) => NavigateRequested?.Invoke("habits");
    private void OnOpenHealthClick(object? sender, RoutedEventArgs e) => NavigateRequested?.Invoke("health");
    private void OnOpenFinancesClick(object? sender, RoutedEventArgs e) => NavigateRequested?.Invoke("finances");
    private void OnOpenTagdosClick(object? sender, RoutedEventArgs e) => NavigateRequested?.Invoke("tagdos");
    private void OnOpenCosmosClick(object? sender, RoutedEventArgs e) => NavigateRequested?.Invoke("cosmos");
    private void OnOpenNewsClick(object? sender, RoutedEventArgs e) => NavigateRequested?.Invoke("news");
    private void OnOpenPoesisClick(object? sender, RoutedEventArgs e) => NavigateRequested?.Invoke("poesis");
    private void OnOpenPrismClick(object? sender, RoutedEventArgs e) => NavigateRequested?.Invoke("prism");
    private void OnOpenOrbitClick(object? sender, RoutedEventArgs e) => NavigateRequested?.Invoke("orbit");
    private void OnOpenPositronClick(object? sender, RoutedEventArgs e) => NavigateRequested?.Invoke("positron");

    private async void OnCoffee100Click(object? sender, RoutedEventArgs e) => await LogHabitAsync("water", 100, "ml", "{\"drink\":\"Coffee\"}");
    private async void OnWater150Click(object? sender, RoutedEventArgs e) => await LogHabitAsync("water", 150, "ml", "{\"drink\":\"Small Water\"}");
    private async void OnWater300Click(object? sender, RoutedEventArgs e) => await LogHabitAsync("water", 300, "ml", "{\"drink\":\"Large Water\"}");
    private async void OnSmokeCigClick(object? sender, RoutedEventArgs e) => await LogHabitAsync("smokes", 1, "unit", "{\"type\":\"Cigarette\"}");
    private async void OnSmokeHeatClick(object? sender, RoutedEventArgs e) => await LogHabitAsync("smokes", 1, "unit", "{\"type\":\"Heated Tobacco\"}");

    private async void OnQuickPlayPauseClick(object? sender, RoutedEventArgs e)
    {
        await _sysControl.SendMediaCommandAsync("playpause");
        await RefreshSystemCardAsync();
    }
}
