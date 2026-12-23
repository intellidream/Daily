package com.intellidream.daily.presentation.poesis

import android.content.Context
import android.content.Intent
import android.graphics.Bitmap
import android.graphics.Canvas
import android.graphics.LinearGradient
import android.graphics.Paint
import android.graphics.Shader
import android.graphics.Typeface
import android.text.Layout
import android.text.StaticLayout
import android.text.TextPaint
import android.widget.Toast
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
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.filled.ArrowBack
import androidx.compose.material.icons.automirrored.filled.FormatAlignLeft
import androidx.compose.material.icons.automirrored.filled.FormatAlignRight
import androidx.compose.material.icons.filled.Delete
import androidx.compose.material.icons.filled.Favorite
import androidx.compose.material.icons.filled.FavoriteBorder
import androidx.compose.material.icons.filled.FormatAlignCenter
import androidx.compose.material.icons.filled.Fullscreen
import androidx.compose.material.icons.filled.FullscreenExit
import androidx.compose.material.icons.filled.MoreVert
import androidx.compose.material.icons.filled.Visibility
import androidx.compose.material.icons.filled.VisibilityOff
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontStyle
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.core.content.FileProvider
import com.intellidream.daily.designsystem.LcarsSoundEngine
import com.intellidream.daily.designsystem.LocalDailySkin
import com.intellidream.daily.designsystem.LocalLcarsPalette
import com.intellidream.daily.model.PoesisAlignment
import com.intellidream.daily.model.PoesisEntry
import com.intellidream.daily.model.PoesisEntryKind
import com.intellidream.daily.model.PoesisFontFamily
import com.intellidream.daily.model.PoesisFormattingEngine
import com.intellidream.daily.model.PoesisPaperTheme
import com.intellidream.daily.model.PoesisStardate
import com.intellidream.daily.model.PoesisStyle
import com.intellidream.daily.presentation.loreen.LoreenCustomScriptStore
import java.io.File
import java.io.FileOutputStream

private fun parseHex(hex: String, fallback: Color = Color(0xFF0B1020)): Color =
    runCatching { Color(android.graphics.Color.parseColor(hex)) }.getOrDefault(fallback)

