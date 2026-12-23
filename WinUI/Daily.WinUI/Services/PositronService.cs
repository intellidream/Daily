using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Daily.Configuration;
using Daily.Models;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Daily_WinUI.Services;

public sealed class PositronService : IPositronService
{
    private readonly HttpClient _http;
    private readonly string _cachePath;
    private readonly string _deviceKey;
    private readonly string _deviceName;
    private readonly object _lock = new();

    private List<PositronNodeRecord> _nodes = new();
    private List<PositronProjectInfo> _projects = new();
    private List<PositronProviderInfo> _providers = new();
    private List<PositronMissionRecord> _missions = new();
    private PositronQuotaSnapshot? _quotas;
    private PositronDiffResponse? _activeDiff;

    private string _selectedNodeKey = string.Empty;
    private string _selectedProjectSlug = string.Empty;
    private string _selectedProvider = "antigravity";
    private string _selectedModel = "gemini-3-pro";
    private string _selectedMode = "safe-worktree";
    private bool _useWorktree = true;
    private string? _selectedMissionId;
    private string? _stagedPrompt;

    private bool _loaded;
    private bool _isRefreshing;
    private bool _isDispatching;
    private bool _lanConnected;
    private string? _lastError;
    private string? _lastNotice;
    private DateTime _lastRefreshUtc = DateTime.MinValue;

    private CancellationTokenSource? _wsCts;
    private ClientWebSocket? _ws;

    public event EventHandler? StateChanged;
    public event EventHandler<string>? StreamLineReceived;

    public PositronService()
    {
        _http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        var appDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Daily.WinUI");
        Directory.CreateDirectory(appDir);
        _cachePath = Path.Combine(appDir, "positron_cache.json");

        var keyPath = Path.Combine(appDir, "positron_device_key.txt");
        if (File.Exists(keyPath))
        {
            _deviceKey = File.ReadAllText(keyPath).Trim();
        }
        else
        {
            _deviceKey = $"orbit-winui-{Guid.NewGuid():N}";
            File.WriteAllText(keyPath, _deviceKey);
        }
        _deviceName = string.IsNullOrWhiteSpace(Environment.MachineName) ? "Windows PC" : Environment.MachineName;

        var s = SettingsService.Load();
        if (!string.IsNullOrWhiteSpace(s.PositronDefaultModel)) _selectedModel = s.PositronDefaultModel;
        if (!string.IsNullOrWhiteSpace(s.PositronDefaultMode)) _selectedMode = s.PositronDefaultMode;
        if (!string.IsNullOrWhiteSpace(s.PositronDefaultNodeKey)) _selectedNodeKey = s.PositronDefaultNodeKey;

        HydrateFromCache();
    }

    public IReadOnlyList<PositronNodeRecord> Nodes { get { lock (_lock) return _nodes.ToList(); } }
    public IReadOnlyList<PositronProjectInfo> Projects { get { lock (_lock) return _projects.ToList(); } }
    public IReadOnlyList<PositronProviderInfo> Providers { get { lock (_lock) return _providers.ToList(); } }
    public IReadOnlyList<PositronMissionRecord> Missions { get { lock (_lock) return _missions.ToList(); } }
    public PositronQuotaSnapshot? Quotas { get { lock (_lock) return _quotas; } }
    public PositronDiffResponse? ActiveDiff { get { lock (_lock) return _activeDiff; } }

    public string SelectedNodeKey
    {
        get => _selectedNodeKey;
        set
        {
            if (_selectedNodeKey == value) return;
            _selectedNodeKey = value ?? string.Empty;
            var s = SettingsService.Load();
            s.PositronDefaultNodeKey = _selectedNodeKey;
            SettingsService.Save(s);
            if (!_lanConnected)
            {
                var node = Nodes.FirstOrDefault(n => n.DeviceKey == _selectedNodeKey);
                if (node != null)
                {
                    lock (_lock)
                    {
                        _projects = node.ProjectsJson ?? new();
                        _providers = node.ProvidersJson ?? new();
                        _quotas = node.QuotaSnapshotJson;
                        if (!_projects.Any(p => p.Slug == _selectedProjectSlug))
                            _selectedProjectSlug = _projects.FirstOrDefault()?.Slug ?? string.Empty;
                    }
                }
            }
            RaiseStateChanged();
        }
    }

    public string SelectedProjectSlug
    {
        get => _selectedProjectSlug;
        set { _selectedProjectSlug = value ?? string.Empty; RaiseStateChanged(); }
    }

    public string SelectedProvider
    {
        get => _selectedProvider;
        set
        {
            _selectedProvider = string.IsNullOrWhiteSpace(value) ? "antigravity" : value;
            var list = GetModelsForSelectedProvider();
            _selectedModel = list.FirstOrDefault() ?? string.Empty;
            RaiseStateChanged();
        }
    }

    public string? StagedPrompt => _stagedPrompt;

