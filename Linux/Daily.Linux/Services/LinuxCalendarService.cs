using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Daily.Models;
using Daily.Services;
using SQLite;

namespace Daily.Linux.Services;

/// <summary>
/// Linux-only metadata table for event recurrence, reminders, and external ICS/CalDAV UIDs.
/// Keeps shared Models/CalendarModels.cs untouched.
/// </summary>
[Table("linux_calendar_event_meta")]
public sealed class LinuxCalendarEventMeta
{
    [PrimaryKey]
    public string EventId { get; set; } = string.Empty;

    /// <summary>"" | "DAILY" | "WEEKLY" | "MONTHLY" | "YEARLY"</summary>
    public string RecurrenceRule { get; set; } = string.Empty;

    public long? RecurrenceUntilTicks { get; set; }

    /// <summary>Null = none, otherwise minutes before Start (0, 5, 15, 30, 60).</summary>
    public int? ReminderMinutes { get; set; }

    public string LastRemindedKey { get; set; } = string.Empty;

    public string ExternalUid { get; set; } = string.Empty;
}

public sealed class LinuxCalendarSubscription
{
    public string AccountId { get; set; } = string.Empty;
    /// <summary>"ics" | "caldav"</summary>
    public string Kind { get; set; } = "ics";
    public string Url { get; set; } = string.Empty;
    public string Username { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public DateTime? LastSyncUtc { get; set; }
    public string LastError { get; set; } = string.Empty;
}

public sealed record ParsedIcsEvent(
    string Uid,
    string Title,
    string Description,
    string Location,
    DateTime Start,
    DateTime End,
    bool IsAllDay,
    string RecurrenceRule,
    long? RecurrenceUntilTicks,
    int? ReminderMinutes);

/// <summary>
/// Upgraded local-first SQLite Calendar service reusing shared LocalCalendarAccount,
/// LocalCalendarEvent, and LocalCalendarTodo entities with Accounts CRUD, recurrence expansion,
/// D-Bus reminders, Task management, RFC 5545 .ics import/export, and ICS/CalDAV external sync.
/// </summary>
public sealed class LinuxCalendarService
{
    public const string DefaultAccountId = "linux-local-calendar";
    private const string OccurrenceSeparator = "::occ::";

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };
    private static readonly object SubsFileLock = new();

    private readonly IDatabaseService _db;
    private readonly Supabase.Client _supabase;
    private bool _initialized;
    private DateTime _lastExternalSyncUtc = DateTime.MinValue;

    public event Action? EventsChanged;

    public LinuxCalendarService(IDatabaseService db, Supabase.Client supabase)
    {
        _db = db;
        _supabase = supabase;
    }

    private string CurrentUserId => _supabase.Auth.CurrentUser?.Id ?? "local";
    private static string SubscriptionsPath => Path.Combine(LinuxStoragePaths.ConfigDir, "calendar_subscriptions.json");

    public static string GetMasterEventId(LocalCalendarEvent ev)
    {
        var idx = ev.Id.IndexOf(OccurrenceSeparator, StringComparison.Ordinal);
        return idx > 0 ? ev.Id[..idx] : ev.Id;
    }

    public async Task InitializeAsync()
    {
        if (_initialized) return;
        await _db.InitializeAsync().ConfigureAwait(false);
        await _db.Connection.CreateTableAsync<LocalCalendarAccount>().ConfigureAwait(false);
        await _db.Connection.CreateTableAsync<LocalCalendarEvent>().ConfigureAwait(false);
        await _db.Connection.CreateTableAsync<LocalCalendarTodo>().ConfigureAwait(false);
        await _db.Connection.CreateTableAsync<LinuxCalendarEventMeta>().ConfigureAwait(false);
        _initialized = true;
    }

    // ── Metadata Helpers ──────────────────────────────────────────────────────

    public async Task<LinuxCalendarEventMeta> GetEventMetaAsync(string eventId)
    {
        await InitializeAsync().ConfigureAwait(false);
        return await _db.Connection.FindAsync<LinuxCalendarEventMeta>(eventId).ConfigureAwait(false)
               ?? new LinuxCalendarEventMeta { EventId = eventId };
    }

    public async Task SaveEventMetaAsync(LinuxCalendarEventMeta meta)
    {
        await InitializeAsync().ConfigureAwait(false);
        await _db.Connection.InsertOrReplaceAsync(meta).ConfigureAwait(false);
        EventsChanged?.Invoke();
    }

    public async Task DeleteEventMetaAsync(string eventId)
    {
        await InitializeAsync().ConfigureAwait(false);
        try { await _db.Connection.DeleteAsync<LinuxCalendarEventMeta>(eventId).ConfigureAwait(false); } catch { }
    }

    // ── Accounts ──────────────────────────────────────────────────────────────

    public async Task<List<LocalCalendarAccount>> GetAccountsAsync()
    {
        await InitializeAsync().ConfigureAwait(false);
        var accounts = await _db.Connection.Table<LocalCalendarAccount>()
            .Where(a => !a.IsDeleted)
            .OrderBy(a => a.DisplayOrder)
            .ToListAsync()
            .ConfigureAwait(false);

        if (accounts.Count == 0)
        {
            var local = new LocalCalendarAccount
            {
                Id = DefaultAccountId,
                UserId = CurrentUserId,
                AccountType = "Local",
                Email = "local@daily.linux",
                CustomName = "Personal",
                IdentifiedName = "DayOne Local",
                Color = "#38BDF8",
                DisplayOrder = 0,
                IsActive = true
            };
            await _db.Connection.InsertOrReplaceAsync(local).ConfigureAwait(false);
            return [local];
        }

        return accounts;
    }

