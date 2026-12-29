using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Avalonia.Media.Imaging;
using Daily.Models;
using Daily.Services;

namespace Daily.Linux.Services;

public enum ArticleBlockKind { Heading2, Heading3, Paragraph, Blockquote, ListItem, CodeBlock, Image, Divider }

public sealed record ArticleBlock(ArticleBlockKind Kind, string Text, string? ImageUrl = null, string? Caption = null);

public sealed class ExtractedArticle
{
    public string Url { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string? Author { get; init; }
    public string? HeroImageUrl { get; init; }
    public DateTime PublishDate { get; init; }
    public string ExtractionMethod { get; init; } = "Preview";
    public bool IsPaywalledOrPreview { get; init; }
    public int WordCount { get; init; }
    public int ReadingMinutes => Math.Max(1, (int)Math.Ceiling(WordCount / 220.0));
    public List<ArticleBlock> Blocks { get; init; } = [];
}

/// <summary>
/// macOS-parity distraction-free full-article extractor, structured HTML block parser,
/// and bounded async image loader for Daily.Linux News Studio.
/// Mirrors DailyCore/Sources/DailyCore/Services/ArticleExtractor.swift:
/// - In-memory article cache (<1ms revisit) + bounded Bitmap cache (max 60 images).
/// - Medium & Substack teaser detection + noise/tracking-pixel stripping + w_1200 upgrade.
/// - Multi-layer extraction: RSS Full → SmartReader (Politico/dedup) → JSON-LD articleBody → Semantic HTML container.
/// - Preserves real paragraph breaks, headings, blockquotes, lists, code blocks, inline images & captions.
/// </summary>
public sealed class LinuxArticleReaderService
{
    private const int MaxCachedImages = 60;
    private readonly IRssFeedService _rss;
    private readonly HttpClient _http;
    private readonly ConcurrentDictionary<string, ExtractedArticle> _articleCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, Bitmap> _bitmapCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly Queue<string> _bitmapOrder = new();
    private readonly object _bitmapLock = new();

    public LinuxArticleReaderService(IRssFeedService rss, HttpClient http)
    {
        _rss = rss;
        _http = http;
    }

