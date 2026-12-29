using System.Text;
using System.Text.Json;
using Daily.Services;
using Daily.Services.Finances;

namespace Daily.Linux.Services;

public enum BriefingSlot { Morning, Midday, Evening, Night }

public sealed record BriefingCardItem(
    string Id,
    string Category,
    string Title,
    string AccentHex,
    string MetricPill,
    string Text);

public sealed class SmartBriefingRecord
{
    public string DateKey { get; set; } = DateTime.Today.ToString("yyyy-MM-dd");
    public BriefingSlot Slot { get; set; } = BriefingSlot.Morning;
    public string Greeting { get; set; } = "Good morning";
    public string EngineBadge { get; set; } = "On-Device Engine";
    public DateTime GeneratedAtUtc { get; set; } = DateTime.UtcNow;
    public List<BriefingCardItem> Cards { get; set; } = [];

    public string ToPlainMarkdown()
    {
        var sb = new StringBuilder();
        sb.AppendLine($"# {Greeting}");
        sb.AppendLine($"_{DateKey} · {Slot} · {EngineBadge}_");
        sb.AppendLine();
        foreach (var c in Cards)
        {
            sb.AppendLine($"## {c.Title} ({c.MetricPill})");
            sb.AppendLine(c.Text);
            sb.AppendLine();
        }
        return sb.ToString().Trim();
    }
}

/// <summary>
/// Phase 5 Smart Periodic Briefing Engine (4 diurnal slots: Morning, Midday, Evening, Night).
/// Uses local cached data with zero extra Supabase egress, enriched optionally via local
/// Ollama (127.0.0.1:11434) or Gemini 2.5 Flash under a strict timeout, with instant
/// deterministic on-device synthesis as the guaranteed fallback.
/// </summary>
public sealed class LinuxSmartBriefingService
{
    private readonly LinuxAuthService _auth;
    private readonly LinuxWeatherService _weather;
    private readonly IHabitsService _habits;
    private readonly LinuxHealthService _health;
    private readonly LinuxCalendarService _calendar;
    private readonly ITagdosService _tagdos;
    private readonly IFinancesService _finances;
    private readonly IRssFeedService _rss;
    private readonly LinuxLocalAiService _localAi;
    private readonly LinuxDBusService _dbus;

    public LinuxSmartBriefingService(
        LinuxAuthService auth,
        LinuxWeatherService weather,
        IHabitsService habits,
        LinuxHealthService health,
        LinuxCalendarService calendar,
        ITagdosService tagdos,
        IFinancesService finances,
        IRssFeedService rss,
        LinuxLocalAiService localAi,
        LinuxDBusService dbus)
    {
        _auth = auth;
        _weather = weather;
        _habits = habits;
        _health = health;
        _calendar = calendar;
        _tagdos = tagdos;
        _finances = finances;
        _rss = rss;
        _localAi = localAi;
        _dbus = dbus;
    }

    public static BriefingSlot CurrentSlot(DateTime? nowLocal = null)
    {
        int h = (nowLocal ?? DateTime.Now).Hour;
        if (h is >= 5 and < 12) return BriefingSlot.Morning;
        if (h is >= 12 and < 17) return BriefingSlot.Midday;
        if (h is >= 17 and < 22) return BriefingSlot.Evening;
        return BriefingSlot.Night;
    }

    public static string DiurnalGreeting(BriefingSlot slot, string? firstName)
    {
        var name = string.IsNullOrWhiteSpace(firstName) ? "Friend" : firstName!.Trim();
        return slot switch
        {
            BriefingSlot.Morning => $"Good morning, {name}",
            BriefingSlot.Midday => $"Good afternoon, {name}",
            BriefingSlot.Evening => $"Good evening, {name}",
            _ => $"Quiet night, {name}"
        };
    }

    public static string CtaLabel(BriefingSlot slot) => slot switch
    {
        BriefingSlot.Morning => "Let's Start the Day",
        BriefingSlot.Midday => "Continue Day",
        BriefingSlot.Evening => "Wind Down",
        _ => "Rest Well"
    };

    private static string CacheFilePath(string dateKey, BriefingSlot slot) =>
        Path.Combine(LinuxStoragePaths.CacheDir, $"briefing_{dateKey}_{slot.ToString().ToLowerInvariant()}.json");

    public bool ShouldAutoPresentMorningBriefing()
    {
        var s = LinuxSettingsService.Load();
        if (!s.SmartBriefingEnabled || !s.SmartBriefingAutoMorning) return false;
        if (CurrentSlot() != BriefingSlot.Morning) return false;
        var todayKey = DateTime.Today.ToString("yyyy-MM-dd");
        return !string.Equals(s.LastAutoMorningBriefingDate, todayKey, StringComparison.Ordinal);
    }

