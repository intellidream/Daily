using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Daily.Models;

namespace Daily.Services
{
    /// <summary>
    /// Local-first SQLite + Lean-Egress Supabase REST service for Poesis (`PERSONAL LOG // FOLIO`).
    /// ZERO Realtime subscriptions; delta sync via `updated_at.gt.&lt;watermark&gt;` with 3-min cooldown;
    /// all writes send `Prefer: return=minimal` and debounce 1.5s during editing.
    /// </summary>
    public class PoesisService : IPoesisService
    {
        private const string RestBase = "https://akkfouifxztnfwwiclwg.supabase.co/rest/v1";
        private const string AnonKey = "sb_publishable_6FzrRSdmsH4arDhZS09PSQ_QK_I31DG";
        private static readonly TimeSpan SyncCooldown = TimeSpan.FromMinutes(3);

        private readonly IDatabaseService _db;
        private readonly Supabase.Client? _supabaseClient;
        private readonly HttpClient _http = new();
        private CancellationTokenSource? _pushCts;
        private DateTime _lastSyncUtc = DateTime.MinValue;
        private string? _entriesWatermark;
        private string? _collectionsWatermark;
        private bool _initialized;

        public event EventHandler? DataChanged;

        public PoesisService(IDatabaseService db, Supabase.Client? supabaseClient = null)
        {
            _db = db;
            _supabaseClient = supabaseClient;
        }

        private string? CurrentUserId => _supabaseClient?.Auth?.CurrentUser?.Id;
        private string? CurrentAccessToken => _supabaseClient?.Auth?.CurrentSession?.AccessToken;

        public async Task InitializeAsync()
        {
            if (_initialized) return;
            await _db.InitializeAsync().ConfigureAwait(false);
            await _db.Connection.CreateTableAsync<LocalPoesisCollection>().ConfigureAwait(false);
            await _db.Connection.CreateTableAsync<LocalPoesisEntry>().ConfigureAwait(false);
            _initialized = true;
        }

        public async Task<List<LocalPoesisEntry>> GetActiveEntriesAsync()
        {
            await InitializeAsync().ConfigureAwait(false);
            var rows = await _db.Connection.Table<LocalPoesisEntry>()
                .Where(e => !e.IsDeleted)
                .ToListAsync()
                .ConfigureAwait(false);
            return rows
                .OrderByDescending(e => e.IsPinned)
                .ThenBy(e => e.SortOrder.HasValue ? 0 : 1)
                .ThenBy(e => e.SortOrder ?? double.MaxValue)
                .ThenByDescending(e => e.WrittenAtIso, StringComparer.Ordinal)
                .ToList();
        }

        public async Task<List<LocalPoesisEntry>> GetTrashedEntriesAsync()
        {
            await InitializeAsync().ConfigureAwait(false);
            return await _db.Connection.Table<LocalPoesisEntry>()
                .Where(e => e.IsDeleted)
                .OrderByDescending(e => e.UpdatedAtIso)
                .ToListAsync()
                .ConfigureAwait(false);
        }

        public async Task<List<LocalPoesisCollection>> GetActiveCollectionsAsync()
        {
            await InitializeAsync().ConfigureAwait(false);
            return await _db.Connection.Table<LocalPoesisCollection>()
                .Where(c => !c.IsDeleted)
                .OrderBy(c => c.SortOrder)
                .ToListAsync()
                .ConfigureAwait(false);
        }

        public async Task<LocalPoesisCollection> CreateCollectionAsync(string title, string colorHex = "#A78BFA")
        {
            await InitializeAsync().ConfigureAwait(false);
            var now = DateTime.UtcNow.ToString("O");
            var col = new LocalPoesisCollection
            {
                Id = Guid.NewGuid().ToString(),
                UserId = CurrentUserId,
                Title = string.IsNullOrWhiteSpace(title) ? "New Folio" : title.Trim(),
                ColorHex = colorHex,
                CreatedAtIso = now,
                UpdatedAtIso = now,
                IsDirty = true
            };
            await _db.Connection.InsertOrReplaceAsync(col).ConfigureAwait(false);
            DataChanged?.Invoke(this, EventArgs.Empty);
            SchedulePush(TimeSpan.FromSeconds(1.5));
            return col;
        }