    public async Task<ExtractedArticle> ExtractArticleAsync(RssItem item, CancellationToken ct = default)
    {
        var url = NormalizeUrl(item.Link);
        if (!string.IsNullOrEmpty(url) && _articleCache.TryGetValue(url, out var cached))
            return cached;

        var rawRssContent = item.Content ?? "";
        var rssPlain = StripTags(rawRssContent);
        var isMedium = url.Contains("medium.com", StringComparison.OrdinalIgnoreCase)
                       || (item.PublicationName?.Contains("medium", StringComparison.OrdinalIgnoreCase) == true)
                       || IsMediumTeaser(rawRssContent) || IsMediumTeaser(item.Description ?? "");
        var isSubstack = url.Contains("substack.com", StringComparison.OrdinalIgnoreCase)
                         || rawRssContent.Contains("substackcdn.com", StringComparison.OrdinalIgnoreCase)
                         || rawRssContent.Contains("substack-post-media", StringComparison.OrdinalIgnoreCase);

        // Layer 0: Fast path for full-text RSS feeds (Medium/Substack/blogs/news) when not a teaser
        if (rssPlain.Length >= 360 && !IsMediumTeaser(rawRssContent) && !IsSubstackTeaser(rawRssContent))
        {
            var cleaned = rawRssContent;
            if (isMedium) cleaned = StripMediumNoise(cleaned);
            if (isSubstack) cleaned = StripSubstackNoise(cleaned);

            var blocks = ParseHtmlToBlocks(cleaned, url, item.ImageUrl);
            if (CountWords(blocks) >= 55)
            {
                var fast = BuildResult(url, item.Title, CleanAuthor(item.Author), OptimizeImageUrl(item.ImageUrl), item.PublishDate, "RSS Full", false, blocks);
                CacheArticle(url, fast);
                return fast;
            }
        }

        // Layer 1: Shared SmartReader (+ Politico specialized chunking & hero dedup)
        string? bestHtml = null;
        string? bestTitle = item.Title;
        string? bestAuthor = item.Author;
        string? bestHero = item.ImageUrl;
        DateTime bestDate = item.PublishDate;
        string method = "SmartReader";

        if (!string.IsNullOrEmpty(url) && url.StartsWith("http", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                ct.ThrowIfCancellationRequested();
                var full = await _rss.FetchFullArticleAsync(url).ConfigureAwait(false);
                if (full != null && !string.IsNullOrWhiteSpace(full.Content)
                    && !string.Equals(full.Title, "Error fetching article", StringComparison.OrdinalIgnoreCase))
                {
                    var candidate = isSubstack ? StripSubstackNoise(full.Content) : (isMedium ? StripMediumNoise(full.Content) : full.Content);
                    var plain = StripTags(candidate);
                    if (plain.Length >= 280 && !IsMediumTeaser(candidate) && !IsSubstackTeaser(candidate))
                    {
                        bestHtml = candidate;
                        if (!string.IsNullOrWhiteSpace(full.Title)) bestTitle = full.Title;
                        if (!string.IsNullOrWhiteSpace(full.Author)) bestAuthor = full.Author;
                        if (!string.IsNullOrWhiteSpace(full.ImageUrl)) bestHero = full.ImageUrl;
                        if (full.PublishDate != default) bestDate = full.PublishDate;
                    }
                }
            }
            catch (OperationCanceledException) { throw; }
            catch { }
        }

        // Layer 2 & 3: Direct HTML fetch → JSON-LD articleBody → Semantic container extraction
        if (string.IsNullOrEmpty(bestHtml) && !string.IsNullOrEmpty(url) && url.StartsWith("http", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                var pageHtml = await FetchHtmlAsync(url, ct).ConfigureAwait(false);
                if (!string.IsNullOrWhiteSpace(pageHtml))
                {
                    // Upgrade hero image from og:image if missing
                    if (string.IsNullOrWhiteSpace(bestHero))
                        bestHero = ExtractMetaContent(pageHtml, "og:image") ?? ExtractMetaContent(pageHtml, "twitter:image");

                    if (string.IsNullOrWhiteSpace(bestAuthor))
                        bestAuthor = ExtractMetaContent(pageHtml, "author");

                    // Layer 2: JSON-LD articleBody
                    var jsonLd = TryExtractJsonLdBody(pageHtml);
                    if (jsonLd != null && jsonLd.Body.Length >= 280)
                    {
                        if (!string.IsNullOrWhiteSpace(jsonLd.Headline)) bestTitle = jsonLd.Headline;
                        if (!string.IsNullOrWhiteSpace(jsonLd.Author)) bestAuthor = jsonLd.Author;
                        if (string.IsNullOrWhiteSpace(bestHero) && !string.IsNullOrWhiteSpace(jsonLd.ImageUrl)) bestHero = jsonLd.ImageUrl;
                        var jsonBlocks = jsonLd.Body
                            .Split(["\n\n", "\r\n\r\n"], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                            .Where(p => p.Length > 20)
                            .Select(p => new ArticleBlock(ArticleBlockKind.Paragraph, WebUtility.HtmlDecode(p)))
                            .ToList();
                        if (CountWords(jsonBlocks) >= 50)
                        {
                            var res = BuildResult(url, bestTitle, CleanAuthor(bestAuthor), OptimizeImageUrl(bestHero), bestDate, "JSON-LD", false, jsonBlocks);
                            CacheArticle(url, res);
                            return res;
                        }
                    }

                    // Layer 3: Semantic container extraction (<article>, <main>, CMS classes)
                    var container = ExtractSemanticContainerHtml(pageHtml);
                    if (!string.IsNullOrWhiteSpace(container))
                    {
                        if (isSubstack) container = StripSubstackNoise(container);
                        if (isMedium) container = StripMediumNoise(container);
                        if (StripTags(container).Length >= 260)
                        {
                            bestHtml = container;
                            method = "Semantic HTML";
                        }
                    }
                }
            }
            catch (OperationCanceledException) { throw; }
            catch { }
        }

        // Convert best HTML to native structured blocks
        if (!string.IsNullOrEmpty(bestHtml))
        {
            var blocks = ParseHtmlToBlocks(bestHtml, url, bestHero);
            if (CountWords(blocks) >= 35)
            {
                var isTeaser = IsSubstackTeaser(bestHtml) || IsMediumTeaser(bestHtml);
                var result = BuildResult(url, bestTitle, CleanAuthor(bestAuthor), OptimizeImageUrl(bestHero), bestDate, method, isTeaser, blocks);
                if (!isTeaser) CacheArticle(url, result);
                return result;
            }
        }

        // Fallback: Clean RSS preview card (never raw HTML tags or squashed wall-of-text)
        var fallbackBlocks = new List<ArticleBlock>();
        var previewSource = !string.IsNullOrWhiteSpace(item.Description) ? item.Description : rawRssContent;
        var parsedPreview = ParseHtmlToBlocks(previewSource, url, bestHero);
        if (parsedPreview.Count > 0)
            fallbackBlocks.AddRange(parsedPreview);
        else
        {
            var cleanPreview = StripTags(previewSource);
            if (!string.IsNullOrWhiteSpace(cleanPreview))
                fallbackBlocks.Add(new ArticleBlock(ArticleBlockKind.Paragraph, cleanPreview));
        }

        return BuildResult(url, bestTitle, CleanAuthor(bestAuthor), OptimizeImageUrl(bestHero), bestDate, "Preview / Paywall", true, fallbackBlocks);
    }

    public async Task<Bitmap?> TryFetchBitmapAsync(string? rawUrl, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(rawUrl)) return null;
        var url = OptimizeImageUrl(rawUrl.Trim());
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https")) return null;
        if (url.Contains("medium.com/_/stat", StringComparison.OrdinalIgnoreCase) || url.Contains("substack.com/o/", StringComparison.OrdinalIgnoreCase))
            return null;

        if (_bitmapCache.TryGetValue(url, out var existing))
            return existing;

        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(4));
            using var req = new HttpRequestMessage(HttpMethod.Get, uri);
            req.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (X11; Linux x86_64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36");
            req.Headers.TryAddWithoutValidation("Accept", "image/avif,image/webp,image/png,image/jpeg,*/*;q=0.8");
            using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseContentRead, cts.Token).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) return null;
            var contentType = resp.Content.Headers.ContentType?.MediaType ?? "";
            if (contentType.Contains("svg", StringComparison.OrdinalIgnoreCase) || contentType.Contains("html", StringComparison.OrdinalIgnoreCase))
                return null;
            var bytes = await resp.Content.ReadAsByteArrayAsync(cts.Token).ConfigureAwait(false);
            if (bytes.Length < 400 || bytes.Length > 4_000_000) return null;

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