@Composable
fun PoesisFolioReaderView(
    entry: PoesisEntry,
    isLoreenVeilGlobal: Boolean,
    isPeeking: Boolean,
    isFullStudioMode: Boolean = false,
    onToggleFullStudio: (() -> Unit)? = null,
    onTogglePeek: (() -> Unit)? = null,
    onEdit: () -> Unit,
    onToggleFavorite: () -> Unit,
    onToggleVeil: () -> Unit,
    onStyleChange: ((PoesisStyle) -> Unit)? = null,
    onSendToTagdos: () -> Unit,
    onDelete: () -> Unit,
    onBack: (() -> Unit)? = null,
    modifier: Modifier = Modifier
) {
    val context = LocalContext.current
    val skin = LocalDailySkin.current
    val isLcars = skin.isLcars
    val p = LocalLcarsPalette.current
    val paper = entry.style.paper

    val bg = if (isLcars) Color.Black else parseHex(paper.bgHex)
    val bg2 = if (isLcars) p.surfaceElevated else parseHex(paper.bgSecondaryHex)
    val ink = if (isLcars) Color.White else parseHex(paper.inkHex)
    val muted = if (isLcars) p.textMuted else parseHex(paper.mutedInkHex)
    val accent = if (isLcars) p.primary else parseHex(paper.accentHex)

    val hasAnyVeil = isLoreenVeilGlobal || entry.isVeiled
    val effectiveVeil = hasAnyVeil && !isPeeking
    val activeLoreenFont by LoreenCustomScriptStore.activeFontFamily.collectAsState()

    val bodyFont = remember(entry.style.font, effectiveVeil, activeLoreenFont) {
        if (effectiveVeil) activeLoreenFont
        else when (entry.style.font) {
            PoesisFontFamily.SERIF, PoesisFontFamily.ITALIC -> FontFamily.Serif
            PoesisFontFamily.SANS -> FontFamily.SansSerif
            PoesisFontFamily.MONO -> FontFamily.Monospace
        }
    }
    // Never apply synthetic Italic when Loreen custom script is active
    val bodyStyle = if (!effectiveVeil && entry.style.font == PoesisFontFamily.ITALIC) FontStyle.Italic else FontStyle.Normal
    val textAlign = when (entry.style.align) {
        PoesisAlignment.LEADING -> TextAlign.Start
        PoesisAlignment.CENTER -> TextAlign.Center
        PoesisAlignment.TRAILING -> TextAlign.End
    }
    val hAlign = when (entry.style.align) {
        PoesisAlignment.LEADING -> Alignment.Start
        PoesisAlignment.CENTER -> Alignment.CenterHorizontally
        PoesisAlignment.TRAILING -> Alignment.End
    }

    var menuExpanded by remember { mutableStateOf(false) }
    var showExportDialog by remember { mutableStateOf(false) }

    if (showExportDialog) {
        PoesisExportPreviewDialog(
            entry = entry,
            isLcarsSkin = isLcars,
            lcarsAccentHex = "#FF9900",
            onDismiss = { showExportDialog = false },
            onShare = { selectedPaper, selectedAlign, selectedAspect, useLcarsCard, showStardate ->
                showExportDialog = false
                sharePoemCardPng(
                    context = context,
                    entry = entry,
                    paper = selectedPaper,
                    align = selectedAlign,
                    aspect = selectedAspect,
                    useLcarsCard = useLcarsCard,
                    showStardate = showStardate,
                    lcarsAccentHex = "#FF9900"
                )
            }
        )
    }

    Column(
        modifier = modifier
            .fillMaxSize()
            .background(Brush.verticalGradient(listOf(bg, bg2)))
    ) {
        // Toolbar
        Row(
            modifier = Modifier
                .fillMaxWidth()
                .padding(horizontal = 14.dp, vertical = 10.dp),
            verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.spacedBy(7.dp)
        ) {
            if (onBack != null) {
                Row(
                    modifier = Modifier
                        .clip(if (isLcars) RoundedCornerShape(topStart = 14.dp, bottomStart = 14.dp, topEnd = 3.dp, bottomEnd = 3.dp) else CircleShape)
                        .background(if (isLcars) p.secondary else ink.copy(alpha = 0.1f))
                        .clickable {
                            if (isLcars) LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.BACK)
                            onBack()
                        }
                        .padding(horizontal = if (isLcars) 10.dp else 8.dp, vertical = 6.dp),
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(3.dp)
                ) {
                    Icon(
                        Icons.AutoMirrored.Filled.ArrowBack,
                        contentDescription = "Back",
                        tint = if (isLcars) p.textOnPill else ink,
                        modifier = Modifier.size(15.dp)
                    )
                    if (isLcars) {
                        Text("LIST", color = p.textOnPill, fontSize = 10.sp, fontWeight = FontWeight.Bold)
                    }
                }
            }
            Column(modifier = Modifier.weight(1f)) {
                Text(
                    text = if (isLcars) "PERSONAL LOG // ${entry.entryKind.lcarsLabel}" else entry.entryKind.displayName,
                    color = accent,
                    fontSize = 11.sp,
                    fontWeight = FontWeight.Bold,
                    maxLines = 1
                )
                Text(
                    text = if (isLcars) PoesisStardate.displayString(entry.writtenAtEpochMs) else entry.writtenAt.take(10),
                    color = muted,
                    fontSize = 10.sp,
                    fontFamily = if (isLcars) FontFamily.Monospace else FontFamily.Default,
                    maxLines = 1
                )
            }
            if (hasAnyVeil && onTogglePeek != null) {
                Icon(
                    imageVector = if (isPeeking) Icons.Filled.Visibility else Icons.Filled.VisibilityOff,
                    contentDescription = "Peek",
                    tint = if (isPeeking) Color(0xFF34D399) else accent,
                    modifier = Modifier.size(21.dp).clickable { onTogglePeek() }
                )
            }
            if (onToggleFullStudio != null) {
                Icon(
                    imageVector = if (isFullStudioMode) Icons.Filled.FullscreenExit else Icons.Filled.Fullscreen,
                    contentDescription = if (isFullStudioMode) "Split" else "Expand",
                    tint = if (isFullStudioMode) accent else muted,
                    modifier = Modifier.size(22.dp).clickable { onToggleFullStudio() }
                )
            }
            Icon(
                imageVector = if (entry.isFavorite) Icons.Filled.Favorite else Icons.Filled.FavoriteBorder,
                contentDescription = "Favorite",
                tint = if (entry.isFavorite) Color(0xFFEC4899) else muted,
                modifier = Modifier.size(20.dp).clickable { onToggleFavorite() }
            )
            // Direct visible Trash button
            Icon(
                imageVector = Icons.Filled.Delete,
                contentDescription = "Move to Trash",
                tint = Color(0xFFEF4444).copy(alpha = 0.88f),
                modifier = Modifier
                    .clip(CircleShape)
                    .background(Color(0xFFEF4444).copy(alpha = 0.14f))
                    .clickable {
                        if (isLcars) LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.ALERT)
                        onDelete()
                    }
                    .padding(5.dp)
                    .size(16.dp)
            )
            Box {
                Icon(
                    imageVector = Icons.Filled.MoreVert,
                    contentDescription = "More",
                    tint = muted,
                    modifier = Modifier.size(21.dp).clickable { menuExpanded = true }
                )
                DropdownMenu(expanded = menuExpanded, onDismissRequest = { menuExpanded = false }) {
                    DropdownMenuItem(
                        text = { Text("Export Poem Card (PNG)…") },
                        onClick = {
                            menuExpanded = false
                            showExportDialog = true
                        }
                    )
                    DropdownMenuItem(
                        text = { Text(if (entry.isVeiled) "Unveil This Entry" else "Veil This Entry (Loreen)") },
                        onClick = {
                            menuExpanded = false
                            onToggleVeil()
                        }
                    )
                    DropdownMenuItem(
                        text = { Text("Send to TagDoS Notes") },
                        onClick = {
                            menuExpanded = false
                            onSendToTagdos()
                            Toast.makeText(context, "Sent to TagDoS Notes", Toast.LENGTH_SHORT).show()
                        }
                    )
                }
            }
            Text(
                text = if (isLcars) "EDIT" else "Edit",
                color = if (isLcars) p.textOnPill else if (paper.isLightPaper) Color.White else Color.Black,
                fontSize = 11.5.sp,
                fontWeight = FontWeight.Bold,
                modifier = Modifier
                    .clip(CircleShape)
                    .background(accent)
                    .clickable { onEdit() }
                    .padding(horizontal = 11.dp, vertical = 5.dp)
            )
        }

        // Direct Alignment & Quick Paper Strip
        if (onStyleChange != null) {
            Row(
                modifier = Modifier
                    .fillMaxWidth()
                    .padding(horizontal = 14.dp, vertical = 4.dp),
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(8.dp)
            ) {
                Row(
                    modifier = Modifier
                        .clip(RoundedCornerShape(8.dp))
                        .background(ink.copy(alpha = 0.08f))
                        .padding(2.dp),
                    horizontalArrangement = Arrangement.spacedBy(2.dp)
                ) {
                    PoesisAlignment.entries.forEach { a ->
                        val active = entry.style.align == a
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
                                .clickable { onStyleChange(entry.style.copy(align = a)) },
                            contentAlignment = Alignment.Center
                        ) {
                            Icon(
                                icon,
                                contentDescription = a.name,
                                tint = if (active) (if (paper.isLightPaper && !isLcars) Color.White else Color.Black) else muted,
                                modifier = Modifier.size(14.dp)
                            )
                        }
                    }
                }
                Spacer(Modifier.weight(1f))
                if (!isLcars) {
                    Row(horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                        PoesisPaperTheme.entries.forEach { pTheme ->
                            val selected = entry.style.paper == pTheme
                            Box(
                                modifier = Modifier
                                    .size(18.dp)
                                    .clip(CircleShape)
                                    .background(parseHex(pTheme.bgHex))
                                    .border(if (selected) 2.dp else 1.dp, if (selected) accent else ink.copy(alpha = 0.25f), CircleShape)
                                    .clickable { onStyleChange(entry.style.copy(paper = pTheme)) }
                            )
                        }
                    }
                }
            }
        }

        if (isLcars) {
            HorizontalDivider(
                modifier = Modifier.padding(horizontal = 14.dp, vertical = 4.dp),
                thickness = 2.dp,
                color = accent.copy(alpha = 0.45f)
            )
        }

        // Literary Body — preserves original casing and literary font even in LCARS
        Box(
            modifier = Modifier
                .weight(1f)
                .fillMaxWidth()
                .verticalScroll(rememberScrollState()),
            contentAlignment = Alignment.TopCenter
        ) {
            Column(
                modifier = Modifier
                    .widthIn(max = 680.dp)
                    .fillMaxWidth()
                    .padding(horizontal = 24.dp, vertical = 22.dp),
                horizontalAlignment = hAlign,
                verticalArrangement = Arrangement.spacedBy(16.dp)
            ) {
                Text(
                    text = entry.displayTitle,
                    color = ink,
                    fontSize = 28.sp,
                    fontWeight = if (effectiveVeil) FontWeight.Normal else FontWeight.Bold,
                    fontFamily = if (effectiveVeil) activeLoreenFont else if (entry.style.font == PoesisFontFamily.MONO) FontFamily.Monospace else FontFamily.Serif,
                    textAlign = textAlign,
                    modifier = Modifier.fillMaxWidth()
                )

                if (entry.subtitle.isNotBlank()) {
                    Text(
                        text = entry.subtitle,
                        color = muted,
                        fontSize = 14.5.sp,
                        fontFamily = if (effectiveVeil) activeLoreenFont else FontFamily.Serif,
                        fontStyle = if (effectiveVeil) FontStyle.Normal else FontStyle.Italic,
                        textAlign = textAlign,
                        modifier = Modifier.fillMaxWidth()
                    )
                }

                Box(
                    modifier = Modifier
                        .width(56.dp)
                        .height(1.5.dp)
                        .background(accent.copy(alpha = 0.45f))
                )

                if (entry.entryKind == PoesisEntryKind.POEM) {
                    val stanzas = remember(entry.body) { PoesisFormattingEngine.splitStanzas(entry.body) }
                    if (stanzas.isEmpty()) {
                        Text("Empty folio — tap Edit or dictate your first verse.", color = ink.copy(alpha = 0.45f), fontFamily = FontFamily.Serif, fontStyle = FontStyle.Italic)
                    } else {
                        stanzas.forEachIndexed { idx, lines ->
                            Column(
                                modifier = Modifier.fillMaxWidth(),
                                horizontalAlignment = hAlign,
                                verticalArrangement = Arrangement.spacedBy(6.dp)
                            ) {
                                lines.forEach { line ->
                                    Text(
                                        text = line,
                                        color = ink.copy(alpha = 0.95f),
                                        fontSize = entry.style.fontSize.bodySp.sp,
                                        lineHeight = entry.style.fontSize.lineHeightSp.sp,
                                        fontFamily = bodyFont,
                                        fontStyle = bodyStyle,
                                        textAlign = textAlign,
                                        modifier = Modifier.fillMaxWidth()
                                    )
                                }
                            }
                            if (entry.style.stanzaDivider && idx < stanzas.lastIndex) {
                                Text("✦", color = accent.copy(alpha = 0.65f), fontSize = 11.sp)
                            }
                        }
                    }
                } else {
                    val paragraphs = remember(entry.body) {
                        entry.body.replace("\r\n", "\n").split("\n\n").map { it.trim() }.filter { it.isNotEmpty() }
                    }
                    if (paragraphs.isEmpty()) {
                        Text("Begin writing your page…", color = ink.copy(alpha = 0.45f), fontFamily = FontFamily.Serif, fontStyle = FontStyle.Italic)
                    } else {
                        paragraphs.forEachIndexed { idx, para ->
                            if (idx == 0 && entry.style.dropCap && !effectiveVeil && para.length > 1) {
                                Row(verticalAlignment = Alignment.Top, modifier = Modifier.fillMaxWidth()) {
                                    Text(
                                        text = para.first().toString(),
                                        color = accent,
                                        fontSize = 44.sp,
                                        fontWeight = FontWeight.Bold,
                                        fontFamily = FontFamily.Serif,
                                        modifier = Modifier.padding(end = 6.dp)
                                    )
                                    Text(
                                        text = para.drop(1),
                                        color = ink.copy(alpha = 0.95f),
                                        fontSize = entry.style.fontSize.bodySp.sp,
                                        lineHeight = entry.style.fontSize.lineHeightSp.sp,
                                        fontFamily = bodyFont,
                                        fontStyle = bodyStyle,
                                        textAlign = textAlign
                                    )
                                }
                            } else {
                                Text(
                                    text = para,
                                    color = ink.copy(alpha = 0.95f),
                                    fontSize = entry.style.fontSize.bodySp.sp,
                                    lineHeight = entry.style.fontSize.lineHeightSp.sp,
                                    fontFamily = bodyFont,
                                    fontStyle = bodyStyle,
                                    textAlign = textAlign,
                                    modifier = Modifier.fillMaxWidth()
                                )
                            }
                        }
                    }
                }

                Spacer(Modifier.height(10.dp))
                HorizontalDivider(color = ink.copy(alpha = 0.14f))
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.SpaceBetween
                ) {
                    val metricLabel = if (entry.entryKind == PoesisEntryKind.POEM) {
                        "${PoesisFormattingEngine.countVerses(entry.body)} verses · ${entry.stanzaCount} stanzas"
                    } else {
                        "${entry.wordCount} words"
                    }
                    Text("$metricLabel · ${entry.language.shortLabel}", color = muted, fontSize = 11.sp)
                    Text("SD ${entry.stardate}", color = muted, fontSize = 11.sp, fontFamily = FontFamily.Monospace)
                }
                val ctxParts = entry.contextMeta?.summaryParts().orEmpty()
                if (ctxParts.isNotEmpty()) {
                    Text(
                        text = ctxParts.joinToString(" · "),
                        color = muted.copy(alpha = 0.85f),
                        fontSize = 11.sp,
                        fontStyle = FontStyle.Italic,
                        fontFamily = FontFamily.Serif,
                        modifier = Modifier.fillMaxWidth()
                    )
                }
            }
        }
    }
}