        public async Task<LocalPoesisEntry> UpsertEntryAsync(LocalPoesisEntry entry, bool immediatePush = false)
        {
            await InitializeAsync().ConfigureAwait(false);
            var existing = await _db.Connection.FindAsync<LocalPoesisEntry>(entry.Id).ConfigureAwait(false);
            if (!entry.SortOrder.HasValue)
            {
                if (existing?.SortOrder.HasValue == true)
                {
                    entry.SortOrder = existing.SortOrder;
                }
                else if (existing == null)
                {
                    var active = await _db.Connection.Table<LocalPoesisEntry>().Where(e => !e.IsDeleted).ToListAsync().ConfigureAwait(false);
                    var minOrder = active.Where(e => e.SortOrder.HasValue).Select(e => e.SortOrder!.Value).DefaultIfEmpty(double.NaN).Min();
                    if (!double.IsNaN(minOrder))
                        entry.SortOrder = minOrder - 1000.0;
                }
            }
            entry.UserId ??= CurrentUserId;
            entry.UpdatedAtIso = DateTime.UtcNow.ToString("O");
            entry.RecomputeDerived();
            entry.IsDirty = true;
            await _db.Connection.InsertOrReplaceAsync(entry).ConfigureAwait(false);
            DataChanged?.Invoke(this, EventArgs.Empty);
            SchedulePush(immediatePush ? TimeSpan.FromMilliseconds(200) : TimeSpan.FromSeconds(1.5));
            return entry;
        }

        public async Task ReorderEntryAsync(IList<string> visibleIds, string movedId, int toIndex)
        {
            await InitializeAsync().ConfigureAwait(false);
            var active = await GetActiveEntriesAsync().ConfigureAwait(false);
            if (active.Count == 0) return;
            var now = DateTime.UtcNow.ToString("O");

            if (active.Any(e => !e.SortOrder.HasValue))
            {
                for (int i = 0; i < active.Count; i++)
                {
                    active[i].SortOrder = (i + 1) * 1000.0;
                    active[i].UpdatedAtIso = now;
                    active[i].IsDirty = true;
                    await _db.Connection.UpdateAsync(active[i]).ConfigureAwait(false);
                }
            }

            var byId = active.ToDictionary(e => e.Id);
            var remaining = visibleIds.Where(id => id != movedId).ToList();
            var clamped = Math.Clamp(toIndex, 0, remaining.Count);
            double? prev = clamped > 0 && byId.TryGetValue(remaining[clamped - 1], out var pEntry) ? pEntry.SortOrder : null;
            double? next = clamped < remaining.Count && byId.TryGetValue(remaining[clamped], out var nEntry) ? nEntry.SortOrder : null;

            bool needsRebalance = prev.HasValue && next.HasValue && (next.Value - prev.Value) <= 0.0001;
            if (needsRebalance)
            {
                remaining.Insert(clamped, movedId);
                var baseVal = remaining.Where(id => byId.ContainsKey(id) && byId[id].SortOrder.HasValue)
                    .Select(id => byId[id].SortOrder!.Value).DefaultIfEmpty(1000.0).Min();
                for (int i = 0; i < remaining.Count; i++)
                {
                    if (byId.TryGetValue(remaining[i], out var item))
                    {
                        item.SortOrder = baseVal + i * 1000.0;
                        item.UpdatedAtIso = now;
                        item.IsDirty = true;
                        await _db.Connection.UpdateAsync(item).ConfigureAwait(false);
                    }
                }
            }
            else if (byId.TryGetValue(movedId, out var moved))
            {
                moved.SortOrder = (prev.HasValue, next.HasValue) switch
                {
                    (true, true) => (prev!.Value + next!.Value) / 2.0,
                    (false, true) => next!.Value - 1000.0,
                    (true, false) => prev!.Value + 1000.0,
                    _ => 1000.0
                };
                moved.UpdatedAtIso = now;
                moved.IsDirty = true;
                await _db.Connection.UpdateAsync(moved).ConfigureAwait(false);
            }

            DataChanged?.Invoke(this, EventArgs.Empty);
            SchedulePush(TimeSpan.FromMilliseconds(400));
        }

        public async Task SoftDeleteEntryAsync(string id)
        {
            await InitializeAsync().ConfigureAwait(false);
            var existing = await _db.Connection.FindAsync<LocalPoesisEntry>(id).ConfigureAwait(false);
            if (existing == null) return;
            existing.IsDeleted = true;
            existing.IsPinned = false;
            existing.UpdatedAtIso = DateTime.UtcNow.ToString("O");
            existing.IsDirty = true;
            await _db.Connection.UpdateAsync(existing).ConfigureAwait(false);
            DataChanged?.Invoke(this, EventArgs.Empty);
            SchedulePush(TimeSpan.FromMilliseconds(400));
        }

