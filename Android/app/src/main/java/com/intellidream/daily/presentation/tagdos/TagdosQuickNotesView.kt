package com.intellidream.daily.presentation.tagdos

import androidx.compose.foundation.ExperimentalFoundationApi
import androidx.compose.foundation.background
import androidx.compose.foundation.combinedClickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.Add
import androidx.compose.material.icons.rounded.Clear
import androidx.compose.material.icons.rounded.Description
import androidx.compose.material.icons.rounded.Language
import androidx.compose.material.icons.rounded.PushPin
import androidx.compose.material.icons.rounded.Search
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.OutlinedTextFieldDefaults
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import kotlinx.coroutines.launch
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.intellidream.daily.DailyApp
import com.intellidream.daily.database.TagdosRepository
import com.intellidream.daily.designsystem.LcarsFontFamily
import com.intellidream.daily.designsystem.LcarsSoundEngine
import com.intellidream.daily.designsystem.LocalDailySkin
import com.intellidream.daily.designsystem.LocalLcarsPalette
import com.intellidream.daily.designsystem.ThemeColors
import com.intellidream.daily.model.TagDoQuickNote
import com.intellidream.daily.presentation.loreen.LoreenVeilText
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale

import androidx.compose.foundation.clickable

/**
 * Dedicated Quick Notes stream featuring search, pinning, and Markdown note editing.
 * 1:1 Kotlin port of iOS [TagdosQuickNotesView.swift].
 */