@Composable
private fun PoesisExportPreviewDialog(
    entry: PoesisEntry,
    isLcarsSkin: Boolean,
    lcarsAccentHex: String,
    onDismiss: () -> Unit,
    onShare: (PoesisPaperTheme, PoesisAlignment, String, Boolean, Boolean) -> Unit
) {
    var selectedPaper by remember { mutableStateOf(entry.style.paper) }
    var selectedAlign by remember { mutableStateOf(entry.style.align) }
    var selectedAspect by remember { mutableStateOf("auto") }
    var useLcarsCard by remember { mutableStateOf(false) }
    var showStardate by remember { mutableStateOf(isLcarsSkin) }

    val cardBg = if (useLcarsCard) Color.Black else parseHex(selectedPaper.bgHex)
    val cardInk = if (useLcarsCard) Color.White else parseHex(selectedPaper.inkHex)
    val cardMuted = if (useLcarsCard) Color(0xFFA0AEC0) else parseHex(selectedPaper.mutedInkHex)
    val cardAccent = if (useLcarsCard) parseHex(lcarsAccentHex) else parseHex(selectedPaper.accentHex)
    val tAlign = when (selectedAlign) {
        PoesisAlignment.LEADING -> TextAlign.Start
        PoesisAlignment.CENTER -> TextAlign.Center
        PoesisAlignment.TRAILING -> TextAlign.End
    }

    AlertDialog(
        onDismissRequest = onDismiss,
        containerColor = Color(0xFF101520),
        title = { Text("Export Poem Card", color = Color.White, fontWeight = FontWeight.Bold) },
        text = {
            Column(
                modifier = Modifier.verticalScroll(rememberScrollState()),
                verticalArrangement = Arrangement.spacedBy(12.dp)
            ) {
                // Live preview card
                Column(
                    modifier = Modifier
                        .fillMaxWidth()
                        .clip(RoundedCornerShape(16.dp))
                        .background(cardBg)
                        .border(if (useLcarsCard) 2.dp else 1.dp, cardAccent.copy(alpha = 0.65f), RoundedCornerShape(16.dp))
                        .padding(18.dp),
                    verticalArrangement = Arrangement.spacedBy(10.dp)
                ) {
                    Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween) {
                        Text(
                            if (useLcarsCard) "PERSONAL LOG // ${entry.entryKind.lcarsLabel}" else "Poesis · ${entry.entryKind.displayName}",
                            color = cardAccent,
                            fontSize = 9.5.sp,
                            fontWeight = FontWeight.Bold
                        )
                        if (showStardate) {
                            Text("SD ${entry.stardate}", color = cardMuted, fontSize = 9.5.sp, fontFamily = FontFamily.Monospace)
                        }
                    }
                    Text(
                        entry.displayTitle,
                        color = cardInk,
                        fontSize = 18.sp,
                        fontWeight = FontWeight.Bold,
                        fontFamily = FontFamily.Serif,
                        textAlign = tAlign,
                        modifier = Modifier.fillMaxWidth()
                    )
                    if (entry.subtitle.isNotBlank()) {
                        Text(
                            entry.subtitle,
                            color = cardMuted,
                            fontSize = 11.5.sp,
                            fontStyle = FontStyle.Italic,
                            fontFamily = FontFamily.Serif,
                            textAlign = tAlign,
                            modifier = Modifier.fillMaxWidth()
                        )
                    }
                    Text(
                        entry.body.take(260),
                        color = cardInk.copy(alpha = 0.94f),
                        fontSize = 12.sp,
                        lineHeight = 17.sp,
                        fontFamily = FontFamily.Serif,
                        textAlign = tAlign,
                        modifier = Modifier.fillMaxWidth()
                    )
                }

                // Style toggle: Paper vs LCARS PADD + Aspect: Auto / 4:5 / 1:1
                Row(
                    modifier = Modifier.horizontalScroll(rememberScrollState()),
                    horizontalArrangement = Arrangement.spacedBy(6.dp),
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    listOf(false to "Paper", true to "LCARS").forEach { (flag, label) ->
                        Text(
                            text = label,
                            color = if (useLcarsCard == flag) Color.Black else Color.White.copy(alpha = 0.8f),
                            fontSize = 11.sp,
                            fontWeight = FontWeight.Bold,
                            modifier = Modifier
                                .clip(CircleShape)
                                .background(if (useLcarsCard == flag) Color.White else Color.White.copy(alpha = 0.1f))
                                .clickable { useLcarsCard = flag }
                                .padding(horizontal = 10.dp, vertical = 5.dp)
                        )
                    }
                    listOf("auto" to "Auto", "4:5" to "4:5", "1:1" to "1:1").forEach { (key, label) ->
                        Text(
                            text = label,
                            color = if (selectedAspect == key) Color.Black else Color.White.copy(alpha = 0.8f),
                            fontSize = 11.sp,
                            fontWeight = FontWeight.Bold,
                            modifier = Modifier
                                .clip(RoundedCornerShape(6.dp))
                                .background(if (selectedAspect == key) Color.White else Color.White.copy(alpha = 0.1f))
                                .clickable { selectedAspect = key }
                                .padding(horizontal = 9.dp, vertical = 5.dp)
                        )
                    }
                }

                if (!useLcarsCard) {
                    Row(
                        modifier = Modifier.horizontalScroll(rememberScrollState()),
                        horizontalArrangement = Arrangement.spacedBy(8.dp)
                    ) {
                        PoesisPaperTheme.entries.forEach { pt ->
                            Box(
                                modifier = Modifier
                                    .size(26.dp)
                                    .clip(CircleShape)
                                    .background(parseHex(pt.bgHex))
                                    .border(if (selectedPaper == pt) 2.5.dp else 1.dp, if (selectedPaper == pt) Color.White else Color.White.copy(alpha = 0.3f), CircleShape)
                                    .clickable { selectedPaper = pt }
                            )
                        }
                    }
                }

                // Alignment & Stardate toggle
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.SpaceBetween,
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Row(horizontalArrangement = Arrangement.spacedBy(4.dp)) {
                        PoesisAlignment.entries.forEach { a ->
                            val icon = when (a) {
                                PoesisAlignment.LEADING -> Icons.AutoMirrored.Filled.FormatAlignLeft
                                PoesisAlignment.CENTER -> Icons.Filled.FormatAlignCenter
                                PoesisAlignment.TRAILING -> Icons.AutoMirrored.Filled.FormatAlignRight
                            }
                            Box(
                                modifier = Modifier
                                    .size(30.dp, 28.dp)
                                    .clip(RoundedCornerShape(6.dp))
                                    .background(if (selectedAlign == a) Color.White else Color.White.copy(alpha = 0.1f))
                                    .clickable { selectedAlign = a },
                                contentAlignment = Alignment.Center
                            ) {
                                Icon(icon, null, tint = if (selectedAlign == a) Color.Black else Color.White, modifier = Modifier.size(15.dp))
                            }
                        }
                    }
                    Text(
                        text = if (showStardate) "Stardate ON" else "Stardate OFF",
                        color = if (showStardate) Color(0xFF34D399) else Color.White.copy(alpha = 0.6f),
                        fontSize = 11.5.sp,
                        fontWeight = FontWeight.SemiBold,
                        modifier = Modifier.clickable { showStardate = !showStardate }.padding(6.dp)
                    )
                }
            }
        },
        confirmButton = {
            TextButton(onClick = { onShare(selectedPaper, selectedAlign, selectedAspect, useLcarsCard, showStardate) }) {
                Text("Share PNG", fontWeight = FontWeight.Bold, color = Color(0xFFC4B5FD))
            }
        },
        dismissButton = {
            TextButton(onClick = onDismiss) { Text("Cancel", color = Color.White.copy(alpha = 0.7f)) }
        }
    )
}