    public async Task<LocalCalendarAccount> AddLocalCalendarAsync(string name, string colorHex)
    {
        await InitializeAsync().ConfigureAwait(false);
        var existing = await GetAccountsAsync().ConfigureAwait(false);
        var acc = new LocalCalendarAccount
        {
            Id = Guid.NewGuid().ToString("D"),
            UserId = CurrentUserId,
            AccountType = "Local",
            Email = "local@daily.linux",
            CustomName = string.IsNullOrWhiteSpace(name) ? "Calendar" : name.Trim(),
            IdentifiedName = "DayOne Local",
            Color = string.IsNullOrWhiteSpace(colorHex) ? "#38BDF8" : colorHex.Trim(),
            DisplayOrder = existing.Count,
            IsActive = true,
            UpdatedAt = DateTime.UtcNow
        };
        await _db.Connection.InsertOrReplaceAsync(acc).ConfigureAwait(false);
        EventsChanged?.Invoke();
        return acc;
    }

    public async Task<(LocalCalendarAccount Account, int Imported, string? Error)> AddExternalSubscriptionAsync(
        string name,
        string kind,
        string url,
        string username,
        string password,
        string colorHex)
    {
        await InitializeAsync().ConfigureAwait(false);
        var normKind = string.Equals(kind, "caldav", StringComparison.OrdinalIgnoreCase) ? "caldav" : "ics";
        var cleanUrl = url.Trim();
        if (cleanUrl.StartsWith("webcal://", StringComparison.OrdinalIgnoreCase))
            cleanUrl = "https://" + cleanUrl["webcal://".Length..];

        var existing = await GetAccountsAsync().ConfigureAwait(false);
        var acc = new LocalCalendarAccount
        {
            Id = Guid.NewGuid().ToString("D"),
            UserId = CurrentUserId,
            AccountType = normKind == "caldav" ? "CalDAV" : "ICS",
            Email = cleanUrl,
            CustomName = string.IsNullOrWhiteSpace(name) ? (normKind == "caldav" ? "CalDAV" : "Subscribed ICS") : name.Trim(),
            IdentifiedName = normKind == "caldav" ? "CalDAV Sync" : "ICS Subscription",
            Color = string.IsNullOrWhiteSpace(colorHex) ? "#34D399" : colorHex.Trim(),
            DisplayOrder = existing.Count,
            IsActive = true,
            UpdatedAt = DateTime.UtcNow
        };
        await _db.Connection.InsertOrReplaceAsync(acc).ConfigureAwait(false);

        var sub = new LinuxCalendarSubscription
        {
            AccountId = acc.Id,
            Kind = normKind,
            Url = cleanUrl,
            Username = username.Trim(),
            Password = password
        };
        var subs = LoadSubscriptions();
        subs.Add(sub);
        SaveSubscriptions(subs);

        var (imported, _, err) = await SyncSingleSubscriptionAsync(sub).ConfigureAwait(false);
        SaveSubscriptions(subs);
        EventsChanged?.Invoke();
        return (acc, imported, err);
    }

    public async Task ToggleAccountActiveAsync(string id)
    {
        await InitializeAsync().ConfigureAwait(false);
        var acc = await _db.Connection.FindAsync<LocalCalendarAccount>(id).ConfigureAwait(false);
        if (acc == null) return;
        acc.IsActive = !acc.IsActive;
        acc.UpdatedAt = DateTime.UtcNow;
        await _db.Connection.UpdateAsync(acc).ConfigureAwait(false);
        EventsChanged?.Invoke();
    }

    public async Task DeleteAccountAsync(string id)
    {
        if (id == DefaultAccountId) return;
        await InitializeAsync().ConfigureAwait(false);
        var acc = await _db.Connection.FindAsync<LocalCalendarAccount>(id).ConfigureAwait(false);
        if (acc == null) return;
        acc.IsDeleted = true;
        acc.UpdatedAt = DateTime.UtcNow;
        await _db.Connection.UpdateAsync(acc).ConfigureAwait(false);

        var accEvents = await _db.Connection.Table<LocalCalendarEvent>().Where(e => e.AccountId == id).ToListAsync().ConfigureAwait(false);
        foreach (var ev in accEvents)
        {
            await DeleteEventMetaAsync(ev.Id).ConfigureAwait(false);
            await _db.Connection.DeleteAsync(ev).ConfigureAwait(false);
        }

        var subs = LoadSubscriptions();
        if (subs.RemoveAll(s => s.AccountId == id) > 0)
            SaveSubscriptions(subs);

        EventsChanged?.Invoke();
    }

    // ── Events (with Recurrence Expansion) ────────────────────────────────────

