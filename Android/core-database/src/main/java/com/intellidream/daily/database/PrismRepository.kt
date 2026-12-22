package com.intellidream.daily.database

import android.content.Context
import android.graphics.Bitmap
import android.graphics.BitmapFactory
import com.intellidream.daily.database.dao.PrismDao
import com.intellidream.daily.database.entity.PrismClipEntity
import com.intellidream.daily.database.entity.PrismFolderEntity
import com.intellidream.daily.database.entity.PrismHistoryEntity
import com.intellidream.daily.database.entity.PrismPinnedSiteEntity
import com.intellidream.daily.model.PrismClip
import com.intellidream.daily.model.PrismClipType
import com.intellidream.daily.model.PrismClosedTabRecord
import com.intellidream.daily.model.PrismCoPilotTurn
import com.intellidream.daily.model.PrismFolder
import com.intellidream.daily.model.PrismFolderNode
import com.intellidream.daily.model.PrismHistoryClearRange
import com.intellidream.daily.model.PrismHistoryEntry
import com.intellidream.daily.model.PrismOmniboxSuggestion
import com.intellidream.daily.model.PrismPinnedSite
import com.intellidream.daily.model.PrismSearchEngine
import com.intellidream.daily.model.PrismSuggestionSource
import com.intellidream.daily.model.PrismTabState
import com.intellidream.daily.model.PrismTrashPurgeResult
import com.intellidream.daily.model.PrismTrashRetention
import com.intellidream.daily.model.PrismVaultToggleResult
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.collectLatest
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import kotlinx.serialization.encodeToString
import kotlinx.serialization.json.Json
import java.io.ByteArrayOutputStream
import java.io.File
import java.time.Instant
import java.util.Locale
import java.util.UUID
import kotlin.math.max
import kotlin.math.roundToInt

interface PrismSyncHandler {
    suspend fun fetchClipsDelta(userId: String, watermarkIso: String?): List<PrismClip>
    suspend fun upsertClip(clip: PrismClip): Boolean
    suspend fun fetchFoldersDelta(userId: String, watermarkIso: String?): List<PrismFolder>
    suspend fun upsertFolder(folder: PrismFolder): Boolean
    suspend fun fetchPinnedSitesDelta(userId: String, watermarkIso: String?): List<PrismPinnedSite>
    suspend fun upsertPinnedSite(pin: PrismPinnedSite): Boolean
    suspend fun uploadClipImage(userId: String, clipId: String, jpegBytes: ByteArray): String?
    suspend fun downloadClipImage(storagePath: String?, fallbackUrl: String?): ByteArray?
    suspend fun deleteRemoteClipImage(storagePath: String?)
    suspend fun fetchTrashedClips(userId: String): List<PrismClip>
    suspend fun fetchTrashedFolders(userId: String): List<PrismFolder>
    suspend fun fetchTrashedPinnedSites(userId: String): List<PrismPinnedSite>
    suspend fun purgeTrashRemote(clipIds: List<String>, folderIds: List<String>, pinIds: List<String>, purgeAll: Boolean): PrismTrashPurgeResult?
}

