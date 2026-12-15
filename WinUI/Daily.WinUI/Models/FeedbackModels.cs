using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Windows.Foundation;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace Daily_WinUI.Models;

public sealed class FeedbackKindOption
{
    public string WireValue { get; init; } = "bug";
    public string DisplayName { get; init; } = "Bug";
}

public sealed class FeedbackModuleOption
{
    public string WireValue { get; init; } = "dashboard";
    public string DisplayName { get; init; } = "Dashboard";
}

public static class FeedbackCatalog
{
    public static readonly IReadOnlyList<FeedbackKindOption> Kinds = new[]
    {
        new FeedbackKindOption { WireValue = "bug", DisplayName = "Bug" },
        new FeedbackKindOption { WireValue = "idea", DisplayName = "Idea" },
        new FeedbackKindOption { WireValue = "ux", DisplayName = "UX / Polish" },
        new FeedbackKindOption { WireValue = "performance", DisplayName = "Performance" },
        new FeedbackKindOption { WireValue = "question", DisplayName = "Question" },
        new FeedbackKindOption { WireValue = "other", DisplayName = "Other" }
    };

    public static readonly IReadOnlyList<FeedbackModuleOption> Modules = new[]
    {
        new FeedbackModuleOption { WireValue = "dashboard", DisplayName = "Dashboard" },
        new FeedbackModuleOption { WireValue = "health", DisplayName = "Health & Sleep" },
        new FeedbackModuleOption { WireValue = "habits", DisplayName = "Habits" },
        new FeedbackModuleOption { WireValue = "finances", DisplayName = "Finances" },
        new FeedbackModuleOption { WireValue = "tagdos", DisplayName = "TagDoS" },
        new FeedbackModuleOption { WireValue = "prism", DisplayName = "Prism" },
        new FeedbackModuleOption { WireValue = "cosmos", DisplayName = "Cosmos" },
        new FeedbackModuleOption { WireValue = "news", DisplayName = "News" },
        new FeedbackModuleOption { WireValue = "weather", DisplayName = "Weather" },
        new FeedbackModuleOption { WireValue = "constellation", DisplayName = "Constellation" },
        new FeedbackModuleOption { WireValue = "settings", DisplayName = "Settings" },
        new FeedbackModuleOption { WireValue = "watch", DisplayName = "Watch" },
        new FeedbackModuleOption { WireValue = "other", DisplayName = "General" }
    };

    public static readonly IReadOnlyList<string> FeedbackStatuses = new[]
    {
        "new", "triaged", "planned", "in_progress", "resolved", "wont_fix", "duplicate"
    };

    public static readonly IReadOnlyList<string> FeedbackSeverities = new[]
    {
        "low", "medium", "high", "critical"
    };

    public static readonly IReadOnlyList<string> ProposalStatuses = new[]
    {
        "under_review", "planned", "in_progress", "shipped", "declined"
    };
}

public sealed class FeedbackAttachmentDraft
{
    public string Id { get; init; } = Guid.NewGuid().ToString();
    public string Kind { get; init; } = "screenshot"; // screenshot | image | audio
    public byte[] Bytes { get; set; } = Array.Empty<byte>();
    public byte[]? ThumbnailBytes { get; set; }
    public string MimeType { get; set; } = "image/jpeg";
    public int? Width { get; set; }
    public int? Height { get; set; }
    public double? DurationSec { get; set; }
    public bool IsRedacted { get; set; }
}

public sealed class FeedbackSubmissionDraft
{
    public string Kind { get; set; } = "bug";
    public string Module { get; set; } = "dashboard";
    public string Title { get; set; } = "";
    public string Body { get; set; } = "";
    public string InputMethod { get; set; } = "text";
    public bool IsAnonymous { get; set; }
    public bool AllowFollowup { get; set; } = true;
    public bool AllowPublicPromotion { get; set; }
    public bool AiConsent { get; set; } = true;
    public bool IncludeBasicContext { get; set; } = true;
    public bool IncludeDiagnostics { get; set; }
    public List<FeedbackAttachmentDraft> Attachments { get; set; } = new();
}

