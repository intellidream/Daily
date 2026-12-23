package com.intellidream.daily.presentation.poesis

import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.BasicTextField
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.filled.ArrowBack
import androidx.compose.material.icons.filled.Add
import androidx.compose.material.icons.filled.AutoStories
import androidx.compose.material.icons.filled.Favorite
import androidx.compose.material.icons.filled.Mic
import androidx.compose.material.icons.filled.Visibility
import androidx.compose.material.icons.filled.VisibilityOff
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.material3.VerticalDivider
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.SolidColor
import androidx.compose.ui.platform.LocalConfiguration
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.glance.appwidget.updateAll
import com.intellidream.daily.database.PoesisRepository
import com.intellidream.daily.database.TagdosRepository
import com.intellidream.daily.designsystem.LcarsSegmentedRule
import com.intellidream.daily.designsystem.LcarsSoundEngine
import com.intellidream.daily.designsystem.LocalDailySkin
import com.intellidream.daily.designsystem.LocalLcarsPalette
import com.intellidream.daily.glance.DailyPoesisGlanceWidget
import com.intellidream.daily.model.PoesisEntry
import com.intellidream.daily.model.PoesisEntryKind
import com.intellidream.daily.model.PoesisStardate
import com.intellidream.daily.model.PoesisStyle
import com.intellidream.daily.network.SupabaseClientManager
import io.github.jan.supabase.auth.auth
import com.intellidream.daily.network.PoesisRemoteService
import com.intellidream.daily.presentation.loreen.LoreenFontFamily
import kotlinx.coroutines.launch

object PoesisDeepLinkState {
    var pendingEntryId by mutableStateOf<String?>(null)
    var pendingAutoDictate by mutableStateOf(false)
}