@OptIn(ExperimentalFoundationApi::class)
@Composable
fun TagdosQuickNotesView(
    repository: TagdosRepository,
    onOpenUrlInPrism: ((String) -> Unit)? = null,
    isPeeking: Boolean = false
) {
    val quickNotes by repository.quickNotes.collectAsState()
    val appSettings by DailyApp.instance.settingsRepository.settings.collectAsState()
    val isNotesVeiled = appSettings.isLoreenVeilActiveForNotes && !isPeeking
    var searchText by remember { mutableStateOf("") }
    var activeEditingNote by remember { mutableStateOf<TagDoQuickNote?>(null) }
    var isCreatingNewNote by remember { mutableStateOf(false) }

    val filteredNotes = remember(quickNotes, searchText) {
        val query = searchText.trim().lowercase()
        if (query.isEmpty()) {
            quickNotes
        } else {
            quickNotes.filter {
                it.title.lowercase().contains(query) || it.content.lowercase().contains(query)
            }
        }
    }

    val pinnedNotes = remember(filteredNotes) { filteredNotes.filter { it.isPinned } }
    val unpinnedNotes = remember(filteredNotes) { filteredNotes.filter { !it.isPinned } }
    val isLcars = LocalDailySkin.current.isLcars
    val p = LocalLcarsPalette.current
    val newNoteShape = remember(isLcars) {
        if (isLcars) RoundedCornerShape(topStart = 12.dp, bottomStart = 12.dp, topEnd = 3.dp, bottomEnd = 3.dp) else CircleShape
    }

    Column(
        modifier = Modifier.fillMaxWidth(),
        verticalArrangement = Arrangement.spacedBy(14.dp)
    ) {
        // MARK: - Search & New Note Action Bar
        Row(
            modifier = Modifier.fillMaxWidth(),
            horizontalArrangement = Arrangement.spacedBy(10.dp),
            verticalAlignment = Alignment.CenterVertically
        ) {
            OutlinedTextField(
                value = searchText,
                onValueChange = { searchText = it },
                placeholder = { Text("Search notes...", color = if (isLcars) p.textMuted else Color.White.copy(alpha = 0.4f), fontSize = 13.sp) },
                leadingIcon = {
                    Icon(
                        imageVector = Icons.Rounded.Search,
                        contentDescription = null,
                        tint = if (isLcars) p.primary else Color.White.copy(alpha = 0.5f),
                        modifier = Modifier.size(16.dp)
                    )
                },
                trailingIcon = {
                    if (searchText.isNotEmpty()) {
                        IconButton(onClick = { searchText = "" }) {
                            Icon(
                                imageVector = Icons.Rounded.Clear,
                                contentDescription = "Clear",
                                tint = if (isLcars) p.textMuted else Color.White.copy(alpha = 0.5f),
                                modifier = Modifier.size(16.dp)
                            )
                        }
                    }
                },
                singleLine = true,
                modifier = Modifier.weight(1f),
                colors = OutlinedTextFieldDefaults.colors(
                    focusedTextColor = if (isLcars) p.textPrimary else Color.White,
                    unfocusedTextColor = if (isLcars) p.textPrimary else Color.White,
                    focusedBorderColor = if (isLcars) p.primary else ThemeColors.accentCyan,
                    unfocusedBorderColor = if (isLcars) p.primary.copy(alpha = 0.35f) else Color.White.copy(alpha = 0.12f),
                    focusedContainerColor = if (isLcars) Color.Black else Color.Transparent,
                    unfocusedContainerColor = if (isLcars) Color.Black else Color.Transparent
                ),
                shape = RoundedCornerShape(if (isLcars) 8.dp else 12.dp)
            )

            // New Note Button
            Box(
                modifier = Modifier
                    .clip(newNoteShape)
                    .background(if (isLcars) p.secondary else ThemeColors.accentCyan)
                    .clickable {
                        if (isLcars) LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.CONFIRM)
                        activeEditingNote = TagDoQuickNote()
                        isCreatingNewNote = true
                    }
                    .padding(horizontal = 14.dp, vertical = 10.dp),
                contentAlignment = Alignment.Center
            ) {
                Row(
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(4.dp)
                ) {
                    Icon(
                        imageVector = Icons.Rounded.Add,
                        contentDescription = null,
                        tint = if (isLcars) p.textOnPill else Color.Black,
                        modifier = Modifier.size(14.dp)
                    )
                    Text(
                        text = if (isLcars) "NEW" else "New",
                        fontFamily = if (isLcars) LcarsFontFamily else null,
                        color = if (isLcars) p.textOnPill else Color.Black,
                        fontSize = 13.sp,
                        fontWeight = FontWeight.Bold
                    )
                }
            }
        }

        // MARK: - Notes List
        if (filteredNotes.isEmpty()) {
            Column(
                modifier = Modifier
                    .fillMaxWidth()
                    .padding(vertical = 40.dp),
                horizontalAlignment = Alignment.CenterHorizontally,
                verticalArrangement = Arrangement.spacedBy(8.dp)
            ) {
                Icon(
                    imageVector = Icons.Rounded.Description,
                    contentDescription = null,
                    tint = Color.White.copy(alpha = 0.3f),
                    modifier = Modifier.size(36.dp)
                )
                Text(
                    text = if (searchText.isBlank()) "No Quick Notes yet" else "No matching notes found",
                    fontSize = 14.sp,
                    fontWeight = FontWeight.Medium,
                    color = Color.White.copy(alpha = 0.5f)
                )
                if (searchText.isBlank()) {
                    Text(
                        text = "Tap '+ New' to create your first note.",
                        fontSize = 12.sp,
                        color = Color.White.copy(alpha = 0.35f)
                    )
                }
            }
        } else {
            // Pinned Notes Section
            if (pinnedNotes.isNotEmpty()) {
                Column(
                    modifier = Modifier.fillMaxWidth(),
                    verticalArrangement = Arrangement.spacedBy(8.dp)
                ) {
                    Row(
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.spacedBy(5.dp)
                    ) {
                        Icon(
                            imageVector = Icons.Rounded.PushPin,
                            contentDescription = null,
                            tint = ThemeColors.accentOrange,
                            modifier = Modifier.size(12.dp)
                        )
                        Text(
                            text = if (isLcars) "PINNED" else "Pinned",
                            fontFamily = if (isLcars) LcarsFontFamily else null,
                            fontSize = if (isLcars) 12.sp else 11.sp,
                            fontWeight = FontWeight.Bold,
                            color = if (isLcars) p.primary else ThemeColors.accentOrange
                        )
                    }

                    pinnedNotes.forEach { note ->
                        QuickNoteRowCard(
                            note = note,
                            isVeiled = isNotesVeiled,
                            onClick = {
                                activeEditingNote = note
                                isCreatingNewNote = false
                            },
                            onTogglePin = { repository.togglePinQuickNote(note.id) },
                            onDelete = { repository.deleteQuickNote(note.id) },
                            onOpenUrlInPrism = onOpenUrlInPrism
                        )
                    }
                }
            }

            // All Notes Section
            if (unpinnedNotes.isNotEmpty()) {
                Column(
                    modifier = Modifier.fillMaxWidth(),
                    verticalArrangement = Arrangement.spacedBy(8.dp)
                ) {
                    if (pinnedNotes.isNotEmpty()) {
                        Row(
                            verticalAlignment = Alignment.CenterVertically,
                            horizontalArrangement = Arrangement.spacedBy(5.dp)
                        ) {
                            Icon(
                                imageVector = Icons.Rounded.Description,
                                contentDescription = null,
                                tint = Color.White.copy(alpha = 0.45f),
                                modifier = Modifier.size(12.dp)
                            )
                            Text(
                                text = if (isLcars) "ALL NOTES" else "All Notes",
                                fontFamily = if (isLcars) LcarsFontFamily else null,
                                fontSize = if (isLcars) 12.sp else 11.sp,
                                fontWeight = FontWeight.Bold,
                                color = if (isLcars) p.secondary else Color.White.copy(alpha = 0.45f)
                            )
                        }
                    }

                    unpinnedNotes.forEach { note ->
                        QuickNoteRowCard(
                            note = note,
                            isVeiled = isNotesVeiled,
                            onClick = {
                                activeEditingNote = note
                                isCreatingNewNote = false
                            },
                            onTogglePin = { repository.togglePinQuickNote(note.id) },
                            onDelete = { repository.deleteQuickNote(note.id) },
                            onOpenUrlInPrism = onOpenUrlInPrism
                        )
                    }
                }
            }
        }
    }

    // Markdown Note Editor Bottom Sheet
    activeEditingNote?.let { note ->
        MarkdownNoteEditorSheet(
            note = note,
            isNew = isCreatingNewNote,
            isVeiled = isNotesVeiled,
            onSave = { updated ->
                if (isCreatingNewNote) {
                    repository.createQuickNote(updated.title, updated.content)
                } else {
                    repository.updateQuickNote(updated.id, updated.title, updated.content)
                }
                activeEditingNote = null
            },
            onDelete = { id ->
                repository.deleteQuickNote(id)
                activeEditingNote = null
            },
            onDismiss = { activeEditingNote = null }
        )
    }
}

