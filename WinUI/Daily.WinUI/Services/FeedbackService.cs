using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Daily.Configuration;
using Daily_WinUI.Models;
using Windows.Security.Credentials.UI;

namespace Daily_WinUI.Services;

public sealed class FeedbackService
{
    public static FeedbackService Shared { get; } = new();

    private static readonly string LocalDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Daily.WinUI");
    private static readonly string PrefsPath = Path.Combine(LocalDir, "feedback_prefs_v1.json");

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private sealed class LocalPrefs
    {
        public bool ShowQuickFeedbackButton { get; set; } = true;
        public bool RequireAdminBiometrics { get; set; }
    }

    private readonly HttpClient _http;
    private LocalPrefs _prefs;
    private string? _lastAdminCheckUserId;
    private DateTimeOffset _lastMyFeedbackFetch = DateTimeOffset.MinValue;
    private DateTimeOffset _lastProposalsFetch = DateTimeOffset.MinValue;

    public bool IsAdmin { get; private set; }
    public bool IsAdminUnlockedInMemory { get; private set; }
    public bool ShowQuickFeedbackButton => _prefs.ShowQuickFeedbackButton;
    public bool RequireAdminBiometrics => _prefs.RequireAdminBiometrics;

    public List<MyFeedbackItem> MyFeedback { get; private set; } = new();
    public List<FeatureProposal> Proposals { get; private set; } = new();
    public AdminFeedbackInboxPage? LastAdminInbox { get; private set; }
    public AdminFeedbackDigest? LastDigest { get; private set; }

    public event Action? StateChanged;

    private FeedbackService()
    {
        _http = new HttpClient { Timeout = TimeSpan.FromSeconds(25) };
        _prefs = LoadPrefs();
        IsAdminUnlockedInMemory = !_prefs.RequireAdminBiometrics;
    }

    private static LocalPrefs LoadPrefs()
    {
        try
        {
            if (File.Exists(PrefsPath))
            {
                var raw = File.ReadAllText(PrefsPath);
                var parsed = JsonSerializer.Deserialize<LocalPrefs>(raw, JsonOpts);
                if (parsed != null) return parsed;
            }
        }
        catch { }
        return new LocalPrefs();
    }

    private void SavePrefs()
    {
        try
        {
            Directory.CreateDirectory(LocalDir);
            File.WriteAllText(PrefsPath, JsonSerializer.Serialize(_prefs, JsonOpts));
        }
        catch { }
    }

    public void SetShowQuickFeedbackButton(bool enabled)
    {
        _prefs.ShowQuickFeedbackButton = enabled;
        SavePrefs();
        StateChanged?.Invoke();
    }

    public async Task<bool> SetRequireBiometricsAsync(bool enabled)
    {
        try
        {
            var avail = await UserConsentVerifier.CheckAvailabilityAsync();
            if (avail == UserConsentVerifierAvailability.Available)
            {
                var reason = enabled
                    ? "Confirm Windows Hello to protect Feedback Admin Hub"
                    : "Confirm Windows Hello to disable Feedback Admin protection";
                var res = await UserConsentVerifier.RequestVerificationAsync(reason);
                if (res != UserConsentVerificationResult.Verified) return false;
            }
        }
        catch { }

        _prefs.RequireAdminBiometrics = enabled;
        IsAdminUnlockedInMemory = true;
        SavePrefs();
        return true;
    }

    public async Task<bool> UnlockAdminIfNeededAsync()
    {
        if (!_prefs.RequireAdminBiometrics)
        {
            IsAdminUnlockedInMemory = true;
            return true;
        }
        if (IsAdminUnlockedInMemory) return true;

        try
        {
            var avail = await UserConsentVerifier.CheckAvailabilityAsync();
            if (avail != UserConsentVerifierAvailability.Available)
            {
                IsAdminUnlockedInMemory = false;
                return false;
            }
            var res = await UserConsentVerifier.RequestVerificationAsync("Unlock DayOne Feedback Admin Hub");
            IsAdminUnlockedInMemory = res == UserConsentVerificationResult.Verified;
            return IsAdminUnlockedInMemory;
        }
        catch
        {
            IsAdminUnlockedInMemory = false;
            return false;
        }
    }