    public async Task<List<LocalCalendarEvent>> GetEventsForRangeAsync(DateTime start, DateTime end, bool activeAccountsOnly = true)
    {
        await InitializeAsync().ConfigureAwait(false);
        var all = await _db.Connection.Table<LocalCalendarEvent>().ToListAsync().ConfigureAwait(false);
        var metas = (await _db.Connection.Table<LinuxCalendarEventMeta>().ToListAsync().ConfigureAwait(false))
            .ToDictionary(m => m.EventId, StringComparer.OrdinalIgnoreCase);

        HashSet<string>? activeIds = null;
        if (activeAccountsOnly)
        {
            var accounts = await GetAccountsAsync().ConfigureAwait(false);
            activeIds = accounts.Where(a => !a.IsDeleted && a.IsActive).Select(a => a.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        }

        var result = new List<LocalCalendarEvent>();
        foreach (var ev in all)
        {
            if (activeIds != null && (activeIds.Count == 0 || !activeIds.Contains(ev.AccountId)))
                continue;

            if (metas.TryGetValue(ev.Id, out var meta) && !string.IsNullOrWhiteSpace(meta.RecurrenceRule))
            {
                result.AddRange(ExpandOccurrences(ev, meta.RecurrenceRule, meta.RecurrenceUntilTicks, start, end));
            }
            else if (ev.Start <= end && ev.End >= start)
            {
                result.Add(ev);
            }
        }

        return result
            .OrderBy(e => e.IsAllDay ? 0 : 1)
            .ThenBy(e => e.Start)
            .ToList();
    }

    private static IEnumerable<LocalCalendarEvent> ExpandOccurrences(
        LocalCalendarEvent master,
        string rule,
        long? untilTicks,
        DateTime rangeStart,
        DateTime rangeEnd)
    {
        var duration = master.End >= master.Start ? master.End - master.Start : TimeSpan.FromHours(1);
        var capEnd = untilTicks.HasValue
            ? new DateTime(Math.Min(rangeEnd.Ticks, untilTicks.Value), DateTimeKind.Local)
            : rangeEnd;

        var occStart = master.Start;
        var normRule = rule.Trim().ToUpperInvariant();
        int count = 0;
        const int maxOccurrences = 400;

        while (occStart <= capEnd && count < maxOccurrences)
        {
            var occEnd = occStart + duration;
            if (occStart <= rangeEnd && occEnd >= rangeStart)
            {
                if (count == 0)
                    yield return master;
                else
                    yield return new LocalCalendarEvent
                    {
                        Id = $"{master.Id}{OccurrenceSeparator}{occStart:yyyyMMddHHmm}",
                        AccountId = master.AccountId,
                        UserId = master.UserId,
                        ProviderEventId = master.Id,
                        Title = master.Title,
                        Description = master.Description,
                        Start = occStart,
                        End = occEnd,
                        IsAllDay = master.IsAllDay,
                        Location = master.Location,
                        Color = master.Color,
                        UpdatedAt = master.UpdatedAt
                    };
            }

            occStart = normRule switch
            {
                "DAILY" => occStart.AddDays(1),
                "WEEKLY" => occStart.AddDays(7),
                "MONTHLY" => occStart.AddMonths(1),
                "YEARLY" => occStart.AddYears(1),
                _ => capEnd.AddDays(1)
            };
            count++;
        }
    }

    public async Task<List<LocalCalendarEvent>> GetEventsForMonthAsync(int year, int month)
    {
        var start = new DateTime(year, month, 1, 0, 0, 0, DateTimeKind.Local).AddDays(-7);
        var end = new DateTime(year, month, DateTime.DaysInMonth(year, month), 23, 59, 59, DateTimeKind.Local).AddDays(7);
        return await GetEventsForRangeAsync(start, end, activeAccountsOnly: true).ConfigureAwait(false);
    }

    public async Task<List<LocalCalendarEvent>> GetEventsForDayAsync(DateTime day)
    {
        var dayStart = day.Date;
        var dayEnd = dayStart.AddDays(1).AddTicks(-1);
        return await GetEventsForRangeAsync(dayStart, dayEnd, activeAccountsOnly: true).ConfigureAwait(false);
    }

    public async Task<List<LocalCalendarEvent>> SearchEventsAsync(string query)
    {
        await InitializeAsync().ConfigureAwait(false);
        var accounts = await GetAccountsAsync().ConfigureAwait(false);
        var activeIds = accounts.Where(a => !a.IsDeleted && a.IsActive).Select(a => a.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);

        var q = (query ?? "").Trim();
        var all = (await _db.Connection.Table<LocalCalendarEvent>().ToListAsync().ConfigureAwait(false))
            .Where(e => activeIds.Contains(e.AccountId))
            .ToList();

        if (string.IsNullOrEmpty(q)) return all.OrderBy(e => e.Start).ToList();
        return all
            .Where(e =>
                e.Title.Contains(q, StringComparison.OrdinalIgnoreCase)
                || e.Location.Contains(q, StringComparison.OrdinalIgnoreCase)
                || e.Description.Contains(q, StringComparison.OrdinalIgnoreCase))
            .OrderBy(e => e.Start)
            .ToList();
    }

    public async Task<LocalCalendarEvent> AddEventAsync(
        string title,
        DateTime start,
        DateTime end,
        bool isAllDay = false,
        string location = "",
        string description = "",
        string color = "#38BDF8",
        string accountId = DefaultAccountId,
        string recurrenceRule = "",
        int? reminderMinutes = null)
    {
        await InitializeAsync().ConfigureAwait(false);
        if (end < start) end = start.AddHours(1);

        var ev = new LocalCalendarEvent
        {
            Id = Guid.NewGuid().ToString("D"),
            AccountId = string.IsNullOrWhiteSpace(accountId) ? DefaultAccountId : accountId,
            UserId = CurrentUserId,
            ProviderEventId = Guid.NewGuid().ToString("N"),
            Title = title.Trim(),
            Description = description.Trim(),
            Start = start,
            End = end,
            IsAllDay = isAllDay,
            Location = location.Trim(),
            Color = string.IsNullOrWhiteSpace(color) ? "#38BDF8" : color,
            UpdatedAt = DateTime.UtcNow
        };
        await _db.Connection.InsertOrReplaceAsync(ev).ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(recurrenceRule) || reminderMinutes.HasValue)
        {
            await _db.Connection.InsertOrReplaceAsync(new LinuxCalendarEventMeta
            {
                EventId = ev.Id,
                RecurrenceRule = recurrenceRule.Trim().ToUpperInvariant(),
                ReminderMinutes = reminderMinutes
            }).ConfigureAwait(false);
        }
        EventsChanged?.Invoke();
        return ev;
    }

