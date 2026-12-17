package com.intellidream.daily.model

import kotlinx.serialization.SerialName
import kotlinx.serialization.Serializable
import java.net.URI
import java.net.URLEncoder
import java.nio.charset.StandardCharsets
import java.security.MessageDigest
import java.util.Locale
import java.util.UUID

enum class PrismSearchEngine(val id: String, val displayName: String) {
    Google("google", "Google"),
    DuckDuckGo("duckduckgo", "DuckDuckGo"),
    Brave("brave", "Brave Search"),
    Perplexity("perplexity", "Perplexity AI");

    fun buildSearchUrl(query: String): String {
        val enc = URLEncoder.encode(query, StandardCharsets.UTF_8.name())
        return when (this) {
            Google -> "https://www.google.com/search?q=$enc"
            DuckDuckGo -> "https://duckduckgo.com/?q=$enc"
            Brave -> "https://search.brave.com/search?q=$enc"
            Perplexity -> "https://www.perplexity.ai/search?q=$enc"
        }
    }

    companion object {
        fun fromId(raw: String?): PrismSearchEngine {
            return entries.firstOrNull { it.id.equals(raw, ignoreCase = true) } ?: Google
        }

        fun resolveOmniboxInput(rawInput: String, engine: PrismSearchEngine = Google): String? {
            val trimmed = rawInput.trim()
            if (trimmed.isEmpty()) return null

            val lower = trimmed.lowercase(Locale.ROOT)
            val blockedSchemes = listOf("javascript:", "data:", "file:", "vbscript:", "intent:", "content:")
            if (blockedSchemes.any { lower.startsWith(it) }) return null

            if (lower.startsWith("https://") || lower.startsWith("http://")) {
                return trimmed
            }

            if (!trimmed.contains(' ') && !trimmed.contains('\n')) {
                if (lower.startsWith("localhost") || lower.startsWith("127.0.0.1")) {
                    return "http://$trimmed"
                }
                val dotIdx = trimmed.indexOf('.')
                if (dotIdx > 0 && dotIdx < trimmed.length - 1) {
                    val candidate = "https://$trimmed"
                    return try {
                        val host = URI(candidate).host
                        if (!host.isNullOrBlank() && host.contains('.')) candidate else engine.buildSearchUrl(trimmed)
                    } catch (_: Exception) {
                        engine.buildSearchUrl(trimmed)
                    }
                }
            }

            return engine.buildSearchUrl(trimmed)
        }

        fun extractCleanDomain(urlString: String): String {
            return try {
                val host = URI(urlString.trim()).host?.lowercase(Locale.ROOT) ?: return urlString
                if (host.startsWith("www.")) host.removePrefix("www.") else host
            } catch (_: Exception) {
                urlString
            }
        }

        fun faviconUrl(urlString: String): String {
            val domain = extractCleanDomain(urlString)
            if (domain.isBlank()) return ""
            return "https://www.google.com/s2/favicons?domain=$domain&sz=128"
        }
    }
}

@Serializable
enum class PrismClipType(val rawValue: String, val displayName: String, val accentHex: Long) {
    @SerialName("link") Link("link", "Links", 0xFF00E5FF),
    @SerialName("quote") Quote("quote", "Quotes", 0xFFFFB300),
    @SerialName("image") Image("image", "Images", 0xFF10B981),
    @SerialName("ai_summary") AiSummary("ai_summary", "AI Notes", 0xFFA855F7);

    companion object {
        fun fromRaw(raw: String?): PrismClipType =
            entries.firstOrNull { it.rawValue.equals(raw, ignoreCase = true) } ?: Link
    }
}

