using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Daily.Models;

namespace Daily.Services
{
    /// <summary>
    /// Thread-safe, zero-egress local registry of 200+ international, European, and Romanian media outlets,
    /// backed by embedded media_intelligence_seed.json with optional 24h delta watermark merge from Supabase.
    /// </summary>
    public sealed class MediaIntelligenceRegistry
    {
        public static MediaIntelligenceRegistry Shared { get; } = new MediaIntelligenceRegistry();

        private static readonly HashSet<string> AggregatorHosts = new(StringComparer.OrdinalIgnoreCase)
        {
            "news.google.com", "google.com", "bing.com", "msn.com",
            "feedly.com", "cloud.feedly.com", "feedburner.com", "feeds.feedburner.com",
            "apple.news", "flipboard.com", "smartnews.com"
        };

        private readonly object _syncRoot = new();
        private readonly Dictionary<string, MediaOutletProfile> _byDomain = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, MediaOutletProfile> _byNormalizedName = new(StringComparer.OrdinalIgnoreCase);

        public MediaIntelligenceRegistry()
        {
            LoadEmbeddedSeedCatalog();
        }

        public int CatalogCount
        {
            get
            {
                lock (_syncRoot) return _byDomain.Count;
            }
        }

        private void LoadEmbeddedSeedCatalog()
        {
            try
            {
                var asm = typeof(MediaIntelligenceRegistry).Assembly;
                Stream? stream = asm.GetManifestResourceStream("media_intelligence_seed.json");
                if (stream == null)
                {
                    var matchName = asm.GetManifestResourceNames()
                        .FirstOrDefault(n => n.EndsWith("media_intelligence_seed.json", StringComparison.OrdinalIgnoreCase));
                    if (matchName != null)
                    {
                        stream = asm.GetManifestResourceStream(matchName);
                    }
                }

                if (stream == null)
                {
                    var fallbackPath = Path.Combine(AppContext.BaseDirectory, "Models", "Resources", "media_intelligence_seed.json");
                    if (File.Exists(fallbackPath))
                    {
                        stream = File.OpenRead(fallbackPath);
                    }
                }

                if (stream == null) return;

                using (stream)
                using (var doc = JsonDocument.Parse(stream))
                {
                    JsonElement arrayEl;
                    if (doc.RootElement.ValueKind == JsonValueKind.Array)
                    {
                        arrayEl = doc.RootElement;
                    }
                    else if (doc.RootElement.ValueKind == JsonValueKind.Object &&
                             doc.RootElement.TryGetProperty("outlets", out var outletsEl) &&
                             outletsEl.ValueKind == JsonValueKind.Array)
                    {
                        arrayEl = outletsEl;
                    }
                    else
                    {
                        return;
                    }

                    lock (_syncRoot)
                    {
                        foreach (var el in arrayEl.EnumerateArray())
                        {
                            try
                            {
                                if (el.ValueKind != JsonValueKind.Object) continue;
                                var rawDomain = ReadJsonString(el, "domain");
                                var domain = NormalizeHost(rawDomain);
                                if (string.IsNullOrEmpty(domain)) continue;

                                var displayName = ReadJsonString(el, "name")
                                    ?? ReadJsonString(el, "displayName")
                                    ?? domain;
                                var countryCode = ReadJsonString(el, "countryCode") ?? "INT";
                                var languageCode = ReadJsonString(el, "languageCode")
                                    ?? (countryCode.Equals("RO", StringComparison.OrdinalIgnoreCase) ? "ro" : "en");
                                var bias = MediaBiasExtensions.Parse(ReadJsonString(el, "bias"));
                                var biasScore = ReadJsonDouble(el, "biasScore") ?? bias switch
                                {
                                    MediaBias.Left => -0.8,
                                    MediaBias.LeanLeft => -0.4,
                                    MediaBias.Center => 0.0,
                                    MediaBias.LeanRight => 0.4,
                                    MediaBias.Right => 0.8,
                                    _ => 0.0
                                };
                                var biasContext = ReadJsonString(el, "biasContext");
                                var factuality = FactualityTierExtensions.Parse(ReadJsonString(el, "factuality"));
                                var rawFactScore = ReadJsonInt(el, "factualityScore");
                                var factualityScore = rawFactScore is > 0 ? rawFactScore.Value : factuality switch
                                {
                                    FactualityTier.VeryHigh => 95,
                                    FactualityTier.High => 85,
                                    FactualityTier.MostlyFactual => 70,
                                    FactualityTier.Low => 25,
                                    _ => 50
                                };
                                var ownerName = ReadJsonString(el, "ownerLabel")
                                    ?? ReadJsonString(el, "ownerName")
                                    ?? "Independent / Unlisted";
                                var ownershipType = OwnershipCategoryExtensions.Parse(ReadJsonString(el, "ownershipType"));
                                var fundingSummary = ReadJsonString(el, "editorialNote")
                                    ?? ReadJsonString(el, "fundingSummary")
                                    ?? string.Empty;

                                var profile = new MediaOutletProfile
                                {
                                    Domain = domain,
                                    DisplayName = displayName,
                                    CountryCode = countryCode,
                                    LanguageCode = languageCode,
                                    Bias = bias,
                                    BiasScore = biasScore,
                                    BiasContext = biasContext,
                                    Factuality = factuality,
                                    FactualityScore = factualityScore,
                                    OwnerName = ownerName,
                                    OwnershipType = ownershipType,
                                    FundingSummary = fundingSummary,
                                    IsVerified = true
                                };

                                _byDomain[domain] = profile;
                                var normName = NormalizePublisherName(displayName);
                                if (!string.IsNullOrEmpty(normName))
                                    _byNormalizedName[normName] = profile;

                                if (el.TryGetProperty("aliases", out var aliasesEl) && aliasesEl.ValueKind == JsonValueKind.Array)
                                {
                                    foreach (var aliasEl in aliasesEl.EnumerateArray())
                                    {
                                        if (aliasEl.ValueKind != JsonValueKind.String) continue;
                                        var alias = aliasEl.GetString()?.Trim();
                                        if (string.IsNullOrEmpty(alias)) continue;

                                        if (alias.Contains('.') && !alias.Contains(' '))
                                        {
                                            var aliasDomain = NormalizeHost(alias);
                                            if (!string.IsNullOrEmpty(aliasDomain))
                                                _byDomain.TryAdd(aliasDomain, profile);
                                        }

                                        var normAlias = NormalizePublisherName(alias);
                                        if (!string.IsNullOrEmpty(normAlias))
                                            _byNormalizedName.TryAdd(normAlias, profile);
                                    }
                                }

                                foreach (var extraProp in new[] { "additionalDomains", "domains" })
                                {
                                    if (el.TryGetProperty(extraProp, out var extraEl) && extraEl.ValueKind == JsonValueKind.Array)
                                    {
                                        foreach (var dEl in extraEl.EnumerateArray())
                                        {
                                            if (dEl.ValueKind != JsonValueKind.String) continue;
                                            var extraDomain = NormalizeHost(dEl.GetString());
                                            if (!string.IsNullOrEmpty(extraDomain))
                                                _byDomain.TryAdd(extraDomain, profile);
                                        }
                                    }
                                }
                            }
                            catch (Exception entryEx)
                            {
                                System.Diagnostics.Debug.WriteLine($"[MediaIntelligenceRegistry] Skipped entry: {entryEx.Message}");
                            }
                        }

                        Console.WriteLine($"[MediaIntelligenceRegistry] Loaded {_byDomain.Count} domains / {_byNormalizedName.Count} names from seed catalog.");
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[MediaIntelligenceRegistry] Seed load error: {ex.Message}");
                Console.WriteLine($"[MediaIntelligenceRegistry] Seed load error: {ex.Message}");
            }
        }

        private static string? ReadJsonString(JsonElement el, string prop)
        {
            if (el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String)
            {
                var s = v.GetString()?.Trim();
                return string.IsNullOrWhiteSpace(s) ? null : s;
            }
            return null;
        }

        private static double? ReadJsonDouble(JsonElement el, string prop)
        {
            if (el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var d))
                return d;
            return null;
        }

        private static int? ReadJsonInt(JsonElement el, string prop)
        {
            if (el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i))
                return i;
            return null;
        }