public sealed class FeedbackSignedUpload
{
    [JsonPropertyName("attachment_id")] public string AttachmentId { get; set; } = "";
    [JsonPropertyName("client_id")] public string ClientId { get; set; } = "";
    [JsonPropertyName("kind")] public string Kind { get; set; } = "";
    [JsonPropertyName("storage_path")] public string StoragePath { get; set; } = "";
    [JsonPropertyName("signed_upload_url")] public string SignedUploadUrl { get; set; } = "";
    [JsonPropertyName("thumb_signed_upload_url")] public string? ThumbSignedUploadUrl { get; set; }
}

public sealed class FeedbackIngestResponse
{
    [JsonPropertyName("ok")] public bool Ok { get; set; }
    [JsonPropertyName("feedback_id")] public string FeedbackId { get; set; } = "";
    [JsonPropertyName("status")] public string Status { get; set; } = "new";
    [JsonPropertyName("title")] public string Title { get; set; } = "";
    [JsonPropertyName("ai_engine")] public string AiEngine { get; set; } = "deterministic";
    [JsonPropertyName("gemini_configured")] public bool GeminiConfigured { get; set; }
    [JsonPropertyName("ai_summary")] public string? AiSummary { get; set; }
    [JsonPropertyName("ai_tags")] public List<string> AiTags { get; set; } = new();
    [JsonPropertyName("upload_urls")] public List<FeedbackSignedUpload> UploadUrls { get; set; } = new();
}

public sealed class MyFeedbackItem
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("created_at")] public string CreatedAt { get; set; } = "";
    [JsonPropertyName("updated_at")] public string UpdatedAt { get; set; } = "";
    [JsonPropertyName("kind")] public string Kind { get; set; } = "bug";
    [JsonPropertyName("module")] public string Module { get; set; } = "other";
    [JsonPropertyName("platform")] public string Platform { get; set; } = "winui";
    [JsonPropertyName("title")] public string Title { get; set; } = "";
    [JsonPropertyName("body")] public string Body { get; set; } = "";
    [JsonPropertyName("status")] public string Status { get; set; } = "new";
    [JsonPropertyName("severity")] public string Severity { get; set; } = "medium";
    [JsonPropertyName("public_reply")] public string? PublicReply { get; set; }
    [JsonPropertyName("public_reply_at")] public string? PublicReplyAt { get; set; }
    [JsonPropertyName("ai_summary")] public string? AiSummary { get; set; }
}

public sealed class FeatureProposal
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("title")] public string Title { get; set; } = "";
    [JsonPropertyName("description")] public string Description { get; set; } = "";
    [JsonPropertyName("module")] public string Module { get; set; } = "other";
    [JsonPropertyName("status")] public string Status { get; set; } = "under_review";
    [JsonPropertyName("vote_count")] public int VoteCount { get; set; }
    [JsonPropertyName("source_feedback_count")] public int? SourceFeedbackCount { get; set; }
    [JsonPropertyName("created_at")] public string CreatedAt { get; set; } = "";
    [JsonIgnore] public bool HasUserVoted { get; set; }
}

public sealed class FeatureProposalVoteRow
{
    [JsonPropertyName("proposal_id")] public string ProposalId { get; set; } = "";
}

public sealed class VoteToggleResponse
{
    [JsonPropertyName("proposal_id")] public string ProposalId { get; set; } = "";
    [JsonPropertyName("voted")] public bool Voted { get; set; }
    [JsonPropertyName("vote_count")] public int VoteCount { get; set; }
}

