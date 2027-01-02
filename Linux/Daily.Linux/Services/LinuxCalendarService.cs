using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Daily.Configuration;
using Daily.Models;
using Daily.Services;
using Daily.Services.Auth;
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

    /// <summary>Null = none (or default 15m for cloud), otherwise minutes before Start (0, 5, 15, 30, 60).</summary>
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
/// Unified upcoming schedule item combining Calendar events (local &amp; cloud) and open Tasks (Microsoft To Do &amp; local).
/// </summary>
public sealed record LinuxAgendaItem(
    string Id,
    string AccountId,
    string Title,
    string TimeLabel,
    string CountdownLabel,
    string ColorHex,
    bool IsTodo,
    bool IsAllDay,
    bool IsNow,
    bool IsHighPriority,
    DateTime SortTime,
    string SourceName,
    string? MeetingUrl);

/// <summary>
/// Upgraded multi-provider Calendar service for Daily.Linux (full WinUI parity + Linux extras):
/// - Direct cloud sync (zero Supabase egress for events/tasks) with Google Calendar v3,
///   Microsoft Graph (Outlook Calendar + bidirectional Microsoft To Do), and Yahoo CalDAV.
/// - Reuses synced encrypted `calendar_accounts` from Supabase (shared `EncryptionHelper` &amp; `Secrets`).
/// - Cloud CRUD with graceful read-only token notice (401/403 prompts Reconnect).
/// - Connect new / reconnect Google (loopback OAuth), Microsoft (PKCE deep-link), Yahoo (App Password),
///   plus Local, ICS URL, generic CalDAV, RFC 5545 .ics import/export, recurrence, and D-Bus reminders.
/// </summary>
public sealed class LinuxCalendarService
{
    public const string DefaultAccountId = "linux-local-calendar";
    public const string CosmosAccountId = "cosmos-observatory";
    private const string OccurrenceSeparator = "::occ::";
    private const string MicrosoftRedirectUri = "com.intellidream.daily.desktop://login-callback";

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(25) };
    private static readonly object SubsFileLock = new();
    private static readonly Regex MeetingUrlRegex = new(
        @"https?://(?:teams\.microsoft\.com/l/meetup-join|teams\.live\.com/meet|meet\.google\.com|[\w.-]*zoom\.us/j|[\w.-]*webex\.com/[^\s""<>)]+)[^\s""<>)]*",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static TaskCompletionSource<string>? _pendingMicrosoftOAuthTcs;

    private readonly IDatabaseService _db;
    private readonly Supabase.Client _supabase;
    private readonly SemaphoreSlim _syncLock = new(1, 1);
    private readonly ConcurrentDictionary<string, string> _accountSyncStatus = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, string> _cloudRemindedKeys = new(StringComparer.OrdinalIgnoreCase);
    private bool _initialized;
    private DateTime _lastCloudSyncUtc = DateTime.MinValue;
    private DateTime _lastExternalSyncUtc = DateTime.MinValue;

    public string? LastCloudNotice { get; private set; }
    public event Action? EventsChanged;

    public LinuxCalendarService(IDatabaseService db, Supabase.Client supabase)
    {
        _db = db;
        _supabase = supabase;
    }

    private string CurrentUserId => _supabase.Auth.CurrentUser?.Id ?? "local";
    private static string SubscriptionsPath => Path.Combine(LinuxStoragePaths.ConfigDir, "calendar_subscriptions.json");

    public static bool IsCloudAccountType(string? accountType) =>
        accountType is not null && (
            accountType.Equals("Google", StringComparison.OrdinalIgnoreCase) ||
            accountType.Equals("MicrosoftPersonal", StringComparison.OrdinalIgnoreCase) ||
            accountType.Equals("MicrosoftWork", StringComparison.OrdinalIgnoreCase) ||
            accountType.Equals("Yahoo", StringComparison.OrdinalIgnoreCase));

    public static string GetMasterEventId(LocalCalendarEvent ev)
    {
        var idx = ev.Id.IndexOf(OccurrenceSeparator, StringComparison.Ordinal);
        return idx > 0 ? ev.Id[..idx] : ev.Id;
    }

    public static string? ExtractMeetingUrl(string? location, string? description)
    {
        if (!string.IsNullOrWhiteSpace(location))
        {
            var m = MeetingUrlRegex.Match(location);
            if (m.Success) return m.Value.TrimEnd('.', ',', ';');
        }
        if (!string.IsNullOrWhiteSpace(description))
        {
            var m = MeetingUrlRegex.Match(description);
            if (m.Success) return m.Value.TrimEnd('.', ',', ';');
        }
        return null;
    }

    public string GetAccountSyncStatus(string accountId) =>
        _accountSyncStatus.TryGetValue(accountId, out var status) ? status : "";

    public static Guid GenerateDeterministicGuid(string input)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        var bytes = new byte[16];
        Array.Copy(hash, bytes, 16);
        bytes[6] = (byte)((bytes[6] & 0x0F) | 0x40);
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);
        return new Guid(bytes);
    }

    /// <summary>
    /// Completes a pending Microsoft Calendar OAuth PKCE callback routed through single-instance IPC.
    /// Returns true if the URI was consumed by Calendar OAuth.
    /// </summary>
    public static bool TryCompleteOAuthCallback(string rawUri)
    {
        var tcs = _pendingMicrosoftOAuthTcs;
        if (tcs == null || tcs.Task.IsCompleted) return false;
        if (!Uri.TryCreate(rawUri, UriKind.Absolute, out var uri)) return false;

        var query = uri.Query.TrimStart('?');
        foreach (var pair in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var kv = pair.Split('=', 2);
            if (kv.Length == 2 && kv[0].Equals("code", StringComparison.OrdinalIgnoreCase))
            {
                var code = Uri.UnescapeDataString(kv[1]);
                if (!string.IsNullOrWhiteSpace(code))
                {
                    tcs.TrySetResult(code);
                    return true;
                }
            }
            if (kv.Length == 2 && kv[0].Equals("error", StringComparison.OrdinalIgnoreCase))
            {
                tcs.TrySetException(new InvalidOperationException(Uri.UnescapeDataString(kv[1])));
                return true;
            }
        }
        return false;
    }

    public async Task InitializeAsync()
    {
        if (_initialized) return;
        await _db.InitializeAsync().ConfigureAwait(false);
        await _db.Connection.CreateTableAsync<LocalCalendarAccount>().ConfigureAwait(false);
        await _db.Connection.CreateTableAsync<LocalCalendarEvent>().ConfigureAwait(false);
        await _db.Connection.CreateTableAsync<LocalCalendarTodo>().ConfigureAwait(false);
        await _db.Connection.CreateTableAsync<LinuxCalendarEventMeta>().ConfigureAwait(false);

        // Hygiene: ensure non-cloud accounts never sit dirty waiting to push into Supabase
        try
        {
            var locals = await _db.Connection.Table<LocalCalendarAccount>()
                .Where(a => a.SyncedAt == null)
                .ToListAsync()
                .ConfigureAwait(false);
            foreach (var acc in locals)
            {
                if (!IsCloudAccountType(acc.AccountType))
                {
                    acc.SyncedAt = DateTime.UtcNow;
                    await _db.Connection.UpdateAsync(acc).ConfigureAwait(false);
                }
            }
        }
        catch { }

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

    // ── Accounts Management ───────────────────────────────────────────────────

    public async Task<List<LocalCalendarAccount>> GetAccountsAsync()
    {
        await InitializeAsync().ConfigureAwait(false);
        var accounts = await _db.Connection.Table<LocalCalendarAccount>()
            .Where(a => !a.IsDeleted)
            .OrderBy(a => a.DisplayOrder)
            .ToListAsync()
            .ConfigureAwait(false);

        foreach (var acc in accounts)
        {
            if (string.IsNullOrWhiteSpace(acc.IdentifiedName))
            {
                acc.IdentifiedName = DetermineIdentifiedName(acc.Email, acc.AccountType);
                await _db.Connection.UpdateAsync(acc).ConfigureAwait(false);
            }
        }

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
                IsActive = true,
                TokenExpiresAt = DateTime.UtcNow.AddYears(50),
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow,
                SyncedAt = DateTime.UtcNow // Never push local calendar to Supabase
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
            Color = NormalizeHexColor(colorHex, "#38BDF8"),
            DisplayOrder = existing.Count > 0 ? existing.Max(a => a.DisplayOrder) + 1 : 0,
            IsActive = true,
            TokenExpiresAt = DateTime.UtcNow.AddYears(50),
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
            SyncedAt = DateTime.UtcNow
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
            Color = NormalizeHexColor(colorHex, "#34D399"),
            DisplayOrder = existing.Count > 0 ? existing.Max(a => a.DisplayOrder) + 1 : 0,
            IsActive = true,
            TokenExpiresAt = DateTime.UtcNow.AddYears(50),
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
            SyncedAt = DateTime.UtcNow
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
        _accountSyncStatus[acc.Id] = err == null ? $"{imported} events" : ShortError(err);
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
        acc.SyncedAt = IsCloudAccountType(acc.AccountType) ? null : DateTime.UtcNow;
        await _db.Connection.UpdateAsync(acc).ConfigureAwait(false);
        EventsChanged?.Invoke();

        if (acc.IsActive && IsCloudAccountType(acc.AccountType))
        {
            _ = Task.Run(async () =>
            {
                await SyncSingleCloudAccountAsync(acc).ConfigureAwait(false);
                EventsChanged?.Invoke();
            });
        }
    }

    public async Task UpdateAccountCustomNameAsync(string accountId, string customName)
    {
        await InitializeAsync().ConfigureAwait(false);
        var acc = await _db.Connection.FindAsync<LocalCalendarAccount>(accountId).ConfigureAwait(false);
        if (acc == null) return;
        acc.CustomName = customName.Trim();
        acc.UpdatedAt = DateTime.UtcNow;
        acc.SyncedAt = IsCloudAccountType(acc.AccountType) ? null : DateTime.UtcNow;
        await _db.Connection.UpdateAsync(acc).ConfigureAwait(false);
        EventsChanged?.Invoke();
    }

    public async Task UpdateAccountColorAsync(string accountId, string hexColor)
    {
        await InitializeAsync().ConfigureAwait(false);
        var acc = await _db.Connection.FindAsync<LocalCalendarAccount>(accountId).ConfigureAwait(false);
        if (acc == null) return;
        var clean = NormalizeHexColor(hexColor, "#38BDF8");
        if (string.Equals(acc.Color, clean, StringComparison.OrdinalIgnoreCase)) return;

        acc.Color = clean;
        acc.UpdatedAt = DateTime.UtcNow;
        acc.SyncedAt = IsCloudAccountType(acc.AccountType) ? null : DateTime.UtcNow;
        await _db.Connection.UpdateAsync(acc).ConfigureAwait(false);

        await _db.Connection.RunInTransactionAsync(tran =>
        {
            foreach (var ev in tran.Table<LocalCalendarEvent>().Where(e => e.AccountId == accountId).ToList())
            {
                ev.Color = clean;
                tran.Update(ev);
            }
            foreach (var td in tran.Table<LocalCalendarTodo>().Where(t => t.AccountId == accountId).ToList())
            {
                td.Color = clean;
                tran.Update(td);
            }
        }).ConfigureAwait(false);

        EventsChanged?.Invoke();
    }

    public async Task MoveAccountOrderAsync(string accountId, int delta)
    {
        await InitializeAsync().ConfigureAwait(false);
        var accounts = await GetAccountsAsync().ConfigureAwait(false);
        var idx = accounts.FindIndex(a => string.Equals(a.Id, accountId, StringComparison.OrdinalIgnoreCase));
        if (idx < 0) return;
        var target = idx + delta;
        if (target < 0 || target >= accounts.Count) return;

        (accounts[idx], accounts[target]) = (accounts[target], accounts[idx]);
        for (int i = 0; i < accounts.Count; i++)
        {
            if (accounts[i].DisplayOrder != i)
            {
                accounts[i].DisplayOrder = i;
                accounts[i].UpdatedAt = DateTime.UtcNow;
                accounts[i].SyncedAt = IsCloudAccountType(accounts[i].AccountType) ? null : DateTime.UtcNow;
                await _db.Connection.UpdateAsync(accounts[i]).ConfigureAwait(false);
            }
        }
        EventsChanged?.Invoke();
    }

    public async Task DeleteAccountAsync(string id)
    {
        await InitializeAsync().ConfigureAwait(false);
        var acc = await _db.Connection.FindAsync<LocalCalendarAccount>(id).ConfigureAwait(false);
        if (acc == null) return;
        if (id == DefaultAccountId && !IsCloudAccountType(acc.AccountType)) return;

        if (IsCloudAccountType(acc.AccountType))
        {
            acc.IsDeleted = true;
            acc.UpdatedAt = DateTime.UtcNow;
            acc.SyncedAt = null; // Propagate disconnect to Supabase/Windows
            await _db.Connection.UpdateAsync(acc).ConfigureAwait(false);
        }
        else
        {
            await _db.Connection.DeleteAsync(acc).ConfigureAwait(false);
        }

        await _db.Connection.RunInTransactionAsync(tran =>
        {
            foreach (var ev in tran.Table<LocalCalendarEvent>().Where(e => e.AccountId == id).ToList())
            {
                try { tran.Delete<LinuxCalendarEventMeta>(ev.Id); } catch { }
                tran.Delete(ev);
            }
            tran.Table<LocalCalendarTodo>().Where(t => t.AccountId == id).Delete();
        }).ConfigureAwait(false);

        var subs = LoadSubscriptions();
        if (subs.RemoveAll(s => s.AccountId == id) > 0)
            SaveSubscriptions(subs);

        _accountSyncStatus.TryRemove(id, out _);
        EventsChanged?.Invoke();
    }

    // ── Cloud OAuth & App Password Account Linking ────────────────────────────

    public async Task<(bool Ok, string Message, LocalCalendarAccount? Account)> ConnectGoogleAccountAsync(CancellationToken ct = default)
    {
        HttpListener? listener = null;
        try
        {
            var port = GetUnusedLoopbackPort();
            var redirectUri = $"http://localhost:{port}/";
            var state = Guid.NewGuid().ToString("N");

            listener = new HttpListener();
            listener.Prefixes.Add(redirectUri);
            listener.Start();

            var scopes = "https://www.googleapis.com/auth/calendar https://www.googleapis.com/auth/tasks";
            var authUrl = $"https://accounts.google.com/o/oauth2/v2/auth" +
                          $"?client_id={Uri.EscapeDataString(Secrets.WindowsClientId)}" +
                          $"&redirect_uri={Uri.EscapeDataString(redirectUri)}" +
                          $"&response_type=code" +
                          $"&scope={Uri.EscapeDataString(scopes)}" +
                          $"&access_type=offline&prompt=consent%20select_account&state={state}";

            OpenUrlInBrowser(authUrl);

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(TimeSpan.FromMinutes(2));

            var contextTask = listener.GetContextAsync();
            var done = await Task.WhenAny(contextTask, Task.Delay(Timeout.Infinite, timeoutCts.Token)).ConfigureAwait(false);
            if (done != contextTask)
                return (false, "Google OAuth timed out.", null);

            var ctx = await contextTask.ConfigureAwait(false);
            var code = ctx.Request.QueryString["code"];
            var html = "<html><body style='font-family:sans-serif;text-align:center;padding-top:60px;background:#07101e;color:#e2e8f0;'><h1>Google Calendar Connected!</h1><p>You can close this tab and return to DayOne Daily.</p></body></html>";
            var buf = Encoding.UTF8.GetBytes(html);
            ctx.Response.ContentLength64 = buf.Length;
            ctx.Response.ContentType = "text/html; charset=utf-8";
            await ctx.Response.OutputStream.WriteAsync(buf, ct).ConfigureAwait(false);
            ctx.Response.OutputStream.Close();

            if (string.IsNullOrWhiteSpace(code))
                return (false, "Authorization code missing.", null);

            var content = new FormUrlEncodedContent(
            [
                new("client_id", Secrets.WindowsClientId),
                new("client_secret", Secrets.WindowsClientSecret),
                new("code", code),
                new("redirect_uri", redirectUri),
                new("grant_type", "authorization_code")
            ]);

            using var tokenResp = await Http.PostAsync("https://oauth2.googleapis.com/token", content, ct).ConfigureAwait(false);
            if (!tokenResp.IsSuccessStatusCode)
            {
                var err = await tokenResp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                return (false, $"Google token exchange failed: HTTP {(int)tokenResp.StatusCode}", null);
            }

            using var doc = JsonDocument.Parse(await tokenResp.Content.ReadAsStringAsync(ct).ConfigureAwait(false));
            var root = doc.RootElement;
            var accessToken = root.GetProperty("access_token").GetString() ?? "";
            var refreshToken = root.TryGetProperty("refresh_token", out var rt) ? rt.GetString() ?? "" : "";
            var expiresIn = root.TryGetProperty("expires_in", out var exp) ? exp.GetInt32() : 3600;

            var email = "Google Calendar";
            using (var calReq = new HttpRequestMessage(HttpMethod.Get, "https://www.googleapis.com/calendar/v3/calendars/primary"))
            {
                calReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
                using var calResp = await Http.SendAsync(calReq, ct).ConfigureAwait(false);
                if (calResp.IsSuccessStatusCode)
                {
                    using var calDoc = JsonDocument.Parse(await calResp.Content.ReadAsStringAsync(ct).ConfigureAwait(false));
                    if (calDoc.RootElement.TryGetProperty("id", out var idEl))
                        email = idEl.GetString() ?? email;
                }
            }

            var acc = await UpsertCloudAccountAsync("Google", email, "Google", accessToken, refreshToken, expiresIn, "#EA4335").ConfigureAwait(false);
            await SyncSingleCloudAccountAsync(acc).ConfigureAwait(false);
            EventsChanged?.Invoke();
            return (true, $"Connected {email}", acc);
        }
        catch (Exception ex)
        {
            return (false, $"Google connect failed: {ex.Message}", null);
        }
        finally
        {
            try { listener?.Close(); } catch { }
        }
    }

    public async Task<(bool Ok, string Message, LocalCalendarAccount? Account)> ConnectMicrosoftAccountAsync(CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(Secrets.MicrosoftClientId))
            return (false, "MicrosoftClientId not configured.", null);

        var verifier = GenerateCodeVerifier();
        var challenge = GenerateCodeChallenge(verifier);
        var tcs = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pendingMicrosoftOAuthTcs = tcs;

        try
        {
            var scopes = "offline_access https://graph.microsoft.com/User.Read https://graph.microsoft.com/Calendars.ReadWrite https://graph.microsoft.com/Tasks.ReadWrite";
            var authUrl = $"https://login.microsoftonline.com/common/oauth2/v2.0/authorize" +
                          $"?client_id={Uri.EscapeDataString(Secrets.MicrosoftClientId)}" +
                          $"&response_type=code" +
                          $"&redirect_uri={Uri.EscapeDataString(MicrosoftRedirectUri)}" +
                          $"&response_mode=query" +
                          $"&scope={Uri.EscapeDataString(scopes)}" +
                          $"&prompt=select_account" +
                          $"&code_challenge={Uri.EscapeDataString(challenge)}" +
                          $"&code_challenge_method=S256";

            OpenUrlInBrowser(authUrl);

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(TimeSpan.FromMinutes(2));

            var done = await Task.WhenAny(tcs.Task, Task.Delay(Timeout.Infinite, timeoutCts.Token)).ConfigureAwait(false);
            if (done != tcs.Task)
                return (false, "Microsoft OAuth timed out.", null);

            var code = await tcs.Task.ConfigureAwait(false);

            var content = new FormUrlEncodedContent(
            [
                new("client_id", Secrets.MicrosoftClientId),
                new("code", code),
                new("redirect_uri", MicrosoftRedirectUri),
                new("grant_type", "authorization_code"),
                new("code_verifier", verifier)
            ]);

            using var tokenResp = await Http.PostAsync("https://login.microsoftonline.com/common/oauth2/v2.0/token", content, ct).ConfigureAwait(false);
            if (!tokenResp.IsSuccessStatusCode)
                return (false, $"Microsoft token exchange failed: HTTP {(int)tokenResp.StatusCode}", null);

            using var doc = JsonDocument.Parse(await tokenResp.Content.ReadAsStringAsync(ct).ConfigureAwait(false));
            var root = doc.RootElement;
            var accessToken = root.GetProperty("access_token").GetString() ?? "";
            var refreshToken = root.TryGetProperty("refresh_token", out var rt) ? rt.GetString() ?? "" : "";
            var expiresIn = root.TryGetProperty("expires_in", out var exp) ? exp.GetInt32() : 3600;

            var email = "Outlook Calendar";
            using (var meReq = new HttpRequestMessage(HttpMethod.Get, "https://graph.microsoft.com/v1.0/me"))
            {
                meReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
                using var meResp = await Http.SendAsync(meReq, ct).ConfigureAwait(false);
                if (meResp.IsSuccessStatusCode)
                {
                    using var meDoc = JsonDocument.Parse(await meResp.Content.ReadAsStringAsync(ct).ConfigureAwait(false));
                    var mr = meDoc.RootElement;
                    if (mr.TryGetProperty("mail", out var m) && !string.IsNullOrWhiteSpace(m.GetString()))
                        email = m.GetString()!;
                    else if (mr.TryGetProperty("userPrincipalName", out var upn) && !string.IsNullOrWhiteSpace(upn.GetString()))
                        email = upn.GetString()!;
                }
            }

            if (email == "Outlook Calendar" || string.IsNullOrWhiteSpace(email))
            {
                using var calReq = new HttpRequestMessage(HttpMethod.Get, "https://graph.microsoft.com/v1.0/me/calendar");
                calReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
                using var calResp = await Http.SendAsync(calReq, ct).ConfigureAwait(false);
                if (calResp.IsSuccessStatusCode)
                {
                    using var calDoc = JsonDocument.Parse(await calResp.Content.ReadAsStringAsync(ct).ConfigureAwait(false));
                    if (calDoc.RootElement.TryGetProperty("owner", out var owner) && owner.TryGetProperty("address", out var addr))
                        email = addr.GetString() ?? email;
                }
            }

            var acc = await UpsertCloudAccountAsync("MicrosoftPersonal", email, "", accessToken, refreshToken, expiresIn, "#0078D4").ConfigureAwait(false);
            await SyncSingleCloudAccountAsync(acc).ConfigureAwait(false);
            EventsChanged?.Invoke();
            return (true, $"Connected {email}", acc);
        }
        catch (Exception ex)
        {
            return (false, $"Microsoft connect failed: {ex.Message}", null);
        }
        finally
        {
            if (ReferenceEquals(_pendingMicrosoftOAuthTcs, tcs))
                _pendingMicrosoftOAuthTcs = null;
        }
    }

    public async Task<(bool Ok, string Message, LocalCalendarAccount? Account)> ConnectYahooAccountAsync(
        string email,
        string appPassword,
        string customName,
        string colorHex,
        CancellationToken ct = default)
    {
        var cleanEmail = email.Trim();
        var cleanPwd = appPassword.Replace(" ", "").Trim();
        if (string.IsNullOrWhiteSpace(cleanEmail) || string.IsNullOrWhiteSpace(cleanPwd))
            return (false, "Enter Yahoo email and App Password.", null);

        try
        {
            // Validate credentials with CalDAV PROPFIND
            using var req = new HttpRequestMessage(new HttpMethod("PROPFIND"), $"https://caldav.calendar.yahoo.com/dav/{cleanEmail}/Calendar");
            req.Headers.TryAddWithoutValidation("Depth", "0");
            req.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{cleanEmail}:{cleanPwd}")));
            req.Content = new StringContent("<d:propfind xmlns:d=\"DAV:\"><d:prop></d:prop></d:propfind>", Encoding.UTF8, "text/xml");
            using var resp = await Http.SendAsync(req, ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
                return (false, $"Yahoo rejected login (HTTP {(int)resp.StatusCode}). Use an App Password.", null);

            var acc = await UpsertCloudAccountAsync("Yahoo", cleanEmail, customName, cleanPwd, "", 60 * 60 * 24 * 365 * 5, string.IsNullOrWhiteSpace(colorHex) ? "#7C3AED" : colorHex).ConfigureAwait(false);
            await SyncSingleCloudAccountAsync(acc).ConfigureAwait(false);
            EventsChanged?.Invoke();
            return (true, $"Connected {cleanEmail}", acc);
        }
        catch (Exception ex)
        {
            return (false, $"Yahoo connect failed: {ex.Message}", null);
        }
    }

    private async Task<LocalCalendarAccount> UpsertCloudAccountAsync(
        string accountType,
        string email,
        string customName,
        string accessTokenPlain,
        string refreshTokenPlain,
        int expiresInSeconds,
        string defaultColor)
    {
        await InitializeAsync().ConfigureAwait(false);
        var userId = CurrentUserId;
        var existingAll = await GetAccountsAsync().ConfigureAwait(false);
        var existingByEmail = existingAll.FirstOrDefault(a =>
            a.AccountType.Equals(accountType, StringComparison.OrdinalIgnoreCase) &&
            a.Email.Equals(email, StringComparison.OrdinalIgnoreCase));

        var id = existingByEmail?.Id ?? GenerateDeterministicGuid($"{userId}_{accountType}_{email}").ToString("D").ToLowerInvariant();
        var acc = existingByEmail ?? new LocalCalendarAccount
        {
            Id = id,
            UserId = userId,
            AccountType = accountType,
            Email = email,
            CustomName = string.IsNullOrWhiteSpace(customName) ? email.Split('@')[0].ToUpperInvariant() : customName.Trim(),
            IdentifiedName = DetermineIdentifiedName(email, accountType),
            Color = NormalizeHexColor(defaultColor, "#38BDF8"),
            DisplayOrder = existingAll.Count > 0 ? existingAll.Max(a => a.DisplayOrder) + 1 : 0,
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };

        acc.UserId = userId;
        acc.AccessToken = EncryptionHelper.Encrypt(accessTokenPlain, userId);
        if (!string.IsNullOrEmpty(refreshTokenPlain))
            acc.RefreshToken = EncryptionHelper.Encrypt(refreshTokenPlain, userId);
        acc.TokenExpiresAt = DateTime.UtcNow.AddSeconds(Math.Max(60, expiresInSeconds));
        acc.IsActive = true;
        acc.IsDeleted = false;
        acc.UpdatedAt = DateTime.UtcNow;
        acc.SyncedAt = null; // Push refreshed/connected tokens to Supabase
        if (string.IsNullOrWhiteSpace(acc.IdentifiedName))
            acc.IdentifiedName = DetermineIdentifiedName(email, accountType);
        if (!string.IsNullOrWhiteSpace(customName) && existingByEmail == null)
            acc.CustomName = customName.Trim();

        await _db.Connection.InsertOrReplaceAsync(acc).ConfigureAwait(false);
        return acc;
    }

    // ── Multi-Provider Cloud Sync (Zero Supabase Egress for Events/Todos) ─────

    public async Task<(int SyncedAccounts, int TotalEvents, int TotalTodos, List<string> Errors)> SyncAllCalendarsAsync(bool force = false)
    {
        await InitializeAsync().ConfigureAwait(false);
        if (!force && (DateTime.UtcNow - _lastCloudSyncUtc) < TimeSpan.FromMinutes(15))
            return (0, 0, 0, []);

        if (!await _syncLock.WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false))
            return (0, 0, 0, []);

        try
        {
            _lastCloudSyncUtc = DateTime.UtcNow;
            var accounts = (await GetAccountsAsync().ConfigureAwait(false))
                .Where(a => a.IsActive && !a.IsDeleted)
                .ToList();

            var cloudAccounts = accounts.Where(a => IsCloudAccountType(a.AccountType)).ToList();
            int synced = 0, totalEv = 0, totalTd = 0;
            var errors = new List<string>();

            var tasks = cloudAccounts.Select(async acc =>
            {
                var res = await SyncSingleCloudAccountAsync(acc).ConfigureAwait(false);
                return (acc, res);
            });
            var results = await Task.WhenAll(tasks).ConfigureAwait(false);

            foreach (var (acc, res) in results)
            {
                if (res.Error == null)
                {
                    synced++;
                    totalEv += res.Events;
                    totalTd += res.Todos;
                }
                else
                {
                    errors.Add($"{DisplayNameForAccount(acc)}: {res.Error}");
                }
            }

            var (extSynced, extEv, extErrs) = await SyncExternalCalendarsAsync(force).ConfigureAwait(false);
            synced += extSynced;
            totalEv += extEv;
            errors.AddRange(extErrs);

            if (synced > 0 || cloudAccounts.Count > 0)
                EventsChanged?.Invoke();

            Console.Error.WriteLine($"[LinuxCalendar] SyncAll done: accounts={synced}/{cloudAccounts.Count}, events={totalEv}, todos={totalTd}, errors={errors.Count}");
            return (synced, totalEv, totalTd, errors);
        }
        finally
        {
            _syncLock.Release();
        }
    }

    private async Task<(int Events, int Todos, string? Error)> SyncSingleCloudAccountAsync(LocalCalendarAccount account)
    {
        try
        {
            await RefreshTokenIfNeededAsync(account).ConfigureAwait(false);

            (int Events, int Todos) res;
            if (account.AccountType.Equals("Google", StringComparison.OrdinalIgnoreCase))
            {
                var evCount = await SyncGoogleCalendarAsync(account).ConfigureAwait(false);
                res = (evCount, 0);
            }
            else if (account.AccountType.Equals("MicrosoftPersonal", StringComparison.OrdinalIgnoreCase) ||
                     account.AccountType.Equals("MicrosoftWork", StringComparison.OrdinalIgnoreCase))
            {
                res = await SyncMicrosoftCalendarAndTodosAsync(account).ConfigureAwait(false);
            }
            else if (account.AccountType.Equals("Yahoo", StringComparison.OrdinalIgnoreCase))
            {
                var evCount = await SyncYahooCalendarAsync(account).ConfigureAwait(false);
                res = (evCount, 0);
            }
            else
            {
                return (0, 0, null);
            }

            _accountSyncStatus[account.Id] = res.Todos > 0
                ? $"{res.Events} event{(res.Events == 1 ? "" : "s")} · {res.Todos} task{(res.Todos == 1 ? "" : "s")}"
                : $"{res.Events} event{(res.Events == 1 ? "" : "s")}";
            return (res.Events, res.Todos, null);
        }
        catch (Exception ex)
        {
            var shortErr = ShortError(ex.Message);
            _accountSyncStatus[account.Id] = shortErr;
            Console.Error.WriteLine($"[LinuxCalendar] Sync failed for {account.AccountType}/{account.Email}: {ex.Message}");
            return (0, 0, shortErr);
        }
    }

    private async Task RefreshTokenIfNeededAsync(LocalCalendarAccount account)
    {
        if (account.AccountType.Equals("Yahoo", StringComparison.OrdinalIgnoreCase) && string.IsNullOrEmpty(account.RefreshToken))
            return;

        if (DateTime.UtcNow.AddMinutes(5) < account.TokenExpiresAt.ToUniversalTime())
            return;

        var decryptedRefresh = EncryptionHelper.Decrypt(account.RefreshToken, account.UserId);
        if (string.IsNullOrWhiteSpace(decryptedRefresh))
            return;

        if (account.AccountType.Equals("Google", StringComparison.OrdinalIgnoreCase))
        {
            var content = new FormUrlEncodedContent(
            [
                new("client_id", Secrets.WindowsClientId),
                new("client_secret", Secrets.WindowsClientSecret),
                new("grant_type", "refresh_token"),
                new("refresh_token", decryptedRefresh)
            ]);
            using var resp = await Http.PostAsync("https://oauth2.googleapis.com/token", content).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
                throw new InvalidOperationException($"Google token refresh HTTP {(int)resp.StatusCode} — reconnect account");
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync().ConfigureAwait(false));
            var root = doc.RootElement;
            var newAccess = root.GetProperty("access_token").GetString() ?? "";
            var expiresIn = root.GetProperty("expires_in").GetInt32();
            account.AccessToken = EncryptionHelper.Encrypt(newAccess, account.UserId);
            if (root.TryGetProperty("refresh_token", out var rt) && !string.IsNullOrEmpty(rt.GetString()))
                account.RefreshToken = EncryptionHelper.Encrypt(rt.GetString()!, account.UserId);
            account.TokenExpiresAt = DateTime.UtcNow.AddSeconds(expiresIn);
            account.UpdatedAt = DateTime.UtcNow;
            account.SyncedAt = null;
            await _db.Connection.UpdateAsync(account).ConfigureAwait(false);
        }
        else if (account.AccountType.Equals("MicrosoftPersonal", StringComparison.OrdinalIgnoreCase) ||
                 account.AccountType.Equals("MicrosoftWork", StringComparison.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(Secrets.MicrosoftClientId))
                throw new InvalidOperationException("MicrosoftClientId missing");

            var content = new FormUrlEncodedContent(
            [
                new("client_id", Secrets.MicrosoftClientId),
                new("grant_type", "refresh_token"),
                new("refresh_token", decryptedRefresh),
                new("redirect_uri", MicrosoftRedirectUri)
            ]);
            using var resp = await Http.PostAsync("https://login.microsoftonline.com/common/oauth2/v2.0/token", content).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
                throw new InvalidOperationException($"Microsoft token refresh HTTP {(int)resp.StatusCode} — reconnect account");
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync().ConfigureAwait(false));
            var root = doc.RootElement;
            var newAccess = root.GetProperty("access_token").GetString() ?? "";
            if (root.TryGetProperty("refresh_token", out var rt) && !string.IsNullOrEmpty(rt.GetString()))
                account.RefreshToken = EncryptionHelper.Encrypt(rt.GetString()!, account.UserId);
            account.AccessToken = EncryptionHelper.Encrypt(newAccess, account.UserId);
            account.TokenExpiresAt = DateTime.UtcNow.AddSeconds(root.GetProperty("expires_in").GetInt32());
            account.UpdatedAt = DateTime.UtcNow;
            account.SyncedAt = null;
            await _db.Connection.UpdateAsync(account).ConfigureAwait(false);
        }
        else if (account.AccountType.Equals("Yahoo", StringComparison.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(Secrets.YahooClientId) || string.IsNullOrWhiteSpace(Secrets.YahooClientSecret))
                return;

            var redirectUri = string.IsNullOrEmpty(Secrets.YahooRedirectUri) ? "https://localhost:50389/" : Secrets.YahooRedirectUri;
            var content = new FormUrlEncodedContent(
            [
                new("grant_type", "refresh_token"),
                new("refresh_token", decryptedRefresh),
                new("redirect_uri", redirectUri)
            ]);
            using var req = new HttpRequestMessage(HttpMethod.Post, "https://api.login.yahoo.com/oauth2/get_token") { Content = content };
            req.Headers.Authorization = new AuthenticationHeaderValue("Basic",
                Convert.ToBase64String(Encoding.UTF8.GetBytes($"{Secrets.YahooClientId}:{Secrets.YahooClientSecret}")));
            using var resp = await Http.SendAsync(req).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
                throw new InvalidOperationException($"Yahoo token refresh HTTP {(int)resp.StatusCode}");
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync().ConfigureAwait(false));
            var root = doc.RootElement;
            account.AccessToken = EncryptionHelper.Encrypt(root.GetProperty("access_token").GetString() ?? "", account.UserId);
            if (root.TryGetProperty("refresh_token", out var rt) && !string.IsNullOrEmpty(rt.GetString()))
                account.RefreshToken = EncryptionHelper.Encrypt(rt.GetString()!, account.UserId);
            account.TokenExpiresAt = DateTime.UtcNow.AddSeconds(root.GetProperty("expires_in").GetInt32());
            account.UpdatedAt = DateTime.UtcNow;
            account.SyncedAt = null;
            await _db.Connection.UpdateAsync(account).ConfigureAwait(false);
        }
    }

    private async Task<int> SyncGoogleCalendarAsync(LocalCalendarAccount account)
    {
        var timeMin = DateTime.UtcNow.AddDays(-30).ToString("yyyy-MM-ddTHH:mm:ssZ");
        var timeMax = DateTime.UtcNow.AddDays(90).ToString("yyyy-MM-ddTHH:mm:ssZ");
        var url = $"https://www.googleapis.com/calendar/v3/calendars/primary/events?timeMin={Uri.EscapeDataString(timeMin)}&timeMax={Uri.EscapeDataString(timeMax)}&singleEvents=true&maxResults=250";

        var accessToken = EncryptionHelper.Decrypt(account.AccessToken, account.UserId);
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var resp = await Http.SendAsync(req).ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode)
            throw new InvalidOperationException($"Google HTTP {(int)resp.StatusCode}");

        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync().ConfigureAwait(false));
        var parsed = new List<LocalCalendarEvent>();
        if (doc.RootElement.TryGetProperty("items", out var items))
        {
            foreach (var item in items.EnumerateArray())
            {
                if (item.TryGetProperty("status", out var statusEl) && string.Equals(statusEl.GetString(), "cancelled", StringComparison.OrdinalIgnoreCase))
                    continue;

                var evId = item.TryGetProperty("id", out var idEl) ? idEl.GetString() ?? Guid.NewGuid().ToString("N") : Guid.NewGuid().ToString("N");
                var title = item.TryGetProperty("summary", out var s) ? s.GetString() ?? "(Untitled)" : "(Untitled)";
                var desc = item.TryGetProperty("description", out var d) ? d.GetString() ?? "" : "";
                var location = item.TryGetProperty("location", out var l) ? l.GetString() ?? "" : "";
                if (item.TryGetProperty("hangoutLink", out var hl) && !string.IsNullOrWhiteSpace(hl.GetString()) && !desc.Contains(hl.GetString()!, StringComparison.OrdinalIgnoreCase))
                    desc = string.IsNullOrWhiteSpace(desc) ? hl.GetString()! : $"{desc}\n{hl.GetString()}";

                DateTime start = DateTime.Now;
                DateTime end = DateTime.Now.AddHours(1);
                bool isAllDay = false;

                if (item.TryGetProperty("start", out var startEl))
                {
                    if (startEl.TryGetProperty("dateTime", out var dt) && DateTimeOffset.TryParse(dt.GetString(), out var dto))
                        start = dto.LocalDateTime;
                    else if (startEl.TryGetProperty("date", out var dOnly) && DateTime.TryParse(dOnly.GetString(), out var dVal))
                    { start = DateTime.SpecifyKind(dVal.Date, DateTimeKind.Local); isAllDay = true; }
                }

                if (item.TryGetProperty("end", out var endEl))
                {
                    if (endEl.TryGetProperty("dateTime", out var dt) && DateTimeOffset.TryParse(dt.GetString(), out var dto))
                        end = dto.LocalDateTime;
                    else if (endEl.TryGetProperty("date", out var dOnly) && DateTime.TryParse(dOnly.GetString(), out var dVal))
                        end = DateTime.SpecifyKind(dVal.Date, DateTimeKind.Local);
                }

                if (isAllDay && end.Date > start.Date && end.TimeOfDay == TimeSpan.Zero)
                    end = end.Date.AddSeconds(-1);
                if (end < start)
                    end = isAllDay ? start.Date.AddHours(23).AddMinutes(59) : start.AddHours(1);

                parsed.Add(new LocalCalendarEvent
                {
                    Id = GenerateDeterministicGuid($"gcal:{account.Id}:{evId}").ToString("D").ToLowerInvariant(),
                    AccountId = account.Id,
                    UserId = account.UserId,
                    ProviderEventId = evId,
                    Title = title,
                    Description = StripBasicHtml(desc),
                    Start = start,
                    End = end,
                    IsAllDay = isAllDay,
                    Location = location,
                    Color = account.Color,
                    UpdatedAt = DateTime.UtcNow
                });
            }
        }

        await _db.Connection.RunInTransactionAsync(tran =>
        {
            tran.Table<LocalCalendarEvent>().Where(x => x.AccountId == account.Id).Delete();
            foreach (var ev in parsed) tran.InsertOrReplace(ev);
        }).ConfigureAwait(false);
        return parsed.Count;
    }

    private async Task<(int Events, int Todos)> SyncMicrosoftCalendarAndTodosAsync(LocalCalendarAccount account)
    {
        var accessToken = EncryptionHelper.Decrypt(account.AccessToken, account.UserId);

        // 1. Calendar View (expanded recurrence)
        var startStr = DateTime.UtcNow.AddDays(-30).ToString("yyyy-MM-ddTHH:mm:ssZ");
        var endStr = DateTime.UtcNow.AddDays(90).ToString("yyyy-MM-ddTHH:mm:ssZ");
        var url = $"https://graph.microsoft.com/v1.0/me/calendarView?startDateTime={Uri.EscapeDataString(startStr)}&endDateTime={Uri.EscapeDataString(endStr)}&$top=250";

        int evCount = 0;
        using (var req = new HttpRequestMessage(HttpMethod.Get, url))
        {
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            req.Headers.Add("Prefer", "outlook.timezone=\"UTC\"");
            using var resp = await Http.SendAsync(req).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
                throw new InvalidOperationException($"Graph Calendar HTTP {(int)resp.StatusCode}");

            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync().ConfigureAwait(false));
            var eventsBatch = new List<LocalCalendarEvent>();
            if (doc.RootElement.TryGetProperty("value", out var events))
            {
                foreach (var ev in events.EnumerateArray())
                {
                    var evId = ev.TryGetProperty("id", out var idEl) ? idEl.GetString() ?? Guid.NewGuid().ToString("N") : Guid.NewGuid().ToString("N");
                    var title = ev.TryGetProperty("subject", out var s) ? s.GetString() ?? "(Untitled)" : "(Untitled)";
                    var desc = ev.TryGetProperty("bodyPreview", out var bp) ? bp.GetString() ?? "" : "";
                    var loc = ev.TryGetProperty("location", out var locObj) && locObj.TryGetProperty("displayName", out var dn)
                        ? dn.GetString() ?? "" : "";

                    if (ev.TryGetProperty("onlineMeeting", out var om) && om.ValueKind == JsonValueKind.Object && om.TryGetProperty("joinUrl", out var ju) && !string.IsNullOrWhiteSpace(ju.GetString()))
                    {
                        var joinUrl = ju.GetString()!;
                        if (!desc.Contains(joinUrl, StringComparison.OrdinalIgnoreCase))
                            desc = string.IsNullOrWhiteSpace(desc) ? joinUrl : $"{desc}\n{joinUrl}";
                    }
                    else if (ev.TryGetProperty("onlineMeetingUrl", out var omu) && !string.IsNullOrWhiteSpace(omu.GetString()))
                    {
                        var joinUrl = omu.GetString()!;
                        if (!desc.Contains(joinUrl, StringComparison.OrdinalIgnoreCase))
                            desc = string.IsNullOrWhiteSpace(desc) ? joinUrl : $"{desc}\n{joinUrl}";
                    }

                    bool isAllDay = ev.TryGetProperty("isAllDay", out var ad) && ad.GetBoolean();
                    DateTime start = ParseGraphDateTime(ev, "start", isAllDay);
                    DateTime end = ParseGraphDateTime(ev, "end", isAllDay);
                    if (isAllDay && end.Date > start.Date && end.TimeOfDay == TimeSpan.Zero)
                        end = end.Date.AddSeconds(-1);
                    if (end < start)
                        end = isAllDay ? start.Date.AddHours(23).AddMinutes(59) : start.AddHours(1);

                    eventsBatch.Add(new LocalCalendarEvent
                    {
                        Id = GenerateDeterministicGuid($"mscal:{account.Id}:{evId}").ToString("D").ToLowerInvariant(),
                        AccountId = account.Id,
                        UserId = account.UserId,
                        ProviderEventId = evId,
                        Title = title,
                        Description = desc.Trim(),
                        Start = start,
                        End = end,
                        IsAllDay = isAllDay,
                        Location = loc,
                        Color = account.Color,
                        UpdatedAt = DateTime.UtcNow
                    });
                }
            }

            await _db.Connection.RunInTransactionAsync(tran =>
            {
                tran.Table<LocalCalendarEvent>().Where(x => x.AccountId == account.Id).Delete();
                foreach (var ev in eventsBatch) tran.InsertOrReplace(ev);
            }).ConfigureAwait(false);
            evCount = eventsBatch.Count;
        }

        // 2. Microsoft To Do Lists & Tasks
        int todoCount = 0;
        try
        {
            using var listReq = new HttpRequestMessage(HttpMethod.Get, "https://graph.microsoft.com/v1.0/me/todo/lists");
            listReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            using var listResp = await Http.SendAsync(listReq).ConfigureAwait(false);
            if (listResp.IsSuccessStatusCode)
            {
                using var listDoc = JsonDocument.Parse(await listResp.Content.ReadAsStringAsync().ConfigureAwait(false));
                var todosBatch = new List<LocalCalendarTodo>();
                if (listDoc.RootElement.TryGetProperty("value", out var lists))
                {
                    foreach (var list in lists.EnumerateArray())
                    {
                        var listId = list.GetProperty("id").GetString();
                        if (string.IsNullOrWhiteSpace(listId)) continue;

                        using var taskReq = new HttpRequestMessage(HttpMethod.Get, $"https://graph.microsoft.com/v1.0/me/todo/lists/{listId}/tasks?$top=100");
                        taskReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
                        using var taskResp = await Http.SendAsync(taskReq).ConfigureAwait(false);
                        if (!taskResp.IsSuccessStatusCode) continue;

                        using var taskDoc = JsonDocument.Parse(await taskResp.Content.ReadAsStringAsync().ConfigureAwait(false));
                        if (!taskDoc.RootElement.TryGetProperty("value", out var tasks)) continue;

                        foreach (var task in tasks.EnumerateArray())
                        {
                            var taskId = task.GetProperty("id").GetString() ?? "";
                            var title = task.TryGetProperty("title", out var tEl) ? tEl.GetString() ?? "Untitled Task" : "Untitled Task";
                            var notes = task.TryGetProperty("body", out var bObj) && bObj.ValueKind == JsonValueKind.Object && bObj.TryGetProperty("content", out var cEl)
                                ? cEl.GetString() ?? "" : "";

                            DateTime? due = null;
                            if (task.TryGetProperty("dueDateTime", out var dueObj) && dueObj.ValueKind == JsonValueKind.Object && dueObj.TryGetProperty("dateTime", out var dueDt))
                            {
                                if (DateTime.TryParse(dueDt.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var parsedDue))
                                    due = parsedDue.ToLocalTime();
                            }

                            var status = task.TryGetProperty("status", out var stEl) ? stEl.GetString() ?? "notStarted" : "notStarted";
                            var isCompleted = status.Equals("completed", StringComparison.OrdinalIgnoreCase);

                            DateTime? compDate = null;
                            if (task.TryGetProperty("completedDateTime", out var compObj) && compObj.ValueKind == JsonValueKind.Object && compObj.TryGetProperty("dateTime", out var compDt))
                            {
                                if (DateTime.TryParse(compDt.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var pc))
                                    compDate = pc.ToLocalTime();
                            }

                            var imp = task.TryGetProperty("importance", out var impEl) ? impEl.GetString() ?? "normal" : "normal";

                            todosBatch.Add(new LocalCalendarTodo
                            {
                                Id = GenerateDeterministicGuid($"mstodo:{account.Id}:{listId}:{taskId}").ToString("D").ToLowerInvariant(),
                                AccountId = account.Id,
                                UserId = account.UserId,
                                ProviderTodoId = $"{listId}|{taskId}",
                                Title = title,
                                Notes = StripBasicHtml(notes),
                                DueDate = due,
                                CompletedDate = compDate,
                                IsCompleted = isCompleted,
                                Importance = imp,
                                Color = account.Color,
                                UpdatedAt = DateTime.UtcNow
                            });
                        }
                    }
                }

                await _db.Connection.RunInTransactionAsync(tran =>
                {
                    tran.Table<LocalCalendarTodo>().Where(x => x.AccountId == account.Id).Delete();
                    foreach (var td in todosBatch) tran.InsertOrReplace(td);
                }).ConfigureAwait(false);
                todoCount = todosBatch.Count;
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[LinuxCalendar] MS ToDo sync warning for {account.Email}: {ex.Message}");
        }

        return (evCount, todoCount);
    }

    private static DateTime ParseGraphDateTime(JsonElement ev, string propName, bool isAllDay)
    {
        if (!ev.TryGetProperty(propName, out var el) || el.ValueKind != JsonValueKind.Object)
            return DateTime.Now;
        var dtStr = el.TryGetProperty("dateTime", out var dt) ? dt.GetString() : null;
        if (string.IsNullOrWhiteSpace(dtStr)) return DateTime.Now;

        if (isAllDay && DateTime.TryParse(dtStr, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dateOnly))
            return DateTime.SpecifyKind(dateOnly, DateTimeKind.Local);

        var zoneStr = el.TryGetProperty("timeZone", out var tzEl) ? tzEl.GetString() ?? "UTC" : "UTC";
        if (zoneStr.Equals("UTC", StringComparison.OrdinalIgnoreCase) || zoneStr.Equals("Coordinated Universal Time", StringComparison.OrdinalIgnoreCase))
        {
            if (DateTime.TryParse(dtStr, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var utc))
                return utc.ToLocalTime();
        }
        if (DateTimeOffset.TryParse(dtStr, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var dto))
            return dto.LocalDateTime;
        return DateTime.Now;
    }

    private async Task<int> SyncYahooCalendarAsync(LocalCalendarAccount account)
    {
        var user = account.Email;
        var token = EncryptionHelper.Decrypt(account.AccessToken, account.UserId);
        var isOAuth = !string.IsNullOrEmpty(account.RefreshToken);
        const string baseUrl = "https://caldav.calendar.yahoo.com";

        void ApplyAuth(HttpRequestMessage r)
        {
            if (isOAuth)
                r.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            else
                r.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{user}:{token}")));
        }

        // 1. Discover calendar collections
        var hrefs = new List<string>();
        using (var propReq = new HttpRequestMessage(new HttpMethod("PROPFIND"), $"{baseUrl}/dav/{user}/Calendar"))
        {
            propReq.Headers.TryAddWithoutValidation("Depth", "1");
            ApplyAuth(propReq);
            propReq.Content = new StringContent("<d:propfind xmlns:d=\"DAV:\"><d:prop></d:prop></d:propfind>", Encoding.UTF8, "text/xml");
            using var propResp = await Http.SendAsync(propReq).ConfigureAwait(false);
            if (!propResp.IsSuccessStatusCode)
                throw new InvalidOperationException($"Yahoo CalDAV HTTP {(int)propResp.StatusCode}");
            var xml = await propResp.Content.ReadAsStringAsync().ConfigureAwait(false);
            try
            {
                var doc = XDocument.Parse(xml);
                foreach (var el in doc.Descendants().Where(x => x.Name.LocalName.Equals("href", StringComparison.OrdinalIgnoreCase)))
                {
                    var v = el.Value.Trim();
                    if (!string.IsNullOrEmpty(v) && !hrefs.Contains(v, StringComparer.OrdinalIgnoreCase))
                        hrefs.Add(v);
                }
            }
            catch { }
        }
        if (hrefs.Count == 0)
            hrefs.Add($"/dav/{user}/Calendar/calendar/");

        var startStr = DateTime.UtcNow.AddDays(-30).ToString("yyyyMMddTHHmmssZ");
        var endStr = DateTime.UtcNow.AddDays(90).ToString("yyyyMMddTHHmmssZ");
        var reportXml = $@"<c:calendar-query xmlns:d=""DAV:"" xmlns:c=""urn:ietf:params:xml:ns:caldav"">
  <d:prop><d:getetag/><c:calendar-data/></d:prop>
  <c:filter><c:comp-filter name=""VCALENDAR""><c:comp-filter name=""VEVENT""><c:time-range start=""{startStr}"" end=""{endStr}""/></c:comp-filter></c:comp-filter></c:filter>
</c:calendar-query>";

        var combined = new StringBuilder();
        foreach (var href in hrefs)
        {
            var fullUrl = href.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? href : baseUrl + href;
            try
            {
                using var repReq = new HttpRequestMessage(new HttpMethod("REPORT"), fullUrl);
                repReq.Headers.TryAddWithoutValidation("Depth", "1");
                ApplyAuth(repReq);
                repReq.Content = new StringContent(reportXml, Encoding.UTF8, "text/xml");
                using var repResp = await Http.SendAsync(repReq).ConfigureAwait(false);
                if (!repResp.IsSuccessStatusCode) continue;
                var body = await repResp.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (body.Contains("BEGIN:VCALENDAR", StringComparison.OrdinalIgnoreCase) && !body.TrimStart().StartsWith('<'))
                {
                    combined.AppendLine(body);
                }
                else
                {
                    var doc = XDocument.Parse(body);
                    foreach (var cd in doc.Descendants().Where(x => x.Name.LocalName.Equals("calendar-data", StringComparison.OrdinalIgnoreCase)))
                        combined.AppendLine(cd.Value);
                }
            }
            catch { }
        }

        var (imp, upd) = await ImportIcsContentAsync(combined.ToString(), account.Id, replaceExistingForAccount: true, defaultColor: account.Color).ConfigureAwait(false);
        return imp + upd;
    }

    // ── Events Querying (with Recurrence Expansion) ───────────────────────────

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
                result.AddRange(ExpandOccurrences(ev, meta.RecurrenceRule, meta.RecurrenceUntilTicks, start, end));
            else if (ev.Start <= end && ev.End >= start)
                result.Add(ev);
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

    // ── Unified Agenda Helper (Dashboard, Desktop Widget, CompanionPane, Glance) ──

    public async Task<List<LinuxAgendaItem>> GetUpcomingAgendaItemsAsync(int maxItems = 12, int daysAhead = 7)
    {
        await InitializeAsync().ConfigureAwait(false);
        var accounts = await GetAccountsAsync().ConfigureAwait(false);
        var accMap = accounts.Where(a => !a.IsDeleted && a.IsActive).ToDictionary(a => a.Id, StringComparer.OrdinalIgnoreCase);

        var now = DateTime.Now;
        var rangeEnd = now.Date.AddDays(Math.Max(1, daysAhead)).AddDays(1).AddTicks(-1);
        var events = await GetEventsForRangeAsync(now.Date, rangeEnd, activeAccountsOnly: true).ConfigureAwait(false);
        var todos = (await GetTodosAsync().ConfigureAwait(false))
            .Where(t => !t.IsCompleted && (accMap.Count == 0 || accMap.ContainsKey(t.AccountId)))
            .ToList();

        var items = new List<LinuxAgendaItem>();
        foreach (var ev in events)
        {
            // Skip timed events already finished earlier today
            if (!ev.IsAllDay && ev.End < now) continue;

            bool isNow = !ev.IsAllDay && ev.Start <= now && ev.End >= now;
            string timeLabel = ev.IsAllDay
                ? (ev.Start.Date == now.Date ? "All day" : $"{ev.Start:ddd d}")
                : (ev.Start.Date == now.Date ? $"{ev.Start:HH:mm}–{ev.End:HH:mm}" : $"{ev.Start:ddd HH:mm}");
            string countdown = BuildCountdownLabel(ev.Start, ev.End, ev.IsAllDay, isTodo: false, now);
            var acc = accMap.GetValueOrDefault(ev.AccountId);
            var sourceName = acc != null ? DisplayNameForAccount(acc) : "Calendar";
            var color = !string.IsNullOrWhiteSpace(ev.Color) ? ev.Color : (acc?.Color ?? "#38BDF8");

            items.Add(new LinuxAgendaItem(
                ev.Id, ev.AccountId, ev.Title, timeLabel, countdown, color,
                IsTodo: false, IsAllDay: ev.IsAllDay, IsNow: isNow, IsHighPriority: false,
                SortTime: isNow ? now.AddMinutes(-1) : ev.Start,
                SourceName: sourceName,
                MeetingUrl: ExtractMeetingUrl(ev.Location, ev.Description)));
        }

        foreach (var td in todos)
        {
            if (td.DueDate.HasValue && td.DueDate.Value.Date > rangeEnd.Date) continue;
            var sort = td.DueDate ?? now.Date.AddHours(23).AddMinutes(55);
            string timeLabel = td.DueDate.HasValue
                ? (td.DueDate.Value.Date < now.Date ? $"Due {td.DueDate.Value:MMM d}" : (td.DueDate.Value.Date == now.Date ? "Due today" : $"Due {td.DueDate.Value:ddd d}"))
                : "Task";
            string countdown = td.DueDate.HasValue
                ? BuildCountdownLabel(td.DueDate.Value, td.DueDate.Value, isAllDay: true, isTodo: true, now)
                : "Open";
            var acc = accMap.GetValueOrDefault(td.AccountId);
            var color = !string.IsNullOrWhiteSpace(td.Color) ? td.Color : (acc?.Color ?? "#34D399");

            items.Add(new LinuxAgendaItem(
                td.Id, td.AccountId, td.Title, timeLabel, countdown, color,
                IsTodo: true, IsAllDay: true, IsNow: false,
                IsHighPriority: string.Equals(td.Importance, "high", StringComparison.OrdinalIgnoreCase),
                SortTime: td.DueDate.HasValue && td.DueDate.Value.Date < now.Date ? now.AddMinutes(-2) : sort,
                SourceName: acc != null ? DisplayNameForAccount(acc) : "Tasks",
                MeetingUrl: null));
        }

        return items
            .OrderByDescending(i => i.IsNow)
            .ThenBy(i => i.SortTime)
            .ThenByDescending(i => i.IsHighPriority)
            .Take(Math.Max(1, maxItems))
            .ToList();
    }

    private static string BuildCountdownLabel(DateTime start, DateTime end, bool isAllDay, bool isTodo, DateTime now)
    {
        if (isTodo)
        {
            if (start.Date < now.Date) return "Overdue";
            if (start.Date == now.Date) return "Today";
            if (start.Date == now.Date.AddDays(1)) return "Tomorrow";
            return $"{start:MMM d}";
        }
        if (isAllDay)
        {
            if (start.Date <= now.Date && end.Date >= now.Date) return "Today";
            if (start.Date == now.Date.AddDays(1)) return "Tomorrow";
            return $"{start:ddd d}";
        }
        if (start <= now && end >= now) return "Now";
        var delta = start - now;
        if (delta.TotalMinutes < 60 && delta.TotalMinutes > 0) return $"in {(int)Math.Ceiling(delta.TotalMinutes)}m";
        if (delta.TotalHours < 6 && start.Date == now.Date) return $"in {(int)delta.TotalHours}h {delta.Minutes}m";
        if (start.Date == now.Date) return $"{start:HH:mm}";
        if (start.Date == now.Date.AddDays(1)) return "Tomorrow";
        return $"{start:ddd d}";
    }

    // ── Event CRUD (Local + Best-Effort Cloud Write) ──────────────────────────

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
        LastCloudNotice = null;
        if (end < start) end = start.AddHours(1);

        var targetAccId = string.IsNullOrWhiteSpace(accountId) ? DefaultAccountId : accountId;
        var acc = await _db.Connection.FindAsync<LocalCalendarAccount>(targetAccId).ConfigureAwait(false);
        var providerEventId = Guid.NewGuid().ToString("N");

        if (acc != null && IsCloudAccountType(acc.AccountType))
        {
            var (remoteId, notice) = await TryCreateCloudEventAsync(acc, title, start, end, isAllDay, location, description).ConfigureAwait(false);
            if (!string.IsNullOrWhiteSpace(remoteId)) providerEventId = remoteId;
            LastCloudNotice = notice;
        }

        var ev = new LocalCalendarEvent
        {
            Id = Guid.NewGuid().ToString("D"),
            AccountId = targetAccId,
            UserId = CurrentUserId,
            ProviderEventId = providerEventId,
            Title = title.Trim(),
            Description = description.Trim(),
            Start = start,
            End = end,
            IsAllDay = isAllDay,
            Location = location.Trim(),
            Color = NormalizeHexColor(color, acc?.Color ?? "#38BDF8"),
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
        LastCloudNotice = null;
        var masterId = GetMasterEventId(updated);
        updated.Id = masterId;
        if (updated.End < updated.Start) updated.End = updated.Start.AddHours(1);
        updated.UpdatedAt = DateTime.UtcNow;

        var acc = await _db.Connection.FindAsync<LocalCalendarAccount>(updated.AccountId).ConfigureAwait(false);
        if (acc != null && IsCloudAccountType(acc.AccountType) && !string.IsNullOrWhiteSpace(updated.ProviderEventId))
            LastCloudNotice = await TryUpdateCloudEventAsync(acc, updated).ConfigureAwait(false);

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
        LastCloudNotice = null;
        var masterId = id.Contains(OccurrenceSeparator, StringComparison.Ordinal)
            ? id[..id.IndexOf(OccurrenceSeparator, StringComparison.Ordinal)]
            : id;

        var existing = await _db.Connection.FindAsync<LocalCalendarEvent>(masterId).ConfigureAwait(false);
        if (existing != null)
        {
            var acc = await _db.Connection.FindAsync<LocalCalendarAccount>(existing.AccountId).ConfigureAwait(false);
            if (acc != null && IsCloudAccountType(acc.AccountType) && !string.IsNullOrWhiteSpace(existing.ProviderEventId))
                LastCloudNotice = await TryDeleteCloudEventAsync(acc, existing.ProviderEventId).ConfigureAwait(false);
        }

        await DeleteEventMetaAsync(masterId).ConfigureAwait(false);
        await _db.Connection.DeleteAsync<LocalCalendarEvent>(masterId).ConfigureAwait(false);
        EventsChanged?.Invoke();
    }

    private async Task<(string? ProviderEventId, string? Notice)> TryCreateCloudEventAsync(
        LocalCalendarAccount acc, string title, DateTime start, DateTime end, bool isAllDay, string location, string description)
    {
        try
        {
            await RefreshTokenIfNeededAsync(acc).ConfigureAwait(false);
            var token = EncryptionHelper.Decrypt(acc.AccessToken, acc.UserId);

            if (acc.AccountType.Equals("Google", StringComparison.OrdinalIgnoreCase))
            {
                object payload = isAllDay
                    ? new
                    {
                        summary = title.Trim(),
                        location = location.Trim(),
                        description = description.Trim(),
                        start = new { date = start.ToString("yyyy-MM-dd") },
                        end = new { date = end.Date.AddDays(1).ToString("yyyy-MM-dd") }
                    }
                    : new
                    {
                        summary = title.Trim(),
                        location = location.Trim(),
                        description = description.Trim(),
                        start = new { dateTime = new DateTimeOffset(start).ToString("o") },
                        end = new { dateTime = new DateTimeOffset(end).ToString("o") }
                    };

                using var req = new HttpRequestMessage(HttpMethod.Post, "https://www.googleapis.com/calendar/v3/calendars/primary/events")
                {
                    Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
                };
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                using var resp = await Http.SendAsync(req).ConfigureAwait(false);
                if (resp.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                    return (null, "Read-only Google token — saved locally. Click Reconnect to enable cloud editing.");
                if (!resp.IsSuccessStatusCode)
                    return (null, $"Google create HTTP {(int)resp.StatusCode} — saved locally.");
                using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync().ConfigureAwait(false));
                return (doc.RootElement.TryGetProperty("id", out var idEl) ? idEl.GetString() : null, null);
            }

            if (acc.AccountType.Equals("MicrosoftPersonal", StringComparison.OrdinalIgnoreCase) ||
                acc.AccountType.Equals("MicrosoftWork", StringComparison.OrdinalIgnoreCase))
            {
                var payload = new
                {
                    subject = title.Trim(),
                    isAllDay,
                    body = new { contentType = "text", content = description.Trim() },
                    location = new { displayName = location.Trim() },
                    start = isAllDay
                        ? new { dateTime = start.Date.ToString("yyyy-MM-ddT00:00:00"), timeZone = "UTC" }
                        : new { dateTime = start.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss"), timeZone = "UTC" },
                    end = isAllDay
                        ? new { dateTime = end.Date.AddDays(1).ToString("yyyy-MM-ddT00:00:00"), timeZone = "UTC" }
                        : new { dateTime = end.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss"), timeZone = "UTC" }
                };
                using var req = new HttpRequestMessage(HttpMethod.Post, "https://graph.microsoft.com/v1.0/me/events")
                {
                    Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
                };
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                using var resp = await Http.SendAsync(req).ConfigureAwait(false);
                if (resp.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                    return (null, "Read-only Microsoft token — saved locally. Click Reconnect to enable cloud editing.");
                if (!resp.IsSuccessStatusCode)
                    return (null, $"Outlook create HTTP {(int)resp.StatusCode} — saved locally.");
                using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync().ConfigureAwait(false));
                return (doc.RootElement.TryGetProperty("id", out var idEl) ? idEl.GetString() : null, null);
            }
            return (null, "Yahoo CalDAV event creation saved locally.");
        }
        catch (Exception ex)
        {
            return (null, $"Cloud create warning: {ShortError(ex.Message)}");
        }
    }

    private async Task<string?> TryUpdateCloudEventAsync(LocalCalendarAccount acc, LocalCalendarEvent ev)
    {
        try
        {
            await RefreshTokenIfNeededAsync(acc).ConfigureAwait(false);
            var token = EncryptionHelper.Decrypt(acc.AccessToken, acc.UserId);

            if (acc.AccountType.Equals("Google", StringComparison.OrdinalIgnoreCase))
            {
                object payload = ev.IsAllDay
                    ? new
                    {
                        summary = ev.Title,
                        location = ev.Location,
                        description = ev.Description,
                        start = new { date = ev.Start.ToString("yyyy-MM-dd") },
                        end = new { date = ev.End.Date.AddDays(1).ToString("yyyy-MM-dd") }
                    }
                    : new
                    {
                        summary = ev.Title,
                        location = ev.Location,
                        description = ev.Description,
                        start = new { dateTime = new DateTimeOffset(ev.Start).ToString("o") },
                        end = new { dateTime = new DateTimeOffset(ev.End).ToString("o") }
                    };
                using var req = new HttpRequestMessage(new HttpMethod("PATCH"), $"https://www.googleapis.com/calendar/v3/calendars/primary/events/{Uri.EscapeDataString(ev.ProviderEventId)}")
                {
                    Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
                };
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                using var resp = await Http.SendAsync(req).ConfigureAwait(false);
                if (resp.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                    return "Read-only Google token — updated locally. Click Reconnect to enable cloud editing.";
                return resp.IsSuccessStatusCode ? null : $"Google update HTTP {(int)resp.StatusCode}";
            }

            if (acc.AccountType.Equals("MicrosoftPersonal", StringComparison.OrdinalIgnoreCase) ||
                acc.AccountType.Equals("MicrosoftWork", StringComparison.OrdinalIgnoreCase))
            {
                var payload = new
                {
                    subject = ev.Title,
                    isAllDay = ev.IsAllDay,
                    body = new { contentType = "text", content = ev.Description },
                    location = new { displayName = ev.Location },
                    start = ev.IsAllDay
                        ? new { dateTime = ev.Start.Date.ToString("yyyy-MM-ddT00:00:00"), timeZone = "UTC" }
                        : new { dateTime = ev.Start.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss"), timeZone = "UTC" },
                    end = ev.IsAllDay
                        ? new { dateTime = ev.End.Date.AddDays(1).ToString("yyyy-MM-ddT00:00:00"), timeZone = "UTC" }
                        : new { dateTime = ev.End.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss"), timeZone = "UTC" }
                };
                using var req = new HttpRequestMessage(new HttpMethod("PATCH"), $"https://graph.microsoft.com/v1.0/me/events/{Uri.EscapeDataString(ev.ProviderEventId)}")
                {
                    Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
                };
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                using var resp = await Http.SendAsync(req).ConfigureAwait(false);
                if (resp.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                    return "Read-only Microsoft token — updated locally. Click Reconnect to enable cloud editing.";
                return resp.IsSuccessStatusCode ? null : $"Outlook update HTTP {(int)resp.StatusCode}";
            }
            return null;
        }
        catch (Exception ex) { return ShortError(ex.Message); }
    }

    private async Task<string?> TryDeleteCloudEventAsync(LocalCalendarAccount acc, string providerEventId)
    {
        try
        {
            await RefreshTokenIfNeededAsync(acc).ConfigureAwait(false);
            var token = EncryptionHelper.Decrypt(acc.AccessToken, acc.UserId);
            string? url = null;
            if (acc.AccountType.Equals("Google", StringComparison.OrdinalIgnoreCase))
                url = $"https://www.googleapis.com/calendar/v3/calendars/primary/events/{Uri.EscapeDataString(providerEventId)}";
            else if (acc.AccountType.Equals("MicrosoftPersonal", StringComparison.OrdinalIgnoreCase) ||
                     acc.AccountType.Equals("MicrosoftWork", StringComparison.OrdinalIgnoreCase))
                url = $"https://graph.microsoft.com/v1.0/me/events/{Uri.EscapeDataString(providerEventId)}";
            if (url == null) return null;

            using var req = new HttpRequestMessage(HttpMethod.Delete, url);
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var resp = await Http.SendAsync(req).ConfigureAwait(false);
            if (resp.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                return "Read-only token — deleted locally. Click Reconnect to enable cloud editing.";
            return resp.IsSuccessStatusCode || resp.StatusCode == HttpStatusCode.NotFound ? null : $"Cloud delete HTTP {(int)resp.StatusCode}";
        }
        catch (Exception ex) { return ShortError(ex.Message); }
    }

    // ── Cosmos Observation Event Scheduling ───────────────────────────────────

    public async Task<LocalCalendarEvent> ScheduleObservationEventAsync(
        string title,
        string description,
        DateTime startLocal,
        DateTime endLocal,
        string location)
    {
        await InitializeAsync().ConfigureAwait(false);
        var existingAccount = await _db.Connection.FindAsync<LocalCalendarAccount>(CosmosAccountId).ConfigureAwait(false);
        if (existingAccount == null)
        {
            existingAccount = new LocalCalendarAccount
            {
                Id = CosmosAccountId,
                UserId = CurrentUserId,
                AccountType = "Local",
                Email = "cosmos@daily.local",
                CustomName = "Cosmos Observatory",
                IdentifiedName = "Cosmos Observatory",
                Color = "#00E5FF",
                DisplayOrder = 99,
                IsActive = true,
                TokenExpiresAt = DateTime.UtcNow.AddYears(50),
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow,
                SyncedAt = DateTime.UtcNow,
                IsDeleted = false
            };
            await _db.Connection.InsertOrReplaceAsync(existingAccount).ConfigureAwait(false);
        }
        else if (!existingAccount.IsActive || existingAccount.IsDeleted)
        {
            existingAccount.IsActive = true;
            existingAccount.IsDeleted = false;
            existingAccount.UpdatedAt = DateTime.UtcNow;
            existingAccount.SyncedAt = DateTime.UtcNow;
            await _db.Connection.UpdateAsync(existingAccount).ConfigureAwait(false);
        }

        return await AddEventAsync(
            title,
            startLocal,
            endLocal > startLocal ? endLocal : startLocal.AddMinutes(45),
            isAllDay: false,
            location: location,
            description: description,
            color: "#00E5FF",
            accountId: CosmosAccountId,
            reminderMinutes: 15).ConfigureAwait(false);
    }

    // ── D-Bus Reminder Scheduler (incl. Default 15m Cloud Reminders) ──────────

    public async Task CheckAndFireDueRemindersAsync(LinuxDBusService dbus)
    {
        try
        {
            await InitializeAsync().ConfigureAwait(false);
            var now = DateTime.Now;
            var upcoming = await GetEventsForRangeAsync(now.AddMinutes(-2), now.AddHours(2), activeAccountsOnly: true).ConfigureAwait(false);
            var metas = (await _db.Connection.Table<LinuxCalendarEventMeta>().ToListAsync().ConfigureAwait(false))
                .ToDictionary(m => m.EventId, StringComparer.OrdinalIgnoreCase);

            foreach (var ev in upcoming)
            {
                if (ev.IsAllDay) continue;
                var masterId = GetMasterEventId(ev);
                var hasMeta = metas.TryGetValue(masterId, out var meta);
                int reminderMins = hasMeta && meta!.ReminderMinutes.HasValue ? meta.ReminderMinutes.Value : 15;

                var triggerAt = ev.Start.AddMinutes(-reminderMins);
                var key = $"{masterId}:{ev.Start:yyyyMMddHHmm}";
                if (now < triggerAt || now > ev.Start.AddMinutes(5)) continue;
                if (hasMeta && meta!.LastRemindedKey == key) continue;
                if (!_cloudRemindedKeys.TryAdd(key, "1")) continue;

                if (hasMeta && meta!.ReminderMinutes.HasValue)
                {
                    meta.LastRemindedKey = key;
                    await _db.Connection.InsertOrReplaceAsync(meta).ConfigureAwait(false);
                }

                var body = $"Starts at {ev.Start:HH:mm}{(string.IsNullOrWhiteSpace(ev.Location) ? "" : $" · {ev.Location}")}";
                await dbus.SendNotificationAsync($"Calendar · {ev.Title}", body, urgency: 1).ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[LinuxCalendar] Reminder tick warning: {ex.Message}");
        }
    }

    // ── Calendar Tasks (Local + Bidirectional Microsoft To Do) ────────────────

    public async Task<List<LocalCalendarTodo>> GetTodosAsync()
    {
        await InitializeAsync().ConfigureAwait(false);
        var accounts = await GetAccountsAsync().ConfigureAwait(false);
        var activeIds = accounts.Where(a => !a.IsDeleted && a.IsActive).Select(a => a.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var items = await _db.Connection.Table<LocalCalendarTodo>().ToListAsync().ConfigureAwait(false);
        return items
            .Where(t => activeIds.Count == 0 || activeIds.Contains(t.AccountId))
            .OrderBy(t => t.IsCompleted ? 1 : 0)
            .ThenBy(t => t.DueDate ?? DateTime.MaxValue)
            .ThenByDescending(t => t.UpdatedAt)
            .ToList();
    }

    public async Task<LocalCalendarTodo> AddTodoAsync(string title, DateTime? dueDate = null, string importance = "normal", string? accountId = null)
    {
        await InitializeAsync().ConfigureAwait(false);
        var targetAcc = accountId;
        if (string.IsNullOrWhiteSpace(targetAcc))
        {
            var accounts = await GetAccountsAsync().ConfigureAwait(false);
            targetAcc = accounts.FirstOrDefault(a => a.Id == DefaultAccountId)?.Id ?? accounts.FirstOrDefault()?.Id ?? DefaultAccountId;
        }
        var acc = await _db.Connection.FindAsync<LocalCalendarAccount>(targetAcc).ConfigureAwait(false);
        var todo = new LocalCalendarTodo
        {
            Id = Guid.NewGuid().ToString("D"),
            AccountId = targetAcc,
            UserId = CurrentUserId,
            ProviderTodoId = Guid.NewGuid().ToString("N"),
            Title = title.Trim(),
            DueDate = dueDate,
            Importance = importance,
            Color = acc?.Color ?? "#34D399",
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

        // Bidirectional sync to Microsoft To Do when backed by Graph API
        _ = Task.Run(async () =>
        {
            try
            {
                var acc = await _db.Connection.FindAsync<LocalCalendarAccount>(todo.AccountId).ConfigureAwait(false);
                if (acc == null || !(acc.AccountType.Equals("MicrosoftPersonal", StringComparison.OrdinalIgnoreCase) ||
                                     acc.AccountType.Equals("MicrosoftWork", StringComparison.OrdinalIgnoreCase)))
                    return;

                var parts = (todo.ProviderTodoId ?? "").Split('|');
                if (parts.Length != 2) return;

                await RefreshTokenIfNeededAsync(acc).ConfigureAwait(false);
                var token = EncryptionHelper.Decrypt(acc.AccessToken, acc.UserId);
                var url = $"https://graph.microsoft.com/v1.0/me/todo/lists/{parts[0]}/tasks/{parts[1]}";
                using var req = new HttpRequestMessage(new HttpMethod("PATCH"), url)
                {
                    Content = new StringContent(JsonSerializer.Serialize(new { status = todo.IsCompleted ? "completed" : "notStarted" }), Encoding.UTF8, "application/json")
                };
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                using var resp = await Http.SendAsync(req).ConfigureAwait(false);
                if (!resp.IsSuccessStatusCode)
                    Console.Error.WriteLine($"[LinuxCalendar] MS ToDo PATCH HTTP {(int)resp.StatusCode} (read-only token?)");
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[LinuxCalendar] MS ToDo toggle warning: {ex.Message}");
            }
        });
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
        int synced = 0, totalEvents = 0;
        var errors = new List<string>();

        foreach (var sub in subs)
        {
            var (imp, upd, err) = await SyncSingleSubscriptionAsync(sub).ConfigureAwait(false);
            if (err == null)
            {
                synced++;
                totalEvents += imp + upd;
                _accountSyncStatus[sub.AccountId] = $"{imp + upd} events";
            }
            else
            {
                errors.Add(err);
                _accountSyncStatus[sub.AccountId] = ShortError(err);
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
  <D:prop><D:getetag/><C:calendar-data/></D:prop>
  <C:filter><C:comp-filter name=""VCALENDAR""><C:comp-filter name=""VEVENT""><C:time-range start=""{rangeStart}"" end=""{rangeEnd}""/></C:comp-filter></C:comp-filter></C:filter>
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
                        icsCombined = respText;
                    else
                    {
                        var doc = XDocument.Parse(respText);
                        var sb = new StringBuilder();
                        foreach (var chunk in doc.Descendants().Where(el => string.Equals(el.Name.LocalName, "calendar-data", StringComparison.OrdinalIgnoreCase)).Select(el => el.Value))
                            sb.AppendLine(chunk);
                        icsCombined = sb.ToString();
                    }
                }
                else
                {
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
        req.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{username}:{password}")));
    }

    private static List<LinuxCalendarSubscription> LoadSubscriptions()
    {
        lock (SubsFileLock)
        {
            try
            {
                if (!File.Exists(SubscriptionsPath)) return [];
                return JsonSerializer.Deserialize<List<LinuxCalendarSubscription>>(File.ReadAllText(SubscriptionsPath)) ?? [];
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

    // ── RFC 5545 .ics Parser, Importer & Exporter ─────────────────────────────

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
            .GroupBy(e => e.ProviderEventId, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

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
                existing.Color = defaultColor;
                existing.UpdatedAt = DateTime.UtcNow;
                await _db.Connection.UpdateAsync(existing).ConfigureAwait(false);
                if (!string.IsNullOrWhiteSpace(p.RecurrenceRule) || p.ReminderMinutes.HasValue)
                {
                    await _db.Connection.InsertOrReplaceAsync(new LinuxCalendarEventMeta
                    {
                        EventId = existing.Id,
                        RecurrenceRule = p.RecurrenceRule,
                        RecurrenceUntilTicks = p.RecurrenceUntilTicks,
                        ReminderMinutes = p.ReminderMinutes,
                        ExternalUid = uid
                    }).ConfigureAwait(false);
                }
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
                if (!string.IsNullOrWhiteSpace(p.RecurrenceRule) || p.ReminderMinutes.HasValue)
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

        return (imported, updated);
    }

    public static List<ParsedIcsEvent> ParseIcsEvents(string icsText)
    {
        var results = new List<ParsedIcsEvent>();
        if (string.IsNullOrWhiteSpace(icsText)) return results;

        var unfolded = icsText
            .Replace("\r\n ", "").Replace("\r\n\t", "")
            .Replace("\n ", "").Replace("\n\t", "")
            .Replace("\r\n", "\n");

        bool inEvent = false, inAlarm = false;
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
                        en = en.Date.AddSeconds(-1);
                    if (en < st) en = allDay ? st.Date.AddHours(23).AddMinutes(59) : st.AddHours(1);

                    results.Add(new ParsedIcsEvent(
                        uid,
                        string.IsNullOrWhiteSpace(title) ? "(Untitled Event)" : UnescapeIcs(title),
                        UnescapeIcs(desc),
                        UnescapeIcs(loc),
                        st, en, allDay, rrule, untilTicks, reminderMins));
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
            if (!string.IsNullOrWhiteSpace(ev.Location)) sb.AppendLine($"LOCATION:{EscapeIcs(ev.Location)}");
            if (!string.IsNullOrWhiteSpace(ev.Description)) sb.AppendLine($"DESCRIPTION:{EscapeIcs(ev.Description)}");
            sb.AppendLine("END:VEVENT");
        }
        sb.AppendLine("END:VCALENDAR");
        await File.WriteAllTextAsync(path, sb.ToString(), new UTF8Encoding(false)).ConfigureAwait(false);
        return path;
    }

    // ── Utilities ─────────────────────────────────────────────────────────────

    public static string DisplayNameForAccount(LocalCalendarAccount a) =>
        !string.IsNullOrWhiteSpace(a.CustomName) ? a.CustomName : (!string.IsNullOrWhiteSpace(a.Email) ? a.Email : a.AccountType);

    public static string DetermineIdentifiedName(string email, string accountType)
    {
        if (accountType.Equals("Google", StringComparison.OrdinalIgnoreCase)) return "Google";
        if (accountType.Equals("Yahoo", StringComparison.OrdinalIgnoreCase)) return "Yahoo";
        if (accountType.Equals("ICS", StringComparison.OrdinalIgnoreCase)) return "ICS Subscription";
        if (accountType.Equals("CalDAV", StringComparison.OrdinalIgnoreCase)) return "CalDAV Sync";
        if (accountType.Equals("Local", StringComparison.OrdinalIgnoreCase)) return "DayOne Local";
        var at = email.LastIndexOf('@');
        if (at < 0 || at >= email.Length - 1) return "Outlook";
        var domain = email[(at + 1)..].ToLowerInvariant();
        if (domain.StartsWith("outlook.")) return "Outlook";
        if (domain.StartsWith("hotmail.")) return "Hotmail";
        if (domain.StartsWith("live.")) return "Live";
        if (domain == "msn.com") return "MSN";
        var part = domain.Split('.')[0];
        return part.Length > 0 ? char.ToUpperInvariant(part[0]) + part[1..] : "Outlook";
    }

    private static string NormalizeHexColor(string? hex, string fallback)
    {
        if (string.IsNullOrWhiteSpace(hex)) return fallback;
        var clean = hex.Trim();
        if (!clean.StartsWith('#')) clean = "#" + clean;
        return clean.Length is 7 or 9 ? clean : fallback;
    }

    private static string StripBasicHtml(string text)
    {
        if (string.IsNullOrWhiteSpace(text) || !text.Contains('<')) return text.Trim();
        return Regex.Replace(text, "<[^>]+>", " ").Replace("&nbsp;", " ").Replace("&amp;", "&").Trim();
    }

    private static string ShortError(string msg)
    {
        var clean = (msg ?? "Error").Replace("\r", " ").Replace("\n", " ").Trim();
        return clean.Length > 48 ? clean[..48] + "…" : clean;
    }

    private static int GetUnusedLoopbackPort()
    {
        using var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        var port = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return port;
    }

    private static string GenerateCodeVerifier()
    {
        var bytes = RandomNumberGenerator.GetBytes(32);
        return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    private static string GenerateCodeChallenge(string verifier)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(verifier));
        return Convert.ToBase64String(hash).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    private static void OpenUrlInBrowser(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = OperatingSystem.IsLinux() ? "xdg-open" : url,
                Arguments = OperatingSystem.IsLinux() ? $"\"{url}\"" : "",
                UseShellExecute = !OperatingSystem.IsLinux(),
                CreateNoWindow = true
            });
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[LinuxCalendar] Open browser warning: {ex.Message}");
        }
    }

    private static string EscapeIcs(string value) =>
        value.Replace("\\", "\\\\").Replace(";", "\\;").Replace(",", "\\,").Replace("\r\n", "\\n").Replace("\n", "\\n");

    private static string UnescapeIcs(string value) =>
        value.Replace("\\n", "\n").Replace("\\N", "\n").Replace("\\,", ",").Replace("\\;", ";").Replace("\\\\", "\\");
}
