using Daily.Models;
using Daily.Services;

namespace Daily.Linux.Services;

/// <summary>
/// Local-first SQLite calendar service reusing shared LocalCalendarAccount & LocalCalendarEvent entities.
/// Provides month/day queries and quick CRUD with zero startup egress.
/// </summary>
public sealed class LinuxCalendarService
{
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
        _initialized = true;
    }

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
                Id = "linux-local-calendar",
                UserId = CurrentUserId,
                AccountType = "Local",
                Email = "local@daily.linux",
                CustomName = "Personal (Local)",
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

    public async Task<List<LocalCalendarEvent>> GetEventsForMonthAsync(int year, int month)
    {
        await InitializeAsync().ConfigureAwait(false);
        var start = new DateTime(year, month, 1, 0, 0, 0, DateTimeKind.Local).AddDays(-7);
        var end = new DateTime(year, month, DateTime.DaysInMonth(year, month), 23, 59, 59, DateTimeKind.Local).AddDays(7);

        var all = await _db.Connection.Table<LocalCalendarEvent>()
            .ToListAsync()
            .ConfigureAwait(false);

        return all
            .Where(e => e.Start <= end && e.End >= start)
            .OrderBy(e => e.Start)
            .ToList();
    }

    public async Task<List<LocalCalendarEvent>> GetEventsForDayAsync(DateTime day)
    {
        await InitializeAsync().ConfigureAwait(false);
        var dayStart = day.Date;
        var dayEnd = dayStart.AddDays(1).AddTicks(-1);
        var all = await _db.Connection.Table<LocalCalendarEvent>()
            .ToListAsync()
            .ConfigureAwait(false);

        return all
            .Where(e => e.Start <= dayEnd && e.End >= dayStart)
            .OrderBy(e => e.IsAllDay ? 0 : 1)
            .ThenBy(e => e.Start)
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
        string accountId = "linux-local-calendar")
    {
        await InitializeAsync().ConfigureAwait(false);
        if (end < start) end = start.AddHours(1);

        var ev = new LocalCalendarEvent
        {
            Id = Guid.NewGuid().ToString("D"),
            AccountId = accountId,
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

    public async Task DeleteEventAsync(string id)
    {
        await InitializeAsync().ConfigureAwait(false);
        await _db.Connection.DeleteAsync<LocalCalendarEvent>(id).ConfigureAwait(false);
        EventsChanged?.Invoke();
    }
}