    public IReadOnlyList<string> GetModelsForSelectedProvider()
    {
        if (_selectedProvider == "auto") return new[] { "" };
        var found = Providers.FirstOrDefault(p => p.Id == _selectedProvider)?.Models;
        if (found != null && found.Count > 0) return found.Select(m => m.Id).ToList();
        return _selectedProvider switch
        {
            "ollama" => new[] { "gemma4:31b", "qwen3-coder-next:latest" },
            "claude" => new[] { "claude-sonnet-4-5", "claude-opus-4-1", "claude-haiku-4-5" },
            "codex" => new[] { "gpt-5-codex", "o4-mini" },
            "copilot" => new[] { "gpt-5", "claude-sonnet-4.5", "o4-mini" },
            _ => new[] { "gemini-4-neon-high", "gemini-4-carbon-high", "gemini-4-hydrogen-low", "gemini-3-pro" }
        };
    }

    public void StageDraft(string prompt)
    {
        _stagedPrompt = prompt;
        RaiseStateChanged();
    }

    public string? ConsumeStagedDraft()
    {
        var v = _stagedPrompt;
        _stagedPrompt = null;
        return v;
    }

    public async Task<PositronRouteRecommendation?> RecommendRouteAsync(string prompt)
    {
        var s = SettingsService.Load();
        if (!_lanConnected || string.IsNullOrWhiteSpace(s.PositronDaemonUrl) || string.IsNullOrWhiteSpace(s.PositronDaemonToken))
            return null;
        try
        {
            return await PostDaemonJsonAsync<PositronRouteRecommendation>(
                s.PositronDaemonUrl.TrimEnd('/'), "/v1/router/recommend", s.PositronDaemonToken.Trim(),
                new { prompt, mode = _selectedMode });
        }
        catch { return null; }
    }

    public async Task<bool> HandoffMissionAsync(string missionId, string targetProvider, string? targetModel = null)
    {
        var s = SettingsService.Load();
        if (!_lanConnected || string.IsNullOrWhiteSpace(s.PositronDaemonUrl) || string.IsNullOrWhiteSpace(s.PositronDaemonToken))
        {
            _lastError = "Handoff requires LAN daemon connection.";
            RaiseStateChanged();
            return false;
        }
        try
        {
            var created = await PostDaemonJsonAsync<PositronMissionRecord>(
                s.PositronDaemonUrl.TrimEnd('/'), $"/v1/missions/{missionId}/handoff", s.PositronDaemonToken.Trim(),
                new PositronHandoffRequest { TargetProvider = targetProvider, TargetModel = targetModel });
            if (created != null)
            {
                lock (_lock)
                {
                    _missions.RemoveAll(m => m.Id == created.Id);
                    _missions.Insert(0, created);
                    _selectedMissionId = created.Id;
                }
                StartStream(created.Id);
                _lastNotice = $"Handed off to {targetProvider}";
                PersistCache();
                RaiseStateChanged();
                return true;
            }
            return false;
        }
        catch (Exception ex)
        {
            _lastError = ex.Message;
            RaiseStateChanged();
            return false;
        }
    }

    public string SelectedModel
    {
        get => _selectedModel;
        set
        {
            _selectedModel = value ?? "gemini-3-pro";
            var s = SettingsService.Load();
            s.PositronDefaultModel = _selectedModel;
            SettingsService.Save(s);
            RaiseStateChanged();
        }
    }

    public string SelectedMode
    {
        get => _selectedMode;
        set
        {
            _selectedMode = value ?? "safe-worktree";
            var s = SettingsService.Load();
            s.PositronDefaultMode = _selectedMode;
            SettingsService.Save(s);
            RaiseStateChanged();
        }
    }

    public bool UseWorktree
    {
        get => _useWorktree;
        set
        {
            _useWorktree = value;
            RaiseStateChanged();
        }
    }

    public string? SelectedMissionId
    {
        get => _selectedMissionId;
        set
        {
            _selectedMissionId = value;
            _activeDiff = null;
            StopStream();
            var m = Missions.FirstOrDefault(x => x.Id == value);
            if (m != null && m.IsActive && _lanConnected)
            {
                StartStream(m.Id);
            }
            RaiseStateChanged();
        }
    }

    public bool IsRefreshing => _isRefreshing;
    public bool IsDispatching => _isDispatching;
    public bool LanConnected => _lanConnected;
    public string? LastError => _lastError;
    public string? LastNotice => _lastNotice;

    public string? LocalDaemonPath
    {
        get
        {
            var candidates = new[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OrbitPositron", "positron-daemon.exe"),
                Path.Combine(AppContext.BaseDirectory, "positron-daemon.exe"),
                Path.Combine(AppContext.BaseDirectory, "positron-daemon-win-arm64.exe")
            };
            return candidates.FirstOrDefault(File.Exists);
        }
    }

    public bool CanStartLocalDaemon => !string.IsNullOrEmpty(LocalDaemonPath);

    public void ClearBanner()
    {
        _lastError = null;
        _lastNotice = null;
        RaiseStateChanged();
    }

    public Task EnsureLoadedAsync()
    {
        if (!_loaded)
        {
            _loaded = true;
            HydrateFromCache();
        }
        return Task.CompletedTask;
    }