    public void MarkMorningBriefingPresented()
    {
        var todayKey = DateTime.Today.ToString("yyyy-MM-dd");
        LinuxSettingsService.Update(s => s.LastAutoMorningBriefingDate = todayKey);
    }

    public async Task<SmartBriefingRecord> GetOrGenerateBriefingAsync(bool forceRefresh = false, CancellationToken ct = default)
    {
        var slot = CurrentSlot();
        var dateKey = DateTime.Today.ToString("yyyy-MM-dd");
        var cachePath = CacheFilePath(dateKey, slot);

        if (!forceRefresh && File.Exists(cachePath))
        {
            try
            {
                var cached = JsonSerializer.Deserialize<SmartBriefingRecord>(await File.ReadAllTextAsync(cachePath, ct).ConfigureAwait(false));
                if (cached != null && cached.Cards.Count > 0 && (DateTime.UtcNow - cached.GeneratedAtUtc) < TimeSpan.FromMinutes(45))
                    return cached;
            }
            catch { }
        }

        var greeting = DiurnalGreeting(slot, _auth.CurrentUserFirstName);
        var settings = LinuxSettingsService.Load();

        // Gather real local snapshots in parallel (0 extra Supabase egress)
        LinuxWeatherSnapshot? wx = null;
        try { wx = await _weather.GetWeatherForSavedOrDetectedAsync(forceRefresh: false, ct).ConfigureAwait(false); } catch { }

        double waterL = 0, waterTarget = Math.Max(0.5, settings.HabitsWaterTargetLiters);
        double smokes = 0;
        try
        {
            waterL = await _habits.GetDailyProgressAsync("water", DateTime.Today).ConfigureAwait(false);
            if (waterL > 20) waterL /= 1000.0; // handle ml vs L
            smokes = await _habits.GetDailyProgressAsync("smokes", DateTime.Today).ConfigureAwait(false);
        }
        catch { }

        int steps = 0;
        int? sleepScore = null;
        string sleepStr = "--";
        try
        {
            var hs = await _health.GetDailySummaryAsync(DateTime.Today, forceRefresh: false).ConfigureAwait(false);
            if (hs != null)
            {
                steps = (int)Math.Round((double)(hs.Steps ?? 0));
                if (hs.SleepScore.HasValue) sleepScore = (int)Math.Round((double)hs.SleepScore.Value);
                if (hs.SleepAsleepS.HasValue && hs.SleepAsleepS.Value > 0)
                {
                    var ts = TimeSpan.FromSeconds(hs.SleepAsleepS.Value);
                    sleepStr = $"{(int)ts.TotalHours}h {ts.Minutes}m";
                }
            }
        }
        catch { }

        int eventCount = 0;
        string nextEvent = "Clear schedule today";
        int openTodos = 0;
        try
        {
            var evs = await _calendar.GetEventsForDayAsync(DateTime.Today).ConfigureAwait(false);
            eventCount = evs.Count;
            var upcoming = evs.FirstOrDefault(e => e.IsAllDay || e.End >= DateTime.Now) ?? evs.FirstOrDefault();
            if (upcoming != null)
                nextEvent = upcoming.IsAllDay ? $"All day: {upcoming.Title}" : $"{upcoming.Start:HH:mm} {upcoming.Title}";
            var todos = await _calendar.GetTodosAsync().ConfigureAwait(false);
            openTodos = todos.Count(t => !t.IsCompleted);
        }
        catch { }

        int activePills = 0;
        string topPill = "All tags clear";
        try
        {
            var streams = await _tagdos.GetStreamsAsync().ConfigureAwait(false);
            var pills = streams.FirstOrDefault()?.Clusters.SelectMany(c => c.Pills).Where(p => !p.IsCompleted).ToList() ?? [];
            activePills = pills.Count;
            if (pills.Count > 0) topPill = pills[0].Text;
        }
        catch { }

        string netWorthText = "Ledger offline";
        string topHeadline = "Open News Studio to load fresh headlines.";
        try
        {
            var ledger = await _finances.GetSmartLedgerAsync(false).ConfigureAwait(false);
            if (ledger != null && !string.IsNullOrWhiteSpace(ledger.LedgerText))
            {
                var parsed = SmartLedgerParser.Parse(ledger.LedgerText);
                netWorthText = $"{parsed.NetWorth:N0} RON ({parsed.NetWorthEUR:N0} EUR)";
            }
        }
        catch { }
        try
        {
            var headline = _rss.Items.FirstOrDefault();
            if (headline != null && !string.IsNullOrWhiteSpace(headline.Title))
                topHeadline = $"{headline.PublicationName ?? "News"}: {headline.Title}";
        }
        catch { }

        // Deterministic instant base narrative
        var wxText = wx != null
            ? $"{wx.CityName}: {wx.Temperature:0}{wx.TempUnitSymbol}, {wx.Description}. Feels like {wx.FeelsLike:0}{wx.TempUnitSymbol} with {wx.Humidity}% humidity and {wx.WindSpeed:0.0} {wx.WindUnitLabel} wind."
            : "Location not yet cached. Open Weather to pull live local conditions.";

        var bodyText =
            $"Hydration is at {waterL:0.00}L of {waterTarget:0.0}L ({Math.Min(100, (int)Math.Round(100 * waterL / waterTarget))}%). " +
            (smokes <= 0 ? "Smoke-Free Today! Keep the streak alive." : $"{smokes:0} logged today — take a slow breath before the next craving.") +
            (steps > 0 ? $" Steps: {steps:N0}." : "") +
            (sleepStr != "--" ? $" Sleep: {sleepStr}." : "");

        var schedText = $"Calendar has {eventCount} event{(eventCount == 1 ? "" : "s")} today ({nextEvent}) and {openTodos} open task{(openTodos == 1 ? "" : "s")}. TagDoS focus: {activePills} pending tag{(activePills == 1 ? "" : "s")} — next up: {topPill}.";

        var pulseText = $"Portfolio snapshot: {netWorthText}. Headline watch: {topHeadline}";

        var overviewFallback = slot switch
        {
            BriefingSlot.Morning => $"{greeting}. Weather is {(wx != null ? $"{wx.Temperature:0}{wx.TempUnitSymbol}" : "ready to sync")}, you have {eventCount} event(s) and {activePills} focus tag(s) queued. Hydration target today: {waterTarget:0.0}L.",
            BriefingSlot.Midday => $"{greeting}. Midday check-in: {waterL:0.00}L hydrated, {(smokes <= 0 ? "still smoke-free" : $"{smokes:0} smoke(s) logged")}, and {openTodos} task(s) remaining.",
            BriefingSlot.Evening => $"{greeting}. Wrap up what matters: {activePills} tag(s) left in TagDoS. Great moment to hydrate, log a reflection in Poesis, and decompress.",
            _ => $"{greeting}. Rest mode engaged. Tomorrow starts fresh with {openTodos} open task(s)."
        };

        var engineBadge = "On-Device Engine";
        var overviewText = overviewFallback;

        // Optional Phase 5 enrichment via Local Ollama (preferred) or Gemini Flash
        try
        {
            var aiPrompt = $"Write a crisp, warm, motivating 2-sentence executive summary for a {slot} personal briefing. Facts:\n" +
                           $"- Weather: {wxText}\n- Body: {bodyText}\n- Schedule: {schedText}\n- Pulse: {pulseText}\nReturn ONLY the 2 sentences, no bullets or markdown.";
            var enriched = await _localAi.GenerateBriefingEnrichmentAsync(
                "You are DayOne, a calm, concise personal operating studio assistant.",
                aiPrompt,
                ct).ConfigureAwait(false);
            if (enriched.HasValue && !string.IsNullOrWhiteSpace(enriched.Value.Text))
            {
                overviewText = enriched.Value.Text;
                engineBadge = enriched.Value.EngineBadge;
            }
        }
        catch { }

        var record = new SmartBriefingRecord
        {
            DateKey = dateKey,
            Slot = slot,
            Greeting = greeting,
            EngineBadge = engineBadge,
            GeneratedAtUtc = DateTime.UtcNow,
            Cards =
            [
                new("overview", "EXECUTIVE PULSE", $"{slot} Overview", "#00E5FF", engineBadge, overviewText),
                new("weather", "ATMOSPHERE", "Weather & Sky", "#4A9EFF", wx != null ? $"{wx.Temperature:0}{wx.TempUnitSymbol}" : "--°", wxText),
                new("body", "VITALITY & HABITS", "Body & Rituals", "#00E676", sleepScore.HasValue ? $"Score {sleepScore}" : $"{waterL:0.0}L", bodyText),
                new("schedule", "FOCUS & AGENDA", "Schedule & TagDoS", "#AF52DE", $"{eventCount} ev · {activePills} tags", schedText),
                new("pulse", "MARKETS & SIGNAL", "Finances & News", "#FF9500", "Live Signal", pulseText)
            ]
        };

        try
        {
            LinuxStoragePaths.EnsureDirectories();
            await File.WriteAllTextAsync(cachePath, JsonSerializer.Serialize(record, new JsonSerializerOptions { WriteIndented = true }), ct).ConfigureAwait(false);
        }
        catch { }

        return record;
    }

    public async Task SendBriefingNotificationIfEnabledAsync(SmartBriefingRecord rec)
    {
        if (!LinuxSettingsService.Load().SmartBriefingNotifications) return;
        var summary = rec.Cards.FirstOrDefault()?.Text ?? $"{rec.Slot} briefing ready.";
        if (summary.Length > 150) summary = summary[..147] + "…";
        await _dbus.SendNotificationAsync($"DayOne · {rec.Slot} Briefing", summary, urgency: 1).ConfigureAwait(false);
    }
}
