using System.Text;
using Daily.Models;
using Daily.Services;

namespace Daily.Linux.Services;

/// <summary>
/// Upgraded local-first SQLite Calendar service reusing shared LocalCalendarAccount,
/// LocalCalendarEvent, and LocalCalendarTodo entities with Accounts CRUD, range/search
/// queries, Task management, and RFC 5545 .ics export (zero startup egress).
/// </summary>
public sealed class LinuxCalendarService
{
    public const string DefaultAccountId = "linux-local-calendar";

    private readonly IDatabaseService _db;
    private readonly Supabase.Client _supabase;
    private bool _initialized;

    public event Action? EventsChanged;

    public LinuxCalendarService(IDatabaseService db, Supabase.Client supabase)
    {
        _db = db;
        _supabase = supabase;
    }

    private string CurrentUserId => _supabase.Auth.CurrentUser?.Id ?? "local";

    public async Task InitializeAsync()
    {
        if (_initialized) return;
        await _db.InitializeAsync().ConfigureAwait(false);
        await _db.Connection.CreateTableAsync<LocalCalendarAccount>().ConfigureAwait(false);
        await _db.Connection.CreateTableAsync<LocalCalendarEvent>().ConfigureAwait(false);
        await _db.Connection.CreateTableAsync<LocalCalendarTodo>().ConfigureAwait(false);
        _initialized = true;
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
        EventsChanged?.Invoke();
    }

    // ── Events ────────────────────────────────────────────────────────────────

    public async Task<List<LocalCalendarEvent>> GetEventsForRangeAsync(DateTime start, DateTime end, bool activeAccountsOnly = true)
    {
        await InitializeAsync().ConfigureAwait(false);
        var all = await _db.Connection.Table<LocalCalendarEvent>().ToListAsync().ConfigureAwait(false);

        HashSet<string>? activeIds = null;
        if (activeAccountsOnly)
        {
            var accounts = await GetAccountsAsync().ConfigureAwait(false);
            activeIds = accounts.Where(a => a.IsActive).Select(a => a.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        }

        return all
            .Where(e => e.Start <= end && e.End >= start)
            .Where(e => activeIds == null || activeIds.Count == 0 || activeIds.Contains(e.AccountId))
            .OrderBy(e => e.IsAllDay ? 0 : 1)
            .ThenBy(e => e.Start)
            .ToList();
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
        var q = (query ?? "").Trim();
        var all = await _db.Connection.Table<LocalCalendarEvent>().ToListAsync().ConfigureAwait(false);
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
        string accountId = DefaultAccountId)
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
        EventsChanged?.Invoke();
        return ev;
    }

    public async Task UpdateEventAsync(LocalCalendarEvent updated)
    {
        await InitializeAsync().ConfigureAwait(false);
        if (updated.End < updated.Start) updated.End = updated.Start.AddHours(1);
        updated.UpdatedAt = DateTime.UtcNow;
        await _db.Connection.InsertOrReplaceAsync(updated).ConfigureAwait(false);
        EventsChanged?.Invoke();
    }

    public async Task DeleteEventAsync(string id)
    {
        await InitializeAsync().ConfigureAwait(false);
        await _db.Connection.DeleteAsync<LocalCalendarEvent>(id).ConfigureAwait(false);
        EventsChanged?.Invoke();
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
}