        public void MergeRemoteRows(IEnumerable<RemoteMediaOutletProfileRow> rows)
        {
            lock (_syncRoot)
            {
                foreach (var row in rows)
                {
                    var domain = NormalizeHost(row.Domain);
                    if (string.IsNullOrEmpty(domain)) continue;
                    var profile = new MediaOutletProfile
                    {
                        Domain = domain,
                        DisplayName = row.DisplayName,
                        CountryCode = row.CountryCode,
                        LanguageCode = row.LanguageCode,
                        Bias = MediaBiasExtensions.Parse(row.BiasRating),
                        BiasScore = row.BiasScore,
                        BiasContext = row.BiasContext,
                        Factuality = FactualityTierExtensions.Parse(row.FactualityRating),
                        FactualityScore = row.FactualityScore,
                        OwnerName = row.OwnerName,
                        OwnershipType = OwnershipCategoryExtensions.Parse(row.OwnershipType),
                        FundingSummary = row.FundingSummary,
                        IsVerified = true
                    };
                    _byDomain[domain] = profile;
                    var normName = NormalizePublisherName(row.DisplayName);
                    if (!string.IsNullOrEmpty(normName))
                    {
                        _byNormalizedName[normName] = profile;
                    }
                }
            }
        }

        public MediaOutletProfile ResolveArticle(RssItem item)
        {
            return Resolve(
                url: item.SourcePublisherUrl ?? item.Link,
                fallbackUrl: item.Link,
                publisherName: item.PublicationName,
                author: item.Author);
        }