    public void LockAdmin()
    {
        if (_prefs.RequireAdminBiometrics)
        {
            IsAdminUnlockedInMemory = false;
        }
    }

    public void ResetOnSignOut()
    {
        IsAdmin = false;
        _lastAdminCheckUserId = null;
        MyFeedback.Clear();
        LastAdminInbox = null;
        LastDigest = null;
        _lastMyFeedbackFetch = DateTimeOffset.MinValue;
        LockAdmin();
        StateChanged?.Invoke();
    }

    private (string? AccessToken, string? UserId) GetSessionAuth()
    {
        var session = App.SupabaseClient?.Auth?.CurrentSession;
        return (session?.AccessToken, session?.User?.Id?.ToLowerInvariant());
    }

    public async Task RefreshAdminStatusAsync(bool force = false)
    {
        var (token, uid) = GetSessionAuth();
        if (string.IsNullOrWhiteSpace(token) || string.IsNullOrWhiteSpace(uid))
        {
            IsAdmin = false;
            _lastAdminCheckUserId = null;
            StateChanged?.Invoke();
            return;
        }

        if (!force && _lastAdminCheckUserId == uid) return;
        _lastAdminCheckUserId = uid;

        try
        {
            var json = await PostJsonAsync(
                $"{Secrets.SupabaseUrl.TrimEnd('/')}/rest/v1/rpc/check_is_feedback_admin",
                token,
                "{}");
            IsAdmin = JsonSerializer.Deserialize<bool>(json, JsonOpts);
        }
        catch
        {
            IsAdmin = false;
        }
        StateChanged?.Invoke();
    }

    public async Task<FeedbackIngestResponse> SubmitFeedbackAsync(FeedbackSubmissionDraft draft)
    {
        var (token, _) = GetSessionAuth();
        if (string.IsNullOrWhiteSpace(token))
        {
            throw new InvalidOperationException("Sign in to DayOne to send feedback.");
        }

        var trimmedBody = (draft.Body ?? "").Trim();
        if (string.IsNullOrEmpty(trimmedBody))
        {
            throw new InvalidOperationException("Please describe your feedback before sending.");
        }

        var diagnostics = FeedbackDiagnosticsBuffer.Shared.BuildPayload(
            draft.Module,
            draft.IncludeBasicContext,
            draft.IncludeDiagnostics);

        var attSpecs = draft.Attachments.Select(a =>
        {
            var d = new Dictionary<string, object?>
            {
                ["client_id"] = a.Id,
                ["kind"] = a.Kind,
                ["mime_type"] = a.MimeType,
                ["size_bytes"] = a.Bytes.Length,
                ["is_redacted"] = a.IsRedacted,
                ["has_thumbnail"] = a.ThumbnailBytes != null
            };
            if (a.Width.HasValue) d["width"] = a.Width.Value;
            if (a.Height.HasValue) d["height"] = a.Height.Value;
            if (a.DurationSec.HasValue) d["duration_sec"] = a.DurationSec.Value;
            return d;
        }).ToList();

        var bodyDict = new Dictionary<string, object?>
        {
            ["kind"] = draft.Kind,
            ["module"] = draft.Module,
            ["platform"] = "winui",
            ["app_version"] = draft.IncludeBasicContext ? FeedbackDiagnosticsBuffer.CurrentAppVersion() : "",
            ["os_version"] = draft.IncludeBasicContext ? FeedbackDiagnosticsBuffer.CurrentOsVersion() : "",
            ["device_class"] = "desktop",
            ["title"] = (draft.Title ?? "").Trim(),
            ["body"] = trimmedBody,
            ["input_method"] = draft.InputMethod,
            ["is_anonymous"] = draft.IsAnonymous,
            ["allow_followup"] = !draft.IsAnonymous && draft.AllowFollowup,
            ["allow_public_promotion"] = draft.AllowPublicPromotion,
            ["ai_consent"] = draft.AiConsent,
            ["attachments"] = attSpecs
        };
        if (diagnostics != null) bodyDict["diagnostics_json"] = diagnostics;

        var rawResp = await InvokeEdgeFunctionAsync("feedback-ingest", bodyDict);
        var ingest = JsonSerializer.Deserialize<FeedbackIngestResponse>(rawResp, JsonOpts)
                     ?? throw new InvalidOperationException("Invalid ingest response.");

        foreach (var upload in ingest.UploadUrls)
        {
            var att = draft.Attachments.FirstOrDefault(x => x.Id == upload.ClientId);
            if (att == null) continue;
            await UploadSignedAsync(upload.SignedUploadUrl, att.Bytes, att.MimeType);
            if (!string.IsNullOrWhiteSpace(upload.ThumbSignedUploadUrl) && att.ThumbnailBytes != null)
            {
                try { await UploadSignedAsync(upload.ThumbSignedUploadUrl, att.ThumbnailBytes, "image/jpeg"); } catch { }
            }
        }

        if (!draft.IsAnonymous)
        {
            _lastMyFeedbackFetch = DateTimeOffset.MinValue;
            _ = FetchMyFeedbackAsync(forceRefresh: true);
        }

        return ingest;
    }

