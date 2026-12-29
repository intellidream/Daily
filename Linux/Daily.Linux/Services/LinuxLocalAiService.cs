using System.Net.Http.Json;
using System.Text.Json;

namespace Daily.Linux.Services;

public sealed record OllamaStatus(bool IsOnline, List<string> Models, string? ActiveModel, string Summary);

/// <summary>
/// Phase 5 Local AI &amp; Cloud Enhancement Engine:
/// - Probes local Ollama daemon (default 127.0.0.1:11434) with 2.5s timeout.
/// - Streams model pulls (/api/pull) with live progress callback.
/// - Optional Gemini 2.5 Flash enrichment under strict 4.0s timeout.
/// </summary>
public sealed class LinuxLocalAiService
{
    private readonly HttpClient _probeClient = new() { Timeout = TimeSpan.FromMilliseconds(2500) };
    private readonly HttpClient _genClient = new() { Timeout = TimeSpan.FromSeconds(14) };
    private readonly HttpClient _geminiClient = new() { Timeout = TimeSpan.FromSeconds(4.2) };
    private readonly HttpClient _pullClient = new() { Timeout = TimeSpan.FromMinutes(20) };

    public OllamaStatus? LastStatus { get; private set; }

    private static string ResolveBaseUrl()
    {
        var raw = LinuxSettingsService.Load().OllamaBaseUrl?.Trim();
        if (string.IsNullOrWhiteSpace(raw)) return "http://127.0.0.1:11434";
        return raw.TrimEnd('/');
    }

    public async Task<OllamaStatus> ProbeOllamaAsync(CancellationToken ct = default)
    {
        var baseUrl = ResolveBaseUrl();
        try
        {
            using var resp = await _probeClient.GetAsync($"{baseUrl}/api/tags", ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
            {
                var err = new OllamaStatus(false, [], null, $"HTTP {(int)resp.StatusCode} from {baseUrl}");
                LastStatus = err;
                return err;
            }

            using var doc = await JsonDocument.ParseAsync(await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false), cancellationToken: ct).ConfigureAwait(false);
            var models = new List<string>();
            if (doc.RootElement.TryGetProperty("models", out var arr) && arr.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in arr.EnumerateArray())
                {
                    var name = item.TryGetProperty("name", out var n) ? n.GetString() : null;
                    if (!string.IsNullOrWhiteSpace(name)) models.Add(name!);
                }
            }

            var pref = LinuxSettingsService.Load().OllamaPreferredModel?.Trim();
            var active = (!string.IsNullOrWhiteSpace(pref) && models.Contains(pref, StringComparer.OrdinalIgnoreCase))
                ? pref
                : models.FirstOrDefault();

            var ok = new OllamaStatus(
                true,
                models,
                active,
                models.Count == 0
                    ? $"Ollama online at {baseUrl} (no models pulled yet)"
                    : $"Ollama online · {models.Count} model{(models.Count == 1 ? "" : "s")} · Active: {active}");
            LastStatus = ok;
            return ok;
        }
        catch
        {
            var offline = new OllamaStatus(false, [], null, $"Ollama offline at {baseUrl} (using On-Device Synthesizer)");
            LastStatus = offline;
            return offline;
        }
    }

    public async Task<(bool Ok, string Message)> PullModelAsync(string modelName, Action<string>? onProgress = null, CancellationToken ct = default)
    {
        var clean = (modelName ?? "").Trim();
        if (string.IsNullOrWhiteSpace(clean)) return (false, "Specify a model name (e.g. llama3.2:3b).");

        var baseUrl = ResolveBaseUrl();
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl}/api/pull")
            {
                Content = JsonContent.Create(new { name = clean, stream = true })
            };
            using var resp = await _pullClient.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
                return (false, $"Pull failed: HTTP {(int)resp.StatusCode}");

            await using var stream = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            using var reader = new StreamReader(stream);
            string? line;
            while ((line = await reader.ReadLineAsync(ct).ConfigureAwait(false)) != null)
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                try
                {
                    using var doc = JsonDocument.Parse(line);
                    var status = doc.RootElement.TryGetProperty("status", out var s) ? s.GetString() ?? "" : "";
                    if (doc.RootElement.TryGetProperty("completed", out var comp) &&
                        doc.RootElement.TryGetProperty("total", out var tot) &&
                        tot.GetInt64() > 0)
                    {
                        var pct = (int)Math.Round(100.0 * comp.GetInt64() / tot.GetInt64());
                        onProgress?.Invoke($"{clean}: {status} ({pct}%)");
                    }
                    else if (!string.IsNullOrWhiteSpace(status))
                    {
                        onProgress?.Invoke($"{clean}: {status}");
                    }
                }
                catch { }
            }

            LinuxSettingsService.Update(s => s.OllamaPreferredModel = clean);
            await ProbeOllamaAsync(ct).ConfigureAwait(false);
            return (true, $"Model '{clean}' ready on local Ollama.");
        }
        catch (OperationCanceledException) { return (false, "Pull cancelled."); }
        catch (Exception ex) { return (false, $"Pull error: {ex.Message}"); }
    }

    public async Task<(string Text, string EngineBadge)?> GenerateBriefingEnrichmentAsync(
        string systemPrompt,
        string userPrompt,
        CancellationToken ct = default)
    {
        var settings = LinuxSettingsService.Load();

        // 1. Local Ollama (zero cloud egress, private)
        var status = await ProbeOllamaAsync(ct).ConfigureAwait(false);
        if (status.IsOnline && !string.IsNullOrWhiteSpace(status.ActiveModel))
        {
            try
            {
                var baseUrl = ResolveBaseUrl();
                using var resp = await _genClient.PostAsJsonAsync($"{baseUrl}/api/generate", new
                {
                    model = status.ActiveModel,
                    system = systemPrompt,
                    prompt = userPrompt,
                    stream = false
                }, ct).ConfigureAwait(false);

                if (resp.IsSuccessStatusCode)
                {
                    using var doc = await JsonDocument.ParseAsync(await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false), cancellationToken: ct).ConfigureAwait(false);
                    var text = doc.RootElement.TryGetProperty("response", out var r) ? r.GetString()?.Trim() : null;
                    if (!string.IsNullOrWhiteSpace(text))
                        return (text!, $"Ollama · {status.ActiveModel}");
                }
            }
            catch { }
        }

        // 2. Optional Gemini 2.5 Flash enrichment (strict 4s timeout)
        var key = settings.GeminiApiKey?.Trim();
        if (!string.IsNullOrWhiteSpace(key))
        {
            try
            {
                var url = $"https://generativelanguage.googleapis.com/v1beta/models/gemini-2.5-flash:generateContent?key={Uri.EscapeDataString(key)}";
                var payload = new
                {
                    system_instruction = new { parts = new[] { new { text = systemPrompt } } },
                    contents = new[] { new { parts = new[] { new { text = userPrompt } } } }
                };
                using var resp = await _geminiClient.PostAsJsonAsync(url, payload, ct).ConfigureAwait(false);
                if (resp.IsSuccessStatusCode)
                {
                    using var doc = await JsonDocument.ParseAsync(await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false), cancellationToken: ct).ConfigureAwait(false);
                    if (doc.RootElement.TryGetProperty("candidates", out var cands) && cands.GetArrayLength() > 0)
                    {
                        var text = cands[0].GetProperty("content").GetProperty("parts")[0].GetProperty("text").GetString()?.Trim();
                        if (!string.IsNullOrWhiteSpace(text))
                            return (text!, "Gemini 2.5 Flash");
                    }
                }
            }
            catch { }
        }

        return null;
    }
}