@OptIn(ExperimentalFoundationApi::class)
@Composable
private fun QuickNoteRowCard(
    note: TagDoQuickNote,
    isVeiled: Boolean,
    onClick: () -> Unit,
    onTogglePin: () -> Unit,
    onDelete: () -> Unit,
    onOpenUrlInPrism: ((String) -> Unit)? = null
) {
    var showMenu by remember { mutableStateOf(false) }
    val sdf = remember { SimpleDateFormat("d MMM, HH:mm", Locale.getDefault()) }
    val formattedDate = remember(note.updatedAt) { sdf.format(Date(note.updatedAt)) }
    val detectedUrl = remember(note.content) {
        Regex("""https?://[^\s)\]>]+""").find(note.content)?.value
    }

    val isLcars = LocalDailySkin.current.isLcars
    val p = LocalLcarsPalette.current
    val cardShape = remember(isLcars) { RoundedCornerShape(if (isLcars) 10.dp else 14.dp) }

    Box {
        Row(
            modifier = Modifier
                .fillMaxWidth()
                .height(androidx.compose.foundation.layout.IntrinsicSize.Min)
                .clip(cardShape)
                .background(if (isLcars) p.surfaceElevated else Color.White.copy(alpha = 0.04f))
                .combinedClickable(
                    onClick = {
                        if (isLcars) LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.TAP)
                        onClick()
                    },
                    onLongClick = { showMenu = true }
                )
        ) {
        if (isLcars) {
            Box(Modifier.width(3.dp).fillMaxHeight().background(if (note.isPinned) p.primary else p.secondary))
        }
        Column(
            modifier = Modifier
                .weight(1f)
                .padding(12.dp),
            verticalArrangement = Arrangement.spacedBy(6.dp)
        ) {
            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.SpaceBetween,
                verticalAlignment = Alignment.CenterVertically
            ) {
                LoreenVeilText(
                    text = note.displayTitle,
                    isVeiled = isVeiled,
                    fontSize = 14.sp,
                    fontWeight = FontWeight.Bold,
                    color = Color.White,
                    maxLines = 1,
                    overflow = TextOverflow.Ellipsis,
                    modifier = Modifier.weight(1f, fill = false)
                )

                Row(
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(6.dp)
                ) {
                    if (note.isPinned) {
                        Icon(
                            imageVector = Icons.Rounded.PushPin,
                            contentDescription = null,
                            tint = ThemeColors.accentOrange,
                            modifier = Modifier.size(12.dp)
                        )
                    }
                    Text(
                        text = formattedDate,
                        fontSize = 10.5.sp,
                        fontWeight = FontWeight.Medium,
                        color = Color.White.copy(alpha = 0.45f)
                    )
                }
            }

            if (note.previewSnippet.isNotBlank()) {
                LoreenVeilText(
                    text = note.previewSnippet,
                    isVeiled = isVeiled,
                    fontSize = 12.sp,
                    fontWeight = FontWeight.Normal,
                    color = Color.White.copy(alpha = 0.65f),
                    maxLines = 2,
                    overflow = TextOverflow.Ellipsis,
                    lineHeight = 16.sp
                )
            }

            if (detectedUrl != null && onOpenUrlInPrism != null) {
                Row(
                    modifier = Modifier
                        .clip(CircleShape)
                        .background(ThemeColors.accentCyan.copy(alpha = 0.14f))
                        .clickable { onOpenUrlInPrism(detectedUrl) }
                        .padding(horizontal = 9.dp, vertical = 4.dp),
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(5.dp)
                ) {
                    Icon(
                        imageVector = Icons.Rounded.Language,
                        contentDescription = null,
                        tint = ThemeColors.accentCyan,
                        modifier = Modifier.size(12.dp)
                    )
                    Text(
                        text = "Open in Prism",
                        fontSize = 10.5.sp,
                        fontWeight = FontWeight.Bold,
                        color = ThemeColors.accentCyan
                    )
                }
            }
        }
        }

        DropdownMenu(
            expanded = showMenu,
            onDismissRequest = { showMenu = false },
            modifier = Modifier.background(ThemeColors.panelElevated)
        ) {
            DropdownMenuItem(
                text = { Text(if (note.isPinned) "Unpin Note" else "Pin to Top", color = Color.White) },
                onClick = {
                    showMenu = false
                    onTogglePin()
                }
            )
            val poesisScope = androidx.compose.runtime.rememberCoroutineScope()
            val poesisCtx = androidx.compose.ui.platform.LocalContext.current
            DropdownMenuItem(
                text = { Text("Promote to Poesis", color = Color(0xFFC4B5FD)) },
                onClick = {
                    showMenu = false
                    poesisScope.launch {
                        val repo = com.intellidream.daily.database.PoesisRepository(poesisCtx)
                        val created = repo.upsertEntry(
                            com.intellidream.daily.model.PoesisEntry(
                                entryKind = com.intellidream.daily.model.PoesisEntryKind.POEM,
                                title = note.title,
                                body = note.content,
                                sourceTagdosNoteId = note.id
                            )
                        )
                        val intent = android.content.Intent(android.content.Intent.ACTION_VIEW, android.net.Uri.parse("daily://poesis?entryId=${created.id}")).apply {
                            setPackage(poesisCtx.packageName)
                        }
                        poesisCtx.startActivity(intent)
                    }
                }
            )
            DropdownMenuItem(
                text = { Text("Delete Note", color = ThemeColors.accentPink) },
                onClick = {
                    showMenu = false
                    onDelete()
                }
            )
        }
    }
}