    public async Task RefreshAsync(bool force = false)
    {
        if (!force && (DateTime.UtcNow - _lastRefreshUtc).TotalSeconds < 15 && (_nodes.Count > 0 || _missions.Count > 0))
            return;
        if (_isRefreshing) return;

        _isRefreshing = true;
        _lastError = null;
        RaiseStateChanged();

        try
        {
            var s = SettingsService.Load();
            bool lanOk = await TryRefreshLanAsync(s);
            _lanConnected = lanOk;

            // Refresh Lean Supabase Control Plane
            var cloudNodes = await FetchCloudNodesAsync();
            var cloudMissions = (await FetchCloudMissionsAsync(25)).Select(r => r.ToMission()).ToList();

            lock (_lock)
            {
                if (cloudNodes.Count > 0)
                {
                    _nodes = cloudNodes;
                    var chosen = _nodes.FirstOrDefault(n => n.DeviceKey == _selectedNodeKey)
                                 ?? _nodes.FirstOrDefault(n => n.IsOnline)
                                 ?? _nodes.FirstOrDefault();
                    if (chosen != null)
                    {
                        _selectedNodeKey = chosen.DeviceKey;
                        if (!lanOk)
                        {
                            _projects = chosen.ProjectsJson ?? new();
                            _providers = chosen.ProvidersJson ?? new();
                            _quotas = chosen.QuotaSnapshotJson;
                        }
                    }
                }

                if (!lanOk)
                {
                    _missions = cloudMissions;
                }
                else if (cloudMissions.Count > 0)
                {
                    var existing = new HashSet<string>(_missions.Select(m => m.Id), StringComparer.OrdinalIgnoreCase);
                    _missions.AddRange(cloudMissions.Where(cm => !existing.Contains(cm.Id)));
                }

                if (!_projects.Any(p => p.Slug == _selectedProjectSlug))
                    _selectedProjectSlug = _projects.FirstOrDefault()?.Slug ?? string.Empty;

                if (string.IsNullOrEmpty(_selectedMissionId) && _missions.Count > 0)
                    _selectedMissionId = _missions[0].Id;
            }

            _lastRefreshUtc = DateTime.UtcNow;
            PersistCache();
        }
        catch (Exception ex)
        {
            if (!_lanConnected) _lastError = ex.Message;
        }
        finally
        {
            _isRefreshing = false;
            RaiseStateChanged();
        }
    }

    private async Task<bool> TryRefreshLanAsync(AppSettings s)
    {
        var url = s.PositronDaemonUrl?.Trim().TrimEnd('/');
        var token = s.PositronDaemonToken?.Trim();
        if (string.IsNullOrEmpty(url) || string.IsNullOrEmpty(token)) return false;

        try
        {
            var health = await GetDaemonJsonAsync<PositronHealthResponse>(url, "/v1/health", token);
            if (!string.IsNullOrWhiteSpace(health?.NodeKey) && string.IsNullOrWhiteSpace(_selectedNodeKey))
                _selectedNodeKey = health.NodeKey!;

            // Push Supabase JWT in-memory if available so local daemon can sync cloud plane
            var session = App.SupabaseClient?.Auth?.CurrentSession;
            var userId = session?.User?.Id;
            if (!string.IsNullOrEmpty(session?.AccessToken) && !string.IsNullOrEmpty(userId))
            {
                _ = PostDaemonJsonAsync(url, "/v1/cloud/session", token, new
                {
                    supabase_url = Secrets.SupabaseUrl,
                    supabase_anon_key = Secrets.SupabaseKey,
                    access_token = session.AccessToken,
                    user_id = userId
                });
            }

            var projWrap = await GetDaemonJsonAsync<ProjectsWrapper>(url, "/v1/projects", token);
            var provWrap = await GetDaemonJsonAsync<ProvidersWrapper>(url, "/v1/providers", token);
            var quota = await GetDaemonJsonAsync<PositronQuotaSnapshot>(url, "/v1/quotas", token);
            var misWrap = await GetDaemonJsonAsync<MissionsWrapper>(url, "/v1/missions?limit=50", token);

            lock (_lock)
            {
                _projects = projWrap?.Projects ?? new();
                _providers = provWrap?.Providers ?? new();
                _quotas = quota;
                _missions = misWrap?.Missions ?? new();
            }
            return true;
        }
        catch
        {
            return false;
        }
    }

    public async Task RefreshQuotasAsync(bool force = true)
    {
        var s = SettingsService.Load();
        if (_lanConnected && !string.IsNullOrWhiteSpace(s.PositronDaemonUrl) && !string.IsNullOrWhiteSpace(s.PositronDaemonToken))
        {
            try
            {
                var path = force ? "/v1/quotas?refresh=true" : "/v1/quotas";
                var snap = await GetDaemonJsonAsync<PositronQuotaSnapshot>(s.PositronDaemonUrl.TrimEnd('/'), path, s.PositronDaemonToken.Trim());
                lock (_lock) _quotas = snap;
                _lastNotice = "Quotas refreshed from daemon.";
                PersistCache();
                RaiseStateChanged();
                return;
            }
            catch (Exception ex)
            {
                _lastError = ex.Message;
                RaiseStateChanged();
                return;
            }
        }
        await RefreshAsync(force: true);
    }

