using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Daily.Configuration;
using Daily.Models;
using Daily.Services;
using Daily.Services.Auth;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Supabase.Gotrue;
using Supabase.Gotrue.Interfaces;
using Supabase.Postgrest;
using Supabase.Realtime;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace Daily_WinUI.Services;

public sealed class PrismService : IPrismService
{
    private const string BucketName = "prism-clips";
    private const string PrimaryGeminiModel = "gemini-2.5-flash";

    private readonly IDatabaseService _databaseService;
    private readonly Supabase.Client _supabaseClient;
    private readonly ISupabaseSessionGuardian _sessionGuardian;
    private readonly ITagdosService _tagdosService;
    private readonly IRssArticleService _rssArticleService;
    private readonly IRssFeedService _rssFeedService;
    private readonly ISmartIntelligenceService _smartIntelligence;
    private readonly IHttpClientFactory _httpClientFactory;

    private readonly SemaphoreSlim _loadLock = new(1, 1);
    private readonly SemaphoreSlim _syncLock = new(1, 1);
    private readonly object _stateLock = new();

    private readonly string _appFolder;
    private readonly string _clipsImageFolder;
    private readonly string _tabsStatePath;
    private readonly string _closedTabsStatePath;
    private readonly string _dismissedSuggestionsPath;
    private readonly string _watermarksPath;
    private readonly string _privacyPrefsPath;

    private sealed class PrismPrivacyPrefs
    {
        public bool IsLocalOnlyMode { get; set; }
        public bool IsPhotoViewerPinned { get; set; } = true;
        public List<string> LocalOnlyClipIds { get; set; } = new();
        public List<string> LocalOnlyFolderIds { get; set; } = new();
        public List<string> LocalOnlyPinIds { get; set; } = new();
    }

    private bool _isLocalOnlyMode;
    private bool _isPhotoViewerPinned = true;
    private HashSet<string> _localOnlyClipIds = new(StringComparer.OrdinalIgnoreCase);
    private HashSet<string> _localOnlyFolderIds = new(StringComparer.OrdinalIgnoreCase);
    private HashSet<string> _localOnlyPinIds = new(StringComparer.OrdinalIgnoreCase);

    private List<PrismClip> _clips = new();
    private List<PrismFolder> _folders = new();
    private List<PrismPinnedSite> _pinnedSites = new();
    private List<PrismTabState> _tabs = new();
    private List<PrismHistoryEntry> _historyEntries = new();
    private List<PrismClosedTabRecord> _recentlyClosedTabs = new();
    private HashSet<string> _dismissedSuggestionKeys = new(StringComparer.OrdinalIgnoreCase);
    private List<PrismClip> _trashedClips = new();
    private List<PrismFolder> _trashedFolders = new();
    private List<PrismPinnedSite> _trashedPinnedSites = new();
    private bool _isLoadingTrash;
    private string? _activeTabId;
    private string? _pendingUrlRequest;
    private string? _clipboardCandidateUrl;
    private string? _lastDismissedClipboardUrl;

    private bool _isLoaded;
    private RealtimeChannel? _clipsChannel;
    private RealtimeChannel? _foldersChannel;
    private RealtimeChannel? _pinsChannel;
    private string? _realtimeUserId;
    private long _lastLocalPushMs;
    private readonly IGotrueClient<User, Session>.AuthEventHandler _authListener;

    public event EventHandler? DataChanged;

    public PrismService(
        IDatabaseService databaseService,
        Supabase.Client supabaseClient,
        ISupabaseSessionGuardian sessionGuardian,
        ITagdosService tagdosService,
        IRssArticleService rssArticleService,
        IRssFeedService rssFeedService,
        ISmartIntelligenceService smartIntelligence,
        IHttpClientFactory httpClientFactory)
    {
        _databaseService = databaseService;
        _supabaseClient = supabaseClient;
        _sessionGuardian = sessionGuardian;
        _tagdosService = tagdosService;
        _rssArticleService = rssArticleService;
        _rssFeedService = rssFeedService;
        _smartIntelligence = smartIntelligence;
        _httpClientFactory = httpClientFactory;

        _appFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Daily.WinUI");
        _clipsImageFolder = Path.Combine(_appFolder, "PrismClips");
        _tabsStatePath = Path.Combine(_appFolder, "prism_tabs.json");
        _closedTabsStatePath = Path.Combine(_appFolder, "prism_closed_tabs.json");
        _dismissedSuggestionsPath = Path.Combine(_appFolder, "prism_dismissed_suggestions.json");
        _watermarksPath = Path.Combine(_appFolder, "prism_sync_watermarks.json");
        _privacyPrefsPath = Path.Combine(_appFolder, "prism_privacy_prefs.json");
        Directory.CreateDirectory(_clipsImageFolder);

        LoadPrivacyPrefsFromDisk();
        LoadTabsFromDisk();
        LoadClosedTabsFromDisk();
        LoadDismissedSuggestionsFromDisk();

        _authListener = OnAuthStateChanged;
        _supabaseClient.Auth.AddStateChangedListener(_authListener);
    }

    public IReadOnlyList<PrismClip> Clips
    {
        get { lock (_stateLock) return _clips.ToList(); }
    }

    public IReadOnlyList<PrismFolder> Folders
    {
        get { lock (_stateLock) return _folders.ToList(); }
    }

    public IReadOnlyList<PrismPinnedSite> PinnedSites
    {
        get { lock (_stateLock) return _pinnedSites.ToList(); }
    }

    public IReadOnlyList<PrismTabState> Tabs
    {
        get { lock (_stateLock) return _tabs.ToList(); }
    }

    public IReadOnlyList<PrismHistoryEntry> HistoryEntries
    {
        get { lock (_stateLock) return _historyEntries.ToList(); }
    }

    public IReadOnlyList<PrismClosedTabRecord> RecentlyClosedTabs
    {
        get { lock (_stateLock) return _recentlyClosedTabs.ToList(); }
    }

    public IReadOnlyList<PrismClip> TrashedClips
    {
        get { lock (_stateLock) return _trashedClips.ToList(); }
    }

    public IReadOnlyList<PrismFolder> TrashedFolders
    {
        get { lock (_stateLock) return _trashedFolders.ToList(); }
    }

    public IReadOnlyList<PrismPinnedSite> TrashedPinnedSites
    {
        get { lock (_stateLock) return _trashedPinnedSites.ToList(); }
    }

    public bool IsLoadingTrash
    {
        get { lock (_stateLock) return _isLoadingTrash; }
    }

    public bool IsLocalOnlyMode
    {
        get { lock (_stateLock) return _isLocalOnlyMode; }
    }

    public bool IsPhotoViewerPinned
    {
        get { lock (_stateLock) return _isPhotoViewerPinned; }
    }

    public bool IsLocalOnlyClip(string clipId)
    {
        if (string.IsNullOrWhiteSpace(clipId)) return false;
        lock (_stateLock) return _localOnlyClipIds.Contains(clipId);
    }

    public void SetPhotoViewerPinned(bool pinned)
    {
        lock (_stateLock)
        {
            if (_isPhotoViewerPinned == pinned) return;
            _isPhotoViewerPinned = pinned;
        }
        SavePrivacyPrefsToDisk();
        NotifyDataChanged();
    }

    public void SetLocalOnlyMode(bool enabled)
    {
        lock (_stateLock)
        {
            if (_isLocalOnlyMode == enabled) return;
            _isLocalOnlyMode = enabled;
        }
        SavePrivacyPrefsToDisk();
        NotifyDataChanged();

        if (enabled)
        {
            _ = Task.Run(() =>
            {
                try { _clipsChannel?.Unsubscribe(); } catch { }
                try { _foldersChannel?.Unsubscribe(); } catch { }
                try { _pinsChannel?.Unsubscribe(); } catch { }
                _clipsChannel = null;
                _foldersChannel = null;
                _pinsChannel = null;
                _realtimeUserId = null;
            });
        }
        else
        {
            _ = Task.Run(async () =>
            {
                await SetupRealtimeAsync(forceRecreate: false).ConfigureAwait(false);
                await SyncWithRemoteAsync().ConfigureAwait(false);
            });
        }
    }

    private void LoadPrivacyPrefsFromDisk()
    {
        try
        {
            if (!File.Exists(_privacyPrefsPath)) return;
            var prefs = JsonConvert.DeserializeObject<PrismPrivacyPrefs>(File.ReadAllText(_privacyPrefsPath));
            if (prefs == null) return;
            lock (_stateLock)
            {
                _isLocalOnlyMode = prefs.IsLocalOnlyMode;
                _isPhotoViewerPinned = prefs.IsPhotoViewerPinned;
                _localOnlyClipIds = new HashSet<string>(prefs.LocalOnlyClipIds ?? new(), StringComparer.OrdinalIgnoreCase);
                _localOnlyFolderIds = new HashSet<string>(prefs.LocalOnlyFolderIds ?? new(), StringComparer.OrdinalIgnoreCase);
                _localOnlyPinIds = new HashSet<string>(prefs.LocalOnlyPinIds ?? new(), StringComparer.OrdinalIgnoreCase);
            }
        }
        catch { }
    }

    private void SavePrivacyPrefsToDisk()
    {
        try
        {
            PrismPrivacyPrefs snapshot;
            lock (_stateLock)
            {
                snapshot = new PrismPrivacyPrefs
                {
                    IsLocalOnlyMode = _isLocalOnlyMode,
                    IsPhotoViewerPinned = _isPhotoViewerPinned,
                    LocalOnlyClipIds = _localOnlyClipIds.ToList(),
                    LocalOnlyFolderIds = _localOnlyFolderIds.ToList(),
                    LocalOnlyPinIds = _localOnlyPinIds.ToList()
                };
            }
            Directory.CreateDirectory(_appFolder);
            File.WriteAllText(_privacyPrefsPath, JsonConvert.SerializeObject(snapshot, Formatting.None));
        }
        catch { }
    }

    public string? ActiveTabId => _activeTabId;
    public string? PendingUrlRequest => _pendingUrlRequest;
    public string? ClipboardCandidateUrl => _clipboardCandidateUrl;

    public async Task EnsureLoadedAsync()
    {
        if (_isLoaded)
        {
            return;
        }

        await _loadLock.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_isLoaded)
            {
                return;
            }