public sealed class AdminFeedbackSummary
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("created_at")] public string CreatedAt { get; set; } = "";
    [JsonPropertyName("is_anonymous")] public bool IsAnonymous { get; set; }
    [JsonPropertyName("allow_public_promotion")] public bool AllowPublicPromotion { get; set; }
    [JsonPropertyName("kind")] public string Kind { get; set; } = "bug";
    [JsonPropertyName("module")] public string Module { get; set; } = "other";
    [JsonPropertyName("platform")] public string Platform { get; set; } = "winui";
    [JsonPropertyName("app_version")] public string AppVersion { get; set; } = "";
    [JsonPropertyName("title")] public string Title { get; set; } = "";
    [JsonPropertyName("body")] public string Body { get; set; } = "";
    [JsonPropertyName("status")] public string Status { get; set; } = "new";
    [JsonPropertyName("severity")] public string Severity { get; set; } = "medium";
    [JsonPropertyName("ai_summary")] public string? AiSummary { get; set; }
    [JsonPropertyName("attachment_count")] public int? AttachmentCount { get; set; }
    [JsonPropertyName("has_audio")] public bool? HasAudio { get; set; }
}

public sealed class AdminFeedbackInboxPage
{
    [JsonPropertyName("items")] public List<AdminFeedbackSummary> Items { get; set; } = new();
    [JsonPropertyName("total_count")] public int TotalCount { get; set; }
    [JsonPropertyName("new_count")] public int NewCount { get; set; }
    [JsonPropertyName("critical_count")] public int CriticalCount { get; set; }
    [JsonPropertyName("gemini_configured")] public bool GeminiConfigured { get; set; }
}

public sealed class AdminFeedbackAttachment
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("kind")] public string Kind { get; set; } = "";
    [JsonPropertyName("mime_type")] public string MimeType { get; set; } = "";
    [JsonPropertyName("size_bytes")] public int SizeBytes { get; set; }
    [JsonPropertyName("duration_sec")] public double? DurationSec { get; set; }
    [JsonPropertyName("purged_at")] public string? PurgedAt { get; set; }
}

public sealed class AdminSignedMediaItem
{
    [JsonPropertyName("attachment_id")] public string AttachmentId { get; set; } = "";
    [JsonPropertyName("kind")] public string Kind { get; set; } = "";
    [JsonPropertyName("mime_type")] public string MimeType { get; set; } = "";
    [JsonPropertyName("size_bytes")] public int SizeBytes { get; set; }
    [JsonPropertyName("duration_sec")] public double? DurationSec { get; set; }
    [JsonPropertyName("signed_url")] public string? SignedUrl { get; set; }
}

public sealed class AdminSignedMediaResponse
{
    [JsonPropertyName("feedback_id")] public string FeedbackId { get; set; } = "";
    [JsonPropertyName("media")] public List<AdminSignedMediaItem> Media { get; set; } = new();
}

public sealed class AdminFeedbackDetailItem
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("created_at")] public string CreatedAt { get; set; } = "";
    [JsonPropertyName("user_id")] public string? UserId { get; set; }
    [JsonPropertyName("is_anonymous")] public bool IsAnonymous { get; set; }
    [JsonPropertyName("allow_public_promotion")] public bool AllowPublicPromotion { get; set; }
    [JsonPropertyName("kind")] public string Kind { get; set; } = "bug";
    [JsonPropertyName("module")] public string Module { get; set; } = "other";
    [JsonPropertyName("platform")] public string Platform { get; set; } = "winui";
    [JsonPropertyName("app_version")] public string AppVersion { get; set; } = "";
    [JsonPropertyName("os_version")] public string OsVersion { get; set; } = "";
    [JsonPropertyName("title")] public string Title { get; set; } = "";
    [JsonPropertyName("body")] public string Body { get; set; } = "";
    [JsonPropertyName("diagnostics_json")] public JsonElement? DiagnosticsJson { get; set; }
    [JsonPropertyName("status")] public string Status { get; set; } = "new";
    [JsonPropertyName("severity")] public string Severity { get; set; } = "medium";
    [JsonPropertyName("admin_notes")] public string? AdminNotes { get; set; }
    [JsonPropertyName("public_reply")] public string? PublicReply { get; set; }
    [JsonPropertyName("ai_summary")] public string? AiSummary { get; set; }
    [JsonPropertyName("ai_tags")] public List<string>? AiTags { get; set; }
}

