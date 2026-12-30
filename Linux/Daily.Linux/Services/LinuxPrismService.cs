using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Daily.Models;
using Daily.Services;
using Supabase.Postgrest;

namespace Daily.Linux.Services;

/// <summary>
/// Full macOS-parity local-first SQLite + lean-egress Supabase sync service for Prism:
/// Clips Vault, Nested Folders, Tags, 30-day Trash Retention, Pinned Speed Dial,
/// Local Browsing History (zero egress), Omnibox Autocomplete, and Smart Co-Pilot
/// (Ollama 127.0.0.1:11434 + enhanced offline extractive fallback over real page text).
/// </summary>
public sealed class LinuxPrismService
{
    private readonly IDatabaseService _db;
    private readonly Supabase.Client _supabase;
    private readonly HttpClient _ollamaClient = new() { Timeout = TimeSpan.FromSeconds(22) };
    private readonly HttpClient _probeClient = new() { Timeout = TimeSpan.FromSeconds(2) };
    private bool _initialized;
    private DateTime _lastSyncUtc = DateTime.MinValue;
    private long _clipsWatermarkTicks;
    private long _foldersWatermarkTicks;
    private long _pinsWatermarkTicks;

    public event Action? VaultChanged;
    public event Action? FoldersChanged;
    public event Action? PinnedSitesChanged;
    public event Action? HistoryChanged;

    public LinuxPrismService(IDatabaseService db, Supabase.Client supabase)
    {
        _db = db;
        _supabase = supabase;
    }

    private string? CurrentUserId => _supabase.Auth.CurrentUser?.Id;

    public async Task InitializeAsync()
    {
        if (_initialized) return;
        await _db.InitializeAsync().ConfigureAwait(false);
        await _db.Connection.CreateTableAsync<LocalPrismClip>().ConfigureAwait(false);
        await _db.Connection.CreateTableAsync<LocalPrismFolder>().ConfigureAwait(false);
        await _db.Connection.CreateTableAsync<LocalPrismPinnedSite>().ConfigureAwait(false);
        await _db.Connection.CreateTableAsync<LocalPrismHistoryEntry>().ConfigureAwait(false);
        _initialized = true;

        // Best-effort retention maintenance
        _ = PruneRetentionAsync();
    }

    private async Task PruneRetentionAsync()
    {
        try
        {
            var deleted = await _db.Connection.Table<LocalPrismClip>().Where(c => c.IsDeleted).ToListAsync().ConfigureAwait(false);
            foreach (var d in deleted)
            {
                if (PrismTrashRetention.IsExpired(new DateTime(d.UpdatedAtTicks, DateTimeKind.Utc)))
                    await _db.Connection.DeleteAsync(d).ConfigureAwait(false);
            }

            var cutoff = DateTime.UtcNow.AddDays(-PrismTrashRetention.HistoryRetentionDays).Ticks;
            var oldHist = await _db.Connection.Table<LocalPrismHistoryEntry>().Where(h => h.LastVisitedAtTicks < cutoff).ToListAsync().ConfigureAwait(false);
            foreach (var h in oldHist)
                await _db.Connection.DeleteAsync(h).ConfigureAwait(false);
        }
        catch { }
    }

    // ── Clips Vault ───────────────────────────────────────────────────────────