    public List<ArticleBlock> ParseHtmlToBlocks(string html, string? baseUrl, string? heroImageUrl)
    {
        if (string.IsNullOrWhiteSpace(html)) return [];

        var clean = html;
        // Strip non-content tags completely
        clean = Regex.Replace(clean, @"<(script|style|noscript|svg|iframe|form|nav|aside|footer|button)[^>]*>[\s\S]*?</\1>", "", RegexOptions.IgnoreCase);
        clean = Regex.Replace(clean, @"<!--[\s\S]*?-->", "");
        clean = Regex.Replace(clean, @"</?picture[^>]*>", "", RegexOptions.IgnoreCase);
        clean = Regex.Replace(clean, @"<source[^>]*>", "", RegexOptions.IgnoreCase);

        // Normalize <br> inside paragraphs into newline markers
        clean = Regex.Replace(clean, @"<br\s*/?>", "\n", RegexOptions.IgnoreCase);

        Uri.TryCreate(baseUrl, UriKind.Absolute, out var baseUri);
        var heroFile = ExtractFilenameKey(heroImageUrl);
        var heroDedupDone = false;
        var seenText = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var blocks = new List<ArticleBlock>();

        var tokenPattern = @"(<figure[^>]*>[\s\S]*?</figure>)|(<h([1-4])[^>]*>([\s\S]*?)</h\3>)|(<blockquote[^>]*>([\s\S]*?)</blockquote>)|(<pre[^>]*>([\s\S]*?)</pre>)|(<li[^>]*>([\s\S]*?)</li>)|(<p[^>]*>([\s\S]*?)</p>)|(<hr[^>]*>)|(<img[^>]+>)";
        foreach (Match m in Regex.Matches(clean, tokenPattern, RegexOptions.IgnoreCase))
        {
            if (m.Groups[1].Success) // <figure>
            {
                var figHtml = m.Groups[1].Value;
                var imgSrc = ExtractImgSrc(figHtml, baseUri);
                var capMatch = Regex.Match(figHtml, @"<figcaption[^>]*>([\s\S]*?)</figcaption>", RegexOptions.IgnoreCase);
                var caption = capMatch.Success ? NormalizeBlockText(capMatch.Groups[1].Value) : null;
                TryAddImage(blocks, imgSrc, caption, heroFile, ref heroDedupDone);
            }
            else if (m.Groups[2].Success) // <h1..h4>
            {
                var lvl = m.Groups[3].Value;
                var text = NormalizeBlockText(m.Groups[4].Value);
                if (text.Length >= 2 && text.Length <= 240 && seenText.Add(text))
                    blocks.Add(new ArticleBlock(lvl is "1" or "2" ? ArticleBlockKind.Heading2 : ArticleBlockKind.Heading3, text));
            }
            else if (m.Groups[5].Success) // <blockquote>
            {
                var text = NormalizeBlockText(m.Groups[6].Value);
                if (text.Length >= 8 && seenText.Add(text))
                    blocks.Add(new ArticleBlock(ArticleBlockKind.Blockquote, text));
            }
            else if (m.Groups[7].Success) // <pre>
            {
                var code = WebUtility.HtmlDecode(Regex.Replace(m.Groups[8].Value, "<[^>]+>", "")).Trim();
                if (code.Length >= 3)
                    blocks.Add(new ArticleBlock(ArticleBlockKind.CodeBlock, code));
            }
            else if (m.Groups[9].Success) // <li>
            {
                var text = NormalizeBlockText(m.Groups[10].Value);
                if (text.Length >= 4 && !IsJunkBoilerplate(text) && seenText.Add(text))
                    blocks.Add(new ArticleBlock(ArticleBlockKind.ListItem, text));
            }
            else if (m.Groups[11].Success) // <p>
            {
                var pHtml = m.Groups[12].Value;
                // Preserve inline image if a paragraph wraps only/also an img
                foreach (Match im in Regex.Matches(pHtml, @"<img[^>]+>", RegexOptions.IgnoreCase))
                    TryAddImage(blocks, ExtractImgSrc(im.Value, baseUri), null, heroFile, ref heroDedupDone);

                var text = NormalizeBlockText(pHtml);
                if (text.Length >= 15 && !IsJunkBoilerplate(text) && seenText.Add(text))
                    blocks.Add(new ArticleBlock(ArticleBlockKind.Paragraph, text));
            }
            else if (m.Groups[13].Success) // <hr>
            {
                if (blocks.Count > 0 && blocks[^1].Kind != ArticleBlockKind.Divider)
                    blocks.Add(new ArticleBlock(ArticleBlockKind.Divider, ""));
            }
            else if (m.Groups[14].Success) // standalone <img>
            {
                TryAddImage(blocks, ExtractImgSrc(m.Groups[14].Value, baseUri), null, heroFile, ref heroDedupDone);
            }
        }

        // Fallback if content used <div>/<br> instead of <p>
        if (blocks.Count == 0)
        {
            var plain = NormalizeBlockText(clean);
            if (!string.IsNullOrWhiteSpace(plain))
            {
                foreach (var chunk in plain.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    if (chunk.Length >= 12 && !IsJunkBoilerplate(chunk))
                        blocks.Add(new ArticleBlock(ArticleBlockKind.Paragraph, chunk));
                }
            }
        }

        return blocks;
    }

