package com.intellidream.daily.wearos.data

import android.content.Context
import androidx.compose.runtime.Immutable
import io.github.jan.supabase.postgrest.postgrest
import io.github.jan.supabase.postgrest.query.Columns
import io.github.jan.supabase.postgrest.query.Order
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.withContext
import kotlinx.serialization.SerialName
import kotlinx.serialization.Serializable
import kotlinx.serialization.encodeToString
import kotlinx.serialization.json.Json
import java.time.Instant
import java.time.ZoneOffset
import java.time.ZonedDateTime
import java.util.Locale
import java.util.UUID

@Immutable
@Serializable
data class WatchPoesisEntry(
    val id: String = UUID.randomUUID().toString(),
    @SerialName("entry_kind") val entryKind: String = "poem",
    val title: String = "",
    val excerpt: String = "",
    val body: String? = null,
    val language: String = "ro",
    @SerialName("is_favorite") val isFavorite: Boolean = false,
    @SerialName("is_veiled") val isVeiled: Boolean = false,
    @SerialName("is_draft") val isDraft: Boolean = false,
    @SerialName("written_at") val writtenAt: String = Instant.now().toString(),
    @SerialName("updated_at") val updatedAt: String = Instant.now().toString()
) {
    val displayTitle: String
        get() {
            val t = title.trim()
            if (t.isNotEmpty()) return t
            val first = excerpt.lineSequence().map { it.trim() }.firstOrNull { it.isNotEmpty() }
            return first ?: "Untitled"
        }

    val stardate: String
        get() {
            val epochMs = runCatching { Instant.parse(writtenAt).toEpochMilli() }.getOrElse { System.currentTimeMillis() }
            val zdt = Instant.ofEpochMilli(epochMs).atZone(ZoneOffset.UTC)
            val y = zdt.year
            val start = ZonedDateTime.of(y, 1, 1, 0, 0, 0, 0, ZoneOffset.UTC).toInstant().toEpochMilli()
            val next = ZonedDateTime.of(y + 1, 1, 1, 0, 0, 0, 0, ZoneOffset.UTC).toInstant().toEpochMilli()
            val frac = ((epochMs - start).toDouble() / (next - start).coerceAtLeast(1L)).coerceIn(0.0, 1.0)
            return String.format(Locale.US, "%.1f", (y - 1978) * 1000.0 + frac * 1000.0)
        }
}

object WearPoesisVoiceProcessor {
    private val stanzaRegexes = listOf("strofa noua", "paragraf nou", "new stanza", "new paragraph").map(::buildRx)
    private val lineRegexes = listOf("vers nou", "linie noua", "rand nou", "new line", "next line").map(::buildRx)

    private fun buildRx(ascii: String): Regex {
        val body = buildString {
            for (ch in ascii) {
                when (ch) {
                    ' ' -> append("\\s+")
                    'a' -> append("[aăâ]")
                    'i' -> append("[iî]")
                    's' -> append("[sșş]")
                    't' -> append("[tțţ]")
                    else -> append(ch)
                }
            }
        }
        return Regex("(?i)[,;:.]?[ \\t]*(?<![\\p{L}\\p{N}])$body(?![\\p{L}\\p{N}])[,;:.]?[ \\t]*")
    }

    fun process(text: String): String {
        var out = text
        stanzaRegexes.forEach { out = it.replace(out, "\n\n") }
        lineRegexes.forEach { out = it.replace(out, "\n") }
        return out.replace(Regex("\\n{3,}"), "\n\n").trim(' ', '\t')
    }
}

/**
 * Ultra-lean Wear OS Poesis repository:
 * - Excerpt-only list pull (max 15 items, NO `body` on list sync)
 * - 15-minute TTL (zero background polling)
 * - On-demand single-entry `body` fetch
 * - Offline draft queue with `Prefer: return=minimal` replay
 */
class WatchPoesisRepository private constructor(context: Context) {
    private val appContext = context.applicationContext
    private val prefs = appContext.getSharedPreferences(PREFS_NAME, Context.MODE_PRIVATE)
    private val json = Json { ignoreUnknownKeys = true; encodeDefaults = true }
    private val sessionManager = WatchSessionManager.getInstance(appContext)

    private val _entries = MutableStateFlow<List<WatchPoesisEntry>>(emptyList())
    val entries: StateFlow<List<WatchPoesisEntry>> = _entries.asStateFlow()

    private val _isSyncing = MutableStateFlow(false)
    val isSyncing: StateFlow<Boolean> = _isSyncing.asStateFlow()

    private var lastFetchMs: Long = 0L

    init {
        loadCache()
    }

    var voiceLanguageTag: String
        get() = prefs.getString(KEY_VOICE_LANG, "ro-RO") ?: "ro-RO"
        set(value) { prefs.edit().putString(KEY_VOICE_LANG, value).apply() }

    private fun loadCache() {
        val raw = prefs.getString(KEY_CACHE, null) ?: return
        runCatching {
            _entries.value = json.decodeFromString<List<WatchPoesisEntry>>(raw)
        }
    }

    private fun saveCache(list: List<WatchPoesisEntry>) {
        prefs.edit().putString(KEY_CACHE, json.encodeToString(list.take(20))).apply()
    }

    private fun getPendingIds(): MutableSet<String> =
        prefs.getStringSet(KEY_PENDING, emptySet())?.toMutableSet() ?: mutableSetOf()