private fun sharePoemCardPng(
    context: Context,
    entry: PoesisEntry,
    paper: PoesisPaperTheme,
    align: PoesisAlignment,
    aspect: String,
    useLcarsCard: Boolean,
    showStardate: Boolean,
    lcarsAccentHex: String
) {
    try {
        val maxLineChars = (entry.body + "\n" + entry.subtitle).lineSequence().maxOfOrNull { it.trim().length } ?: 24
        val width = when (aspect) {
            "4:5" -> 864
            "1:1" -> 960
            else -> when {
                maxLineChars <= 20 -> 740
                maxLineChars <= 30 -> 820
                maxLineChars <= 42 -> 920
                else -> 1020
            }
        }
        val pad = 72f
        val innerW = (width - pad * 2).toInt()
        val bgHex = if (useLcarsCard) "#000000" else paper.bgHex
        val bg2Hex = if (useLcarsCard) "#101725" else paper.bgSecondaryHex
        val inkHex = if (useLcarsCard) "#FFFFFF" else paper.inkHex
        val mutedHex = if (useLcarsCard) "#A0AEC0" else paper.mutedInkHex
        val accentHex = if (useLcarsCard) lcarsAccentHex else paper.accentHex

        val staticAlign = when (align) {
            PoesisAlignment.LEADING -> Layout.Alignment.ALIGN_NORMAL
            PoesisAlignment.CENTER -> Layout.Alignment.ALIGN_CENTER
            PoesisAlignment.TRAILING -> Layout.Alignment.ALIGN_OPPOSITE
        }

        val accentPaint = TextPaint(Paint.ANTI_ALIAS_FLAG).apply {
            color = android.graphics.Color.parseColor(accentHex)
            textSize = 28f
            typeface = Typeface.create(Typeface.SERIF, Typeface.BOLD)
        }
        val mutedPaint = TextPaint(Paint.ANTI_ALIAS_FLAG).apply {
            color = android.graphics.Color.parseColor(mutedHex)
            textSize = 26f
            typeface = Typeface.create(Typeface.MONOSPACE, Typeface.NORMAL)
        }
        val titlePaint = TextPaint(Paint.ANTI_ALIAS_FLAG).apply {
            color = android.graphics.Color.parseColor(inkHex)
            textSize = 62f
            typeface = Typeface.create(Typeface.SERIF, Typeface.BOLD)
        }
        val subPaint = TextPaint(Paint.ANTI_ALIAS_FLAG).apply {
            color = android.graphics.Color.parseColor(mutedHex)
            textSize = 34f
            typeface = Typeface.create(Typeface.SERIF, Typeface.ITALIC)
        }
        val bodyPaint = TextPaint(Paint.ANTI_ALIAS_FLAG).apply {
            color = android.graphics.Color.parseColor(inkHex)
            textSize = 42f
            typeface = Typeface.create(Typeface.SERIF, Typeface.NORMAL)
        }

        val titleLayout = StaticLayout.Builder.obtain(entry.displayTitle, 0, entry.displayTitle.length, titlePaint, innerW)
            .setAlignment(staticAlign).setLineSpacing(10f, 1.15f).build()
        val subLayout = if (entry.subtitle.isNotBlank()) {
            StaticLayout.Builder.obtain(entry.subtitle, 0, entry.subtitle.length, subPaint, innerW)
                .setAlignment(staticAlign).setLineSpacing(6f, 1.2f).build()
        } else null
        val displayBody = entry.body.replace("\r\n", "\n").take(1400)
        val bodyLayout = StaticLayout.Builder.obtain(displayBody, 0, displayBody.length, bodyPaint, innerW)
            .setAlignment(staticAlign).setLineSpacing(14f, 1.25f).build()

        val minH = when (aspect) {
            "4:5" -> (width * 1.25f).toInt()
            "1:1" -> width
            else -> 640
        }
        val computedH = (
            180 +
                titleLayout.height +
                (subLayout?.let { it.height + 24 } ?: 0) +
                64 +
                bodyLayout.height +
                140
            ).coerceIn(minH, 3600)

        val bmp = Bitmap.createBitmap(width, computedH, Bitmap.Config.ARGB_8888)
        val canvas = Canvas(bmp)
        val bgPaint = Paint().apply {
            shader = LinearGradient(
                0f, 0f, width.toFloat(), computedH.toFloat(),
                android.graphics.Color.parseColor(bgHex),
                android.graphics.Color.parseColor(bg2Hex),
                Shader.TileMode.CLAMP
            )
        }
        canvas.drawRect(0f, 0f, width.toFloat(), computedH.toFloat(), bgPaint)

        val borderPaint = Paint(Paint.ANTI_ALIAS_FLAG).apply {
            style = Paint.Style.STROKE
            strokeWidth = if (useLcarsCard) 6f else 3f
            color = android.graphics.Color.parseColor(accentHex)
            alpha = if (useLcarsCard) 190 else 100
        }
        canvas.drawRoundRect(42f, 42f, width - 42f, computedH - 42f, 38f, 38f, borderPaint)

        val headerText = if (useLcarsCard) "PERSONAL LOG // ${entry.entryKind.lcarsLabel}" else "Poesis · ${entry.entryKind.displayName}"
        canvas.drawText(headerText, pad, 118f, accentPaint)
        if (showStardate) {
            val sdText = "SD ${entry.stardate}"
            val sdW = mutedPaint.measureText(sdText)
            canvas.drawText(sdText, width - pad - sdW, 118f, mutedPaint)
        }

        var y = 175f
        canvas.save(); canvas.translate(pad, y); titleLayout.draw(canvas); canvas.restore()
        y += titleLayout.height + 20f

        if (subLayout != null) {
            canvas.save(); canvas.translate(pad, y); subLayout.draw(canvas); canvas.restore()
            y += subLayout.height + 24f
        }

        val rulePaint = Paint().apply {
            color = android.graphics.Color.parseColor(accentHex)
            alpha = 140
            strokeWidth = 3f
        }
        val ruleLen = 140f
        val ruleX = when (align) {
            PoesisAlignment.LEADING -> pad
            PoesisAlignment.CENTER -> (width - ruleLen) / 2f
            PoesisAlignment.TRAILING -> width - pad - ruleLen
        }
        canvas.drawLine(ruleX, y, ruleX + ruleLen, y, rulePaint)
        y += 44f

        canvas.save(); canvas.translate(pad, y); bodyLayout.draw(canvas); canvas.restore()

        val ctxParts = entry.contextMeta?.summaryParts().orEmpty()
        if (ctxParts.isNotEmpty()) {
            val foot = ctxParts.joinToString(" · ")
            canvas.drawText(foot, pad, computedH - 92f, mutedPaint.apply { textSize = 24f })
        }

        val outFile = File(context.cacheDir, "Poesis_${entry.id.take(8)}.png")
        FileOutputStream(outFile).use { bmp.compress(Bitmap.CompressFormat.PNG, 100, it) }
        val uri = FileProvider.getUriForFile(context, "${context.packageName}.fileprovider", outFile)
        val shareIntent = Intent(Intent.ACTION_SEND).apply {
            type = "image/png"
            putExtra(Intent.EXTRA_STREAM, uri)
            addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION)
        }
        context.startActivity(Intent.createChooser(shareIntent, "Share Poem Card"))
    } catch (e: Exception) {
        Toast.makeText(context, "Export failed: ${e.message}", Toast.LENGTH_SHORT).show()
    }
}