public sealed class AdminFeedbackDetailResponse
{
    [JsonPropertyName("item")] public AdminFeedbackDetailItem Item { get; set; } = new();
    [JsonPropertyName("attachments")] public List<AdminFeedbackAttachment> Attachments { get; set; } = new();
    [JsonPropertyName("gemini_configured")] public bool GeminiConfigured { get; set; }
}

public sealed class AdminDigestTheme
{
    [JsonPropertyName("cluster_title")] public string ClusterTitle { get; set; } = "";
    [JsonPropertyName("count")] public int Count { get; set; }
    [JsonPropertyName("severity")] public string Severity { get; set; } = "";
    [JsonPropertyName("module")] public string Module { get; set; } = "";
    [JsonPropertyName("recommendation")] public string Recommendation { get; set; } = "";
}

public sealed class AdminFeedbackDigest
{
    [JsonPropertyName("ai_engine")] public string AiEngine { get; set; } = "deterministic";
    [JsonPropertyName("gemini_configured")] public bool GeminiConfigured { get; set; }
    [JsonPropertyName("generated_at")] public string GeneratedAt { get; set; } = "";
    [JsonPropertyName("executive_summary")] public string ExecutiveSummary { get; set; } = "";
    [JsonPropertyName("themes")] public List<AdminDigestTheme> Themes { get; set; } = new();
    [JsonPropertyName("top_actions")] public List<string> TopActions { get; set; } = new();
    [JsonPropertyName("markdown_report")] public string MarkdownReport { get; set; } = "";
}

public sealed class FeedbackDiagnosticEvent
{
    [JsonPropertyName("ts")] public string Timestamp { get; set; } = "";
    [JsonPropertyName("cat")] public string Category { get; set; } = "";
    [JsonPropertyName("lvl")] public string Level { get; set; } = "";
    [JsonPropertyName("msg")] public string Message { get; set; } = "";
}

public sealed class FeedbackDiagnosticsBuffer
{
    public static FeedbackDiagnosticsBuffer Shared { get; } = new();

    private readonly object _lock = new();
    private readonly List<FeedbackDiagnosticEvent> _events = new();
    private const int MaxCapacity = 80;