            await _databaseService.InitializeAsync().ConfigureAwait(false);
            await ReloadLocalStateCoreAsync().ConfigureAwait(false);
            _isLoaded = true;
        }
        finally
        {
            _loadLock.Release();
        }

        if (_supabaseClient.Auth.CurrentUser != null && _realtimeUserId == null)
        {
            _ = Task.Run(() => SetupRealtimeAsync(forceRecreate: false));
        }
    }

    private async Task ReloadLocalStateCoreAsync()
    {
        var conn = _databaseService.Connection;

        var allClips = await conn.Table<LocalPrismClip>().ToListAsync().ConfigureAwait(false);
        var activeLocalClips = allClips
            .Where(c => !c.IsDeleted)
            .OrderByDescending(c => c.CreatedAtTicks)
            .ToList();
        var trashedLocalClips = allClips
            .Where(c => c.IsDeleted)
            .OrderByDescending(c => c.UpdatedAtTicks)
            .ToList();

        var allPins = await conn.Table<LocalPrismPinnedSite>().ToListAsync().ConfigureAwait(false);
        if (allPins.Count == 0)
        {
            string scope = _supabaseClient.Auth.CurrentUser?.Id ?? "local";
            var seeds = PrismPinnedSite.CreateDefaultStarterSites(scope);
            foreach (var seed in seeds)
            {
                await conn.InsertOrReplaceAsync(ToLocalPin(seed, syncedTicks: DateTime.UtcNow.Ticks)).ConfigureAwait(false);
            }

            allPins = await conn.Table<LocalPrismPinnedSite>().ToListAsync().ConfigureAwait(false);
        }

        var allFolders = await conn.Table<LocalPrismFolder>().ToListAsync().ConfigureAwait(false);
        var activeLocalFolders = allFolders
            .Where(f => !f.IsDeleted)
            .OrderBy(f => f.SortOrder)
            .ToList();
        var trashedLocalFolders = allFolders
            .Where(f => f.IsDeleted)
            .OrderByDescending(f => f.UpdatedAtTicks)
            .ToList();

        var nowUtc = DateTime.UtcNow;
        var prunedClips = new List<LocalPrismClip>();
        foreach (var tc in trashedLocalClips)
        {
            var updatedUtc = new DateTime(tc.UpdatedAtTicks, DateTimeKind.Utc);
            if (PrismTrashRetention.IsExpired(updatedUtc, nowUtc))
            {
                await conn.DeleteAsync(tc).ConfigureAwait(false);
                TryDeleteLocalClipFile(tc.Id);
            }
            else
            {
                prunedClips.Add(tc);
            }
        }

        var prunedFolders = new List<LocalPrismFolder>();
        foreach (var tf in trashedLocalFolders)
        {
            var updatedUtc = new DateTime(tf.UpdatedAtTicks, DateTimeKind.Utc);
            if (PrismTrashRetention.IsExpired(updatedUtc, nowUtc))
            {
                await conn.DeleteAsync(tf).ConfigureAwait(false);
            }
            else
            {
                prunedFolders.Add(tf);
            }
        }

        var prunedPins = new List<LocalPrismPinnedSite>();
        foreach (var tp in allPins.Where(p => p.IsDeleted).OrderByDescending(p => p.UpdatedAtTicks))
        {
            var updatedUtc = new DateTime(tp.UpdatedAtTicks, DateTimeKind.Utc);
            if (PrismTrashRetention.IsExpired(updatedUtc, nowUtc))
            {
                await conn.DeleteAsync(tp).ConfigureAwait(false);
            }
            else
            {
                prunedPins.Add(tp);
            }
        }

        var activePins = allPins
            .Where(p => !p.IsDeleted)
            .OrderBy(p => p.DisplayOrder)
            .ThenBy(p => p.CreatedAtTicks)
            .Select(FromLocalPin)
            .ToList();

        var historyCutoffTicks = nowUtc.AddDays(-PrismTrashRetention.HistoryRetentionDays).Ticks;
        var allHistoryRows = await conn.Table<LocalPrismHistoryEntry>()
            .OrderByDescending(h => h.LastVisitedAtTicks)
            .ToListAsync()
            .ConfigureAwait(false);
        var validHistory = new List<PrismHistoryEntry>();
        foreach (var hr in allHistoryRows)
        {
            if (hr.LastVisitedAtTicks < historyCutoffTicks || validHistory.Count >= PrismTrashRetention.MaxHistoryEntries)
            {
                await conn.DeleteAsync(hr).ConfigureAwait(false);
            }
            else
            {
                validHistory.Add(FromLocalHistory(hr));
            }
        }

        var mappedClips = activeLocalClips.Select(FromLocalClip).ToList();
        var mappedFolders = activeLocalFolders
            .Select(FromLocalFolder)
            .OrderBy(f => f.SortOrder)
            .ThenBy(f => f.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var mappedTrashedClips = prunedClips.Select(FromLocalClip).ToList();
        var mappedTrashedFolders = prunedFolders.Select(FromLocalFolder).ToList();
        var mappedTrashedPins = prunedPins.Select(FromLocalPin).ToList();

        lock (_stateLock)
        {
            _clips = mappedClips;
            _folders = mappedFolders;
            _pinnedSites = activePins;
            _trashedClips = mappedTrashedClips;
            _trashedFolders = mappedTrashedFolders;
            _trashedPinnedSites = mappedTrashedPins;
            _historyEntries = validHistory;
        }
    }

    private void NotifyDataChanged()
    {
        DataChanged?.Invoke(this, EventArgs.Empty);
    }

    // ── Single-Active-Engine Tab Hibernation (Max 8 Tabs) ─────────────────────

    private sealed class PersistedTabBundle
    {
        public string? ActiveTabId { get; set; }
        public List<PrismTabState> Tabs { get; set; } = new();
    }

    private void LoadTabsFromDisk()
    {
        List<PrismTabState> restored = new();
        string? savedActive = null;

        try
        {
            if (File.Exists(_tabsStatePath))
            {
                string raw = File.ReadAllText(_tabsStatePath);
                var bundle = JsonConvert.DeserializeObject<PersistedTabBundle>(raw);
                if (bundle?.Tabs != null)
                {
                    restored = bundle.Tabs.Where(t => !t.IsPrivate).ToList();
                    savedActive = bundle.ActiveTabId;
                }
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[PrismService] LoadTabsFromDisk warning: {ex.Message}");
        }

        if (restored.Count == 0)
        {
            restored.Add(new PrismTabState { Title = "Start Page" });
        }

        string activeId = restored.FirstOrDefault(t => t.Id == savedActive)?.Id ?? restored[0].Id;
        foreach (var tab in restored)
        {
            tab.IsHibernated = tab.Id != activeId && !tab.IsStartPage;
        }

        lock (_stateLock)
        {
            _tabs = restored;
            _activeTabId = activeId;
        }
    }

    private void SaveTabsToDisk()
    {
        try
        {
            PersistedTabBundle bundle;
            lock (_stateLock)
            {
                bundle = new PersistedTabBundle
                {
                    ActiveTabId = _activeTabId,
                    Tabs = _tabs.Where(t => !t.IsPrivate).ToList()
                };
            }

            Directory.CreateDirectory(_appFolder);
            File.WriteAllText(_tabsStatePath, JsonConvert.SerializeObject(bundle, Formatting.None));
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[PrismService] SaveTabsToDisk warning: {ex.Message}");
        }
    }

    public PrismTabState? GetActiveTab()
    {
        lock (_stateLock)
        {
            return _tabs.FirstOrDefault(t => t.Id == _activeTabId) ?? _tabs.FirstOrDefault();
        }
    }

    public void SelectTab(string tabId)
    {
        lock (_stateLock)
        {
            var target = _tabs.FirstOrDefault(t => t.Id == tabId);
            if (target == null)
            {
                return;
            }

            _activeTabId = tabId;
            target.IsHibernated = false;
            target.LastAccessedEpochMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        }

        SaveTabsToDisk();
        NotifyDataChanged();
    }

    public void SelectPreviousTab()
    {
        string? prevId = null;
        lock (_stateLock)
        {
            int idx = _tabs.FindIndex(t => t.Id == _activeTabId);
            if (idx > 0)
            {
                prevId = _tabs[idx - 1].Id;
            }
        }
        if (prevId != null)
        {
            SelectTab(prevId);
        }
    }

    public void SelectNextTab()
    {
        string? nextId = null;
        lock (_stateLock)
        {
            int idx = _tabs.FindIndex(t => t.Id == _activeTabId);
            if (idx >= 0 && idx + 1 < _tabs.Count)
            {
                nextId = _tabs[idx + 1].Id;
            }
        }
        if (nextId != null)
        {
            SelectTab(nextId);
        }
    }

    public void MarkTabHibernated(string tabId, bool isHibernated)
    {
        bool changed = false;
        lock (_stateLock)
        {
            var tab = _tabs.FirstOrDefault(t => t.Id == tabId);
            if (tab != null && tab.IsHibernated != isHibernated)
            {
                tab.IsHibernated = isHibernated;
                changed = true;
            }
        }
        if (changed)
        {
            SaveTabsToDisk();
            NotifyDataChanged();
        }
    }

    public PrismTabState OpenNewTab(string url = "", string? title = null, bool isPrivate = false, bool selectImmediately = true)
    {
        PrismTabState created;
        lock (_stateLock)
        {
            if (_tabs.Count >= PrismTabState.MaxOpenTabs)
            {
                var victim = _tabs.Where(t => t.Id != _activeTabId).OrderBy(t => t.LastAccessedEpochMs).FirstOrDefault();
                if (victim != null)
                {
                    _tabs.Remove(victim);
                }
            }

            string domain = string.IsNullOrWhiteSpace(url) ? string.Empty : PrismSearchEngineHelper.ExtractCleanDomain(url);
            string resolvedTitle = !string.IsNullOrWhiteSpace(title)
                ? title
                : (string.IsNullOrWhiteSpace(url) ? (isPrivate ? "Private Tab" : "Start Page") : domain);

            created = new PrismTabState
            {
                Url = url,
                Title = resolvedTitle,
                Domain = domain,
                IsPrivate = isPrivate,
                IsHibernated = !selectImmediately
            };

            _tabs.Add(created);
            if (selectImmediately)
            {
                _activeTabId = created.Id;
            }
        }

        SaveTabsToDisk();
        NotifyDataChanged();
        return created;
    }

    public void DuplicateTab(string tabId)
    {
        PrismTabState? source;
        lock (_stateLock)
        {
            source = _tabs.FirstOrDefault(t => t.Id == tabId);
        }
        if (source != null)
        {
            OpenNewTab(source.Url, source.Title, source.IsPrivate);
        }
    }

    public void CloseOtherTabs(string exceptTabId)
    {
        lock (_stateLock)
        {
            var keep = _tabs.FirstOrDefault(t => t.Id == exceptTabId);
            if (keep == null)
            {
                return;
            }

            foreach (var closing in _tabs.Where(t => t.Id != exceptTabId).Reverse())
            {
                RecordClosedTabCore(closing);
            }

            keep.IsHibernated = false;
            keep.LastAccessedEpochMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            _tabs = new List<PrismTabState> { keep };
            _activeTabId = keep.Id;
        }

        SaveTabsToDisk();
        SaveClosedTabsToDisk();
        NotifyDataChanged();
    }

    public void MoveTab(string tabId, string targetTabId)
    {
        if (string.Equals(tabId, targetTabId, StringComparison.Ordinal)) return;
        bool moved = false;
        lock (_stateLock)
        {
            int fromIdx = _tabs.FindIndex(t => t.Id == tabId);
            int targetIdx = _tabs.FindIndex(t => t.Id == targetTabId);
            if (fromIdx >= 0 && targetIdx >= 0)
            {
                var moving = _tabs[fromIdx];
                _tabs.RemoveAt(fromIdx);
                int insertIdx = fromIdx < targetIdx ? targetIdx - 1 : targetIdx;
                _tabs.Insert(Math.Clamp(insertIdx, 0, _tabs.Count), moving);
                moved = true;
            }
        }
        if (moved)
        {
            SaveTabsToDisk();
            NotifyDataChanged();
        }
    }

    public void MoveTabByOffset(string tabId, int delta)
    {
        if (delta == 0) return;
        bool moved = false;
        lock (_stateLock)
        {
            int fromIdx = _tabs.FindIndex(t => t.Id == tabId);
            if (fromIdx >= 0)
            {
                int targetIdx = Math.Clamp(fromIdx + delta, 0, _tabs.Count - 1);
                if (targetIdx != fromIdx)
                {
                    var moving = _tabs[fromIdx];
                    _tabs.RemoveAt(fromIdx);
                    _tabs.Insert(targetIdx, moving);
                    moved = true;
                }
            }
        }
        if (moved)
        {
            SaveTabsToDisk();
            NotifyDataChanged();
        }
    }

    public void CloseTab(string tabId)
    {
        lock (_stateLock)
        {
            int idx = _tabs.FindIndex(t => t.Id == tabId);
            if (idx < 0)
            {
                return;
            }

            RecordClosedTabCore(_tabs[idx]);
            bool wasActive = _activeTabId == tabId;
            _tabs.RemoveAt(idx);

            if (_tabs.Count == 0)
            {
                var fresh = new PrismTabState { Title = "Start Page" };
                _tabs.Add(fresh);
                _activeTabId = fresh.Id;
            }
            else if (wasActive)
            {
                int nextIdx = Math.Min(idx, _tabs.Count - 1);
                _activeTabId = _tabs[nextIdx].Id;
                _tabs[nextIdx].IsHibernated = false;
            }
        }

        SaveTabsToDisk();
        SaveClosedTabsToDisk();
        NotifyDataChanged();
    }

    public void UpdateActiveTabMetadata(
        string? url = null,
        string? title = null,
        int? scrollY = null,
        bool? isReaderMode = null,
        string? detectedRssUrl = "__keep__",
        string? detectedRssTitle = "__keep__")
    {
        lock (_stateLock)
        {
            var tab = _tabs.FirstOrDefault(t => t.Id == _activeTabId);
            if (tab == null)
            {
                return;
            }

            if (!string.IsNullOrWhiteSpace(url))
            {
                tab.Url = url;
                tab.Domain = PrismSearchEngineHelper.ExtractCleanDomain(url);
            }

            if (!string.IsNullOrWhiteSpace(title))
            {
                tab.Title = title;
            }

            if (scrollY.HasValue)
            {
                tab.ScrollY = scrollY.Value;
            }

            if (isReaderMode.HasValue)
            {
                tab.IsReaderMode = isReaderMode.Value;
            }

            if (detectedRssUrl != "__keep__")
            {
                tab.DetectedRssUrl = detectedRssUrl;
            }

            if (detectedRssTitle != "__keep__")
            {
                tab.DetectedRssTitle = detectedRssTitle;
            }
        }

        SaveTabsToDisk();
        NotifyDataChanged();
    }

    public void RequestOpenUrlInPrism(string rawUrl, string? title = null, bool openInNewTab = false)
    {
        string? safe = PrismSearchEngineHelper.ResolveOmniboxInput(rawUrl);
        if (string.IsNullOrWhiteSpace(safe))
        {
            return;
        }

        if (openInNewTab || GetActiveTab()?.IsPrivate == true)
        {
            OpenNewTab(safe, title, isPrivate: false);
        }
        else
        {
            UpdateActiveTabMetadata(url: safe, title: title, isReaderMode: false, detectedRssUrl: null, detectedRssTitle: null);
        }

        _pendingUrlRequest = safe;
        NotifyDataChanged();
    }

    public string? ConsumePendingUrlRequest()
    {
        string? req = _pendingUrlRequest;
        _pendingUrlRequest = null;
        return req;
    }

    public void CheckClipboardCandidate(string? rawClipboardText, bool enabled)
    {
        if (!enabled || string.IsNullOrWhiteSpace(rawClipboardText))
        {
            _clipboardCandidateUrl = null;
            return;
        }

        string trimmed = rawClipboardText.Trim();
        if ((!trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase) &&
             !trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) ||
            trimmed.Contains(' '))
        {
            return;
        }

        bool alreadyOpen = Tabs.Any(t => string.Equals(t.Url, trimmed, StringComparison.OrdinalIgnoreCase));
        bool alreadySaved = Clips.Any(c => string.Equals(c.SourceUrl, trimmed, StringComparison.OrdinalIgnoreCase));
        if (!alreadyOpen && !alreadySaved && !string.Equals(trimmed, _lastDismissedClipboardUrl, StringComparison.OrdinalIgnoreCase))
        {
            _clipboardCandidateUrl = trimmed;
            NotifyDataChanged();
        }
    }

    public void DismissClipboardCandidate()
    {
        _lastDismissedClipboardUrl = _clipboardCandidateUrl;
        _clipboardCandidateUrl = null;
        NotifyDataChanged();
    }

    // ── Prism Vault Capture Operations ────────────────────────────────────────

    public async Task<PrismClip> SaveLinkClipAsync(
        string url,
        string title,
        string? previewImageUrl = null,
        string userNote = "",
        IReadOnlyList<string>? tags = null,
        string? folderId = null)
    {
        await EnsureLoadedAsync().ConfigureAwait(false);
        string domain = PrismSearchEngineHelper.ExtractCleanDomain(url);
        var now = DateTime.UtcNow;
        bool localOnly = IsLocalOnlyMode;
        var clip = new PrismClip
        {
            UserId = localOnly ? null : _supabaseClient.Auth.CurrentUser?.Id,
            ClipType = PrismClipType.Link,
            Title = string.IsNullOrWhiteSpace(title) ? domain : title.Trim(),
            SourceUrl = url.Trim(),
            Domain = domain,
            UserNote = userNote.Trim(),
            Tags = tags?.Where(t => !string.IsNullOrWhiteSpace(t)).Select(t => t.Trim().TrimStart('#').ToLowerInvariant()).Distinct().ToList() ?? new List<string>(),
            PreviewImageUrl = previewImageUrl,
            FolderId = folderId,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
        if (localOnly)
        {
            lock (_stateLock) _localOnlyClipIds.Add(clip.Id);
            SavePrivacyPrefsToDisk();
        }

        await PersistAndPushClipAsync(clip).ConfigureAwait(false);
        return clip;
    }

    public PrismClip? FindActiveClipMatchingUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return null;
        lock (_stateLock)
        {
            return _clips.FirstOrDefault(c => c.MatchesActiveUrl(url));
        }
    }

    public async Task<PrismVaultToggleResult> ToggleSaveLinkClipAsync(
        string url,
        string title,
        string? previewImageUrl = null,
        string? folderId = null)
    {
        await EnsureLoadedAsync().ConfigureAwait(false);
        var activeMatch = FindActiveClipMatchingUrl(url);
        if (activeMatch != null)
        {
            await DeleteClipAsync(activeMatch.Id).ConfigureAwait(false);
            return PrismVaultToggleResult.Removed;
        }

        var conn = _databaseService.Connection;
        var deletedRows = await conn.Table<LocalPrismClip>().Where(c => c.IsDeleted).ToListAsync().ConfigureAwait(false);
        var matchedDeleted = deletedRows.FirstOrDefault(r => FromLocalClip(r).MatchesActiveUrl(url));
        if (matchedDeleted != null)
        {
            var now = DateTime.UtcNow;
            matchedDeleted.IsDeleted = false;
            matchedDeleted.SourceUrl = url.Trim();
            matchedDeleted.Domain = PrismSearchEngineHelper.ExtractCleanDomain(url);
            if (!string.IsNullOrWhiteSpace(title))
            {
                matchedDeleted.Title = title.Trim();
            }
            if (!string.IsNullOrWhiteSpace(previewImageUrl))
            {
                matchedDeleted.PreviewImageUrl = previewImageUrl;
            }
            matchedDeleted.FolderId = folderId;
            matchedDeleted.CreatedAtTicks = now.Ticks;
            matchedDeleted.UpdatedAtTicks = now.Ticks;
            matchedDeleted.SyncedAtTicks = null;
            await conn.InsertOrReplaceAsync(matchedDeleted).ConfigureAwait(false);
            await ReloadLocalStateCoreAsync().ConfigureAwait(false);
            NotifyDataChanged();
            _ = Task.Run(() => PushSingleClipIfAuthenticatedAsync(FromLocalClip(matchedDeleted)));
            return PrismVaultToggleResult.RestoredAsNew;
        }

        await SaveLinkClipAsync(url, title, previewImageUrl, folderId: folderId).ConfigureAwait(false);
        return PrismVaultToggleResult.Added;
    }

    public async Task<PrismClip> SaveQuoteClipAsync(
        string quoteText,
        string sourceUrl,
        string pageTitle,
        string userNote = "",
        IReadOnlyList<string>? tags = null,
        string? folderId = null)
    {
        await EnsureLoadedAsync().ConfigureAwait(false);
        string domain = PrismSearchEngineHelper.ExtractCleanDomain(sourceUrl);
        var now = DateTime.UtcNow;
        bool localOnly = IsLocalOnlyMode;
        var clip = new PrismClip
        {
            UserId = localOnly ? null : _supabaseClient.Auth.CurrentUser?.Id,
            ClipType = PrismClipType.Quote,
            Title = string.IsNullOrWhiteSpace(pageTitle) ? domain : pageTitle.Trim(),
            SourceUrl = sourceUrl.Trim(),
            Domain = domain,
            ContentText = quoteText.Trim(),
            UserNote = userNote.Trim(),
            Tags = tags?.Where(t => !string.IsNullOrWhiteSpace(t)).Select(t => t.Trim().TrimStart('#').ToLowerInvariant()).Distinct().ToList() ?? new List<string>(),
            FolderId = folderId,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
        if (localOnly)
        {
            lock (_stateLock) _localOnlyClipIds.Add(clip.Id);
            SavePrivacyPrefsToDisk();
        }

        await PersistAndPushClipAsync(clip).ConfigureAwait(false);
        return clip;
    }

    public async Task<PrismClip> SaveAiSummaryClipAsync(PrismCoPilotTurn turn, string? folderId = null)
    {
        await EnsureLoadedAsync().ConfigureAwait(false);
        var sb = new StringBuilder();
        sb.Append(turn.ResponseMarkdown);
        if (turn.KeyBullets.Count > 0)
        {
            sb.AppendLine().AppendLine();
            foreach (string bullet in turn.KeyBullets)
            {
                sb.Append("• ").AppendLine(bullet);
            }
        }

        var now = DateTime.UtcNow;
        string domain = PrismSearchEngineHelper.ExtractCleanDomain(turn.SourceUrl);
        bool localOnly = IsLocalOnlyMode;
        var clip = new PrismClip
        {
            UserId = localOnly ? null : _supabaseClient.Auth.CurrentUser?.Id,
            ClipType = PrismClipType.AiSummary,
            Title = string.IsNullOrWhiteSpace(turn.PageTitle) ? turn.Prompt : $"{turn.PageTitle} — {turn.Prompt}",
            SourceUrl = turn.SourceUrl,
            Domain = domain,
            ContentText = sb.ToString().Trim(),
            Tags = new List<string> { "ai" },
            FolderId = folderId,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
        if (localOnly)
        {
            lock (_stateLock) _localOnlyClipIds.Add(clip.Id);
            SavePrivacyPrefsToDisk();
        }

        await PersistAndPushClipAsync(clip).ConfigureAwait(false);
        return clip;
    }

    public async Task<PrismClip> SaveImageClipAsync(
        byte[]? rawImageBytes,
        string? remoteImageUrl,
        string sourceUrl,
        string title,
        int? width = null,
        int? height = null,
        IReadOnlyList<string>? tags = null,
        string? folderId = null)
    {
        await EnsureLoadedAsync().ConfigureAwait(false);
        string clipId = Guid.NewGuid().ToString("D");

        if ((rawImageBytes == null || rawImageBytes.Length == 0) && !string.IsNullOrWhiteSpace(remoteImageUrl))
        {
            try
            {
                var client = _httpClientFactory.CreateClient();
                rawImageBytes = await client.GetByteArrayAsync(remoteImageUrl).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[PrismService] Remote image fetch warning: {ex.Message}");
            }
        }

        byte[]? compressedJpeg = null;
        int? outWidth = width;
        int? outHeight = height;

        if (rawImageBytes != null && rawImageBytes.Length > 0)
        {
            var compressed = await CompressToJpegMax1600Async(rawImageBytes).ConfigureAwait(false);
            compressedJpeg = compressed.JpegBytes;
            outWidth = compressed.Width ?? outWidth;
            outHeight = compressed.Height ?? outHeight;

            string localFile = Path.Combine(_clipsImageFolder, $"{clipId}.jpg");
            await File.WriteAllBytesAsync(localFile, compressedJpeg).ConfigureAwait(false);
        }

        bool localOnly = IsLocalOnlyMode;
        string? storagePath = null;
        string? userId = localOnly ? null : _supabaseClient.Auth.CurrentUser?.Id;
        if (!localOnly && !string.IsNullOrEmpty(userId) && compressedJpeg != null && compressedJpeg.Length > 0)
        {
            storagePath = await UploadImageToSupabaseStorageAsync(userId, clipId, compressedJpeg).ConfigureAwait(false);
        }
        if (localOnly)
        {
            lock (_stateLock) _localOnlyClipIds.Add(clipId);
            SavePrivacyPrefsToDisk();
        }

        string domain = PrismSearchEngineHelper.ExtractCleanDomain(sourceUrl);
        var now = DateTime.UtcNow;
        var clip = new PrismClip
        {
            Id = clipId,
            UserId = userId,
            ClipType = PrismClipType.Image,
            Title = string.IsNullOrWhiteSpace(title) ? (string.IsNullOrEmpty(domain) ? "Captured Image" : domain) : title.Trim(),
            SourceUrl = sourceUrl.Trim(),
            Domain = domain,
            Tags = tags?.Where(t => !string.IsNullOrWhiteSpace(t)).Select(t => t.Trim().TrimStart('#').ToLowerInvariant()).Distinct().ToList() ?? new List<string>(),
            PreviewImageUrl = remoteImageUrl,
            StoragePath = storagePath,
            ImageWidth = outWidth,
            ImageHeight = outHeight,
            FolderId = folderId,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        await PersistAndPushClipAsync(clip).ConfigureAwait(false);
        return clip;
    }

    public async Task ToggleFavoriteClipAsync(string clipId)
    {
        await EnsureLoadedAsync().ConfigureAwait(false);
        var conn = _databaseService.Connection;
        var existing = await conn.FindAsync<LocalPrismClip>(clipId).ConfigureAwait(false);
        if (existing == null)
        {
            return;
        }

        existing.IsFavorite = !existing.IsFavorite;
        existing.UpdatedAtTicks = DateTime.UtcNow.Ticks;
        existing.SyncedAtTicks = null;
        await conn.InsertOrReplaceAsync(existing).ConfigureAwait(false);
        await ReloadLocalStateCoreAsync().ConfigureAwait(false);
        NotifyDataChanged();

        _ = Task.Run(() => PushSingleClipIfAuthenticatedAsync(FromLocalClip(existing)));
    }

    public async Task DeleteClipAsync(string clipId)
    {
        await EnsureLoadedAsync().ConfigureAwait(false);
        var conn = _databaseService.Connection;
        var existing = await conn.FindAsync<LocalPrismClip>(clipId).ConfigureAwait(false);
        if (existing == null)
        {
            return;
        }

        existing.IsDeleted = true;
        existing.UpdatedAtTicks = DateTime.UtcNow.Ticks;
        existing.SyncedAtTicks = null;
        await conn.InsertOrReplaceAsync(existing).ConfigureAwait(false);

        // Soft-delete preserves local .jpg and Supabase Storage assets so Vault Trash recovery works intact.
        await ReloadLocalStateCoreAsync().ConfigureAwait(false);
        NotifyDataChanged();

        _ = Task.Run(async () =>
        {
            await PushSingleClipIfAuthenticatedAsync(FromLocalClip(existing)).ConfigureAwait(false);
        });
    }

    public async Task DeleteClipsAsync(IEnumerable<string> clipIds)
    {
        await EnsureLoadedAsync().ConfigureAwait(false);
        var idSet = new HashSet<string>(clipIds.Where(id => !string.IsNullOrWhiteSpace(id)), StringComparer.OrdinalIgnoreCase);
        if (idSet.Count == 0)
        {
            return;
        }

        var conn = _databaseService.Connection;
        long nowTicks = DateTime.UtcNow.Ticks;
        var deleted = new List<LocalPrismClip>();

        foreach (string id in idSet)
        {
            var existing = await conn.FindAsync<LocalPrismClip>(id).ConfigureAwait(false);
            if (existing != null && !existing.IsDeleted)
            {
                existing.IsDeleted = true;
                existing.UpdatedAtTicks = nowTicks;
                existing.SyncedAtTicks = null;
                await conn.InsertOrReplaceAsync(existing).ConfigureAwait(false);
                deleted.Add(existing);
            }
        }

        if (deleted.Count == 0)
        {
            return;
        }

        // Soft-delete preserves local .jpg and Supabase Storage assets so Vault Trash recovery works intact.
        await ReloadLocalStateCoreAsync().ConfigureAwait(false);
        NotifyDataChanged();

        _ = Task.Run(async () =>
        {
            foreach (var item in deleted)
            {
                await PushSingleClipIfAuthenticatedAsync(FromLocalClip(item)).ConfigureAwait(false);
            }
        });
    }

    public string? GetCachedClipImagePath(string clipId)
    {
        if (string.IsNullOrWhiteSpace(clipId)) return null;
        string localFile = Path.Combine(_clipsImageFolder, $"{clipId}.jpg");
        return File.Exists(localFile) ? localFile : null;
    }

    public async Task<string?> ResolveClipImageLocalPathAsync(PrismClip clip, CancellationToken ct = default)
    {
        string localFile = Path.Combine(_clipsImageFolder, $"{clip.Id}.jpg");
        if (File.Exists(localFile))
        {
            return localFile;
        }

        byte[]? downloaded = null;
        if (!string.IsNullOrWhiteSpace(clip.StoragePath))
        {
            downloaded = await DownloadStorageObjectAsync(clip.StoragePath, ct).ConfigureAwait(false);
        }

        if ((downloaded == null || downloaded.Length == 0) && !string.IsNullOrWhiteSpace(clip.PreviewImageUrl))
        {
            try
            {
                var client = _httpClientFactory.CreateClient();
                downloaded = await client.GetByteArrayAsync(clip.PreviewImageUrl, ct).ConfigureAwait(false);
            }
            catch { }
        }

        if (downloaded != null && downloaded.Length > 0)
        {
            await File.WriteAllBytesAsync(localFile, downloaded, ct).ConfigureAwait(false);
            return localFile;
        }

        return null;
    }

    // ── Hierarchical Vault Folders ────────────────────────────────────────────

    public IReadOnlyList<PrismFolder> ChildFolders(string? parentId)
    {
        lock (_stateLock)
        {
            return _folders
                .Where(f => string.Equals(f.ParentId, parentId, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }
    }

    public PrismFolder? GetFolderById(string? folderId)
    {
        if (string.IsNullOrWhiteSpace(folderId))
        {
            return null;
        }

        lock (_stateLock)
        {
            return _folders.FirstOrDefault(f => string.Equals(f.Id, folderId, StringComparison.OrdinalIgnoreCase));
        }
    }

    public IReadOnlyList<PrismFolder> GetFolderBreadcrumb(string? folderId)
    {
        var chain = new List<PrismFolder>();
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string? cursor = folderId;
        while (!string.IsNullOrWhiteSpace(cursor) && visited.Add(cursor))
        {
            var folder = GetFolderById(cursor);
            if (folder == null)
            {
                break;
            }
            chain.Add(folder);
            cursor = folder.ParentId;
        }
        chain.Reverse();
        return chain;
    }

    public HashSet<string> GetDescendantFolderIds(string folderId)
    {
        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { folderId };
        var queue = new Queue<string>();
        queue.Enqueue(folderId);
        List<PrismFolder> snapshot;
        lock (_stateLock)
        {
            snapshot = _folders.ToList();
        }

        while (queue.Count > 0)
        {
            string current = queue.Dequeue();
            foreach (var child in snapshot)
            {
                if (string.Equals(child.ParentId, current, StringComparison.OrdinalIgnoreCase) && result.Add(child.Id))
                {
                    queue.Enqueue(child.Id);
                }
            }
        }
        return result;
    }

    public IReadOnlyList<PrismFolderNode> GetFlattenedFolderHierarchy(string? excludingRootId = null)
    {
        var excluded = !string.IsNullOrWhiteSpace(excludingRootId)
            ? GetDescendantFolderIds(excludingRootId)
            : new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        List<PrismFolder> snapshot;
        lock (_stateLock)
        {
            snapshot = _folders.ToList();
        }

        var result = new List<PrismFolderNode>();
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void Walk(string? parentId, int depth)
        {
            foreach (var f in snapshot)
            {
                if (string.Equals(f.ParentId, parentId, StringComparison.OrdinalIgnoreCase) &&
                    !excluded.Contains(f.Id) &&
                    visited.Add(f.Id))
                {
                    result.Add(new PrismFolderNode(f, depth));
                    Walk(f.Id, depth + 1);
                }
            }
        }

        Walk(null, 0);
        foreach (var f in snapshot)
        {
            if (!excluded.Contains(f.Id) && visited.Add(f.Id))
            {
                result.Add(new PrismFolderNode(f, 0));
                Walk(f.Id, 1);
            }
        }

        return result;
    }

    public int GetClipCount(string? folderId, bool includeSubfolders = true)
    {
        List<PrismClip> snapshot;
        lock (_stateLock)
        {
            snapshot = _clips.ToList();
        }

        if (string.IsNullOrWhiteSpace(folderId))
        {
            return snapshot.Count(c => string.IsNullOrWhiteSpace(c.FolderId));
        }

        if (includeSubfolders)
        {
            var ids = GetDescendantFolderIds(folderId);
            return snapshot.Count(c => !string.IsNullOrWhiteSpace(c.FolderId) && ids.Contains(c.FolderId));
        }

        return snapshot.Count(c => string.Equals(c.FolderId, folderId, StringComparison.OrdinalIgnoreCase));
    }

    public async Task<PrismFolder> CreateFolderAsync(
        string name = PrismFolder.DefaultName,
        string? parentId = null,
        string colorHex = PrismFolder.DefaultColorHex)
    {
        await EnsureLoadedAsync().ConfigureAwait(false);
        string? validatedParent = GetFolderById(parentId)?.Id;
        int siblingMax = ChildFolders(validatedParent).Select(f => f.SortOrder).DefaultIfEmpty(-1).Max();
        var now = DateTime.UtcNow;
        bool localOnly = IsLocalOnlyMode;
        var created = new PrismFolder
        {
            Id = Guid.NewGuid().ToString("D"),
            UserId = localOnly ? null : _supabaseClient.Auth.CurrentUser?.Id,
            ParentId = validatedParent,
            Name = string.IsNullOrWhiteSpace(name) ? PrismFolder.DefaultName : name.Trim(),
            ColorHex = string.IsNullOrWhiteSpace(colorHex) ? PrismFolder.DefaultColorHex : colorHex.Trim(),
            SortOrder = siblingMax + 1,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
        if (localOnly)
        {
            lock (_stateLock) _localOnlyFolderIds.Add(created.Id);
            SavePrivacyPrefsToDisk();
        }

        var conn = _databaseService.Connection;
        await conn.InsertOrReplaceAsync(ToLocalFolder(created, syncedTicks: null)).ConfigureAwait(false);
        await ReloadLocalStateCoreAsync().ConfigureAwait(false);
        NotifyDataChanged();
        _ = Task.Run(() => PushSingleFolderIfAuthenticatedAsync(created));
        return created;
    }

    public async Task UpdateFolderAsync(
        string folderId,
        string? name = null,
        string? colorHex = null,
        bool updateParent = false,
        string? newParentId = null)
    {
        await EnsureLoadedAsync().ConfigureAwait(false);
        var conn = _databaseService.Connection;
        var existing = await conn.FindAsync<LocalPrismFolder>(folderId).ConfigureAwait(false);
        if (existing == null || existing.IsDeleted)
        {
            return;
        }

        if (name != null)
        {
            existing.Name = string.IsNullOrWhiteSpace(name) ? PrismFolder.DefaultName : name.Trim();
        }
        if (!string.IsNullOrWhiteSpace(colorHex))
        {
            existing.ColorHex = colorHex.Trim();
        }
        if (updateParent)
        {
            if (string.IsNullOrWhiteSpace(newParentId))
            {
                existing.ParentId = null;
            }
            else
            {
                var forbidden = GetDescendantFolderIds(folderId);
                if (!forbidden.Contains(newParentId) && GetFolderById(newParentId) != null)
                {
                    existing.ParentId = newParentId;
                }
            }
        }

        existing.UpdatedAtTicks = DateTime.UtcNow.Ticks;
        existing.SyncedAtTicks = null;
        await conn.InsertOrReplaceAsync(existing).ConfigureAwait(false);
        await ReloadLocalStateCoreAsync().ConfigureAwait(false);
        NotifyDataChanged();
        _ = Task.Run(() => PushSingleFolderIfAuthenticatedAsync(FromLocalFolder(existing)));
    }

    public async Task MoveClipsAsync(IEnumerable<string> clipIds, string? targetFolderId)
    {
        await EnsureLoadedAsync().ConfigureAwait(false);
        var idSet = new HashSet<string>(clipIds ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);
        if (idSet.Count == 0)
        {
            return;
        }

        string? validatedTarget = GetFolderById(targetFolderId)?.Id;
        var conn = _databaseService.Connection;
        long nowTicks = DateTime.UtcNow.Ticks;
        var changed = new List<LocalPrismClip>();

        foreach (string cid in idSet)
        {
            var existing = await conn.FindAsync<LocalPrismClip>(cid).ConfigureAwait(false);
            if (existing != null && !existing.IsDeleted &&
                !string.Equals(existing.FolderId, validatedTarget, StringComparison.OrdinalIgnoreCase))
            {
                existing.FolderId = validatedTarget;
                existing.UpdatedAtTicks = nowTicks;
                existing.SyncedAtTicks = null;
                await conn.InsertOrReplaceAsync(existing).ConfigureAwait(false);
                changed.Add(existing);
            }
        }

        if (changed.Count > 0)
        {
            await ReloadLocalStateCoreAsync().ConfigureAwait(false);
            NotifyDataChanged();
            _ = Task.Run(async () =>
            {
                foreach (var c in changed)
                {
                    await PushSingleClipIfAuthenticatedAsync(FromLocalClip(c)).ConfigureAwait(false);
                }
            });
        }
    }

    public async Task DeleteFolderAsync(string folderId, bool deleteContents = false)
    {
        await EnsureLoadedAsync().ConfigureAwait(false);
        var conn = _databaseService.Connection;
        var target = await conn.FindAsync<LocalPrismFolder>(folderId).ConfigureAwait(false);
        if (target == null || target.IsDeleted)
        {
            return;
        }

        long nowTicks = DateTime.UtcNow.Ticks;

        if (deleteContents)
        {
            var subtree = GetDescendantFolderIds(folderId);
            var deletedClips = (await conn.Table<LocalPrismClip>().Where(c => !c.IsDeleted).ToListAsync().ConfigureAwait(false))
                .Where(c => !string.IsNullOrWhiteSpace(c.FolderId) && subtree.Contains(c.FolderId))
                .ToList();
            foreach (var clip in deletedClips)
            {
                clip.IsDeleted = true;
                clip.UpdatedAtTicks = nowTicks;
                clip.SyncedAtTicks = null;
                await conn.InsertOrReplaceAsync(clip).ConfigureAwait(false);
            }

            var deletedFolders = (await conn.Table<LocalPrismFolder>().Where(f => !f.IsDeleted).ToListAsync().ConfigureAwait(false))
                .Where(f => subtree.Contains(f.Id))
                .ToList();
            foreach (var f in deletedFolders)
            {
                f.IsDeleted = true;
                f.UpdatedAtTicks = nowTicks;
                f.SyncedAtTicks = null;
                await conn.InsertOrReplaceAsync(f).ConfigureAwait(false);
            }

            await ReloadLocalStateCoreAsync().ConfigureAwait(false);
            NotifyDataChanged();

            _ = Task.Run(async () =>
            {
                foreach (var c in deletedClips)
                {
                    await PushSingleClipIfAuthenticatedAsync(FromLocalClip(c)).ConfigureAwait(false);
                }
                foreach (var f in deletedFolders)
                {
                    await PushSingleFolderIfAuthenticatedAsync(FromLocalFolder(f)).ConfigureAwait(false);
                }
            });
            return;
        }

        string? fallbackParent = target.ParentId;

        var affectedClips = (await conn.Table<LocalPrismClip>().Where(c => !c.IsDeleted).ToListAsync().ConfigureAwait(false))
            .Where(c => string.Equals(c.FolderId, folderId, StringComparison.OrdinalIgnoreCase))
            .ToList();
        foreach (var clip in affectedClips)
        {
            clip.FolderId = fallbackParent;
            clip.UpdatedAtTicks = nowTicks;
            clip.SyncedAtTicks = null;
            await conn.InsertOrReplaceAsync(clip).ConfigureAwait(false);
        }

        var affectedSubfolders = (await conn.Table<LocalPrismFolder>().Where(f => !f.IsDeleted).ToListAsync().ConfigureAwait(false))
            .Where(f => string.Equals(f.ParentId, folderId, StringComparison.OrdinalIgnoreCase))
            .ToList();
        foreach (var sub in affectedSubfolders)
        {
            sub.ParentId = fallbackParent;
            sub.UpdatedAtTicks = nowTicks;
            sub.SyncedAtTicks = null;
            await conn.InsertOrReplaceAsync(sub).ConfigureAwait(false);
        }

        target.IsDeleted = true;
        target.UpdatedAtTicks = nowTicks;
        target.SyncedAtTicks = null;
        await conn.InsertOrReplaceAsync(target).ConfigureAwait(false);

        await ReloadLocalStateCoreAsync().ConfigureAwait(false);
        NotifyDataChanged();

        _ = Task.Run(async () =>
        {
            foreach (var c in affectedClips)
            {
                await PushSingleClipIfAuthenticatedAsync(FromLocalClip(c)).ConfigureAwait(false);
            }
            foreach (var s in affectedSubfolders)
            {
                await PushSingleFolderIfAuthenticatedAsync(FromLocalFolder(s)).ConfigureAwait(false);
            }
            await PushSingleFolderIfAuthenticatedAsync(FromLocalFolder(target)).ConfigureAwait(false);
        });
    }

    // ── Speed Dial Pinned Sites ───────────────────────────────────────────────

    public async Task TogglePinSiteAsync(string title, string url)
    {
        await EnsureLoadedAsync().ConfigureAwait(false);
        string? normalizedUrl = PrismSearchEngineHelper.ResolveOmniboxInput(url);
        if (string.IsNullOrWhiteSpace(normalizedUrl))
        {
            return;
        }

        var conn = _databaseService.Connection;
        var allPins = await conn.Table<LocalPrismPinnedSite>().ToListAsync().ConfigureAwait(false);
        var match = allPins.FirstOrDefault(p => string.Equals(p.Url.TrimEnd('/'), normalizedUrl.TrimEnd('/'), StringComparison.OrdinalIgnoreCase));

        if (match != null && !match.IsDeleted)
        {
            match.IsDeleted = true;
            match.UpdatedAtTicks = DateTime.UtcNow.Ticks;
            match.SyncedAtTicks = null;
            await conn.InsertOrReplaceAsync(match).ConfigureAwait(false);
            await ReloadLocalStateCoreAsync().ConfigureAwait(false);
            NotifyDataChanged();
            _ = Task.Run(() => PushSinglePinIfAuthenticatedAsync(FromLocalPin(match)));
        }
        else
        {
            bool localOnly = IsLocalOnlyMode;
            string scope = localOnly ? "local" : (_supabaseClient.Auth.CurrentUser?.Id ?? "local");
            string domain = PrismSearchEngineHelper.ExtractCleanDomain(normalizedUrl);
            var pin = new PrismPinnedSite
            {
                Id = match?.Id ?? PrismPinnedSite.DeterministicId(scope, normalizedUrl),
                UserId = localOnly ? null : _supabaseClient.Auth.CurrentUser?.Id,
                Title = string.IsNullOrWhiteSpace(title) ? domain : title.Trim(),
                Url = normalizedUrl,
                Domain = domain,
                IconUrl = $"https://www.google.com/s2/favicons?domain={domain}&sz=64",
                DisplayOrder = PinnedSites.Count,
                IsDeleted = false,
                CreatedAtUtc = DateTime.UtcNow,
                UpdatedAtUtc = DateTime.UtcNow
            };
            if (localOnly)
            {
                lock (_stateLock) _localOnlyPinIds.Add(pin.Id);
                SavePrivacyPrefsToDisk();
            }

            await conn.InsertOrReplaceAsync(ToLocalPin(pin, syncedTicks: null)).ConfigureAwait(false);
            await ReloadLocalStateCoreAsync().ConfigureAwait(false);
            NotifyDataChanged();
            _ = Task.Run(() => PushSinglePinIfAuthenticatedAsync(pin));
        }
    }

    public async Task DeletePinnedSiteAsync(string pinId)
    {
        await EnsureLoadedAsync().ConfigureAwait(false);
        var conn = _databaseService.Connection;
        var existing = await conn.FindAsync<LocalPrismPinnedSite>(pinId).ConfigureAwait(false);
        if (existing == null)
        {
            return;
        }

        existing.IsDeleted = true;
        existing.UpdatedAtTicks = DateTime.UtcNow.Ticks;
        existing.SyncedAtTicks = null;
        await conn.InsertOrReplaceAsync(existing).ConfigureAwait(false);
        await ReloadLocalStateCoreAsync().ConfigureAwait(false);
        NotifyDataChanged();

        _ = Task.Run(() => PushSinglePinIfAuthenticatedAsync(FromLocalPin(existing)));
    }

    // ── Ecosystem Bridges (`TagDoS` & `News`) ─────────────────────────────────

    public async Task SendClipToTagdosAsync(PrismClip clip)
    {
        var tagList = new List<string> { "prism" };
        tagList.AddRange(clip.Tags);
        string tagFooter = string.Join(" ", tagList.Distinct(StringComparer.OrdinalIgnoreCase).Select(t => $"#{t}"));
        string body = !string.IsNullOrWhiteSpace(clip.ContentText)
            ? $"> {clip.ContentText}\n\n🔗 {clip.SourceUrl}\n{tagFooter}"
            : $"🔗 {clip.SourceUrl}\n{tagFooter}";

        var createdNote = await _tagdosService.CreateQuickNoteAsync($"💎 {clip.Title}", body, isPinned: false).ConfigureAwait(false);

        var conn = _databaseService.Connection;
        var local = await conn.FindAsync<LocalPrismClip>(clip.Id).ConfigureAwait(false);
        if (local != null)
        {
            local.TagdosNoteId = createdNote.Id;
            local.UpdatedAtTicks = DateTime.UtcNow.Ticks;
            local.SyncedAtTicks = null;
            await conn.InsertOrReplaceAsync(local).ConfigureAwait(false);
            await ReloadLocalStateCoreAsync().ConfigureAwait(false);
            NotifyDataChanged();
            _ = Task.Run(() => PushSingleClipIfAuthenticatedAsync(FromLocalClip(local)));
        }
    }

    public async Task SendTasksToTagdosAsync(IReadOnlyList<string> tasks, string pageTitle, string sourceUrl)
    {
        if (tasks.Count == 0)
        {
            return;
        }

        string checklist = string.Join("\n", tasks.Select(t => $"- [ ] {t}"));
        string content = $"{checklist}\n\n🔗 {sourceUrl}\n#prism #tasks";
        string title = string.IsNullOrWhiteSpace(pageTitle) ? "🎯 Prism Action Items" : $"🎯 Tasks: {pageTitle}";
        await _tagdosService.CreateQuickNoteAsync(title, content, isPinned: false).ConfigureAwait(false);
    }

    public async Task SaveClipToReadLaterAsync(PrismClip clip)
    {
        if (string.IsNullOrWhiteSpace(clip.SourceUrl))
        {
            return;
        }

        var rssItem = new RssItem
        {
            Title = clip.Title,
            Link = clip.SourceUrl,
            Description = clip.ContentText,
            PublishDate = clip.CreatedAtUtc,
            PublicationName = string.IsNullOrWhiteSpace(clip.Domain) ? "Prism Web" : clip.Domain
        };

        await _rssArticleService.SaveArticleAsync(
            rssItem,
            rssItem.PublicationName ?? "Prism Web",
            clip.PreviewImageUrl,
            SavedArticleType.ReadLater).ConfigureAwait(false);
    }

    public async Task SubscribeRssFeedAsync(string feedUrl, string feedTitle)
    {
        if (string.IsNullOrWhiteSpace(feedUrl))
        {
            return;
        }

        string userId = _supabaseClient.Auth.CurrentUser?.Id ?? "local_user";
        string domain = PrismSearchEngineHelper.ExtractCleanDomain(feedUrl);
        string name = string.IsNullOrWhiteSpace(feedTitle) ? domain : feedTitle.Trim();
        await _rssFeedService.AddFeedAsync(feedUrl.Trim(), name, "Tech", userId).ConfigureAwait(false);
    }

    // ── Prism Co-Pilot (Gemini 2.5 Flash + Windows Hardware NPU + Extractive) ─

    public Task<PrismCoPilotTurn> RunCoPilotActionAsync(
        PrismCoPilotAction action,
        string pageTitle,
        string sourceUrl,
        string bodyText,
        string? selectedText,
        CancellationToken ct = default)
    {
        string promptLabel = action switch
        {
            PrismCoPilotAction.TldrSummary => "TL;DR Summary",
            PrismCoPilotAction.ExtractTasks => "Extract Actionable Tasks",
            PrismCoPilotAction.KeyFactsAndNumbers => "Key Facts & Numbers",
            PrismCoPilotAction.ExplainSelection => "Explain Selection",
            _ => "Analyze Page"
        };

        string instruction = action switch
        {
            PrismCoPilotAction.TldrSummary => "Provide a crisp 2-3 sentence executive summary and 3-5 high-signal bullet points.",
            PrismCoPilotAction.ExtractTasks => "Extract concrete, actionable follow-up tasks or next steps from this page.",
            PrismCoPilotAction.KeyFactsAndNumbers => "Extract the most important quantitative metrics, dates, benchmarks, and verifiable facts.",
            PrismCoPilotAction.ExplainSelection => "Explain the selected passage clearly in context and highlight why it matters.",
            _ => "Summarize this page clearly."
        };

        return ExecuteCoPilotCoreAsync(promptLabel, instruction, pageTitle, sourceUrl, bodyText, selectedText, ct);
    }

    public Task<PrismCoPilotTurn> AskCoPilotQuestionAsync(
        string question,
        string pageTitle,
        string sourceUrl,
        string bodyText,
        string? selectedText,
        CancellationToken ct = default)
    {
        return ExecuteCoPilotCoreAsync(
            question.Trim(),
            $"Answer the user's question accurately based on the page context: {question.Trim()}",
            pageTitle,
            sourceUrl,
            bodyText,
            selectedText,
            ct);
    }

    private async Task<PrismCoPilotTurn> ExecuteCoPilotCoreAsync(
        string promptLabel,
        string instruction,
        string pageTitle,
        string sourceUrl,
        string bodyText,
        string? selectedText,
        CancellationToken ct)
    {
        string truncatedBody = bodyText.Length > 12000 ? bodyText.Substring(0, 12000) : bodyText;
        string truncatedSelection = !string.IsNullOrWhiteSpace(selectedText)
            ? (selectedText.Length > 2500 ? selectedText.Substring(0, 2500) : selectedText)
            : string.Empty;

        var settings = SettingsService.Load();
        string? geminiKey = !string.IsNullOrWhiteSpace(settings.PrismGeminiApiKey)
            ? settings.PrismGeminiApiKey
            : Environment.GetEnvironmentVariable("GEMINI_API_KEY");

        // Tier 1: Gemini 2.5 Flash structured synthesis when API key is configured
        if (!string.IsNullOrWhiteSpace(geminiKey))
        {
            var geminiTurn = await TryInvokeGeminiAsync(promptLabel, instruction, pageTitle, sourceUrl, truncatedBody, truncatedSelection, geminiKey!, ct).ConfigureAwait(false);
            if (geminiTurn != null)
            {
                return geminiTurn;
            }
        }

        // Tier 2: Windows 11 On-Device Hardware NPU (Phi Silica 45 TOPS) or Local GGUF AI
        try
        {
            if (await _smartIntelligence.IsModelReadyAsync().ConfigureAwait(false))
            {
                await _smartIntelligence.InitializeAsync().ConfigureAwait(false);
                string sysPrompt = "You are Prism Co-Pilot inside DayOne. Respond concisely with clear markdown paragraphs and bullet points.";
                string localBody = truncatedBody.Length > 3800 ? truncatedBody.Substring(0, 3800) : truncatedBody;
                string userPrompt = $"Page: {pageTitle} ({sourceUrl})\n" +
                                    (!string.IsNullOrEmpty(truncatedSelection) ? $"Selected Text:\n{truncatedSelection}\n\n" : string.Empty) +
                                    $"Content:\n{localBody}\n\nTask: {instruction}";

                string rawResponse = await _smartIntelligence.GenerateResponseAsync(sysPrompt, userPrompt, ct).ConfigureAwait(false);
                if (!string.IsNullOrWhiteSpace(rawResponse))
                {
                    var bullets = ExtractMarkdownBullets(rawResponse);
                    return new PrismCoPilotTurn
                    {
                        Prompt = promptLabel,
                        ResponseMarkdown = rawResponse.Trim(),
                        KeyBullets = bullets.Take(5).ToList(),
                        SuggestedTasks = promptLabel.Contains("Task", StringComparison.OrdinalIgnoreCase) ? bullets.Take(5).ToList() : new List<string>(),
                        EngineBadge = _smartIntelligence.IsPhiSilicaActive ? "Phi Silica NPU" : _smartIntelligence.ActiveEngineName,
                        SourceUrl = sourceUrl,
                        PageTitle = pageTitle
                    };
                }
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[PrismService] Local NPU/AI fallback notice: {ex.Message}");
        }

        // Tier 3: Deterministic zero-latency extractive synthesis
        return BuildDeterministicFallbackTurn(promptLabel, pageTitle, sourceUrl, truncatedBody, truncatedSelection);
    }

    private async Task<PrismCoPilotTurn?> TryInvokeGeminiAsync(
        string promptLabel,
        string instruction,
        string pageTitle,
        string sourceUrl,
        string bodyText,
        string selectedText,
        string apiKey,
        CancellationToken ct)
    {
        try
        {
            string endpoint = $"https://generativelanguage.googleapis.com/v1beta/models/{PrimaryGeminiModel}:generateContent?key={Uri.EscapeDataString(apiKey.Trim())}";
            string prompt =
                "You are Prism Co-Pilot inside DayOne. Return ONLY valid JSON with keys: " +
                "\"summary\" (string), \"bullets\" (array of up to 5 strings), \"tasks\" (array of up to 5 actionable strings).\n\n" +
                $"Title: {pageTitle}\nURL: {sourceUrl}\n" +
                (!string.IsNullOrEmpty(selectedText) ? $"Selected Text:\n{selectedText}\n\n" : string.Empty) +
                $"Page Content:\n{bodyText}\n\nInstruction: {instruction}";

            var payload = new JObject
            {
                ["contents"] = new JArray
                {
                    new JObject
                    {
                        ["parts"] = new JArray { new JObject { ["text"] = prompt } }
                    }
                },
                ["generationConfig"] = new JObject
                {
                    ["temperature"] = 0.25,
                    ["responseMimeType"] = "application/json"
                }
            };

            var client = _httpClientFactory.CreateClient();
            using var content = new StringContent(payload.ToString(Formatting.None), Encoding.UTF8, "application/json");
            using var resp = await client.PostAsync(endpoint, content, ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
            {
                return null;
            }

            string respBody = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            var root = JObject.Parse(respBody);
            string? textJson = root["candidates"]?[0]?["content"]?["parts"]?[0]?["text"]?.ToString();
            if (string.IsNullOrWhiteSpace(textJson))
            {
                return null;
            }

            var parsed = JObject.Parse(textJson);
            string summary = parsed["summary"]?.ToString() ?? string.Empty;
            var bullets = parsed["bullets"]?.Values<string?>().Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s!.Trim()).ToList() ?? new List<string>();
            var tasks = parsed["tasks"]?.Values<string?>().Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s!.Trim()).ToList() ?? new List<string>();

            if (string.IsNullOrWhiteSpace(summary) && bullets.Count == 0)
            {
                return null;
            }

            return new PrismCoPilotTurn
            {
                Prompt = promptLabel,
                ResponseMarkdown = summary,
                KeyBullets = bullets,
                SuggestedTasks = tasks,
                EngineBadge = "Gemini 2.5 Flash",
                SourceUrl = sourceUrl,
                PageTitle = pageTitle
            };
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[PrismService] Gemini request warning: {ex.Message}");
            return null;
        }
    }

    private static List<string> ExtractMarkdownBullets(string markdown)
    {
        return markdown
            .Split('\n')
            .Select(line => line.Trim())
            .Where(line => line.StartsWith("- ", StringComparison.Ordinal) || line.StartsWith("* ", StringComparison.Ordinal) || line.StartsWith("• ", StringComparison.Ordinal))
            .Select(line => line.Substring(2).Trim())
            .Where(line => line.Length > 4)
            .ToList();
    }

    private static PrismCoPilotTurn BuildDeterministicFallbackTurn(
        string promptLabel,
        string pageTitle,
        string sourceUrl,
        string bodyText,
        string selectedText)
    {
        string source = !string.IsNullOrWhiteSpace(selectedText) ? selectedText : bodyText;
        var sentences = Regex.Split(source, @"(?<=[\.\!\?])\s+")
            .Select(s => Regex.Replace(s, @"\s+", " ").Trim())
            .Where(s => s.Length >= 40 && s.Length <= 260)
            .Distinct()
            .ToList();

        string lead = sentences.FirstOrDefault() ?? (string.IsNullOrWhiteSpace(pageTitle) ? "Page context extracted offline." : $"Extracted key context from {pageTitle}.");
        var bullets = sentences.Skip(1).Take(4).ToList();
        var tasks = new List<string>();
        if (promptLabel.Contains("Task", StringComparison.OrdinalIgnoreCase))
        {
            tasks.Add($"Review: {(string.IsNullOrWhiteSpace(pageTitle) ? sourceUrl : pageTitle)}");
            foreach (string s in bullets.Take(2))
            {
                tasks.Add(s.Length > 90 ? s.Substring(0, 87) + "..." : s);
            }
        }

        return new PrismCoPilotTurn
        {
            Prompt = promptLabel,
            ResponseMarkdown = lead,
            KeyBullets = bullets,
            SuggestedTasks = tasks,
            EngineBadge = "Offline Extractive",
            SourceUrl = sourceUrl,
            PageTitle = pageTitle
        };
    }

    // ── Lean Supabase Sync + Realtime + Storage ───────────────────────────────

    private sealed class SyncWatermarks
    {
        public Dictionary<string, DateTime> ClipsWatermarkByUser { get; set; } = new();
        public Dictionary<string, DateTime> FoldersWatermarkByUser { get; set; } = new();
        public Dictionary<string, DateTime> PinsWatermarkByUser { get; set; } = new();
    }

    private SyncWatermarks LoadWatermarks()
    {
        try
        {
            if (File.Exists(_watermarksPath))
            {
                return JsonConvert.DeserializeObject<SyncWatermarks>(File.ReadAllText(_watermarksPath)) ?? new SyncWatermarks();
            }
        }
        catch { }

        return new SyncWatermarks();
    }

    private void SaveWatermarks(SyncWatermarks wm)
    {
        try
        {
            Directory.CreateDirectory(_appFolder);
            File.WriteAllText(_watermarksPath, JsonConvert.SerializeObject(wm, Formatting.None));
        }
        catch { }
    }

    public async Task SyncWithRemoteAsync()
    {
        await EnsureLoadedAsync().ConfigureAwait(false);
        if (IsLocalOnlyMode) return;
        string? userId = _supabaseClient.Auth.CurrentUser?.Id;
        if (string.IsNullOrEmpty(userId))
        {
            return;
        }

        if (!await _syncLock.WaitAsync(0).ConfigureAwait(false))
        {
            return;
        }

        try
        {
            var conn = _databaseService.Connection;
            var watermarks = LoadWatermarks();
            bool anyChanged = false;

            // 0. Push & pull `prism_folders` first so foreign key references on `prism_clips` resolve cleanly
            var allLocalFolders = await conn.Table<LocalPrismFolder>().ToListAsync().ConfigureAwait(false);
            foreach (var dirtyFolder in allLocalFolders.Where(f => f.SyncedAtTicks == null))
            {
                bool isLocalFolder;
                lock (_stateLock) isLocalFolder = _localOnlyFolderIds.Contains(dirtyFolder.Id);
                if (isLocalFolder) continue;

                var remoteFolder = ToRemoteFolder(dirtyFolder, userId);
                Interlocked.Exchange(ref _lastLocalPushMs, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                await _supabaseClient.From<RemotePrismFolder>()
                    .Upsert(remoteFolder, new QueryOptions { Returning = QueryOptions.ReturnType.Minimal })
                    .ConfigureAwait(false);

                dirtyFolder.UserId = userId;
                dirtyFolder.SyncedAtTicks = DateTime.UtcNow.Ticks;
                await conn.InsertOrReplaceAsync(dirtyFolder).ConfigureAwait(false);
            }

            var folderQuery = _supabaseClient.From<RemotePrismFolder>()
                .Filter("user_id", Supabase.Postgrest.Constants.Operator.Equals, userId);

            if (watermarks.FoldersWatermarkByUser.TryGetValue(userId, out var folderWm))
            {
                string iso = folderWm.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture);
                folderQuery = folderQuery.Filter("updated_at", Supabase.Postgrest.Constants.Operator.GreaterThan, iso);
            }

            var remoteFoldersResp = await folderQuery
                .Order("sort_order", Supabase.Postgrest.Constants.Ordering.Ascending)
                .Limit(200)
                .Get()
                .ConfigureAwait(false);

            DateTime maxFolderUtc = watermarks.FoldersWatermarkByUser.TryGetValue(userId, out var existingFolderWm)
                ? existingFolderWm
                : DateTime.MinValue;

            foreach (var rf in remoteFoldersResp.Models)
            {
                DateTime rUpdated = rf.UpdatedAt.ToUniversalTime();
                if (rUpdated > maxFolderUtc)
                {
                    maxFolderUtc = rUpdated;
                }

                var localExisting = await conn.FindAsync<LocalPrismFolder>(rf.Id).ConfigureAwait(false);
                if (localExisting == null || rUpdated.Ticks >= localExisting.UpdatedAtTicks)
                {
                    await conn.InsertOrReplaceAsync(FromRemoteFolderToLocal(rf)).ConfigureAwait(false);
                    anyChanged = true;
                }
            }

            if (maxFolderUtc > DateTime.MinValue)
            {
                watermarks.FoldersWatermarkByUser[userId] = maxFolderUtc;
            }

            // 1. Push dirty local clips (`ReturnType.Minimal`)
            var allLocalClips = await conn.Table<LocalPrismClip>().ToListAsync().ConfigureAwait(false);
            foreach (var dirty in allLocalClips.Where(c => c.SyncedAtTicks == null))
            {
                bool isLocalClip;
                lock (_stateLock) isLocalClip = _localOnlyClipIds.Contains(dirty.Id);
                if (isLocalClip) continue;

                if (dirty.ClipType == "image" && string.IsNullOrEmpty(dirty.StoragePath) && !dirty.IsDeleted)
                {
                    string localImg = Path.Combine(_clipsImageFolder, $"{dirty.Id}.jpg");
                    if (File.Exists(localImg))
                    {
                        byte[] bytes = await File.ReadAllBytesAsync(localImg).ConfigureAwait(false);
                        dirty.StoragePath = await UploadImageToSupabaseStorageAsync(userId, dirty.Id, bytes).ConfigureAwait(false);
                    }
                }

                var remote = ToRemoteClip(dirty, userId);
                Interlocked.Exchange(ref _lastLocalPushMs, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                await _supabaseClient.From<RemotePrismClip>()
                    .Upsert(remote, new QueryOptions { Returning = QueryOptions.ReturnType.Minimal })
                    .ConfigureAwait(false);

                dirty.UserId = userId;
                dirty.SyncedAtTicks = DateTime.UtcNow.Ticks;
                await conn.InsertOrReplaceAsync(dirty).ConfigureAwait(false);
            }

            // 2. Pull incremental clip deltas since `updated_at` watermark
            var clipQuery = _supabaseClient.From<RemotePrismClip>()
                .Filter("user_id", Supabase.Postgrest.Constants.Operator.Equals, userId);

            if (watermarks.ClipsWatermarkByUser.TryGetValue(userId, out var clipWm))
            {
                string iso = clipWm.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture);
                clipQuery = clipQuery.Filter("updated_at", Supabase.Postgrest.Constants.Operator.GreaterThan, iso);
            }

            var remoteClipsResp = await clipQuery
                .Order("updated_at", Supabase.Postgrest.Constants.Ordering.Descending)
                .Limit(200)
                .Get()
                .ConfigureAwait(false);

            DateTime maxClipUtc = watermarks.ClipsWatermarkByUser.TryGetValue(userId, out var existingClipWm)
                ? existingClipWm
                : DateTime.MinValue;

            foreach (var rc in remoteClipsResp.Models)
            {
                DateTime rUpdated = rc.UpdatedAt.ToUniversalTime();
                if (rUpdated > maxClipUtc)
                {
                    maxClipUtc = rUpdated;
                }

                var localExisting = await conn.FindAsync<LocalPrismClip>(rc.Id).ConfigureAwait(false);
                if (localExisting == null || rUpdated.Ticks >= localExisting.UpdatedAtTicks)
                {
                    await conn.InsertOrReplaceAsync(FromRemoteClipToLocal(rc)).ConfigureAwait(false);
                    anyChanged = true;
                }
            }

            if (maxClipUtc > DateTime.MinValue)
            {
                watermarks.ClipsWatermarkByUser[userId] = maxClipUtc;
            }

            // 3. Push dirty local pinned sites
            var allLocalPins = await conn.Table<LocalPrismPinnedSite>().ToListAsync().ConfigureAwait(false);
            foreach (var dirtyPin in allLocalPins.Where(p => p.SyncedAtTicks == null))
            {
                bool isLocalPin;
                lock (_stateLock) isLocalPin = _localOnlyPinIds.Contains(dirtyPin.Id);
                if (isLocalPin) continue;

                string canonicalId = PrismPinnedSite.DeterministicId(userId, dirtyPin.Url);
                var remotePin = ToRemotePin(dirtyPin, userId, canonicalId);
                Interlocked.Exchange(ref _lastLocalPushMs, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                await _supabaseClient.From<RemotePrismPinnedSite>()
                    .Upsert(remotePin, new QueryOptions { Returning = QueryOptions.ReturnType.Minimal })
                    .ConfigureAwait(false);

                if (dirtyPin.Id != canonicalId)
                {
                    await conn.DeleteAsync(dirtyPin).ConfigureAwait(false);
                    dirtyPin.Id = canonicalId;
                }

                dirtyPin.UserId = userId;
                dirtyPin.SyncedAtTicks = DateTime.UtcNow.Ticks;
                await conn.InsertOrReplaceAsync(dirtyPin).ConfigureAwait(false);
                anyChanged = true;
            }

            // 4. Pull incremental pinned sites deltas
            var pinQuery = _supabaseClient.From<RemotePrismPinnedSite>()
                .Filter("user_id", Supabase.Postgrest.Constants.Operator.Equals, userId);

            if (watermarks.PinsWatermarkByUser.TryGetValue(userId, out var pinWm))
            {
                string iso = pinWm.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture);
                pinQuery = pinQuery.Filter("updated_at", Supabase.Postgrest.Constants.Operator.GreaterThan, iso);
            }

            var remotePinsResp = await pinQuery
                .Order("display_order", Supabase.Postgrest.Constants.Ordering.Ascending)
                .Get()
                .ConfigureAwait(false);

            DateTime maxPinUtc = watermarks.PinsWatermarkByUser.TryGetValue(userId, out var existingPinWm)
                ? existingPinWm
                : DateTime.MinValue;

            foreach (var rp in remotePinsResp.Models)
            {
                DateTime rUpdated = rp.UpdatedAt.ToUniversalTime();
                if (rUpdated > maxPinUtc)
                {
                    maxPinUtc = rUpdated;
                }

                var localExisting = await conn.FindAsync<LocalPrismPinnedSite>(rp.Id).ConfigureAwait(false);
                if (localExisting == null || rUpdated.Ticks >= localExisting.UpdatedAtTicks)
                {
                    await conn.InsertOrReplaceAsync(FromRemotePinToLocal(rp)).ConfigureAwait(false);
                    anyChanged = true;
                }
            }

            if (maxPinUtc > DateTime.MinValue)
            {
                watermarks.PinsWatermarkByUser[userId] = maxPinUtc;
            }

            SaveWatermarks(watermarks);

            if (anyChanged)
            {
                await ReloadLocalStateCoreAsync().ConfigureAwait(false);
                NotifyDataChanged();
            }

            if (_realtimeUserId != userId)
            {
                _ = Task.Run(() => SetupRealtimeAsync(forceRecreate: false));
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[PrismService] SyncWithRemoteAsync warning: {ex.Message}");
        }
        finally
        {
            _syncLock.Release();
        }
    }

    private void OnAuthStateChanged(IGotrueClient<User, Session> sender, Supabase.Gotrue.Constants.AuthState state)
    {
        if (state == Supabase.Gotrue.Constants.AuthState.SignedIn || state == Supabase.Gotrue.Constants.AuthState.TokenRefreshed)
        {
            _ = Task.Run(async () =>
            {
                await SetupRealtimeAsync(forceRecreate: false).ConfigureAwait(false);
                if (state == Supabase.Gotrue.Constants.AuthState.SignedIn)
                {
                    await SyncWithRemoteAsync().ConfigureAwait(false);
                }
            });
        }
        else if (state == Supabase.Gotrue.Constants.AuthState.SignedOut)
        {
            _realtimeUserId = null;
        }
    }

    private async Task SetupRealtimeAsync(bool forceRecreate)
    {
        if (IsLocalOnlyMode) return;
        string? userId = _supabaseClient.Auth.CurrentUser?.Id;
        if (string.IsNullOrEmpty(userId))
        {
            return;
        }

        if (!forceRecreate && _realtimeUserId == userId && _clipsChannel != null)
        {
            return;
        }

        try
        {
            if (!await _sessionGuardian.EnsureRealtimeConnectedAsync().ConfigureAwait(false))
            {
                return;
            }

            try { _clipsChannel?.Unsubscribe(); } catch { }
            try { _foldersChannel?.Unsubscribe(); } catch { }
            try { _pinsChannel?.Unsubscribe(); } catch { }

            _clipsChannel = await _supabaseClient.From<RemotePrismClip>()
                .On(Supabase.Realtime.PostgresChanges.PostgresChangesOptions.ListenType.All, (_, _) =>
                {
                    long elapsed = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - Interlocked.Read(ref _lastLocalPushMs);
                    if (elapsed > 1500)
                    {
                        _ = Task.Run(SyncWithRemoteAsync);
                    }
                })
                .ConfigureAwait(false);

            _foldersChannel = await _supabaseClient.From<RemotePrismFolder>()
                .On(Supabase.Realtime.PostgresChanges.PostgresChangesOptions.ListenType.All, (_, _) =>
                {
                    long elapsed = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - Interlocked.Read(ref _lastLocalPushMs);
                    if (elapsed > 1500)
                    {
                        _ = Task.Run(SyncWithRemoteAsync);
                    }
                })
                .ConfigureAwait(false);

            _pinsChannel = await _supabaseClient.From<RemotePrismPinnedSite>()
                .On(Supabase.Realtime.PostgresChanges.PostgresChangesOptions.ListenType.All, (_, _) =>
                {
                    long elapsed = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - Interlocked.Read(ref _lastLocalPushMs);
                    if (elapsed > 1500)
                    {
                        _ = Task.Run(SyncWithRemoteAsync);
                    }
                })
                .ConfigureAwait(false);

            _realtimeUserId = userId;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[PrismService] SetupRealtimeAsync warning: {ex.Message}");
        }
    }

    private async Task PersistAndPushClipAsync(PrismClip clip)
    {
        var conn = _databaseService.Connection;
        var local = ToLocalClip(clip, syncedTicks: null);
        await conn.InsertOrReplaceAsync(local).ConfigureAwait(false);
        await ReloadLocalStateCoreAsync().ConfigureAwait(false);
        NotifyDataChanged();

        _ = Task.Run(() => PushSingleClipIfAuthenticatedAsync(clip));
    }

    private async Task PushSingleClipIfAuthenticatedAsync(PrismClip clip)
    {
        if (IsLocalOnlyMode || IsLocalOnlyClip(clip.Id)) return;
        string? userId = _supabaseClient.Auth.CurrentUser?.Id;
        if (string.IsNullOrEmpty(userId))
        {
            return;
        }

        try
        {
            var local = ToLocalClip(clip, syncedTicks: null);
            var remote = ToRemoteClip(local, userId);
            Interlocked.Exchange(ref _lastLocalPushMs, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            await _supabaseClient.From<RemotePrismClip>()
                .Upsert(remote, new QueryOptions { Returning = QueryOptions.ReturnType.Minimal })
                .ConfigureAwait(false);

            local.UserId = userId;
            local.SyncedAtTicks = DateTime.UtcNow.Ticks;
            await _databaseService.Connection.InsertOrReplaceAsync(local).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[PrismService] PushSingleClip warning: {ex.Message}");
        }
    }

    private async Task PushSingleFolderIfAuthenticatedAsync(PrismFolder folder)
    {
        bool isLocalFolder;
        lock (_stateLock) isLocalFolder = _localOnlyFolderIds.Contains(folder.Id);
        if (IsLocalOnlyMode || isLocalFolder) return;
        string? userId = _supabaseClient.Auth.CurrentUser?.Id;
        if (string.IsNullOrEmpty(userId))
        {
            return;
        }

        try
        {
            var local = ToLocalFolder(folder, syncedTicks: null);
            var remote = ToRemoteFolder(local, userId);
            Interlocked.Exchange(ref _lastLocalPushMs, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            await _supabaseClient.From<RemotePrismFolder>()
                .Upsert(remote, new QueryOptions { Returning = QueryOptions.ReturnType.Minimal })
                .ConfigureAwait(false);

            local.UserId = userId;
            local.SyncedAtTicks = DateTime.UtcNow.Ticks;
            await _databaseService.Connection.InsertOrReplaceAsync(local).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[PrismService] PushSingleFolder warning: {ex.Message}");
        }
    }

    private async Task PushSinglePinIfAuthenticatedAsync(PrismPinnedSite pin)
    {
        bool isLocalPin;
        lock (_stateLock) isLocalPin = _localOnlyPinIds.Contains(pin.Id);
        if (IsLocalOnlyMode || isLocalPin) return;
        string? userId = _supabaseClient.Auth.CurrentUser?.Id;
        if (string.IsNullOrEmpty(userId))
        {
            return;
        }

        try
        {
            string canonicalId = PrismPinnedSite.DeterministicId(userId, pin.Url);
            var local = ToLocalPin(pin, syncedTicks: null);
            var remote = ToRemotePin(local, userId, canonicalId);
            Interlocked.Exchange(ref _lastLocalPushMs, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            await _supabaseClient.From<RemotePrismPinnedSite>()
                .Upsert(remote, new QueryOptions { Returning = QueryOptions.ReturnType.Minimal })
                .ConfigureAwait(false);

            local.Id = canonicalId;
            local.UserId = userId;
            local.SyncedAtTicks = DateTime.UtcNow.Ticks;
            await _databaseService.Connection.InsertOrReplaceAsync(local).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[PrismService] PushSinglePin warning: {ex.Message}");
        }
    }

    // ── Private `prism-clips` Storage & Max-1600px JPEG Compression ───────────

    private static async Task<(byte[] JpegBytes, int? Width, int? Height)> CompressToJpegMax1600Async(byte[] inputBytes)
    {
        try
        {
            using var inStream = new InMemoryRandomAccessStream();
            using (var writer = new DataWriter(inStream.GetOutputStreamAt(0)))
            {
                writer.WriteBytes(inputBytes);
                await writer.StoreAsync();
            }

            var decoder = await BitmapDecoder.CreateAsync(inStream);
            uint srcW = decoder.PixelWidth;
            uint srcH = decoder.PixelHeight;
            uint maxEdge = Math.Max(srcW, srcH);

            uint targetW = srcW;
            uint targetH = srcH;
            if (maxEdge > 1600)
            {
                double ratio = 1600.0 / maxEdge;
                targetW = Math.Max(1u, (uint)Math.Round(srcW * ratio));
                targetH = Math.Max(1u, (uint)Math.Round(srcH * ratio));
            }

            var softwareBitmap = await decoder.GetSoftwareBitmapAsync(
                BitmapPixelFormat.Bgra8,
                BitmapAlphaMode.Premultiplied,
                new BitmapTransform { ScaledWidth = targetW, ScaledHeight = targetH, InterpolationMode = BitmapInterpolationMode.Fant },
                ExifOrientationMode.RespectExifOrientation,
                ColorManagementMode.DoNotColorManage);

            using var outStream = new InMemoryRandomAccessStream();
            var propertySet = new BitmapPropertySet
            {
                { "ImageQuality", new BitmapTypedValue(0.82, Windows.Foundation.PropertyType.Single) }
            };
            var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.JpegEncoderId, outStream, propertySet);
            encoder.SetSoftwareBitmap(softwareBitmap);
            await encoder.FlushAsync();

            byte[] outBytes = new byte[outStream.Size];
            using (var reader = new DataReader(outStream.GetInputStreamAt(0)))
            {
                await reader.LoadAsync((uint)outStream.Size);
                reader.ReadBytes(outBytes);
            }

            softwareBitmap.Dispose();
            return (outBytes, (int)targetW, (int)targetH);
        }
        catch
        {
            return (inputBytes, null, null);
        }
    }

    private async Task<string?> UploadImageToSupabaseStorageAsync(string userId, string clipId, byte[] jpegBytes)
    {
        try
        {
            string? token = _supabaseClient.Auth.CurrentSession?.AccessToken;
            if (string.IsNullOrEmpty(token))
            {
                return null;
            }

            string remotePath = $"{userId.ToLowerInvariant()}/{clipId.ToLowerInvariant()}.jpg";
            string url = $"{Secrets.SupabaseUrl.TrimEnd('/')}/storage/v1/object/{BucketName}/{remotePath}";

            var client = _httpClientFactory.CreateClient();
            using var req = new HttpRequestMessage(HttpMethod.Post, url);
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            req.Headers.Add("apikey", Secrets.SupabaseKey);
            req.Headers.Add("x-upsert", "true");
            req.Content = new ByteArrayContent(jpegBytes);
            req.Content.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");

            using var resp = await client.SendAsync(req).ConfigureAwait(false);
            return resp.IsSuccessStatusCode ? remotePath : null;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[PrismService] Storage upload warning: {ex.Message}");
            return null;
        }
    }

    private async Task<byte[]?> DownloadStorageObjectAsync(string storagePath, CancellationToken ct)
    {
        try
        {
            string? token = _supabaseClient.Auth.CurrentSession?.AccessToken;
            if (string.IsNullOrEmpty(token))
            {
                return null;
            }

            string url = $"{Secrets.SupabaseUrl.TrimEnd('/')}/storage/v1/object/authenticated/{BucketName}/{storagePath.TrimStart('/')}";
            var client = _httpClientFactory.CreateClient();
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            req.Headers.Add("apikey", Secrets.SupabaseKey);

            using var resp = await client.SendAsync(req, ct).ConfigureAwait(false);
            return resp.IsSuccessStatusCode ? await resp.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false) : null;
        }
        catch
        {
            return null;
        }
    }

    private async Task DeleteStorageObjectAsync(string storagePath)
    {
        try
        {
            string? token = _supabaseClient.Auth.CurrentSession?.AccessToken;
            if (string.IsNullOrEmpty(token))
            {
                return;
            }

            string url = $"{Secrets.SupabaseUrl.TrimEnd('/')}/storage/v1/object/{BucketName}/{storagePath.TrimStart('/')}";
            var client = _httpClientFactory.CreateClient();
            using var req = new HttpRequestMessage(HttpMethod.Delete, url);
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            req.Headers.Add("apikey", Secrets.SupabaseKey);
            using var _ = await client.SendAsync(req).ConfigureAwait(false);
        }
        catch { }
    }

    // ── Entity Mappers ────────────────────────────────────────────────────────

    private static LocalPrismClip ToLocalClip(PrismClip c, long? syncedTicks) => new()
    {
        Id = c.Id,
        UserId = c.UserId,
        ClipType = c.ClipType.ToRawValue(),
        Title = c.Title,
        SourceUrl = c.SourceUrl,
        Domain = c.Domain,
        ContentText = c.ContentText,
        UserNote = c.UserNote,
        TagsJson = JsonConvert.SerializeObject(c.Tags),
        PreviewImageUrl = c.PreviewImageUrl,
        StoragePath = c.StoragePath,
        ImageWidth = c.ImageWidth,
        ImageHeight = c.ImageHeight,
        IsFavorite = c.IsFavorite,
        IsDeleted = c.IsDeleted,
        TagdosNoteId = c.TagdosNoteId,
        FolderId = c.FolderId,
        CreatedAtTicks = c.CreatedAtUtc.Ticks,
        UpdatedAtTicks = c.UpdatedAtUtc.Ticks,
        SyncedAtTicks = syncedTicks
    };

    private static PrismClip FromLocalClip(LocalPrismClip row)
    {
        List<string> tags = new();
        try
        {
            if (!string.IsNullOrWhiteSpace(row.TagsJson))
            {
                tags = JsonConvert.DeserializeObject<List<string>>(row.TagsJson) ?? new List<string>();
            }
        }
        catch { }

        return new PrismClip
        {
            Id = row.Id,
            UserId = row.UserId,
            ClipType = PrismClipTypeExtensions.FromRawValue(row.ClipType),
            Title = row.Title,
            SourceUrl = row.SourceUrl,
            Domain = row.Domain,
            ContentText = row.ContentText,
            UserNote = row.UserNote,
            Tags = tags,
            PreviewImageUrl = row.PreviewImageUrl,
            StoragePath = row.StoragePath,
            ImageWidth = row.ImageWidth,
            ImageHeight = row.ImageHeight,
            IsFavorite = row.IsFavorite,
            IsDeleted = row.IsDeleted,
            TagdosNoteId = row.TagdosNoteId,
            FolderId = row.FolderId,
            CreatedAtUtc = new DateTime(row.CreatedAtTicks, DateTimeKind.Utc),
            UpdatedAtUtc = new DateTime(row.UpdatedAtTicks, DateTimeKind.Utc)
        };
    }

    private static RemotePrismClip ToRemoteClip(LocalPrismClip row, string userId)
    {
        List<string> tags = new();
        try
        {
            if (!string.IsNullOrWhiteSpace(row.TagsJson))
            {
                tags = JsonConvert.DeserializeObject<List<string>>(row.TagsJson) ?? new List<string>();
            }
        }
        catch { }

        return new RemotePrismClip
        {
            Id = Guid.TryParse(row.Id, out _) ? row.Id : Guid.NewGuid().ToString("D"),
            UserId = userId,
            ClipType = row.ClipType,
            Title = row.Title,
            SourceUrl = row.SourceUrl,
            Domain = row.Domain,
            ContentText = row.ContentText,
            UserNote = row.UserNote,
            Tags = tags,
            PreviewImageUrl = row.PreviewImageUrl,
            StoragePath = row.StoragePath,
            ImageWidth = row.ImageWidth,
            ImageHeight = row.ImageHeight,
            IsFavorite = row.IsFavorite,
            IsDeleted = row.IsDeleted,
            TagdosNoteId = Guid.TryParse(row.TagdosNoteId, out _) ? row.TagdosNoteId : null,
            FolderId = Guid.TryParse(row.FolderId, out _) ? row.FolderId : null,
            CreatedAt = new DateTime(row.CreatedAtTicks, DateTimeKind.Utc),
            UpdatedAt = new DateTime(row.UpdatedAtTicks, DateTimeKind.Utc)
        };
    }

    private static LocalPrismClip FromRemoteClipToLocal(RemotePrismClip rc) => new()
    {
        Id = rc.Id,
        UserId = rc.UserId,
        ClipType = rc.ClipType,
        Title = rc.Title,
        SourceUrl = rc.SourceUrl,
        Domain = rc.Domain,
        ContentText = rc.ContentText,
        UserNote = rc.UserNote,
        TagsJson = JsonConvert.SerializeObject(rc.Tags ?? new List<string>()),
        PreviewImageUrl = rc.PreviewImageUrl,
        StoragePath = rc.StoragePath,
        ImageWidth = rc.ImageWidth,
        ImageHeight = rc.ImageHeight,
        IsFavorite = rc.IsFavorite,
        IsDeleted = rc.IsDeleted,
        TagdosNoteId = rc.TagdosNoteId,
        FolderId = rc.FolderId,
        CreatedAtTicks = rc.CreatedAt.ToUniversalTime().Ticks,
        UpdatedAtTicks = rc.UpdatedAt.ToUniversalTime().Ticks,
        SyncedAtTicks = DateTime.UtcNow.Ticks
    };

    private static LocalPrismFolder ToLocalFolder(PrismFolder f, long? syncedTicks) => new()
    {
        Id = f.Id,
        UserId = f.UserId,
        ParentId = string.Equals(f.ParentId, f.Id, StringComparison.OrdinalIgnoreCase) ? null : f.ParentId,
        Name = string.IsNullOrWhiteSpace(f.Name) ? PrismFolder.DefaultName : f.Name.Trim(),
        ColorHex = string.IsNullOrWhiteSpace(f.ColorHex) ? PrismFolder.DefaultColorHex : f.ColorHex,
        SortOrder = f.SortOrder,
        IsDeleted = f.IsDeleted,
        CreatedAtTicks = f.CreatedAtUtc.Ticks,
        UpdatedAtTicks = f.UpdatedAtUtc.Ticks,
        SyncedAtTicks = syncedTicks
    };

    private static PrismFolder FromLocalFolder(LocalPrismFolder row) => new()
    {
        Id = row.Id,
        UserId = row.UserId,
        ParentId = row.ParentId,
        Name = row.Name,
        ColorHex = row.ColorHex,
        SortOrder = row.SortOrder,
        IsDeleted = row.IsDeleted,
        CreatedAtUtc = new DateTime(row.CreatedAtTicks, DateTimeKind.Utc),
        UpdatedAtUtc = new DateTime(row.UpdatedAtTicks, DateTimeKind.Utc)
    };

    private static RemotePrismFolder ToRemoteFolder(LocalPrismFolder row, string userId) => new()
    {
        Id = Guid.TryParse(row.Id, out _) ? row.Id : Guid.NewGuid().ToString("D"),
        UserId = userId,
        ParentId = Guid.TryParse(row.ParentId, out _) ? row.ParentId : null,
        Name = string.IsNullOrWhiteSpace(row.Name) ? PrismFolder.DefaultName : row.Name.Trim(),
        ColorHex = string.IsNullOrWhiteSpace(row.ColorHex) ? PrismFolder.DefaultColorHex : row.ColorHex,
        SortOrder = row.SortOrder,
        IsDeleted = row.IsDeleted,
        CreatedAt = new DateTime(row.CreatedAtTicks, DateTimeKind.Utc),
        UpdatedAt = new DateTime(row.UpdatedAtTicks, DateTimeKind.Utc)
    };

    private static LocalPrismFolder FromRemoteFolderToLocal(RemotePrismFolder rf) => new()
    {
        Id = rf.Id,
        UserId = rf.UserId,
        ParentId = rf.ParentId,
        Name = string.IsNullOrWhiteSpace(rf.Name) ? PrismFolder.DefaultName : rf.Name.Trim(),
        ColorHex = string.IsNullOrWhiteSpace(rf.ColorHex) ? PrismFolder.DefaultColorHex : rf.ColorHex,
        SortOrder = rf.SortOrder,
        IsDeleted = rf.IsDeleted,
        CreatedAtTicks = rf.CreatedAt.ToUniversalTime().Ticks,
        UpdatedAtTicks = rf.UpdatedAt.ToUniversalTime().Ticks,
        SyncedAtTicks = DateTime.UtcNow.Ticks
    };

    private static LocalPrismPinnedSite ToLocalPin(PrismPinnedSite p, long? syncedTicks) => new()
    {
        Id = p.Id,
        UserId = p.UserId,
        Title = p.Title,
        Url = p.Url,
        Domain = p.Domain,
        IconUrl = p.IconUrl,
        DisplayOrder = p.DisplayOrder,
        IsDeleted = p.IsDeleted,
        CreatedAtTicks = p.CreatedAtUtc.Ticks,
        UpdatedAtTicks = p.UpdatedAtUtc.Ticks,
        SyncedAtTicks = syncedTicks
    };

    private static PrismPinnedSite FromLocalPin(LocalPrismPinnedSite row) => new()
    {
        Id = row.Id,
        UserId = row.UserId,
        Title = row.Title,
        Url = row.Url,
        Domain = row.Domain,
        IconUrl = row.IconUrl,
        DisplayOrder = row.DisplayOrder,
        IsDeleted = row.IsDeleted,
        CreatedAtUtc = new DateTime(row.CreatedAtTicks, DateTimeKind.Utc),
        UpdatedAtUtc = new DateTime(row.UpdatedAtTicks, DateTimeKind.Utc)
    };

    private static RemotePrismPinnedSite ToRemotePin(LocalPrismPinnedSite row, string userId, string canonicalId) => new()
    {
        Id = canonicalId,
        UserId = userId,
        Title = row.Title,
        Url = row.Url,
        Domain = row.Domain,
        IconUrl = row.IconUrl,
        DisplayOrder = row.DisplayOrder,
        IsDeleted = row.IsDeleted,
        CreatedAt = new DateTime(row.CreatedAtTicks, DateTimeKind.Utc),
        UpdatedAt = new DateTime(row.UpdatedAtTicks, DateTimeKind.Utc)
    };

    private static LocalPrismPinnedSite FromRemotePinToLocal(RemotePrismPinnedSite rp) => new()
    {
        Id = rp.Id,
        UserId = rp.UserId,
        Title = rp.Title,
        Url = rp.Url,
        Domain = rp.Domain,
        IconUrl = rp.IconUrl,
        DisplayOrder = rp.DisplayOrder,
        IsDeleted = rp.IsDeleted,
        CreatedAtTicks = rp.CreatedAt.ToUniversalTime().Ticks,
        UpdatedAtTicks = rp.UpdatedAt.ToUniversalTime().Ticks,
        SyncedAtTicks = DateTime.UtcNow.Ticks
    };

    private static PrismHistoryEntry FromLocalHistory(LocalPrismHistoryEntry row) => new()
    {
        Id = row.Id,
        Url = row.Url,
        NormalizedUrl = row.NormalizedUrl,
        Title = row.Title,
        Domain = row.Domain,
        FaviconUrl = row.FaviconUrl,
        VisitCount = Math.Max(1, row.VisitCount),
        LastVisitedAt = new DateTime(row.LastVisitedAtTicks, DateTimeKind.Utc),
        FirstVisitedAt = new DateTime(row.FirstVisitedAtTicks, DateTimeKind.Utc)
    };

    private void TryDeleteLocalClipFile(string clipId)
    {
        string localFile = Path.Combine(_clipsImageFolder, $"{clipId}.jpg");
        if (File.Exists(localFile))
        {
            try { File.Delete(localFile); } catch { }
        }
    }

    // ── Local Browsing History, Recently Closed Tabs & Omnibox Autocomplete ──

    private void LoadClosedTabsFromDisk()
    {
        try
        {
            if (!File.Exists(_closedTabsStatePath))
            {
                return;
            }

            string raw = File.ReadAllText(_closedTabsStatePath);
            var parsed = JsonConvert.DeserializeObject<List<PrismClosedTabRecord>>(raw);
            if (parsed != null)
            {
                lock (_stateLock)
                {
                    _recentlyClosedTabs = parsed
                        .Where(r => !string.IsNullOrWhiteSpace(r.Url))
                        .Take(PrismTrashRetention.MaxRecentlyClosedTabs)
                        .ToList();
                }
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[PrismService] LoadClosedTabsFromDisk warning: {ex.Message}");
        }
    }

    private void SaveClosedTabsToDisk()
    {
        try
        {
            List<PrismClosedTabRecord> snapshot;
            lock (_stateLock)
            {
                snapshot = _recentlyClosedTabs.Take(PrismTrashRetention.MaxRecentlyClosedTabs).ToList();
            }

            Directory.CreateDirectory(_appFolder);
            File.WriteAllText(_closedTabsStatePath, JsonConvert.SerializeObject(snapshot));
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[PrismService] SaveClosedTabsToDisk warning: {ex.Message}");
        }
    }

    private void RecordClosedTabCore(PrismTabState tab)
    {
        if (tab.IsPrivate || !ShouldRecordHistoryUrl(tab.Url))
        {
            return;
        }

        string normalized = NormalizeHistoryUrl(tab.Url);
        string domain = ExtractDomainSafe(tab.Url);
        string title = string.IsNullOrWhiteSpace(tab.Title) ? domain : tab.Title.Trim();

        _recentlyClosedTabs.RemoveAll(r => string.Equals(NormalizeHistoryUrl(r.Url), normalized, StringComparison.OrdinalIgnoreCase));
        _recentlyClosedTabs.Insert(0, new PrismClosedTabRecord
        {
            Id = Guid.NewGuid().ToString("D"),
            Url = tab.Url.Trim(),
            Title = title,
            Domain = domain,
            ClosedAt = DateTime.UtcNow
        });

        if (_recentlyClosedTabs.Count > PrismTrashRetention.MaxRecentlyClosedTabs)
        {
            _recentlyClosedTabs.RemoveRange(
                PrismTrashRetention.MaxRecentlyClosedTabs,
                _recentlyClosedTabs.Count - PrismTrashRetention.MaxRecentlyClosedTabs);
        }
    }

    public PrismTabState? ReopenLastClosedTab()
    {
        PrismClosedTabRecord? first;
        lock (_stateLock)
        {
            first = _recentlyClosedTabs.FirstOrDefault();
            if (first == null)
            {
                return null;
            }

            _recentlyClosedTabs.RemoveAt(0);
        }

        SaveClosedTabsToDisk();
        return OpenNewTab(first.Url, first.Title, isPrivate: false, selectImmediately: true);
    }

    public PrismTabState? ReopenClosedTab(string closedTabId)
    {
        PrismClosedTabRecord? match;
        lock (_stateLock)
        {
            match = _recentlyClosedTabs.FirstOrDefault(r => r.Id == closedTabId);
            if (match == null)
            {
                return null;
            }

            _recentlyClosedTabs.Remove(match);
        }

        SaveClosedTabsToDisk();
        return OpenNewTab(match.Url, match.Title, isPrivate: false, selectImmediately: true);
    }

    public void ClearRecentlyClosedTabs()
    {
        lock (_stateLock)
        {
            _recentlyClosedTabs.Clear();
        }
        SaveClosedTabsToDisk();
        NotifyDataChanged();
    }

    private static bool ShouldRecordHistoryUrl(string? rawUrl)
    {
        if (string.IsNullOrWhiteSpace(rawUrl))
        {
            return false;
        }

        string lower = rawUrl.Trim().ToLowerInvariant();
        if (!(lower.StartsWith("http://") || lower.StartsWith("https://")))
        {
            return false;
        }

        if (lower.Contains("/oauth")
            || lower.Contains("accounts.google.com/o/oauth2")
            || lower.Contains("appleid.apple.com/auth")
            || lower.Contains("login.live.com/oauth20")
            || lower.Contains("github.com/login/oauth")
            || lower.Contains("instagram.com/oauth")
            || lower.Contains("/dialog/oauth"))
        {
            return false;
        }

        return Uri.TryCreate(rawUrl.Trim(), UriKind.Absolute, out _);
    }

    private static string NormalizeHistoryUrl(string rawUrl)
    {
        if (!Uri.TryCreate(rawUrl.Trim(), UriKind.Absolute, out var uri))
        {
            return rawUrl.Trim();
        }

        var builder = new UriBuilder(uri)
        {
            Fragment = string.Empty
        };
        string rendered = builder.Uri.AbsoluteUri;
        if (rendered.EndsWith("/") && uri.AbsolutePath == "/")
        {
            rendered = rendered.TrimEnd('/');
        }

        return rendered;
    }

    private static string ExtractDomainSafe(string rawUrl)
    {
        if (Uri.TryCreate(rawUrl.Trim(), UriKind.Absolute, out var uri) && !string.IsNullOrWhiteSpace(uri.Host))
        {
            return uri.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase)
                ? uri.Host[4..]
                : uri.Host;
        }

        return rawUrl.Trim();
    }

    public async Task RecordHistoryVisitAsync(string url, string? title, bool isPrivate)
    {
        if (isPrivate || !ShouldRecordHistoryUrl(url))
        {
            return;
        }

        await EnsureLoadedAsync().ConfigureAwait(false);
        string cleanUrl = url.Trim();
        string normalized = NormalizeHistoryUrl(cleanUrl);
        string domain = ExtractDomainSafe(cleanUrl);
        string cleanTitle = string.IsNullOrWhiteSpace(title) ? domain : title.Trim();
        long nowTicks = DateTime.UtcNow.Ticks;

        var conn = _databaseService.Connection;
        var existing = await conn.Table<LocalPrismHistoryEntry>()
            .Where(h => h.NormalizedUrl == normalized)
            .FirstOrDefaultAsync()
            .ConfigureAwait(false);

        if (existing != null)
        {
            existing.Url = cleanUrl;
            existing.Title = cleanTitle;
            existing.Domain = domain;
            existing.VisitCount = Math.Max(1, existing.VisitCount) + 1;
            existing.LastVisitedAtTicks = nowTicks;
            await conn.InsertOrReplaceAsync(existing).ConfigureAwait(false);
        }
        else
        {
            var fresh = new LocalPrismHistoryEntry
            {
                Id = Guid.NewGuid().ToString("D"),
                Url = cleanUrl,
                NormalizedUrl = normalized,
                Title = cleanTitle,
                Domain = domain,
                FaviconUrl = $"https://{domain}/favicon.ico",
                VisitCount = 1,
                LastVisitedAtTicks = nowTicks,
                FirstVisitedAtTicks = nowTicks
            };
            await conn.InsertOrReplaceAsync(fresh).ConfigureAwait(false);
        }

        await ReloadLocalStateCoreAsync().ConfigureAwait(false);
        NotifyDataChanged();
    }

    public async Task DeleteHistoryEntryAsync(string entryId)
    {
        await EnsureLoadedAsync().ConfigureAwait(false);
        var conn = _databaseService.Connection;
        await conn.DeleteAsync<LocalPrismHistoryEntry>(entryId).ConfigureAwait(false);
        await ReloadLocalStateCoreAsync().ConfigureAwait(false);
        NotifyDataChanged();
    }

    public async Task ClearHistoryAsync(PrismHistoryClearRange range)
    {
        await EnsureLoadedAsync().ConfigureAwait(false);
        var conn = _databaseService.Connection;
        var nowUtc = DateTime.UtcNow;

        if (range == PrismHistoryClearRange.AllTime)
        {
            await conn.DeleteAllAsync<LocalPrismHistoryEntry>().ConfigureAwait(false);
            lock (_stateLock)
            {
                _recentlyClosedTabs.Clear();
            }
            SaveClosedTabsToDisk();
        }
        else
        {
            long cutoffTicks = range == PrismHistoryClearRange.LastHour
                ? nowUtc.AddHours(-1).Ticks
                : new DateTime(nowUtc.Year, nowUtc.Month, nowUtc.Day, 0, 0, 0, DateTimeKind.Utc).Ticks;

            var rows = await conn.Table<LocalPrismHistoryEntry>().ToListAsync().ConfigureAwait(false);
            foreach (var row in rows.Where(r => r.LastVisitedAtTicks >= cutoffTicks))
            {
                await conn.DeleteAsync(row).ConfigureAwait(false);
            }
            lock (_stateLock)
            {
                _recentlyClosedTabs.RemoveAll(r => r.ClosedAt.Ticks >= cutoffTicks);
            }
            SaveClosedTabsToDisk();
        }

        await ReloadLocalStateCoreAsync().ConfigureAwait(false);
        NotifyDataChanged();
    }

    public IReadOnlyList<PrismOmniboxSuggestion> GetOmniboxSuggestions(string query, int limit = 8)
    {
        string trimmed = query.Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            return Array.Empty<PrismOmniboxSuggestion>();
        }

        List<PrismPinnedSite> pins;
        List<PrismClip> clips;
        List<PrismHistoryEntry> history;
        HashSet<string> dismissed;
        lock (_stateLock)
        {
            pins = _pinnedSites.ToList();
            clips = _clips.ToList();
            history = _historyEntries.ToList();
            dismissed = new HashSet<string>(_dismissedSuggestionKeys, StringComparer.OrdinalIgnoreCase);
        }

        static double ScoreMatch(string candidateTitle, string candidateDomain, string candidateUrl, string q, double baseScore)
        {
            string titleL = candidateTitle.ToLowerInvariant();
            string domainL = candidateDomain.ToLowerInvariant();
            string urlL = candidateUrl.ToLowerInvariant();

            if (domainL.StartsWith(q)) return baseScore + 90;
            if (titleL.StartsWith(q)) return baseScore + 80;
            if (domainL.Contains(q)) return baseScore + 55;
            if (titleL.Contains(q)) return baseScore + 45;
            if (urlL.Contains(q)) return baseScore + 25;
            return -1;
        }

        var scored = new List<(double Score, PrismOmniboxSuggestion Item)>();
        var seenUrls = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var pin in pins)
        {
            double s = ScoreMatch(pin.Title, pin.Domain, pin.Url, trimmed, 300);
            if (s < 0) continue;
            string norm = NormalizeHistoryUrl(pin.Url);
            if (dismissed.Contains(norm) || !seenUrls.Add(norm)) continue;
            scored.Add((s, new PrismOmniboxSuggestion
            {
                Id = $"pin-{pin.Id}",
                Title = pin.Title,
                Url = pin.Url,
                Domain = pin.Domain,
                Source = PrismSuggestionSource.Pin
            }));
        }

        foreach (var clip in clips)
        {
            double s = ScoreMatch(clip.Title, clip.Domain, clip.SourceUrl, trimmed, 200);
            if (s < 0) continue;
            string norm = NormalizeHistoryUrl(clip.SourceUrl);
            if (dismissed.Contains(norm) || !seenUrls.Add(norm)) continue;
            scored.Add((s, new PrismOmniboxSuggestion
            {
                Id = $"clip-{clip.Id}",
                Title = clip.Title,
                Url = clip.SourceUrl,
                Domain = clip.Domain,
                Source = PrismSuggestionSource.Vault
            }));
        }

        foreach (var h in history)
        {
            double recencyBoost = Math.Max(0, 30 - (DateTime.UtcNow - h.LastVisitedAt).TotalDays);
            double visitBoost = Math.Min(30, h.VisitCount * 3.0);
            double s = ScoreMatch(h.Title, h.Domain, h.Url, trimmed, 100 + recencyBoost + visitBoost);
            if (s < 0) continue;
            string norm = NormalizeHistoryUrl(h.Url);
            if (dismissed.Contains(norm) || !seenUrls.Add(norm)) continue;
            scored.Add((s, new PrismOmniboxSuggestion
            {
                Id = $"hist-{h.Id}",
                Title = h.Title,
                Url = h.Url,
                Domain = h.Domain,
                Source = PrismSuggestionSource.History,
                VisitCount = h.VisitCount,
                LastVisitedAt = h.LastVisitedAt
            }));
        }

        return scored
            .OrderByDescending(x => x.Score)
            .Take(Math.Max(1, limit))
            .Select(x => x.Item)
            .ToList();
    }

    private void LoadDismissedSuggestionsFromDisk()
    {
        try
        {
            if (!File.Exists(_dismissedSuggestionsPath)) return;
            var arr = JsonConvert.DeserializeObject<List<string>>(File.ReadAllText(_dismissedSuggestionsPath));
            if (arr != null)
            {
                lock (_stateLock)
                {
                    _dismissedSuggestionKeys = new HashSet<string>(arr.Where(s => !string.IsNullOrWhiteSpace(s)), StringComparer.OrdinalIgnoreCase);
                }
            }
        }
        catch { }
    }

    private void SaveDismissedSuggestionsToDisk()
    {
        try
        {
            List<string> snapshot;
            lock (_stateLock) snapshot = _dismissedSuggestionKeys.ToList();
            Directory.CreateDirectory(_appFolder);
            File.WriteAllText(_dismissedSuggestionsPath, JsonConvert.SerializeObject(snapshot));
        }
        catch { }
    }

    public void ForgetAutocompleteSuggestion(PrismOmniboxSuggestion suggestion)
    {
        string norm = NormalizeHistoryUrl(suggestion.Url);
        if (suggestion.Source == PrismSuggestionSource.History)
        {
            List<string> idsToDelete;
            lock (_stateLock)
            {
                idsToDelete = _historyEntries
                    .Where(h => string.Equals(NormalizeHistoryUrl(h.Url), norm, StringComparison.OrdinalIgnoreCase))
                    .Select(h => h.Id)
                    .ToList();
                _historyEntries.RemoveAll(h => string.Equals(NormalizeHistoryUrl(h.Url), norm, StringComparison.OrdinalIgnoreCase));
            }
            NotifyDataChanged();
            _ = Task.Run(async () =>
            {
                var conn = _databaseService.Connection;
                foreach (var id in idsToDelete)
                {
                    await conn.DeleteAsync<LocalPrismHistoryEntry>(id).ConfigureAwait(false);
                }
            });
        }
        else
        {
            lock (_stateLock) _dismissedSuggestionKeys.Add(norm);
            SaveDismissedSuggestionsToDisk();
            NotifyDataChanged();
        }
    }

    public void ResetDismissedSuggestions()
    {
        lock (_stateLock) _dismissedSuggestionKeys.Clear();
        try { if (File.Exists(_dismissedSuggestionsPath)) File.Delete(_dismissedSuggestionsPath); } catch { }
        NotifyDataChanged();
    }

    // ── Vault Trash / Recently Deleted (On-Demand Fetch + Purge RPC) ─────────

    public async Task LoadRemoteTrashAsync(CancellationToken ct = default)
    {
        await EnsureLoadedAsync().ConfigureAwait(false);
        string? userId = _supabaseClient.Auth.CurrentUser?.Id;
        if (IsLocalOnlyMode || string.IsNullOrWhiteSpace(userId))
        {
            await ReloadLocalStateCoreAsync().ConfigureAwait(false);
            NotifyDataChanged();
            return;
        }

        lock (_stateLock) _isLoadingTrash = true;
        NotifyDataChanged();

        try
        {
            var conn = _databaseService.Connection;

            var clipsResp = await _supabaseClient.From<RemotePrismClip>()
                .Filter("user_id", Supabase.Postgrest.Constants.Operator.Equals, userId)
                .Filter("is_deleted", Supabase.Postgrest.Constants.Operator.Equals, "true")
                .Order("updated_at", Supabase.Postgrest.Constants.Ordering.Descending)
                .Limit(200)
                .Get(ct)
                .ConfigureAwait(false);

            foreach (var rc in clipsResp.Models)
            {
                if (!PrismTrashRetention.IsExpired(rc.UpdatedAt))
                {
                    await conn.InsertOrReplaceAsync(FromRemoteClipToLocal(rc)).ConfigureAwait(false);
                }
            }

            var foldersResp = await _supabaseClient.From<RemotePrismFolder>()
                .Filter("user_id", Supabase.Postgrest.Constants.Operator.Equals, userId)
                .Filter("is_deleted", Supabase.Postgrest.Constants.Operator.Equals, "true")
                .Order("updated_at", Supabase.Postgrest.Constants.Ordering.Descending)
                .Limit(100)
                .Get(ct)
                .ConfigureAwait(false);

            foreach (var rf in foldersResp.Models)
            {
                if (!PrismTrashRetention.IsExpired(rf.UpdatedAt))
                {
                    await conn.InsertOrReplaceAsync(FromRemoteFolderToLocal(rf)).ConfigureAwait(false);
                }
            }

            var pinsResp = await _supabaseClient.From<RemotePrismPinnedSite>()
                .Filter("user_id", Supabase.Postgrest.Constants.Operator.Equals, userId)
                .Filter("is_deleted", Supabase.Postgrest.Constants.Operator.Equals, "true")
                .Order("updated_at", Supabase.Postgrest.Constants.Ordering.Descending)
                .Limit(100)
                .Get(ct)
                .ConfigureAwait(false);

            foreach (var rp in pinsResp.Models)
            {
                if (!PrismTrashRetention.IsExpired(rp.UpdatedAt))
                {
                    await conn.InsertOrReplaceAsync(FromRemotePinToLocal(rp)).ConfigureAwait(false);
                }
            }

            await ReloadLocalStateCoreAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[PrismService] LoadRemoteTrashAsync warning: {ex.Message}");
        }
        finally
        {
            lock (_stateLock) _isLoadingTrash = false;
            NotifyDataChanged();
        }
    }

    public async Task RestoreClipAsync(string clipId)
    {
        await EnsureLoadedAsync().ConfigureAwait(false);
        var conn = _databaseService.Connection;
        var existing = await conn.FindAsync<LocalPrismClip>(clipId).ConfigureAwait(false);
        if (existing == null) return;

        if (!string.IsNullOrWhiteSpace(existing.FolderId))
        {
            var folderRow = await conn.FindAsync<LocalPrismFolder>(existing.FolderId).ConfigureAwait(false);
            if (folderRow == null || folderRow.IsDeleted)
            {
                existing.FolderId = null;
            }
        }

        existing.IsDeleted = false;
        existing.UpdatedAtTicks = DateTime.UtcNow.Ticks;
        existing.SyncedAtTicks = null;
        await conn.InsertOrReplaceAsync(existing).ConfigureAwait(false);

        await ReloadLocalStateCoreAsync().ConfigureAwait(false);
        NotifyDataChanged();
        _ = Task.Run(() => PushSingleClipIfAuthenticatedAsync(FromLocalClip(existing)));
    }

    public async Task RestoreFolderAsync(string folderId)
    {
        await EnsureLoadedAsync().ConfigureAwait(false);
        var conn = _databaseService.Connection;
        var existing = await conn.FindAsync<LocalPrismFolder>(folderId).ConfigureAwait(false);
        if (existing == null) return;

        if (!string.IsNullOrWhiteSpace(existing.ParentId))
        {
            var parentRow = await conn.FindAsync<LocalPrismFolder>(existing.ParentId).ConfigureAwait(false);
            if (parentRow == null || parentRow.IsDeleted)
            {
                existing.ParentId = null;
            }
        }

        existing.IsDeleted = false;
        existing.UpdatedAtTicks = DateTime.UtcNow.Ticks;
        existing.SyncedAtTicks = null;
        await conn.InsertOrReplaceAsync(existing).ConfigureAwait(false);

        await ReloadLocalStateCoreAsync().ConfigureAwait(false);
        NotifyDataChanged();
        _ = Task.Run(() => PushSingleFolderIfAuthenticatedAsync(FromLocalFolder(existing)));
    }

    public async Task RestorePinnedSiteAsync(string pinId)
    {
        await EnsureLoadedAsync().ConfigureAwait(false);
        var conn = _databaseService.Connection;
        var existing = await conn.FindAsync<LocalPrismPinnedSite>(pinId).ConfigureAwait(false);
        if (existing == null) return;

        existing.IsDeleted = false;
        existing.UpdatedAtTicks = DateTime.UtcNow.Ticks;
        existing.SyncedAtTicks = null;
        await conn.InsertOrReplaceAsync(existing).ConfigureAwait(false);

        await ReloadLocalStateCoreAsync().ConfigureAwait(false);
        NotifyDataChanged();
        _ = Task.Run(() => PushSinglePinIfAuthenticatedAsync(FromLocalPin(existing)));
    }

    public Task<PrismTrashPurgeResult> EmptyTrashAsync()
        => PurgeTrashCoreAsync(purgeAll: true, clipIds: null, folderIds: null, pinIds: null);

    public Task<PrismTrashPurgeResult> PermanentlyDeleteTrashItemsAsync(
        IEnumerable<string>? clipIds = null,
        IEnumerable<string>? folderIds = null,
        IEnumerable<string>? pinIds = null)
        => PurgeTrashCoreAsync(
            purgeAll: false,
            clipIds: clipIds?.Distinct().ToList(),
            folderIds: folderIds?.Distinct().ToList(),
            pinIds: pinIds?.Distinct().ToList());

    private async Task<PrismTrashPurgeResult> PurgeTrashCoreAsync(
        bool purgeAll,
        List<string>? clipIds,
        List<string>? folderIds,
        List<string>? pinIds)
    {
        await EnsureLoadedAsync().ConfigureAwait(false);
        var conn = _databaseService.Connection;
        var storagePathsToDelete = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var targetClips = await conn.Table<LocalPrismClip>().Where(c => c.IsDeleted).ToListAsync().ConfigureAwait(false);
        var targetFolders = await conn.Table<LocalPrismFolder>().Where(f => f.IsDeleted).ToListAsync().ConfigureAwait(false);
        var targetPins = await conn.Table<LocalPrismPinnedSite>().Where(p => p.IsDeleted).ToListAsync().ConfigureAwait(false);

        var selectedClips = purgeAll
            ? targetClips
            : targetClips.Where(c => clipIds != null && clipIds.Contains(c.Id)).ToList();
        var selectedFolders = purgeAll
            ? targetFolders
            : targetFolders.Where(f => folderIds != null && folderIds.Contains(f.Id)).ToList();
        var selectedPins = purgeAll
            ? targetPins
            : targetPins.Where(p => pinIds != null && pinIds.Contains(p.Id)).ToList();

        foreach (var c in selectedClips)
        {
            if (!string.IsNullOrWhiteSpace(c.StoragePath))
            {
                storagePathsToDelete.Add(c.StoragePath);
            }
        }

        int deletedClips = selectedClips.Count;
        int deletedFolders = selectedFolders.Count;
        int deletedPins = selectedPins.Count;

        if (!IsLocalOnlyMode && _supabaseClient.Auth.CurrentUser != null)
        {
            try
            {
                var rpcParams = new Dictionary<string, object>
                {
                    ["p_purge_all"] = purgeAll
                };
                if (!purgeAll)
                {
                    string[] validClipUuids;
                    string[] validFolderUuids;
                    string[] validPinUuids;
                    lock (_stateLock)
                    {
                        validClipUuids = selectedClips.Where(c => !_localOnlyClipIds.Contains(c.Id) && Guid.TryParse(c.Id, out _)).Select(c => c.Id).ToArray();
                        validFolderUuids = selectedFolders.Where(f => !_localOnlyFolderIds.Contains(f.Id) && Guid.TryParse(f.Id, out _)).Select(f => f.Id).ToArray();
                        validPinUuids = selectedPins.Where(p => !_localOnlyPinIds.Contains(p.Id) && Guid.TryParse(p.Id, out _)).Select(p => p.Id).ToArray();
                    }
                    if (validClipUuids.Length > 0) rpcParams["p_clip_ids"] = validClipUuids;
                    if (validFolderUuids.Length > 0) rpcParams["p_folder_ids"] = validFolderUuids;
                    if (validPinUuids.Length > 0) rpcParams["p_pin_ids"] = validPinUuids;
                }

                if (purgeAll || rpcParams.Count > 1)
                {
                    var rpcResp = await _supabaseClient.Rpc("purge_prism_trash", rpcParams).ConfigureAwait(false);
                    if (!string.IsNullOrWhiteSpace(rpcResp?.Content))
                    {
                        var json = JObject.Parse(rpcResp.Content);
                        deletedClips = Math.Max(deletedClips, json["deleted_clips"]?.Value<int>() ?? 0);
                        deletedFolders = Math.Max(deletedFolders, json["deleted_folders"]?.Value<int>() ?? 0);
                        deletedPins = Math.Max(deletedPins, json["deleted_pins"]?.Value<int>() ?? 0);
                        if (json["storage_paths"] is JArray arr)
                        {
                            foreach (var token in arr)
                            {
                                string? path = token?.ToString();
                                if (!string.IsNullOrWhiteSpace(path))
                                {
                                    storagePathsToDelete.Add(path);
                                }
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[PrismService] purge_prism_trash RPC warning: {ex.Message}");
            }
        }

        if (!IsLocalOnlyMode)
        {
            foreach (var path in storagePathsToDelete)
            {
                await DeleteStorageObjectAsync(path).ConfigureAwait(false);
            }
        }

        lock (_stateLock)
        {
            foreach (var c in selectedClips) _localOnlyClipIds.Remove(c.Id);
            foreach (var f in selectedFolders) _localOnlyFolderIds.Remove(f.Id);
            foreach (var p in selectedPins) _localOnlyPinIds.Remove(p.Id);
        }
        SavePrivacyPrefsToDisk();

        foreach (var c in selectedClips)
        {
            TryDeleteLocalClipFile(c.Id);
            await conn.DeleteAsync(c).ConfigureAwait(false);
        }
        foreach (var f in selectedFolders)
        {
            await conn.DeleteAsync(f).ConfigureAwait(false);
        }
        foreach (var p in selectedPins)
        {
            await conn.DeleteAsync(p).ConfigureAwait(false);
        }

        await ReloadLocalStateCoreAsync().ConfigureAwait(false);
        NotifyDataChanged();

        return new PrismTrashPurgeResult
        {
            DeletedClips = deletedClips,
            DeletedFolders = deletedFolders,
            DeletedPins = deletedPins,
            StoragePaths = storagePathsToDelete.ToList()
        };
    }
}
