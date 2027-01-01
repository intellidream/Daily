using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;
using Avalonia.Media.Imaging;
using Daily.Models;
using Daily.Services;

namespace Daily.Linux.Services;

public enum ArticleBlockKind { Heading2, Heading3, Paragraph, Blockquote, ListItem, CodeBlock, Image, Divider }

public sealed record ArticleBlock(ArticleBlockKind Kind, string Text, string? ImageUrl = null, string? Caption = null);

public sealed class ExtractedArticle
{
    public string Url { get; init; } = string.Empty;
    public string? CanonicalUrl { get; init; }
    public string Title { get; init; } = string.Empty;
    public string? Author { get; init; }
    public string? PublicationName { get; init; }
    public string? HeroImageUrl { get; init; }
    public DateTime PublishDate { get; init; }
    public string ExtractionMethod { get; init; } = "Preview";
    public bool IsPaywalledOrPreview { get; init; }
    public int WordCount { get; init; }
    public int ReadingMinutes => Math.Max(1, (int)Math.Ceiling(WordCount / 220.0));
    public string CleanHtmlBody { get; init; } = string.Empty;
    public List<ArticleBlock> Blocks { get; init; } = [];
}

public sealed class MediaDietState
{
    public string PeriodMonth { get; set; } = DateTime.Now.ToString("yyyy-MM");
    public HashSet<string> ReadUrls { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public int LeftCount { get; set; }
    public int CenterCount { get; set; }
    public int RightCount { get; set; }
    public int IndependentCount { get; set; }
    public int HighFactualityCount { get; set; }
    public int IndependentOwnerCount { get; set; }
    public int BlindspotReads { get; set; }

    [System.Text.Json.Serialization.JsonIgnore]
    public int TotalReads => ReadUrls.Count;

    [System.Text.Json.Serialization.JsonIgnore]
    public int SpectrumTotal => LeftCount + CenterCount + RightCount + IndependentCount;

    [System.Text.Json.Serialization.JsonIgnore]
    public int LeftPercent => SpectrumTotal > 0 ? (int)Math.Round(100.0 * LeftCount / SpectrumTotal) : 0;

    [System.Text.Json.Serialization.JsonIgnore]
    public int CenterPercent => SpectrumTotal > 0 ? (int)Math.Round(100.0 * CenterCount / SpectrumTotal) : 0;

    [System.Text.Json.Serialization.JsonIgnore]
    public int RightPercent => SpectrumTotal > 0 ? (int)Math.Round(100.0 * RightCount / SpectrumTotal) : 0;

    [System.Text.Json.Serialization.JsonIgnore]
    public int IndependentPercent => SpectrumTotal > 0 ? Math.Max(0, 100 - LeftPercent - CenterPercent - RightPercent) : 0;

    [System.Text.Json.Serialization.JsonIgnore]
    public int HighFactualityPercent => TotalReads > 0 ? (int)Math.Round(100.0 * HighFactualityCount / TotalReads) : 0;

    [System.Text.Json.Serialization.JsonIgnore]
    public int IndependentOwnerPercent => TotalReads > 0 ? (int)Math.Round(100.0 * IndependentOwnerCount / TotalReads) : 0;

    [System.Text.Json.Serialization.JsonIgnore]
    public string BalanceLabel
    {
        get
        {
            if (TotalReads == 0) return "No reads yet";
            if (SpectrumTotal == 0) return "Unrated mix";
            if (Math.Abs(LeftPercent - RightPercent) <= 15 && CenterPercent >= 20) return "Balanced Diet";
            if (CenterPercent >= 50) return "Center-Focused";
            if (LeftPercent > RightPercent + 20) return "Leans Left";
            if (RightPercent > LeftPercent + 20) return "Leans Right";
            if (IndependentPercent >= 40) return "Independent-Rich";
            return "Diverse Mix";
        }
    }
}

public sealed record SpectrumSynthesis(
    List<string> SharedFacts,
    List<(string Outlet, string BiasLabel, string Angle, string ColorHex)> FramingAngles);

/// <summary>
/// True macOS-parity article extractor, AngleSharp W3C HTML5 DOM sanitizer,
/// Liquid Glass HTML reader template generator (exact ArticleWebView.swift parity),
/// bounded bitmap cache, monthly Media Diet tracker, and Orbit Lens cross-spectrum discovery.
/// </summary>
public sealed class LinuxArticleReaderService
{
    private const int MaxCachedImages = 80;
    private static readonly HtmlParser HtmlParser = new();

    private static readonly string[] NoiseSelectors =
    [
        "script", "style", "noscript", "svg", "form", "nav", "header", "footer", "aside", "button",
        "[role='menu']", "[role='navigation']", "[role='complementary']", "[aria-hidden='true']",
        "[itemtype*='BreadcrumbList']", ".breadcrumb", ".breadcrumbs", ".bread-crumbs", ".crumb",
        ".article-breadcrumb", ".post-meta", ".article-meta", ".author-meta", ".article-tags",
        ".tags", ".share", ".social", ".related-articles", ".article-info", ".entry-meta"
    ];

    private static readonly string[] JunkClassKeywords =
    [
        "marketing", "upnext", "up-next", "card-marketing", "teaser", "related",
        "recommendation", "social-share", "share-bar", "sharebar", "ad-", "advertisement",
        "newsletter", "subscribe", "subscription-widget", "promo", "comment", "cookie",
        "sidebar", "breadcrumb", "author-bio", "outbrain", "taboola", "post-ufi",
        "like-button-container", "image-link-expand", "fake-input-wrapper"
    ];

    private static readonly string[] SemanticCandidateKeywords =
    [
        "articlebody", "article-body", "article_body", "entry-content",
        "post-content", "story-body", "story__body", "article__content", "article-text",
        "articlecontent", "single__content", "single-content", "single-article",
        "wp-block-post-content", "pagebuilder-article", "text-content", "articleintro",
        "article-intro", "content-article", "story-content", "articledetail",
        "body-markup", "available-content", "article-content", "articol", "continut",
        "entry-inner", "td-post-content", "post_content", "news-content", "content-body"
    ];

    private static readonly HashSet<string> AllowedTags = new(StringComparer.OrdinalIgnoreCase)
    {
        "p", "h1", "h2", "h3", "h4", "h5", "h6", "strong", "b", "em", "i", "u", "s", "del",
        "a", "blockquote", "ul", "ol", "li", "pre", "code", "br", "hr",
        "figure", "figcaption", "img", "picture",
        "table", "thead", "tbody", "tfoot", "tr", "th", "td",
        "div", "span", "section", "sup", "sub"
    };

    private static readonly HashSet<string> AllowedSemanticClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "pullquote", "callout-block", "image-caption", "substack-subtitle",
        "embedded-post", "embedded-post-wrap", "footnote", "footnote-anchor",
        "captioned-image-container", "image2-inset", "button-wrapper", "button"
    };

    private readonly IRssFeedService _rss;
    private readonly HttpClient _http;
    private readonly ConcurrentDictionary<string, ExtractedArticle> _articleCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, Bitmap> _bitmapCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly Queue<string> _bitmapOrder = new();
    private readonly object _bitmapLock = new();
    private readonly object _dietLock = new();
    private MediaDietState? _dietCache;

    public LinuxArticleReaderService(IRssFeedService rss, HttpClient http)
    {
        _rss = rss;
        _http = http;
    }