class PrismRepository(
    private val context: Context,
    private val prismDao: PrismDao,
    private val scope: CoroutineScope = CoroutineScope(SupervisorJob() + Dispatchers.IO)
) {
    private val prefs = context.getSharedPreferences("daily_prism_prefs_v1", Context.MODE_PRIVATE)
    private val json = Json { ignoreUnknownKeys = true; encodeDefaults = true }

    var syncHandler: PrismSyncHandler? = null
    var currentUserId: String = "guest"

    private val _clips = MutableStateFlow<List<PrismClip>>(emptyList())
    val clips: StateFlow<List<PrismClip>> = _clips.asStateFlow()

    private val _folders = MutableStateFlow<List<PrismFolder>>(emptyList())
    val folders: StateFlow<List<PrismFolder>> = _folders.asStateFlow()

    private val _pinnedSites = MutableStateFlow<List<PrismPinnedSite>>(emptyList())
    val pinnedSites: StateFlow<List<PrismPinnedSite>> = _pinnedSites.asStateFlow()

    private val _tabs = MutableStateFlow<List<PrismTabState>>(emptyList())
    val tabs: StateFlow<List<PrismTabState>> = _tabs.asStateFlow()

    private val _activeTabId = MutableStateFlow<String?>(null)
    val activeTabId: StateFlow<String?> = _activeTabId.asStateFlow()

    private val _pendingUrlRequest = MutableStateFlow<String?>(null)
    val pendingUrlRequest: StateFlow<String?> = _pendingUrlRequest.asStateFlow()

    private val _clipboardCandidateUrl = MutableStateFlow<String?>(null)
    val clipboardCandidateUrl: StateFlow<String?> = _clipboardCandidateUrl.asStateFlow()

    private val _historyEntries = MutableStateFlow<List<PrismHistoryEntry>>(emptyList())
    val historyEntries: StateFlow<List<PrismHistoryEntry>> = _historyEntries.asStateFlow()

    private val _recentlyClosedTabs = MutableStateFlow<List<PrismClosedTabRecord>>(emptyList())
    val recentlyClosedTabs: StateFlow<List<PrismClosedTabRecord>> = _recentlyClosedTabs.asStateFlow()

    private val _trashedClips = MutableStateFlow<List<PrismClip>>(emptyList())
    val trashedClips: StateFlow<List<PrismClip>> = _trashedClips.asStateFlow()

    private val _trashedFolders = MutableStateFlow<List<PrismFolder>>(emptyList())
    val trashedFolders: StateFlow<List<PrismFolder>> = _trashedFolders.asStateFlow()

    private val _trashedPinnedSites = MutableStateFlow<List<PrismPinnedSite>>(emptyList())
    val trashedPinnedSites: StateFlow<List<PrismPinnedSite>> = _trashedPinnedSites.asStateFlow()

    private val _isLoadingTrash = MutableStateFlow(false)
    val isLoadingTrash: StateFlow<Boolean> = _isLoadingTrash.asStateFlow()

    private val _focusedVaultClipId = MutableStateFlow<String?>(null)
    val focusedVaultClipId: StateFlow<String?> = _focusedVaultClipId.asStateFlow()

    private val _isLocalOnlyMode = MutableStateFlow(prefs.getBoolean("prism_local_only_mode_v1", false))
    val isLocalOnlyMode: StateFlow<Boolean> = _isLocalOnlyMode.asStateFlow()

    private val _isPhotoViewerPinned = MutableStateFlow(prefs.getBoolean("prism_photo_viewer_pinned_v1", true))
    val isPhotoViewerPinned: StateFlow<Boolean> = _isPhotoViewerPinned.asStateFlow()

    private val localOnlyClipIds: MutableSet<String> by lazy {
        (prefs.getStringSet("prism_local_only_clip_ids_v1", emptySet()) ?: emptySet()).toMutableSet()
    }
    private val localOnlyFolderIds: MutableSet<String> by lazy {
        (prefs.getStringSet("prism_local_only_folder_ids_v1", emptySet()) ?: emptySet()).toMutableSet()
    }
    private val localOnlyPinIds: MutableSet<String> by lazy {
        (prefs.getStringSet("prism_local_only_pin_ids_v1", emptySet()) ?: emptySet()).toMutableSet()
    }

    private val dismissedSuggestionKeys: MutableSet<String> by lazy {
        (prefs.getStringSet("prism_dismissed_suggestions_v1", emptySet()) ?: emptySet()).toMutableSet()
    }

    val cacheDir: File by lazy {
        File(context.cacheDir, "PrismClips").apply { if (!exists()) mkdirs() }
    }

    val localClipsDir: File by lazy {
        File(context.filesDir, "PrismLocalClips").apply { if (!exists()) mkdirs() }
    }

    fun isLocalOnlyClip(clipId: String): Boolean = localOnlyClipIds.contains(clipId.lowercase(Locale.ROOT))

    fun setPhotoViewerPinned(pinned: Boolean) {
        if (_isPhotoViewerPinned.value == pinned) return
        _isPhotoViewerPinned.value = pinned
        prefs.edit().putBoolean("prism_photo_viewer_pinned_v1", pinned).apply()
    }

    fun setLocalOnlyMode(enabled: Boolean) {
        if (_isLocalOnlyMode.value == enabled) return
        _isLocalOnlyMode.value = enabled
        prefs.edit().putBoolean("prism_local_only_mode_v1", enabled).apply()
        if (!enabled) {
            scope.launch(Dispatchers.IO) { syncWithSupabase() }
        }
    }

    private fun saveLocalOnlyIds() {
        prefs.edit()
            .putStringSet("prism_local_only_clip_ids_v1", localOnlyClipIds.toSet())
            .putStringSet("prism_local_only_folder_ids_v1", localOnlyFolderIds.toSet())
            .putStringSet("prism_local_only_pin_ids_v1", localOnlyPinIds.toSet())
            .apply()
    }

    private fun deleteLocalClipFilesBothDirs(clipId: String) {
        val name = "${clipId.lowercase(Locale.ROOT)}.jpg"
        File(localClipsDir, name).delete()
        File(cacheDir, name).delete()
    }

    init {
        loadTabsFromPrefs()
        loadClosedTabsFromPrefs()
        scope.launch {
            pruneExpiredLocalTrash()
            pruneExpiredHistory()
        }
        scope.launch {
            prismDao.observeActiveClips().collectLatest { entities ->
                _clips.value = entities.map { it.toDomain() }
            }
        }
        scope.launch {
            prismDao.observeActiveFolders().collectLatest { entities ->
                _folders.value = entities.map { it.toDomain() }
            }
        }
        scope.launch {
            prismDao.observeActivePinnedSites().collectLatest { entities ->
                if (entities.isEmpty() && prismDao.getAllPinnedSites().isEmpty()) {
                    val seeds = PrismPinnedSite.defaultStarterSites(currentUserId.ifBlank { "local" })
                    prismDao.upsertPinnedSites(seeds.map { it.toEntity(isDirty = false) })
                } else {
                    _pinnedSites.value = entities.map { it.toDomain() }
                }
            }
        }
        scope.launch {
            prismDao.observeHistory().collectLatest { entities ->
                _historyEntries.value = entities.map { it.toDomain() }
            }
        }
        scope.launch {
            prismDao.observeTrashedClips().collectLatest { entities ->
                _trashedClips.value = entities
                    .filter { !PrismTrashRetention.isExpired(it.updatedAtMs) }
                    .map { it.toDomain() }
            }
        }
        scope.launch {
            prismDao.observeTrashedFolders().collectLatest { entities ->
                _trashedFolders.value = entities
                    .filter { !PrismTrashRetention.isExpired(it.updatedAtMs) }
                    .map { it.toDomain() }
            }
        }
        scope.launch {
            prismDao.observeTrashedPinnedSites().collectLatest { entities ->
                _trashedPinnedSites.value = entities
                    .filter { !PrismTrashRetention.isExpired(it.updatedAtMs) }
                    .map { it.toDomain() }
            }
        }
    }

    // MARK: - Tab Hibernation Engine (Max 8 Open Tabs, 1 Mounted WebView)

    private fun loadTabsFromPrefs() {
        val raw = prefs.getString("open_tabs_json", null)
        val restored = if (!raw.isNullOrBlank()) {
            try {
                json.decodeFromString<List<PrismTabState>>(raw).filter { !it.isPrivate }
            } catch (_: Exception) {
                emptyList()
            }
        } else emptyList()

        val initialTabs = restored.ifEmpty { listOf(PrismTabState(title = "Start Page")) }
        val savedActive = prefs.getString("active_tab_id", null)
        val resolvedActive = initialTabs.firstOrNull { it.id == savedActive }?.id ?: initialTabs.first().id
        _activeTabId.value = resolvedActive
        _tabs.value = initialTabs.map { it.copy(isHibernated = it.id != resolvedActive && !it.isStartPage) }
    }

    private fun persistTabs() {
        val active = _activeTabId.value
        val persistent = _tabs.value.filter { !it.isPrivate }
        prefs.edit()
            .putString("open_tabs_json", json.encodeToString(persistent))
            .putString("active_tab_id", active)
            .apply()
    }

    fun activeTab(): PrismTabState? {
        val id = _activeTabId.value
        return _tabs.value.firstOrNull { it.id == id } ?: _tabs.value.firstOrNull()
    }

    fun selectTab(tabId: String) {
        val current = _tabs.value
        if (current.none { it.id == tabId }) return
        _activeTabId.value = tabId
        val now = System.currentTimeMillis()
        _tabs.value = current.map {
            if (it.id == tabId) it.copy(isHibernated = false, lastAccessedEpochMs = now) else it
        }
        persistTabs()
    }

    fun selectPreviousTab() {
        val list = _tabs.value
        val idx = list.indexOfFirst { it.id == _activeTabId.value }
        if (idx > 0) selectTab(list[idx - 1].id)
    }

    fun selectNextTab() {
        val list = _tabs.value
        val idx = list.indexOfFirst { it.id == _activeTabId.value }
        if (idx >= 0 && idx + 1 < list.size) selectTab(list[idx + 1].id)
    }

    fun markTabHibernated(tabId: String, isHibernated: Boolean) {
        var changed = false
        _tabs.value = _tabs.value.map { tab ->
            if (tab.id == tabId && tab.isHibernated != isHibernated) {
                changed = true
                tab.copy(isHibernated = isHibernated)
            } else {
                tab
            }
        }
        if (changed) persistTabs()
    }

    fun openNewTab(url: String = "", title: String? = null, isPrivate: Boolean = false, selectImmediately: Boolean = true): PrismTabState {
        val list = _tabs.value.toMutableList()
        val currentActive = _activeTabId.value
        if (list.size >= PrismTabState.MAX_OPEN_TABS) {
            val victim = list.filter { it.id != currentActive }.minByOrNull { it.lastAccessedEpochMs }
            if (victim != null) list.remove(victim)
        }
        val resolvedTitle = title?.takeIf { it.isNotBlank() }
            ?: if (url.isBlank()) (if (isPrivate) "Private Tab" else "Start Page") else PrismSearchEngine.extractCleanDomain(url)
        val created = PrismTabState(
            url = url,
            title = resolvedTitle,
            domain = if (url.isBlank()) "" else PrismSearchEngine.extractCleanDomain(url),
            isPrivate = isPrivate,
            isHibernated = !selectImmediately
        )
        list.add(created)
        if (selectImmediately) {
            _activeTabId.value = created.id
        }
        _tabs.value = list
        persistTabs()
        return created
    }

    fun duplicateTab(tabId: String) {
        val tab = _tabs.value.firstOrNull { it.id == tabId } ?: return
        openNewTab(url = tab.url, title = tab.title, isPrivate = tab.isPrivate)
    }

    fun closeOtherTabs(exceptTabId: String) {
        val keep = _tabs.value.firstOrNull { it.id == exceptTabId } ?: return
        _tabs.value.filter { it.id != exceptTabId }.forEach { recordClosedTabIfEligible(it) }
        _tabs.value = listOf(keep.copy(isHibernated = false, lastAccessedEpochMs = System.currentTimeMillis()))
        _activeTabId.value = keep.id
        persistTabs()
    }

    fun closeTab(tabId: String) {
        val list = _tabs.value.toMutableList()
        val idx = list.indexOfFirst { it.id == tabId }
        if (idx < 0) return
        recordClosedTabIfEligible(list[idx])
        val wasActive = (_activeTabId.value == tabId)
        list.removeAt(idx)
        if (list.isEmpty()) {
            val fresh = PrismTabState(title = "Start Page")
            _activeTabId.value = fresh.id
            _tabs.value = listOf(fresh)
        } else {
            val nextId = if (wasActive) list[minOf(idx, list.lastIndex)].id else (_activeTabId.value ?: list.first().id)
            _activeTabId.value = nextId
            _tabs.value = list.map { if (it.id == nextId) it.copy(isHibernated = false) else it }
        }
        persistTabs()
    }

    fun moveTab(fromId: String, beforeTargetId: String) {
        if (fromId == beforeTargetId) return
        val list = _tabs.value.toMutableList()
        val fromIdx = list.indexOfFirst { it.id == fromId }
        val targetIdx = list.indexOfFirst { it.id == beforeTargetId }
        if (fromIdx < 0 || targetIdx < 0) return
        val moving = list.removeAt(fromIdx)
        val insertIdx = if (fromIdx < targetIdx) targetIdx - 1 else targetIdx
        list.add(insertIdx.coerceIn(0, list.size), moving)
        _tabs.value = list
        persistTabs()
    }

    fun moveTabByOffset(tabId: String, delta: Int) {
        if (delta == 0) return
        val list = _tabs.value.toMutableList()
        val fromIdx = list.indexOfFirst { it.id == tabId }
        if (fromIdx < 0) return
        val targetIdx = (fromIdx + delta).coerceIn(0, list.lastIndex)
        if (targetIdx == fromIdx) return
        val moving = list.removeAt(fromIdx)
        list.add(targetIdx, moving)
        _tabs.value = list
        persistTabs()
    }

    // MARK: - Local Browsing History, Recently Closed Tabs & Omnibox Autocomplete (Zero Egress)

    private fun normalizeHistoryKey(rawUrl: String): String {
        var trimmed = rawUrl.trim().lowercase(Locale.ROOT)
        while (trimmed.endsWith("/") && trimmed.length > 9) {
            trimmed = trimmed.dropLast(1)
        }
        return trimmed
    }

    private fun isHistoryEligible(urlString: String, isPrivate: Boolean): Boolean {
        if (isPrivate) return false
        val trimmed = urlString.trim()
        if (trimmed.isEmpty() || trimmed == "about:blank") return false
        val lower = trimmed.lowercase(Locale.ROOT)
        if (!lower.startsWith("http://") && !lower.startsWith("https://")) return false
        val blockedHosts = listOf("accounts.google.com", "appleid.apple.com", "login.microsoftonline.com", "login.live.com")
        val dom = PrismSearchEngine.extractCleanDomain(trimmed).lowercase(Locale.ROOT)
        if (blockedHosts.any { dom == it || dom.endsWith(".$it") }) return false
        if (lower.contains("/oauth") || lower.contains("/auth/callback") || lower.contains("/checkpoint") || lower.contains("two_factor")) {
            return false
        }
        return true
    }

    fun recordHistoryVisit(url: String?, title: String?, isPrivate: Boolean) {
        val rawUrl = url.orEmpty()
        if (!isHistoryEligible(rawUrl, isPrivate)) return
        val cleanUrl = rawUrl.trim()
        val normKey = normalizeHistoryKey(cleanUrl)
        val domain = PrismSearchEngine.extractCleanDomain(cleanUrl)
        val cleanTitle = title?.trim()?.takeIf { it.isNotBlank() } ?: domain
        val now = System.currentTimeMillis()
        scope.launch(Dispatchers.IO) {
            val existing = prismDao.getHistoryByNormalizedUrl(normKey)
            val entity = if (existing != null) {
                existing.copy(
                    url = cleanUrl,
                    title = title?.trim()?.takeIf { it.isNotBlank() } ?: existing.title,
                    domain = domain,
                    visitCount = existing.visitCount + 1,
                    lastVisitedAtMs = now
                )
            } else {
                PrismHistoryEntity(
                    id = UUID.randomUUID().toString().lowercase(Locale.ROOT),
                    normalizedUrl = normKey,
                    url = cleanUrl,
                    title = cleanTitle,
                    domain = domain,
                    visitCount = 1,
                    lastVisitedAtMs = now
                )
            }
            prismDao.upsertHistory(entity)
            prismDao.trimHistoryToLimit(PrismHistoryEntry.MAX_ENTRIES)
        }
    }

    fun deleteHistoryEntry(id: String) {
        scope.launch(Dispatchers.IO) { prismDao.deleteHistoryById(id) }
    }

    fun clearHistory(range: PrismHistoryClearRange) {
        val now = System.currentTimeMillis()
        when (range) {
            PrismHistoryClearRange.LastHour -> {
                val cutoff = now - 3_600_000L
                _recentlyClosedTabs.value = _recentlyClosedTabs.value.filterNot { it.closedAtMs >= cutoff }
                persistClosedTabs()
                scope.launch(Dispatchers.IO) { prismDao.deleteHistorySince(cutoff) }
            }
            PrismHistoryClearRange.Today -> {
                val cal = java.util.Calendar.getInstance().apply {
                    set(java.util.Calendar.HOUR_OF_DAY, 0)
                    set(java.util.Calendar.MINUTE, 0)
                    set(java.util.Calendar.SECOND, 0)
                    set(java.util.Calendar.MILLISECOND, 0)
                }
                val startOfDay = cal.timeInMillis
                _recentlyClosedTabs.value = _recentlyClosedTabs.value.filterNot { it.closedAtMs >= startOfDay }
                persistClosedTabs()
                scope.launch(Dispatchers.IO) { prismDao.deleteHistorySince(startOfDay) }
            }
            PrismHistoryClearRange.AllTime -> {
                _recentlyClosedTabs.value = emptyList()
                persistClosedTabs()
                scope.launch(Dispatchers.IO) { prismDao.deleteAllHistory() }
            }
        }
    }

    fun clearRecentlyClosedTabs() {
        _recentlyClosedTabs.value = emptyList()
        persistClosedTabs()
    }

    private suspend fun pruneExpiredHistory() {
        val cutoff = System.currentTimeMillis() - PrismHistoryEntry.MAX_RETENTION_DAYS * 86_400_000L
        prismDao.pruneHistoryOlderThan(cutoff)
    }

    private fun loadClosedTabsFromPrefs() {
        val raw = prefs.getString("closed_tabs_json", null)
        val restored = if (!raw.isNullOrBlank()) {
            try {
                json.decodeFromString<List<PrismClosedTabRecord>>(raw)
            } catch (_: Exception) {
                emptyList()
            }
        } else emptyList()
        _recentlyClosedTabs.value = restored.take(PrismClosedTabRecord.MAX_ENTRIES)
    }

    private fun persistClosedTabs() {
        prefs.edit().putString("closed_tabs_json", json.encodeToString(_recentlyClosedTabs.value)).apply()
    }

    private fun recordClosedTabIfEligible(tab: PrismTabState) {
        if (tab.isPrivate || tab.isStartPage || tab.url == "about:blank") return
        val norm = normalizeHistoryKey(tab.url)
        val updated = buildList {
            add(
                PrismClosedTabRecord(
                    url = tab.url,
                    title = tab.title.ifBlank { PrismSearchEngine.extractCleanDomain(tab.url) },
                    domain = tab.domain.ifBlank { PrismSearchEngine.extractCleanDomain(tab.url) }
                )
            )
            _recentlyClosedTabs.value
                .filter { normalizeHistoryKey(it.url) != norm }
                .take(PrismClosedTabRecord.MAX_ENTRIES - 1)
                .forEach { add(it) }
        }
        _recentlyClosedTabs.value = updated
        persistClosedTabs()
    }

    fun reopenLastClosedTab(): PrismTabState? = _recentlyClosedTabs.value.firstOrNull()?.let { reopenClosedTab(it.id) }

    fun reopenClosedTab(recordId: String): PrismTabState? {
        val rec = _recentlyClosedTabs.value.firstOrNull { it.id == recordId } ?: return null
        _recentlyClosedTabs.value = _recentlyClosedTabs.value.filterNot { it.id == recordId }
        persistClosedTabs()
        return openNewTab(url = rec.url, title = rec.title, isPrivate = false, selectImmediately = true)
    }

    fun omniboxSuggestions(query: String, limit: Int = 7): List<PrismOmniboxSuggestion> {
        val q = query.trim().lowercase(Locale.ROOT)
        if (q.isEmpty()) return emptyList()
        val out = mutableListOf<PrismOmniboxSuggestion>()
        val seen = HashSet<String>()

        fun tryAdd(title: String, url: String, domain: String, source: PrismSuggestionSource, prefix: String) {
            if (out.size >= limit) return
            val clean = url.trim()
            if (clean.isEmpty()) return
            val norm = normalizeHistoryKey(clean)
            if (norm in dismissedSuggestionKeys || !seen.add(norm)) return
            val hay = "$title $domain $clean".lowercase(Locale.ROOT)
            if (!hay.contains(q)) return
            out.add(PrismOmniboxSuggestion("${prefix}_$norm", title.ifBlank { domain }, clean, domain, source))
        }

        _pinnedSites.value.forEach { tryAdd(it.title, it.url, it.domain, PrismSuggestionSource.Pinned, "pin") }
        _clips.value.forEach { tryAdd(it.title, it.sourceUrl, it.domain, PrismSuggestionSource.Vault, "vault") }
        _historyEntries.value.forEach { tryAdd(it.title, it.url, it.domain, PrismSuggestionSource.History, "hist") }
        return out
    }

    fun forgetAutocompleteSuggestion(suggestion: PrismOmniboxSuggestion) {
        val norm = normalizeHistoryKey(suggestion.url)
        if (suggestion.source == PrismSuggestionSource.History) {
            val idsToDelete = _historyEntries.value
                .filter { normalizeHistoryKey(it.url) == norm }
                .map { it.id }
            _historyEntries.value = _historyEntries.value.filterNot { normalizeHistoryKey(it.url) == norm }
            scope.launch(Dispatchers.IO) {
                idsToDelete.forEach { prismDao.deleteHistoryById(it) }
            }
        } else {
            dismissedSuggestionKeys.add(norm)
            prefs.edit().putStringSet("prism_dismissed_suggestions_v1", dismissedSuggestionKeys.toSet()).apply()
        }
    }

    fun resetDismissedSuggestions() {
        dismissedSuggestionKeys.clear()
        prefs.edit().remove("prism_dismissed_suggestions_v1").apply()
    }

    fun activeClipMatchingUrl(url: String?): PrismClip? {
        val target = url?.trim().orEmpty()
        if (target.isEmpty()) return null
        return _clips.value.firstOrNull { it.matchesActiveUrl(target) }
    }

    fun focusVaultClipIfPresent(url: String?): PrismClip? {
        val match = activeClipMatchingUrl(url) ?: return null
        _focusedVaultClipId.value = match.id
        return match
    }

    fun clearFocusedVaultClip() {
        _focusedVaultClipId.value = null
    }

    fun updateActiveTabMetadata(
        url: String? = null,
        title: String? = null,
        scrollY: Int? = null,
        isReaderMode: Boolean? = null,
        detectedRssUrl: String? = "__keep__",
        detectedRssTitle: String? = "__keep__"
    ) {
        val activeId = _activeTabId.value ?: return
        _tabs.value = _tabs.value.map { tab ->
            if (tab.id != activeId) tab
            else tab.copy(
                url = url?.takeIf { it.isNotBlank() } ?: tab.url,
                domain = if (!url.isNullOrBlank()) PrismSearchEngine.extractCleanDomain(url) else tab.domain,
                title = title?.takeIf { it.isNotBlank() } ?: tab.title,
                scrollY = scrollY ?: tab.scrollY,
                isReaderMode = isReaderMode ?: tab.isReaderMode,
                detectedRssUrl = if (detectedRssUrl == "__keep__") tab.detectedRssUrl else detectedRssUrl,
                detectedRssTitle = if (detectedRssTitle == "__keep__") tab.detectedRssTitle else detectedRssTitle
            )
        }
        persistTabs()
    }

    fun requestOpenUrlInPrism(rawUrl: String, title: String? = null, openInNewTab: Boolean = false) {
        val safe = PrismSearchEngine.resolveOmniboxInput(rawUrl) ?: return
        if (openInNewTab || activeTab()?.isPrivate == true) {
            openNewTab(url = safe, title = title, isPrivate = false)
        } else {
            updateActiveTabMetadata(url = safe, title = title, isReaderMode = false, detectedRssUrl = null, detectedRssTitle = null)
        }
        _pendingUrlRequest.value = safe
    }

    fun consumePendingUrlRequest(): String? {
        val v = _pendingUrlRequest.value
        _pendingUrlRequest.value = null
        return v
    }

    fun checkClipboardCandidate(rawClipText: String?, enabled: Boolean) {
        if (!enabled || rawClipText.isNullOrBlank()) {
            _clipboardCandidateUrl.value = null
            return
        }
        val trimmed = rawClipText.trim()
        if ((!trimmed.startsWith("https://") && !trimmed.startsWith("http://")) || trimmed.contains(' ')) return
        val lastDismissed = prefs.getString("last_dismissed_clip_url", null)
        val alreadyOpen = _tabs.value.any { it.url == trimmed }
        val alreadySaved = _clips.value.any { it.sourceUrl == trimmed }
        if (trimmed != lastDismissed && !alreadyOpen && !alreadySaved) {
            _clipboardCandidateUrl.value = trimmed
        }
    }

    fun dismissClipboardCandidate() {
        val cur = _clipboardCandidateUrl.value
        if (!cur.isNullOrBlank()) {
            prefs.edit().putString("last_dismissed_clip_url", cur).apply()
        }
        _clipboardCandidateUrl.value = null
    }

    // MARK: - Vault Clipping Operations

    fun saveLinkClip(url: String, title: String, previewImageUrl: String? = null, userNote: String = "", tags: List<String> = emptyList(), folderId: String? = null) {
        scope.launch(Dispatchers.IO) {
            val now = System.currentTimeMillis()
            val localOnly = _isLocalOnlyMode.value
            val clip = PrismClip(
                userId = if (localOnly) null else currentUserId.takeIf { it != "guest" },
                clipType = PrismClipType.Link.rawValue,
                title = title.ifBlank { PrismSearchEngine.extractCleanDomain(url) },
                sourceUrl = url,
                userNote = userNote,
                tags = tags,
                previewImageUrl = previewImageUrl,
                folderId = folderId,
                createdAt = Instant.ofEpochMilli(now).toString(),
                updatedAt = Instant.ofEpochMilli(now).toString()
            )
            if (localOnly) {
                localOnlyClipIds.add(clip.id.lowercase(Locale.ROOT))
                saveLocalOnlyIds()
            }
            prismDao.upsertClip(clip.toEntity(createdMs = now, updatedMs = now, isDirty = !localOnly))
            pushClipIfAuthenticated(clip)
        }
    }

    fun toggleSaveLinkClip(
        url: String,
        title: String,
        previewImageUrl: String? = null,
        folderId: String? = null
    ): PrismVaultToggleResult {
        val activeMatch = activeClipMatchingUrl(url)
        if (activeMatch != null) {
            deleteClip(activeMatch)
            if (_focusedVaultClipId.value == activeMatch.id) {
                _focusedVaultClipId.value = null
            }
            return PrismVaultToggleResult.Removed
        }

        val trashedMatch = _trashedClips.value.firstOrNull { it.matchesActiveUrl(url) }
        if (trashedMatch != null) {
            val now = System.currentTimeMillis()
            val resolvedTitle = title.trim().ifBlank {
                trashedMatch.title.ifBlank { PrismSearchEngine.extractCleanDomain(url) }
            }
            val restored = trashedMatch.copy(
                title = resolvedTitle,
                sourceUrl = url,
                domain = PrismSearchEngine.extractCleanDomain(url),
                previewImageUrl = previewImageUrl?.takeIf { it.isNotBlank() } ?: trashedMatch.previewImageUrl,
                folderId = folderId,
                isDeleted = false,
                createdAt = Instant.ofEpochMilli(now).toString(),
                updatedAt = Instant.ofEpochMilli(now).toString()
            )
            _focusedVaultClipId.value = restored.id
            scope.launch(Dispatchers.IO) {
                prismDao.upsertClip(restored.toEntity(createdMs = now, updatedMs = now, isDirty = true))
                pushClipIfAuthenticated(restored)
            }
            return PrismVaultToggleResult.RestoredAsNew
        }

        saveLinkClip(url = url, title = title, previewImageUrl = previewImageUrl, folderId = folderId)
        return PrismVaultToggleResult.Added
    }

    fun saveQuoteClip(quoteText: String, sourceUrl: String, pageTitle: String, userNote: String = "", tags: List<String> = emptyList(), folderId: String? = null): PrismClip {
        val now = System.currentTimeMillis()
        val localOnly = _isLocalOnlyMode.value
        val clip = PrismClip(
            userId = if (localOnly) null else currentUserId.takeIf { it != "guest" },
            clipType = PrismClipType.Quote.rawValue,
            title = pageTitle.ifBlank { PrismSearchEngine.extractCleanDomain(sourceUrl) },
            sourceUrl = sourceUrl,
            contentText = quoteText.trim(),
            userNote = userNote,
            tags = tags,
            folderId = folderId,
            createdAt = Instant.ofEpochMilli(now).toString(),
            updatedAt = Instant.ofEpochMilli(now).toString()
        )
        if (localOnly) {
            localOnlyClipIds.add(clip.id.lowercase(Locale.ROOT))
            saveLocalOnlyIds()
        }
        scope.launch(Dispatchers.IO) {
            prismDao.upsertClip(clip.toEntity(createdMs = now, updatedMs = now, isDirty = !localOnly))
            pushClipIfAuthenticated(clip)
        }
        return clip
    }

    fun saveAiSummaryClip(turn: PrismCoPilotTurn, folderId: String? = null) {
        scope.launch(Dispatchers.IO) {
            val now = System.currentTimeMillis()
            val content = buildString {
                append(turn.responseMarkdown)
                if (turn.keyBullets.isNotEmpty()) {
                    append("\n\n")
                    turn.keyBullets.forEach { append("• ").append(it).append('\n') }
                }
            }.trim()
            val localOnly = _isLocalOnlyMode.value
            val clip = PrismClip(
                userId = if (localOnly) null else currentUserId.takeIf { it != "guest" },
                clipType = PrismClipType.AiSummary.rawValue,
                title = if (turn.pageTitle.isBlank()) turn.prompt else "${turn.pageTitle} — ${turn.prompt}",
                sourceUrl = turn.sourceUrl,
                contentText = content,
                tags = listOf("ai"),
                folderId = folderId,
                createdAt = Instant.ofEpochMilli(now).toString(),
                updatedAt = Instant.ofEpochMilli(now).toString()
            )
            if (localOnly) {
                localOnlyClipIds.add(clip.id.lowercase(Locale.ROOT))
                saveLocalOnlyIds()
            }
            prismDao.upsertClip(clip.toEntity(createdMs = now, updatedMs = now, isDirty = !localOnly))
            pushClipIfAuthenticated(clip)
        }
    }

    suspend fun saveImageClip(
        bitmap: Bitmap? = null,
        rawBytes: ByteArray? = null,
        remoteImageUrl: String? = null,
        sourceUrl: String,
        title: String,
        tags: List<String> = emptyList(),
        folderId: String? = null
    ): PrismClip = withContext(Dispatchers.IO) {
        val clipId = UUID.randomUUID().toString().lowercase(Locale.ROOT)
        var jpegBytes: ByteArray? = null
        var width: Int? = null
        var height: Int? = null

        val sourceBitmap = when {
            bitmap != null -> bitmap
            rawBytes != null -> BitmapFactory.decodeByteArray(rawBytes, 0, rawBytes.size)
            !remoteImageUrl.isNullOrBlank() -> {
                val dl = syncHandler?.downloadClipImage(null, remoteImageUrl)
                if (dl != null) BitmapFactory.decodeByteArray(dl, 0, dl.size) else null
            }
            else -> null
        }

        if (sourceBitmap != null) {
            val maxEdge = max(sourceBitmap.width, sourceBitmap.height)
            val scaled = if (maxEdge > 1600) {
                val ratio = 1600f / maxEdge.toFloat()
                Bitmap.createScaledBitmap(
                    sourceBitmap,
                    (sourceBitmap.width * ratio).roundToInt().coerceAtLeast(1),
                    (sourceBitmap.height * ratio).roundToInt().coerceAtLeast(1),
                    true
                )
            } else sourceBitmap
            width = scaled.width
            height = scaled.height
            val bos = ByteArrayOutputStream()
            scaled.compress(Bitmap.CompressFormat.JPEG, 82, bos)
            jpegBytes = bos.toByteArray()
            val targetDir = if (_isLocalOnlyMode.value) localClipsDir else cacheDir
            File(targetDir, "$clipId.jpg").writeBytes(jpegBytes)
        }

        val localOnly = _isLocalOnlyMode.value
        var storagePath: String? = null
        val uid = currentUserId
        if (!localOnly && uid.isNotBlank() && uid != "guest" && jpegBytes != null) {
            storagePath = syncHandler?.uploadClipImage(uid, clipId, jpegBytes)
        }

        val now = System.currentTimeMillis()
        val clip = PrismClip(
            id = clipId,
            userId = if (localOnly) null else uid.takeIf { it != "guest" },
            clipType = PrismClipType.Image.rawValue,
            title = title.ifBlank { PrismSearchEngine.extractCleanDomain(sourceUrl) },
            sourceUrl = sourceUrl,
            tags = tags,
            previewImageUrl = remoteImageUrl,
            storagePath = storagePath,
            imageWidth = width,
            imageHeight = height,
            folderId = folderId,
            createdAt = Instant.ofEpochMilli(now).toString(),
            updatedAt = Instant.ofEpochMilli(now).toString()
        )
        if (localOnly) {
            localOnlyClipIds.add(clipId.lowercase(Locale.ROOT))
            saveLocalOnlyIds()
        }
        prismDao.upsertClip(clip.toEntity(createdMs = now, updatedMs = now, isDirty = !localOnly))
        pushClipIfAuthenticated(clip)
        clip
    }

    fun localClipImageFile(clipId: String): File {
        val name = "${clipId.lowercase(Locale.ROOT)}.jpg"
        val persistent = File(localClipsDir, name)
        if (persistent.exists() && persistent.length() > 0) return persistent
        return File(cacheDir, name)
    }

    suspend fun loadOrDownloadClipImage(clip: PrismClip): File? = withContext(Dispatchers.IO) {
        val local = localClipImageFile(clip.id)
        if (local.exists() && local.length() > 0) return@withContext local
        val downloaded = syncHandler?.downloadClipImage(clip.storagePath, clip.previewImageUrl) ?: return@withContext null
        local.writeBytes(downloaded)
        local
    }

    fun toggleFavoriteClip(clipId: String) {
        scope.launch(Dispatchers.IO) {
            val existing = prismDao.getClipById(clipId) ?: return@launch
            val now = System.currentTimeMillis()
            val updated = existing.copy(isFavorite = !existing.isFavorite, updatedAtMs = now, isDirty = true)
            prismDao.upsertClip(updated)
            pushClipIfAuthenticated(updated.toDomain())
        }
    }

    fun updateClipNoteAndTags(clipId: String, note: String, tags: List<String>) {
        scope.launch(Dispatchers.IO) {
            val existing = prismDao.getClipById(clipId) ?: return@launch
            val cleanTags = tags.map { it.trim().trimStart('#').lowercase(Locale.ROOT) }.filter { it.isNotBlank() }.distinct()
            val now = System.currentTimeMillis()
            val updated = existing.copy(
                userNote = note.trim(),
                tagsCsv = cleanTags.joinToString(","),
                updatedAtMs = now,
                isDirty = true
            )
            prismDao.upsertClip(updated)
            pushClipIfAuthenticated(updated.toDomain())
        }
    }

    fun deleteClip(clip: PrismClip) {
        scope.launch(Dispatchers.IO) {
            val existing = prismDao.getClipById(clip.id) ?: return@launch
            val now = System.currentTimeMillis()
            val deleted = existing.copy(isDeleted = true, updatedAtMs = now, isDirty = true)
            prismDao.upsertClip(deleted)
            if (_focusedVaultClipId.value == clip.id) {
                _focusedVaultClipId.value = null
            }
            // Keep local image file and Supabase Storage asset intact until permanent Trash purge.
            pushClipIfAuthenticated(deleted.toDomain())
        }
    }

    fun deleteClips(clipIds: Collection<String>) {
        val idSet = clipIds.toSet()
        if (idSet.isEmpty()) return
        if (_focusedVaultClipId.value in idSet) {
            _focusedVaultClipId.value = null
        }
        scope.launch(Dispatchers.IO) {
            val now = System.currentTimeMillis()
            val deleted = idSet.mapNotNull { id ->
                val existing = prismDao.getClipById(id)
                if (existing != null && !existing.isDeleted) {
                    existing.copy(isDeleted = true, updatedAtMs = now, isDirty = true)
                } else {
                    null
                }
            }
            if (deleted.isNotEmpty()) {
                prismDao.upsertClips(deleted)
                // Keep local image files and Supabase Storage assets intact until permanent Trash purge.
                deleted.forEach { pushClipIfAuthenticated(it.toDomain()) }
            }
        }
    }

    // MARK: - Vault Trash (On-Demand Load, Restore, Hard Purge & 30-Day Auto-Purge)

    private suspend fun pruneExpiredLocalTrash() {
        val cutoff = System.currentTimeMillis() - PrismTrashRetention.RETENTION_DAYS * 86_400_000L
        prismDao.pruneExpiredTrashedClips(cutoff)
        prismDao.pruneExpiredTrashedFolders(cutoff)
        prismDao.pruneExpiredTrashedPins(cutoff)
    }

    fun loadRemoteTrash() {
        val uid = currentUserId
        val handler = syncHandler ?: return
        scope.launch(Dispatchers.IO) {
            pruneExpiredLocalTrash()
            if (_isLocalOnlyMode.value || uid.isBlank() || uid == "guest") return@launch
            _isLoadingTrash.value = true
            try {
                val remoteClips = handler.fetchTrashedClips(uid).filter {
                    !PrismTrashRetention.isExpired(parseIsoMs(it.updatedAt))
                }
                if (remoteClips.isNotEmpty()) {
                    prismDao.upsertClips(remoteClips.map { it.toEntity(isDirty = false) })
                }
                val remoteFolders = handler.fetchTrashedFolders(uid).filter {
                    !PrismTrashRetention.isExpired(parseIsoMs(it.updatedAt))
                }
                if (remoteFolders.isNotEmpty()) {
                    prismDao.upsertFolders(remoteFolders.map { it.toEntity(isDirty = false) })
                }
                val remotePins = handler.fetchTrashedPinnedSites(uid).filter {
                    !PrismTrashRetention.isExpired(parseIsoMs(it.updatedAt))
                }
                if (remotePins.isNotEmpty()) {
                    prismDao.upsertPinnedSites(remotePins.map { it.toEntity(isDirty = false) })
                }
            } finally {
                _isLoadingTrash.value = false
            }
        }
    }

    fun restoreClip(clipId: String) {
        scope.launch(Dispatchers.IO) {
            val existing = prismDao.getClipById(clipId) ?: return@launch
            if (!existing.isDeleted) return@launch
            val safeFolderId = existing.folderId?.takeIf { folderById(it) != null }
            val now = System.currentTimeMillis()
            val restored = existing.copy(isDeleted = false, folderId = safeFolderId, updatedAtMs = now, isDirty = true)
            prismDao.upsertClip(restored)
            pushClipIfAuthenticated(restored.toDomain())
        }
    }

    fun restoreFolder(folderId: String) {
        scope.launch(Dispatchers.IO) {
            val existing = prismDao.getFolderById(folderId) ?: return@launch
            if (!existing.isDeleted) return@launch
            val safeParentId = existing.parentId?.takeIf { folderById(it) != null }
            val now = System.currentTimeMillis()
            val restored = existing.copy(isDeleted = false, parentId = safeParentId, updatedAtMs = now, isDirty = true)
            prismDao.upsertFolder(restored)
            pushFolderIfAuthenticated(restored.toDomain())
        }
    }

    fun restorePinnedSite(pinId: String) {
        scope.launch(Dispatchers.IO) {
            val existing = prismDao.getPinnedSiteById(pinId) ?: return@launch
            if (!existing.isDeleted) return@launch
            val now = System.currentTimeMillis()
            val restored = existing.copy(isDeleted = false, updatedAtMs = now, isDirty = true)
            prismDao.upsertPinnedSite(restored)
            pushPinIfAuthenticated(restored.toDomain())
        }
    }

    fun permanentlyDeleteTrashItems(
        clipIds: List<String> = emptyList(),
        folderIds: List<String> = emptyList(),
        pinIds: List<String> = emptyList()
    ) {
        if (clipIds.isEmpty() && folderIds.isEmpty() && pinIds.isEmpty()) return
        scope.launch(Dispatchers.IO) {
            val targetClips = clipIds.mapNotNull { prismDao.getClipById(it) }.filter { it.isDeleted }
            targetClips.forEach { deleteLocalClipFilesBothDirs(it.id) }

            if (clipIds.isNotEmpty()) prismDao.hardDeleteTrashedClipsByIds(clipIds)
            if (folderIds.isNotEmpty()) prismDao.hardDeleteTrashedFoldersByIds(folderIds)
            if (pinIds.isNotEmpty()) prismDao.hardDeleteTrashedPinsByIds(pinIds)

            val remoteClipIds = clipIds.filterNot { localOnlyClipIds.contains(it.lowercase(Locale.ROOT)) }
            val remoteFolderIds = folderIds.filterNot { localOnlyFolderIds.contains(it.lowercase(Locale.ROOT)) }
            val remotePinIds = pinIds.filterNot { localOnlyPinIds.contains(it.lowercase(Locale.ROOT)) }
            clipIds.forEach { localOnlyClipIds.remove(it.lowercase(Locale.ROOT)) }
            folderIds.forEach { localOnlyFolderIds.remove(it.lowercase(Locale.ROOT)) }
            pinIds.forEach { localOnlyPinIds.remove(it.lowercase(Locale.ROOT)) }
            saveLocalOnlyIds()

            if (_isLocalOnlyMode.value) return@launch
            if (remoteClipIds.isEmpty() && remoteFolderIds.isEmpty() && remotePinIds.isEmpty()) return@launch
            val handler = syncHandler ?: return@launch
            val uid = currentUserId
            if (uid.isBlank() || uid == "guest") return@launch
            val rpcRes = handler.purgeTrashRemote(remoteClipIds, remoteFolderIds, remotePinIds, purgeAll = false)
            val storagePaths = (targetClips.mapNotNull { it.storagePath } + (rpcRes?.storagePaths ?: emptyList()))
                .filter { it.isNotBlank() }
                .distinct()
            storagePaths.forEach { handler.deleteRemoteClipImage(it) }
        }
    }

    fun emptyTrash() {
        scope.launch(Dispatchers.IO) {
            val localTrashedClips = _trashedClips.value
            localTrashedClips.forEach {
                deleteLocalClipFilesBothDirs(it.id)
                localOnlyClipIds.remove(it.id.lowercase(Locale.ROOT))
            }
            _trashedFolders.value.forEach { localOnlyFolderIds.remove(it.id.lowercase(Locale.ROOT)) }
            _trashedPinnedSites.value.forEach { localOnlyPinIds.remove(it.id.lowercase(Locale.ROOT)) }
            saveLocalOnlyIds()
            prismDao.hardDeleteAllTrashedClips()
            prismDao.hardDeleteAllTrashedFolders()
            prismDao.hardDeleteAllTrashedPins()

            if (_isLocalOnlyMode.value) return@launch
            val handler = syncHandler ?: return@launch
            val uid = currentUserId
            if (uid.isBlank() || uid == "guest") return@launch
            val rpcRes = handler.purgeTrashRemote(emptyList(), emptyList(), emptyList(), purgeAll = true)
            val storagePaths = (localTrashedClips.mapNotNull { it.storagePath } + (rpcRes?.storagePaths ?: emptyList()))
                .filter { it.isNotBlank() }
                .distinct()
            storagePaths.forEach { handler.deleteRemoteClipImage(it) }
        }
    }

    // MARK: - Hierarchical Vault Folders

    fun childFolders(parentId: String?): List<PrismFolder> =
        _folders.value.filter { it.parentId == parentId }

    fun folderById(folderId: String?): PrismFolder? =
        if (folderId.isNullOrBlank()) null else _folders.value.firstOrNull { it.id == folderId }

    fun folderBreadcrumb(folderId: String?): List<PrismFolder> {
        val chain = mutableListOf<PrismFolder>()
        val visited = mutableSetOf<String>()
        var cursor = folderId
        while (!cursor.isNullOrBlank() && visited.add(cursor)) {
            val f = folderById(cursor) ?: break
            chain.add(f)
            cursor = f.parentId
        }
        return chain.reversed()
    }

    fun descendantFolderIds(folderId: String): Set<String> {
        val result = linkedSetOf(folderId)
        val queue = ArrayDeque<String>()
        queue.add(folderId)
        while (queue.isNotEmpty()) {
            val cur = queue.removeFirst()
            for (child in _folders.value) {
                if (child.parentId == cur && result.add(child.id)) {
                    queue.add(child.id)
                }
            }
        }
        return result
    }

    fun flattenedFolderHierarchy(excludingRootId: String? = null): List<PrismFolderNode> {
        val excluded = if (excludingRootId != null) descendantFolderIds(excludingRootId) else emptySet()
        val result = mutableListOf<PrismFolderNode>()
        val visited = mutableSetOf<String>()
        fun walk(parentId: String?, depth: Int) {
            for (f in _folders.value) {
                if (f.parentId == parentId && !excluded.contains(f.id) && visited.add(f.id)) {
                    result.add(PrismFolderNode(f, depth))
                    walk(f.id, depth + 1)
                }
            }
        }
        walk(null, 0)
        for (f in _folders.value) {
            if (!excluded.contains(f.id) && visited.add(f.id)) {
                result.add(PrismFolderNode(f, 0))
                walk(f.id, 1)
            }
        }
        return result
    }

    fun clipCount(folderId: String?, includeSubfolders: Boolean = true): Int {
        if (folderId == null) return _clips.value.count { it.folderId == null }
        return if (includeSubfolders) {
            val ids = descendantFolderIds(folderId)
            _clips.value.count { it.folderId != null && ids.contains(it.folderId) }
        } else {
            _clips.value.count { it.folderId == folderId }
        }
    }

    fun createFolder(
        name: String = PrismFolder.DEFAULT_NAME,
        parentId: String? = null,
        colorHex: String = PrismFolder.DEFAULT_COLOR_HEX
    ): PrismFolder {
        val now = System.currentTimeMillis()
        val validatedParent = parentId?.takeIf { folderById(it) != null }
        val siblingMax = childFolders(validatedParent).maxOfOrNull { it.sortOrder } ?: -1
        val localOnly = _isLocalOnlyMode.value
        val created = PrismFolder(
            id = UUID.randomUUID().toString().lowercase(Locale.ROOT),
            userId = if (localOnly) null else currentUserId.takeIf { it != "guest" },
            parentId = validatedParent,
            name = name.trim().ifBlank { PrismFolder.DEFAULT_NAME },
            colorHex = colorHex.ifBlank { PrismFolder.DEFAULT_COLOR_HEX },
            sortOrder = siblingMax + 1,
            createdAt = Instant.ofEpochMilli(now).toString(),
            updatedAt = Instant.ofEpochMilli(now).toString()
        )
        if (localOnly) {
            localOnlyFolderIds.add(created.id.lowercase(Locale.ROOT))
            saveLocalOnlyIds()
        }
        scope.launch(Dispatchers.IO) {
            prismDao.upsertFolder(created.toEntity(createdMs = now, updatedMs = now, isDirty = !localOnly))
            pushFolderIfAuthenticated(created)
        }
        return created
    }

    fun updateFolder(
        folderId: String,
        name: String? = null,
        colorHex: String? = null,
        updateParent: Boolean = false,
        newParentId: String? = null
    ) {
        scope.launch(Dispatchers.IO) {
            val existing = prismDao.getFolderById(folderId) ?: return@launch
            if (existing.isDeleted) return@launch
            val resolvedName = name?.trim()?.ifBlank { PrismFolder.DEFAULT_NAME } ?: existing.name
            val resolvedColor = colorHex?.ifBlank { existing.colorHex } ?: existing.colorHex
            var resolvedParent = existing.parentId
            if (updateParent) {
                if (newParentId == null) {
                    resolvedParent = null
                } else {
                    val forbidden = descendantFolderIds(folderId)
                    if (!forbidden.contains(newParentId) && folderById(newParentId) != null) {
                        resolvedParent = newParentId
                    }
                }
            }
            val now = System.currentTimeMillis()
            val updated = existing.copy(
                name = resolvedName,
                colorHex = resolvedColor,
                parentId = resolvedParent,
                updatedAtMs = now,
                isDirty = true
            )
            prismDao.upsertFolder(updated)
            pushFolderIfAuthenticated(updated.toDomain())
        }
    }

    fun moveClips(clipIds: Collection<String>, targetFolderId: String?) {
        if (clipIds.isEmpty()) return
        scope.launch(Dispatchers.IO) {
            val validTarget = targetFolderId?.takeIf { prismDao.getFolderById(it)?.isDeleted == false }
            val now = System.currentTimeMillis()
            val changed = mutableListOf<PrismClipEntity>()
            for (cid in clipIds) {
                val existing = prismDao.getClipById(cid) ?: continue
                if (!existing.isDeleted && existing.folderId != validTarget) {
                    changed.add(existing.copy(folderId = validTarget, updatedAtMs = now, isDirty = true))
                }
            }
            if (changed.isNotEmpty()) {
                prismDao.upsertClips(changed)
                changed.forEach { pushClipIfAuthenticated(it.toDomain()) }
            }
        }
    }

    /**
     * Deletes a folder either safely ([deleteContents] = false, re-parenting direct clips and child folders)
     * or recursively ([deleteContents] = true, soft-deleting the folder, subfolders, and contained clips to Trash).
     */
    fun deleteFolder(folderId: String, deleteContents: Boolean = false) {
        scope.launch(Dispatchers.IO) {
            val target = prismDao.getFolderById(folderId) ?: return@launch
            if (target.isDeleted) return@launch
            val now = System.currentTimeMillis()

            if (deleteContents) {
                val subtreeIds = descendantFolderIds(folderId)
                val deletedClips = _clips.value
                    .filter { it.folderId != null && subtreeIds.contains(it.folderId) }
                    .mapNotNull { c ->
                        prismDao.getClipById(c.id)?.takeIf { !it.isDeleted }?.copy(
                            isDeleted = true,
                            updatedAtMs = now,
                            isDirty = true
                        )
                    }
                val deletedFolders = prismDao.getActiveFolders()
                    .filter { subtreeIds.contains(it.id) }
                    .map { it.copy(isDeleted = true, updatedAtMs = now, isDirty = true) }

                if (_focusedVaultClipId.value != null && deletedClips.any { it.id == _focusedVaultClipId.value }) {
                    _focusedVaultClipId.value = null
                }

                if (deletedClips.isNotEmpty()) prismDao.upsertClips(deletedClips)
                if (deletedFolders.isNotEmpty()) prismDao.upsertFolders(deletedFolders)

                deletedClips.forEach { pushClipIfAuthenticated(it.toDomain()) }
                deletedFolders.forEach { pushFolderIfAuthenticated(it.toDomain()) }
                return@launch
            }

            val fallbackParent = target.parentId

            val affectedClips = _clips.value.filter { it.folderId == folderId }.mapNotNull { c ->
                prismDao.getClipById(c.id)?.copy(folderId = fallbackParent, updatedAtMs = now, isDirty = true)
            }
            val affectedSubfolders = prismDao.getActiveFolders().filter { it.parentId == folderId }.map { sf ->
                sf.copy(parentId = fallbackParent, updatedAtMs = now, isDirty = true)
            }
            val deletedFolder = target.copy(isDeleted = true, updatedAtMs = now, isDirty = true)

            if (affectedClips.isNotEmpty()) prismDao.upsertClips(affectedClips)
            if (affectedSubfolders.isNotEmpty()) prismDao.upsertFolders(affectedSubfolders)
            prismDao.upsertFolder(deletedFolder)

            affectedClips.forEach { pushClipIfAuthenticated(it.toDomain()) }
            affectedSubfolders.forEach { pushFolderIfAuthenticated(it.toDomain()) }
            pushFolderIfAuthenticated(deletedFolder.toDomain())
        }
    }

    // MARK: - Pinned Speed Dial

    fun isPinned(url: String): Boolean {
        val dom = PrismSearchEngine.extractCleanDomain(url)
        return _pinnedSites.value.any { it.url.equals(url, ignoreCase = true) || it.domain == dom }
    }

    fun togglePinSite(title: String, url: String) {
        scope.launch(Dispatchers.IO) {
            val all = prismDao.getAllPinnedSites()
            val existing = all.firstOrNull { !it.isDeleted && it.url.equals(url, ignoreCase = true) }
            val now = System.currentTimeMillis()
            if (existing != null) {
                val removed = existing.copy(isDeleted = true, updatedAtMs = now, isDirty = true)
                prismDao.upsertPinnedSite(removed)
                pushPinIfAuthenticated(removed.toDomain())
            } else {
                val localOnly = _isLocalOnlyMode.value
                val uid = if (localOnly) "local" else (currentUserId.takeIf { it != "guest" } ?: "local")
                val created = PrismPinnedSite(
                    id = PrismPinnedSite.deterministicId(uid, url),
                    userId = if (localOnly) null else currentUserId.takeIf { it != "guest" },
                    title = title.ifBlank { PrismSearchEngine.extractCleanDomain(url) },
                    url = url,
                    displayOrder = _pinnedSites.value.size,
                    createdAt = Instant.ofEpochMilli(now).toString(),
                    updatedAt = Instant.ofEpochMilli(now).toString()
                )
                if (localOnly) {
                    localOnlyPinIds.add(created.id.lowercase(Locale.ROOT))
                    saveLocalOnlyIds()
                }
                prismDao.upsertPinnedSite(created.toEntity(createdMs = now, updatedMs = now, isDirty = !localOnly))
                pushPinIfAuthenticated(created)
            }
        }
    }

    fun deletePinnedSite(pinId: String) {
        scope.launch(Dispatchers.IO) {
            val existing = prismDao.getAllPinnedSites().firstOrNull { it.id == pinId } ?: return@launch
            val now = System.currentTimeMillis()
            val removed = existing.copy(isDeleted = true, updatedAtMs = now, isDirty = true)
            prismDao.upsertPinnedSite(removed)
            pushPinIfAuthenticated(removed.toDomain())
        }
    }

    // MARK: - Supabase Cloud Sync

    fun syncWithSupabase(userId: String = currentUserId) {
        if (_isLocalOnlyMode.value) return
        if (userId.isBlank() || userId == "guest") return
        currentUserId = userId
        val handler = syncHandler ?: return

        scope.launch(Dispatchers.IO) {
            if (_isLocalOnlyMode.value) return@launch
            // 1. Push dirty local rows first (folders first so clips FK is valid on remote), skipping local-only items
            for (dirtyFolder in prismDao.getDirtyFolders()) {
                if (localOnlyFolderIds.contains(dirtyFolder.id.lowercase(Locale.ROOT))) {
                    prismDao.upsertFolder(dirtyFolder.copy(isDirty = false))
                    continue
                }
                val domain = dirtyFolder.toDomain().copy(userId = userId)
                if (handler.upsertFolder(domain)) {
                    prismDao.upsertFolder(dirtyFolder.copy(userId = userId, isDirty = false))
                }
            }
            for (dirty in prismDao.getDirtyClips()) {
                if (localOnlyClipIds.contains(dirty.id.lowercase(Locale.ROOT))) {
                    prismDao.upsertClip(dirty.copy(isDirty = false))
                    continue
                }
                val domain = dirty.toDomain().copy(userId = userId)
                if (handler.upsertClip(domain)) {
                    prismDao.upsertClip(dirty.copy(userId = userId, isDirty = false))
                }
            }

            // 2. Pull incremental deltas via `updated_at` watermark
            val folderWm = prefs.getString("folders_watermark_$userId", null)
            val remoteFolders = handler.fetchFoldersDelta(userId, folderWm)
            if (remoteFolders.isNotEmpty()) {
                var maxFolderIso: String? = folderWm
                val folderEntities = remoteFolders.map { rf ->
                    if (!rf.updatedAt.isNullOrBlank() && (maxFolderIso == null || rf.updatedAt!! > maxFolderIso!!)) {
                        maxFolderIso = rf.updatedAt
                    }
                    rf.toEntity(isDirty = false)
                }
                prismDao.upsertFolders(folderEntities)
                if (!maxFolderIso.isNullOrBlank()) {
                    prefs.edit().putString("folders_watermark_$userId", maxFolderIso).apply()
                }
            }
            val clipWm = prefs.getString("clips_watermark_$userId", null)
            val remoteClips = handler.fetchClipsDelta(userId, clipWm)
            if (remoteClips.isNotEmpty()) {
                var maxIso: String? = clipWm
                val entities = remoteClips.map { rc ->
                    if (!rc.updatedAt.isNullOrBlank() && (maxIso == null || rc.updatedAt!! > maxIso!!)) {
                        maxIso = rc.updatedAt
                    }
                    rc.toEntity(isDirty = false)
                }
                prismDao.upsertClips(entities)
                if (!maxIso.isNullOrBlank()) {
                    prefs.edit().putString("clips_watermark_$userId", maxIso).apply()
                }
            }

            val pinWm = prefs.getString("pins_watermark_$userId", null)
            val remotePins = handler.fetchPinnedSitesDelta(userId, pinWm)
            if (remotePins.isNotEmpty()) {
                var maxPinIso: String? = pinWm
                val pinEntities = remotePins.map { rp ->
                    if (!rp.updatedAt.isNullOrBlank() && (maxPinIso == null || rp.updatedAt!! > maxPinIso!!)) {
                        maxPinIso = rp.updatedAt
                    }
                    rp.toEntity(isDirty = false)
                }
                prismDao.upsertPinnedSites(pinEntities)
                if (!maxPinIso.isNullOrBlank()) {
                    prefs.edit().putString("pins_watermark_$userId", maxPinIso).apply()
                }
            }
        }
    }

    private suspend fun pushClipIfAuthenticated(clip: PrismClip) {
        if (_isLocalOnlyMode.value || localOnlyClipIds.contains(clip.id.lowercase(Locale.ROOT))) {
            prismDao.getClipById(clip.id)?.let { if (it.isDirty) prismDao.upsertClip(it.copy(isDirty = false)) }
            return
        }
        val uid = currentUserId
        if (uid.isBlank() || uid == "guest") return
        val handler = syncHandler ?: return
        val ok = handler.upsertClip(clip.copy(userId = uid))
        if (ok) {
            prismDao.getClipById(clip.id)?.let { prismDao.upsertClip(it.copy(userId = uid, isDirty = false)) }
        }
    }

    private suspend fun pushFolderIfAuthenticated(folder: PrismFolder) {
        if (_isLocalOnlyMode.value || localOnlyFolderIds.contains(folder.id.lowercase(Locale.ROOT))) {
            prismDao.getFolderById(folder.id)?.let { if (it.isDirty) prismDao.upsertFolder(it.copy(isDirty = false)) }
            return
        }
        val uid = currentUserId
        if (uid.isBlank() || uid == "guest") return
        val handler = syncHandler ?: return
        val ok = handler.upsertFolder(folder.copy(userId = uid))
        if (ok) {
            prismDao.getFolderById(folder.id)?.let { prismDao.upsertFolder(it.copy(userId = uid, isDirty = false)) }
        }
    }

    private suspend fun pushPinIfAuthenticated(pin: PrismPinnedSite) {
        if (_isLocalOnlyMode.value || localOnlyPinIds.contains(pin.id.lowercase(Locale.ROOT))) {
            prismDao.getPinnedSiteById(pin.id)?.let { if (it.isDirty) prismDao.upsertPinnedSite(it.copy(isDirty = false)) }
            return
        }
        val uid = currentUserId
        if (uid.isBlank() || uid == "guest") return
        val handler = syncHandler ?: return
        val canonicalId = PrismPinnedSite.deterministicId(uid, pin.url)
        handler.upsertPinnedSite(pin.copy(id = canonicalId, userId = uid))
    }

    private fun parseIsoMs(iso: String?): Long {
        if (iso.isNullOrBlank()) return System.currentTimeMillis()
        return try {
            Instant.parse(iso).toEpochMilli()
        } catch (_: Exception) {
            System.currentTimeMillis()
        }
    }

    private fun PrismClip.toEntity(
        createdMs: Long = parseIsoMs(createdAt),
        updatedMs: Long = parseIsoMs(updatedAt),
        isDirty: Boolean = false
    ) = PrismClipEntity(
        id = id,
        userId = userId,
        clipType = clipType,
        title = title,
        sourceUrl = sourceUrl,
        domain = domain,
        contentText = contentText,
        userNote = userNote,
        tagsCsv = tags.joinToString(","),
        previewImageUrl = previewImageUrl,
        storagePath = storagePath,
        imageWidth = imageWidth,
        imageHeight = imageHeight,
        isFavorite = isFavorite,
        isDeleted = isDeleted,
        tagdosNoteId = tagdosNoteId,
        folderId = folderId,
        createdAtMs = createdMs,
        updatedAtMs = updatedMs,
        isDirty = isDirty
    )

    private fun PrismClipEntity.toDomain() = PrismClip(
        id = id,
        userId = userId,
        clipType = clipType,
        title = title,
        sourceUrl = sourceUrl,
        domain = domain,
        contentText = contentText,
        userNote = userNote,
        tags = tagsCsv.split(',').map { it.trim() }.filter { it.isNotBlank() },
        previewImageUrl = previewImageUrl,
        storagePath = storagePath,
        imageWidth = imageWidth,
        imageHeight = imageHeight,
        isFavorite = isFavorite,
        isDeleted = isDeleted,
        tagdosNoteId = tagdosNoteId,
        folderId = folderId,
        createdAt = Instant.ofEpochMilli(createdAtMs).toString(),
        updatedAt = Instant.ofEpochMilli(updatedAtMs).toString()
    )

    private fun PrismFolder.toEntity(
        createdMs: Long = parseIsoMs(createdAt),
        updatedMs: Long = parseIsoMs(updatedAt),
        isDirty: Boolean = false
    ) = PrismFolderEntity(
        id = id,
        userId = userId,
        parentId = if (parentId == id) null else parentId,
        name = name.ifBlank { PrismFolder.DEFAULT_NAME },
        colorHex = colorHex.ifBlank { PrismFolder.DEFAULT_COLOR_HEX },
        sortOrder = sortOrder,
        isDeleted = isDeleted,
        createdAtMs = createdMs,
        updatedAtMs = updatedMs,
        isDirty = isDirty
    )

    private fun PrismFolderEntity.toDomain() = PrismFolder(
        id = id,
        userId = userId,
        parentId = parentId,
        name = name,
        colorHex = colorHex,
        sortOrder = sortOrder,
        isDeleted = isDeleted,
        createdAt = Instant.ofEpochMilli(createdAtMs).toString(),
        updatedAt = Instant.ofEpochMilli(updatedAtMs).toString()
    )

    private fun PrismPinnedSite.toEntity(
        createdMs: Long = parseIsoMs(createdAt),
        updatedMs: Long = parseIsoMs(updatedAt),
        isDirty: Boolean = false
    ) = PrismPinnedSiteEntity(
        id = id,
        userId = userId,
        title = title,
        url = url,
        domain = domain,
        iconUrl = iconUrl,
        displayOrder = displayOrder,
        isDeleted = isDeleted,
        createdAtMs = createdMs,
        updatedAtMs = updatedMs,
        isDirty = isDirty
    )

    private fun PrismPinnedSiteEntity.toDomain() = PrismPinnedSite(
        id = id,
        userId = userId,
        title = title,
        url = url,
        domain = domain,
        iconUrl = iconUrl,
        displayOrder = displayOrder,
        isDeleted = isDeleted,
        createdAt = Instant.ofEpochMilli(createdAtMs).toString(),
        updatedAt = Instant.ofEpochMilli(updatedAtMs).toString()
    )

    private fun PrismHistoryEntity.toDomain() = PrismHistoryEntry(
        id = id,
        url = url,
        title = title,
        domain = domain,
        visitCount = visitCount,
        lastVisitedAtMs = lastVisitedAtMs
    )
}