@Serializable
data class PrismClip(
    val id: String = UUID.randomUUID().toString().lowercase(Locale.ROOT),
    @SerialName("user_id") val userId: String? = null,
    @SerialName("clip_type") val clipType: String = PrismClipType.Link.rawValue,
    val title: String = "",
    @SerialName("source_url") val sourceUrl: String,
    val domain: String = PrismSearchEngine.extractCleanDomain(sourceUrl),
    @SerialName("content_text") val contentText: String = "",
    @SerialName("user_note") val userNote: String = "",
    val tags: List<String> = emptyList(),
    @SerialName("preview_image_url") val previewImageUrl: String? = null,
    @SerialName("storage_path") val storagePath: String? = null,
    @SerialName("image_width") val imageWidth: Int? = null,
    @SerialName("image_height") val imageHeight: Int? = null,
    @SerialName("is_favorite") val isFavorite: Boolean = false,
    @SerialName("is_deleted") val isDeleted: Boolean = false,
    @SerialName("tagdos_note_id") val tagdosNoteId: String? = null,
    @SerialName("folder_id") val folderId: String? = null,
    @SerialName("created_at") val createdAt: String? = null,
    @SerialName("updated_at") val updatedAt: String? = null
) {
    val parsedType: PrismClipType get() = PrismClipType.fromRaw(clipType)

    val resolvedLinkThumbnailUrl: String?
        get() {
            if (parsedType == PrismClipType.Image) return null
            val preview = previewImageUrl?.trim().orEmpty()
            if (preview.startsWith("https://", ignoreCase = true) || preview.startsWith("http://", ignoreCase = true)) {
                return preview
            }
            val cleanSource = sourceUrl.trim()
            return if (looksLikeDirectImageUrl(cleanSource)) cleanSource else null
        }

    fun matchesActiveUrl(currentUrl: String): Boolean {
        val a = normalizeUrlForComparison(sourceUrl)
        val b = normalizeUrlForComparison(currentUrl)
        return a.isNotEmpty() && a == b
    }

    companion object {
        private val imageExts = setOf("jpg", "jpeg", "png", "webp", "gif", "avif", "heic", "bmp")

        private fun looksLikeDirectImageUrl(raw: String): Boolean {
            val trimmed = raw.trim()
            val lower = trimmed.lowercase(Locale.ROOT)
            if (!lower.startsWith("https://") && !lower.startsWith("http://")) return false
            return try {
                val uri = URI(trimmed)
                val path = (uri.path ?: "").lowercase(Locale.ROOT)
                val dot = path.lastIndexOf('.')
                val ext = if (dot >= 0 && dot < path.length - 1) path.substring(dot + 1) else ""
                if (ext in imageExts) return true
                val query = (uri.query ?: "").lowercase(Locale.ROOT)
                if (query.contains("format=jpg") || query.contains("format=jpeg") ||
                    query.contains("format=png") || query.contains("format=webp") ||
                    query.contains("format=gif")
                ) {
                    return true
                }
                val hostAndPath = ((uri.host ?: "") + path).lowercase(Locale.ROOT)
                hostAndPath.startsWith("i.redd.it/") ||
                    hostAndPath.startsWith("pbs.twimg.com/media/") ||
                    hostAndPath.startsWith("images.unsplash.com/") ||
                    hostAndPath.startsWith("i.imgur.com/")
            } catch (_: Exception) {
                false
            }
        }

        private fun normalizeUrlForComparison(raw: String): String {
            val trimmed = raw.trim()
            if (trimmed.isEmpty()) return ""
            return try {
                val uri = URI(trimmed)
                val scheme = (uri.scheme ?: "").lowercase(Locale.ROOT)
                val host = (uri.host ?: "").lowercase(Locale.ROOT)
                val port = if (uri.port != -1) ":${uri.port}" else ""
                val path = (uri.rawPath ?: "").trimEnd('/')
                val query = uri.rawQuery?.let { "?$it" } ?: ""
                "$scheme://$host$port$path$query"
            } catch (_: Exception) {
                trimmed.trimEnd('/').lowercase(Locale.ROOT)
            }
        }
    }
}

@Serializable
data class PrismFolder(
    val id: String = UUID.randomUUID().toString().lowercase(Locale.ROOT),
    @SerialName("user_id") val userId: String? = null,
    @SerialName("parent_id") val parentId: String? = null,
    val name: String = DEFAULT_NAME,
    @SerialName("color_hex") val colorHex: String = DEFAULT_COLOR_HEX,
    @SerialName("sort_order") val sortOrder: Int = 0,
    @SerialName("is_deleted") val isDeleted: Boolean = false,
    @SerialName("created_at") val createdAt: String? = null,
    @SerialName("updated_at") val updatedAt: String? = null
) {
    companion object {
        const val DEFAULT_NAME = "New Folder"
        const val DEFAULT_COLOR_HEX = "#0A84FF"
        val PALETTE_HEXES = listOf(
            "#0A84FF", "#5E5CE6", "#AF52DE", "#FF2D55", "#FF9500", "#30D158", "#64D2FF", "#8E8E93"
        )
    }
}