    public async Task UpdateEventAsync(LocalCalendarEvent updated, string? recurrenceRule = null, int? reminderMinutes = null)
    {
        await InitializeAsync().ConfigureAwait(false);
        var masterId = GetMasterEventId(updated);
        updated.Id = masterId;
        if (updated.End < updated.Start) updated.End = updated.Start.AddHours(1);
        updated.UpdatedAt = DateTime.UtcNow;
        await _db.Connection.InsertOrReplaceAsync(updated).ConfigureAwait(false);

        if (recurrenceRule != null || reminderMinutes.HasValue)
        {
            var meta = await GetEventMetaAsync(masterId).ConfigureAwait(false);
            if (recurrenceRule != null) meta.RecurrenceRule = recurrenceRule.Trim().ToUpperInvariant();
            meta.ReminderMinutes = reminderMinutes;
            await _db.Connection.InsertOrReplaceAsync(meta).ConfigureAwait(false);
        }
        EventsChanged?.Invoke();
    }

    public async Task DeleteEventAsync(string id)
    {
        await InitializeAsync().ConfigureAwait(false);
        var masterId = id.Contains(OccurrenceSeparator, StringComparison.Ordinal)
            ? id[..id.IndexOf(OccurrenceSeparator, StringComparison.Ordinal)]
            : id;
        await DeleteEventMetaAsync(masterId).ConfigureAwait(false);
        await _db.Connection.DeleteAsync<LocalCalendarEvent>(masterId).ConfigureAwait(false);
        EventsChanged?.Invoke();
    }

    // ── D-Bus Reminder Scheduler ──────────────────────────────────────────────