@Composable
fun PoesisMainView(
    isLoreenVeilGlobal: Boolean,
    initialEntryId: String? = null,
    autoStartDictation: Boolean = false,
    onNavigateBack: () -> Unit
) {
    val context = LocalContext.current
    val scope = rememberCoroutineScope()
    val repo = remember(context) { PoesisRepository(context) }
    val remote = remember { PoesisRemoteService() }
    val tagdosRepo = remember(context) { TagdosRepository(com.intellidream.daily.database.DailyDatabase.getDatabase(context).tagdosDao()) }

    val entries by repo.entriesFlow.collectAsState(initial = emptyList())
    val skin = LocalDailySkin.current
    val isLcars = skin.isLcars
    val p = LocalLcarsPalette.current
    val accent = if (isLcars) p.primary else Color(0xFFC4B5FD)
    val isWide = LocalConfiguration.current.screenWidthDp >= 640

    var selectedEntryId by remember(initialEntryId) { mutableStateOf(initialEntryId) }
    var editingEntry by remember { mutableStateOf<PoesisEntry?>(null) }
    var editorAutoMic by remember { mutableStateOf(false) }
    var filterKind by remember { mutableStateOf<PoesisEntryKind?>(null) }
    var draftsOnly by remember { mutableStateOf(false) }
    var searchQuery by remember { mutableStateOf("") }
    var isPeeking by remember { mutableStateOf(false) }

    suspend fun syncCloud(force: Boolean) {
        if (!repo.shouldSyncNow(force)) return
        val userId: String = SupabaseClientManager.client.auth.currentUserOrNull()?.id ?: return
        repo.getDirtyCollections().forEach { c ->
            if (remote.upsertCollection(c.copy(userId = userId))) repo.markCollectionClean(c.id)
        }
        repo.getDirtyEntries().forEach { e ->
            if (remote.upsertEntry(e.copy(userId = userId))) repo.markEntryClean(e.id)
        }
        remote.fetchCollectionsDelta(userId, repo.getCollectionsWatermark())?.let { repo.applyRemoteCollections(it) }
        remote.fetchEntriesDelta(userId, repo.getEntriesWatermark())?.let { repo.applyRemoteEntries(it) }
        runCatching { DailyPoesisGlanceWidget().updateAll(context) }
    }

    LaunchedEffect(Unit) {
        if (autoStartDictation) {
            editorAutoMic = true
            editingEntry = PoesisEntry(entryKind = PoesisEntryKind.POEM, style = PoesisStyle.defaultFor(PoesisEntryKind.POEM))
        }
        syncCloud(force = false)
    }

    val filtered = remember(entries, filterKind, draftsOnly, searchQuery) {
        val q = searchQuery.trim().lowercase()
        entries.filter { e ->
            if (filterKind != null && e.entryKind != filterKind) return@filter false
            if (draftsOnly && !e.isDraft) return@filter false
            if (q.isNotEmpty() && !e.title.lowercase().contains(q) && !e.body.lowercase().contains(q)) return@filter false
            true
        }
    }

    editingEntry?.let { draft ->
        PoesisEditorView(
            initialEntry = draft,
            autoStartDictation = editorAutoMic,
            onSave = { updated ->
                scope.launch {
                    val userId: String? = SupabaseClientManager.client.auth.currentUserOrNull()?.id
                    val saved = repo.upsertEntry(updated, userId) { cols, dirtyEntries ->
                        if (userId != null) {
                            cols.forEach { if (remote.upsertCollection(it.copy(userId = userId))) repo.markCollectionClean(it.id) }
                            dirtyEntries.forEach { if (remote.upsertEntry(it.copy(userId = userId))) repo.markEntryClean(it.id) }
                        }
                        runCatching { DailyPoesisGlanceWidget().updateAll(context) }
                    }
                    selectedEntryId = saved.id
                }
            },
            onClose = { editingEntry = null; editorAutoMic = false }
        )
        return
    }

    val activeEntry = entries.firstOrNull { it.id == selectedEntryId }

    val listPane: @Composable (Modifier) -> Unit = { mod ->
        Column(
            modifier = mod
                .fillMaxHeight()
                .background(if (isLcars) Color.Black else Color(0xFF070B14))
        ) {
            // Header
            Row(
                modifier = Modifier.fillMaxWidth().padding(horizontal = 16.dp, vertical = 12.dp),
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(10.dp)
            ) {
                Box(
                    modifier = Modifier
                        .size(34.dp)
                        .clip(if (isLcars) RoundedCornerShape(topStart = 14.dp, bottomStart = 14.dp, topEnd = 3.dp, bottomEnd = 3.dp) else CircleShape)
                        .background(if (isLcars) p.secondary else Color.White.copy(alpha = 0.08f))
                        .clickable {
                            if (isLcars) LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.BACK)
                            onNavigateBack()
                        },
                    contentAlignment = Alignment.Center
                ) {
                    Icon(Icons.AutoMirrored.Filled.ArrowBack, null, tint = if (isLcars) p.textOnPill else Color.White, modifier = Modifier.size(16.dp))
                }
                Column(modifier = Modifier.weight(1f)) {
                    Text(
                        text = if (isLcars) "PERSONAL LOG" else "Poesis",
                        color = if (isLcars) p.textPrimary else Color.White,
                        fontSize = 20.sp,
                        fontWeight = FontWeight.Bold,
                        fontFamily = if (isLcars) FontFamily.Default else FontFamily.Serif
                    )
                    Text(
                        text = if (isLcars) PoesisStardate.displayString(System.currentTimeMillis()) else "Poetry, Prose & Journal",
                        color = if (isLcars) p.textMuted else Color.White.copy(alpha = 0.55f),
                        fontSize = 10.5.sp,
                        fontFamily = if (isLcars) FontFamily.Monospace else FontFamily.Default
                    )
                }
                if (isLoreenVeilGlobal || entries.any { it.isVeiled }) {
                    Icon(
                        imageVector = if (isPeeking) Icons.Filled.Visibility else Icons.Filled.VisibilityOff,
                        contentDescription = "Peek",
                        tint = if (isPeeking) Color(0xFF34D399) else accent,
                        modifier = Modifier.size(22.dp).clickable { isPeeking = !isPeeking }
                    )
                }
                Box(
                    modifier = Modifier.size(34.dp).clip(CircleShape).background(if (isLcars) p.tertiary else accent)
                        .clickable {
                            editorAutoMic = true
                            editingEntry = PoesisEntry(entryKind = filterKind ?: PoesisEntryKind.POEM)
                        },
                    contentAlignment = Alignment.Center
                ) {
                    Icon(Icons.Filled.Mic, "Dictate", tint = Color.Black, modifier = Modifier.size(17.dp))
                }
                Box(
                    modifier = Modifier.size(34.dp).clip(CircleShape).background(if (isLcars) p.primary else Color.White)
                        .clickable {
                            editorAutoMic = false
                            editingEntry = PoesisEntry(entryKind = filterKind ?: PoesisEntryKind.POEM)
                        },
                    contentAlignment = Alignment.Center
                ) {
                    Icon(Icons.Filled.Add, "New", tint = Color.Black, modifier = Modifier.size(18.dp))
                }
            }

            if (isLcars) {
                LcarsSegmentedRule(label = "PERSONAL LOG // FOLIO", palette = p, modifier = Modifier.padding(horizontal = 16.dp))
                Spacer(Modifier.height(8.dp))
            }

            // Search
            BasicTextField(
                value = searchQuery,
                onValueChange = { searchQuery = it },
                textStyle = TextStyle(color = Color.White, fontSize = 13.sp),
                cursorBrush = SolidColor(accent),
                decorationBox = { inner ->
                    if (searchQuery.isEmpty()) Text(if (isLcars) "SEARCH LOGS..." else "Search poems, prose, journal…", color = Color.White.copy(alpha = 0.4f), fontSize = 13.sp)
                    inner()
                },
                modifier = Modifier
                    .fillMaxWidth()
                    .padding(horizontal = 16.dp)
                    .clip(RoundedCornerShape(if (isLcars) 6.dp else 10.dp))
                    .background(Color.White.copy(alpha = 0.06f))
                    .padding(horizontal = 12.dp, vertical = 9.dp)
            )

            // Filter Chips
            Row(
                modifier = Modifier
                    .fillMaxWidth()
                    .horizontalScroll(rememberScrollState())
                    .padding(horizontal = 16.dp, vertical = 10.dp),
                horizontalArrangement = Arrangement.spacedBy(6.dp)
            ) {
                PoesisFilterChip("All", filterKind == null && !draftsOnly, accent) { filterKind = null; draftsOnly = false }
                PoesisEntryKind.entries.forEach { k ->
                    PoesisFilterChip(if (isLcars) k.lcarsLabel else k.displayName, filterKind == k, accent) {
                        filterKind = if (filterKind == k) null else k
                    }
                }
                PoesisFilterChip("Drafts", draftsOnly, accent) { draftsOnly = !draftsOnly }
            }

            LazyColumn(
                modifier = Modifier.weight(1f).fillMaxWidth(),
                contentPadding = androidx.compose.foundation.layout.PaddingValues(horizontal = 16.dp, vertical = 6.dp),
                verticalArrangement = Arrangement.spacedBy(10.dp)
            ) {
                if (filtered.isEmpty()) {
                    item {
                        Column(
                            modifier = Modifier.fillMaxWidth().padding(vertical = 48.dp),
                            horizontalAlignment = Alignment.CenterHorizontally,
                            verticalArrangement = Arrangement.spacedBy(8.dp)
                        ) {
                            Icon(Icons.Filled.AutoStories, null, tint = accent.copy(alpha = 0.5f), modifier = Modifier.size(36.dp))
                            Text(if (isLcars) "ARCHIVE EMPTY" else "No entries yet", color = Color.White, fontWeight = FontWeight.Bold)
                            Text("Tap + to write or mic to dictate in RO/EN.", color = Color.White.copy(alpha = 0.55f), fontSize = 12.sp)
                        }
                    }
                } else {
                    items(filtered, key = { it.id }) { entry ->
                        val veiled = (isLoreenVeilGlobal || entry.isVeiled) && !isPeeking
                        val selected = isWide && entry.id == selectedEntryId
                        Column(
                            modifier = Modifier
                                .fillMaxWidth()
                                .clip(RoundedCornerShape(if (isLcars) 10.dp else 16.dp))
                                .background(
                                    when {
                                        isLcars && selected -> p.surfaceElevated
                                        isLcars -> p.surface
                                        selected -> accent.copy(alpha = 0.16f)
                                        else -> Color.White.copy(alpha = 0.045f)
                                    }
                                )
                                .clickable { selectedEntryId = entry.id }
                                .padding(13.dp),
                            verticalArrangement = Arrangement.spacedBy(5.dp)
                        ) {
                            Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                                Text(
                                    text = if (isLcars) entry.entryKind.lcarsLabel else entry.entryKind.displayName,
                                    color = if (isLcars) p.textOnPill else accent,
                                    fontSize = 9.5.sp,
                                    fontWeight = FontWeight.Bold,
                                    modifier = Modifier.clip(CircleShape).background(if (isLcars) p.secondary else accent.copy(alpha = 0.18f)).padding(horizontal = 6.dp, vertical = 2.dp)
                                )
                                if (entry.isFavorite) Icon(Icons.Filled.Favorite, null, tint = Color(0xFFEC4899), modifier = Modifier.size(11.dp))
                                if (veiled) Icon(Icons.Filled.VisibilityOff, null, tint = accent, modifier = Modifier.size(11.dp))
                                if (entry.isDraft) Text("DRAFT", color = Color(0xFFFF9800), fontSize = 8.5.sp, fontWeight = FontWeight.Black)
                                Spacer(Modifier.weight(1f))
                                Text(
                                    text = if (isLcars) "SD ${entry.stardate}" else entry.writtenAt.take(10),
                                    color = Color.White.copy(alpha = 0.45f),
                                    fontSize = 10.sp,
                                    fontFamily = if (isLcars) FontFamily.Monospace else FontFamily.Default
                                )
                            }
                            Text(
                                text = entry.displayTitle,
                                color = Color.White,
                                fontSize = 15.5.sp,
                                fontWeight = FontWeight.Bold,
                                fontFamily = if (veiled) LoreenFontFamily else FontFamily.Serif,
                                maxLines = 1,
                                overflow = TextOverflow.Ellipsis
                            )
                            if (entry.excerpt.isNotBlank()) {
                                Text(
                                    text = entry.excerpt,
                                    color = Color.White.copy(alpha = 0.68f),
                                    fontSize = 12.5.sp,
                                    lineHeight = 17.sp,
                                    fontFamily = if (veiled) LoreenFontFamily else FontFamily.Serif,
                                    maxLines = 3,
                                    overflow = TextOverflow.Ellipsis
                                )
                            }
                        }
                    }
                }
            }
        }
    }

    if (isWide) {
        Row(modifier = Modifier.fillMaxSize()) {
            listPane(Modifier.width(340.dp))
            VerticalDivider(color = if (isLcars) p.primary.copy(alpha = 0.35f) else Color.White.copy(alpha = 0.1f))
            if (activeEntry != null) {
                PoesisFolioReaderView(
                    entry = activeEntry,
                    isLoreenVeilGlobal = isLoreenVeilGlobal,
                    isPeeking = isPeeking,
                    onEdit = { editorAutoMic = false; editingEntry = activeEntry },
                    onToggleFavorite = { scope.launch { repo.toggleFavorite(activeEntry.id) } },
                    onToggleVeil = { scope.launch { repo.toggleVeiled(activeEntry.id) } },
                    onSendToTagdos = {
                        scope.launch {
                            tagdosRepo.createQuickNote(
                                title = activeEntry.displayTitle,
                                content = activeEntry.body
                            )
                        }
                    },
                    onDelete = {
                        scope.launch {
                            repo.softDeleteEntry(activeEntry.id)
                            selectedEntryId = null
                        }
                    },
                    modifier = Modifier.weight(1f)
                )
            } else {
                Box(modifier = Modifier.weight(1f).fillMaxHeight().background(if (isLcars) Color.Black else Color(0xFF070B14)), contentAlignment = Alignment.Center) {
                    Text(if (isLcars) "SELECT A PERSONAL LOG" else "Select an entry to read in Folio view", color = Color.White.copy(alpha = 0.55f), fontFamily = FontFamily.Serif)
                }
            }
        }
    } else {
        if (activeEntry != null) {
            PoesisFolioReaderView(
                entry = activeEntry,
                isLoreenVeilGlobal = isLoreenVeilGlobal,
                isPeeking = isPeeking,
                onEdit = { editorAutoMic = false; editingEntry = activeEntry },
                onToggleFavorite = { scope.launch { repo.toggleFavorite(activeEntry.id) } },
                onToggleVeil = { scope.launch { repo.toggleVeiled(activeEntry.id) } },
                onSendToTagdos = {
                    scope.launch {
                        tagdosRepo.createQuickNote(
                            title = activeEntry.displayTitle,
                            content = activeEntry.body
                        )
                    }
                },
                onDelete = {
                    scope.launch {
                        repo.softDeleteEntry(activeEntry.id)
                        selectedEntryId = null
                    }
                },
                onBack = { selectedEntryId = null }
            )
        } else {
            listPane(Modifier.fillMaxSize())
        }
    }
}

@Composable
private fun PoesisFilterChip(label: String, active: Boolean, accent: Color, onClick: () -> Unit) {
    Text(
        text = label,
        color = if (active) Color.Black else Color.White.copy(alpha = 0.78f),
        fontSize = 11.5.sp,
        fontWeight = FontWeight.SemiBold,
        modifier = Modifier
            .clip(CircleShape)
            .background(if (active) accent else Color.White.copy(alpha = 0.08f))
            .clickable(onClick = onClick)
            .padding(horizontal = 11.dp, vertical = 5.dp)
    )
}