        public async Task RestoreEntryAsync(string id)
        {
            await InitializeAsync().ConfigureAwait(false);
            var existing = await _db.Connection.FindAsync<LocalPoesisEntry>(id).ConfigureAwait(false);
            if (existing == null) return;
            existing.IsDeleted = false;
            existing.UpdatedAtIso = DateTime.UtcNow.ToString("O");
            existing.IsDirty = true;
            await _db.Connection.UpdateAsync(existing).ConfigureAwait(false);
            DataChanged?.Invoke(this, EventArgs.Empty);
            SchedulePush(TimeSpan.FromMilliseconds(400));
        }

        public async Task PermanentlyDeleteEntryAsync(string id)
        {
            await InitializeAsync().ConfigureAwait(false);
            await _db.Connection.DeleteAsync<LocalPoesisEntry>(id).ConfigureAwait(false);
            DataChanged?.Invoke(this, EventArgs.Empty);

            var userId = CurrentUserId;
            var token = CurrentAccessToken;
            if (!string.IsNullOrWhiteSpace(userId) && !string.IsNullOrWhiteSpace(token))
            {
                try
                {
                    using var req = new HttpRequestMessage(
                        HttpMethod.Delete,
                        $"{RestBase}/poesis_entries?id=eq.{Uri.EscapeDataString(id)}&user_id=eq.{Uri.EscapeDataString(userId)}"
                    );
                    req.Headers.Add("apikey", AnonKey);
                    req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                    req.Headers.Add("Prefer", "return=minimal");
                    await _http.SendAsync(req).ConfigureAwait(false);
                }
                catch { }
            }
        }

        public async Task EmptyTrashAsync()
        {
            await InitializeAsync().ConfigureAwait(false);
            var trashed = await _db.Connection.Table<LocalPoesisEntry>()
                .Where(e => e.IsDeleted)
                .ToListAsync()
                .ConfigureAwait(false);
            foreach (var row in trashed)
            {
                await _db.Connection.DeleteAsync<LocalPoesisEntry>(row.Id).ConfigureAwait(false);
            }
            DataChanged?.Invoke(this, EventArgs.Empty);

            var userId = CurrentUserId;
            var token = CurrentAccessToken;
            if (!string.IsNullOrWhiteSpace(userId) && !string.IsNullOrWhiteSpace(token))
            {
                try
                {
                    using var req = new HttpRequestMessage(
                        HttpMethod.Delete,
                        $"{RestBase}/poesis_entries?user_id=eq.{Uri.EscapeDataString(userId)}&is_deleted=eq.true"
                    );
                    req.Headers.Add("apikey", AnonKey);
                    req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                    req.Headers.Add("Prefer", "return=minimal");
                    await _http.SendAsync(req).ConfigureAwait(false);
                }
                catch { }
            }
        }

        public async Task ToggleFavoriteAsync(string id)
        {
            await InitializeAsync().ConfigureAwait(false);
            var existing = await _db.Connection.FindAsync<LocalPoesisEntry>(id).ConfigureAwait(false);
            if (existing == null) return;
            existing.IsFavorite = !existing.IsFavorite;
            existing.UpdatedAtIso = DateTime.UtcNow.ToString("O");
            existing.IsDirty = true;
            await _db.Connection.UpdateAsync(existing).ConfigureAwait(false);
            DataChanged?.Invoke(this, EventArgs.Empty);
            SchedulePush(TimeSpan.FromSeconds(1.5));
        }

        public async Task ToggleVeiledAsync(string id)
        {
            await InitializeAsync().ConfigureAwait(false);
            var existing = await _db.Connection.FindAsync<LocalPoesisEntry>(id).ConfigureAwait(false);
            if (existing == null) return;
            existing.IsVeiled = !existing.IsVeiled;
            existing.UpdatedAtIso = DateTime.UtcNow.ToString("O");
            existing.IsDirty = true;
            await _db.Connection.UpdateAsync(existing).ConfigureAwait(false);
            DataChanged?.Invoke(this, EventArgs.Empty);
            SchedulePush(TimeSpan.FromSeconds(1.5));
        }

