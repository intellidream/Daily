package com.intellidream.daily.presentation.poesis

import android.content.Context
import android.content.Intent
import android.graphics.Bitmap
import android.graphics.Canvas
import android.graphics.LinearGradient
import android.graphics.Paint
import android.graphics.Shader
import android.graphics.Typeface
import android.text.StaticLayout
import android.text.TextPaint
import android.widget.Toast
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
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
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.filled.ArrowBack
import androidx.compose.material.icons.filled.Delete
import androidx.compose.material.icons.filled.Favorite
import androidx.compose.material.icons.filled.FavoriteBorder
import androidx.compose.material.icons.filled.MoreVert
import androidx.compose.material.icons.filled.Visibility
import androidx.compose.material.icons.filled.VisibilityOff
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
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
import com.intellidream.daily.model.PoesisStardate
import com.intellidream.daily.presentation.loreen.LoreenFontFamily
import java.io.File
import java.io.FileOutputStream

private fun parseHex(hex: String, fallback: Color = Color(0xFF0B1020)): Color =
    runCatching { Color(android.graphics.Color.parseColor(hex)) }.getOrDefault(fallback)

@Composable
fun PoesisFolioReaderView(
    entry: PoesisEntry,
    isLoreenVeilGlobal: Boolean,
    isPeeking: Boolean,
    onEdit: () -> Unit,
    onToggleFavorite: () -> Unit,
    onToggleVeil: () -> Unit,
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
    val effectiveVeil = (isLoreenVeilGlobal || entry.isVeiled) && !isPeeking

    val bodyFont = remember(entry.style.font, effectiveVeil) {
        if (effectiveVeil) LoreenFontFamily
        else when (entry.style.font) {
            PoesisFontFamily.SERIF, PoesisFontFamily.ITALIC -> FontFamily.Serif
            PoesisFontFamily.SANS -> FontFamily.SansSerif
            PoesisFontFamily.MONO -> FontFamily.Monospace
        }
    }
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

    Column(
        modifier = modifier
            .fillMaxSize()
            .background(Brush.verticalGradient(listOf(bg, bg2)))
    ) {
        // Toolbar
        Row(
            modifier = Modifier
                .fillMaxWidth()
                .padding(horizontal = 16.dp, vertical = 10.dp),
            verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.spacedBy(8.dp)
        ) {
            if (onBack != null) {
                Box(
                    modifier = Modifier
                        .size(32.dp)
                        .clip(CircleShape)
                        .background(if (isLcars) p.primary else ink.copy(alpha = 0.1f))
                        .clickable {
                            if (isLcars) LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.BACK)
                            onBack()
                        },
                    contentAlignment = Alignment.Center
                ) {
                    Icon(
                        Icons.AutoMirrored.Filled.ArrowBack,
                        contentDescription = "Back",
                        tint = if (isLcars) p.textOnPill else ink,
                        modifier = Modifier.size(16.dp)
                    )
                }
            }
            Column(modifier = Modifier.weight(1f)) {
                Text(
                    text = if (isLcars) "PERSONAL LOG // ${entry.entryKind.lcarsLabel}" else entry.entryKind.displayName,
                    color = accent,
                    fontSize = 11.5.sp,
                    fontWeight = FontWeight.Bold
                )
                Text(
                    text = if (isLcars) PoesisStardate.displayString(entry.writtenAtEpochMs) else entry.writtenAt.take(10),
                    color = muted,
                    fontSize = 10.5.sp,
                    fontFamily = if (isLcars) FontFamily.Monospace else FontFamily.Default
                )
            }
            Icon(
                imageVector = if (entry.isFavorite) Icons.Filled.Favorite else Icons.Filled.FavoriteBorder,
                contentDescription = "Favorite",
                tint = if (entry.isFavorite) Color(0xFFEC4899) else muted,
                modifier = Modifier.size(20.dp).clickable { onToggleFavorite() }
            )
            Spacer(Modifier.width(4.dp))
            Icon(
                imageVector = if (entry.isVeiled) Icons.Filled.VisibilityOff else Icons.Filled.Visibility,
                contentDescription = "Veil",
                tint = if (entry.isVeiled) accent else muted,
                modifier = Modifier.size(20.dp).clickable { onToggleVeil() }
            )
            Box {
                Icon(
                    imageVector = Icons.Filled.MoreVert,
                    contentDescription = "More",
                    tint = muted,
                    modifier = Modifier.size(22.dp).clickable { menuExpanded = true }
                )
                DropdownMenu(expanded = menuExpanded, onDismissRequest = { menuExpanded = false }) {
                    DropdownMenuItem(
                        text = { Text("Export Poem Card (PNG)") },
                        onClick = {
                            menuExpanded = false
                            sharePoemCardPng(context, entry, isLcars, paper.bgHex, paper.bgSecondaryHex, paper.inkHex, paper.accentHex)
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
                    DropdownMenuItem(
                        text = { Text("Move to Trash", color = Color(0xFFEF4444)) },
                        leadingIcon = { Icon(Icons.Filled.Delete, null, tint = Color(0xFFEF4444)) },
                        onClick = {
                            menuExpanded = false
                            onDelete()
                        }
                    )
                }
            }
            Text(
                text = if (isLcars) "EDIT" else "Edit",
                color = if (isLcars) p.textOnPill else if (paper.isLightPaper) Color.White else Color.Black,
                fontSize = 12.sp,
                fontWeight = FontWeight.Bold,
                modifier = Modifier
                    .clip(CircleShape)
                    .background(accent)
                    .clickable { onEdit() }
                    .padding(horizontal = 12.dp, vertical = 6.dp)
            )
        }

        if (isLcars) {
            HorizontalDivider(
                modifier = Modifier.padding(horizontal = 16.dp),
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
                    .widthIn(max = 660.dp)
                    .fillMaxWidth()
                    .padding(horizontal = 24.dp, vertical = 22.dp),
                horizontalAlignment = hAlign,
                verticalArrangement = Arrangement.spacedBy(16.dp)
            ) {
                Text(
                    text = entry.displayTitle,
                    color = ink,
                    fontSize = 28.sp,
                    fontWeight = FontWeight.Bold,
                    fontFamily = if (effectiveVeil) LoreenFontFamily else FontFamily.Serif,
                    textAlign = textAlign,
                    modifier = Modifier.fillMaxWidth()
                )
                if (entry.subtitle.isNotBlank()) {
                    Text(
                        text = entry.subtitle,
                        color = muted,
                        fontSize = 14.sp,
                        fontStyle = FontStyle.Italic,
                        fontFamily = bodyFont,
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

private fun sharePoemCardPng(
    context: Context,
    entry: PoesisEntry,
    isLcars: Boolean,
    bgHex: String,
    bg2Hex: String,
    inkHex: String,
    accentHex: String
) {
    try {
        val width = 1080
        val height = 1350
        val bmp = Bitmap.createBitmap(width, height, Bitmap.Config.ARGB_8888)
        val canvas = Canvas(bmp)
        val bgPaint = Paint().apply {
            shader = LinearGradient(
                0f, 0f, width.toFloat(), height.toFloat(),
                android.graphics.Color.parseColor(if (isLcars) "#000000" else bgHex),
                android.graphics.Color.parseColor(if (isLcars) "#0E1522" else bg2Hex),
                Shader.TileMode.CLAMP
            )
        }
        canvas.drawRect(0f, 0f, width.toFloat(), height.toFloat(), bgPaint)

        val borderPaint = Paint(Paint.ANTI_ALIAS_FLAG).apply {
            style = Paint.Style.STROKE
            strokeWidth = if (isLcars) 6f else 3f
            color = android.graphics.Color.parseColor(accentHex)
            alpha = if (isLcars) 180 else 90
        }
        canvas.drawRoundRect(42f, 42f, width - 42f, height - 42f, 40f, 40f, borderPaint)

        val accentPaint = TextPaint(Paint.ANTI_ALIAS_FLAG).apply {
            color = android.graphics.Color.parseColor(accentHex)
            textSize = 28f
            typeface = Typeface.create(Typeface.SERIF, Typeface.BOLD)
        }
        val header = if (isLcars) "PERSONAL LOG // ${entry.entryKind.lcarsLabel} · SD ${entry.stardate}" else "Poesis · ${entry.entryKind.displayName}"
        canvas.drawText(header, 90f, 120f, accentPaint)

        val titlePaint = TextPaint(Paint.ANTI_ALIAS_FLAG).apply {
            color = android.graphics.Color.parseColor(if (isLcars) "#FFFFFF" else inkHex)
            textSize = 62f
            typeface = Typeface.create(Typeface.SERIF, Typeface.BOLD)
        }
        canvas.drawText(entry.displayTitle.take(30), 90f, 230f, titlePaint)

        val bodyPaint = TextPaint(Paint.ANTI_ALIAS_FLAG).apply {
            color = android.graphics.Color.parseColor(if (isLcars) "#FFFFFF" else inkHex)
            textSize = 40f
            typeface = Typeface.create(Typeface.SERIF, Typeface.NORMAL)
        }
        val layout = StaticLayout.Builder.obtain(entry.body.take(800), 0, minOf(entry.body.length, 800), bodyPaint, width - 180)
            .setLineSpacing(14f, 1.15f)
            .build()
        canvas.save()
        canvas.translate(90f, 300f)
        layout.draw(canvas)
        canvas.restore()

        val dir = File(context.cacheDir, "poesis_cards").apply { mkdirs() }
        val file = File(dir, "Poesis_${System.currentTimeMillis()}.png")
        FileOutputStream(file).use { bmp.compress(Bitmap.CompressFormat.PNG, 95, it) }

        val uri = FileProvider.getUriForFile(context, "${context.packageName}.fileprovider", file)
        val shareIntent = Intent(Intent.ACTION_SEND).apply {
            type = "image/png"
            putExtra(Intent.EXTRA_STREAM, uri)
            addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION)
        }
        context.startActivity(Intent.createChooser(shareIntent, "Share Poem Card"))
    } catch (e: Exception) {
        Toast.makeText(context, "Could not export Poem Card: ${e.message}", Toast.LENGTH_SHORT).show()
    }
}