    private static readonly Regex BearerRx = new(@"Bearer\s+[A-Za-z0-9\-._~+/]+=*", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex JwtRx = new(@"\beyJ[A-Za-z0-9_-]{10,}\.[A-Za-z0-9_-]{10,}\.[A-Za-z0-9_-]{10,}\b", RegexOptions.Compiled);
    private static readonly Regex PatRx = new(@"\bsbp_[A-Za-z0-9]{12,}\b", RegexOptions.Compiled);
    private static readonly Regex SbKeyRx = new(@"\bsb_(publishable|secret)_[A-Za-z0-9_-]{10,}\b", RegexOptions.Compiled);
    private static readonly Regex GoogleKeyRx = new(@"\bAIza[0-9A-Za-z_-]{20,}\b", RegexOptions.Compiled);
    private static readonly Regex EmailRx = new(@"[A-Z0-9._%+-]+@[A-Z0-9.-]+\.[A-Z]{2,}", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex IpRx = new(@"\b(?:\d{1,3}\.){3}\d{1,3}\b", RegexOptions.Compiled);
    private static readonly Regex PhoneRx = new(@"(?:\+?\d[\d\s().-]{7,}\d)", RegexOptions.Compiled);

    public void Record(string category, string level, string message)
    {
        var ev = new FeedbackDiagnosticEvent
        {
            Timestamp = DateTimeOffset.UtcNow.ToString("O"),
            Category = Truncate(Sanitize(category), 40),
            Level = Truncate(Sanitize(level), 16),
            Message = Truncate(Sanitize(message), 320)
        };
        lock (_lock)
        {
            if (_events.Count >= MaxCapacity) _events.RemoveAt(0);
            _events.Add(ev);
        }
    }

    public static string Sanitize(string raw)
    {
        if (string.IsNullOrEmpty(raw)) return "";
        var t = BearerRx.Replace(raw, "Bearer [REDACTED]");
        t = JwtRx.Replace(t, "[JWT_REDACTED]");
        t = PatRx.Replace(t, "[PAT_REDACTED]");
        t = SbKeyRx.Replace(t, "[SB_KEY_REDACTED]");
        t = GoogleKeyRx.Replace(t, "[API_KEY_REDACTED]");
        t = EmailRx.Replace(t, "[EMAIL_REDACTED]");
        t = IpRx.Replace(t, "[IP_REDACTED]");
        t = PhoneRx.Replace(t, m => m.Value.Count(char.IsDigit) >= 8 ? "[PHONE_REDACTED]" : m.Value);
        return t;
    }

    private static string Truncate(string s, int maxLen) => s.Length <= maxLen ? s : s[..maxLen];

    public static string CurrentAppVersion()
    {
        return typeof(FeedbackDiagnosticsBuffer).Assembly.GetName().Version?.ToString() ?? "1.1.0.0";
    }

    public static string CurrentOsVersion() => Environment.OSVersion.VersionString;

    public Dictionary<string, object>? BuildPayload(string module, bool includeBasicContext, bool includeLogs)
    {
        if (!includeBasicContext && !includeLogs) return null;

        var dict = new Dictionary<string, object>();
        if (includeBasicContext)
        {
            dict["platform"] = "winui";
            dict["module"] = module;
            dict["app_version"] = CurrentAppVersion();
            dict["os_version"] = CurrentOsVersion();
            dict["device_class"] = "desktop";
            dict["locale"] = CultureInfo.CurrentCulture.Name;
            dict["timezone"] = TimeZoneInfo.Local.Id;
        }

        if (includeLogs)
        {
            List<FeedbackDiagnosticEvent> copy;
            lock (_lock) { copy = new List<FeedbackDiagnosticEvent>(_events); }

            while (copy.Count > 0)
            {
                dict["recent_events"] = copy;
                var jsonBytes = JsonSerializer.SerializeToUtf8Bytes(dict);
                if (jsonBytes.Length <= 14_500) break;
                int drop = Math.Max(1, copy.Count / 4);
                copy.RemoveRange(0, Math.Min(drop, copy.Count));
            }
            if (copy.Count == 0) dict["recent_events"] = Array.Empty<FeedbackDiagnosticEvent>();
        }

        return dict;
    }

    public string BuildPrettyPreviewJson(string module, bool includeBasicContext, bool includeLogs)
    {
        var payload = BuildPayload(module, includeBasicContext, includeLogs);
        if (payload == null) return "{\n  \"telemetry\": \"disabled (0 diagnostics sent)\"\n}";
        return JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true });
    }
}

public static class FeedbackMediaProcessor
{
    public const int MaxAllowedBytes = 480_000;

