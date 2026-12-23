package com.intellidream.daily.presentation.poesis

import android.Manifest
import android.content.pm.PackageManager
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.BasicTextField
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.filled.FormatAlignLeft
import androidx.compose.material.icons.automirrored.filled.FormatAlignRight
import androidx.compose.material.icons.filled.FormatAlignCenter
import androidx.compose.material.icons.filled.Mic
import androidx.compose.material.icons.filled.Stop
import androidx.compose.material.icons.filled.Visibility
import androidx.compose.material.icons.filled.VisibilityOff
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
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
import androidx.compose.ui.text.font.FontStyle
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.core.content.ContextCompat
import com.intellidream.daily.designsystem.LocalDailySkin
import com.intellidream.daily.designsystem.LocalLcarsPalette
import com.intellidream.daily.model.PoesisAlignment
import com.intellidream.daily.model.PoesisEntry
import com.intellidream.daily.model.PoesisEntryKind
import com.intellidream.daily.model.PoesisFormattingEngine
import com.intellidream.daily.model.PoesisLanguage
import com.intellidream.daily.model.PoesisPaperTheme
import com.intellidream.daily.model.PoesisStyle
import com.intellidream.daily.presentation.feedback.AndroidSpeechLocale
import com.intellidream.daily.presentation.feedback.FeedbackVoiceController
import com.intellidream.daily.presentation.loreen.LoreenCustomScriptStore