    public async Task<List<PrismClip>> GetClipsAsync(
        string? filter = null,
        string? search = null,
        string? folderId = null,
        string? tag = null)
    {
        await InitializeAsync().ConfigureAwait(false);
        var rows = await _db.Connection.Table<LocalPrismClip>()
            .Where(c => !c.IsDeleted)
            .OrderByDescending(c => c.UpdatedAtTicks)
            .ToListAsync()
            .ConfigureAwait(false);

        var items = rows.Select(MapToClip).ToList();

        if (!string.IsNullOrWhiteSpace(folderId) && !folderId.Equals("__all__", StringComparison.OrdinalIgnoreCase))
        {
            if (folderId.Equals("__unfiled__", StringComparison.OrdinalIgnoreCase))
                items = items.Where(c => string.IsNullOrWhiteSpace(c.FolderId)).ToList();
            else
                items = items.Where(c => string.Equals(c.FolderId, folderId, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        if (!string.IsNullOrWhiteSpace(filter) && !filter.Equals("all", StringComparison.OrdinalIgnoreCase))
        {
            if (filter.Equals("favorites", StringComparison.OrdinalIgnoreCase))
                items = items.Where(c => c.IsFavorite).ToList();
            else
                items = items.Where(c => c.ClipType.ToRawValue().Equals(filter, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        if (!string.IsNullOrWhiteSpace(tag))
        {
            var t = tag.Trim().TrimStart('#');
            items = items.Where(c => c.Tags.Any(x => x.Equals(t, StringComparison.OrdinalIgnoreCase))).ToList();
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var q = search.Trim();
            items = items.Where(c =>
                c.Title.Contains(q, StringComparison.OrdinalIgnoreCase)
                || c.Domain.Contains(q, StringComparison.OrdinalIgnoreCase)
                || c.ContentText.Contains(q, StringComparison.OrdinalIgnoreCase)
                || c.UserNote.Contains(q, StringComparison.OrdinalIgnoreCase)
                || c.Tags.Any(x => x.Contains(q, StringComparison.OrdinalIgnoreCase))).ToList();
        }

        return items;
    }

    public async Task<bool> IsUrlSavedInVaultAsync(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return false;
        await InitializeAsync().ConfigureAwait(false);
        var norm = NormalizeUrlKey(url);
        var rows = await _db.Connection.Table<LocalPrismClip>().Where(c => !c.IsDeleted).ToListAsync().ConfigureAwait(false);
        return rows.Any(r => NormalizeUrlKey(r.SourceUrl) == norm);
    }

    public async Task<PrismClip> SaveClipAsync(
        string url,
        string title,
        PrismClipType type = PrismClipType.Link,
        string contentText = "",
        string userNote = "",
        List<string>? tags = null,
        string? folderId = null)
    {
        await InitializeAsync().ConfigureAwait(false);
        var cleanUrl = url.Trim();
        var domain = PrismSearchEngineHelper.ExtractCleanDomain(cleanUrl);
        var now = DateTime.UtcNow;

        var existing = await _db.Connection.Table<LocalPrismClip>()
            .Where(c => !c.IsDeleted && c.SourceUrl == cleanUrl && c.ClipType == type.ToRawValue())
            .FirstOrDefaultAsync()
            .ConfigureAwait(false);

        var local = existing ?? new LocalPrismClip
        {
            Id = Guid.NewGuid().ToString("D"),
            UserId = CurrentUserId,
            ClipType = type.ToRawValue(),
            SourceUrl = cleanUrl,
            Domain = domain,
            FolderId = folderId,
            CreatedAtTicks = now.Ticks
        };

        local.Title = string.IsNullOrWhiteSpace(title) ? (string.IsNullOrWhiteSpace(domain) ? cleanUrl : domain) : title.Trim();
        local.Domain = domain;
        if (!string.IsNullOrWhiteSpace(contentText)) local.ContentText = contentText.Trim();
        if (!string.IsNullOrWhiteSpace(userNote)) local.UserNote = userNote.Trim();
        if (tags != null && tags.Count > 0) local.TagsJson = JsonSerializer.Serialize(CleanTags(tags));
        if (folderId != null) local.FolderId = string.IsNullOrWhiteSpace(folderId) ? null : folderId;
        local.UpdatedAtTicks = now.Ticks;
        local.SyncedAtTicks = null;

        await _db.Connection.InsertOrReplaceAsync(local).ConfigureAwait(false);
        VaultChanged?.Invoke();
        _ = PushClipBestEffortAsync(local);
        return MapToClip(local);
    }

    public async Task UpdateClipMetadataAsync(string id, string title, string userNote, List<string> tags, string? folderId)
    {
        await InitializeAsync().ConfigureAwait(false);
        var row = await _db.Connection.FindAsync<LocalPrismClip>(id).ConfigureAwait(false);
        if (row == null) return;
        row.Title = string.IsNullOrWhiteSpace(title) ? row.Title : title.Trim();
        row.UserNote = userNote.Trim();
        row.TagsJson = JsonSerializer.Serialize(CleanTags(tags));
        row.FolderId = string.IsNullOrWhiteSpace(folderId) ? null : folderId;
        row.UpdatedAtTicks = DateTime.UtcNow.Ticks;
        row.SyncedAtTicks = null;
        await _db.Connection.UpdateAsync(row).ConfigureAwait(false);
        VaultChanged?.Invoke();
        _ = PushClipBestEffortAsync(row);
    }

    public async Task MoveClipToFolderAsync(string clipId, string? folderId)
    {
        await InitializeAsync().ConfigureAwait(false);
        var row = await _db.Connection.FindAsync<LocalPrismClip>(clipId).ConfigureAwait(false);
        if (row == null) return;
        row.FolderId = string.IsNullOrWhiteSpace(folderId) ? null : folderId;
        row.UpdatedAtTicks = DateTime.UtcNow.Ticks;
        row.SyncedAtTicks = null;
        await _db.Connection.UpdateAsync(row).ConfigureAwait(false);
        VaultChanged?.Invoke();
        _ = PushClipBestEffortAsync(row);
    }

    public async Task ToggleFavoriteAsync(string id)
    {
        await InitializeAsync().ConfigureAwait(false);
        var row = await _db.Connection.FindAsync<LocalPrismClip>(id).ConfigureAwait(false);
        if (row == null) return;
        row.IsFavorite = !row.IsFavorite;
        row.UpdatedAtTicks = DateTime.UtcNow.Ticks;
        row.SyncedAtTicks = null;
        await _db.Connection.UpdateAsync(row).ConfigureAwait(false);
        VaultChanged?.Invoke();
        _ = PushClipBestEffortAsync(row);
    }

    public async Task DeleteClipAsync(string id)
    {
        await InitializeAsync().ConfigureAwait(false);
        var row = await _db.Connection.FindAsync<LocalPrismClip>(id).ConfigureAwait(false);
        if (row == null) return;
        row.IsDeleted = true;
        row.UpdatedAtTicks = DateTime.UtcNow.Ticks;
        row.SyncedAtTicks = null;
        await _db.Connection.UpdateAsync(row).ConfigureAwait(false);
        VaultChanged?.Invoke();
        _ = PushClipBestEffortAsync(row);
    }

    public async Task<List<PrismClip>> GetDeletedClipsAsync()
    {
        await InitializeAsync().ConfigureAwait(false);
        var rows = await _db.Connection.Table<LocalPrismClip>()
            .Where(c => c.IsDeleted)
            .OrderByDescending(c => c.UpdatedAtTicks)
            .ToListAsync()
            .ConfigureAwait(false);
        return rows.Select(MapToClip).ToList();
    }

    public async Task RestoreClipAsync(string id)
    {
        await InitializeAsync().ConfigureAwait(false);
        var row = await _db.Connection.FindAsync<LocalPrismClip>(id).ConfigureAwait(false);
        if (row == null) return;
        row.IsDeleted = false;
        row.UpdatedAtTicks = DateTime.UtcNow.Ticks;
        row.SyncedAtTicks = null;
        await _db.Connection.UpdateAsync(row).ConfigureAwait(false);
        VaultChanged?.Invoke();
        _ = PushClipBestEffortAsync(row);
    }

    public async Task PermanentlyDeleteClipAsync(string id)
    {
        await InitializeAsync().ConfigureAwait(false);
        var row = await _db.Connection.FindAsync<LocalPrismClip>(id).ConfigureAwait(false);
        if (row == null) return;
        await _db.Connection.DeleteAsync(row).ConfigureAwait(false);
        VaultChanged?.Invoke();
        _ = RemoteDeleteClipBestEffortAsync(id);
    }

    public async Task EmptyTrashAsync()
    {
        await InitializeAsync().ConfigureAwait(false);
        var deleted = await _db.Connection.Table<LocalPrismClip>().Where(c => c.IsDeleted).ToListAsync().ConfigureAwait(false);
        var ids = deleted.Select(d => d.Id).ToList();
        foreach (var d in deleted)
            await _db.Connection.DeleteAsync(d).ConfigureAwait(false);
        VaultChanged?.Invoke();
        foreach (var id in ids)
            _ = RemoteDeleteClipBestEffortAsync(id);
    }

    private async Task RemoteDeleteClipBestEffortAsync(string id)
    {
        var userId = CurrentUserId;
        if (string.IsNullOrEmpty(userId)) return;
        try
        {
            await _supabase.From<RemotePrismClip>()
                .Where(r => r.UserId == userId && r.Id == id)
                .Delete()
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[LinuxPrismService] Remote delete clip warning: {ex.Message}");
        }
    }

    // ── Vault Folders ─────────────────────────────────────────────────────────

    public async Task<List<PrismFolder>> GetFoldersAsync()
    {
        await InitializeAsync().ConfigureAwait(false);
        var rows = await _db.Connection.Table<LocalPrismFolder>()
            .Where(f => !f.IsDeleted)
            .OrderBy(f => f.SortOrder)
            .ThenBy(f => f.Name)
            .ToListAsync()
            .ConfigureAwait(false);
        return rows.Select(MapToFolder).ToList();
    }

    public async Task<PrismFolder> CreateFolderAsync(string name, string colorHex = PrismFolder.DefaultColorHex, string? parentId = null)
    {
        await InitializeAsync().ConfigureAwait(false);
        var count = await _db.Connection.Table<LocalPrismFolder>().Where(f => !f.IsDeleted).CountAsync().ConfigureAwait(false);
        var now = DateTime.UtcNow.Ticks;
        var row = new LocalPrismFolder
        {
            Id = Guid.NewGuid().ToString("D"),
            UserId = CurrentUserId,
            ParentId = parentId,
            Name = string.IsNullOrWhiteSpace(name) ? PrismFolder.DefaultName : name.Trim(),
            ColorHex = string.IsNullOrWhiteSpace(colorHex) ? PrismFolder.DefaultColorHex : colorHex.Trim(),
            SortOrder = count,
            IsDeleted = false,
            CreatedAtTicks = now,
            UpdatedAtTicks = now,
            SyncedAtTicks = null
        };
        await _db.Connection.InsertOrReplaceAsync(row).ConfigureAwait(false);
        FoldersChanged?.Invoke();
        _ = PushFolderBestEffortAsync(row);
        return MapToFolder(row);
    }

    public async Task RenameOrRecolorFolderAsync(string id, string name, string colorHex)
    {
        await InitializeAsync().ConfigureAwait(false);
        var row = await _db.Connection.FindAsync<LocalPrismFolder>(id).ConfigureAwait(false);
        if (row == null) return;
        row.Name = string.IsNullOrWhiteSpace(name) ? row.Name : name.Trim();
        row.ColorHex = string.IsNullOrWhiteSpace(colorHex) ? row.ColorHex : colorHex.Trim();
        row.UpdatedAtTicks = DateTime.UtcNow.Ticks;
        row.SyncedAtTicks = null;
        await _db.Connection.UpdateAsync(row).ConfigureAwait(false);
        FoldersChanged?.Invoke();
        _ = PushFolderBestEffortAsync(row);
    }

    public async Task DeleteFolderAsync(string id, bool moveClipsToUnfiled = true)
    {
        await InitializeAsync().ConfigureAwait(false);
        var row = await _db.Connection.FindAsync<LocalPrismFolder>(id).ConfigureAwait(false);
        if (row == null) return;
        row.IsDeleted = true;
        row.UpdatedAtTicks = DateTime.UtcNow.Ticks;
        row.SyncedAtTicks = null;
        await _db.Connection.UpdateAsync(row).ConfigureAwait(false);

        var clips = await _db.Connection.Table<LocalPrismClip>().Where(c => c.FolderId == id).ToListAsync().ConfigureAwait(false);
        foreach (var c in clips)
        {
            if (moveClipsToUnfiled) c.FolderId = null;
            else c.IsDeleted = true;
            c.UpdatedAtTicks = DateTime.UtcNow.Ticks;
            c.SyncedAtTicks = null;
            await _db.Connection.UpdateAsync(c).ConfigureAwait(false);
            _ = PushClipBestEffortAsync(c);
        }

        FoldersChanged?.Invoke();
        VaultChanged?.Invoke();
        _ = PushFolderBestEffortAsync(row);
    }

    // ── Local Browsing History (Zero Egress) ──────────────────────────────────

    public async Task RecordHistoryVisitAsync(string url, string title)
    {
        if (string.IsNullOrWhiteSpace(url) || !url.StartsWith("http", StringComparison.OrdinalIgnoreCase)) return;
        await InitializeAsync().ConfigureAwait(false);
        var norm = NormalizeUrlKey(url);
        var domain = PrismSearchEngineHelper.ExtractCleanDomain(url);
        var now = DateTime.UtcNow.Ticks;

        var existing = await _db.Connection.Table<LocalPrismHistoryEntry>()
            .Where(h => h.NormalizedUrl == norm)
            .FirstOrDefaultAsync()
            .ConfigureAwait(false);

        if (existing != null)
        {
            existing.VisitCount++;
            existing.LastVisitedAtTicks = now;
            if (!string.IsNullOrWhiteSpace(title) && title != "Start Page") existing.Title = title.Trim();
            await _db.Connection.UpdateAsync(existing).ConfigureAwait(false);
        }
        else
        {
            var entry = new LocalPrismHistoryEntry
            {
                Id = Guid.NewGuid().ToString("D"),
                Url = url.Trim(),
                NormalizedUrl = norm,
                Title = string.IsNullOrWhiteSpace(title) ? domain : title.Trim(),
                Domain = domain,
                FaviconUrl = $"https://www.google.com/s2/favicons?domain={Uri.EscapeDataString(domain)}&sz=64",
                VisitCount = 1,
                FirstVisitedAtTicks = now,
                LastVisitedAtTicks = now
            };
            await _db.Connection.InsertOrReplaceAsync(entry).ConfigureAwait(false);
        }

        HistoryChanged?.Invoke();
    }

    public async Task<List<PrismHistoryEntry>> GetHistoryAsync(string? search = null, int limit = 80)
    {
        await InitializeAsync().ConfigureAwait(false);
        var rows = await _db.Connection.Table<LocalPrismHistoryEntry>()
            .OrderByDescending(h => h.LastVisitedAtTicks)
            .Take(Math.Clamp(limit, 1, 500))
            .ToListAsync()
            .ConfigureAwait(false);

        var items = rows.Select(MapToHistory).ToList();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var q = search.Trim();
            items = items.Where(h =>
                h.Title.Contains(q, StringComparison.OrdinalIgnoreCase)
                || h.Domain.Contains(q, StringComparison.OrdinalIgnoreCase)
                || h.Url.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
        }
        return items;
    }

    public async Task ClearHistoryAsync(PrismHistoryClearRange range)
    {
        await InitializeAsync().ConfigureAwait(false);
        if (range == PrismHistoryClearRange.AllTime)
        {
            await _db.Connection.DeleteAllAsync<LocalPrismHistoryEntry>().ConfigureAwait(false);
        }
        else
        {
            var cutoff = range == PrismHistoryClearRange.LastHour
                ? DateTime.UtcNow.AddHours(-1).Ticks
                : DateTime.Now.Date.ToUniversalTime().Ticks;
            var toDel = await _db.Connection.Table<LocalPrismHistoryEntry>()
                .Where(h => h.LastVisitedAtTicks >= cutoff)
                .ToListAsync()
                .ConfigureAwait(false);
            foreach (var h in toDel)
                await _db.Connection.DeleteAsync(h).ConfigureAwait(false);
        }
        HistoryChanged?.Invoke();
    }

    // ── Omnibox Autocomplete ──────────────────────────────────────────────────

    public async Task<List<PrismOmniboxSuggestion>> GetOmniboxSuggestionsAsync(string query, int max = 8)
    {
        var q = (query ?? "").Trim();
        if (q.Length < 1) return [];
        await InitializeAsync().ConfigureAwait(false);

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var results = new List<PrismOmniboxSuggestion>();

        foreach (var p in await GetPinnedSitesAsync().ConfigureAwait(false))
        {
            if (p.Title.Contains(q, StringComparison.OrdinalIgnoreCase) || p.Url.Contains(q, StringComparison.OrdinalIgnoreCase))
            {
                if (seen.Add(NormalizeUrlKey(p.Url)))
                    results.Add(new PrismOmniboxSuggestion { Id = p.Id, Title = p.Title, Url = p.Url, Domain = p.Domain, Source = PrismSuggestionSource.Pin });
            }
        }

        foreach (var c in await GetClipsAsync(search: q).ConfigureAwait(false))
        {
            if (string.IsNullOrWhiteSpace(c.SourceUrl)) continue;
            if (seen.Add(NormalizeUrlKey(c.SourceUrl)))
                results.Add(new PrismOmniboxSuggestion { Id = c.Id, Title = c.Title, Url = c.SourceUrl, Domain = c.Domain, Source = PrismSuggestionSource.Vault });
        }

        foreach (var h in await GetHistoryAsync(search: q, limit: 30).ConfigureAwait(false))
        {
            if (seen.Add(NormalizeUrlKey(h.Url)))
                results.Add(new PrismOmniboxSuggestion { Id = h.Id, Title = h.Title, Url = h.Url, Domain = h.Domain, Source = PrismSuggestionSource.History, VisitCount = h.VisitCount, LastVisitedAt = h.LastVisitedAt });
        }

        return results.Take(max).ToList();
    }

    // ── Pinned Speed Dial ─────────────────────────────────────────────────────

    public async Task<List<PrismPinnedSite>> GetPinnedSitesAsync()
    {
        await InitializeAsync().ConfigureAwait(false);
        var rows = await _db.Connection.Table<LocalPrismPinnedSite>()
            .Where(p => !p.IsDeleted)
            .OrderBy(p => p.DisplayOrder)
            .ToListAsync()
            .ConfigureAwait(false);

        if (rows.Count == 0)
        {
            var seeds = PrismPinnedSite.CreateDefaultStarterSites(CurrentUserId ?? "local");
            foreach (var s in seeds)
            {
                await _db.Connection.InsertOrReplaceAsync(new LocalPrismPinnedSite
                {
                    Id = s.Id,
                    UserId = s.UserId,
                    Title = s.Title,
                    Url = s.Url,
                    Domain = s.Domain,
                    IconUrl = s.IconUrl,
                    DisplayOrder = s.DisplayOrder,
                    CreatedAtTicks = s.CreatedAtUtc.Ticks,
                    UpdatedAtTicks = s.UpdatedAtUtc.Ticks,
                    SyncedAtTicks = DateTime.UtcNow.Ticks
                }).ConfigureAwait(false);
            }
            return seeds;
        }

        return rows.Select(MapToPinnedSite).ToList();
    }

    public async Task PinSiteAsync(string url, string title)
    {
        await InitializeAsync().ConfigureAwait(false);
        var cleanUrl = url.Trim();
        if (string.IsNullOrWhiteSpace(cleanUrl)) return;
        if (!cleanUrl.StartsWith("http", StringComparison.OrdinalIgnoreCase)) cleanUrl = "https://" + cleanUrl;
        var domain = PrismSearchEngineHelper.ExtractCleanDomain(cleanUrl);
        var scope = CurrentUserId ?? "local";
        var id = PrismPinnedSite.DeterministicId(scope, cleanUrl);
        var existingCount = await _db.Connection.Table<LocalPrismPinnedSite>()
            .Where(p => !p.IsDeleted).CountAsync().ConfigureAwait(false);

        var row = new LocalPrismPinnedSite
        {
            Id = id,
            UserId = CurrentUserId,
            Title = string.IsNullOrWhiteSpace(title) ? domain : title.Trim(),
            Url = cleanUrl,
            Domain = domain,
            IconUrl = $"https://www.google.com/s2/favicons?domain={Uri.EscapeDataString(domain)}&sz=64",
            DisplayOrder = existingCount,
            IsDeleted = false,
            CreatedAtTicks = DateTime.UtcNow.Ticks,
            UpdatedAtTicks = DateTime.UtcNow.Ticks,
            SyncedAtTicks = null
        };
        await _db.Connection.InsertOrReplaceAsync(row).ConfigureAwait(false);
        PinnedSitesChanged?.Invoke();
        _ = PushPinnedSiteBestEffortAsync(row);
    }

    public async Task RemovePinnedSiteAsync(string id)
    {
        await InitializeAsync().ConfigureAwait(false);
        var row = await _db.Connection.FindAsync<LocalPrismPinnedSite>(id).ConfigureAwait(false);
        if (row == null) return;
        row.IsDeleted = true;
        row.UpdatedAtTicks = DateTime.UtcNow.Ticks;
        row.SyncedAtTicks = null;
        await _db.Connection.UpdateAsync(row).ConfigureAwait(false);
        PinnedSitesChanged?.Invoke();
        _ = PushPinnedSiteBestEffortAsync(row);
    }

    // ── Supabase Watermark Delta Sync ─────────────────────────────────────────

    public async Task SyncWithSupabaseAsync(bool force = false)
    {
        await InitializeAsync().ConfigureAwait(false);
        var userId = CurrentUserId;
        if (string.IsNullOrEmpty(userId)) return;
        if (!force && (DateTime.UtcNow - _lastSyncUtc) < TimeSpan.FromMinutes(3)) return;
        _lastSyncUtc = DateTime.UtcNow;

        try
        {
            var dirtyFolders = await _db.Connection.Table<LocalPrismFolder>()
                .Where(f => f.SyncedAtTicks == null).ToListAsync().ConfigureAwait(false);
            foreach (var f in dirtyFolders) await PushFolderBestEffortAsync(f).ConfigureAwait(false);

            var dirtyClips = await _db.Connection.Table<LocalPrismClip>()
                .Where(c => c.SyncedAtTicks == null).ToListAsync().ConfigureAwait(false);
            foreach (var c in dirtyClips) await PushClipBestEffortAsync(c).ConfigureAwait(false);

            var dirtyPins = await _db.Connection.Table<LocalPrismPinnedSite>()
                .Where(p => p.SyncedAtTicks == null).ToListAsync().ConfigureAwait(false);
            foreach (var p in dirtyPins) await PushPinnedSiteBestEffortAsync(p).ConfigureAwait(false);

            // Delta pull folders
            var qFolders = _supabase.From<RemotePrismFolder>().Where(r => r.UserId == userId);
            if (_foldersWatermarkTicks > 0)
                qFolders = qFolders.Filter("updated_at", Constants.Operator.GreaterThan, new DateTime(_foldersWatermarkTicks, DateTimeKind.Utc).ToString("O"));
            var remoteFolders = await qFolders.Limit(100).Get().ConfigureAwait(false);
            if (remoteFolders.Models.Count > 0)
            {
                foreach (var r in remoteFolders.Models)
                {
                    var upd = r.UpdatedAt.ToUniversalTime().Ticks;
                    if (upd > _foldersWatermarkTicks) _foldersWatermarkTicks = upd;
                    var local = await _db.Connection.FindAsync<LocalPrismFolder>(r.Id).ConfigureAwait(false);
                    if (local != null && local.SyncedAtTicks == null && local.UpdatedAtTicks > upd) continue;
                    await _db.Connection.InsertOrReplaceAsync(new LocalPrismFolder
                    {
                        Id = r.Id,
                        UserId = r.UserId,
                        ParentId = r.ParentId,
                        Name = r.Name,
                        ColorHex = r.ColorHex,
                        SortOrder = r.SortOrder,
                        IsDeleted = r.IsDeleted,
                        CreatedAtTicks = r.CreatedAt.ToUniversalTime().Ticks,
                        UpdatedAtTicks = upd,
                        SyncedAtTicks = DateTime.UtcNow.Ticks
                    }).ConfigureAwait(false);
                }
                FoldersChanged?.Invoke();
            }

            // Delta pull clips
            var qClips = _supabase.From<RemotePrismClip>().Where(r => r.UserId == userId);
            if (_clipsWatermarkTicks > 0)
                qClips = qClips.Filter("updated_at", Constants.Operator.GreaterThan, new DateTime(_clipsWatermarkTicks, DateTimeKind.Utc).ToString("O"));
            var remoteClips = await qClips.Limit(200).Get().ConfigureAwait(false);
            if (remoteClips.Models.Count > 0)
            {
                foreach (var r in remoteClips.Models)
                {
                    var upd = r.UpdatedAt.ToUniversalTime().Ticks;
                    if (upd > _clipsWatermarkTicks) _clipsWatermarkTicks = upd;
                    var local = await _db.Connection.FindAsync<LocalPrismClip>(r.Id).ConfigureAwait(false);
                    if (local != null && local.SyncedAtTicks == null && local.UpdatedAtTicks > upd) continue;
                    await _db.Connection.InsertOrReplaceAsync(new LocalPrismClip
                    {
                        Id = r.Id,
                        UserId = r.UserId,
                        ClipType = r.ClipType,
                        Title = r.Title,
                        SourceUrl = r.SourceUrl,
                        Domain = r.Domain,
                        ContentText = r.ContentText,
                        UserNote = r.UserNote,
                        TagsJson = JsonSerializer.Serialize(r.Tags ?? []),
                        PreviewImageUrl = r.PreviewImageUrl,
                        StoragePath = r.StoragePath,
                        ImageWidth = r.ImageWidth,
                        ImageHeight = r.ImageHeight,
                        IsFavorite = r.IsFavorite,
                        IsDeleted = r.IsDeleted,
                        TagdosNoteId = r.TagdosNoteId,
                        FolderId = r.FolderId,
                        CreatedAtTicks = r.CreatedAt.ToUniversalTime().Ticks,
                        UpdatedAtTicks = upd,
                        SyncedAtTicks = DateTime.UtcNow.Ticks
                    }).ConfigureAwait(false);
                }
                VaultChanged?.Invoke();
            }

            // Delta pull pins
            var qPins = _supabase.From<RemotePrismPinnedSite>().Where(r => r.UserId == userId);
            if (_pinsWatermarkTicks > 0)
                qPins = qPins.Filter("updated_at", Constants.Operator.GreaterThan, new DateTime(_pinsWatermarkTicks, DateTimeKind.Utc).ToString("O"));
            var remotePins = await qPins.Limit(100).Get().ConfigureAwait(false);
            if (remotePins.Models.Count > 0)
            {
                foreach (var r in remotePins.Models)
                {
                    var upd = r.UpdatedAt.ToUniversalTime().Ticks;
                    if (upd > _pinsWatermarkTicks) _pinsWatermarkTicks = upd;
                    await _db.Connection.InsertOrReplaceAsync(new LocalPrismPinnedSite
                    {
                        Id = r.Id,
                        UserId = r.UserId,
                        Title = r.Title,
                        Url = r.Url,
                        Domain = r.Domain,
                        IconUrl = r.IconUrl,
                        DisplayOrder = r.DisplayOrder,
                        IsDeleted = r.IsDeleted,
                        CreatedAtTicks = r.CreatedAt.ToUniversalTime().Ticks,
                        UpdatedAtTicks = upd,
                        SyncedAtTicks = DateTime.UtcNow.Ticks
                    }).ConfigureAwait(false);
                }
                PinnedSitesChanged?.Invoke();
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[LinuxPrismService] Sync warning: {ex.Message}");
        }
    }

    private async Task PushClipBestEffortAsync(LocalPrismClip local)
    {
        var userId = CurrentUserId;
        if (string.IsNullOrEmpty(userId)) return;
        try
        {
            local.UserId ??= userId;
            var tags = new List<string>();
            try { tags = JsonSerializer.Deserialize<List<string>>(local.TagsJson) ?? []; } catch { }

            var remote = new RemotePrismClip
            {
                Id = local.Id,
                UserId = userId,
                ClipType = local.ClipType,
                Title = local.Title,
                SourceUrl = local.SourceUrl,
                Domain = local.Domain,
                ContentText = local.ContentText,
                UserNote = local.UserNote,
                Tags = tags,
                PreviewImageUrl = local.PreviewImageUrl,
                StoragePath = local.StoragePath,
                ImageWidth = local.ImageWidth,
                ImageHeight = local.ImageHeight,
                IsFavorite = local.IsFavorite,
                IsDeleted = local.IsDeleted,
                TagdosNoteId = local.TagdosNoteId,
                FolderId = local.FolderId,
                CreatedAt = new DateTime(local.CreatedAtTicks, DateTimeKind.Utc),
                UpdatedAt = new DateTime(local.UpdatedAtTicks, DateTimeKind.Utc)
            };

            await _supabase.From<RemotePrismClip>()
                .Upsert(remote, new QueryOptions { Returning = QueryOptions.ReturnType.Minimal })
                .ConfigureAwait(false);

            local.SyncedAtTicks = DateTime.UtcNow.Ticks;
            await _db.Connection.UpdateAsync(local).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[LinuxPrismService] Push clip warning: {ex.Message}");
        }
    }

    private async Task PushFolderBestEffortAsync(LocalPrismFolder local)
    {
        var userId = CurrentUserId;
        if (string.IsNullOrEmpty(userId)) return;
        try
        {
            local.UserId ??= userId;
            var remote = new RemotePrismFolder
            {
                Id = local.Id,
                UserId = userId,
                ParentId = local.ParentId,
                Name = local.Name,
                ColorHex = local.ColorHex,
                SortOrder = local.SortOrder,
                IsDeleted = local.IsDeleted,
                CreatedAt = new DateTime(local.CreatedAtTicks, DateTimeKind.Utc),
                UpdatedAt = new DateTime(local.UpdatedAtTicks, DateTimeKind.Utc)
            };
            await _supabase.From<RemotePrismFolder>()
                .Upsert(remote, new QueryOptions { Returning = QueryOptions.ReturnType.Minimal })
                .ConfigureAwait(false);
            local.SyncedAtTicks = DateTime.UtcNow.Ticks;
            await _db.Connection.UpdateAsync(local).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[LinuxPrismService] Push folder warning: {ex.Message}");
        }
    }

    private async Task PushPinnedSiteBestEffortAsync(LocalPrismPinnedSite local)
    {
        var userId = CurrentUserId;
        if (string.IsNullOrEmpty(userId)) return;
        try
        {
            local.UserId ??= userId;
            var remote = new RemotePrismPinnedSite
            {
                Id = local.Id,
                UserId = userId,
                Title = local.Title,
                Url = local.Url,
                Domain = local.Domain,
                IconUrl = local.IconUrl,
                DisplayOrder = local.DisplayOrder,
                IsDeleted = local.IsDeleted,
                CreatedAt = new DateTime(local.CreatedAtTicks, DateTimeKind.Utc),
                UpdatedAt = new DateTime(local.UpdatedAtTicks, DateTimeKind.Utc)
            };
            await _supabase.From<RemotePrismPinnedSite>()
                .Upsert(remote, new QueryOptions { Returning = QueryOptions.ReturnType.Minimal })
                .ConfigureAwait(false);
            local.SyncedAtTicks = DateTime.UtcNow.Ticks;
            await _db.Connection.UpdateAsync(local).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[LinuxPrismService] Push pinned site warning: {ex.Message}");
        }
    }

    // ── Smart Co-Pilot (Local Ollama + Offline Extractive) ────────────────────

    public async Task<PrismCoPilotTurn> RunCoPilotAsync(
        PrismCoPilotAction action,
        string pageTitle,
        string sourceUrl,
        string customPrompt = "",
        string contextText = "",
        string selectedText = "")
    {
        var instruction = action switch
        {
            PrismCoPilotAction.TldrSummary => "Provide a crisp TL;DR summary with 3-5 bullet takeaways.",
            PrismCoPilotAction.ExtractTasks => "Extract concrete, actionable follow-up tasks as a short checklist.",
            PrismCoPilotAction.KeyFactsAndNumbers => "List key facts, dates, entities, metrics, and numbers from the text.",
            PrismCoPilotAction.ExplainSelection => string.IsNullOrWhiteSpace(customPrompt) ? "Explain the selected passage clearly and concisely." : customPrompt.Trim(),
            _ => string.IsNullOrWhiteSpace(customPrompt) ? "Explain the main point clearly and concisely." : customPrompt.Trim()
        };

        var effectiveText = !string.IsNullOrWhiteSpace(selectedText) && action == PrismCoPilotAction.ExplainSelection
            ? selectedText
            : contextText;

        // 1. Try local Ollama first (127.0.0.1:11434)
        var ollamaModel = await DetectOllamaModelAsync().ConfigureAwait(false);
        if (!string.IsNullOrEmpty(ollamaModel))
        {
            try
            {
                var snippet = effectiveText.Length > 5000 ? effectiveText[..5000] : effectiveText;
                var prompt = $"Page: {pageTitle}\nURL: {sourceUrl}\nTask: {instruction}\nContext:\n{snippet}";
                using var resp = await _ollamaClient.PostAsJsonAsync("http://127.0.0.1:11434/api/generate", new
                {
                    model = ollamaModel,
                    prompt,
                    stream = false
                }).ConfigureAwait(false);

                if (resp.IsSuccessStatusCode)
                {
                    using var doc = await JsonDocument.ParseAsync(await resp.Content.ReadAsStreamAsync().ConfigureAwait(false)).ConfigureAwait(false);
                    var generated = doc.RootElement.TryGetProperty("response", out var r) ? r.GetString() : null;
                    if (!string.IsNullOrWhiteSpace(generated))
                    {
                        return new PrismCoPilotTurn
                        {
                            Prompt = instruction,
                            ResponseMarkdown = generated.Trim(),
                            EngineBadge = $"Ollama · {ollamaModel}",
                            PageTitle = pageTitle,
                            SourceUrl = sourceUrl,
                            CreatedAtUtc = DateTime.UtcNow
                        };
                    }
                }
            }
            catch { }
        }

        // 2. Enhanced Offline Extractive Synthesis over real page content
        var domain = PrismSearchEngineHelper.ExtractCleanDomain(sourceUrl);
        var sb = new StringBuilder();
        var bullets = new List<string>();
        var tasks = new List<string>();

        var sentences = effectiveText
            .Split(['.', '!', '?', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .Select(s => System.Text.RegularExpressions.Regex.Replace(s, @"\s+", " ").Trim())
            .Where(s => s.Length is >= 32 and <= 260)
            .Distinct()
            .ToList();

        if (action == PrismCoPilotAction.KeyFactsAndNumbers)
        {
            bullets = sentences
                .OrderByDescending(s => s.Count(char.IsDigit) * 3 + (s.Contains('%') ? 4 : 0) + (s.Contains('$') || s.Contains('€') ? 3 : 0))
                .Take(5)
                .ToList();
        }
        else if (!string.IsNullOrWhiteSpace(customPrompt))
        {
            var qWords = customPrompt.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => w.Length >= 4).ToList();
            bullets = sentences
                .OrderByDescending(s => qWords.Count(w => s.Contains(w, StringComparison.OrdinalIgnoreCase)))
                .Take(4)
                .ToList();
        }
        else
        {
            bullets = sentences.Take(5).ToList();
        }

        switch (action)
        {
            case PrismCoPilotAction.ExtractTasks:
                tasks.Add($"Review key claims on {(string.IsNullOrEmpty(pageTitle) ? domain : pageTitle)}");
                tasks.Add($"Save structured notes from {domain} to TagDoS (#prism)");
                foreach (var b in bullets.Take(2))
                    tasks.Add($"Verify / follow up: {(b.Length > 110 ? b[..107] + "…" : b)}");
                sb.AppendLine("Actionable checklist:");
                foreach (var t in tasks) sb.AppendLine($"• [ ] {t}");
                break;

            case PrismCoPilotAction.KeyFactsAndNumbers:
                sb.AppendLine($"Key facts & figures ({domain}):");
                if (bullets.Count > 0)
                    foreach (var b in bullets) sb.AppendLine($"• {b}");
                else
                    sb.AppendLine("• Open a text-rich page or start Ollama locally (127.0.0.1:11434) for deep fact extraction.");
                break;

            default:
                sb.AppendLine($"Brief for {(string.IsNullOrEmpty(pageTitle) ? sourceUrl : pageTitle)}:");
                if (bullets.Count > 0)
                    foreach (var b in bullets) sb.AppendLine($"• {b}");
                else
                {
                    sb.AppendLine($"• Domain: {(string.IsNullOrEmpty(domain) ? "local" : domain)}");
                    sb.AppendLine("• No body text detected yet. Navigate to an article or start Ollama locally for LLM synthesis.");
                }
                break;
        }

        return new PrismCoPilotTurn
        {
            Prompt = instruction,
            ResponseMarkdown = sb.ToString().Trim(),
            KeyBullets = bullets,
            SuggestedTasks = tasks,
            EngineBadge = "Offline Extractive",
            PageTitle = pageTitle,
            SourceUrl = sourceUrl,
            CreatedAtUtc = DateTime.UtcNow
        };
    }

    private async Task<string?> DetectOllamaModelAsync()
    {
        try
        {
            using var resp = await _probeClient.GetAsync("http://127.0.0.1:11434/api/tags").ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) return null;
            using var doc = await JsonDocument.ParseAsync(await resp.Content.ReadAsStreamAsync().ConfigureAwait(false)).ConfigureAwait(false);
            if (doc.RootElement.TryGetProperty("models", out var arr) && arr.ValueKind == JsonValueKind.Array && arr.GetArrayLength() > 0)
                return arr[0].TryGetProperty("name", out var n) ? n.GetString() : null;
        }
        catch { }
        return null;
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    private static List<string> CleanTags(IEnumerable<string> tags) =>
        tags.Select(t => t.Trim().TrimStart('#').ToLowerInvariant())
            .Where(t => !string.IsNullOrWhiteSpace(t))
            .Distinct()
            .Take(12)
            .ToList();

    private static string NormalizeUrlKey(string? url)
    {
        var s = (url ?? "").Trim().TrimEnd('/').ToLowerInvariant();
        if (s.StartsWith("http://", StringComparison.Ordinal)) s = "https://" + s[7..];
        var hashIdx = s.IndexOf('#');
        if (hashIdx >= 0) s = s[..hashIdx];
        return s;
    }

    private static PrismClip MapToClip(LocalPrismClip r)
    {
        var tags = new List<string>();
        try { tags = JsonSerializer.Deserialize<List<string>>(r.TagsJson) ?? []; } catch { }
        return new PrismClip
        {
            Id = r.Id,
            UserId = r.UserId,
            ClipType = PrismClipTypeExtensions.FromRawValue(r.ClipType),
            Title = r.Title,
            SourceUrl = r.SourceUrl,
            Domain = r.Domain,
            ContentText = r.ContentText,
            UserNote = r.UserNote,
            Tags = tags,
            PreviewImageUrl = r.PreviewImageUrl,
            StoragePath = r.StoragePath,
            ImageWidth = r.ImageWidth,
            ImageHeight = r.ImageHeight,
            IsFavorite = r.IsFavorite,
            IsDeleted = r.IsDeleted,
            TagdosNoteId = r.TagdosNoteId,
            FolderId = r.FolderId,
            CreatedAtUtc = new DateTime(r.CreatedAtTicks, DateTimeKind.Utc),
            UpdatedAtUtc = new DateTime(r.UpdatedAtTicks, DateTimeKind.Utc)
        };
    }

    private static PrismFolder MapToFolder(LocalPrismFolder r) => new()
    {
        Id = r.Id,
        UserId = r.UserId,
        ParentId = r.ParentId,
        Name = r.Name,
        ColorHex = r.ColorHex,
        SortOrder = r.SortOrder,
        IsDeleted = r.IsDeleted,
        CreatedAtUtc = new DateTime(r.CreatedAtTicks, DateTimeKind.Utc),
        UpdatedAtUtc = new DateTime(r.UpdatedAtTicks, DateTimeKind.Utc)
    };

    private static PrismPinnedSite MapToPinnedSite(LocalPrismPinnedSite r) => new()
    {
        Id = r.Id,
        UserId = r.UserId,
        Title = r.Title,
        Url = r.Url,
        Domain = r.Domain,
        IconUrl = r.IconUrl,
        DisplayOrder = r.DisplayOrder,
        IsDeleted = r.IsDeleted,
        CreatedAtUtc = new DateTime(r.CreatedAtTicks, DateTimeKind.Utc),
        UpdatedAtUtc = new DateTime(r.UpdatedAtTicks, DateTimeKind.Utc)
    };

    private static PrismHistoryEntry MapToHistory(LocalPrismHistoryEntry r) => new()
    {
        Id = r.Id,
        Url = r.Url,
        NormalizedUrl = r.NormalizedUrl,
        Title = r.Title,
        Domain = r.Domain,
        FaviconUrl = r.FaviconUrl,
        VisitCount = r.VisitCount,
        FirstVisitedAt = new DateTime(r.FirstVisitedAtTicks, DateTimeKind.Utc),
        LastVisitedAt = new DateTime(r.LastVisitedAtTicks, DateTimeKind.Utc)
    };
}