        public MediaOutletProfile Resolve(
            string? url,
            string? fallbackUrl = null,
            string? publisherName = null,
            string? author = null)
        {
            string host = ExtractHost(url);
            if (string.IsNullOrEmpty(host) || AggregatorHosts.Contains(host))
            {
                string altHost = ExtractHost(fallbackUrl);
                if (!string.IsNullOrEmpty(altHost) && !AggregatorHosts.Contains(altHost))
                {
                    host = altHost;
                }
            }

            lock (_syncRoot)
            {
                // 1. Direct & parent-domain match (unless aggregator host)
                if (!string.IsNullOrEmpty(host) && !AggregatorHosts.Contains(host))
                {
                    if (_byDomain.TryGetValue(host, out var exact))
                    {
                        return exact;
                    }

                    // Walk parent domains (e.g. edition.cnn.com -> cnn.com, news.bbc.co.uk -> bbc.co.uk)
                    var parts = host.Split('.');
                    for (int i = 1; i <= parts.Length - 2; i++)
                    {
                        string candidate = string.Join(".", parts.Skip(i));
                        if (candidate.Equals("substack.com", StringComparison.OrdinalIgnoreCase) ||
                            candidate.Equals("medium.com", StringComparison.OrdinalIgnoreCase) ||
                            candidate.Equals("co.uk", StringComparison.OrdinalIgnoreCase) ||
                            candidate.Equals("com.au", StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }
                        if (_byDomain.TryGetValue(candidate, out var parentMatch))
                        {
                            return parentMatch;
                        }
                    }
                }

                // 2. Substack / Medium Independent Creator synthesis
                if (IsSubstackOrMedium(host, url, fallbackUrl, publisherName))
                {
                    string display = CleanPublisherDisplayName(publisherName, author, host);
                    string creatorOwner = !string.IsNullOrWhiteSpace(author) ? author!.Trim() : display;
                    bool isSubstack = (host?.Contains("substack.com", StringComparison.OrdinalIgnoreCase) ?? false) ||
                                      (url?.Contains("substack.com", StringComparison.OrdinalIgnoreCase) ?? false) ||
                                      (publisherName?.Contains("Substack", StringComparison.OrdinalIgnoreCase) ?? false);
                    return new MediaOutletProfile
                    {
                        Domain = !string.IsNullOrEmpty(host) ? host : (isSubstack ? "substack.com" : "medium.com"),
                        DisplayName = display,
                        CountryCode = "INT",
                        LanguageCode = "en",
                        Bias = MediaBias.Independent,
                        BiasScore = 0.0,
                        BiasContext = isSubstack ? "Independent Substack Publication" : "Independent Creator Essay",
                        Factuality = FactualityTier.MostlyFactual,
                        FactualityScore = 76,
                        OwnerName = creatorOwner,
                        OwnershipType = OwnershipCategory.IndependentCreator,
                        FundingSummary = isSubstack
                            ? "Reader-funded independent newsletter via Substack subscriptions."
                            : "Independent writer publishing on the Medium partner platform.",
                        IsVerified = true
                    };
                }

                // 3. Normalized publisher name lookup (critical for Google News unpacked items!)
                if (!string.IsNullOrWhiteSpace(publisherName))
                {
                    string normPub = NormalizePublisherName(publisherName);
                    if (!string.IsNullOrEmpty(normPub) && _byNormalizedName.TryGetValue(normPub, out var byName))
                    {
                        return byName;
                    }

                    // Secondary prefix/token check for "Reuters.com", "HotNews.ro", "BBC News"
                    string strippedTld = NormalizeHost(publisherName);
                    if (!string.IsNullOrEmpty(strippedTld) && _byDomain.TryGetValue(strippedTld, out var byDomName))
                    {
                        return byDomName;
                    }
                }
            }

            // 4. Graceful Unrated fallback
            string fallbackDomain = !string.IsNullOrEmpty(host) && !AggregatorHosts.Contains(host)
                ? host
                : (!string.IsNullOrWhiteSpace(publisherName) ? NormalizePublisherName(publisherName) : "unknown");
            string fallbackDisplay = !string.IsNullOrWhiteSpace(publisherName)
                ? publisherName!.Trim()
                : (!string.IsNullOrEmpty(host) ? host : "External Source");

            return new MediaOutletProfile
            {
                Domain = fallbackDomain,
                DisplayName = fallbackDisplay,
                CountryCode = "INT",
                LanguageCode = "en",
                Bias = MediaBias.Unrated,
                BiasScore = 0.0,
                BiasContext = "Unrated Publication",
                Factuality = FactualityTier.Mixed,
                FactualityScore = 60,
                OwnerName = fallbackDisplay,
                OwnershipType = OwnershipCategory.CorporateConglomerate,
                FundingSummary = "Editorial bias and ownership profile not yet verified in local catalog.",
                IsVerified = false
            };
        }

        private static bool IsSubstackOrMedium(string? host, string? url, string? fallbackUrl, string? publisherName)
        {
            if (!string.IsNullOrEmpty(host) &&
                (host.EndsWith(".substack.com", StringComparison.OrdinalIgnoreCase) ||
                 host.Equals("substack.com", StringComparison.OrdinalIgnoreCase) ||
                 host.Equals("open.substack.com", StringComparison.OrdinalIgnoreCase) ||
                 host.EndsWith(".medium.com", StringComparison.OrdinalIgnoreCase) ||
                 host.Equals("medium.com", StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }
            string combined = $"{url} {fallbackUrl} {publisherName}";
            return combined.Contains("substack.com", StringComparison.OrdinalIgnoreCase) ||
                   combined.Contains("medium.com", StringComparison.OrdinalIgnoreCase);
        }

        private static string CleanPublisherDisplayName(string? publisherName, string? author, string? host)
        {
            if (!string.IsNullOrWhiteSpace(publisherName) &&
                !publisherName.Equals("Substack Inbox", StringComparison.OrdinalIgnoreCase) &&
                !publisherName.Equals("Medium Reading List", StringComparison.OrdinalIgnoreCase))
            {
                return publisherName.Trim();
            }
            if (!string.IsNullOrWhiteSpace(author))
            {
                return author.Trim();
            }
            if (!string.IsNullOrEmpty(host) && host.EndsWith(".substack.com", StringComparison.OrdinalIgnoreCase))
            {
                return host.Substring(0, host.Length - ".substack.com".Length);
            }
            return !string.IsNullOrEmpty(host) ? host : "Independent Author";
        }

        public static string ExtractHost(string? url)
        {
            if (string.IsNullOrWhiteSpace(url)) return string.Empty;
            string candidate = url.Trim();
            if (!candidate.Contains("://") && candidate.Contains('.'))
            {
                candidate = "https://" + candidate;
            }
            if (Uri.TryCreate(candidate, UriKind.Absolute, out var uri))
            {
                return NormalizeHost(uri.Host);
            }
            return string.Empty;
        }

        public static string NormalizeHost(string? host)
        {
            if (string.IsNullOrWhiteSpace(host)) return string.Empty;
            string h = host.Trim().ToLowerInvariant();
            string[] prefixes = { "www.", "m.", "mobile.", "amp.", "edition." };
            foreach (var p in prefixes)
            {
                if (h.StartsWith(p, StringComparison.Ordinal))
                {
                    h = h.Substring(p.Length);
                    break;
                }
            }
            return h.TrimEnd('/');
        }

        public static string NormalizePublisherName(string? name)
        {
            if (string.IsNullOrWhiteSpace(name)) return string.Empty;
            var chars = name.Trim().ToLowerInvariant()
                .Where(c => char.IsLetterOrDigit(c))
                .ToArray();
            return new string(chars);
        }
    }
}