    public async Task<bool> DispatchMissionAsync(string prompt)
    {
        var trimmed = (prompt ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(trimmed)) return false;
        var project = !string.IsNullOrEmpty(_selectedProjectSlug)
            ? _selectedProjectSlug
            : Projects.FirstOrDefault()?.Slug ?? string.Empty;
        if (string.IsNullOrEmpty(project))
        {
            _lastError = "Select a project first.";
            RaiseStateChanged();
            return false;
        }

        _isDispatching = true;
        _lastError = null;
        RaiseStateChanged();

        try
        {
            var s = SettingsService.Load();
            if (_lanConnected && !string.IsNullOrWhiteSpace(s.PositronDaemonUrl) && !string.IsNullOrWhiteSpace(s.PositronDaemonToken))
            {
                var body = new
                {
                    project_slug = project,
                    provider = _selectedProvider,
                    model = string.IsNullOrWhiteSpace(_selectedModel) ? null : _selectedModel,
                    mode = _selectedMode,
                    use_worktree = _useWorktree && _selectedMode != "plan",
                    prompt = trimmed,
                    source_device_key = _deviceKey,
                    source_device_name = _deviceName
                };
                var created = await PostDaemonJsonAsync<PositronMissionRecord>(
                    s.PositronDaemonUrl.TrimEnd('/'), "/v1/missions", s.PositronDaemonToken.Trim(), body);
                if (created != null)
                {
                    lock (_lock)
                    {
                        _missions.RemoveAll(m => m.Id == created.Id);
                        _missions.Insert(0, created);
                        _selectedMissionId = created.Id;
                    }
                    StartStream(created.Id);
                }
                _lastNotice = $"Dispatched over LAN → {project}";
            }
            else
            {
                var targetNode = !string.IsNullOrEmpty(_selectedNodeKey)
                    ? _selectedNodeKey
                    : Nodes.FirstOrDefault(n => n.IsOnline)?.DeviceKey ?? Nodes.FirstOrDefault()?.DeviceKey ?? string.Empty;
                if (string.IsNullOrEmpty(targetNode))
                    throw new InvalidOperationException("No Positron node online. Start daemon on HAWKEYE or locally.");

                var missionId = await InsertCloudMissionAsync(targetNode, project, trimmed);
                var optimistic = new PositronMissionRecord
                {
                    Id = missionId,
                    ProjectSlug = project,
                    Provider = _selectedProvider,
                    Model = _selectedModel,
                    Mode = _selectedMode,
                    PromptText = trimmed,
                    SourceDeviceKey = _deviceKey,
                    SourceDeviceName = _deviceName,
                    Status = "queued"
                };
                lock (_lock)
                {
                    _missions.Insert(0, optimistic);
                    _selectedMissionId = missionId;
                }
                _lastNotice = $"Queued via Orbit Cloud → {project}";
            }
            PersistCache();
            return true;
        }
        catch (Exception ex)
        {
            _lastError = ex.Message;
            return false;
        }
        finally
        {
            _isDispatching = false;
            RaiseStateChanged();
        }
    }

    public async Task<bool> SendFollowUpAsync(string missionId, string prompt)
    {
        var trimmed = (prompt ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(trimmed)) return false;
        var s = SettingsService.Load();
        if (!_lanConnected || string.IsNullOrWhiteSpace(s.PositronDaemonUrl) || string.IsNullOrWhiteSpace(s.PositronDaemonToken))
        {
            _lastError = "Follow-up requires LAN daemon connection.";
            RaiseStateChanged();
            return false;
        }
        _isDispatching = true;
        _lastError = null;
        RaiseStateChanged();
        try
        {
            var updated = await PostDaemonJsonAsync<PositronMissionRecord>(
                s.PositronDaemonUrl.TrimEnd('/'),
                $"/v1/missions/{missionId}/follow-up",
                s.PositronDaemonToken.Trim(),
                new { prompt = trimmed });
            if (updated != null)
            {
                lock (_lock)
                {
                    var idx = _missions.FindIndex(m => m.Id == updated.Id);
                    if (idx >= 0) _missions[idx] = updated;
                    else _missions.Insert(0, updated);
                    _selectedMissionId = updated.Id;
                }
                StartStream(updated.Id);
                _lastNotice = "Follow-up sent.";
                PersistCache();
            }
            return true;
        }
        catch (Exception ex)
        {
            _lastError = ex.Message;
            return false;
        }
        finally
        {
            _isDispatching = false;
            RaiseStateChanged();
        }
    }

    public Task SubmitApprovalAsync(PositronMissionRecord mission, bool approved)
        => SubmitApprovalAsync(mission, approved ? "allow" : "deny");