    private static void TryAddImage(List<ArticleBlock> blocks, string? imgUrl, string? caption, string heroFile, ref bool heroDedupDone)
    {
        if (string.IsNullOrWhiteSpace(imgUrl)) return;
        if (imgUrl.Contains("medium.com/_/stat", StringComparison.OrdinalIgnoreCase)
            || imgUrl.Contains("substack.com/o/", StringComparison.OrdinalIgnoreCase)
            || imgUrl.Contains("eotrx.substackcdn.com", StringComparison.OrdinalIgnoreCase)
            || imgUrl.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            return;

        if (!heroDedupDone && !string.IsNullOrEmpty(heroFile))
        {
            var file = ExtractFilenameKey(imgUrl);
            if (!string.IsNullOrEmpty(file) && string.Equals(file, heroFile, StringComparison.OrdinalIgnoreCase))
            {
                heroDedupDone = true;
                return;
            }
        }
        heroDedupDone = true; // only dedup against the very first image
        blocks.Add(new ArticleBlock(ArticleBlockKind.Image, "", OptimizeImageUrl(imgUrl), caption));
    }

    private async Task<string?> FetchHtmlAsync(string url, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(10));
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (X11; Linux x86_64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36");
        req.Headers.TryAddWithoutValidation("Accept", "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8");
        req.Headers.TryAddWithoutValidation("Accept-Language", "ro-RO,ro;q=0.9,en-US;q=0.8,en;q=0.7");
        using var resp = await _http.SendAsync(req, cts.Token).ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode) return null;
        return await resp.Content.ReadAsStringAsync(cts.Token).ConfigureAwait(false);
    }

