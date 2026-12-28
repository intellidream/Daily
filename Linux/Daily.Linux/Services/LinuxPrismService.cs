using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Daily.Models;
using Daily.Services;
using Supabase.Postgrest;

namespace Daily.Linux.Services;

/// <summary>
/// Local-first SQLite + lean-egress Supabase sync service for Prism (Clips Vault, Pinned Speed Dial)
/// plus Co-Pilot synthesis via local Ollama (127.0.0.1:11434) with deterministic offline extractive fallback.
/// </summary>
public sealed class LinuxPrismService
{
    private readonly IDatabaseService _db;
    private readonly Supabase.Client _supabase;
    private readonly HttpClient _ollamaClient = new() { Timeout = TimeSpan.FromSeconds(18) };
    private readonly HttpClient _probeClient = new() { Timeout = TimeSpan.FromSeconds(2) };
    private bool _initialized;
    private DateTime _lastSyncUtc = DateTime.MinValue;
    private long _clipsWatermarkTicks;
    private long _pinsWatermarkTicks;

    public event Action? VaultChanged;
    public event Action? PinnedSitesChanged;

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
        await _db.Connection.CreateTableAsync<LocalPrismPinnedSite>().ConfigureAwait(false);
        _initialized = true;
    }

    public async Task<List<PrismClip>> GetClipsAsync(string? filter = null, string? search = null)
    {
        await InitializeAsync().ConfigureAwait(false);
        var rows = await _db.Connection.Table<LocalPrismClip>()
            .Where(c => !c.IsDeleted)
            .OrderByDescending(c => c.UpdatedAtTicks)
            .ToListAsync()
            .ConfigureAwait(false);

        var items = rows.Select(MapToClip).ToList();

        if (!string.IsNullOrWhiteSpace(filter) && !filter.Equals("all", StringComparison.OrdinalIgnoreCase))
        {
            if (filter.Equals("favorites", StringComparison.OrdinalIgnoreCase))
                items = items.Where(c => c.IsFavorite).ToList();
            else
                items = items.Where(c => c.ClipType.ToRawValue().Equals(filter, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var q = search.Trim();
            items = items.Where(c =>
                c.Title.Contains(q, StringComparison.OrdinalIgnoreCase)
                || c.Domain.Contains(q, StringComparison.OrdinalIgnoreCase)
                || c.ContentText.Contains(q, StringComparison.OrdinalIgnoreCase)
                || c.UserNote.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        return items;
    }

    public async Task<PrismClip> SaveClipAsync(
        string url,
        string title,
        PrismClipType type = PrismClipType.Link,
        string contentText = "",
        string userNote = "",
        List<string>? tags = null)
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
            CreatedAtTicks = now.Ticks
        };

        local.Title = string.IsNullOrWhiteSpace(title) ? (string.IsNullOrWhiteSpace(domain) ? cleanUrl : domain) : title.Trim();
        local.Domain = domain;
        if (!string.IsNullOrWhiteSpace(contentText)) local.ContentText = contentText.Trim();
        if (!string.IsNullOrWhiteSpace(userNote)) local.UserNote = userNote.Trim();
        if (tags != null && tags.Count > 0) local.TagsJson = JsonSerializer.Serialize(tags);
        local.UpdatedAtTicks = now.Ticks;
        local.SyncedAtTicks = null;

        await _db.Connection.InsertOrReplaceAsync(local).ConfigureAwait(false);
        VaultChanged?.Invoke();
        _ = PushClipBestEffortAsync(local);
        return MapToClip(local);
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
    }

    public async Task SyncWithSupabaseAsync(bool force = false)
    {
        await InitializeAsync().ConfigureAwait(false);
        var userId = CurrentUserId;
        if (string.IsNullOrEmpty(userId)) return;
        if (!force && (DateTime.UtcNow - _lastSyncUtc) < TimeSpan.FromMinutes(3)) return;
        _lastSyncUtc = DateTime.UtcNow;

        try
        {
            // Push dirty clips first
            var dirtyClips = await _db.Connection.Table<LocalPrismClip>()
                .Where(c => c.SyncedAtTicks == null)
                .ToListAsync()
                .ConfigureAwait(false);
            foreach (var c in dirtyClips)
                await PushClipBestEffortAsync(c).ConfigureAwait(false);

            // Watermark delta pull for clips
            var qClips = _supabase.From<RemotePrismClip>()
                .Where(r => r.UserId == userId);
            if (_clipsWatermarkTicks > 0)
            {
                var wm = new DateTime(_clipsWatermarkTicks, DateTimeKind.Utc).ToString("O");
                qClips = qClips.Filter("updated_at", Constants.Operator.GreaterThan, wm);
            }
            var remoteClips = await qClips.Limit(200).Get().ConfigureAwait(false);
            if (remoteClips.Models.Count > 0)
            {
                foreach (var r in remoteClips.Models)
                {
                    var upd = r.UpdatedAt.ToUniversalTime().Ticks;
                    if (upd > _clipsWatermarkTicks) _clipsWatermarkTicks = upd;

                    var local = await _db.Connection.FindAsync<LocalPrismClip>(r.Id).ConfigureAwait(false);
                    if (local != null && local.SyncedAtTicks == null && local.UpdatedAtTicks > upd)
                        continue;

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

            // Watermark delta pull for pinned sites
            var qPins = _supabase.From<RemotePrismPinnedSite>()
                .Where(r => r.UserId == userId);
            if (_pinsWatermarkTicks > 0)
            {
                var wm = new DateTime(_pinsWatermarkTicks, DateTimeKind.Utc).ToString("O");
                qPins = qPins.Filter("updated_at", Constants.Operator.GreaterThan, wm);
            }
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
            Console.Error.WriteLine($"[LinuxPrismService] Push warning: {ex.Message}");
        }
    }

    public async Task<PrismCoPilotTurn> RunCoPilotAsync(
        PrismCoPilotAction action,
        string pageTitle,
        string sourceUrl,
        string customPrompt = "",
        string contextText = "")
    {
        var instruction = action switch
        {
            PrismCoPilotAction.TldrSummary => "Provide a concise TL;DR summary with 3-5 bullet takeaways.",
            PrismCoPilotAction.ExtractTasks => "Extract concrete, actionable follow-up tasks as a short bullet list.",
            PrismCoPilotAction.KeyFactsAndNumbers => "List key facts, dates, entities, and numbers found or relevant.",
            _ => string.IsNullOrWhiteSpace(customPrompt) ? "Explain the main point clearly and concisely." : customPrompt.Trim()
        };

        // 1. Try local Ollama first (127.0.0.1:11434) with 2s availability probe
        var ollamaModel = await DetectOllamaModelAsync().ConfigureAwait(false);
        if (!string.IsNullOrEmpty(ollamaModel))
        {
            try
            {
                var snippet = contextText.Length > 3000 ? contextText[..3000] : contextText;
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

        // 2. Deterministic offline extractive fallback (0 egress, instant)
        var domain = PrismSearchEngineHelper.ExtractCleanDomain(sourceUrl);
        var sb = new StringBuilder();
        var bullets = new List<string>();
        var tasks = new List<string>();

        if (!string.IsNullOrWhiteSpace(contextText))
        {
            var sentences = contextText
                .Split(['.', '!', '?', '\n'], StringSplitOptions.RemoveEmptyEntries)
                .Select(s => s.Trim())
                .Where(s => s.Length > 28)
                .Distinct()
                .Take(4)
                .ToList();
            bullets.AddRange(sentences.Select(s => s.Length > 180 ? s[..177] + "…" : s));
        }

        switch (action)
        {
            case PrismCoPilotAction.ExtractTasks:
                tasks.Add($"Review key claims on {(string.IsNullOrEmpty(pageTitle) ? domain : pageTitle)}");
                tasks.Add($"Capture highlights from {domain} to TagDoS (#prism)");
                if (bullets.Count > 0) tasks.Add($"Follow up on: {bullets[0]}");
                sb.AppendLine("Suggested action items (offline synthesis):");
                foreach (var t in tasks) sb.AppendLine($"• [ ] {t}");
                break;

            case PrismCoPilotAction.KeyFactsAndNumbers:
                sb.AppendLine($"Source: {(string.IsNullOrEmpty(pageTitle) ? "(Untitled page)" : pageTitle)} ({domain})");
                if (bullets.Count > 0)
                    foreach (var b in bullets) sb.AppendLine($"• {b}");
                else
                    sb.AppendLine("• Paste article text or connect local Ollama (127.0.0.1:11434) for deep fact extraction.");
                break;

            default:
                sb.AppendLine($"Offline brief for {(string.IsNullOrEmpty(pageTitle) ? sourceUrl : pageTitle)}:");
                if (bullets.Count > 0)
                    foreach (var b in bullets) sb.AppendLine($"• {b}");
                else
                {
                    sb.AppendLine($"• Domain: {(string.IsNullOrEmpty(domain) ? "local" : domain)}");
                    sb.AppendLine("• Save to Vault to index notes or start Ollama locally for full LLM summaries.");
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
            {
                return arr[0].TryGetProperty("name", out var n) ? n.GetString() : null;
            }
        }
        catch { }
        return null;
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
}