    public static async Task<(byte[] ImageBytes, byte[] ThumbBytes, int Width, int Height)?> CompressImageAsync(byte[] rawBytes, uint maxDimension = 1280)
    {
        try
        {
            using var inStream = new InMemoryRandomAccessStream();
            await inStream.WriteAsync(rawBytes.AsBuffer());
            inStream.Seek(0);

            var decoder = await BitmapDecoder.CreateAsync(inStream);
            uint origW = decoder.PixelWidth;
            uint origH = decoder.PixelHeight;
            if (origW == 0 || origH == 0) return null;

            double scale = Math.Max(origW, origH) > maxDimension
                ? (double)maxDimension / Math.Max(origW, origH)
                : 1.0;
            uint targetW = Math.Max(1, (uint)Math.Round(origW * scale));
            uint targetH = Math.Max(1, (uint)Math.Round(origH * scale));

            var transform = new BitmapTransform
            {
                ScaledWidth = targetW,
                ScaledHeight = targetH,
                InterpolationMode = BitmapInterpolationMode.Fant
            };
            var pixelProvider = await decoder.GetPixelDataAsync(
                BitmapPixelFormat.Bgra8,
                BitmapAlphaMode.Ignore,
                transform,
                ExifOrientationMode.RespectExifOrientation,
                ColorManagementMode.DoNotColorManage);
            byte[] pixels = pixelProvider.DetachPixelData();

            byte[] encoded = await EncodeJpegAsync(pixels, targetW, targetH, 0.76);
            double q = 0.76;
            while (encoded.Length > MaxAllowedBytes && q > 0.25)
            {
                q -= 0.12;
                encoded = await EncodeJpegAsync(pixels, targetW, targetH, q);
            }

            if (encoded.Length > 524_288) return null;

            uint thumbMax = 320;
            double thumbScale = Math.Max(origW, origH) > thumbMax ? (double)thumbMax / Math.Max(origW, origH) : 1.0;
            uint thumbW = Math.Max(1, (uint)Math.Round(origW * thumbScale));
            uint thumbH = Math.Max(1, (uint)Math.Round(origH * thumbScale));
            var thumbTransform = new BitmapTransform
            {
                ScaledWidth = thumbW,
                ScaledHeight = thumbH,
                InterpolationMode = BitmapInterpolationMode.Fant
            };
            var thumbProvider = await decoder.GetPixelDataAsync(
                BitmapPixelFormat.Bgra8,
                BitmapAlphaMode.Ignore,
                thumbTransform,
                ExifOrientationMode.RespectExifOrientation,
                ColorManagementMode.DoNotColorManage);
            byte[] thumbBytes = await EncodeJpegAsync(thumbProvider.DetachPixelData(), thumbW, thumbH, 0.62);

            return (encoded, thumbBytes, (int)targetW, (int)targetH);
        }
        catch
        {
            return null;
        }
    }

    public static async Task<byte[]?> ApplyRedactionRectsAsync(byte[] rawBytes, IReadOnlyList<Rect> normalizedRects)
    {
        if (normalizedRects.Count == 0) return rawBytes;
        try
        {
            using var inStream = new InMemoryRandomAccessStream();
            await inStream.WriteAsync(rawBytes.AsBuffer());
            inStream.Seek(0);

            var decoder = await BitmapDecoder.CreateAsync(inStream);
            uint w = decoder.PixelWidth;
            uint h = decoder.PixelHeight;
            var pixelProvider = await decoder.GetPixelDataAsync(
                BitmapPixelFormat.Bgra8,
                BitmapAlphaMode.Ignore,
                new BitmapTransform(),
                ExifOrientationMode.RespectExifOrientation,
                ColorManagementMode.DoNotColorManage);
            byte[] pixels = pixelProvider.DetachPixelData();

            foreach (var r in normalizedRects)
            {
                int x0 = Math.Clamp((int)(r.X * w), 0, (int)w);
                int y0 = Math.Clamp((int)(r.Y * h), 0, (int)h);
                int x1 = Math.Clamp((int)((r.X + r.Width) * w), 0, (int)w);
                int y1 = Math.Clamp((int)((r.Y + r.Height) * h), 0, (int)h);

                for (int y = y0; y < y1; y++)
                {
                    int rowStart = y * (int)w * 4;
                    for (int x = x0; x < x1; x++)
                    {
                        int idx = rowStart + x * 4;
                        pixels[idx + 0] = 33; // B
                        pixels[idx + 1] = 23; // G
                        pixels[idx + 2] = 18; // R
                        pixels[idx + 3] = 255;
                    }
                }
            }

            return await EncodeJpegAsync(pixels, w, h, 0.88);
        }
        catch
        {
            return null;
        }
    }

    private static async Task<byte[]> EncodeJpegAsync(byte[] bgraPixels, uint width, uint height, double quality)
    {
        using var outStream = new InMemoryRandomAccessStream();
        var props = new BitmapPropertySet();
        props.Add("ImageQuality", new BitmapTypedValue(Math.Clamp(quality, 0.1, 1.0), Windows.Foundation.PropertyType.Single));
        var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.JpegEncoderId, outStream, props);
        encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore, width, height, 96, 96, bgraPixels);
        await encoder.FlushAsync();

        var bytes = new byte[outStream.Size];
        outStream.Seek(0);
        await outStream.ReadAsync(bytes.AsBuffer(), (uint)outStream.Size, InputStreamOptions.None);
        return bytes;
    }
}