    private fun savePendingIds(ids: Set<String>) {
        prefs.edit().putStringSet(KEY_PENDING, ids).apply()
    }

    suspend fun syncList(force: Boolean = false) = withContext(Dispatchers.IO) {
        if (_isSyncing.value) return@withContext
        val now = System.currentTimeMillis()
        if (!force && now - lastFetchMs < REFRESH_TTL_MS) return@withContext
        val userId = sessionManager.currentUserId.value ?: return@withContext
        val client = sessionManager.supabaseClient ?: return@withContext

        _isSyncing.value = true
        try {
            replayPendingDrafts()
            val remote = client.postgrest["poesis_entries"].select(
                columns = Columns.list("id", "entry_kind", "title", "excerpt", "language", "is_favorite", "is_veiled", "is_draft", "written_at", "updated_at")
            ) {
                filter {
                    eq("user_id", userId)
                    eq("is_deleted", false)
                }
                order("written_at", Order.DESCENDING)
                limit(15)
            }.decodeList<WatchPoesisEntry>()

            val existingBodies = _entries.value.mapNotNull { e -> e.body?.let { e.id to it } }.toMap()
            val pending = getPendingIds()
            val merged = remote.map { r -> r.copy(body = existingBodies[r.id]) }.toMutableList()
            _entries.value.filter { it.id in pending && merged.none { m -> m.id == it.id } }
                .reversed()
                .forEach { merged.add(0, it) }

            _entries.value = merged
            saveCache(merged)
            lastFetchMs = now
        } catch (_: Exception) {
            // Keep cached entries
        } finally {
            _isSyncing.value = false
        }
    }

    suspend fun fetchFullBody(id: String): String? = withContext(Dispatchers.IO) {
        _entries.value.firstOrNull { it.id == id }?.body?.let { return@withContext it }
        val client = sessionManager.supabaseClient ?: return@withContext null
        try {
            @Serializable data class BodyOnly(val body: String)
            val rows = client.postgrest["poesis_entries"].select(columns = Columns.list("body")) {
                filter { eq("id", id) }
                limit(1)
            }.decodeList<BodyOnly>()
            val body = rows.firstOrNull()?.body
            if (body != null) {
                val updated = _entries.value.map { if (it.id == id) it.copy(body = body) else it }
                _entries.value = updated
                saveCache(updated)
            }
            body
        } catch (_: Exception) {
            null
        }
    }

    suspend fun saveVoiceDraft(text: String, kind: String = "poem") = withContext(Dispatchers.IO) {
        val processed = WearPoesisVoiceProcessor.process(text)
        if (processed.isBlank()) return@withContext
        val now = Instant.now().toString()
        val excerpt = processed.lineSequence().filter { it.isNotBlank() }.take(3).joinToString("\n").take(160)
        val lang = if (voiceLanguageTag.startsWith("en")) "en" else "ro"
        val entry = WatchPoesisEntry(
            id = UUID.randomUUID().toString(),
            entryKind = kind,
            title = "",
            excerpt = excerpt,
            body = processed,
            language = lang,
            isDraft = true,
            writtenAt = now,
            updatedAt = now
        )
        val updated = listOf(entry) + _entries.value
        _entries.value = updated
        saveCache(updated)
        val pending = getPendingIds()
        pending.add(entry.id)
        savePendingIds(pending)
        replayPendingDrafts()
    }

    private suspend fun replayPendingDrafts() {
        val userId = sessionManager.currentUserId.value ?: return
        val client = sessionManager.supabaseClient ?: return
        val pending = getPendingIds()
        if (pending.isEmpty()) return

        @Serializable
        data class DraftPayload(
            val id: String,
            @SerialName("user_id") val userId: String,
            @SerialName("entry_kind") val entryKind: String,
            val title: String,
            val body: String,
            val excerpt: String,
            val language: String,
            @SerialName("is_draft") val isDraft: Boolean,
            @SerialName("written_at") val writtenAt: String,
            @SerialName("updated_at") val updatedAt: String
        )

        val snapshot = pending.toList()
        for (id in snapshot) {
            val e = _entries.value.firstOrNull { it.id == id } ?: run { pending.remove(id); continue }
            try {
                client.postgrest["poesis_entries"].upsert(
                    DraftPayload(
                        id = e.id,
                        userId = userId,
                        entryKind = e.entryKind,
                        title = e.title,
                        body = e.body ?: e.excerpt,
                        excerpt = e.excerpt,
                        language = e.language,
                        isDraft = true,
                        writtenAt = e.writtenAt,
                        updatedAt = e.updatedAt
                    )
                ) {
                    onConflict = "id"
                }
                pending.remove(id)
            } catch (_: Exception) {
                // Keep queued for next online sync
            }
        }
        savePendingIds(pending)
    }

    companion object {
        private const val PREFS_NAME = "wear_poesis_v1"
        private const val KEY_CACHE = "entries_json"
        private const val KEY_PENDING = "pending_ids"
        private const val KEY_VOICE_LANG = "voice_lang"
        private const val REFRESH_TTL_MS = 900_000L

        @Volatile
        private var INSTANCE: WatchPoesisRepository? = null

        fun getInstance(context: Context): WatchPoesisRepository =
            INSTANCE ?: synchronized(this) {
                INSTANCE ?: WatchPoesisRepository(context).also { INSTANCE = it }
            }
    }
}