    public async Task<ExtractedArticle> ExtractArticleAsync(RssItem item, CancellationToken ct = default)
    {
        var originalUrl = NormalizeUrl(item.Link);
        if (!string.IsNullOrEmpty(originalUrl) && _articleCache.TryGetValue(originalUrl, out var cached))
            return cached;

        // Resolve Google News RSS redirects best-effort so SmartReader & DOM scoring hit the real publisher page
        var url = await ResolveCanonicalUrlAsync(originalUrl, ct).ConfigureAwait(false);
        if (!string.IsNullOrEmpty(url) && !string.Equals(url, originalUrl, StringComparison.OrdinalIgnoreCase)
            && _articleCache.TryGetValue(url, out var cachedCanonical))
            return cachedCanonical;

        var rawRssContent = item.Content ?? "";
        var rssPlain = StripTags(rawRssContent);
        var isMedium = url.Contains("medium.com", StringComparison.OrdinalIgnoreCase)
                       || (item.PublicationName?.Contains("medium", StringComparison.OrdinalIgnoreCase) == true)
                       || IsMediumTeaser(rawRssContent) || IsMediumTeaser(item.Description ?? "");
        var isSubstack = url.Contains("substack.com", StringComparison.OrdinalIgnoreCase)
                         || rawRssContent.Contains("substackcdn.com", StringComparison.OrdinalIgnoreCase)
                         || rawRssContent.Contains("substack-post-media", StringComparison.OrdinalIgnoreCase);

        // Layer 0: Full-text RSS fast path (Substack / Medium / full blogs)
        if (rssPlain.Length >= 360 && !IsMediumTeaser(rawRssContent) && !IsSubstackTeaser(rawRssContent))
        {
            var cleaned = rawRssContent;
            if (isMedium) cleaned = StripMediumNoise(cleaned);
            if (isSubstack) cleaned = StripSubstackNoise(cleaned);

            var (cleanHtml, blocks) = SanitizeRichHtmlAndBlocks(cleaned, url, item.ImageUrl);
            if (CountWords(blocks) >= 55)
            {
                var fast = BuildResult(originalUrl, url, item.Title, CleanAuthor(item.Author), item.PublicationName, OptimizeImageUrl(item.ImageUrl), item.PublishDate, "RSS Full", false, cleanHtml, blocks);
                CacheArticle(originalUrl, url, fast);
                return fast;
            }
        }

        string? bestHtml = null;
        string? bestTitle = item.Title;
        string? bestAuthor = item.Author;
        string? bestHero = item.ImageUrl;
        DateTime bestDate = item.PublishDate;
        string method = "SmartReader";

        // Layer 1 (Fast Primary): Direct HTML fetch -> Metadata -> JSON-LD articleBody -> AngleSharp Readability
        if (!string.IsNullOrEmpty(url) && url.StartsWith("http", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                var pageHtml = await FetchHtmlAsync(url, ct).ConfigureAwait(false);
                if (!string.IsNullOrWhiteSpace(pageHtml))
                {
                    var doc = HtmlParser.ParseDocument(pageHtml);

                    // Metadata extraction via DOM
                    var ogTitle = GetMeta(doc, "og:title") ?? doc.QuerySelector("title")?.TextContent?.Trim();
                    if (!string.IsNullOrWhiteSpace(ogTitle) && string.IsNullOrWhiteSpace(bestTitle))
                        bestTitle = ogTitle;

                    if (string.IsNullOrWhiteSpace(bestHero))
                        bestHero = GetMeta(doc, "og:image") ?? GetMeta(doc, "twitter:image");

                    if (string.IsNullOrWhiteSpace(bestAuthor))
                    {
                        var domAuthor = GetMeta(doc, "author") ?? GetMeta(doc, "article:author") ?? GetMeta(doc, "twitter:creator");
                        if (string.IsNullOrWhiteSpace(domAuthor) || domAuthor.Contains("://", StringComparison.Ordinal))
                            domAuthor = doc.QuerySelector("[rel='author'], .author, .byline, [itemprop='author']")?.TextContent?.Trim();
                        if (!string.IsNullOrWhiteSpace(domAuthor) && !domAuthor.Contains("://", StringComparison.Ordinal) && domAuthor.Length < 80)
                            bestAuthor = CleanAuthor(domAuthor);
                    }

                    // JSON-LD articleBody (most reliable on Digi24, HotNews, Republica, G4Media, Guardian, Reuters)
                    var jsonLd = TryExtractJsonLdBody(doc);
                    if (jsonLd != null && jsonLd.Body.Length >= 250)
                    {
                        if (!string.IsNullOrWhiteSpace(jsonLd.Headline)) bestTitle = jsonLd.Headline;
                        if (!string.IsNullOrWhiteSpace(jsonLd.Author)) bestAuthor = jsonLd.Author;
                        if (string.IsNullOrWhiteSpace(bestHero) && !string.IsNullOrWhiteSpace(jsonLd.ImageUrl)) bestHero = jsonLd.ImageUrl;

                        var sb = new StringBuilder();
                        foreach (var para in jsonLd.Body.Split(["\n\n", "\r\n\r\n", "\n"], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                        {
                            if (para.Length > 18 && !IsJunkBoilerplate(para))
                                sb.Append("<p>").Append(WebUtility.HtmlEncode(WebUtility.HtmlDecode(para))).Append("</p>\n");
                        }
                        var (jHtml, jBlocks) = SanitizeRichHtmlAndBlocks(sb.ToString(), url, bestHero);
                        RemoveDuplicateTitleParagraph(jBlocks, bestTitle);
                        if (CountWords(jBlocks) >= 45)
                        {
                            var res = BuildResult(originalUrl, url, bestTitle, CleanAuthor(bestAuthor), item.PublicationName, OptimizeImageUrl(bestHero), bestDate, "JSON-LD", false, jHtml, jBlocks);
                            CacheArticle(originalUrl, url, res);
                            return res;
                        }
                    }

                    // AngleSharp DOM Multi-Candidate Readability Scoring
                    var containerHtml = ExtractBestContainerHtml(doc);
                    if (!string.IsNullOrWhiteSpace(containerHtml))
                    {
                        if (isSubstack) containerHtml = StripSubstackNoise(containerHtml);
                        if (isMedium) containerHtml = StripMediumNoise(containerHtml);
                        if (StripTags(containerHtml).Length >= 220)
                        {
                            bestHtml = containerHtml;
                            method = "Readability DOM";
                        }
                    }
                }
            }
            catch (OperationCanceledException) { throw; }
            catch { }
        }

        // Layer 2 (Fallback): Shared SmartReader extraction (6s timeout)
        if (string.IsNullOrEmpty(bestHtml) && !string.IsNullOrEmpty(url) && url.StartsWith("http", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                ct.ThrowIfCancellationRequested();
                var full = await _rss.FetchFullArticleAsync(url).WaitAsync(TimeSpan.FromSeconds(6), ct).ConfigureAwait(false);
                if (full != null && !string.IsNullOrWhiteSpace(full.Content)
                    && !string.Equals(full.Title, "Error fetching article", StringComparison.OrdinalIgnoreCase))
                {
                    var candidate = isSubstack ? StripSubstackNoise(full.Content) : (isMedium ? StripMediumNoise(full.Content) : full.Content);
                    bool isMenuArtifact = candidate.Contains("role=\"menu\"", StringComparison.OrdinalIgnoreCase)
                                          || candidate.Contains("role=\"menuitem\"", StringComparison.OrdinalIgnoreCase)
                                          || candidate.Contains("id=\"header\"", StringComparison.OrdinalIgnoreCase);
                    var plain = StripTags(candidate);
                    if (!isMenuArtifact && plain.Length >= 240 && !IsMediumTeaser(candidate) && !IsSubstackTeaser(candidate))
                    {
                        bestHtml = candidate;
                        method = "SmartReader";
                        if (!string.IsNullOrWhiteSpace(full.Title) && !full.Title.Equals("Untitled", StringComparison.OrdinalIgnoreCase))
                            bestTitle = full.Title;
                        if (!string.IsNullOrWhiteSpace(full.Author)) bestAuthor = full.Author;
                        if (!string.IsNullOrWhiteSpace(full.ImageUrl)) bestHero = full.ImageUrl;
                        if (full.PublishDate != default) bestDate = full.PublishDate;
                    }
                }
            }
            catch (OperationCanceledException) { throw; }
            catch { }
        }

        if (!string.IsNullOrEmpty(bestHtml))
        {
            var (cleanHtml, blocks) = SanitizeRichHtmlAndBlocks(bestHtml, url, bestHero);
            RemoveDuplicateTitleParagraph(blocks, bestTitle);
            if (CountWords(blocks) >= 35)
            {
                bool isTeaser = IsSubstackTeaser(bestHtml) || IsMediumTeaser(bestHtml);
                var result = BuildResult(originalUrl, url, bestTitle, CleanAuthor(bestAuthor), item.PublicationName, OptimizeImageUrl(bestHero), bestDate, method, isTeaser, cleanHtml, blocks);
                if (!isTeaser) CacheArticle(originalUrl, url, result);
                return result;
            }
        }

        // Layer 4: Clean preview/paywall fallback
        var previewSource = !string.IsNullOrWhiteSpace(item.Description) ? item.Description : rawRssContent;
        var (pHtml, pBlocks) = SanitizeRichHtmlAndBlocks(previewSource, url, bestHero);
        if (pBlocks.Count == 0)
        {
            var plainPreview = StripTags(previewSource);
            if (!string.IsNullOrWhiteSpace(plainPreview))
            {
                pBlocks.Add(new ArticleBlock(ArticleBlockKind.Paragraph, plainPreview));
                pHtml = $"<p>{WebUtility.HtmlEncode(plainPreview)}</p>";
            }
        }

        return BuildResult(originalUrl, url, bestTitle, CleanAuthor(bestAuthor), item.PublicationName, OptimizeImageUrl(bestHero), bestDate, "Preview / Paywall", true, pHtml, pBlocks);
    }

    /// <summary>
    /// Exact macOS ArticleWebView.swift Liquid Glass / Sepia / LCARS HTML reader template.
    /// </summary>
    public string GenerateReaderHtml(ExtractedArticle article, string themeMode, double fontScale, AppUiSkin skin)
    {
        bool isLcars = skin.IsLcars();
        bool isDark = isLcars || !string.Equals(themeMode, "sepia", StringComparison.OrdinalIgnoreCase);

        string textColor, linkColor, metaColor, bodyBg, headingAccent, borderSubtle, quoteBg, codeBg, cardBg;
        if (isLcars)
        {
            var p = LcarsPalette.ForSkin(skin);
            textColor = skin == AppUiSkin.LcarsPicard ? "#E6F2FF" : "#EFE6D8";
            linkColor = ToHex(p.Info);
            metaColor = ToHex(p.TextMuted);
            bodyBg = "#000000";
            headingAccent = ToHex(p.Primary);
            borderSubtle = "rgba(255,255,255,0.16)";
            quoteBg = "rgba(255,255,255,0.05)";
            codeBg = "#111111";
            cardBg = "rgba(255,255,255,0.04)";
        }
        else if (isDark)
        {
            textColor = "#E4E2EC";
            linkColor = "#66B2FF";
            metaColor = "#A0A6B8";
            bodyBg = "#1A1423";
            headingAccent = "#FFFFFF";
            borderSubtle = "rgba(255,255,255,0.12)";
            quoteBg = "rgba(255,255,255,0.045)";
            codeBg = "#120D1A";
            cardBg = "rgba(255,255,255,0.045)";
        }
        else
        {
            textColor = "#1A1A1A";
            linkColor = "#0066CC";
            metaColor = "#5E574D";
            bodyBg = "#EDE5D9";
            headingAccent = "#141210";
            borderSubtle = "rgba(0,0,0,0.12)";
            quoteBg = "rgba(0,0,0,0.04)";
            codeBg = "#E2D8C7";
            cardBg = "rgba(0,0,0,0.035)";
        }

        int baseFont = (int)Math.Round(18.0 * Math.Clamp(fontScale, 0.8, 1.5));
        string targetUrl = string.IsNullOrWhiteSpace(article.CanonicalUrl) ? article.Url : article.CanonicalUrl!;
        string publisher = string.IsNullOrWhiteSpace(article.PublicationName) ? "Publisher" : article.PublicationName!;

        var metaParts = new List<string>
        {
            $"Published {article.PublishDate:MMM d, yyyy · HH:mm}"
        };
        if (!string.IsNullOrWhiteSpace(article.Author))
            metaParts.Add($"By {WebUtility.HtmlEncode(article.Author)}");
        metaParts.Add($"{article.ReadingMinutes} min read");
        metaParts.Add($"<span class='method-badge'>{WebUtility.HtmlEncode(article.ExtractionMethod)}</span>");

        string featuredImgHtml = !string.IsNullOrWhiteSpace(article.HeroImageUrl)
            ? $"<img class='featured-image' src='{WebUtility.HtmlEncode(article.HeroImageUrl)}' alt='' loading='eager' />"
            : "";

        string bodyHtml = !string.IsNullOrWhiteSpace(article.CleanHtmlBody)
            ? article.CleanHtmlBody
            : "<p>No readable body could be extracted.</p>";

        if (article.IsPaywalledOrPreview)
        {
            bodyHtml += $"""
                <div class='paywall-card'>
                    <div class='paywall-title'>Preview from {WebUtility.HtmlEncode(publisher)}</div>
                    <p>This story may be paywalled or dynamically rendered. Open it in Prism Browser for the full interactive page.</p>
                    <a href='{WebUtility.HtmlEncode(targetUrl)}' class='open-browser-btn'>Open in Prism Browser ↗</a>
                </div>
                """;
        }

        return $$"""
            <!DOCTYPE html>
            <html>
            <head>
                <meta charset='utf-8' />
                <meta name='viewport' content='width=device-width, initial-scale=1.0' />
                <style>
                    * { box-sizing: border-box; }
                    html, body { min-height: 100%; max-width: 100%; overflow-x: hidden; margin: 0; padding: 0; background: {{bodyBg}}; }
                    body {
                        font-family: 'Inter', -apple-system, BlinkMacSystemFont, 'Segoe UI', Roboto, Ubuntu, Helvetica, Arial, sans-serif;
                        color: {{textColor}};
                        font-size: {{baseFont}}px;
                        line-height: 1.68;
                        -webkit-font-smoothing: antialiased;
                    }
                    .article-wrap {
                        width: 100%;
                        max-width: 720px;
                        margin: 0 auto;
                        padding: 28px 24px 120px 24px;
                        overflow-wrap: anywhere;
                        word-break: break-word;
                    }
                    .article-wrap img, .article-wrap figure, .article-wrap table, .article-wrap pre, .article-wrap video, .article-wrap iframe {
                        max-width: 100% !important;
                        box-sizing: border-box;
                    }
                    h1.title {
                        font-size: {{(int)Math.Round(baseFont * 1.65)}}px;
                        font-weight: 800;
                        line-height: 1.24;
                        margin: 0 0 12px 0;
                        letter-spacing: -0.02em;
                        color: {{headingAccent}};
                    }
                    h2, h3, h4 {
                        margin-top: 32px;
                        margin-bottom: 14px;
                        font-weight: 700;
                        line-height: 1.3;
                        color: {{headingAccent}};
                    }
                    .meta {
                        font-size: 13px;
                        color: {{metaColor}};
                        margin-bottom: 24px;
                        border-bottom: 1px solid {{borderSubtle}};
                        padding-bottom: 14px;
                        display: flex;
                        flex-wrap: wrap;
                        gap: 8px;
                        align-items: center;
                    }
                    .method-badge {
                        padding: 2px 8px;
                        border-radius: 999px;
                        background: {{quoteBg}};
                        border: 1px solid {{borderSubtle}};
                        font-size: 11px;
                        font-weight: 600;
                    }
                    .featured-image {
                        width: 100%;
                        max-height: 440px;
                        object-fit: cover;
                        border-radius: 14px;
                        margin: 10px 0 28px 0;
                        box-shadow: 0 10px 28px rgba(0,0,0,0.28);
                        display: block;
                    }
                    p { margin: 0 0 20px 0; }
                    a { color: {{linkColor}}; text-decoration: none; font-weight: 500; }
                    a:hover { text-decoration: underline; }
                    img { max-width: 100%; height: auto; border-radius: 10px; margin: 22px 0; display: block; }
                    figure { margin: 22px 0; }
                    figcaption, .image-caption {
                        font-size: 13px;
                        color: {{metaColor}};
                        text-align: center;
                        margin-top: 8px;
                        line-height: 1.4;
                    }
                    blockquote {
                        margin: 24px 0;
                        padding: 14px 22px;
                        border-left: 4px solid {{linkColor}};
                        background: {{quoteBg}};
                        border-radius: 0 10px 10px 0;
                        font-style: italic;
                    }
                    blockquote p:last-child { margin-bottom: 0; }
                    .pullquote {
                        margin: 28px 0;
                        padding: 16px 22px;
                        border-left: 4px solid #FF6719;
                        background: {{(isDark ? "rgba(255,103,25,0.09)" : "rgba(255,103,25,0.06)")}};
                        border-radius: 0 12px 12px 0;
                        font-size: 1.1em;
                        font-weight: 500;
                    }
                    .callout-block, .embedded-post-wrap, .embedded-post {
                        margin: 24px 0;
                        padding: 18px 20px;
                        background: {{quoteBg}};
                        border: 1px solid {{borderSubtle}};
                        border-radius: 14px;
                    }
                    ul, ol { margin: 16px 0 24px 20px; padding-left: 12px; }
                    li { margin-bottom: 8px; }
                    code {
                        font-family: 'JetBrains Mono', 'DejaVu Sans Mono', Menlo, Monaco, monospace;
                        font-size: 0.88em;
                        background: {{codeBg}};
                        padding: 2px 6px;
                        border-radius: 5px;
                    }
                    pre {
                        background: {{codeBg}};
                        padding: 16px;
                        border-radius: 10px;
                        overflow-x: auto;
                        border: 1px solid {{borderSubtle}};
                    }
                    pre code { background: transparent; padding: 0; }
                    table {
                        width: 100%;
                        border-collapse: collapse;
                        margin: 24px 0;
                        font-size: 0.92em;
                    }
                    th, td {
                        padding: 10px 14px;
                        border: 1px solid {{borderSubtle}};
                        text-align: left;
                    }
                    th { background: {{quoteBg}}; font-weight: 600; }
                    hr { border: none; border-top: 1px solid {{borderSubtle}}; margin: 32px 0; }
                    .substack-subtitle {
                        font-size: 1.14em;
                        color: {{metaColor}};
                        line-height: 1.45;
                        margin: -4px 0 22px 0;
                    }
                    .paywall-card {
                        background: {{cardBg}};
                        border: 1px solid {{borderSubtle}};
                        border-radius: 16px;
                        padding: 26px;
                        text-align: center;
                        margin: 34px 0 12px 0;
                    }
                    .paywall-title { font-size: 1.15em; font-weight: 700; margin-bottom: 8px; color: {{headingAccent}}; }
                    .open-browser-btn {
                        display: inline-block;
                        margin-top: 12px;
                        padding: 10px 22px;
                        background: {{(isDark ? "rgba(102,178,255,0.16)" : "rgba(0,102,204,0.10)")}};
                        color: {{linkColor}} !important;
                        border: 1px solid {{(isDark ? "rgba(102,178,255,0.34)" : "rgba(0,102,204,0.28)")}};
                        border-radius: 999px;
                        font-weight: 600;
                        font-size: 14px;
                        text-decoration: none !important;
                    }
                </style>
            </head>
            <body>
                <div class='article-wrap'>
                    <h1 class='title'>{{WebUtility.HtmlEncode(article.Title)}}</h1>
                    <div class='meta'>{{string.Join(" &bull; ", metaParts)}}</div>
                    {{featuredImgHtml}}
                    <div class='content-body'>{{bodyHtml}}</div>
                </div>
            </body>
            </html>
            """;
    }

    public async Task<Bitmap?> TryFetchBitmapAsync(string? rawUrl, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(rawUrl)) return null;
        var url = OptimizeImageUrl(rawUrl.Trim());
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https")) return null;
        if (IsTrackingUrl(url)) return null;

        if (_bitmapCache.TryGetValue(url, out var existing))
            return existing;

        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(5));
            using var req = new HttpRequestMessage(HttpMethod.Get, uri);
            req.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (X11; Linux x86_64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36");
            req.Headers.TryAddWithoutValidation("Accept", "image/avif,image/webp,image/png,image/jpeg,*/*;q=0.8");
            using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseContentRead, cts.Token).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) return null;
            var contentType = resp.Content.Headers.ContentType?.MediaType ?? "";
            if (contentType.Contains("svg", StringComparison.OrdinalIgnoreCase) || contentType.Contains("html", StringComparison.OrdinalIgnoreCase))
                return null;
            var bytes = await resp.Content.ReadAsByteArrayAsync(cts.Token).ConfigureAwait(false);
            if (bytes.Length < 250 || bytes.Length > 4_000_000) return null;