data class PrismFolderNode(
    val folder: PrismFolder,
    val depth: Int
)

@Serializable
data class PrismPinnedSite(
    val id: String,
    @SerialName("user_id") val userId: String? = null,
    val title: String,
    val url: String,
    val domain: String = PrismSearchEngine.extractCleanDomain(url),
    @SerialName("icon_url") val iconUrl: String? = PrismSearchEngine.faviconUrl(url),
    @SerialName("display_order") val displayOrder: Int = 0,
    @SerialName("is_deleted") val isDeleted: Boolean = false,
    @SerialName("created_at") val createdAt: String? = null,
    @SerialName("updated_at") val updatedAt: String? = null
) {
    companion object {
        fun deterministicId(userId: String, url: String): String {
            val normalized = "${userId.lowercase(Locale.ROOT)}:prism_pin:${url.trim().trimEnd('/').lowercase(Locale.ROOT)}"
            val md5 = MessageDigest.getInstance("MD5").digest(normalized.toByteArray(StandardCharsets.UTF_8))
            return UUID.nameUUIDFromBytes(md5).toString().lowercase(Locale.ROOT)
        }

        fun defaultStarterSites(userId: String = "local"): List<PrismPinnedSite> = listOf(
            PrismPinnedSite(id = deterministicId(userId, "https://github.com"), userId = userId, title = "GitHub", url = "https://github.com", displayOrder = 0),
            PrismPinnedSite(id = deterministicId(userId, "https://news.ycombinator.com"), userId = userId, title = "Hacker News", url = "https://news.ycombinator.com", displayOrder = 1),
            PrismPinnedSite(id = deterministicId(userId, "https://substack.com/inbox"), userId = userId, title = "Substack", url = "https://substack.com/inbox", displayOrder = 2),
            PrismPinnedSite(id = deterministicId(userId, "https://medium.com"), userId = userId, title = "Medium", url = "https://medium.com", displayOrder = 3),
            PrismPinnedSite(id = deterministicId(userId, "https://www.perplexity.ai"), userId = userId, title = "Perplexity", url = "https://www.perplexity.ai", displayOrder = 4),
            PrismPinnedSite(id = deterministicId(userId, "https://en.wikipedia.org"), userId = userId, title = "Wikipedia", url = "https://en.wikipedia.org", displayOrder = 5)
        )
    }
}

@Serializable
data class PrismTabState(
    val id: String = UUID.randomUUID().toString(),
    val url: String = "",
    val title: String = "Start Page",
    val domain: String = "",
    val scrollY: Int = 0,
    val isPrivate: Boolean = false,
    val isReaderMode: Boolean = false,
    val detectedRssUrl: String? = null,
    val detectedRssTitle: String? = null,
    val lastAccessedEpochMs: Long = System.currentTimeMillis(),
    val isHibernated: Boolean = false
) {
    val isStartPage: Boolean get() = url.isBlank()
    companion object {
        const val MAX_OPEN_TABS = 50
        const val DEFAULT_MAX_LIVE_WEBVIEWS = 5
        val SUPPORTED_SLEEP_MINUTES = listOf(5, 15, 30, 60, 0)

        fun sleepTimeoutLabel(minutes: Int): String = when {
            minutes <= 0 -> "Never (Off)"
            minutes == 60 -> "1 hour"
            else -> "$minutes min"
        }

        fun shortSleepLabel(minutes: Int): String = if (minutes <= 0) "Off" else "${minutes}m"
    }
}

enum class PrismCoPilotAction(val id: String, val title: String, val accentHex: Long) {
    Tldr("tldr", "TL;DR Summary", 0xFF00E5FF),
    ExtractTasks("extract_tasks", "Tasks → TagDoS", 0xFFFFB300),
    KeyFacts("key_facts", "Key Facts & Numbers", 0xFF10B981),
    ExplainSelection("explain_selection", "Explain Selection", 0xFFA855F7)
}