    public async Task<List<MyFeedbackItem>> FetchMyFeedbackAsync(bool forceRefresh = false)
    {
        var (token, uid) = GetSessionAuth();
        if (string.IsNullOrWhiteSpace(token) || string.IsNullOrWhiteSpace(uid))
        {
            MyFeedback.Clear();
            return MyFeedback;
        }
        if (!forceRefresh && (DateTimeOffset.UtcNow - _lastMyFeedbackFetch).TotalMinutes < 5 && MyFeedback.Count > 0)
        {
            return MyFeedback;
        }

        var cols = "id,created_at,updated_at,kind,module,platform,title,body,input_method,status,severity,public_reply,public_reply_at,ai_summary,linked_proposal_id";
        var url = $"{Secrets.SupabaseUrl.TrimEnd('/')}/rest/v1/feedback_items?select={cols}&user_id=eq.{Uri.EscapeDataString(uid)}&order=created_at.desc&limit=50";
        var json = await GetJsonAsync(url, token);
        MyFeedback = JsonSerializer.Deserialize<List<MyFeedbackItem>>(json, JsonOpts) ?? new();
        _lastMyFeedbackFetch = DateTimeOffset.UtcNow;
        return MyFeedback;
    }

    public async Task DeleteFeedbackAsync(string feedbackId)
    {
        await InvokeEdgeFunctionAsync("feedback-gdpr-delete", new Dictionary<string, object?> { ["feedback_id"] = feedbackId });
        MyFeedback.RemoveAll(x => x.Id == feedbackId);
    }