            using var ms = new MemoryStream(bytes);
            var bmp = new Bitmap(ms);
            if (bmp.PixelSize.Width <= 4 || bmp.PixelSize.Height <= 4) { bmp.Dispose(); return null; }

            lock (_bitmapLock)
            {
                if (_bitmapCache.TryAdd(url, bmp))
                {
                    _bitmapOrder.Enqueue(url);
                    while (_bitmapOrder.Count > MaxCachedImages)
                    {
                        var evict = _bitmapOrder.Dequeue();
                        _bitmapCache.TryRemove(evict, out _);
                    }
                }
            }
            return bmp;
        }
        catch { return null; }
    }

    // ── Media Diet Tracker (Local, Zero Egress) ───────────────────────────────

    private static string MediaDietFilePath =>
        Path.Combine(LinuxStoragePaths.CacheDir, $"media_diet_{DateTime.Now:yyyy-MM}.json");

    public MediaDietState GetMediaDiet()
    {
        lock (_dietLock)
        {
            var currentMonth = DateTime.Now.ToString("yyyy-MM");
            if (_dietCache != null && _dietCache.PeriodMonth == currentMonth)
                return _dietCache;

            try
            {
                var path = MediaDietFilePath;
                if (File.Exists(path))
                {
                    var loaded = JsonSerializer.Deserialize<MediaDietState>(File.ReadAllText(path));
                    if (loaded != null && loaded.PeriodMonth == currentMonth)
                    {
                        _dietCache = loaded;
                        return loaded;
                    }
                }
            }
            catch { }

            _dietCache = new MediaDietState { PeriodMonth = currentMonth };
            return _dietCache;
        }
    }

    public void RecordArticleRead(RssItem item, MediaOutletProfile? outlet, bool isBlindspot)
    {
        var key = StoryClusterEngine.NormalizeArticleUrl(item.Link);
        if (string.IsNullOrEmpty(key)) return;

        lock (_dietLock)
        {
            var state = GetMediaDiet();
            if (!state.ReadUrls.Add(key)) return;

            if (outlet != null)
            {
                switch (outlet.Bias.MacroSide())
                {
                    case "left": state.LeftCount++; break;
                    case "center": state.CenterCount++; break;
                    case "right": state.RightCount++; break;
                    default:
                        if (outlet.Bias == MediaBias.Independent) state.IndependentCount++;
                        break;
                }
                if (outlet.Factuality is FactualityTier.VeryHigh or FactualityTier.High)
                    state.HighFactualityCount++;
                if (outlet.OwnershipType is OwnershipCategory.IndependentCreator or OwnershipCategory.NonprofitTrust or OwnershipCategory.PublicMedia)
                    state.IndependentOwnerCount++;
            }
            if (isBlindspot) state.BlindspotReads++;

            SaveMediaDietLocked(state);
        }
    }

    public void ResetMediaDiet()
    {
        lock (_dietLock)
        {
            _dietCache = new MediaDietState { PeriodMonth = DateTime.Now.ToString("yyyy-MM") };
            SaveMediaDietLocked(_dietCache);
        }
    }

    private static void SaveMediaDietLocked(MediaDietState state)
    {
        try
        {
            LinuxStoragePaths.EnsureDirectories();
            File.WriteAllText(MediaDietFilePath, JsonSerializer.Serialize(state, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }

    // ── Orbit Lens Cross-Spectrum Discovery & Synthesis ───────────────────────

    public async Task<List<RssItem>> ExpandSpectrumForQueryAsync(string query, CancellationToken ct = default)
    {
        var results = new List<RssItem>();
        if (string.IsNullOrWhiteSpace(query)) return results;

        try
        {
            var rssUrl = $"https://news.google.com/rss/search?q={Uri.EscapeDataString(query.Trim())}&hl=en-US&gl=US&ceid=US:en";
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(10));
            using var req = new HttpRequestMessage(HttpMethod.Get, rssUrl);
            req.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (X11; Linux x86_64) AppleWebKit/537.36");
            using var resp = await _http.SendAsync(req, cts.Token).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) return results;

            var xml = await resp.Content.ReadAsStringAsync(cts.Token).ConfigureAwait(false);
            var doc = XDocument.Parse(xml);
            foreach (var el in doc.Descendants("item").Take(18))
            {
                var title = el.Element("title")?.Value?.Trim() ?? "";
                var link = el.Element("link")?.Value?.Trim() ?? "";
                var sourceName = el.Element("source")?.Value?.Trim() ?? "";
                var sourceUrl = el.Element("source")?.Attribute("url")?.Value?.Trim();
                var pubDateRaw = el.Element("pubDate")?.Value;
                DateTime.TryParse(pubDateRaw, out var pubDate);
                var desc = StripTags(el.Element("description")?.Value ?? "");

                // Strip " - Source Name" suffix from Google News titles
                if (!string.IsNullOrEmpty(sourceName) && title.EndsWith($" - {sourceName}", StringComparison.OrdinalIgnoreCase))
                    title = title[..^(sourceName.Length + 3)].Trim();

                if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(link)) continue;
                results.Add(new RssItem
                {
                    Title = WebUtility.HtmlDecode(title),
                    Link = link,
                    Description = desc,
                    PublishDate = pubDate == default ? DateTime.Now : pubDate,
                    PublicationName = string.IsNullOrWhiteSpace(sourceName) ? "Web Source" : sourceName,
                    PublicationIconUrl = !string.IsNullOrWhiteSpace(sourceUrl)
                        ? $"https://www.google.com/s2/favicons?domain={Uri.EscapeDataString(PrismSearchEngineHelper.ExtractCleanDomain(sourceUrl))}&sz=64"
                        : null
                });
            }
        }
        catch (OperationCanceledException) { throw; }
        catch { }

        return results;
    }

    public SpectrumSynthesis SynthesizeCluster(StoryCluster cluster)
    {
        var sharedFacts = new List<string>();
        if (cluster.SharedEntities.Count > 0)
            sharedFacts.Add($"Key entities across {cluster.UniqueOutletCount} outlets: {string.Join(", ", cluster.SharedEntities.Take(6))}.");

        var wordFreq = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var skip = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "the", "and", "for", "that", "with", "from", "this", "have", "will", "after", "over",
            "says", "said", "into", "about", "more", "than", "their", "been", "were", "care",
            "pentru", "dupa", "este", "sunt", "fost", "acest", "aceasta", "peste"
        };
        foreach (var c in cluster.Coverage)
        {
            var words = Regex.Matches($"{c.Article.Title}", @"\b[\p{L}\d]{4,}\b")
                .Select(m => m.Value).Distinct(StringComparer.OrdinalIgnoreCase);
            foreach (var w in words)
                if (!skip.Contains(w)) wordFreq[w] = wordFreq.TryGetValue(w, out var n) ? n + 1 : 1;
        }
        var overlap = wordFreq.Where(kv => kv.Value >= 2).OrderByDescending(kv => kv.Value).Take(6).Select(kv => kv.Key).ToList();
        if (overlap.Count > 0)
            sharedFacts.Add($"Consensus topic anchors: {string.Join(" · ", overlap)}.");

        if (cluster.Distribution.RatedSpectrumTotal > 0)
            sharedFacts.Add($"Coverage split: Left {cluster.Distribution.LeftPercent}% · Center {cluster.Distribution.CenterPercent}% · Right {cluster.Distribution.RightPercent}%.");
        if (cluster.Blindspot.HasValue)
            sharedFacts.Add(cluster.Blindspot.Value.Explanation());

        var angles = new List<(string Outlet, string BiasLabel, string Angle, string ColorHex)>();
        foreach (var cov in cluster.Coverage.OrderBy(c => c.Outlet.Bias.SortOrder()).Take(6))
        {
            var biasHex = cov.Outlet.Bias.MacroSide() switch
            {
                "left" => "#3B82F6",
                "center" => "#A855F7",
                "right" => "#EF4444",
                _ => cov.Outlet.Bias == MediaBias.Independent ? "#10B981" : "#64748B"
            };
            angles.Add((cov.Outlet.DisplayName, cov.Outlet.Bias.DisplayLabel(), cov.Article.Title, biasHex));
        }

        return new SpectrumSynthesis(sharedFacts, angles);
    }

    // ── AngleSharp DOM Extraction & Sanitization Internals ────────────────────

    private async Task<string> ResolveCanonicalUrlAsync(string url, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(url)) return url;
        if (!url.Contains("news.google.com/rss/articles", StringComparison.OrdinalIgnoreCase)
            && !url.Contains("news.google.com/articles", StringComparison.OrdinalIgnoreCase))
            return url;

        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(3.5));
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (X11; Linux x86_64) AppleWebKit/537.36");
            using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cts.Token).ConfigureAwait(false);
            var finalUri = resp.RequestMessage?.RequestUri?.ToString();
            if (!string.IsNullOrEmpty(finalUri) && !finalUri.Contains("news.google.com", StringComparison.OrdinalIgnoreCase))
                return finalUri;
        }
        catch { }
        return url;
    }

    private static string? ExtractBestContainerHtml(IHtmlDocument doc)
    {
        // Strip heavy noise elements from a live clone
        foreach (var sel in NoiseSelectors)
        {
            foreach (var node in doc.QuerySelectorAll(sel).ToList())
                node.Remove();
        }

        foreach (var el in doc.QuerySelectorAll("div, section").ToList())
        {
            var sig = $"{el.GetAttribute("class")} {el.GetAttribute("id")}".ToLowerInvariant();
            if (sig.Length > 1 && JunkClassKeywords.Any(k => sig.Contains(k, StringComparison.Ordinal)))
            {
                // Avoid deleting the outer page wrapper if it contains <article>
                if (el.QuerySelector("article") == null)
                    el.Remove();
            }
        }

        // BBC News data-component="text-block" fast path
        var bbcBlocks = doc.QuerySelectorAll("[data-component='text-block']").ToList();
        if (bbcBlocks.Count >= 3)
        {
            var bbcSb = new StringBuilder();
            foreach (var blk in bbcBlocks)
                bbcSb.Append(blk.InnerHtml).Append('\n');
            if (StripTags(bbcSb.ToString()).Length >= 240)
                return bbcSb.ToString();
        }

        var candidates = new List<(IElement El, int Bonus)>();
        foreach (var a in doc.QuerySelectorAll("article")) candidates.Add((a, 500));
        foreach (var m in doc.QuerySelectorAll("main")) candidates.Add((m, 250));
        foreach (var d in doc.QuerySelectorAll("div, section"))
        {
            var sig = $"{d.GetAttribute("class")} {d.GetAttribute("id")} {d.GetAttribute("itemprop")}".ToLowerInvariant();
            if (sig.Contains("articlebody", StringComparison.Ordinal))
                candidates.Add((d, 1500));
            else if (SemanticCandidateKeywords.Any(k => sig.Contains(k, StringComparison.Ordinal)))
                candidates.Add((d, 400));
        }

        string? bestHtml = null;
        int bestScore = 0;
        foreach (var (el, bonus) in candidates)
        {
            var text = (el.TextContent ?? "").Trim();
            int textLen = text.Length;
            int pCount = el.QuerySelectorAll("p").Length;
            if (textLen < 120 && pCount < 2) continue;

            int linkLen = el.QuerySelectorAll("a").Sum(a => (a.TextContent ?? "").Length);
            double linkRatio = textLen > 0 ? (double)linkLen / textLen : 0;
            int commas = text.Count(c => c == ',');
            int penalty = linkRatio > 0.35 ? (int)(textLen * linkRatio * 0.9) : 0;
            int score = textLen + (pCount * 60) + (commas * 5) + bonus - penalty;

            if (score > bestScore)
            {
                bestScore = score;
                bestHtml = el.InnerHtml;
            }
        }

        if (!string.IsNullOrWhiteSpace(bestHtml))
            return bestHtml;

        // Paragraph aggregation fallback
        var sb = new StringBuilder();
        foreach (var p in doc.QuerySelectorAll("p"))
        {
            var t = (p.TextContent ?? "").Trim();
            if (t.Length >= 30 && !IsJunkBoilerplate(t))
                sb.Append(p.OuterHtml).Append('\n');
        }
        return sb.Length > 0 ? sb.ToString() : null;
    }

    public (string CleanHtml, List<ArticleBlock> Blocks) SanitizeRichHtmlAndBlocks(string rawHtml, string? baseUrl, string? heroImageUrl)
    {
        if (string.IsNullOrWhiteSpace(rawHtml)) return ("", []);

        Uri.TryCreate(baseUrl, UriKind.Absolute, out var baseUri);
        var doc = HtmlParser.ParseDocument($"<div id='__root'>{rawHtml}</div>");
        var root = doc.GetElementById("__root");
        if (root == null) return ("", []);

        // Remove noise nodes
        foreach (var sel in NoiseSelectors)
            foreach (var n in root.QuerySelectorAll(sel).ToList())
                n.Remove();

        foreach (var el in root.QuerySelectorAll("iframe, object, embed").ToList())
            el.Remove();

        string heroFile = ExtractFilenameKey(heroImageUrl);
        bool heroDedupDone = false;

        // Clean attributes, resolve URLs, strip trackers, deduplicate hero image
        foreach (var el in root.QuerySelectorAll("*").ToList())
        {
            if (el.Parent == null) continue;
            var tag = el.TagName.ToLowerInvariant();

            if (!AllowedTags.Contains(tag))
            {
                // Unwrap unknown containers keeping their readable child content
                var parent = el.Parent;
                if (parent != null)
                {
                    while (el.FirstChild != null)
                        parent.InsertBefore(el.FirstChild, el);
                    el.Remove();
                }
                continue;
            }

            if (tag == "img")
            {
                var src = ResolveBestImgSrc(el, baseUri);
                if (string.IsNullOrWhiteSpace(src) || IsTrackingUrl(src))
                {
                    el.Remove();
                    continue;
                }
                if (!heroDedupDone && !string.IsNullOrEmpty(heroFile))
                {
                    var key = ExtractFilenameKey(src);
                    if (!string.IsNullOrEmpty(key) && string.Equals(key, heroFile, StringComparison.OrdinalIgnoreCase))
                    {
                        heroDedupDone = true;
                        el.Remove();
                        continue;
                    }
                }
                heroDedupDone = true;
                StripAttributes(el, keepHref: false, keepSrc: false);
                el.SetAttribute("src", OptimizeImageUrl(src) ?? src);
                el.SetAttribute("alt", el.GetAttribute("alt") ?? "");
                continue;
            }

            if (tag == "a")
            {
                var href = el.GetAttribute("href")?.Trim();
                string? resolvedHref = null;
                if (!string.IsNullOrWhiteSpace(href) && !href.StartsWith("javascript:", StringComparison.OrdinalIgnoreCase))
                {
                    if (Uri.TryCreate(href, UriKind.Absolute, out var abs)) resolvedHref = abs.ToString();
                    else if (baseUri != null && Uri.TryCreate(baseUri, href, out var rel)) resolvedHref = rel.ToString();
                }
                var keptClass = FilterAllowedClasses(el.GetAttribute("class"));
                StripAttributes(el, keepHref: false, keepSrc: false);
                if (!string.IsNullOrEmpty(resolvedHref)) el.SetAttribute("href", resolvedHref);
                if (!string.IsNullOrEmpty(keptClass)) el.SetAttribute("class", keptClass);
                continue;
            }

            if (tag is "p" or "li")
            {
                var t = (el.TextContent ?? "").Trim();
                if (t.Length > 0 && IsJunkBoilerplate(t))
                {
                    el.Remove();
                    continue;
                }
            }

            var semanticClass = FilterAllowedClasses(el.GetAttribute("class"));
            StripAttributes(el, keepHref: false, keepSrc: false);
            if (!string.IsNullOrEmpty(semanticClass)) el.SetAttribute("class", semanticClass);
        }

        // Remove any leading short-link breadcrumb list (e.g. HOME / Știri / Actualitate / Title)
        foreach (var listEl in root.QuerySelectorAll("ul, ol").ToList())
        {
            var items = listEl.QuerySelectorAll("li").ToList();
            if (items.Count >= 2 && items.Count <= 7)
            {
                var allText = (listEl.TextContent ?? "").Trim();
                int linkLen = listEl.QuerySelectorAll("a").Sum(a => (a.TextContent ?? "").Length);
                double linkRatio = allText.Length > 0 ? (double)linkLen / allText.Length : 0;
                bool startsWithHome = items[0].TextContent?.Trim() is "HOME" or "Home" or "Acasă" or "ACASĂ" or "Știri" or "Stiri";
                if (startsWithHome || (linkRatio >= 0.72 && allText.Length < 220))
                    listEl.Remove();
            }
        }

        // Remove empty wrappers (2 passes)
        for (int pass = 0; pass < 2; pass++)
        {
            foreach (var el in root.QuerySelectorAll("figure, p, div, section, a, span").ToList())
            {
                if (el.QuerySelector("img, hr, br, table") == null && string.IsNullOrWhiteSpace(el.TextContent))
                    el.Remove();
            }
        }

        // Build structured fallback blocks directly from the sanitized DOM
        var blocks = ExtractBlocksFromDom(root);
        return (root.InnerHtml.Trim(), blocks);
    }

    private static List<ArticleBlock> ExtractBlocksFromDom(IElement root)
    {
        var blocks = new List<ArticleBlock>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void Walk(INode node)
        {
            if (node is not IElement el) return;
            var tag = el.TagName.ToLowerInvariant();
            switch (tag)
            {
                case "figure":
                    var img = el.QuerySelector("img");
                    var src = img?.GetAttribute("src");
                    var cap = el.QuerySelector("figcaption")?.TextContent?.Trim();
                    if (!string.IsNullOrWhiteSpace(src))
                        blocks.Add(new ArticleBlock(ArticleBlockKind.Image, "", src, string.IsNullOrWhiteSpace(cap) ? null : cap));
                    return;
                case "img":
                    var isrc = el.GetAttribute("src");
                    if (!string.IsNullOrWhiteSpace(isrc))
                        blocks.Add(new ArticleBlock(ArticleBlockKind.Image, "", isrc));
                    return;
                case "h1":
                case "h2":
                    AddTextBlock(ArticleBlockKind.Heading2, el.TextContent);
                    return;
                case "h3":
                case "h4":
                case "h5":
                    AddTextBlock(ArticleBlockKind.Heading3, el.TextContent);
                    return;
                case "blockquote":
                    AddTextBlock(ArticleBlockKind.Blockquote, el.TextContent);
                    return;
                case "pre":
                    var code = (el.TextContent ?? "").Trim();
                    if (code.Length >= 3) blocks.Add(new ArticleBlock(ArticleBlockKind.CodeBlock, code));
                    return;
                case "li":
                    AddTextBlock(ArticleBlockKind.ListItem, el.TextContent);
                    return;
                case "p":
                    foreach (var inlineImg in el.QuerySelectorAll("img"))
                    {
                        var us = inlineImg.GetAttribute("src");
                        if (!string.IsNullOrWhiteSpace(us))
                            blocks.Add(new ArticleBlock(ArticleBlockKind.Image, "", us));
                    }
                    AddTextBlock(ArticleBlockKind.Paragraph, el.TextContent);
                    return;
                case "hr":
                    if (blocks.Count > 0 && blocks[^1].Kind != ArticleBlockKind.Divider)
                        blocks.Add(new ArticleBlock(ArticleBlockKind.Divider, ""));
                    return;
                default:
                    foreach (var child in el.Children)
                        Walk(child);
                    return;
            }
        }

        void AddTextBlock(ArticleBlockKind kind, string? raw)
        {
            var t = Regex.Replace(WebUtility.HtmlDecode(raw ?? ""), @"\s+", " ").Trim();
            if (t.Length >= (kind is ArticleBlockKind.Heading2 or ArticleBlockKind.Heading3 ? 2 : 10)
                && !IsJunkBoilerplate(t) && seen.Add(t))
            {
                blocks.Add(new ArticleBlock(kind, t));
            }
        }

        foreach (var child in root.Children)
            Walk(child);

        if (blocks.Count == 0)
        {
            var plain = Regex.Replace(root.TextContent ?? "", @"\s+", " ").Trim();
            if (plain.Length >= 10) blocks.Add(new ArticleBlock(ArticleBlockKind.Paragraph, plain));
        }

        return blocks;
    }

    private static string? ResolveBestImgSrc(IElement img, Uri? baseUri)
    {
        var src = img.GetAttribute("src")?.Trim();
        var dataSrc = img.GetAttribute("data-src")?.Trim() ?? img.GetAttribute("data-lazy-src")?.Trim();
        var srcset = img.GetAttribute("srcset")?.Trim() ?? img.GetAttribute("data-srcset")?.Trim();

        string? pick = null;
        if (!string.IsNullOrWhiteSpace(dataSrc) && (string.IsNullOrWhiteSpace(src) || src.StartsWith("data:", StringComparison.OrdinalIgnoreCase)))
            pick = dataSrc;
        else if (!string.IsNullOrWhiteSpace(src) && !src.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            pick = src;

        if (string.IsNullOrWhiteSpace(pick) && !string.IsNullOrWhiteSpace(srcset))
        {
            var candidates = srcset.Split(',')
                .Select(s => s.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries)[0])
                .Where(s => s.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (candidates.Count > 0) pick = candidates[^1];
        }

        if (string.IsNullOrWhiteSpace(pick)) return null;
        pick = WebUtility.HtmlDecode(pick);
        if (Uri.TryCreate(pick, UriKind.Absolute, out var abs)) return abs.ToString();
        if (baseUri != null && Uri.TryCreate(baseUri, pick, out var rel)) return rel.ToString();
        return null;
    }

    private static void StripAttributes(IElement el, bool keepHref, bool keepSrc)
    {
        foreach (var attr in el.Attributes.ToList())
        {
            if (keepHref && attr.Name.Equals("href", StringComparison.OrdinalIgnoreCase)) continue;
            if (keepSrc && attr.Name.Equals("src", StringComparison.OrdinalIgnoreCase)) continue;
            el.RemoveAttribute(attr.Name);
        }
    }

    private static string? FilterAllowedClasses(string? rawClass)
    {
        if (string.IsNullOrWhiteSpace(rawClass)) return null;
        var keep = rawClass.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(c => AllowedSemanticClasses.Contains(c))
            .ToList();
        return keep.Count > 0 ? string.Join(" ", keep) : null;
    }

    private async Task<string?> FetchHtmlAsync(string url, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(7));
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (X11; Linux x86_64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36");
        req.Headers.TryAddWithoutValidation("Accept", "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8");
        req.Headers.TryAddWithoutValidation("Accept-Language", "ro-RO,ro;q=0.9,en-US;q=0.8,en;q=0.7");
        using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseContentRead, cts.Token).ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode) return null;

        var bytes = await resp.Content.ReadAsByteArrayAsync(cts.Token).ConfigureAwait(false);
        if (bytes.Length == 0) return null;

        var charset = resp.Content.Headers.ContentType?.CharSet?.Trim('"', '\'', ' ');
        if (string.IsNullOrWhiteSpace(charset))
        {
            var head = Encoding.ASCII.GetString(bytes, 0, Math.Min(bytes.Length, 4096));
            var m = Regex.Match(head, @"charset\s*=\s*[""']?([a-zA-Z0-9\-_]+)", RegexOptions.IgnoreCase);
            if (m.Success) charset = m.Groups[1].Value;
        }

        if (!string.IsNullOrWhiteSpace(charset) && !charset.Equals("utf-8", StringComparison.OrdinalIgnoreCase) && !charset.Equals("utf8", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                return Encoding.GetEncoding(charset).GetString(bytes);
            }
            catch
            {
                if (charset.Contains("8859-1", StringComparison.OrdinalIgnoreCase) || charset.Contains("latin1", StringComparison.OrdinalIgnoreCase))
                    return Encoding.Latin1.GetString(bytes);
            }
        }

        var utf8 = Encoding.UTF8.GetString(bytes);
        if (utf8.Count(c => c == '\uFFFD') > 6)
            return Encoding.Latin1.GetString(bytes);
        return utf8;
    }

    private sealed record JsonLdExtraction(string Body, string? Headline, string? Author, string? ImageUrl);

    private static JsonLdExtraction? TryExtractJsonLdBody(IHtmlDocument doc)
    {
        foreach (var script in doc.QuerySelectorAll("script[type='application/ld+json']"))
        {
            try
            {
                var raw = script.TextContent?.Trim() ?? "";
                if (!raw.Contains("articleBody", StringComparison.OrdinalIgnoreCase)) continue;
                using var json = JsonDocument.Parse(raw);
                var hit = FindJsonLdArticle(json.RootElement);
                if (hit != null) return hit;
            }
            catch { }
        }
        return null;
    }

    private static JsonLdExtraction? FindJsonLdArticle(JsonElement el)
    {
        if (el.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in el.EnumerateArray())
            {
                var r = FindJsonLdArticle(item);
                if (r != null) return r;
            }
            return null;
        }
        if (el.ValueKind != JsonValueKind.Object) return null;

        if (el.TryGetProperty("articleBody", out var bodyEl) && bodyEl.ValueKind == JsonValueKind.String)
        {
            var body = bodyEl.GetString() ?? "";
            if (body.Length >= 250)
            {
                string? headline = el.TryGetProperty("headline", out var hl) && hl.ValueKind == JsonValueKind.String ? hl.GetString() : null;
                string? author = null;
                if (el.TryGetProperty("author", out var au))
                {
                    if (au.ValueKind == JsonValueKind.Object && au.TryGetProperty("name", out var nm)) author = nm.GetString();
                    else if (au.ValueKind == JsonValueKind.Array && au.GetArrayLength() > 0 && au[0].TryGetProperty("name", out var nm0)) author = nm0.GetString();
                    else if (au.ValueKind == JsonValueKind.String) author = au.GetString();
                }
                string? img = null;
                if (el.TryGetProperty("image", out var im))
                {
                    if (im.ValueKind == JsonValueKind.String) img = im.GetString();
                    else if (im.ValueKind == JsonValueKind.Object && im.TryGetProperty("url", out var iu)) img = iu.GetString();
                    else if (im.ValueKind == JsonValueKind.Array && im.GetArrayLength() > 0 && im[0].ValueKind == JsonValueKind.String) img = im[0].GetString();
                }
                return new JsonLdExtraction(body, headline, author, img);
            }
        }
        if (el.TryGetProperty("@graph", out var graph))
            return FindJsonLdArticle(graph);
        return null;
    }

    private static string? GetMeta(IHtmlDocument doc, string nameOrProp)
    {
        var el = doc.QuerySelector($"meta[property='{nameOrProp}'], meta[name='{nameOrProp}']");
        var val = el?.GetAttribute("content")?.Trim();
        return string.IsNullOrWhiteSpace(val) ? null : WebUtility.HtmlDecode(val);
    }

    private static bool IsTrackingUrl(string url) =>
        url.Contains("medium.com/_/stat", StringComparison.OrdinalIgnoreCase)
        || url.Contains("substack.com/o/", StringComparison.OrdinalIgnoreCase)
        || url.Contains("eotrx.substackcdn.com", StringComparison.OrdinalIgnoreCase)
        || url.StartsWith("data:", StringComparison.OrdinalIgnoreCase);

    public static bool IsMediumTeaser(string content)
    {
        var lower = content.ToLowerInvariant();
        return lower.Contains("continue reading on")
               || lower.Contains("medium-feed-link")
               || lower.Contains("member-only")
               || lower.Contains("made this story available to medium members");
    }

    public static bool IsSubstackTeaser(string content)
    {
        var lower = content.ToLowerInvariant();
        return lower.Contains("this post is for paid subscribers")
               || lower.Contains("this post is for subscribers")
               || lower.Contains("subscribe to continue reading")
               || lower.Contains("subscribe to unlock")
               || (lower.Contains("read more") && content.Length < 2500 && lower.Contains("substack.com/p/"));
    }

    private static string StripMediumNoise(string html)
    {
        var c = Regex.Replace(html, @"<img[^>]*medium\.com/_/stat[^>]*>", "", RegexOptions.IgnoreCase);
        c = Regex.Replace(c, @"<div[^>]*>\s*Get [^<]{1,80}stories in[^<]{0,40}inbox[\s\S]{0,400}?</div>", "", RegexOptions.IgnoreCase);
        return c;
    }

    private static string StripSubstackNoise(string html)
    {
        var c = Regex.Replace(html, @"<img[^>]+(?:substack\.com/o/|eotrx\.substackcdn\.com)[^>]*>", "", RegexOptions.IgnoreCase);
        c = Regex.Replace(c, @"(https://substackcdn\.com/image/fetch/[^""'\s>]*?)w_(?:1\d\d|2\d\d|3\d\d|4\d\d|5\d\d|6\d\d|7\d\d|8\d\d)\b", "${1}w_1200", RegexOptions.IgnoreCase);
        return c;
    }

    public static string? OptimizeImageUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return url;
        var u = url.Trim();
        if (u.Contains("substackcdn.com", StringComparison.OrdinalIgnoreCase) || u.Contains("substack-post-media", StringComparison.OrdinalIgnoreCase))
            u = Regex.Replace(u, @"w_\d+", "w_1200");
        if (u.Contains("miro.medium.com", StringComparison.OrdinalIgnoreCase))
            u = Regex.Replace(u, @"v2/resize:[^/]+(/format:[^/]+)?", "v2/resize:fit:1000");
        return u;
    }

    private static bool IsJunkBoilerplate(string text)
    {
        var l = text.ToLowerInvariant();
        return l.Contains("all rights reserved")
               || l.Contains("accept cookies")
               || l.Contains("acceptă cookie")
               || l.Contains("cookie policy")
               || l.Contains("subscribe to our newsletter")
               || l.Contains("urmărește-ne")
               || l.Contains("urmareste-ne")
               || l.Contains("abonează-te la newsletter")
               || l.StartsWith("advertisement")
               || l.StartsWith("citește și")
               || l.StartsWith("citeste si")
               || l.StartsWith("citește mai mult")
               || l.StartsWith("vezi și")
               || l.StartsWith("sursa foto:")
               || l.StartsWith("foto:")
               || l.Equals("distribuie")
               || l.Equals("comentează");
    }

    public static string StripTags(string html)
    {
        if (string.IsNullOrWhiteSpace(html)) return "";
        var decoded = WebUtility.HtmlDecode(Regex.Replace(html, "<[^>]+>", " "));
        // Handle double-encoded HTML entities commonly seen in RSS feeds
        if (decoded.Contains('&'))
            decoded = WebUtility.HtmlDecode(decoded);
        return Regex.Replace(decoded, @"\s+", " ").Trim();
    }

    public static string CleanHeadlineOrSummary(string? raw, string? duplicateTitle = null)
    {
        var cleaned = StripTags(raw ?? "");
        if (string.IsNullOrWhiteSpace(cleaned)) return "";
        if (!string.IsNullOrWhiteSpace(duplicateTitle))
        {
            var normTitle = StripTags(duplicateTitle).TrimEnd('.', '…', ' ');
            if (cleaned.StartsWith(normTitle, StringComparison.OrdinalIgnoreCase) && cleaned.Length <= normTitle.Length + 18)
                return "";
        }
        return cleaned;
    }

    private static void RemoveDuplicateTitleParagraph(List<ArticleBlock> blocks, string? title)
    {
        if (blocks.Count == 0 || string.IsNullOrWhiteSpace(title)) return;
        var normT = StripTags(title).Trim().TrimEnd('.', '!', '?');
        if (normT.Length < 12) return;
        if (blocks[0].Kind is ArticleBlockKind.Heading2 or ArticleBlockKind.Paragraph)
        {
            var normFirst = blocks[0].Text.Trim().TrimEnd('.', '!', '?');
            if (string.Equals(normFirst, normT, StringComparison.OrdinalIgnoreCase))
                blocks.RemoveAt(0);
        }
    }

    private static string? CleanAuthor(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var a = raw.Trim();
        if (a.StartsWith("By ", StringComparison.OrdinalIgnoreCase)) a = a[3..].Trim();
        a = a.TrimEnd(',', '.', '-', '|').Trim();
        if (string.IsNullOrWhiteSpace(a)) return null;
        var lower = a.ToLowerInvariant();
        if (lower.Contains("data actualiz") || lower.Contains("data public") ||
            lower.Contains("actualizat") || lower.Contains("publicat") ||
            lower.Contains("published") || lower.Contains("updated") ||
            lower.Contains("citeste") || lower.Contains("redacția") ||
            Regex.IsMatch(a, @"\b\d{2}\.\d{2}\.\d{4}\b") || Regex.IsMatch(a, @"\b\d{2}:\d{2}\b"))
            return null;
        return a;
    }

    private static string ExtractFilenameKey(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return "";
        var clean = WebUtility.HtmlDecode(url).Split('?')[0].TrimEnd('/');
        var idx = clean.LastIndexOf('/');
        var name = idx >= 0 ? clean[(idx + 1)..] : clean;
        return name.Length >= 10 ? name : "";
    }

    private static string NormalizeUrl(string? url)
    {
        var u = (url ?? "").Trim();
        if (u.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) u = "https://" + u[7..];
        return u;
    }

    private static int CountWords(List<ArticleBlock> blocks) =>
        blocks.Where(b => !string.IsNullOrWhiteSpace(b.Text))
              .Sum(b => b.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length);

    private static ExtractedArticle BuildResult(
        string originalUrl, string canonicalUrl, string? title, string? author, string? pubName,
        string? hero, DateTime date, string method, bool isPreview, string cleanHtml, List<ArticleBlock> blocks) => new()
    {
        Url = originalUrl,
        CanonicalUrl = canonicalUrl,
        Title = string.IsNullOrWhiteSpace(title) ? "(Untitled)" : WebUtility.HtmlDecode(title.Trim()),
        Author = author,
        PublicationName = pubName,
        HeroImageUrl = hero,
        PublishDate = date == default ? DateTime.Now : date,
        ExtractionMethod = method,
        IsPaywalledOrPreview = isPreview,
        WordCount = CountWords(blocks),
        CleanHtmlBody = cleanHtml,
        Blocks = blocks
    };

    private void CacheArticle(string originalUrl, string canonicalUrl, ExtractedArticle article)
    {
        if (!string.IsNullOrEmpty(originalUrl)) _articleCache[originalUrl] = article;
        if (!string.IsNullOrEmpty(canonicalUrl)) _articleCache[canonicalUrl] = article;
    }

    private static string ToHex(Avalonia.Media.Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";
}
