package com.intellidream.daily.database

import android.content.Context
import com.intellidream.daily.database.dao.PoesisDao
import com.intellidream.daily.database.entity.PoesisCollectionEntity
import com.intellidream.daily.database.entity.PoesisEntryEntity
import com.intellidream.daily.model.PoesisCollection
import com.intellidream.daily.model.PoesisContextMeta
import com.intellidream.daily.model.PoesisEntry
import com.intellidream.daily.model.PoesisEntryKind
import com.intellidream.daily.model.PoesisFormattingEngine
import com.intellidream.daily.model.PoesisLanguage
import com.intellidream.daily.model.PoesisMood
import com.intellidream.daily.model.PoesisStardate
import com.intellidream.daily.model.PoesisStyle
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.map
import kotlinx.coroutines.launch
import kotlinx.serialization.encodeToString
import kotlinx.serialization.json.Json
import java.time.Instant
import java.util.UUID

/**
 * Local-first Room repository for Poesis (`PERSONAL LOG // FOLIO`).
 * Syncs strictly on-demand via `updated_at > watermark` (3-min cooldown) and zero Realtime.
 */
class PoesisRepository(
    context: Context,
    private val dao: PoesisDao = DailyDatabase.getDatabase(context).poesisDao()
) {
    private val appContext = context.applicationContext
    private val prefs = appContext.getSharedPreferences(PREFS_NAME, Context.MODE_PRIVATE)
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.IO)
    private val json = Json { ignoreUnknownKeys = true; encodeDefaults = true }

    private var pushJob: Job? = null
    private var lastSyncMs: Long = 0L

    val collectionsFlow: Flow<List<PoesisCollection>> = dao.observeActiveCollections().map { list ->
        list.map { it.toModel() }
    }

    val entriesFlow: Flow<List<PoesisEntry>> = dao.observeActiveEntries().map { list ->
        list.map { it.toModel() }
    }

    val trashedEntriesFlow: Flow<List<PoesisEntry>> = dao.observeTrashedEntries().map { list ->
        list.map { it.toModel() }
    }

    suspend fun getActiveEntries(): List<PoesisEntry> =
        dao.getActiveEntries().map { it.toModel() }

    suspend fun createCollection(title: String, colorHex: String = "#A78BFA", userId: String? = null): PoesisCollection {
        val now = Instant.now().toString()
        val col = PoesisCollection(
            id = UUID.randomUUID().toString(),
            userId = userId,
            title = title.trim().ifEmpty { "New Folio" },
            colorHex = colorHex,
            createdAt = now,
            updatedAt = now
        )
        dao.upsertCollection(col.toEntity(isDirty = true))
        return col
    }

    suspend fun upsertEntry(
        entry: PoesisEntry,
        userId: String? = null,
        onPushNeeded: (suspend (List<PoesisCollection>, List<PoesisEntry>) -> Unit)? = null
    ): PoesisEntry {
        val now = Instant.now().toString()
        val existing = dao.getEntryById(entry.id)
        val resolvedSortOrder = entry.sortOrder ?: existing?.sortOrder ?: run {
            val minOrder = dao.getActiveEntries().mapNotNull { it.sortOrder }.minOrNull()
            minOrder?.minus(1000.0)
        }
        val normalized = entry.copy(
            userId = entry.userId ?: userId,
            sortOrder = resolvedSortOrder,
            excerpt = PoesisFormattingEngine.computeExcerpt(entry.body, entry.entryKind),
            wordCount = PoesisFormattingEngine.computeWordCount(entry.body),
            stanzaCount = PoesisFormattingEngine.computeStanzaCount(entry.body),
            updatedAt = now
        )
        dao.upsertEntry(normalized.toEntity(isDirty = true))
        persistWidgetSnapshot()
        if (onPushNeeded != null) {
            pushJob?.cancel()
            pushJob = scope.launch {
                delay(1500L)
                val cols = dao.getDirtyCollections().map { it.toModel() }
                val entries = dao.getDirtyEntries().map { it.toModel() }
                onPushNeeded(cols, entries)
            }
        }
        return normalized
    }

    suspend fun reorderEntry(
        visibleIds: List<String>,
        movedId: String,
        toIndex: Int,
        onPushNeeded: (suspend (List<PoesisEntry>) -> Unit)? = null
    ) {
        val activeEntities = dao.getActiveEntries().toMutableList()
        if (activeEntities.isEmpty()) return
        val now = Instant.now().toString()

        if (activeEntities.any { it.sortOrder == null }) {
            val seeded = activeEntities.mapIndexed { idx, entity ->
                entity.copy(sortOrder = ((idx + 1) * 1000).toDouble(), updatedAtIso = now, isDirty = true)
            }
            dao.upsertEntries(seeded)
            activeEntities.clear()
            activeEntities.addAll(seeded)
        }

        val byId = activeEntities.associateBy { it.id }.toMutableMap()
        val remaining = visibleIds.filter { it != movedId }.toMutableList()
        val clamped = toIndex.coerceIn(0, remaining.size)
        val prevOrder = if (clamped > 0) byId[remaining[clamped - 1]]?.sortOrder else null
        val nextOrder = if (clamped < remaining.size) byId[remaining[clamped]]?.sortOrder else null

        val needsRebalance = prevOrder != null && nextOrder != null && (nextOrder - prevOrder) <= 0.0001
        if (needsRebalance) {
            remaining.add(clamped, movedId)
            val base = remaining.mapNotNull { byId[it]?.sortOrder }.minOrNull() ?: 1000.0
            val updated = remaining.mapIndexedNotNull { offset, id ->
                byId[id]?.copy(sortOrder = base + offset * 1000.0, updatedAtIso = now, isDirty = true)
            }
            dao.upsertEntries(updated)
        } else {
            val newOrder = when {
                prevOrder != null && nextOrder != null -> (prevOrder + nextOrder) / 2.0
                nextOrder != null -> nextOrder - 1000.0
                prevOrder != null -> prevOrder + 1000.0
                else -> 1000.0
            }
            byId[movedId]?.let { target ->
                dao.upsertEntry(target.copy(sortOrder = newOrder, updatedAtIso = now, isDirty = true))
            }
        }
        persistWidgetSnapshot()
        if (onPushNeeded != null) {
            pushJob?.cancel()
            pushJob = scope.launch {
                delay(400L)
                onPushNeeded(dao.getDirtyEntries().map { it.toModel() })
            }
        }
    }

    suspend fun toggleFavorite(id: String) {
        val entity = dao.getEntryById(id) ?: return
        dao.upsertEntry(entity.copy(isFavorite = !entity.isFavorite, updatedAtIso = Instant.now().toString(), isDirty = true))
        persistWidgetSnapshot()
    }

    suspend fun togglePinned(id: String) {
        val entity = dao.getEntryById(id) ?: return
        dao.upsertEntry(entity.copy(isPinned = !entity.isPinned, updatedAtIso = Instant.now().toString(), isDirty = true))
        persistWidgetSnapshot()
    }

    suspend fun toggleVeiled(id: String) {
        val entity = dao.getEntryById(id) ?: return
        dao.upsertEntry(entity.copy(isVeiled = !entity.isVeiled, updatedAtIso = Instant.now().toString(), isDirty = true))
        persistWidgetSnapshot()
    }

    suspend fun softDeleteEntry(id: String) {
        val entity = dao.getEntryById(id) ?: return
        dao.upsertEntry(entity.copy(isDeleted = true, isPinned = false, updatedAtIso = Instant.now().toString(), isDirty = true))
        persistWidgetSnapshot()
    }

    suspend fun restoreEntry(id: String) {
        val entity = dao.getEntryById(id) ?: return
        dao.upsertEntry(entity.copy(isDeleted = false, updatedAtIso = Instant.now().toString(), isDirty = true))
        persistWidgetSnapshot()
    }

    suspend fun permanentlyDeleteEntry(id: String) {
        dao.hardDeleteEntryById(id)
        persistWidgetSnapshot()
    }

    suspend fun emptyTrashLocal() {
        dao.hardDeleteAllTrashed()
        persistWidgetSnapshot()
    }

    fun shouldSyncNow(force: Boolean): Boolean {
        val now = System.currentTimeMillis()
        if (!force && now - lastSyncMs < SYNC_COOLDOWN_MS) return false
        lastSyncMs = now
        return true
    }

    fun getCollectionsWatermark(): String? = prefs.getString(KEY_COL_WM, null)
    fun getEntriesWatermark(): String? = prefs.getString(KEY_ENTRY_WM, null)

    suspend fun getDirtyCollections(): List<PoesisCollection> = dao.getDirtyCollections().map { it.toModel() }
    suspend fun getDirtyEntries(): List<PoesisEntry> = dao.getDirtyEntries().map { it.toModel() }

    suspend fun markCollectionClean(id: String) = dao.markCollectionClean(id)
    suspend fun markEntryClean(id: String) = dao.markEntryClean(id)

    suspend fun applyRemoteCollections(remote: List<PoesisCollection>) {
        if (remote.isEmpty()) return
        val dirtyIds = dao.getDirtyCollections().map { it.id }.toSet()
        val toSave = remote.filter { it.id !in dirtyIds }.map { it.toEntity(isDirty = false) }
        if (toSave.isNotEmpty()) dao.upsertCollections(toSave)
        remote.maxOfOrNull { it.updatedAt }?.let { prefs.edit().putString(KEY_COL_WM, it).apply() }
    }

    suspend fun applyRemoteEntries(remote: List<PoesisEntry>) {
        if (remote.isEmpty()) return
        val dirtyIds = dao.getDirtyEntries().map { it.id }.toSet()
        val toSave = remote.filter { it.id !in dirtyIds }.map { it.toEntity(isDirty = false) }
        if (toSave.isNotEmpty()) dao.upsertEntries(toSave)
        remote.maxOfOrNull { it.updatedAt }?.let { prefs.edit().putString(KEY_ENTRY_WM, it).apply() }
        persistWidgetSnapshot()
    }

    suspend fun persistWidgetSnapshot() {
        val active = dao.getActiveEntries().map { it.toModel() }
        val latest = active.firstOrNull()
        prefs.edit()
            .putInt(KEY_SNAP_COUNT, active.size)
            .putInt(KEY_SNAP_DRAFTS, active.count { it.isDraft })
            .putString(KEY_SNAP_ID, latest?.id)
            .putString(KEY_SNAP_TITLE, latest?.displayTitle)
            .putString(KEY_SNAP_EXCERPT, latest?.excerpt?.take(160))
            .putString(KEY_SNAP_KIND, latest?.entryKind?.displayName)
            .putString(KEY_SNAP_STARDATE, latest?.stardate ?: PoesisStardate.format(System.currentTimeMillis()))
            .putBoolean(KEY_SNAP_VEILED, latest?.isVeiled ?: false)
            .apply()
    }

    private fun PoesisCollectionEntity.toModel() = PoesisCollection(
        id = id, userId = userId, title = title, description = description,
        icon = icon, colorHex = colorHex, sortOrder = sortOrder, isDeleted = isDeleted,
        createdAt = createdAtIso, updatedAt = updatedAtIso
    )

    private fun PoesisCollection.toEntity(isDirty: Boolean) = PoesisCollectionEntity(
        id = id, userId = userId, title = title, description = description,
        icon = icon, colorHex = colorHex, sortOrder = sortOrder, isDeleted = isDeleted,
        createdAtIso = createdAt, updatedAtIso = updatedAt, isDirty = isDirty
    )

    private fun PoesisEntryEntity.toModel(): PoesisEntry {
        val kind = PoesisEntryKind.fromWire(entryKind)
        val parsedTags = runCatching { json.decodeFromString<List<String>>(tagsJson) }.getOrDefault(emptyList())
        val parsedStyle = runCatching { json.decodeFromString<PoesisStyle>(styleJson) }.getOrDefault(PoesisStyle.defaultFor(kind))
        val parsedCtx = contextMetaJson?.let { runCatching { json.decodeFromString<PoesisContextMeta>(it) }.getOrNull() }
        return PoesisEntry(
            id = id, userId = userId, collectionId = collectionId, entryKind = kind,
            title = title, subtitle = subtitle, body = body, excerpt = excerpt,
            language = PoesisLanguage.fromWire(language), mood = PoesisMood.fromWire(mood),
            tags = parsedTags, style = parsedStyle, contextMeta = parsedCtx,
            sourceTagdosNoteId = sourceTagdosNoteId, sourcePrismClipId = sourcePrismClipId,
            wordCount = wordCount, stanzaCount = stanzaCount,
            isPinned = isPinned, isFavorite = isFavorite, isVeiled = isVeiled,
            isDraft = isDraft, isDeleted = isDeleted, sortOrder = sortOrder,
            writtenAt = writtenAtIso, createdAt = createdAtIso, updatedAt = updatedAtIso
        )
    }

    private fun PoesisEntry.toEntity(isDirty: Boolean) = PoesisEntryEntity(
        id = id, userId = userId, collectionId = collectionId, entryKind = entryKind.wireValue,
        title = title, subtitle = subtitle, body = body, excerpt = excerpt,
        language = language.wireValue, mood = mood?.wireValue,
        tagsJson = json.encodeToString(tags),
        styleJson = json.encodeToString(style),
        contextMetaJson = contextMeta?.let { json.encodeToString(it) },
        sourceTagdosNoteId = sourceTagdosNoteId, sourcePrismClipId = sourcePrismClipId,
        wordCount = wordCount, stanzaCount = stanzaCount,
        isPinned = isPinned, isFavorite = isFavorite, isVeiled = isVeiled,
        isDraft = isDraft, isDeleted = isDeleted, sortOrder = sortOrder,
        writtenAtIso = writtenAt, createdAtIso = createdAt, updatedAtIso = updatedAt,
        isDirty = isDirty
    )

    companion object {
        const val PREFS_NAME = "poesis_prefs_v1"
        const val KEY_COL_WM = "col_wm"
        const val KEY_ENTRY_WM = "entry_wm"
        const val KEY_SNAP_COUNT = "snap_count"
        const val KEY_SNAP_DRAFTS = "snap_drafts"
        const val KEY_SNAP_ID = "snap_id"
        const val KEY_SNAP_TITLE = "snap_title"
        const val KEY_SNAP_EXCERPT = "snap_excerpt"
        const val KEY_SNAP_KIND = "snap_kind"
        const val KEY_SNAP_STARDATE = "snap_stardate"
        const val KEY_SNAP_VEILED = "snap_veiled"
        private const val SYNC_COOLDOWN_MS = 180_000L
    }
}