@Composable
fun PoesisEditorView(
    initialEntry: PoesisEntry,
    isNewEntry: Boolean = false,
    autoStartDictation: Boolean = false,
    isLoreenVeilGlobal: Boolean = false,
    isPeeking: Boolean = false,
    onTogglePeek: (() -> Unit)? = null,
    onSave: (PoesisEntry) -> Unit,
    onClose: () -> Unit
) {
    val context = LocalContext.current
    val scope = rememberCoroutineScope()
    val voice = remember(context) { FeedbackVoiceController(context) }
    val activeLoreenFont by LoreenCustomScriptStore.activeFontFamily.collectAsState()

    var title by remember { mutableStateOf(initialEntry.title) }
    var subtitle by remember { mutableStateOf(initialEntry.subtitle) }
    var body by remember { mutableStateOf(initialEntry.body) }
    var kind by remember { mutableStateOf(initialEntry.entryKind) }
    var style by remember { mutableStateOf(initialEntry.style) }
    var language by remember { mutableStateOf(initialEntry.language) }
    var isVeiled by remember { mutableStateOf(initialEntry.isVeiled) }
    var tagsText by remember { mutableStateOf(initialEntry.tags.joinToString(", ")) }
    var voiceCommandsEnabled by remember { mutableStateOf(true) }
    var showDiscardDialog by remember { mutableStateOf(false) }

    val initialTags = remember(initialEntry.id) { initialEntry.tags.joinToString(", ") }
    val hasMeaningfulContent = title.isNotBlank() || subtitle.isNotBlank() || body.isNotBlank()
    val hasUnsavedChanges = if (isNewEntry) hasMeaningfulContent else (
        title != initialEntry.title || subtitle != initialEntry.subtitle || body != initialEntry.body ||
            kind != initialEntry.entryKind || style != initialEntry.style ||
            isVeiled != initialEntry.isVeiled || tagsText != initialTags
        )
    val hasAnyVeil = isLoreenVeilGlobal || isVeiled
    val editorVeiled = hasAnyVeil && !isPeeking

    val skin = LocalDailySkin.current
    val isLcars = skin.isLcars
    val p = LocalLcarsPalette.current
    val accent = if (isLcars) p.primary else Color(0xFFC4B5FD)

    val triggerMic: () -> Unit = {
        val sep = if (kind == PoesisEntryKind.POEM) "\n" else " "
        voice.startOrStop(
            scope = scope,
            currentText = body,
            attachOriginalAudio = false,
            appendSeparator = sep,
            transformSpoken = { spoken ->
                PoesisFormattingEngine.processVoiceTranscript(spoken, voiceCommandsEnabled)
            },
            onTextChanged = { combined -> body = combined }
        )
    }

    val permLauncher = rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()) { granted ->
        if (granted) triggerMic()
    }

    fun startOrRequestMic() {
        val hasPerm = ContextCompat.checkSelfPermission(context, Manifest.permission.RECORD_AUDIO) == PackageManager.PERMISSION_GRANTED
        if (hasPerm || voice.isRecording) triggerMic()
        else permLauncher.launch(Manifest.permission.RECORD_AUDIO)
    }

    LaunchedEffect(Unit) {
        voice.speechLocale = if (language == PoesisLanguage.EN) AndroidSpeechLocale.ENGLISH else AndroidSpeechLocale.ROMANIAN
        if (autoStartDictation) startOrRequestMic()
    }

    DisposableEffect(Unit) {
        onDispose { voice.release() }
    }

    fun buildEntry(isDraft: Boolean): PoesisEntry = initialEntry.copy(
        entryKind = kind,
        title = title,
        subtitle = subtitle,
        body = body,
        language = language,
        style = style,
        isVeiled = isVeiled,
        isDraft = isDraft,
        tags = tagsText.split(",").map { it.trim() }.filter { it.isNotEmpty() }
    )

    if (showDiscardDialog) {
        AlertDialog(
            onDismissRequest = { showDiscardDialog = false },
            containerColor = Color(0xFF101520),
            title = { Text("Save changes before closing?", color = Color.White, fontWeight = FontWeight.Bold) },
            text = {
                Text(
                    if (isNewEntry) "This new entry has not been saved yet." else "You have unsaved edits.",
                    color = Color.White.copy(alpha = 0.8f)
                )
            },
            confirmButton = {
                TextButton(onClick = {
                    showDiscardDialog = false
                    onSave(buildEntry(isDraft = true))
                    onClose()
                }) { Text("Save as Draft", color = accent, fontWeight = FontWeight.Bold) }
            },
            dismissButton = {
                Row(horizontalArrangement = Arrangement.spacedBy(4.dp)) {
                    TextButton(onClick = {
                        showDiscardDialog = false
                        onClose()
                    }) { Text("Discard", color = Color(0xFFEF4444)) }
                    TextButton(onClick = { showDiscardDialog = false }) {
                        Text("Keep Editing", color = Color.White.copy(alpha = 0.7f))
                    }
                }
            }
        )
    }

    Column(
        modifier = Modifier
            .fillMaxSize()
            .background(if (isLcars) Color.Black else Color(0xFF0A0D16))
    ) {
        // Top Bar
        Row(
            modifier = Modifier.fillMaxWidth().padding(horizontal = 14.dp, vertical = 10.dp),
            verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.spacedBy(8.dp)
        ) {
            Text(
                text = "Close",
                color = Color.White.copy(alpha = 0.75f),
                fontSize = 14.sp,
                modifier = Modifier.clickable {
                    if (voice.isRecording) voice.stop()
                    if (hasUnsavedChanges) showDiscardDialog = true else onClose()
                }.padding(6.dp)
            )
            Spacer(Modifier.weight(1f))
            if (hasAnyVeil && onTogglePeek != null) {
                Icon(
                    imageVector = if (isPeeking) Icons.Filled.Visibility else Icons.Filled.VisibilityOff,
                    contentDescription = "Peek",
                    tint = if (isPeeking) Color(0xFF34D399) else accent,
                    modifier = Modifier.size(21.dp).clickable { onTogglePeek() }
                )
            }
            Text(
                text = "Draft",
                color = if (hasMeaningfulContent) Color.White.copy(alpha = 0.88f) else Color.White.copy(alpha = 0.35f),
                fontSize = 12.sp,
                fontWeight = FontWeight.SemiBold,
                modifier = Modifier
                    .clip(CircleShape)
                    .background(Color.White.copy(alpha = 0.1f))
                    .clickable(enabled = hasMeaningfulContent) {
                        if (voice.isRecording) voice.stop()
                        onSave(buildEntry(isDraft = true))
                        onClose()
                    }
                    .padding(horizontal = 11.dp, vertical = 6.dp)
            )
            Text(
                text = "Save",
                color = Color.Black,
                fontSize = 13.sp,
                fontWeight = FontWeight.Bold,
                modifier = Modifier
                    .clip(CircleShape)
                    .background(accent)
                    .clickable {
                        if (voice.isRecording) voice.stop()
                        onSave(buildEntry(isDraft = false))
                        onClose()
                    }
                    .padding(horizontal = 14.dp, vertical = 6.dp)
            )
        }

        // Kind Switcher
        Row(
            modifier = Modifier.fillMaxWidth().padding(horizontal = 14.dp, vertical = 6.dp),
            horizontalArrangement = Arrangement.spacedBy(8.dp)
        ) {
            PoesisEntryKind.entries.forEach { k ->
                val sel = k == kind
                Text(
                    text = if (isLcars) k.lcarsLabel else k.displayName,
                    color = if (sel) Color.Black else Color.White.copy(alpha = 0.75f),
                    fontSize = 12.sp,
                    fontWeight = FontWeight.Bold,
                    modifier = Modifier
                        .clip(CircleShape)
                        .background(if (sel) accent else Color.White.copy(alpha = 0.08f))
                        .clickable {
                            kind = k
                            if (body.isBlank()) style = PoesisStyle.defaultFor(k)
                        }
                        .padding(horizontal = 12.dp, vertical = 6.dp)
                )
            }
        }

        val editorAlign = when (style.align) {
            PoesisAlignment.LEADING -> TextAlign.Start
            PoesisAlignment.CENTER -> TextAlign.Center
            PoesisAlignment.TRAILING -> TextAlign.End
        }
        // Title & Multi-line Epigraph
        Column(modifier = Modifier.padding(horizontal = 16.dp, vertical = 8.dp), verticalArrangement = Arrangement.spacedBy(6.dp)) {
            BasicTextField(
                value = title,
                onValueChange = { title = it },
                textStyle = TextStyle(
                    color = Color.White,
                    fontSize = 20.sp,
                    fontWeight = if (editorVeiled) FontWeight.Normal else FontWeight.Bold,
                    fontFamily = if (editorVeiled) activeLoreenFont else FontFamily.Serif,
                    textAlign = editorAlign
                ),
                cursorBrush = SolidColor(accent),
                decorationBox = { inner ->
                    if (title.isEmpty()) Text("Title (optional for poems)", color = Color.White.copy(alpha = 0.35f), fontSize = 20.sp, fontFamily = FontFamily.Serif)
                    inner()
                },
                modifier = Modifier.fillMaxWidth()
            )
            BasicTextField(
                value = subtitle,
                onValueChange = { subtitle = it },
                singleLine = false,
                maxLines = 6,
                textStyle = TextStyle(
                    color = Color.White.copy(alpha = 0.72f),
                    fontSize = 13.5.sp,
                    lineHeight = 19.sp,
                    fontStyle = if (editorVeiled) FontStyle.Normal else FontStyle.Italic,
                    fontFamily = if (editorVeiled) activeLoreenFont else FontFamily.Serif,
                    textAlign = editorAlign
                ),
                cursorBrush = SolidColor(accent),
                decorationBox = { inner ->
                    if (subtitle.isEmpty()) Text("Epigraph or dedication (multi-line)…", color = Color.White.copy(alpha = 0.3f), fontSize = 13.5.sp, fontStyle = FontStyle.Italic, fontFamily = FontFamily.Serif)
                    inner()
                },
                modifier = Modifier.fillMaxWidth()
            )
        }

        HorizontalDivider(color = Color.White.copy(alpha = 0.1f))

        // Voice & Formatting Toolbar
        Row(
            modifier = Modifier
                .fillMaxWidth()
                .horizontalScroll(rememberScrollState())
                .padding(horizontal = 14.dp, vertical = 8.dp),
            verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.spacedBy(8.dp)
        ) {
            Row(
                modifier = Modifier
                    .clip(CircleShape)
                    .background(if (voice.isRecording) Color(0xFFEF4444) else accent)
                    .clickable { startOrRequestMic() }
                    .padding(horizontal = 12.dp, vertical = 6.dp),
                verticalAlignment = Alignment.CenterVertically
            ) {
                Icon(
                    imageVector = if (voice.isRecording) Icons.Filled.Stop else Icons.Filled.Mic,
                    contentDescription = null,
                    tint = if (voice.isRecording) Color.White else Color.Black,
                    modifier = Modifier.size(14.dp)
                )
                Spacer(Modifier.width(4.dp))
                Text(
                    text = if (voice.isRecording) "Stop" else "Dictate",
                    color = if (voice.isRecording) Color.White else Color.Black,
                    fontSize = 11.5.sp,
                    fontWeight = FontWeight.Bold
                )
            }

            Text(
                text = voice.speechLocale.label,
                color = Color.White,
                fontSize = 11.sp,
                fontWeight = FontWeight.Bold,
                fontFamily = FontFamily.Monospace,
                modifier = Modifier
                    .clip(CircleShape)
                    .background(Color.White.copy(alpha = 0.12f))
                    .clickable {
                        val next = if (voice.speechLocale == AndroidSpeechLocale.ROMANIAN) AndroidSpeechLocale.ENGLISH else AndroidSpeechLocale.ROMANIAN
                        voice.speechLocale = next
                        language = if (next == AndroidSpeechLocale.ROMANIAN) PoesisLanguage.RO else PoesisLanguage.EN
                    }
                    .padding(horizontal = 10.dp, vertical = 6.dp)
            )

            Text(
                text = if (voiceCommandsEnabled) "Cmds ON" else "Cmds OFF",
                color = if (voiceCommandsEnabled) Color(0xFF34D399) else Color.White.copy(alpha = 0.5f),
                fontSize = 10.5.sp,
                fontWeight = FontWeight.SemiBold,
                modifier = Modifier
                    .clip(CircleShape)
                    .background(Color.White.copy(alpha = 0.08f))
                    .clickable { voiceCommandsEnabled = !voiceCommandsEnabled }
                    .padding(horizontal = 9.dp, vertical = 6.dp)
            )

            Text("+ Line", color = accent, fontSize = 11.sp, fontWeight = FontWeight.SemiBold,
                modifier = Modifier.clip(CircleShape).background(accent.copy(alpha = 0.15f)).clickable { body += "\n" }.padding(horizontal = 9.dp, vertical = 6.dp))
            Text("+ Stanza", color = accent, fontSize = 11.sp, fontWeight = FontWeight.SemiBold,
                modifier = Modifier.clip(CircleShape).background(accent.copy(alpha = 0.15f)).clickable { body += "\n\n" }.padding(horizontal = 9.dp, vertical = 6.dp))

            // Direct 3-button Verse Alignment control
            Row(
                modifier = Modifier
                    .clip(RoundedCornerShape(8.dp))
                    .background(Color.White.copy(alpha = 0.08f))
                    .padding(2.dp),
                horizontalArrangement = Arrangement.spacedBy(2.dp)
            ) {
                PoesisAlignment.entries.forEach { a ->
                    val active = style.align == a
                    val icon = when (a) {
                        PoesisAlignment.LEADING -> Icons.AutoMirrored.Filled.FormatAlignLeft
                        PoesisAlignment.CENTER -> Icons.Filled.FormatAlignCenter
                        PoesisAlignment.TRAILING -> Icons.AutoMirrored.Filled.FormatAlignRight
                    }
                    Box(
                        modifier = Modifier
                            .size(28.dp, 24.dp)
                            .clip(RoundedCornerShape(6.dp))
                            .background(if (active) accent else Color.Transparent)
                            .clickable { style = style.copy(align = a) },
                        contentAlignment = Alignment.Center
                    ) {
                        Icon(icon, contentDescription = a.name, tint = if (active) Color.Black else Color.White.copy(alpha = 0.8f), modifier = Modifier.size(14.dp))
                    }
                }
            }

            PoesisPaperTheme.entries.forEach { paper ->
                val sel = style.paper == paper
                Text(
                    text = paper.displayName,
                    color = if (sel) Color.Black else Color.White.copy(alpha = 0.7f),
                    fontSize = 10.5.sp,
                    modifier = Modifier
                        .clip(CircleShape)
                        .background(if (sel) accent else Color.White.copy(alpha = 0.08f))
                        .clickable { style = style.copy(paper = paper) }
                        .padding(horizontal = 9.dp, vertical = 6.dp)
                )
            }
        }

        voice.statusError?.let { err ->
            Text(err, color = Color(0xFFFF9800), fontSize = 11.sp, modifier = Modifier.padding(horizontal = 16.dp, vertical = 3.dp))
        }

        val bodyAlign = when (style.align) {
            PoesisAlignment.LEADING -> TextAlign.Start
            PoesisAlignment.CENTER -> TextAlign.Center
            PoesisAlignment.TRAILING -> TextAlign.End
        }
        // Body Editor
        BasicTextField(
            value = body,
            onValueChange = { body = it },
            textStyle = TextStyle(
                color = Color.White,
                fontSize = 17.sp,
                lineHeight = 25.sp,
                fontFamily = if (editorVeiled) activeLoreenFont else FontFamily.Serif,
                textAlign = bodyAlign
            ),
            cursorBrush = SolidColor(accent),
            decorationBox = { inner ->
                if (body.isEmpty()) Text("Write or dictate (“vers nou” / “strofă nouă” / “new stanza”)…", color = Color.White.copy(alpha = 0.3f), fontSize = 16.sp, fontFamily = FontFamily.Serif)
                inner()
            },
            modifier = Modifier
                .weight(1f)
                .fillMaxWidth()
                .padding(horizontal = 16.dp, vertical = 10.dp)
        )

        HorizontalDivider(color = Color.White.copy(alpha = 0.1f))

        Row(
            modifier = Modifier.fillMaxWidth().padding(horizontal = 14.dp, vertical = 8.dp),
            verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.spacedBy(8.dp)
        ) {
            Text(
                text = if (isVeiled) "Veiled" else "Public",
                color = if (isVeiled) accent else Color.White.copy(alpha = 0.7f),
                fontSize = 11.sp,
                fontWeight = FontWeight.SemiBold,
                modifier = Modifier
                    .clip(CircleShape)
                    .border(1.dp, if (isVeiled) accent else Color.White.copy(alpha = 0.2f), CircleShape)
                    .clickable { isVeiled = !isVeiled }
                    .padding(horizontal = 10.dp, vertical = 5.dp)
            )
            BasicTextField(
                value = tagsText,
                onValueChange = { tagsText = it },
                textStyle = TextStyle(color = Color.White, fontSize = 11.5.sp),
                cursorBrush = SolidColor(accent),
                decorationBox = { inner ->
                    if (tagsText.isEmpty()) Text("tags, comma separated", color = Color.White.copy(alpha = 0.35f), fontSize = 11.5.sp)
                    inner()
                },
                modifier = Modifier
                    .weight(1f)
                    .clip(RoundedCornerShape(8.dp))
                    .background(Color.White.copy(alpha = 0.06f))
                    .padding(horizontal = 10.dp, vertical = 6.dp)
            )
        }
    }
}

private fun Color.Companion.opacityCompat(alpha: Float): Color = White.copy(alpha = alpha)