    private sealed record JsonLdExtraction(string Body, string? Headline, string? Author, string? ImageUrl);

    private static JsonLdExtraction? TryExtractJsonLdBody(string html)
    {
        foreach (Match m in Regex.Matches(html, @"<script[^>]*type=[""']application/ld\+json[""'][^>]*>([\s\S]*?)</script>", RegexOptions.IgnoreCase))
        {
            try
            {
                var raw = m.Groups[1].Value.Trim();
                if (!raw.Contains("articleBody", StringComparison.OrdinalIgnoreCase)) continue;
                using var doc = JsonDocument.Parse(raw);
                var hit = FindJsonLdArticle(doc.RootElement);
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

    private static string? ExtractSemanticContainerHtml(string html)
    {
        string[] patterns =
        [
            @"<article[^>]*>([\s\S]*?)</article>",
            @"<div[^>]*class=[""'][^""']*(?:article-body|article__content|post-content|entry-content|story-body|post-body|article-content)[^""']*[""'][^>]*>([\s\S]*?)</div>",
            @"<main[^>]*>([\s\S]*?)</main>"
        ];
        string? best = null;
        int bestLen = 0;
        foreach (var pat in patterns)
        {
            foreach (Match m in Regex.Matches(html, pat, RegexOptions.IgnoreCase))
            {
                var candidate = m.Groups[1].Value;
                var len = StripTags(candidate).Length;
                if (len > bestLen)
                {
                    bestLen = len;
                    best = candidate;
                }
            }
            if (bestLen >= 600) break;
        }
        return best;
    }

    private static string? ExtractMetaContent(string html, string nameOrProp)
    {
        var m = Regex.Match(html, $@"<meta[^>]+(?:property|name)=[""']{Regex.Escape(nameOrProp)}[""'][^>]+content=[""']([^""']+)[""']", RegexOptions.IgnoreCase);
        if (!m.Success)
            m = Regex.Match(html, $@"<meta[^>]+content=[""']([^""']+)[""'][^>]+(?:property|name)=[""']{Regex.Escape(nameOrProp)}[""']", RegexOptions.IgnoreCase);
        return m.Success ? WebUtility.HtmlDecode(m.Groups[1].Value.Trim()) : null;
    }

    private static string? ExtractImgSrc(string imgHtml, Uri? baseUri)
    {
        // Prefer data-src / data-lazy-src if src is missing or a tiny placeholder
        var src = Regex.Match(imgHtml, @"\bsrc=[""']([^""']+)[""']", RegexOptions.IgnoreCase).Groups[1].Value;
        var dataSrc = Regex.Match(imgHtml, @"\bdata-(?:lazy-)?src=[""']([^""']+)[""']", RegexOptions.IgnoreCase).Groups[1].Value;
        var pick = (!string.IsNullOrWhiteSpace(dataSrc) && (string.IsNullOrWhiteSpace(src) || src.StartsWith("data:", StringComparison.OrdinalIgnoreCase)))
            ? dataSrc : src;
        if (string.IsNullOrWhiteSpace(pick)) return null;
        pick = WebUtility.HtmlDecode(pick.Trim());
        if (Uri.TryCreate(pick, UriKind.Absolute, out var abs)) return abs.ToString();
        if (baseUri != null && Uri.TryCreate(baseUri, pick, out var resolved)) return resolved.ToString();
        return null;
    }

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
        c = Regex.Replace(c, @"<div[^>]*class=[""'][^""']*(?:image-link-expand|subscription-widget|subscribe-widget|post-ufi|post-footer|like-button-container)[^""']*[""'][^>]*>[\s\S]*?</div>", "", RegexOptions.IgnoreCase);
        c = Regex.Replace(c, @"<button[^>]*class=[""'][^""']*(?:restack-image|view-image|icon-container|buttonBase)[^""']*[""'][^>]*>[\s\S]*?</button>", "", RegexOptions.IgnoreCase);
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
               || l.Contains("cookie policy")
               || l.Contains("subscribe to our newsletter")
               || l.Contains("urmărește-ne pe")
               || l.Contains("abonează-te la newsletter")
               || l.StartsWith("advertisement");
    }

    private static string NormalizeBlockText(string html)
    {
        var t = Regex.Replace(html, "<[^>]+>", " ");
        t = WebUtility.HtmlDecode(t);
        t = Regex.Replace(t, @"[ \t\r]+", " ");
        t = Regex.Replace(t, @"\n\s*\n+", "\n");
        return t.Trim();
    }

    private static string StripTags(string html) =>
        string.IsNullOrWhiteSpace(html) ? "" : Regex.Replace(WebUtility.HtmlDecode(Regex.Replace(html, "<[^>]+>", " ")), @"\s+", " ").Trim();

    private static string? CleanAuthor(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var a = raw.Trim();
        if (a.StartsWith("By ", StringComparison.OrdinalIgnoreCase)) a = a[3..].Trim();
        a = a.TrimEnd(',', '.', '-', '|').Trim();
        return string.IsNullOrWhiteSpace(a) ? null : a;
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

    private static ExtractedArticle BuildResult(string url, string? title, string? author, string? hero, DateTime date, string method, bool isPreview, List<ArticleBlock> blocks) => new()
    {
        Url = url,
        Title = string.IsNullOrWhiteSpace(title) ? "(Untitled)" : WebUtility.HtmlDecode(title.Trim()),
        Author = author,
        HeroImageUrl = hero,
        PublishDate = date == default ? DateTime.Now : date,
        ExtractionMethod = method,
        IsPaywalledOrPreview = isPreview,
        WordCount = CountWords(blocks),
        Blocks = blocks
    };

    private void CacheArticle(string url, ExtractedArticle article)
    {
        if (string.IsNullOrEmpty(url)) return;
        _articleCache[url] = article;
    }
}
