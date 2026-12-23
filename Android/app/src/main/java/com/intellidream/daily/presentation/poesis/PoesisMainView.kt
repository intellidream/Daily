package com.intellidream.daily.presentation.poesis

import android.widget.Toast
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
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
import androidx.compose.material.icons.filled.ArrowDownward
import androidx.compose.material.icons.filled.ArrowUpward
import androidx.compose.material.icons.filled.AutoStories
import androidx.compose.material.icons.filled.Delete
import androidx.compose.material.icons.filled.DeleteForever
import androidx.compose.material.icons.filled.Favorite
import androidx.compose.material.icons.filled.Fullscreen
import androidx.compose.material.icons.filled.FullscreenExit
import androidx.compose.material.icons.filled.Mic
import androidx.compose.material.icons.filled.RestoreFromTrash
import androidx.compose.material.icons.filled.SwapVert
import androidx.compose.material.icons.filled.Visibility
import androidx.compose.material.icons.filled.VisibilityOff
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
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
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.glance.appwidget.updateAll
import com.intellidream.daily.database.DailyDatabase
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
import com.intellidream.daily.network.PoesisRemoteService
import com.intellidream.daily.network.SupabaseClientManager
import com.intellidream.daily.presentation.loreen.LoreenCustomScriptStore
import io.github.jan.supabase.auth.auth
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
    isFullStudioModeExternal: Boolean = false,
    onToggleFullStudioMode: (() -> Unit)? = null,
    onNavigateBack: () -> Unit,
    modifier: Modifier = Modifier
) {
    val context = LocalContext.current
    val scope = rememberCoroutineScope()
    val repo = remember(context) { PoesisRepository(context) }
    val remote = remember { PoesisRemoteService() }
    val tagdosRepo = remember(context) { TagdosRepository(DailyDatabase.getDatabase(context).tagdosDao()) }

    val entries by repo.entriesFlow.collectAsState(initial = emptyList())
    val trashedEntries by repo.trashedEntriesFlow.collectAsState(initial = emptyList())
    val activeLoreenFont by LoreenCustomScriptStore.activeFontFamily.collectAsState()

    val skin = LocalDailySkin.current
    val isLcars = skin.isLcars
    val p = LocalLcarsPalette.current
    val accent = if (isLcars) p.primary else Color(0xFFC4B5FD)

    var selectedEntryId by remember(initialEntryId) { mutableStateOf(initialEntryId) }
    var editingEntry by remember { mutableStateOf<PoesisEntry?>(null) }
    var editingIsNewEntry by remember { mutableStateOf(false) }
    var editorAutoMic by remember { mutableStateOf(false) }
    var filterKind by remember { mutableStateOf<PoesisEntryKind?>(null) }
    var draftsOnly by remember { mutableStateOf(false) }
    var showTrashMode by remember { mutableStateOf(false) }
    var isReorderMode by remember { mutableStateOf(false) }
    var searchQuery by remember { mutableStateOf("") }
    var isPeeking by remember { mutableStateOf(false) }
    var showEmptyTrashConfirm by remember { mutableStateOf(false) }
    var pendingHardDelete by remember { mutableStateOf<PoesisEntry?>(null) }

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
            editingIsNewEntry = true
            editingEntry = PoesisEntry(entryKind = PoesisEntryKind.POEM, style = PoesisStyle.defaultFor(PoesisEntryKind.POEM))
        }
        syncCloud(force = false)
    }

    val filtered = remember(entries, trashedEntries, showTrashMode, filterKind, draftsOnly, searchQuery) {
        val source = if (showTrashMode) trashedEntries else entries
        val q = searchQuery.trim().lowercase()
        source.filter { e ->
            if (!showTrashMode) {
                if (filterKind != null && e.entryKind != filterKind) return@filter false
                if (draftsOnly && !e.isDraft) return@filter false
            }
            if (q.isNotEmpty() && !e.title.lowercase().contains(q) && !e.body.lowercase().contains(q)) return@filter false
            true
        }
    }

    if (showEmptyTrashConfirm) {
        AlertDialog(
            onDismissRequest = { showEmptyTrashConfirm = false },
            containerColor = Color(0xFF101520),
            title = { Text("Empty Trash permanently?", color = Color.White, fontWeight = FontWeight.Bold) },
            text = { Text("All trashed entries will be permanently removed from this device and Supabase.", color = Color.White.copy(alpha = 0.8f)) },
            confirmButton = {
                TextButton(onClick = {
                    showEmptyTrashConfirm = false
                    scope.launch {
                        repo.emptyTrashLocal()
                        val uid = SupabaseClientManager.client.auth.currentUserOrNull()?.id
                        if (uid != null) remote.emptyTrashOnServer(uid)
                        runCatching { DailyPoesisGlanceWidget().updateAll(context) }
                        Toast.makeText(context, "Trash emptied", Toast.LENGTH_SHORT).show()
                    }
                }) { Text("Delete All Forever", color = Color(0xFFEF4444), fontWeight = FontWeight.Bold) }
            },
            dismissButton = {
                TextButton(onClick = { showEmptyTrashConfirm = false }) { Text("Cancel", color = Color.White.copy(alpha = 0.7f)) }
            }
        )
    }

    pendingHardDelete?.let { target ->
        AlertDialog(
            onDismissRequest = { pendingHardDelete = null },
            containerColor = Color(0xFF101520),
            title = { Text("Delete Forever?", color = Color.White, fontWeight = FontWeight.Bold) },
            text = { Text("This action cannot be undone.", color = Color.White.copy(alpha = 0.8f)) },
            confirmButton = {
                TextButton(onClick = {
                    pendingHardDelete = null
                    scope.launch {
                        repo.permanentlyDeleteEntry(target.id)
                        val uid = SupabaseClientManager.client.auth.currentUserOrNull()?.id
                        if (uid != null) remote.hardDeleteEntry(target.id, uid)
                        if (selectedEntryId == target.id) selectedEntryId = null
                        runCatching { DailyPoesisGlanceWidget().updateAll(context) }
                        Toast.makeText(context, "Deleted forever", Toast.LENGTH_SHORT).show()
                    }
                }) { Text("Delete Forever", color = Color(0xFFEF4444), fontWeight = FontWeight.Bold) }
            },
            dismissButton = {
                TextButton(onClick = { pendingHardDelete = null }) { Text("Cancel", color = Color.White.copy(alpha = 0.7f)) }
            }
        )
    }

    editingEntry?.let { draft ->
        PoesisEditorView(
            initialEntry = draft,
            isNewEntry = editingIsNewEntry,
            autoStartDictation = editorAutoMic,
            isLoreenVeilGlobal = isLoreenVeilGlobal,
            isPeeking = isPeeking,
            onTogglePeek = { isPeeking = !isPeeking },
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
                    showTrashMode = false
                    editingIsNewEntry = false
                    selectedEntryId = saved.id
                }
            },
            onClose = { editingEntry = null; editingIsNewEntry = false; editorAutoMic = false }
        )
        return
    }

    val activeEntry = entries.firstOrNull { it.id == selectedEntryId }

    val saveStyleUpdate: (PoesisEntry, PoesisStyle) -> Unit = { entry, newStyle ->
        scope.launch {
            val uid = SupabaseClientManager.client.auth.currentUserOrNull()?.id
            repo.upsertEntry(entry.copy(style = newStyle), uid) { cols, dirtyEntries ->
                if (uid != null) {
                    cols.forEach { if (remote.upsertCollection(it.copy(userId = uid))) repo.markCollectionClean(it.id) }
                    dirtyEntries.forEach { if (remote.upsertEntry(it.copy(userId = uid))) repo.markEntryClean(it.id) }
                }
            }
        }
    }

    val listPane: @Composable (Modifier, Boolean) -> Unit = { mod, isWide ->
        Column(
            modifier = mod
                .fillMaxHeight()
                .background(if (isLcars) Color.Black else Color(0xFF070B14))
        ) {
            Row(
                modifier = Modifier.fillMaxWidth().padding(horizontal = 14.dp, vertical = 12.dp),
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(8.dp)
            ) {
                Row(
                    modifier = Modifier
                        .clip(if (isLcars) RoundedCornerShape(topStart = 14.dp, bottomStart = 14.dp, topEnd = 3.dp, bottomEnd = 3.dp) else CircleShape)
                        .background(if (isLcars) p.secondary else Color.White.copy(alpha = 0.08f))
                        .clickable {
                            if (isLcars) LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.BACK)
                            onNavigateBack()
                        }
                        .padding(horizontal = if (isLcars) 10.dp else 8.dp, vertical = 7.dp),
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(3.dp)
                ) {
                    Icon(Icons.AutoMirrored.Filled.ArrowBack, null, tint = if (isLcars) p.textOnPill else Color.White, modifier = Modifier.size(16.dp))
                    if (isLcars) Text("BACK", color = p.textOnPill, fontSize = 10.sp, fontWeight = FontWeight.Bold)
                }
                Column(modifier = Modifier.weight(1f)) {
                    Text(
                        text = if (isLcars) "PERSONAL LOG" else "Poesis",
                        color = if (isLcars) p.textPrimary else Color.White,
                        fontSize = 19.sp,
                        fontWeight = FontWeight.Bold,
                        fontFamily = if (isLcars) FontFamily.Default else FontFamily.Serif,
                        maxLines = 1
                    )
                    Text(
                        text = if (isLcars) PoesisStardate.displayString(System.currentTimeMillis()) else "Poetry, Prose & Journal",
                        color = if (isLcars) p.textMuted else Color.White.copy(alpha = 0.55f),
                        fontSize = 10.sp,
                        fontFamily = if (isLcars) FontFamily.Monospace else FontFamily.Default,
                        maxLines = 1
                    )
                }
                if (onToggleFullStudioMode != null) {
                    Icon(
                        imageVector = if (isFullStudioModeExternal) Icons.Filled.FullscreenExit else Icons.Filled.Fullscreen,
                        contentDescription = if (isFullStudioModeExternal) "Split" else "Expand",
                        tint = if (isFullStudioModeExternal) accent else Color.White.copy(alpha = 0.8f),
                        modifier = Modifier.size(23.dp).clickable { onToggleFullStudioMode() }
                    )
                }
                if (!showTrashMode && entries.size > 1) {
                    Icon(
                        imageVector = Icons.Filled.SwapVert,
                        contentDescription = "Reorder",
                        tint = if (isReorderMode) accent else Color.White.copy(alpha = 0.8f),
                        modifier = Modifier.size(22.dp).clickable { isReorderMode = !isReorderMode }
                    )
                }
                if (isLoreenVeilGlobal || entries.any { it.isVeiled }) {
                    Icon(
                        imageVector = if (isPeeking) Icons.Filled.Visibility else Icons.Filled.VisibilityOff,
                        contentDescription = "Peek",
                        tint = if (isPeeking) Color(0xFF34D399) else accent,
                        modifier = Modifier.size(21.dp).clickable { isPeeking = !isPeeking }
                    )
                }
                Box(
                    modifier = Modifier.size(32.dp).clip(CircleShape).background(if (isLcars) p.tertiary else accent)
                        .clickable {
                            editorAutoMic = true
                            editingIsNewEntry = true
                            showTrashMode = false
                            editingEntry = PoesisEntry(entryKind = filterKind ?: PoesisEntryKind.POEM)
                        },
                    contentAlignment = Alignment.Center
                ) {
                    Icon(Icons.Filled.Mic, "Dictate", tint = Color.Black, modifier = Modifier.size(16.dp))
                }
                Box(
                    modifier = Modifier.size(32.dp).clip(CircleShape).background(if (isLcars) p.primary else Color.White)
                        .clickable {
                            editorAutoMic = false
                            editingIsNewEntry = true
                            showTrashMode = false
                            editingEntry = PoesisEntry(entryKind = filterKind ?: PoesisEntryKind.POEM)
                        },
                    contentAlignment = Alignment.Center
                ) {
                    Icon(Icons.Filled.Add, "New", tint = Color.Black, modifier = Modifier.size(17.dp))
                }
            }

            if (isLcars) {
                LcarsSegmentedRule(label = "PERSONAL LOG // FOLIO", palette = p, modifier = Modifier.padding(horizontal = 14.dp))
                Spacer(Modifier.height(8.dp))
            }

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
                    .padding(horizontal = 14.dp)
                    .clip(RoundedCornerShape(if (isLcars) 6.dp else 10.dp))
                    .background(Color.White.copy(alpha = 0.06f))
                    .padding(horizontal = 12.dp, vertical = 9.dp)
            )

            Row(
                modifier = Modifier
                    .fillMaxWidth()
                    .horizontalScroll(rememberScrollState())
                    .padding(horizontal = 14.dp, vertical = 10.dp),
                horizontalArrangement = Arrangement.spacedBy(6.dp)
            ) {
                PoesisFilterChip(if (isLcars) "ALL" else "All", !showTrashMode && filterKind == null && !draftsOnly, accent) {
                    showTrashMode = false; filterKind = null; draftsOnly = false
                }
                PoesisEntryKind.entries.forEach { k ->
                    PoesisFilterChip(if (isLcars) k.lcarsLabel else k.displayName, !showTrashMode && filterKind == k, accent) {
                        showTrashMode = false; filterKind = if (filterKind == k) null else k
                    }
                }
                PoesisFilterChip(if (isLcars) "DRAFTS" else "Drafts", !showTrashMode && draftsOnly, accent) {
                    showTrashMode = false; draftsOnly = !draftsOnly
                }
                val trashLabel = if (trashedEntries.isNotEmpty()) {
                    if (isLcars) "TRASH ${trashedEntries.size}" else "Trash (${trashedEntries.size})"
                } else {
                    if (isLcars) "TRASH" else "Trash"
                }
                PoesisFilterChip(trashLabel, showTrashMode, Color(0xFFEF4444), activeTextColor = Color.White) {
                    showTrashMode = !showTrashMode
                    if (showTrashMode) selectedEntryId = null
                }
            }

            if (showTrashMode) {
                Row(
                    modifier = Modifier
                        .fillMaxWidth()
                        .padding(horizontal = 14.dp)
                        .padding(bottom = 8.dp)
                        .clip(RoundedCornerShape(8.dp))
                        .background(Color(0xFFEF4444).copy(alpha = 0.14f))
                        .padding(horizontal = 10.dp, vertical = 7.dp),
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.SpaceBetween
                ) {
                    Text("Auto-purged after 30 days", color = Color.White.copy(alpha = 0.8f), fontSize = 11.sp)
                    if (trashedEntries.isNotEmpty()) {
                        Text(
                            "Empty Trash",
                            color = Color(0xFFEF4444),
                            fontSize = 11.sp,
                            fontWeight = FontWeight.Bold,
                            modifier = Modifier.clickable { showEmptyTrashConfirm = true }
                        )
                    }
                }
            }

            LazyColumn(
                modifier = Modifier.weight(1f).fillMaxWidth(),
                contentPadding = PaddingValues(horizontal = 14.dp, vertical = 6.dp),
                verticalArrangement = Arrangement.spacedBy(10.dp)
            ) {
                if (filtered.isEmpty()) {
                    item {
                        Column(
                            modifier = Modifier.fillMaxWidth().padding(vertical = 48.dp),
                            horizontalAlignment = Alignment.CenterHorizontally,
                            verticalArrangement = Arrangement.spacedBy(8.dp)
                        ) {
                            Icon(
                                if (showTrashMode) Icons.Filled.Delete else Icons.Filled.AutoStories,
                                null,
                                tint = (if (showTrashMode) Color(0xFFEF4444) else accent).copy(alpha = 0.5f),
                                modifier = Modifier.size(36.dp)
                            )
                            Text(
                                if (showTrashMode) "Trash is empty" else (if (isLcars) "ARCHIVE EMPTY" else "No entries yet"),
                                color = Color.White,
                                fontWeight = FontWeight.Bold
                            )
                            if (!showTrashMode) {
                                Text("Tap + to write or mic to dictate in RO/EN.", color = Color.White.copy(alpha = 0.55f), fontSize = 12.sp)
                            }
                        }
                    }
                } else {
                    items(filtered, key = { it.id }) { entry ->
                        val veiled = (isLoreenVeilGlobal || entry.isVeiled) && !isPeeking
                        val selected = !showTrashMode && isWide && entry.id == selectedEntryId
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
                                .clickable(enabled = !showTrashMode) { selectedEntryId = entry.id }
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
                                if (entry.isFavorite && !showTrashMode) Icon(Icons.Filled.Favorite, null, tint = Color(0xFFEC4899), modifier = Modifier.size(11.dp))
                                if (veiled) Icon(Icons.Filled.VisibilityOff, null, tint = accent, modifier = Modifier.size(11.dp))
                                if (entry.isDraft && !showTrashMode) Text("DRAFT", color = Color(0xFFFF9800), fontSize = 8.5.sp, fontWeight = FontWeight.Black)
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
                                fontWeight = if (veiled) FontWeight.Normal else FontWeight.Bold,
                                fontFamily = if (veiled) activeLoreenFont else FontFamily.Serif,
                                maxLines = 1,
                                overflow = TextOverflow.Ellipsis
                            )
                            if (entry.excerpt.isNotBlank()) {
                                Text(
                                    text = entry.excerpt,
                                    color = Color.White.copy(alpha = 0.68f),
                                    fontSize = 12.5.sp,
                                    lineHeight = 17.sp,
                                    fontFamily = if (veiled) activeLoreenFont else FontFamily.Serif,
                                    maxLines = 3,
                                    overflow = TextOverflow.Ellipsis
                                )
                            }
                            if (showTrashMode) {
                                Row(horizontalArrangement = Arrangement.spacedBy(8.dp), modifier = Modifier.padding(top = 4.dp)) {
                                    Row(
                                        modifier = Modifier
                                            .clip(CircleShape)
                                            .background(Color(0xFF34D399).copy(alpha = 0.16f))
                                            .clickable {
                                                scope.launch {
                                                    repo.restoreEntry(entry.id)
                                                    Toast.makeText(context, "Restored", Toast.LENGTH_SHORT).show()
                                                }
                                            }
                                            .padding(horizontal = 10.dp, vertical = 5.dp),
                                        verticalAlignment = Alignment.CenterVertically,
                                        horizontalArrangement = Arrangement.spacedBy(4.dp)
                                    ) {
                                        Icon(Icons.Filled.RestoreFromTrash, null, tint = Color(0xFF34D399), modifier = Modifier.size(13.dp))
                                        Text("Restore", color = Color(0xFF34D399), fontSize = 11.sp, fontWeight = FontWeight.SemiBold)
                                    }
                                    Row(
                                        modifier = Modifier
                                            .clip(CircleShape)
                                            .background(Color(0xFFEF4444).copy(alpha = 0.16f))
                                            .clickable { pendingHardDelete = entry }
                                            .padding(horizontal = 10.dp, vertical = 5.dp),
                                        verticalAlignment = Alignment.CenterVertically,
                                        horizontalArrangement = Arrangement.spacedBy(4.dp)
                                    ) {
                                        Icon(Icons.Filled.DeleteForever, null, tint = Color(0xFFEF4444), modifier = Modifier.size(13.dp))
                                        Text("Delete Forever", color = Color(0xFFEF4444), fontSize = 11.sp, fontWeight = FontWeight.SemiBold)
                                    }
                                }
                            } else if (isReorderMode) {
                                val visIds = remember(filtered) { filtered.map { it.id } }
                                val curIdx = visIds.indexOf(entry.id)
                                Row(
                                    modifier = Modifier.fillMaxWidth().padding(top = 4.dp),
                                    horizontalArrangement = Arrangement.End,
                                    verticalAlignment = Alignment.CenterVertically
                                ) {
                                    Text("Reorder", color = Color.White.copy(alpha = 0.45f), fontSize = 10.sp)
                                    Spacer(Modifier.weight(1f))
                                    Box(
                                        modifier = Modifier
                                            .size(28.dp)
                                            .clip(RoundedCornerShape(6.dp))
                                            .background(Color.White.copy(alpha = if (curIdx > 0) 0.12f else 0.04f))
                                            .clickable(enabled = curIdx > 0) {
                                                scope.launch {
                                                    repo.reorderEntry(visIds, entry.id, curIdx - 1) { dirty ->
                                                        val uid = SupabaseClientManager.client.auth.currentUserOrNull()?.id
                                                        if (uid != null) dirty.forEach { if (remote.upsertEntry(it.copy(userId = uid))) repo.markEntryClean(it.id) }
                                                    }
                                                }
                                            },
                                        contentAlignment = Alignment.Center
                                    ) {
                                        Icon(Icons.Filled.ArrowUpward, "Move Up", tint = if (curIdx > 0) Color.White else Color.White.copy(alpha = 0.25f), modifier = Modifier.size(15.dp))
                                    }
                                    Spacer(Modifier.width(6.dp))
                                    Box(
                                        modifier = Modifier
                                            .size(28.dp)
                                            .clip(RoundedCornerShape(6.dp))
                                            .background(Color.White.copy(alpha = if (curIdx < visIds.lastIndex) 0.12f else 0.04f))
                                            .clickable(enabled = curIdx < visIds.lastIndex) {
                                                scope.launch {
                                                    repo.reorderEntry(visIds, entry.id, curIdx + 1) { dirty ->
                                                        val uid = SupabaseClientManager.client.auth.currentUserOrNull()?.id
                                                        if (uid != null) dirty.forEach { if (remote.upsertEntry(it.copy(userId = uid))) repo.markEntryClean(it.id) }
                                                    }
                                                }
                                            },
                                        contentAlignment = Alignment.Center
                                    ) {
                                        Icon(Icons.Filled.ArrowDownward, "Move Down", tint = if (curIdx < visIds.lastIndex) Color.White else Color.White.copy(alpha = 0.25f), modifier = Modifier.size(15.dp))
                                    }
                                }
                            }
                        }
                    }
                }
            }
        }
    }

    // Measure ACTUAL container width (prevents 3 cramped columns inside foldable right pane!)
    BoxWithConstraints(modifier = modifier.fillMaxSize()) {
        val canSplitInternally = maxWidth >= 740.dp

        if (canSplitInternally) {
            Row(modifier = Modifier.fillMaxSize()) {
                listPane(Modifier.width(340.dp), true)
                VerticalDivider(color = if (isLcars) p.primary.copy(alpha = 0.35f) else Color.White.copy(alpha = 0.1f))
                if (showTrashMode) {
                    Box(modifier = Modifier.weight(1f).fillMaxHeight().background(if (isLcars) Color.Black else Color(0xFF070B14)), contentAlignment = Alignment.Center) {
                        Column(horizontalAlignment = Alignment.CenterHorizontally, verticalArrangement = Arrangement.spacedBy(8.dp)) {
                            Icon(Icons.Filled.Delete, null, tint = Color(0xFFEF4444).copy(alpha = 0.6f), modifier = Modifier.size(40.dp))
                            Text(if (isLcars) "TRASH // 30-DAY RETENTION" else "Trash", color = Color.White, fontWeight = FontWeight.Bold)
                            Text("Deleted entries auto-purge after 30 days.", color = Color.White.copy(alpha = 0.55f), fontSize = 12.sp)
                        }
                    }
                } else if (activeEntry != null) {
                    PoesisFolioReaderView(
                        entry = activeEntry,
                        isLoreenVeilGlobal = isLoreenVeilGlobal,
                        isPeeking = isPeeking,
                        isFullStudioMode = isFullStudioModeExternal,
                        onToggleFullStudio = onToggleFullStudioMode,
                        onTogglePeek = { isPeeking = !isPeeking },
                        onEdit = { editorAutoMic = false; editingIsNewEntry = false; editingEntry = activeEntry },
                        onToggleFavorite = { scope.launch { repo.toggleFavorite(activeEntry.id) } },
                        onToggleVeil = { scope.launch { repo.toggleVeiled(activeEntry.id) } },
                        onStyleChange = { newStyle -> saveStyleUpdate(activeEntry, newStyle) },
                        onSendToTagdos = {
                            scope.launch {
                                tagdosRepo.createQuickNote(title = activeEntry.displayTitle, content = activeEntry.body)
                            }
                        },
                        onDelete = {
                            scope.launch {
                                repo.softDeleteEntry(activeEntry.id)
                                selectedEntryId = null
                                Toast.makeText(context, "Moved to Trash", Toast.LENGTH_SHORT).show()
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
            if (!showTrashMode && activeEntry != null) {
                PoesisFolioReaderView(
                    entry = activeEntry,
                    isLoreenVeilGlobal = isLoreenVeilGlobal,
                    isPeeking = isPeeking,
                    isFullStudioMode = isFullStudioModeExternal,
                    onToggleFullStudio = onToggleFullStudioMode,
                    onTogglePeek = { isPeeking = !isPeeking },
                    onEdit = { editorAutoMic = false; editingIsNewEntry = false; editingEntry = activeEntry },
                    onToggleFavorite = { scope.launch { repo.toggleFavorite(activeEntry.id) } },
                    onToggleVeil = { scope.launch { repo.toggleVeiled(activeEntry.id) } },
                    onStyleChange = { newStyle -> saveStyleUpdate(activeEntry, newStyle) },
                    onSendToTagdos = {
                        scope.launch {
                            tagdosRepo.createQuickNote(title = activeEntry.displayTitle, content = activeEntry.body)
                        }
                    },
                    onDelete = {
                        scope.launch {
                            repo.softDeleteEntry(activeEntry.id)
                            selectedEntryId = null
                            Toast.makeText(context, "Moved to Trash", Toast.LENGTH_SHORT).show()
                        }
                    },
                    onBack = { selectedEntryId = null }
                )
            } else {
                listPane(Modifier.fillMaxSize(), false)
            }
        }
    }
}

@Composable
private fun PoesisFilterChip(
    label: String,
    active: Boolean,
    accent: Color,
    activeTextColor: Color = Color.Black,
    onClick: () -> Unit
) {
    Text(
        text = label,
        color = if (active) activeTextColor else Color.White.copy(alpha = 0.78f),
        fontSize = 11.5.sp,
        fontWeight = FontWeight.SemiBold,
        modifier = Modifier
            .clip(CircleShape)
            .background(if (active) accent else Color.White.copy(alpha = 0.08f))
            .clickable(onClick = onClick)
            .padding(horizontal = 11.dp, vertical = 5.dp)
    )
}