    public async Task<List<FeatureProposal>> FetchProposalsAsync(bool forceRefresh = false)
    {
        var (token, uid) = GetSessionAuth();
        if (string.IsNullOrWhiteSpace(token) || string.IsNullOrWhiteSpace(uid))
        {
            Proposals.Clear();
            return Proposals;
        }
        if (!forceRefresh && (DateTimeOffset.UtcNow - _lastProposalsFetch).TotalMinutes < 10 && Proposals.Count > 0)
        {
            return Proposals;
        }

        var propUrl = $"{Secrets.SupabaseUrl.TrimEnd('/')}/rest/v1/feedback_proposals?select=id,title,description,module,status,vote_count,source_feedback_count,created_at&order=vote_count.desc,created_at.desc&limit=100";
        var votesUrl = $"{Secrets.SupabaseUrl.TrimEnd('/')}/rest/v1/feedback_proposal_votes?select=proposal_id&user_id=eq.{Uri.EscapeDataString(uid)}";

        var propTask = GetJsonAsync(propUrl, token);
        var votesTask = GetJsonAsync(votesUrl, token);
        await Task.WhenAll(propTask, votesTask);

        var props = JsonSerializer.Deserialize<List<FeatureProposal>>(propTask.Result, JsonOpts) ?? new();
        var votes = JsonSerializer.Deserialize<List<FeatureProposalVoteRow>>(votesTask.Result, JsonOpts) ?? new();
        var votedIds = votes.Select(v => v.ProposalId).ToHashSet();

        foreach (var p in props)
        {
            p.HasUserVoted = votedIds.Contains(p.Id);
        }

        Proposals = props;
        _lastProposalsFetch = DateTimeOffset.UtcNow;
        return Proposals;
    }

    public async Task<VoteToggleResponse?> ToggleVoteAsync(string proposalId)
    {
        var (token, _) = GetSessionAuth();
        if (string.IsNullOrWhiteSpace(token)) return null;

        var json = await PostJsonAsync(
            $"{Secrets.SupabaseUrl.TrimEnd('/')}/rest/v1/rpc/toggle_proposal_vote",
            token,
            JsonSerializer.Serialize(new { p_proposal_id = proposalId }));
        var res = JsonSerializer.Deserialize<VoteToggleResponse>(json, JsonOpts);
        if (res != null)
        {
            var target = Proposals.FirstOrDefault(p => p.Id == proposalId);
            if (target != null)
            {
                target.HasUserVoted = res.Voted;
                target.VoteCount = res.VoteCount;
            }
        }
        return res;
    }

    // MARK: - Admin Methods

    public async Task<AdminFeedbackInboxPage> FetchAdminInboxAsync(
        string status = "all",
        string kind = "all",
        string module = "all",
        string search = "")
    {
        var raw = await InvokeEdgeFunctionAsync("feedback-admin", new Dictionary<string, object?>
        {
            ["action"] = "list",
            ["status"] = status,
            ["kind"] = kind,
            ["module"] = module,
            ["search"] = search,
            ["limit"] = 30
        });
        LastAdminInbox = JsonSerializer.Deserialize<AdminFeedbackInboxPage>(raw, JsonOpts) ?? new();
        return LastAdminInbox;
    }

    public async Task<AdminFeedbackDetailResponse> FetchAdminDetailAsync(string feedbackId)
    {
        var raw = await InvokeEdgeFunctionAsync("feedback-admin", new Dictionary<string, object?>
        {
            ["action"] = "detail",
            ["feedback_id"] = feedbackId
        });
        return JsonSerializer.Deserialize<AdminFeedbackDetailResponse>(raw, JsonOpts) ?? new();
    }

    public async Task<List<AdminSignedMediaItem>> FetchSignedMediaUrlsAsync(string feedbackId)
    {
        var raw = await InvokeEdgeFunctionAsync("feedback-admin", new Dictionary<string, object?>
        {
            ["action"] = "signed_media_urls",
            ["feedback_id"] = feedbackId
        });
        return JsonSerializer.Deserialize<AdminSignedMediaResponse>(raw, JsonOpts)?.Media ?? new();
    }

    public async Task UpdateFeedbackAsync(string feedbackId, string status, string severity, string adminNotes, string? publicReply)
    {
        var payload = new Dictionary<string, object?>
        {
            ["action"] = "update",
            ["feedback_id"] = feedbackId,
            ["status"] = status,
            ["severity"] = severity,
            ["admin_notes"] = adminNotes
        };
        if (publicReply != null) payload["public_reply"] = publicReply;
        await InvokeEdgeFunctionAsync("feedback-admin", payload);
    }