    public async Task SubmitApprovalAsync(PositronMissionRecord mission, string decision)
    {
        var reqId = mission.PendingApproval?.RequestId;
        if (string.IsNullOrEmpty(reqId)) return;
        var normalized = string.IsNullOrWhiteSpace(decision) ? "allow" : decision.Trim().ToLowerInvariant();
        var isAllow = normalized == "allow" || normalized == "allow_session";
        try
        {
            var s = SettingsService.Load();
            if (_lanConnected && !string.IsNullOrWhiteSpace(s.PositronDaemonUrl) && !string.IsNullOrWhiteSpace(s.PositronDaemonToken))
            {
                await PostDaemonJsonAsync(
                    s.PositronDaemonUrl.TrimEnd('/'),
                    $"/v1/missions/{mission.Id}/approve",
                    s.PositronDaemonToken.Trim(),
                    new PositronApprovalDecision { RequestId = reqId, Decision = normalized });
            }
            else
            {
                await PatchCloudApprovalAsync(mission.Id, reqId, normalized);
            }

            lock (_lock)
            {
                var target = _missions.FirstOrDefault(m => m.Id == mission.Id);
                if (target != null)
                {
                    target.PendingApproval = null;
                    target.Status = isAllow ? "running" : "cancelled";
                }
            }
            _lastNotice = normalized == "allow_session" ? "Allowed for session." : (isAllow ? "Approved." : "Denied.");
            PersistCache();
            RaiseStateChanged();
        }
        catch (Exception ex)
        {
            _lastError = ex.Message;
            RaiseStateChanged();
        }
    }

    public async Task CancelMissionAsync(PositronMissionRecord mission)
    {
        try
        {
            var s = SettingsService.Load();
            if (_lanConnected && !string.IsNullOrWhiteSpace(s.PositronDaemonUrl) && !string.IsNullOrWhiteSpace(s.PositronDaemonToken))
            {
                await PostDaemonJsonAsync(s.PositronDaemonUrl.TrimEnd('/'), $"/v1/missions/{mission.Id}/cancel", s.PositronDaemonToken.Trim(), new { });
            }
            else
            {
                await PatchCloudStatusAsync(mission.Id, "cancelled");
            }
            lock (_lock)
            {
                var target = _missions.FirstOrDefault(m => m.Id == mission.Id);
                if (target != null)
                {
                    target.Status = "cancelled";
                    target.PendingApproval = null;
                }
            }
            _lastNotice = "Mission cancelled.";
            PersistCache();
            RaiseStateChanged();
        }
        catch (Exception ex)
        {
            _lastError = ex.Message;
            RaiseStateChanged();
        }
    }

    public async Task LoadDiffAsync(string missionId)
    {
        var s = SettingsService.Load();
        if (!_lanConnected || string.IsNullOrWhiteSpace(s.PositronDaemonUrl) || string.IsNullOrWhiteSpace(s.PositronDaemonToken))
        {
            _lastNotice = "Connect over LAN daemon to inspect full git diff.";
            RaiseStateChanged();
            return;
        }
        try
        {
            _activeDiff = await GetDaemonJsonAsync<PositronDiffResponse>(
                s.PositronDaemonUrl.TrimEnd('/'), $"/v1/missions/{missionId}/diff", s.PositronDaemonToken.Trim());
            RaiseStateChanged();
        }
        catch (Exception ex)
        {
            _lastError = ex.Message;
            RaiseStateChanged();
        }
    }

    public async Task MergeWorktreeAsync(string missionId)
    {
        var s = SettingsService.Load();
        if (!_lanConnected || string.IsNullOrWhiteSpace(s.PositronDaemonUrl) || string.IsNullOrWhiteSpace(s.PositronDaemonToken)) return;
        try
        {
            await PostDaemonJsonAsync(s.PositronDaemonUrl.TrimEnd('/'), $"/v1/missions/{missionId}/worktree/merge", s.PositronDaemonToken.Trim(), new { });
            _activeDiff = null;
            _lastNotice = "Worktree merged cleanly.";
            RaiseStateChanged();
        }
        catch (Exception ex)
        {
            _lastError = ex.Message;
            RaiseStateChanged();
        }
    }

    public async Task DiscardWorktreeAsync(string missionId)
    {
        var s = SettingsService.Load();
        if (!_lanConnected || string.IsNullOrWhiteSpace(s.PositronDaemonUrl) || string.IsNullOrWhiteSpace(s.PositronDaemonToken)) return;
        try
        {
            await PostDaemonJsonAsync(s.PositronDaemonUrl.TrimEnd('/'), $"/v1/missions/{missionId}/worktree/discard", s.PositronDaemonToken.Trim(), new { });
            _activeDiff = null;
            _lastNotice = "Worktree discarded.";
            RaiseStateChanged();
        }
        catch (Exception ex)
        {
            _lastError = ex.Message;
            RaiseStateChanged();
        }
    }

    public async Task<bool> AddProjectAsync(string path, string? displayName = null)
    {
        var s = SettingsService.Load();
        if (string.IsNullOrWhiteSpace(s.PositronDaemonUrl) || string.IsNullOrWhiteSpace(s.PositronDaemonToken))
        {
            _lastError = "Configure local/LAN daemon first.";
            RaiseStateChanged();
            return false;
        }
        try
        {
            var added = await PostDaemonJsonAsync<PositronProjectInfo>(
                s.PositronDaemonUrl.TrimEnd('/'), "/v1/projects", s.PositronDaemonToken.Trim(),
                new { path = path.Trim(), display_name = string.IsNullOrWhiteSpace(displayName) ? null : displayName.Trim() });
            if (added != null)
            {
                lock (_lock)
                {
                    _projects.RemoveAll(p => p.Slug == added.Slug);
                    _projects.Add(added);
                    _selectedProjectSlug = added.Slug;
                }
                _lastNotice = $"Added project {added.Label}";
                PersistCache();
                RaiseStateChanged();
                return true;
            }
            return false;
        }
        catch (Exception ex)
        {
            _lastError = ex.Message;
            RaiseStateChanged();
            return false;
        }
    }