    public async Task CheckAndFireDueRemindersAsync(LinuxDBusService dbus)
    {
        try
        {
            await InitializeAsync().ConfigureAwait(false);
            var now = DateTime.Now;
            var upcoming = await GetEventsForRangeAsync(now.AddMinutes(-2), now.AddHours(2), activeAccountsOnly: true).ConfigureAwait(false);
            var metas = (await _db.Connection.Table<LinuxCalendarEventMeta>().ToListAsync().ConfigureAwait(false))
                .Where(m => m.ReminderMinutes.HasValue)
                .ToDictionary(m => m.EventId, StringComparer.OrdinalIgnoreCase);

            foreach (var ev in upcoming)
            {
                var masterId = GetMasterEventId(ev);
                if (!metas.TryGetValue(masterId, out var meta) || !meta.ReminderMinutes.HasValue)
                    continue;

                var triggerAt = ev.Start.AddMinutes(-meta.ReminderMinutes.Value);
                var key = $"{ev.Start:yyyyMMddHHmm}";
                if (now >= triggerAt && now <= ev.Start.AddMinutes(5) && meta.LastRemindedKey != key)
                {
                    meta.LastRemindedKey = key;
                    await _db.Connection.InsertOrReplaceAsync(meta).ConfigureAwait(false);
                    var body = ev.IsAllDay
                        ? "All-day event"
                        : $"Starts at {ev.Start:HH:mm}{(string.IsNullOrWhiteSpace(ev.Location) ? "" : $" · {ev.Location}")}";
                    await dbus.SendNotificationAsync($"Calendar · {ev.Title}", body, urgency: 1).ConfigureAwait(false);
                }
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[LinuxCalendar] Reminder tick warning: {ex.Message}");
        }
    }

    // ── Calendar Tasks (LocalCalendarTodo) ────────────────────────────────────

    public async Task<List<LocalCalendarTodo>> GetTodosAsync()
    {
        await InitializeAsync().ConfigureAwait(false);
        var items = await _db.Connection.Table<LocalCalendarTodo>().ToListAsync().ConfigureAwait(false);
        return items
            .OrderBy(t => t.IsCompleted ? 1 : 0)
            .ThenBy(t => t.DueDate ?? DateTime.MaxValue)
            .ThenByDescending(t => t.UpdatedAt)
            .ToList();
    }

    public async Task<LocalCalendarTodo> AddTodoAsync(string title, DateTime? dueDate = null, string importance = "normal")
    {
        await InitializeAsync().ConfigureAwait(false);
        var todo = new LocalCalendarTodo
        {
            Id = Guid.NewGuid().ToString("D"),
            AccountId = DefaultAccountId,
            UserId = CurrentUserId,
            ProviderTodoId = Guid.NewGuid().ToString("N"),
            Title = title.Trim(),
            DueDate = dueDate,
            Importance = importance,
            IsCompleted = false,
            UpdatedAt = DateTime.UtcNow
        };
        await _db.Connection.InsertOrReplaceAsync(todo).ConfigureAwait(false);
        EventsChanged?.Invoke();
        return todo;
    }

    public async Task ToggleTodoCompletedAsync(string id)
    {
        await InitializeAsync().ConfigureAwait(false);
        var todo = await _db.Connection.FindAsync<LocalCalendarTodo>(id).ConfigureAwait(false);
        if (todo == null) return;
        todo.IsCompleted = !todo.IsCompleted;
        todo.CompletedDate = todo.IsCompleted ? DateTime.UtcNow : null;
        todo.UpdatedAt = DateTime.UtcNow;
        await _db.Connection.UpdateAsync(todo).ConfigureAwait(false);
        EventsChanged?.Invoke();
    }

    public async Task DeleteTodoAsync(string id)
    {
        await InitializeAsync().ConfigureAwait(false);
        await _db.Connection.DeleteAsync<LocalCalendarTodo>(id).ConfigureAwait(false);
        EventsChanged?.Invoke();
    }

    // ── External Calendar Sync (ICS URL + CalDAV REPORT) ──────────────────────

    public List<LinuxCalendarSubscription> GetSubscriptions() => LoadSubscriptions();

    public async Task<(int SyncedCalendars, int TotalEvents, List<string> Errors)> SyncExternalCalendarsAsync(bool force = false)
    {
        await InitializeAsync().ConfigureAwait(false);
        var subs = LoadSubscriptions();
        if (subs.Count == 0) return (0, 0, []);
        if (!force && (DateTime.UtcNow - _lastExternalSyncUtc) < TimeSpan.FromMinutes(15))
            return (0, 0, []);

        _lastExternalSyncUtc = DateTime.UtcNow;
        int synced = 0;
        int totalEvents = 0;
        var errors = new List<string>();

        foreach (var sub in subs)
        {
            var (imp, upd, err) = await SyncSingleSubscriptionAsync(sub).ConfigureAwait(false);
            if (err == null)
            {
                synced++;
                totalEvents += imp + upd;
            }
            else
            {
                errors.Add(err);
            }
        }

        SaveSubscriptions(subs);
        if (synced > 0) EventsChanged?.Invoke();
        return (synced, totalEvents, errors);
    }

    private async Task<(int Imported, int Updated, string? Error)> SyncSingleSubscriptionAsync(LinuxCalendarSubscription sub)
    {
        try
        {
            var acc = await _db.Connection.FindAsync<LocalCalendarAccount>(sub.AccountId).ConfigureAwait(false);
            var color = acc?.Color ?? "#34D399";
            string? icsCombined = null;

            if (string.Equals(sub.Kind, "caldav", StringComparison.OrdinalIgnoreCase))
            {
                var rangeStart = DateTime.UtcNow.AddDays(-60).ToString("yyyyMMdd'T'HHmmss'Z'");
                var rangeEnd = DateTime.UtcNow.AddDays(180).ToString("yyyyMMdd'T'HHmmss'Z'");
                var xmlBody = $@"<?xml version=""1.0"" encoding=""utf-8"" ?>
<C:calendar-query xmlns:D=""DAV:"" xmlns:C=""urn:ietf:params:xml:ns:caldav"">
  <D:prop>
    <D:getetag/>
    <C:calendar-data/>
  </D:prop>
  <C:filter>
    <C:comp-filter name=""VCALENDAR"">
      <C:comp-filter name=""VEVENT"">
        <C:time-range start=""{rangeStart}"" end=""{rangeEnd}""/>
      </C:comp-filter>
    </C:comp-filter>
  </C:filter>
</C:calendar-query>";

                using var req = new HttpRequestMessage(new HttpMethod("REPORT"), sub.Url);
                req.Headers.Add("Depth", "1");
                ApplyBasicAuth(req, sub.Username, sub.Password);
                req.Content = new StringContent(xmlBody, Encoding.UTF8, "application/xml");

                using var resp = await Http.SendAsync(req).ConfigureAwait(false);
                if (resp.IsSuccessStatusCode)
                {
                    var respText = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                    if (respText.Contains("BEGIN:VCALENDAR", StringComparison.OrdinalIgnoreCase) && !respText.TrimStart().StartsWith('<'))
                    {
                        icsCombined = respText;
                    }
                    else
                    {
                        var doc = XDocument.Parse(respText);
                        var calDataNodes = doc.Descendants()
                            .Where(el => string.Equals(el.Name.LocalName, "calendar-data", StringComparison.OrdinalIgnoreCase))
                            .Select(el => el.Value)
                            .Where(v => !string.IsNullOrWhiteSpace(v))
                            .ToList();
                        var sb = new StringBuilder();
                        foreach (var chunk in calDataNodes) sb.AppendLine(chunk);
                        icsCombined = sb.ToString();
                    }
                }
                else
                {
                    // Fallback GET for direct-ics CalDAV endpoints
                    using var getReq = new HttpRequestMessage(HttpMethod.Get, sub.Url);
                    ApplyBasicAuth(getReq, sub.Username, sub.Password);
                    using var getResp = await Http.SendAsync(getReq).ConfigureAwait(false);
                    if (!getResp.IsSuccessStatusCode)
                    {
                        sub.LastError = $"HTTP {(int)resp.StatusCode} / {(int)getResp.StatusCode}";
                        return (0, 0, $"{sub.Url}: {sub.LastError}");
                    }
                    var body = await getResp.Content.ReadAsStringAsync().ConfigureAwait(false);
                    if (!body.Contains("BEGIN:VCALENDAR", StringComparison.OrdinalIgnoreCase))
                    {
                        sub.LastError = "Response is not valid CalDAV/ICS data";
                        return (0, 0, $"{sub.Url}: {sub.LastError}");
                    }
                    icsCombined = body;
                }
            }
            else
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, sub.Url);
                ApplyBasicAuth(req, sub.Username, sub.Password);
                using var resp = await Http.SendAsync(req).ConfigureAwait(false);
                if (!resp.IsSuccessStatusCode)
                {
                    sub.LastError = $"HTTP {(int)resp.StatusCode}";
                    return (0, 0, $"{sub.Url}: {sub.LastError}");
                }
                icsCombined = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
            }

            var (imp, upd) = await ImportIcsContentAsync(icsCombined ?? "", sub.AccountId, replaceExistingForAccount: true, defaultColor: color).ConfigureAwait(false);
            sub.LastSyncUtc = DateTime.UtcNow;
            sub.LastError = "";
            return (imp, upd, null);
        }
        catch (Exception ex)
        {
            sub.LastError = ex.Message;
            return (0, 0, $"{sub.Url}: {ex.Message}");
        }
    }

    private static void ApplyBasicAuth(HttpRequestMessage req, string username, string password)
    {
        if (string.IsNullOrWhiteSpace(username) && string.IsNullOrWhiteSpace(password)) return;
        var token = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{username}:{password}"));
        req.Headers.Authorization = new AuthenticationHeaderValue("Basic", token);
    }

    private static List<LinuxCalendarSubscription> LoadSubscriptions()
    {
        lock (SubsFileLock)
        {
            try
            {
                if (!File.Exists(SubscriptionsPath)) return [];
                var json = File.ReadAllText(SubscriptionsPath);
                return JsonSerializer.Deserialize<List<LinuxCalendarSubscription>>(json) ?? [];
            }
            catch { return []; }
        }
    }

    private static void SaveSubscriptions(List<LinuxCalendarSubscription> subs)
    {
        lock (SubsFileLock)
        {
            try
            {
                LinuxStoragePaths.EnsureDirectories();
                var json = JsonSerializer.Serialize(subs, new JsonSerializerOptions { WriteIndented = true });
                var tmp = SubscriptionsPath + ".tmp";
                File.WriteAllText(tmp, json, new UTF8Encoding(false));
                File.Move(tmp, SubscriptionsPath, overwrite: true);
                if (OperatingSystem.IsLinux())
                {
                    try { File.SetUnixFileMode(SubscriptionsPath, UnixFileMode.UserRead | UnixFileMode.UserWrite); } catch { }
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[LinuxCalendar] Save subscriptions warning: {ex.Message}");
            }
        }
    }

    // ── RFC 5545 .ics Parser & Importer ───────────────────────────────────────

    public async Task<(int Imported, int Updated)> ImportIcsFileAsync(string path, string accountId = DefaultAccountId)
    {
        var text = await File.ReadAllTextAsync(path, Encoding.UTF8).ConfigureAwait(false);
        return await ImportIcsContentAsync(text, accountId, replaceExistingForAccount: false).ConfigureAwait(false);
    }

    public async Task<(int Imported, int Updated)> ImportIcsContentAsync(
        string icsText,
        string accountId = DefaultAccountId,
        bool replaceExistingForAccount = false,
        string defaultColor = "#38BDF8")
    {
        await InitializeAsync().ConfigureAwait(false);
        var parsed = ParseIcsEvents(icsText);
        var existingEvents = await _db.Connection.Table<LocalCalendarEvent>()
            .Where(e => e.AccountId == accountId).ToListAsync().ConfigureAwait(false);
        var byUid = existingEvents
            .Where(e => !string.IsNullOrWhiteSpace(e.ProviderEventId))
            .ToDictionary(e => e.ProviderEventId, StringComparer.OrdinalIgnoreCase);

        var seenUids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int imported = 0, updated = 0;

        foreach (var p in parsed)
        {
            var uid = string.IsNullOrWhiteSpace(p.Uid) ? $"{p.Title}|{p.Start:yyyyMMddHHmm}" : p.Uid;
            seenUids.Add(uid);

            if (byUid.TryGetValue(uid, out var existing))
            {
                existing.Title = p.Title;
                existing.Description = p.Description;
                existing.Location = p.Location;
                existing.Start = p.Start;
                existing.End = p.End;
                existing.IsAllDay = p.IsAllDay;
                existing.UpdatedAt = DateTime.UtcNow;
                await _db.Connection.UpdateAsync(existing).ConfigureAwait(false);
                await _db.Connection.InsertOrReplaceAsync(new LinuxCalendarEventMeta
                {
                    EventId = existing.Id,
                    RecurrenceRule = p.RecurrenceRule,
                    RecurrenceUntilTicks = p.RecurrenceUntilTicks,
                    ReminderMinutes = p.ReminderMinutes,
                    ExternalUid = uid
                }).ConfigureAwait(false);
                updated++;
            }
            else
            {
                var ev = new LocalCalendarEvent
                {
                    Id = Guid.NewGuid().ToString("D"),
                    AccountId = accountId,
                    UserId = CurrentUserId,
                    ProviderEventId = uid,
                    Title = p.Title,
                    Description = p.Description,
                    Location = p.Location,
                    Start = p.Start,
                    End = p.End,
                    IsAllDay = p.IsAllDay,
                    Color = defaultColor,
                    UpdatedAt = DateTime.UtcNow
                };
                await _db.Connection.InsertOrReplaceAsync(ev).ConfigureAwait(false);
                if (!string.IsNullOrWhiteSpace(p.RecurrenceRule) || p.ReminderMinutes.HasValue || !string.IsNullOrWhiteSpace(uid))
                {
                    await _db.Connection.InsertOrReplaceAsync(new LinuxCalendarEventMeta
                    {
                        EventId = ev.Id,
                        RecurrenceRule = p.RecurrenceRule,
                        RecurrenceUntilTicks = p.RecurrenceUntilTicks,
                        ReminderMinutes = p.ReminderMinutes,
                        ExternalUid = uid
                    }).ConfigureAwait(false);
                }
                imported++;
            }
        }

        if (replaceExistingForAccount)
        {
            foreach (var old in existingEvents)
            {
                if (!string.IsNullOrWhiteSpace(old.ProviderEventId) && !seenUids.Contains(old.ProviderEventId))
                {
                    await DeleteEventMetaAsync(old.Id).ConfigureAwait(false);
                    await _db.Connection.DeleteAsync(old).ConfigureAwait(false);
                }
            }
        }

        EventsChanged?.Invoke();
        return (imported, updated);
    }

    public static List<ParsedIcsEvent> ParseIcsEvents(string icsText)
    {
        var results = new List<ParsedIcsEvent>();
        if (string.IsNullOrWhiteSpace(icsText)) return results;

        // RFC 5545 line unfolding
        var unfolded = icsText
            .Replace("\r\n ", "")
            .Replace("\r\n\t", "")
            .Replace("\n ", "")
            .Replace("\n\t", "")
            .Replace("\r\n", "\n");

        bool inEvent = false;
        bool inAlarm = false;
        string uid = "", title = "", desc = "", loc = "", rrule = "";
        long? untilTicks = null;
        DateTime? dtStart = null, dtEnd = null;
        bool allDay = false;
        int? reminderMins = null;

        foreach (var rawLine in unfolded.Split('\n'))
        {
            var line = rawLine.Trim();
            if (line.Equals("BEGIN:VEVENT", StringComparison.OrdinalIgnoreCase))
            {
                inEvent = true; inAlarm = false;
                uid = title = desc = loc = rrule = "";
                untilTicks = null; dtStart = dtEnd = null; allDay = false; reminderMins = null;
                continue;
            }
            if (line.Equals("END:VEVENT", StringComparison.OrdinalIgnoreCase))
            {
                if (inEvent && dtStart.HasValue)
                {
                    var st = dtStart.Value;
                    var en = dtEnd ?? (allDay ? st.Date.AddHours(23).AddMinutes(59) : st.AddHours(1));
                    if (allDay && dtEnd.HasValue && en.Date > st.Date && en.TimeOfDay == TimeSpan.Zero)
                        en = en.Date.AddDays(-1).AddHours(23).AddMinutes(59);
                    if (en < st) en = allDay ? st.Date.AddHours(23).AddMinutes(59) : st.AddHours(1);

                    results.Add(new ParsedIcsEvent(
                        uid,
                        string.IsNullOrWhiteSpace(title) ? "(Untitled Event)" : UnescapeIcs(title),
                        UnescapeIcs(desc),
                        UnescapeIcs(loc),
                        st,
                        en,
                        allDay,
                        rrule,
                        untilTicks,
                        reminderMins));
                }
                inEvent = false; inAlarm = false;
                continue;
            }
            if (!inEvent) continue;
            if (line.Equals("BEGIN:VALARM", StringComparison.OrdinalIgnoreCase)) { inAlarm = true; continue; }
            if (line.Equals("END:VALARM", StringComparison.OrdinalIgnoreCase)) { inAlarm = false; continue; }

            var colonIdx = line.IndexOf(':');
            if (colonIdx <= 0) continue;
            var propFull = line[..colonIdx];
            var value = line[(colonIdx + 1)..];
            var semiIdx = propFull.IndexOf(';');
            var propName = (semiIdx >= 0 ? propFull[..semiIdx] : propFull).ToUpperInvariant();
            var propParams = semiIdx >= 0 ? propFull[(semiIdx + 1)..] : "";

            if (inAlarm)
            {
                if (propName == "TRIGGER" && !reminderMins.HasValue)
                    reminderMins = ParseIcsTriggerMinutes(value);
                continue;
            }

            switch (propName)
            {
                case "UID": uid = value; break;
                case "SUMMARY": title = value; break;
                case "DESCRIPTION": desc = value; break;
                case "LOCATION": loc = value; break;
                case "DTSTART":
                    if (TryParseIcsDateTime(value, propParams, out var sDt, out var sAll))
                    { dtStart = sDt; allDay = sAll; }
                    break;
                case "DTEND":
                    if (TryParseIcsDateTime(value, propParams, out var eDt, out _))
                        dtEnd = eDt;
                    break;
                case "RRULE":
                    foreach (var part in value.Split(';', StringSplitOptions.RemoveEmptyEntries))
                    {
                        var kv = part.Split('=', 2);
                        if (kv.Length != 2) continue;
                        if (kv[0].Equals("FREQ", StringComparison.OrdinalIgnoreCase))
                        {
                            var f = kv[1].ToUpperInvariant();
                            if (f is "DAILY" or "WEEKLY" or "MONTHLY" or "YEARLY") rrule = f;
                        }
                        else if (kv[0].Equals("UNTIL", StringComparison.OrdinalIgnoreCase) && TryParseIcsDateTime(kv[1], "", out var uDt, out _))
                        {
                            untilTicks = uDt.Ticks;
                        }
                    }
                    break;
            }
        }
        return results;
    }

    private static bool TryParseIcsDateTime(string raw, string propParams, out DateTime result, out bool isAllDay)
    {
        result = default;
        isAllDay = false;
        var val = raw.Trim();
        if (propParams.Contains("VALUE=DATE", StringComparison.OrdinalIgnoreCase) || val.Length == 8)
        {
            if (DateTime.TryParseExact(val[..Math.Min(8, val.Length)], "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var d))
            {
                result = DateTime.SpecifyKind(d.Date, DateTimeKind.Local);
                isAllDay = true;
                return true;
            }
            return false;
        }
        if (val.EndsWith('Z') && DateTime.TryParseExact(val, ["yyyyMMdd'T'HHmmss'Z'", "yyyyMMdd'T'HHmm'Z'"], CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var utc))
        {
            result = utc.ToLocalTime();
            return true;
        }
        if (DateTime.TryParseExact(val, ["yyyyMMdd'T'HHmmss", "yyyyMMdd'T'HHmm"], CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var local))
        {
            result = DateTime.SpecifyKind(local, DateTimeKind.Local);
            return true;
        }
        return false;
    }

    private static int? ParseIcsTriggerMinutes(string value)
    {
        var m = Regex.Match(value.Trim(), @"^-?P(?:(\d+)D)?(?:T(?:(\d+)H)?(?:(\d+)M)?)?$", RegexOptions.IgnoreCase);
        if (!m.Success) return null;
        int d = int.TryParse(m.Groups[1].Value, out var dv) ? dv : 0;
        int h = int.TryParse(m.Groups[2].Value, out var hv) ? hv : 0;
        int min = int.TryParse(m.Groups[3].Value, out var mv) ? mv : 0;
        return d * 1440 + h * 60 + min;
    }

    // ── RFC 5545 .ics Export ──────────────────────────────────────────────────

    public async Task<string> ExportRangeToIcsAsync(DateTime start, DateTime end, string label)
    {
        var events = await GetEventsForRangeAsync(start, end, activeAccountsOnly: true).ConfigureAwait(false);
        var docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        if (string.IsNullOrWhiteSpace(docs))
            docs = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Documents");
        Directory.CreateDirectory(docs);

        var safeLabel = string.Join("_", label.Split(Path.GetInvalidFileNameChars(), StringSplitOptions.RemoveEmptyEntries));
        var path = Path.Combine(docs, $"DailyCalendar_{safeLabel}.ics");

        var sb = new StringBuilder();
        sb.AppendLine("BEGIN:VCALENDAR");
        sb.AppendLine("VERSION:2.0");
        sb.AppendLine("PRODID:-//IntelliDream//Daily.Linux//EN");
        sb.AppendLine("CALSCALE:GREGORIAN");

        foreach (var ev in events)
        {
            sb.AppendLine("BEGIN:VEVENT");
            sb.AppendLine($"UID:{ev.Id}@daily.linux");
            sb.AppendLine($"DTSTAMP:{DateTime.UtcNow:yyyyMMddTHHmmssZ}");
            if (ev.IsAllDay)
            {
                sb.AppendLine($"DTSTART;VALUE=DATE:{ev.Start:yyyyMMdd}");
                sb.AppendLine($"DTEND;VALUE=DATE:{ev.End.Date.AddDays(1):yyyyMMdd}");
            }
            else
            {
                sb.AppendLine($"DTSTART:{ev.Start.ToUniversalTime():yyyyMMddTHHmmssZ}");
                sb.AppendLine($"DTEND:{ev.End.ToUniversalTime():yyyyMMddTHHmmssZ}");
            }
            sb.AppendLine($"SUMMARY:{EscapeIcs(ev.Title)}");
            if (!string.IsNullOrWhiteSpace(ev.Location))
                sb.AppendLine($"LOCATION:{EscapeIcs(ev.Location)}");
            if (!string.IsNullOrWhiteSpace(ev.Description))
                sb.AppendLine($"DESCRIPTION:{EscapeIcs(ev.Description)}");
            sb.AppendLine("END:VEVENT");
        }
        sb.AppendLine("END:VCALENDAR");

        await File.WriteAllTextAsync(path, sb.ToString(), new UTF8Encoding(false)).ConfigureAwait(false);
        return path;
    }

    private static string EscapeIcs(string value) =>
        value.Replace("\\", "\\\\").Replace(";", "\\;").Replace(",", "\\,").Replace("\r\n", "\\n").Replace("\n", "\\n");

    private static string UnescapeIcs(string value) =>
        value.Replace("\\n", "\n").Replace("\\N", "\n").Replace("\\,", ",").Replace("\\;", ";").Replace("\\\\", "\\");
}