    public async Task PromoteToProposalAsync(string feedbackId, string title, string description, string module, string status, bool forceCleanManual)
    {
        await InvokeEdgeFunctionAsync("feedback-admin", new Dictionary<string, object?>
        {
            ["action"] = "promote_to_proposal",
            ["feedback_id"] = feedbackId,
            ["title"] = title,
            ["description"] = description,
            ["module"] = module,
            ["status"] = status,
            ["force_clean_manual"] = forceCleanManual
        });
        _lastProposalsFetch = DateTimeOffset.MinValue;
    }

    public async Task UpdateProposalStatusAsync(string proposalId, string status)
    {
        await InvokeEdgeFunctionAsync("feedback-admin", new Dictionary<string, object?>
        {
            ["action"] = "manage_proposal",
            ["proposal_op"] = "update",
            ["proposal_id"] = proposalId,
            ["status"] = status
        });
        _lastProposalsFetch = DateTimeOffset.MinValue;
    }

    public async Task<AdminFeedbackDigest> GenerateAIDigestAsync()
    {
        var raw = await InvokeEdgeFunctionAsync("feedback-admin", new Dictionary<string, object?> { ["action"] = "ai_digest" });
        LastDigest = JsonSerializer.Deserialize<AdminFeedbackDigest>(raw, JsonOpts) ?? new();
        return LastDigest;
    }

    public async Task<string> SweepExpiredMediaAsync()
    {
        var raw = await InvokeEdgeFunctionAsync("feedback-admin", new Dictionary<string, object?> { ["action"] = "sweep_expired_media" });
        return raw;
    }

    // MARK: - Transport Helpers

    private async Task<string> InvokeEdgeFunctionAsync(string fnName, object payloadObj)
    {
        var (token, _) = GetSessionAuth();
        if (string.IsNullOrWhiteSpace(token))
        {
            throw new InvalidOperationException("Sign in to DayOne to use Feedback Hub.");
        }
        var url = $"{Secrets.SupabaseUrl.TrimEnd('/')}/functions/v1/{fnName}";
        return await PostJsonAsync(url, token, JsonSerializer.Serialize(payloadObj));
    }

    private async Task<string> GetJsonAsync(string url, string token)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        req.Headers.Add("apikey", Secrets.SupabaseKey);
        using var resp = await _http.SendAsync(req);
        var text = await resp.Content.ReadAsStringAsync();
        if (!resp.IsSuccessStatusCode) throw new InvalidOperationException($"HTTP {(int)resp.StatusCode}: {text}");
        return text;
    }

    private async Task<string> PostJsonAsync(string url, string token, string jsonBody)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, url);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        req.Headers.Add("apikey", Secrets.SupabaseKey);
        req.Content = new StringContent(jsonBody, Encoding.UTF8, "application/json");
        using var resp = await _http.SendAsync(req);
        var text = await resp.Content.ReadAsStringAsync();
        if (!resp.IsSuccessStatusCode)
        {
            try
            {
                using var doc = JsonDocument.Parse(text);
                if (doc.RootElement.TryGetProperty("error", out var errProp))
                    throw new InvalidOperationException(errProp.GetString() ?? text);
            }
            catch (JsonException) { }
            throw new InvalidOperationException($"HTTP {(int)resp.StatusCode}: {text}");
        }
        return text;
    }

    private async Task UploadSignedAsync(string signedUrl, byte[] bytes, string mimeType)
    {
        using var req = new HttpRequestMessage(HttpMethod.Put, signedUrl);
        req.Headers.Add("x-upsert", "true");
        req.Content = new ByteArrayContent(bytes);
        req.Content.Headers.ContentType = new MediaTypeHeaderValue(mimeType);
        using var resp = await _http.SendAsync(req);
        if (!resp.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"Attachment upload failed (HTTP {(int)resp.StatusCode}).");
        }
    }
}