    public async Task<bool> CreateProjectAsync(string name)
    {
        var s = SettingsService.Load();
        if (string.IsNullOrWhiteSpace(s.PositronDaemonUrl) || string.IsNullOrWhiteSpace(s.PositronDaemonToken))
        {
            _lastError = "Configure local/LAN daemon first.";
            RaiseStateChanged();
            return false;
        }
        try
        {
            var created = await PostDaemonJsonAsync<PositronProjectInfo>(
                s.PositronDaemonUrl.TrimEnd('/'), "/v1/projects/create", s.PositronDaemonToken.Trim(),
                new { name = name.Trim() });
            if (created != null)
            {
                lock (_lock)
                {
                    _projects.RemoveAll(p => p.Slug == created.Slug);
                    _projects.Add(created);
                    _selectedProjectSlug = created.Slug;
                }
                _lastNotice = $"Created project {created.Label}";
                PersistCache();
                RaiseStateChanged();
                return true;
            }
            return false;
        }
        catch (Exception ex)
        {
            _lastError = ex.Message;
            RaiseStateChanged();
            return false;
        }
    }

    public async Task<bool> RemoveProjectAsync(string slug)
    {
        var s = SettingsService.Load();
        if (string.IsNullOrWhiteSpace(s.PositronDaemonUrl) || string.IsNullOrWhiteSpace(s.PositronDaemonToken)) return false;
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Delete, $"{s.PositronDaemonUrl.TrimEnd('/')}/v1/projects/{slug}");
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", s.PositronDaemonToken.Trim());
            using var resp = await _http.SendAsync(req);
            resp.EnsureSuccessStatusCode();
            lock (_lock)
            {
                _projects.RemoveAll(p => p.Slug == slug);
                if (_selectedProjectSlug == slug)
                    _selectedProjectSlug = _projects.FirstOrDefault()?.Slug ?? string.Empty;
            }
            PersistCache();
            RaiseStateChanged();
            return true;
        }
        catch (Exception ex)
        {
            _lastError = ex.Message;
            RaiseStateChanged();
            return false;
        }
    }

    public async Task<bool> TryStartLocalDaemonAsync()
    {
        var exe = LocalDaemonPath;
        if (string.IsNullOrEmpty(exe))
        {
            _lastError = "positron-daemon.exe not found in %LOCALAPPDATA%\\OrbitPositron.";
            RaiseStateChanged();
            return false;
        }
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = exe,
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = Path.GetDirectoryName(exe) ?? AppContext.BaseDirectory
            });
            _lastNotice = "Starting local Positron daemon…";
            RaiseStateChanged();
            await Task.Delay(1200);
            await RefreshAsync(force: true);
            return _lanConnected;
        }
        catch (Exception ex)
        {
            _lastError = ex.Message;
            RaiseStateChanged();
            return false;
        }
    }

    public void ApplyPairingUri(Uri uri)
    {
        var q = System.Web.HttpUtility.ParseQueryString(uri.Query);
        var urlParam = q["url"];
        var host = q["host"];
        var port = string.IsNullOrWhiteSpace(q["port"]) ? "19850" : q["port"];
        var token = q["token"];
        var resolved = !string.IsNullOrWhiteSpace(urlParam) ? urlParam
            : !string.IsNullOrWhiteSpace(host) ? $"http://{host}:{port}" : string.Empty;
        if (string.IsNullOrWhiteSpace(resolved) || string.IsNullOrWhiteSpace(token)) return;
        _ = TestAndSaveDaemonAsync(resolved, token);
    }

    public async Task TestAndSaveDaemonAsync(string url, string token)
    {
        var s = SettingsService.Load();
        s.PositronDaemonUrl = (url ?? string.Empty).Trim().TrimEnd('/');
        s.PositronDaemonToken = (token ?? string.Empty).Trim();
        SettingsService.Save(s);
        await RefreshAsync(force: true);
        if (_lanConnected)
            _lastNotice = $"Connected to {s.PositronDaemonUrl}";
        RaiseStateChanged();
    }

    public void StopStream()
    {
        try { _wsCts?.Cancel(); } catch { }
        try { _ws?.Dispose(); } catch { }
        _ws = null;
        _wsCts = null;
    }

    private void StartStream(string missionId)
    {
        StopStream();
        var s = SettingsService.Load();
        if (string.IsNullOrWhiteSpace(s.PositronDaemonUrl) || string.IsNullOrWhiteSpace(s.PositronDaemonToken)) return;

        var trimmed = s.PositronDaemonUrl.Trim().TrimEnd('/');
        var wsBase = trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
            ? "wss://" + trimmed.Substring(8)
            : trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                ? "ws://" + trimmed.Substring(7)
                : "ws://" + trimmed;
        var uri = new Uri($"{wsBase}/v1/missions/{missionId}/stream?token={Uri.EscapeDataString(s.PositronDaemonToken.Trim())}");

        var cts = new CancellationTokenSource();
        var ws = new ClientWebSocket();
        _wsCts = cts;
        _ws = ws;

        _ = Task.Run(async () =>
        {
            try
            {
                await ws.ConnectAsync(uri, cts.Token);
                var buffer = new byte[8192];
                var sb = new StringBuilder();
                while (ws.State == WebSocketState.Open && !cts.IsCancellationRequested)
                {
                    var res = await ws.ReceiveAsync(buffer, cts.Token);
                    if (res.MessageType == WebSocketMessageType.Close) break;
                    sb.Append(Encoding.UTF8.GetString(buffer, 0, res.Count));
                    if (res.EndOfMessage)
                    {
                        var line = FormatStreamEvent(sb.ToString());
                        sb.Clear();
                        if (!string.IsNullOrEmpty(line))
                            StreamLineReceived?.Invoke(this, line);
                    }
                }
            }
            catch { }
        }, cts.Token);
    }

    private static string? FormatStreamEvent(string raw)
    {
        try
        {
            var obj = JObject.Parse(raw);
            var type = obj["type"]?.ToString();
            var payload = obj["payload"] as JObject;
            return type switch
            {
                "assistant_delta" or "message_delta" => payload?["text"]?.ToString(),
                "tool_call" => $"⚙ {payload?["title"]?.ToString() ?? "Tool"}",
                "approval_requested" => "✋ Approval requested",
                "status_changed" => $"• Status: {payload?["status"]}",
                "error" => $"⚠ {payload?["message"]}",
                _ => null
            };
        }
        catch { return null; }
    }

    // ── Supabase PostgREST Helpers ───────────────────────────────────────────

    private HttpRequestMessage CreateSupabaseRequest(HttpMethod method, string relativeUrl, object? body = null)
    {
        var token = App.SupabaseClient?.Auth?.CurrentSession?.AccessToken ?? Secrets.SupabaseKey;
        var req = new HttpRequestMessage(method, $"{Secrets.SupabaseUrl}{relativeUrl}");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        req.Headers.Add("apikey", Secrets.SupabaseKey);
        if (body != null)
        {
            req.Content = new StringContent(JsonConvert.SerializeObject(body), Encoding.UTF8, "application/json");
        }
        return req;
    }

    private async Task<List<PositronNodeRecord>> FetchCloudNodesAsync()
    {
        if (App.SupabaseClient?.Auth?.CurrentSession == null) return new();
        using var req = CreateSupabaseRequest(HttpMethod.Get,
            "/rest/v1/positron_nodes?select=device_key,display_name,platform,daemon_version,status,lan_host,lan_port,projects_json,providers_json,quota_snapshot_json,quota_updated_at,last_seen_at&order=last_seen_at.desc");
        using var resp = await _http.SendAsync(req);
        if (!resp.IsSuccessStatusCode) return new();
        var text = await resp.Content.ReadAsStringAsync();
        return JsonConvert.DeserializeObject<List<PositronNodeRecord>>(text) ?? new();
    }

    private async Task<List<PositronCloudMissionRow>> FetchCloudMissionsAsync(int limit)
    {
        if (App.SupabaseClient?.Auth?.CurrentSession == null) return new();
        using var req = CreateSupabaseRequest(HttpMethod.Get,
            $"/rest/v1/positron_missions?select=id,target_node_key,source_device_key,source_device_name,project_slug,provider,model,effort,execution_mode,worktree_branch,title,prompt_text,status,pending_approval_json,summary_markdown,files_changed_json,usage_json,created_at,updated_at&order=updated_at.desc&limit={limit}");
        using var resp = await _http.SendAsync(req);
        if (!resp.IsSuccessStatusCode) return new();
        var text = await resp.Content.ReadAsStringAsync();
        return JsonConvert.DeserializeObject<List<PositronCloudMissionRow>>(text) ?? new();
    }

    private async Task<string> InsertCloudMissionAsync(string targetNodeKey, string projectSlug, string prompt)
    {
        var userId = App.SupabaseClient?.Auth?.CurrentSession?.User?.Id
                     ?? throw new InvalidOperationException("Sign in to Orbit Cloud to dispatch missions.");
        var missionId = Guid.NewGuid().ToString().ToLowerInvariant();
        var cleaned = prompt.Replace("\n", " ").Trim();
        var shortTitle = cleaned.Length > 64 ? cleaned.Substring(0, 64) + "…" : cleaned;

        var row = new
        {
            id = missionId,
            user_id = userId.ToLowerInvariant(),
            target_node_key = targetNodeKey,
            source_device_key = _deviceKey,
            source_device_name = _deviceName,
            project_slug = projectSlug,
            provider = _selectedProvider,
            model = _selectedModel,
            execution_mode = _selectedMode,
            title = shortTitle,
            prompt_text = prompt,
            status = "queued"
        };
        using var req = CreateSupabaseRequest(HttpMethod.Post, "/rest/v1/positron_missions", row);
        req.Headers.Add("Prefer", "return=minimal");
        using var resp = await _http.SendAsync(req);
        if (!resp.IsSuccessStatusCode)
        {
            var err = await resp.Content.ReadAsStringAsync();
            throw new InvalidOperationException($"Supabase insert failed ({(int)resp.StatusCode}): {err}");
        }

        // Best-effort wake push via existing Edge Function
        try
        {
            using var wakeReq = CreateSupabaseRequest(HttpMethod.Post, "/functions/v1/orbit-remote-dispatch", new
            {
                action = "positron_wake_node",
                source_device_key = _deviceKey,
                source_device_name = _deviceName,
                target_device_key = targetNodeKey,
                title = $"Positron · {projectSlug}",
                body = shortTitle,
                extra = new { mission_id = missionId, project_slug = projectSlug }
            });
            using var _ = await _http.SendAsync(wakeReq);
        }
        catch { }

        return missionId;
    }

    private async Task PatchCloudApprovalAsync(string missionId, string requestId, string decision)
    {
        using var req = CreateSupabaseRequest(HttpMethod.Patch, $"/rest/v1/positron_missions?id=eq.{missionId}", new
        {
            approval_decision_json = new { request_id = requestId, decision }
        });
        using var resp = await _http.SendAsync(req);
        resp.EnsureSuccessStatusCode();
    }

    private async Task PatchCloudStatusAsync(string missionId, string status)
    {
        using var req = CreateSupabaseRequest(HttpMethod.Patch, $"/rest/v1/positron_missions?id=eq.{missionId}", new { status });
        using var resp = await _http.SendAsync(req);
        resp.EnsureSuccessStatusCode();
    }

    // ── Daemon OAP/1 HTTP Helpers ────────────────────────────────────────────

    private async Task<T?> GetDaemonJsonAsync<T>(string baseUrl, string path, string token)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, $"{baseUrl}{path}");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var resp = await _http.SendAsync(req);
        resp.EnsureSuccessStatusCode();
        var text = await resp.Content.ReadAsStringAsync();
        return JsonConvert.DeserializeObject<T>(text);
    }

    private async Task<T?> PostDaemonJsonAsync<T>(string baseUrl, string path, string token, object body)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl}{path}");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        req.Content = new StringContent(JsonConvert.SerializeObject(body), Encoding.UTF8, "application/json");
        using var resp = await _http.SendAsync(req);
        var text = await resp.Content.ReadAsStringAsync();
        if (!resp.IsSuccessStatusCode)
            throw new InvalidOperationException($"Daemon HTTP {(int)resp.StatusCode}: {text}");
        return JsonConvert.DeserializeObject<T>(text);
    }

    private async Task PostDaemonJsonAsync(string baseUrl, string path, string token, object body)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl}{path}");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        req.Content = new StringContent(JsonConvert.SerializeObject(body), Encoding.UTF8, "application/json");
        using var resp = await _http.SendAsync(req);
        if (!resp.IsSuccessStatusCode)
        {
            var text = await resp.Content.ReadAsStringAsync();
            throw new InvalidOperationException($"Daemon HTTP {(int)resp.StatusCode}: {text}");
        }
    }

    private void HydrateFromCache()
    {
        try
        {
            if (!File.Exists(_cachePath)) return;
            var snap = JsonConvert.DeserializeObject<PositronCachedSnapshot>(File.ReadAllText(_cachePath));
            if (snap == null) return;
            lock (_lock)
            {
                _nodes = snap.Nodes ?? new();
                _projects = snap.Projects ?? new();
                _providers = snap.Providers ?? new();
                _quotas = snap.Quotas;
                _missions = snap.Missions ?? new();
                if (string.IsNullOrEmpty(_selectedNodeKey))
                    _selectedNodeKey = _nodes.FirstOrDefault(n => n.IsOnline)?.DeviceKey ?? _nodes.FirstOrDefault()?.DeviceKey ?? string.Empty;
                if (string.IsNullOrEmpty(_selectedProjectSlug))
                    _selectedProjectSlug = _projects.FirstOrDefault()?.Slug ?? string.Empty;
                if (string.IsNullOrEmpty(_selectedMissionId))
                    _selectedMissionId = _missions.FirstOrDefault()?.Id;
            }
        }
        catch { }
    }

    private void PersistCache()
    {
        try
        {
            PositronCachedSnapshot snap;
            lock (_lock)
            {
                snap = new PositronCachedSnapshot
                {
                    Nodes = _nodes,
                    Projects = _projects,
                    Providers = _providers,
                    Quotas = _quotas,
                    Missions = _missions.Take(25).ToList(),
                    UpdatedAtUtc = DateTime.UtcNow
                };
            }
            File.WriteAllText(_cachePath, JsonConvert.SerializeObject(snap));
        }
        catch { }
    }

    private void RaiseStateChanged() => StateChanged?.Invoke(this, EventArgs.Empty);

    private sealed class ProjectsWrapper { [JsonProperty("projects")] public List<PositronProjectInfo> Projects { get; set; } = new(); }
    private sealed class ProvidersWrapper { [JsonProperty("providers")] public List<PositronProviderInfo> Providers { get; set; } = new(); }
    private sealed class MissionsWrapper { [JsonProperty("missions")] public List<PositronMissionRecord> Missions { get; set; } = new(); }
}