data class PrismCoPilotTurn(
    val id: String = UUID.randomUUID().toString(),
    val prompt: String,
    val responseMarkdown: String,
    val keyBullets: List<String> = emptyList(),
    val extractedTasks: List<String> = emptyList(),
    val sourceUrl: String,
    val pageTitle: String,
    val isAiGenerated: Boolean,
    val createdAtMs: Long = System.currentTimeMillis()
)

object PrismShieldRules {
    val blockedTrackerDomains: Set<String> = setOf(
        "doubleclick.net",
        "googlesyndication.com",
        "googleadservices.com",
        "google-analytics.com",
        "googletagmanager.com",
        "adnxs.com",
        "criteo.com",
        "criteo.net",
        "taboola.com",
        "outbrain.com",
        "scorecardresearch.com",
        "quantserve.com",
        "rubiconproject.com",
        "pubmatic.com",
        "openx.net",
        "casalemedia.com",
        "moatads.com",
        "adsrvr.org",
        "hotjar.com",
        "popads.net",
        "adform.net",
        "smartadserver.com",
        "teads.tv",
        "zemanta.com"
    )

    fun shouldBlockRequest(requestUrl: String, pageUrl: String, shieldEnabled: Boolean, allowlist: List<String>): Boolean {
        if (!shieldEnabled) return false
        val pageDomain = PrismSearchEngine.extractCleanDomain(pageUrl)
        if (pageDomain.isNotEmpty() && allowlist.any { it.equals(pageDomain, ignoreCase = true) }) {
            return false
        }
        val reqHost = PrismSearchEngine.extractCleanDomain(requestUrl)
        if (reqHost.isEmpty() || reqHost == pageDomain) return false
        return blockedTrackerDomains.any { reqHost == it || reqHost.endsWith(".$it") }
    }
}

data class PrismHistoryEntry(
    val id: String = UUID.randomUUID().toString().lowercase(Locale.ROOT),
    val url: String,
    val title: String,
    val domain: String = PrismSearchEngine.extractCleanDomain(url),
    val visitCount: Int = 1,
    val lastVisitedAtMs: Long = System.currentTimeMillis()
) {
    companion object {
        const val MAX_ENTRIES = 1000
        const val MAX_RETENTION_DAYS = 90
    }
}

@Serializable
data class PrismClosedTabRecord(
    val id: String = UUID.randomUUID().toString().lowercase(Locale.ROOT),
    val url: String,
    val title: String,
    val domain: String = PrismSearchEngine.extractCleanDomain(url),
    val closedAtMs: Long = System.currentTimeMillis()
) {
    companion object {
        const val MAX_ENTRIES = 15
    }
}

enum class PrismSuggestionSource(val label: String) {
    Pinned("Pinned"),
    Vault("Vault"),
    History("History")
}

data class PrismOmniboxSuggestion(
    val id: String,
    val title: String,
    val url: String,
    val domain: String,
    val source: PrismSuggestionSource
)

enum class PrismHistoryClearRange(val label: String) {
    LastHour("Last Hour"),
    Today("Today"),
    AllTime("All Time")
}

@Serializable
data class PrismTrashPurgeResult(
    @SerialName("deleted_clips") val deletedClips: Int = 0,
    @SerialName("deleted_folders") val deletedFolders: Int = 0,
    @SerialName("deleted_pins") val deletedPins: Int = 0,
    @SerialName("storage_paths") val storagePaths: List<String> = emptyList()
)

object PrismTrashRetention {
    const val RETENTION_DAYS = 30
    private const val RETENTION_MS = 30L * 86_400_000L

    fun isExpired(deletedAtMs: Long, nowMs: Long = System.currentTimeMillis()): Boolean =
        (nowMs - deletedAtMs) >= RETENTION_MS

    fun daysRemaining(deletedAtMs: Long, nowMs: Long = System.currentTimeMillis()): Int {
        val remMs = (deletedAtMs + RETENTION_MS) - nowMs
        if (remMs <= 0L) return 0
        return kotlin.math.ceil(remMs.toDouble() / 86_400_000.0).toInt().coerceAtLeast(1)
    }
}

enum class PrismVaultToggleResult {
    Added,
    RestoredAsNew,
    Removed
}
