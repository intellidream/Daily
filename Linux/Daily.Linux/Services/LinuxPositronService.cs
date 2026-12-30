using System.Diagnostics;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.WebSockets;
using System.Text;
using Daily.Configuration;
using Daily.Models;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Daily.Linux.Services;

/// <summary>
/// Full OAP/1 client & local daemon manager for Orbit Positron on Linux.
/// Auto-discovers `~/.config/orbit-positron/config.yaml`, talks directly to LAN/localhost daemon
/// (0 bytes Supabase streaming egress), falls back to Supabase REST when daemon is offline,
/// and supports `systemd --user` service installation. NEVER prints or logs `auth_token`.
/// </summary>
public sealed class LinuxPositronService : IDisposable
{
    private readonly Supabase.Client _supabase;
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(15) };
    private readonly HttpClient _probeHttp = new() { Timeout = TimeSpan.FromSeconds(2) };
    private CancellationTokenSource? _wsCts;
    private ClientWebSocket? _ws;

    public bool LanConnected { get; private set; }
    public string ConnectionLabel => LanConnected ? "LAN :19850" : (!string.IsNullOrEmpty(_supabase.Auth.CurrentSession?.AccessToken) ? "Cloud" : "Offline");
    public IReadOnlyList<PositronNodeRecord> Nodes { get; private set; } = [];
    public IReadOnlyList<PositronProjectInfo> Projects { get; private set; } = [];
    public IReadOnlyList<PositronProviderInfo> Providers { get; private set; } = [];
    public IReadOnlyList<PositronMissionRecord> Missions { get; private set; } = [];
    public PositronQuotaSnapshot? Quotas { get; private set; }
    public PositronDiffResponse? ActiveDiff { get; private set; }
    public string? LastStatus { get; private set; }

    public event Action? StateChanged;
    public event Action<string>? StreamLineReceived;
    public event Action<string>? StreamDeltaReceived;
    public event Action<string>? DiffUpdatedReceived;

    public LinuxPositronService(Supabase.Client supabase)
    {
        _supabase = supabase;
    }

    public string? LocalDaemonPath
    {
        get
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var candidates = new[]
            {
                Path.Combine(AppContext.BaseDirectory, "positron-daemon"),
                Path.Combine(home, ".local", "bin", "positron-daemon"),
                "/opt/daily-linux/positron-daemon"
            };
            return candidates.FirstOrDefault(File.Exists);
        }
    }

    public string ConfigPath
    {
        get
        {
            var xdg = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
            var baseDir = !string.IsNullOrWhiteSpace(xdg) ? xdg : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config");
            return Path.Combine(baseDir, "orbit-positron", "config.yaml");
        }
    }

    public (string Url, string Token) ResolveEndpoint()
    {
        var s = LinuxSettingsService.Load();
        var url = string.IsNullOrWhiteSpace(s.PositronDaemonUrl) ? "http://127.0.0.1:19850" : s.PositronDaemonUrl.Trim().TrimEnd('/');
        var token = s.PositronDaemonToken?.Trim() ?? "";

        if (string.IsNullOrWhiteSpace(token) && File.Exists(ConfigPath))
        {
            try
            {
                foreach (var raw in File.ReadAllLines(ConfigPath))
                {
                    var line = raw.Trim();
                    if (line.StartsWith("listen_addr:", StringComparison.Ordinal))
                    {
                        var val = line["listen_addr:".Length..].Trim().Trim('"', '\'');
                        if (!string.IsNullOrWhiteSpace(val) && string.IsNullOrWhiteSpace(s.PositronDaemonUrl))
                            url = NormalizeDaemonUrl(val);
                    }
                    else if (line.StartsWith("auth_token:", StringComparison.Ordinal))
                    {
                        var val = line["auth_token:".Length..].Trim().Trim('"', '\'');
                        if (!string.IsNullOrWhiteSpace(val)) token = val;
                    }
                }
            }
            catch { }
        }
        return (NormalizeDaemonUrl(url), token);
    }

    private static string NormalizeDaemonUrl(string raw)
    {
        var s = (raw ?? "").Trim().TrimEnd('/');
        if (string.IsNullOrEmpty(s)) return "http://127.0.0.1:19850";
        if (s.StartsWith(':')) s = "127.0.0.1" + s;
        if (!s.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && !s.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            s = "http://" + s;
        s = s.Replace("://0.0.0.0", "://127.0.0.1", StringComparison.OrdinalIgnoreCase)
             .Replace("://[::]", "://127.0.0.1", StringComparison.OrdinalIgnoreCase);
        return s;
    }

    public async Task RefreshAsync(CancellationToken ct = default)
    {
        var (url, token) = ResolveEndpoint();

        // 1. Try local/LAN OAP/1 daemon first (zero Supabase egress)
        try
        {
            using var resp = await _probeHttp.GetAsync($"{url}/v1/health", ct).ConfigureAwait(false);
            if (resp.IsSuccessStatusCode)
            {
                LanConnected = true;
                Providers = await GetWrappedListAsync<PositronProviderInfo>(url, "/v1/providers", "providers", token, ct).ConfigureAwait(false);
                Projects = await GetWrappedListAsync<PositronProjectInfo>(url, "/v1/projects", "projects", token, ct).ConfigureAwait(false);
                Quotas = await GetDaemonJsonAsync<PositronQuotaSnapshot>(url, "/v1/quotas?refresh=false", token, ct).ConfigureAwait(false);
                Missions = await GetWrappedListAsync<PositronMissionRecord>(url, "/v1/missions", "missions", token, ct).ConfigureAwait(false);
                LastStatus = $"Connected to daemon ({url}) — {Projects.Count} project(s), {Missions.Count} mission(s).";
                StateChanged?.Invoke();
                return;
            }
        }
        catch { }

        LanConnected = false;

        // 2. Fallback to Supabase REST (`positron_nodes` + `positron_missions`)
        var accessToken = _supabase.Auth.CurrentSession?.AccessToken;
        if (!string.IsNullOrWhiteSpace(accessToken))
        {
            try
            {
                Nodes = await GetSupabaseRestAsync<List<PositronNodeRecord>>("/rest/v1/positron_nodes?select=*&order=last_seen_at.desc", accessToken, ct).ConfigureAwait(false) ?? [];
                var rows = await GetSupabaseRestAsync<List<PositronCloudMissionRow>>("/rest/v1/positron_missions?select=*&order=updated_at.desc&limit=50", accessToken, ct).ConfigureAwait(false) ?? [];
                Missions = rows.Select(r => r.ToMission()).ToList();

                var firstNode = Nodes.FirstOrDefault();
                if (firstNode != null)
                {
                    Projects = firstNode.ProjectsJson ?? [];
                    Providers = firstNode.ProvidersJson ?? [];
                    Quotas = firstNode.QuotaSnapshotJson;
                }
                LastStatus = $"Cloud snapshot ({Nodes.Count} node(s), {Missions.Count} mission(s)).";
            }
            catch (Exception ex)
            {
                LastStatus = $"Cloud sync error: {ex.Message}";
            }
        }
        else
        {
            LastStatus = "Positron daemon offline. Start local daemon or sign in for cloud view.";
        }

        StateChanged?.Invoke();
    }

    public async Task<PositronMissionRecord?> DispatchMissionAsync(
        string projectSlug,
        string provider,
        string model,
        string mode,
        string prompt,
        bool useWorktree = true)
    {
        var (url, token) = ResolveEndpoint();
        if (!LanConnected)
        {
            return await DispatchMissionViaCloudAsync(projectSlug, provider, model, mode, prompt).ConfigureAwait(false);
        }

        try
        {
            var created = await PostDaemonJsonAsync<PositronMissionRecord>(url, "/v1/missions", token, new
            {
                project_slug = projectSlug,
                provider,
                model,
                mode,
                use_worktree = useWorktree,
                prompt,
                source_device_name = Environment.MachineName
            }).ConfigureAwait(false);

            if (created != null)
            {
                var list = Missions.ToList();
                list.RemoveAll(m => m.Id == created.Id);
                list.Insert(0, created);
                Missions = list;
                LastStatus = $"Dispatched mission {created.Id[..Math.Min(8, created.Id.Length)]}.";
                StartStream(created.Id);
                StateChanged?.Invoke();
            }
            return created;
        }
        catch (Exception ex)
        {
            LastStatus = $"Dispatch failed: {ex.Message}";
            StateChanged?.Invoke();
            return null;
        }
    }

    public async Task<bool> SendFollowUpAsync(string missionId, string prompt)
    {
        var (url, token) = ResolveEndpoint();
        if (!LanConnected) return false;
        try
        {
            await PostDaemonJsonAsync<object>(url, $"/v1/missions/{missionId}/prompt", token, new { prompt }).ConfigureAwait(false);
            StartStream(missionId);
            LastStatus = "Follow-up prompt sent.";
            StateChanged?.Invoke();
            return true;
        }
        catch (Exception ex)
        {
            LastStatus = $"Follow-up error: {ex.Message}";
            StateChanged?.Invoke();
            return false;
        }
    }

    public async Task<PositronDiffResponse?> LoadDiffAsync(string missionId)
    {
        var (url, token) = ResolveEndpoint();
        if (!LanConnected) return null;
        try
        {
            ActiveDiff = await GetDaemonJsonAsync<PositronDiffResponse>(url, $"/v1/missions/{missionId}/diff", token, CancellationToken.None).ConfigureAwait(false);
            LastStatus = ActiveDiff != null ? $"Loaded diff ({ActiveDiff.FilesChanged.Count} file(s))." : "No diff available.";
            StateChanged?.Invoke();
            return ActiveDiff;
        }
        catch (Exception ex)
        {
            LastStatus = $"Diff error: {ex.Message}";
            StateChanged?.Invoke();
            return null;
        }
    }

    public async Task<bool> ApproveOrDenyAsync(string missionId, string requestId, string decision)
    {
        var (url, token) = ResolveEndpoint();
        if (!LanConnected)
        {
            var accessToken = _supabase.Auth.CurrentSession?.AccessToken;
            if (string.IsNullOrWhiteSpace(accessToken)) return false;
            try
            {
                await PatchSupabaseRestAsync($"/rest/v1/positron_missions?id=eq.{Uri.EscapeDataString(missionId)}", accessToken, new
                {
                    approval_decision_json = new { request_id = requestId, decision }
                }).ConfigureAwait(false);
                LastStatus = $"Approval sent via Cloud: {decision}";
                await RefreshAsync().ConfigureAwait(false);
                return true;
            }
            catch (Exception ex)
            {
                LastStatus = $"Cloud approval error: {ex.Message}";
                StateChanged?.Invoke();
                return false;
            }
        }
        try
        {
            await PostDaemonJsonAsync<object>(url, $"/v1/missions/{missionId}/approve", token, new PositronApprovalDecision
            {
                RequestId = requestId,
                Decision = decision
            }).ConfigureAwait(false);
            LastStatus = $"Sent approval decision: {decision}";
            await RefreshAsync().ConfigureAwait(false);
            return true;
        }
        catch (Exception ex)
        {
            LastStatus = $"Approval error: {ex.Message}";
            StateChanged?.Invoke();
            return false;
        }
    }

    public async Task<bool> CancelMissionAsync(string missionId)
    {
        var (url, token) = ResolveEndpoint();
        if (!LanConnected)
        {
            var accessToken = _supabase.Auth.CurrentSession?.AccessToken;
            if (string.IsNullOrWhiteSpace(accessToken)) return false;
            try
            {
                await PatchSupabaseRestAsync($"/rest/v1/positron_missions?id=eq.{Uri.EscapeDataString(missionId)}", accessToken, new
                {
                    status = "cancelled"
                }).ConfigureAwait(false);
                LastStatus = "Mission cancelled via Cloud.";
                await RefreshAsync().ConfigureAwait(false);
                return true;
            }
            catch (Exception ex)
            {
                LastStatus = $"Cloud cancel error: {ex.Message}";
                StateChanged?.Invoke();
                return false;
            }
        }
        try
        {
            await PostDaemonJsonAsync<object>(url, $"/v1/missions/{missionId}/cancel", token, new { }).ConfigureAwait(false);
            LastStatus = "Mission canceled.";
            await RefreshAsync().ConfigureAwait(false);
            return true;
        }
        catch (Exception ex)
        {
            LastStatus = $"Cancel error: {ex.Message}";
            StateChanged?.Invoke();
            return false;
        }
    }

    public async Task<bool> MergeWorktreeAsync(string missionId)
    {
        var (url, token) = ResolveEndpoint();
        if (!LanConnected) return false;
        try
        {
            await PostDaemonJsonAsync<object>(url, $"/v1/missions/{missionId}/worktree/merge", token, new { }).ConfigureAwait(false);
            LastStatus = "Worktree merged.";
            await RefreshAsync().ConfigureAwait(false);
            return true;
        }
        catch (Exception ex)
        {
            LastStatus = $"Merge error: {ex.Message}";
            StateChanged?.Invoke();
            return false;
        }
    }

    public async Task<bool> DiscardWorktreeAsync(string missionId)
    {
        var (url, token) = ResolveEndpoint();
        if (!LanConnected) return false;
        try
        {
            await PostDaemonJsonAsync<object>(url, $"/v1/missions/{missionId}/worktree/discard", token, new { }).ConfigureAwait(false);
            LastStatus = "Worktree discarded.";
            await RefreshAsync().ConfigureAwait(false);
            return true;
        }
        catch (Exception ex)
        {
            LastStatus = $"Discard error: {ex.Message}";
            StateChanged?.Invoke();
            return false;
        }
    }

    public void StartStream(string missionId)
    {
        StopStream();
        var (url, token) = ResolveEndpoint();
        if (!LanConnected || string.IsNullOrWhiteSpace(url)) return;

        var wsUrl = url.Replace("https://", "wss://", StringComparison.OrdinalIgnoreCase)
                       .Replace("http://", "ws://", StringComparison.OrdinalIgnoreCase)
                    + $"/v1/missions/{missionId}/stream?token={Uri.EscapeDataString(token)}";

        _wsCts = new CancellationTokenSource();
        var ct = _wsCts.Token;

        _ = Task.Run(async () =>
        {
            try
            {
                _ws = new ClientWebSocket();
                await _ws.ConnectAsync(new Uri(wsUrl), ct).ConfigureAwait(false);
                var buf = new byte[16384];
                while (_ws.State == WebSocketState.Open && !ct.IsCancellationRequested)
                {
                    using var ms = new MemoryStream();
                    WebSocketReceiveResult res;
                    do
                    {
                        res = await _ws.ReceiveAsync(buf, ct).ConfigureAwait(false);
                        if (res.MessageType == WebSocketMessageType.Close) return;
                        ms.Write(buf, 0, res.Count);
                    } while (!res.EndOfMessage);

                    var raw = Encoding.UTF8.GetString(ms.ToArray());
                    if (string.IsNullOrEmpty(raw)) continue;
                    HandleStreamMessage(missionId, raw);
                }
            }
            catch { }
        }, ct);
    }

    private void HandleStreamMessage(string missionId, string raw)
    {
        var trimmed = raw.Trim();
        if (!trimmed.StartsWith('{'))
        {
            StreamLineReceived?.Invoke(raw);
            return;
        }

        try
        {
            var evt = JObject.Parse(trimmed);
            var type = evt["type"]?.ToString()?.ToLowerInvariant() ?? "";
            var data = evt["data"];

            switch (type)
            {
                case "text_delta":
                {
                    var text = data?.Type == JTokenType.String
                        ? data.ToString()
                        : data?["text"]?.ToString() ?? data?["delta"]?.ToString() ?? "";
                    if (!string.IsNullOrEmpty(text))
                    {
                        if (StreamDeltaReceived != null) StreamDeltaReceived.Invoke(text);
                        else StreamLineReceived?.Invoke(text);
                    }
                    break;
                }
                case "thought_delta":
                {
                    var text = data?.Type == JTokenType.String
                        ? data.ToString()
                        : data?["text"]?.ToString() ?? data?["delta"]?.ToString() ?? "";
                    if (!string.IsNullOrWhiteSpace(text))
                        StreamLineReceived?.Invoke($"[thought] {text}");
                    break;
                }
                case "tool_start":
                {
                    var name = data?["name"]?.ToString() ?? data?["tool"]?.ToString() ?? "tool";
                    StreamLineReceived?.Invoke($"[tool] {name} (started)");
                    break;
                }
                case "tool_output":
                {
                    var chunk = data?.Type == JTokenType.String
                        ? data.ToString()
                        : data?["output"]?.ToString() ?? data?["chunk"]?.ToString() ?? "";
                    if (!string.IsNullOrWhiteSpace(chunk))
                        StreamLineReceived?.Invoke(chunk.TrimEnd());
                    break;
                }
                case "tool_end":
                {
                    var name = data?["name"]?.ToString() ?? data?["tool"]?.ToString() ?? "tool";
                    var status = data?["status"]?.ToString() ?? "done";
                    StreamLineReceived?.Invoke($"[tool] {name} ({status})");
                    break;
                }
                case "permission_request":
                {
                    var approval = data?.ToObject<PositronPendingApproval>();
                    if (approval != null)
                    {
                        var list = Missions.ToList();
                        var mission = list.FirstOrDefault(m => m.Id == missionId);
                        if (mission != null)
                        {
                            mission.Status = "awaiting_approval";
                            mission.PendingApproval = approval;
                            Missions = list;
                        }
                        StreamLineReceived?.Invoke($"[APPROVAL REQUIRED] {approval.Title} {approval.CommandPreview}".Trim());
                        StateChanged?.Invoke();
                    }
                    break;
                }
                case "diff_updated":
                    StreamLineReceived?.Invoke("[diff updated]");
                    DiffUpdatedReceived?.Invoke(missionId);
                    break;
                case "usage_update":
                    break;
                case "turn_complete":
                    StreamLineReceived?.Invoke("[turn complete]");
                    _ = RefreshAsync();
                    break;
                case "error":
                {
                    var err = data?.Type == JTokenType.String
                        ? data.ToString()
                        : data?["error"]?.ToString() ?? data?["message"]?.ToString() ?? "Unknown error";
                    StreamLineReceived?.Invoke($"[ERROR] {err}");
                    _ = RefreshAsync();
                    break;
                }
                default:
                    StreamLineReceived?.Invoke(raw);
                    break;
            }
        }
        catch
        {
            StreamLineReceived?.Invoke(raw);
        }
    }

    private async Task<PositronMissionRecord?> DispatchMissionViaCloudAsync(
        string projectSlug,
        string provider,
        string model,
        string mode,
        string prompt)
    {
        var accessToken = _supabase.Auth.CurrentSession?.AccessToken;
        var userId = _supabase.Auth.CurrentUser?.Id;
        var node = Nodes.FirstOrDefault(n => n.IsOnline) ?? Nodes.FirstOrDefault();
        if (string.IsNullOrWhiteSpace(accessToken) || string.IsNullOrWhiteSpace(userId) || node == null)
        {
            LastStatus = "Daemon offline and no online cloud node available.";
            StateChanged?.Invoke();
            return null;
        }

        try
        {
            var id = Guid.NewGuid().ToString("D").ToLowerInvariant();
            var body = new
            {
                id,
                user_id = userId,
                target_node_key = node.DeviceKey,
                source_device_key = $"linux-{Environment.MachineName.ToLowerInvariant()}",
                source_device_name = Environment.MachineName,
                project_slug = projectSlug,
                provider,
                model,
                execution_mode = mode,
                prompt_text = prompt,
                status = "queued"
            };
            using var req = new HttpRequestMessage(HttpMethod.Post, Secrets.SupabaseUrl.TrimEnd('/') + "/rest/v1/positron_missions")
            {
                Content = new StringContent(JsonConvert.SerializeObject(body), Encoding.UTF8, "application/json")
            };
            req.Headers.Add("apikey", Secrets.SupabaseKey);
            req.Headers.Add("Prefer", "return=representation");
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            using var resp = await _http.SendAsync(req).ConfigureAwait(false);
            resp.EnsureSuccessStatusCode();
            var json = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
            var rows = JsonConvert.DeserializeObject<List<PositronCloudMissionRow>>(json);
            var created = rows?.FirstOrDefault()?.ToMission();
            if (created != null)
            {
                var list = Missions.ToList();
                list.RemoveAll(m => m.Id == created.Id);
                list.Insert(0, created);
                Missions = list;
            }
            LastStatus = $"Dispatched via Cloud → {node.DisplayName}";
            StateChanged?.Invoke();
            return created;
        }
        catch (Exception ex)
        {
            LastStatus = $"Cloud dispatch failed: {ex.Message}";
            StateChanged?.Invoke();
            return null;
        }
    }

    private async Task<List<T>> GetWrappedListAsync<T>(string baseUrl, string path, string wrapperKey, string token, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, baseUrl + path);
        if (!string.IsNullOrWhiteSpace(token))
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var resp = await _http.SendAsync(req, ct).ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode) return [];
        var json = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(json)) return [];
        var parsed = JToken.Parse(json);
        if (parsed is JObject obj && obj[wrapperKey] is JArray wrapped)
            return wrapped.ToObject<List<T>>() ?? [];
        if (parsed is JArray arr)
            return arr.ToObject<List<T>>() ?? [];
        return [];
    }

    private async Task PatchSupabaseRestAsync(string path, string accessToken, object payload)
    {
        using var req = new HttpRequestMessage(HttpMethod.Patch, Secrets.SupabaseUrl.TrimEnd('/') + path)
        {
            Content = new StringContent(JsonConvert.SerializeObject(payload), Encoding.UTF8, "application/json")
        };
        req.Headers.Add("apikey", Secrets.SupabaseKey);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var resp = await _http.SendAsync(req).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();
    }

    public void StopStream()
    {
        try { _wsCts?.Cancel(); _wsCts?.Dispose(); } catch { }
        _wsCts = null;
        try { _ws?.Dispose(); } catch { }
        _ws = null;
    }

    public async Task<(bool Ok, string Message)> InitConfigAndStartLocalDaemonAsync()
    {
        var bin = LocalDaemonPath;
        if (string.IsNullOrEmpty(bin))
            return (false, "Bundled positron-daemon binary not found.");

        try
        {
            if (!File.Exists(ConfigPath))
            {
                using var initProc = Process.Start(new ProcessStartInfo(bin, "--init-config")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                });
                if (initProc != null) await initProc.WaitForExitAsync().ConfigureAwait(false);
            }

            Process.Start(new ProcessStartInfo(bin)
            {
                UseShellExecute = false,
                CreateNoWindow = true
            });

            await Task.Delay(900).ConfigureAwait(false);
            await RefreshAsync().ConfigureAwait(false);
            return (LanConnected, LanConnected ? $"Started local daemon ({bin})." : "Daemon launched; check ~/.config/orbit-positron/config.yaml.");
        }
        catch (Exception ex)
        {
            return (false, $"Launch failed: {ex.Message}");
        }
    }

    public async Task<(bool Ok, string Message)> InstallSystemdUserServiceAsync()
    {
        if (!OperatingSystem.IsLinux()) return (false, "systemd --user only applies on Linux.");
        var bin = LocalDaemonPath;
        if (string.IsNullOrEmpty(bin)) return (false, "positron-daemon binary not found.");

        try
        {
            var xdg = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
            var baseDir = !string.IsNullOrWhiteSpace(xdg) ? xdg : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config");
            var unitDir = Path.Combine(baseDir, "systemd", "user");
            Directory.CreateDirectory(unitDir);
            var unitPath = Path.Combine(unitDir, "positron-daemon.service");

            var unit = $"""
                [Unit]
                Description=Orbit Positron Engineering Daemon (OAP/1)
                After=network.target

                [Service]
                Type=simple
                ExecStart={bin}
                Restart=on-failure
                RestartSec=3

                [Install]
                WantedBy=default.target
                """;
            await File.WriteAllTextAsync(unitPath, unit + "\n", new UTF8Encoding(false)).ConfigureAwait(false);

            await RunShortAsync("systemctl", ["--user", "daemon-reload"]).ConfigureAwait(false);
            var enableOk = await RunShortAsync("systemctl", ["--user", "enable", "--now", "positron-daemon.service"]).ConfigureAwait(false);

            await Task.Delay(700).ConfigureAwait(false);
            await RefreshAsync().ConfigureAwait(false);
            return (enableOk, enableOk ? $"Installed & enabled {unitPath}" : $"Wrote {unitPath} (systemctl enable returned non-zero).");
        }
        catch (Exception ex)
        {
            return (false, $"systemd install failed: {ex.Message}");
        }
    }

    private async Task<T?> GetDaemonJsonAsync<T>(string baseUrl, string path, string token, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, baseUrl + path);
        if (!string.IsNullOrWhiteSpace(token))
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var resp = await _http.SendAsync(req, ct).ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode) return default;
        var json = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        return JsonConvert.DeserializeObject<T>(json);
    }

    private async Task<T?> PostDaemonJsonAsync<T>(string baseUrl, string path, string token, object payload)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, baseUrl + path)
        {
            Content = new StringContent(JsonConvert.SerializeObject(payload), Encoding.UTF8, "application/json")
        };
        if (!string.IsNullOrWhiteSpace(token))
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var resp = await _http.SendAsync(req).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();
        var json = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
        return string.IsNullOrWhiteSpace(json) ? default : JsonConvert.DeserializeObject<T>(json);
    }

    private async Task<T?> GetSupabaseRestAsync<T>(string path, string accessToken, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, Secrets.SupabaseUrl.TrimEnd('/') + path);
        req.Headers.Add("apikey", Secrets.SupabaseKey);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var resp = await _http.SendAsync(req, ct).ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode) return default;
        var json = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        return JsonConvert.DeserializeObject<T>(json);
    }

    private static async Task<bool> RunShortAsync(string file, string[] args)
    {
        try
        {
            var psi = new ProcessStartInfo(file)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            foreach (var a in args) psi.ArgumentList.Add(a);
            using var p = Process.Start(psi);
            if (p == null) return false;
            await p.WaitForExitAsync().ConfigureAwait(false);
            return p.ExitCode == 0;
        }
        catch { return false; }
    }

    public void Dispose()
    {
        StopStream();
        _http.Dispose();
        _probeHttp.Dispose();
    }
}