        private void SchedulePush(TimeSpan delay)
        {
            _pushCts?.Cancel();
            var cts = new CancellationTokenSource();
            _pushCts = cts;
            _ = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(delay, cts.Token).ConfigureAwait(false);
                    await PushDirtyAsync().ConfigureAwait(false);
                }
                catch { }
            });
        }

        public async Task SyncWithSupabaseAsync(bool force = false)
        {
            await InitializeAsync().ConfigureAwait(false);
            if (!force && DateTime.UtcNow - _lastSyncUtc < SyncCooldown) return;
            var userId = CurrentUserId;
            if (string.IsNullOrWhiteSpace(userId)) return;
            _lastSyncUtc = DateTime.UtcNow;

            await PushDirtyAsync().ConfigureAwait(false);

            var token = CurrentAccessToken;
            if (string.IsNullOrWhiteSpace(token)) return;

            try
            {
                // Delta pull entries
                var url = $"{RestBase}/poesis_entries?select=*&user_id=eq.{Uri.EscapeDataString(userId)}&order=updated_at.asc";
                if (!force && !string.IsNullOrWhiteSpace(_entriesWatermark))
                {
                    url += $"&updated_at=gt.{Uri.EscapeDataString(_entriesWatermark)}";
                }
                using var req = new HttpRequestMessage(HttpMethod.Get, url);
                req.Headers.Add("apikey", AnonKey);
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                using var resp = await _http.SendAsync(req).ConfigureAwait(false);
                if (resp.IsSuccessStatusCode)
                {
                    var body = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                    using var doc = JsonDocument.Parse(body);
                    var dirtyIds = (await _db.Connection.Table<LocalPoesisEntry>().Where(e => e.IsDirty).ToListAsync().ConfigureAwait(false))
                        .Select(e => e.Id).ToHashSet();

                    string? maxWm = _entriesWatermark;
                    foreach (var el in doc.RootElement.EnumerateArray())
                    {
                        var id = el.GetProperty("id").GetString() ?? "";
                        if (string.IsNullOrEmpty(id) || dirtyIds.Contains(id)) continue;
                        var upd = el.TryGetProperty("updated_at", out var u) ? u.GetString() ?? "" : "";
                        if (!string.IsNullOrEmpty(upd) && (maxWm == null || string.CompareOrdinal(upd, maxWm) > 0))
                            maxWm = upd;

                        var local = new LocalPoesisEntry
                        {
                            Id = id,
                            UserId = el.TryGetProperty("user_id", out var uid) ? uid.GetString() : userId,
                            CollectionId = el.TryGetProperty("collection_id", out var cid) && cid.ValueKind == JsonValueKind.String ? cid.GetString() : null,
                            EntryKind = el.TryGetProperty("entry_kind", out var k) ? k.GetString() ?? "poem" : "poem",
                            Title = el.TryGetProperty("title", out var t) ? t.GetString() ?? "" : "",
                            Subtitle = el.TryGetProperty("subtitle", out var st) ? st.GetString() ?? "" : "",
                            Body = el.TryGetProperty("body", out var b) ? b.GetString() ?? "" : "",
                            Excerpt = el.TryGetProperty("excerpt", out var ex) ? ex.GetString() ?? "" : "",
                            Language = el.TryGetProperty("language", out var lg) ? lg.GetString() ?? "ro" : "ro",
                            Mood = el.TryGetProperty("mood", out var md) && md.ValueKind == JsonValueKind.String ? md.GetString() : null,
                            TagsJson = el.TryGetProperty("tags", out var tg) ? tg.GetRawText() : "[]",
                            StyleJson = el.TryGetProperty("style_json", out var sj) ? sj.GetRawText() : "{}",
                            ContextMetaJson = el.TryGetProperty("context_meta", out var cm) && cm.ValueKind != JsonValueKind.Null ? cm.GetRawText() : null,
                            WordCount = el.TryGetProperty("word_count", out var wc) && wc.ValueKind == JsonValueKind.Number ? wc.GetInt32() : 0,
                            StanzaCount = el.TryGetProperty("stanza_count", out var sc) && sc.ValueKind == JsonValueKind.Number ? sc.GetInt32() : 0,
                            IsPinned = el.TryGetProperty("is_pinned", out var ip) && ip.ValueKind == JsonValueKind.True,
                            IsFavorite = el.TryGetProperty("is_favorite", out var ifv) && ifv.ValueKind == JsonValueKind.True,
                            IsVeiled = el.TryGetProperty("is_veiled", out var iv) && iv.ValueKind == JsonValueKind.True,
                            IsDraft = el.TryGetProperty("is_draft", out var idr) && idr.ValueKind == JsonValueKind.True,
                            IsDeleted = el.TryGetProperty("is_deleted", out var idl) && idl.ValueKind == JsonValueKind.True,
                            SortOrder = el.TryGetProperty("sort_order", out var so) && so.ValueKind == JsonValueKind.Number ? so.GetDouble() : null,
                            WrittenAtIso = el.TryGetProperty("written_at", out var wa) ? wa.GetString() ?? DateTime.UtcNow.ToString("O") : DateTime.UtcNow.ToString("O"),
                            CreatedAtIso = el.TryGetProperty("created_at", out var ca) ? ca.GetString() ?? DateTime.UtcNow.ToString("O") : DateTime.UtcNow.ToString("O"),
                            UpdatedAtIso = upd,
                            IsDirty = false
                        };
                        await _db.Connection.InsertOrReplaceAsync(local).ConfigureAwait(false);
                    }
                    _entriesWatermark = maxWm;
                    DataChanged?.Invoke(this, EventArgs.Empty);
                }
            }
            catch { }
        }

        private async Task PushDirtyAsync()
        {
            var userId = CurrentUserId;
            if (string.IsNullOrWhiteSpace(userId)) return;
            var token = CurrentAccessToken;
            if (string.IsNullOrWhiteSpace(token)) return;

            var dirtyEntries = await _db.Connection.Table<LocalPoesisEntry>().Where(e => e.IsDirty).ToListAsync().ConfigureAwait(false);
            foreach (var e in dirtyEntries)
            {
                try
                {
                    JsonElement styleEl;
                    try { styleEl = JsonSerializer.Deserialize<JsonElement>(string.IsNullOrWhiteSpace(e.StyleJson) ? "{}" : e.StyleJson); }
                    catch { styleEl = JsonSerializer.Deserialize<JsonElement>("{}"); }

                    string[] tagsArr;
                    try { tagsArr = JsonSerializer.Deserialize<string[]>(string.IsNullOrWhiteSpace(e.TagsJson) ? "[]" : e.TagsJson) ?? Array.Empty<string>(); }
                    catch { tagsArr = Array.Empty<string>(); }

                    object? ctxEl = null;
                    if (!string.IsNullOrWhiteSpace(e.ContextMetaJson))
                    {
                        try { ctxEl = JsonSerializer.Deserialize<JsonElement>(e.ContextMetaJson); }
                        catch { ctxEl = null; }
                    }

                    var payload = new Dictionary<string, object?>
                    {
                        ["id"] = e.Id,
                        ["user_id"] = userId,
                        ["collection_id"] = string.IsNullOrWhiteSpace(e.CollectionId) ? null : e.CollectionId,
                        ["entry_kind"] = e.EntryKind,
                        ["title"] = e.Title,
                        ["subtitle"] = e.Subtitle,
                        ["body"] = e.Body,
                        ["excerpt"] = e.Excerpt,
                        ["language"] = e.Language,
                        ["mood"] = e.Mood,
                        ["tags"] = tagsArr,
                        ["style_json"] = styleEl,
                        ["context_meta"] = ctxEl,
                        ["word_count"] = e.WordCount,
                        ["stanza_count"] = e.StanzaCount,
                        ["is_pinned"] = e.IsPinned,
                        ["is_favorite"] = e.IsFavorite,
                        ["is_veiled"] = e.IsVeiled,
                        ["is_draft"] = e.IsDraft,
                        ["is_deleted"] = e.IsDeleted,
                        ["sort_order"] = e.SortOrder,
                        ["written_at"] = e.WrittenAtIso,
                        ["updated_at"] = e.UpdatedAtIso
                    };
                    using var req = new HttpRequestMessage(HttpMethod.Post, $"{RestBase}/poesis_entries?on_conflict=id")
                    {
                        Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
                    };
                    req.Headers.Add("apikey", AnonKey);
                    req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                    req.Headers.Add("Prefer", "resolution=merge-duplicates,return=minimal");
                    using var resp = await _http.SendAsync(req).ConfigureAwait(false);
                    if (resp.IsSuccessStatusCode)
                    {
                        e.IsDirty = false;
                        await _db.Connection.UpdateAsync(e).ConfigureAwait(false);
                    }
                }
                catch { }
            }
        }
    }
}
