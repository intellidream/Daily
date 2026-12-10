package com.intellidream.daily.presentation.loreen

import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.gestures.detectDragGestures
import androidx.compose.foundation.gestures.detectTapGestures
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.BasicTextField
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.rounded.Undo
import androidx.compose.material.icons.rounded.CheckCircle
import androidx.compose.material.icons.rounded.Close
import androidx.compose.material.icons.rounded.DeleteOutline
import androidx.compose.material.icons.rounded.Sync
import androidx.compose.material.icons.rounded.Visibility
import androidx.compose.material.icons.rounded.VisibilityOff
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.ModalBottomSheet
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.rememberModalBottomSheetState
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
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.graphics.PathEffect
import androidx.compose.ui.graphics.SolidColor
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.StrokeJoin
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.hapticfeedback.HapticFeedbackType
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.platform.LocalHapticFeedback
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.intellidream.daily.designsystem.ThemeColors
import com.intellidream.daily.model.LoreenPoint
import com.intellidream.daily.model.LoreenStrokeWeight
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch

@OptIn(ExperimentalMaterial3Api::class, ExperimentalLayoutApi::class)
@Composable
fun LoreenGlyphStudioSheet(onDismiss: () -> Unit) {
    val sheetState = rememberModalBottomSheetState(skipPartiallyExpanded = true)
    val scope = rememberCoroutineScope()
    val haptic = LocalHapticFeedback.current

    val config by LoreenCustomScriptStore.config.collectAsState()
    val activeFont by LoreenCustomScriptStore.activeFontFamily.collectAsState()
    val activeFontName by LoreenCustomScriptStore.activeFontName.collectAsState()
    val isCompiling by LoreenCustomScriptStore.isCompiling.collectAsState()
    val isSyncing by LoreenCustomScriptStore.isSyncing.collectAsState()

    val alphabet = remember { ('A'..'Z').toList() }
    var selectedLetter by remember { mutableStateOf('A') }
    var draftStrokes by remember(selectedLetter) {
        mutableStateOf(config.overrides[selectedLetter.toString()] ?: emptyList())
    }
    var activeStroke by remember { mutableStateOf<List<LoreenPoint>>(emptyList()) }
    var showGhostDefault by remember { mutableStateOf(true) }
    var previewSampleText by remember { mutableStateOf("Loreen — Secretele tale ĂÂÎȘȚ") }
    var savedToastLetter by remember { mutableStateOf<Char?>(null) }
    var showResetAllDialog by remember { mutableStateOf(false) }

    val selectedKey = selectedLetter.toString()
    val isSelectedCustomized = config.overrides.containsKey(selectedKey)

    LaunchedEffect(config.overrides, selectedLetter) {
        if (activeStroke.isEmpty() && draftStrokes.isEmpty()) {
            config.overrides[selectedKey]?.let { draftStrokes = it }
        }
    }

    ModalBottomSheet(
        onDismissRequest = onDismiss,
        sheetState = sheetState,
        containerColor = Color(0xFF060D1A),
        contentColor = Color.White
    ) {
        Column(
            modifier = Modifier
                .fillMaxWidth()
                .verticalScroll(rememberScrollState())
                .padding(horizontal = 16.dp)
                .padding(bottom = 28.dp),
            verticalArrangement = Arrangement.spacedBy(14.dp)
        ) {
            // Top Header
            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.SpaceBetween,
                verticalAlignment = Alignment.CenterVertically
            ) {
                IconButton(onClick = { scope.launch { LoreenCustomScriptStore.syncIfNeeded(force = true) } }) {
                    if (isSyncing) {
                        CircularProgressIndicator(
                            modifier = Modifier.size(18.dp),
                            strokeWidth = 2.dp,
                            color = ThemeColors.accentCyan
                        )
                    } else {
                        Icon(Icons.Rounded.Sync, contentDescription = "Sync Custom Script", tint = ThemeColors.accentCyan)
                    }
                }
                Text("Loreen Glyph Studio", fontSize = 18.sp, fontWeight = FontWeight.Bold, color = Color.White)
                IconButton(onClick = onDismiss) {
                    Icon(Icons.Rounded.Close, contentDescription = "Close", tint = Color.White.copy(alpha = 0.7f))
                }
            }

            // Mode & Stroke Weight Card
            Column(
                modifier = Modifier
                    .fillMaxWidth()
                    .clip(RoundedCornerShape(16.dp))
                    .background(Color.White.copy(alpha = 0.05f))
                    .border(1.dp, Color.White.copy(alpha = 0.10f), RoundedCornerShape(16.dp))
                    .padding(14.dp),
                verticalArrangement = Arrangement.spacedBy(12.dp)
            ) {
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.SpaceBetween,
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Column {
                        Text(config.scriptName, fontSize = 14.sp, fontWeight = FontWeight.Bold, color = Color.White)
                        Text(
                            "${config.overrides.size}/26 letters customized · v${config.version}",
                            fontSize = 11.5.sp,
                            color = Color.White.copy(alpha = 0.6f)
                        )
                    }
                    if (config.hasCustomGlyphs) {
                        Box(
                            modifier = Modifier
                                .clip(CircleShape)
                                .background(ThemeColors.accentPink.copy(alpha = 0.15f))
                                .clickable { showResetAllDialog = true }
                                .padding(horizontal = 10.dp, vertical = 5.dp)
                        ) {
                            Text("Reset All", fontSize = 11.5.sp, fontWeight = FontWeight.SemiBold, color = ThemeColors.accentPink)
                        }
                    }
                }

                // Segmented Mode Switch
                Row(
                    modifier = Modifier
                        .fillMaxWidth()
                        .clip(RoundedCornerShape(10.dp))
                        .background(Color.White.copy(alpha = 0.06f))
                        .padding(3.dp),
                    horizontalArrangement = Arrangement.spacedBy(4.dp)
                ) {
                    val isCustomMode = config.isActive && config.hasCustomGlyphs
                    StudioSegmentPill(
                        label = "Default Loreen",
                        selected = !isCustomMode,
                        enabled = true,
                        modifier = Modifier.weight(1f),
                        onClick = { scope.launch { LoreenCustomScriptStore.setCustomActive(false) } }
                    )
                    StudioSegmentPill(
                        label = "My Custom Script",
                        selected = isCustomMode,
                        enabled = config.hasCustomGlyphs,
                        modifier = Modifier.weight(1f),
                        onClick = { scope.launch { LoreenCustomScriptStore.setCustomActive(true) } }
                    )
                }

                if (!config.hasCustomGlyphs) {
                    Text(
                        "Draw and save at least one letter below to compile your custom TTF and activate it.",
                        fontSize = 11.sp,
                        color = ThemeColors.accentCyan.copy(alpha = 0.85f)
                    )
                }

                // Stroke Weight Selector
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.SpaceBetween,
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Text("Stroke Weight", fontSize = 12.sp, fontWeight = FontWeight.SemiBold, color = Color.White.copy(alpha = 0.78f))
                    Row(
                        modifier = Modifier
                            .clip(RoundedCornerShape(9.dp))
                            .background(Color.White.copy(alpha = 0.06f))
                            .padding(3.dp),
                        horizontalArrangement = Arrangement.spacedBy(4.dp)
                    ) {
                        for (w in LoreenStrokeWeight.entries) {
                            StudioSegmentPill(
                                label = w.displayName,
                                selected = config.effectiveWeight == w,
                                enabled = true,
                                modifier = Modifier.width(68.dp),
                                onClick = { scope.launch { LoreenCustomScriptStore.setStrokeWeight(w) } }
                            )
                        }
                    }
                }
            }

            // Live Font Preview Card
            Column(
                modifier = Modifier
                    .fillMaxWidth()
                    .clip(RoundedCornerShape(16.dp))
                    .background(Color.White.copy(alpha = 0.05f))
                    .border(1.dp, Color.White.copy(alpha = 0.10f), RoundedCornerShape(16.dp))
                    .padding(14.dp),
                verticalArrangement = Arrangement.spacedBy(10.dp)
            ) {
                Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween) {
                    Text("LIVE FONT PREVIEW", fontSize = 10.5.sp, fontWeight = FontWeight.Bold, color = ThemeColors.accentCyan)
                    Text(activeFontName, fontSize = 10.sp, fontFamily = FontFamily.Monospace, color = Color.White.copy(alpha = 0.45f))
                }

                Box(
                    modifier = Modifier
                        .fillMaxWidth()
                        .clip(RoundedCornerShape(9.dp))
                        .background(Color.White.copy(alpha = 0.06f))
                        .padding(horizontal = 10.dp, vertical = 8.dp)
                ) {
                    BasicTextField(
                        value = previewSampleText,
                        onValueChange = { previewSampleText = it },
                        textStyle = TextStyle(color = Color.White.copy(alpha = 0.85f), fontSize = 12.5.sp),
                        cursorBrush = SolidColor(ThemeColors.accentCyan),
                        singleLine = true,
                        modifier = Modifier.fillMaxWidth()
                    )
                }

                Text(
                    text = previewSampleText.ifBlank { "Loreen Veil" },
                    fontFamily = activeFont,
                    fontSize = 22.sp,
                    color = Color.White
                )
            }

            // Glyph Drawing Pad Card
            Column(
                modifier = Modifier
                    .fillMaxWidth()
                    .clip(RoundedCornerShape(16.dp))
                    .background(Color.White.copy(alpha = 0.05f))
                    .border(1.dp, Color.White.copy(alpha = 0.10f), RoundedCornerShape(16.dp))
                    .padding(14.dp),
                horizontalAlignment = Alignment.CenterHorizontally,
                verticalArrangement = Arrangement.spacedBy(12.dp)
            ) {
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.SpaceBetween,
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                        Box(
                            modifier = Modifier
                                .size(36.dp)
                                .clip(RoundedCornerShape(9.dp))
                                .background(ThemeColors.accentPurple.copy(alpha = 0.25f)),
                            contentAlignment = Alignment.Center
                        ) {
                            Text(selectedKey, fontSize = 20.sp, fontWeight = FontWeight.Bold, color = Color.White)
                        }
                        Column {
                            Text(
                                text = if (isSelectedCustomized) "Custom Glyph Active" else "Using Default Loreen",
                                fontSize = 13.sp,
                                fontWeight = FontWeight.SemiBold,
                                color = if (isSelectedCustomized) ThemeColors.accentCyan else Color.White.copy(alpha = 0.85f)
                            )
                            Text("Lowercase & diacritics map automatically", fontSize = 10.5.sp, color = Color.White.copy(alpha = 0.5f))
                        }
                    }

                    if (savedToastLetter == selectedLetter) {
                        Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(4.dp)) {
                            Icon(Icons.Rounded.CheckCircle, contentDescription = null, tint = ThemeColors.accentGreen, modifier = Modifier.size(15.dp))
                            Text("Saved", fontSize = 12.sp, fontWeight = FontWeight.Bold, color = ThemeColors.accentGreen)
                        }
                    }
                }

                // 1:1 Interactive Drawing Canvas
                Box(
                    modifier = Modifier
                        .size(248.dp)
                        .clip(RoundedCornerShape(20.dp))
                        .background(Color.White.copy(alpha = 0.05f))
                        .border(1.4.dp, ThemeColors.accentCyan.copy(alpha = 0.35f), RoundedCornerShape(20.dp)),
                    contentAlignment = Alignment.Center
                ) {
                    if (showGhostDefault) {
                        Text(
                            text = selectedKey,
                            fontFamily = LoreenFontFamily,
                            fontSize = 160.sp,
                            color = Color.White.copy(alpha = 0.14f)
                        )
                    }

                    Canvas(
                        modifier = Modifier
                            .matchParentSize()
                            .pointerInput(selectedLetter) {
                                detectTapGestures { offset ->
                                    val w = size.width.toDouble().coerceAtLeast(1.0)
                                    val h = size.height.toDouble().coerceAtLeast(1.0)
                                    val nx = (offset.x / w).coerceIn(0.02, 0.98)
                                    val ny = (offset.y / h).coerceIn(0.02, 0.98)
                                    draftStrokes = draftStrokes + listOf(listOf(LoreenPoint(nx, ny)))
                                }
                            }
                            .pointerInput(selectedLetter) {
                                detectDragGestures(
                                    onDragStart = { offset ->
                                        val w = size.width.toDouble().coerceAtLeast(1.0)
                                        val h = size.height.toDouble().coerceAtLeast(1.0)
                                        val nx = (offset.x / w).coerceIn(0.02, 0.98)
                                        val ny = (offset.y / h).coerceIn(0.02, 0.98)
                                        activeStroke = listOf(LoreenPoint(nx, ny))
                                    },
                                    onDrag = { change, _ ->
                                        change.consume()
                                        val w = size.width.toDouble().coerceAtLeast(1.0)
                                        val h = size.height.toDouble().coerceAtLeast(1.0)
                                        val nx = (change.position.x / w).coerceIn(0.02, 0.98)
                                        val ny = (change.position.y / h).coerceIn(0.02, 0.98)
                                        activeStroke = activeStroke + LoreenPoint(nx, ny)
                                    },
                                    onDragEnd = {
                                        if (activeStroke.isNotEmpty()) {
                                            draftStrokes = draftStrokes + listOf(activeStroke)
                                            activeStroke = emptyList()
                                        }
                                    },
                                    onDragCancel = {
                                        if (activeStroke.isNotEmpty()) {
                                            draftStrokes = draftStrokes + listOf(activeStroke)
                                            activeStroke = emptyList()
                                        }
                                    }
                                )
                            }
                    ) {
                        val w = size.width
                        val h = size.height
                        val dash = PathEffect.dashPathEffect(floatArrayOf(10f, 10f), 0f)
                        val guideColor = Color.White.copy(alpha = 0.12f)
                        val capY = h * 0.183f
                        val midY = h * 0.50f
                        val baseY = h * 0.817f
                        drawLine(guideColor, Offset(16f, capY), Offset(w - 16f, capY), strokeWidth = 2f, pathEffect = dash)
                        drawLine(guideColor, Offset(16f, midY), Offset(w - 16f, midY), strokeWidth = 2f, pathEffect = dash)
                        drawLine(guideColor, Offset(16f, baseY), Offset(w - 16f, baseY), strokeWidth = 2f, pathEffect = dash)
                        drawLine(guideColor, Offset(w * 0.5f, 16f), Offset(w * 0.5f, h - 16f), strokeWidth = 2f, pathEffect = dash)

                        val previewStrokePx = maxOf(8f, config.effectiveWeight.halfStroke * w / 430f)
                        val path = Path()
                        for (s in draftStrokes + if (activeStroke.isEmpty()) emptyList() else listOf(activeStroke)) {
                            if (s.isEmpty()) continue
                            if (s.size == 1) {
                                drawCircle(
                                    color = ThemeColors.accentCyan,
                                    radius = previewStrokePx * 0.55f,
                                    center = Offset((s[0].x * w).toFloat(), (s[0].y * h).toFloat())
                                )
                                continue
                            }
                            path.moveTo((s[0].x * w).toFloat(), (s[0].y * h).toFloat())
                            for (i in 1 until s.size) {
                                path.lineTo((s[i].x * w).toFloat(), (s[i].y * h).toFloat())
                            }
                        }
                        drawPath(
                            path = path,
                            color = ThemeColors.accentCyan,
                            style = Stroke(width = previewStrokePx, cap = StrokeCap.Round, join = StrokeJoin.Round)
                        )
                    }
                }

                // Undo / Clear / Ghost Row
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.SpaceBetween,
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                        TextButton(
                            onClick = { if (draftStrokes.isNotEmpty()) draftStrokes = draftStrokes.dropLast(1) },
                            enabled = draftStrokes.isNotEmpty()
                        ) {
                            Icon(Icons.AutoMirrored.Rounded.Undo, contentDescription = null, modifier = Modifier.size(16.dp))
                            Spacer(modifier = Modifier.width(4.dp))
                            Text("Undo", fontSize = 12.sp)
                        }
                        TextButton(
                            onClick = {
                                draftStrokes = emptyList()
                                activeStroke = emptyList()
                            },
                            enabled = draftStrokes.isNotEmpty() || activeStroke.isNotEmpty()
                        ) {
                            Icon(Icons.Rounded.DeleteOutline, contentDescription = null, modifier = Modifier.size(16.dp))
                            Spacer(modifier = Modifier.width(4.dp))
                            Text("Clear", fontSize = 12.sp)
                        }
                    }

                    TextButton(onClick = { showGhostDefault = !showGhostDefault }) {
                        Icon(
                            if (showGhostDefault) Icons.Rounded.Visibility else Icons.Rounded.VisibilityOff,
                            contentDescription = null,
                            tint = if (showGhostDefault) ThemeColors.accentPurple else Color.White.copy(alpha = 0.55f),
                            modifier = Modifier.size(16.dp)
                        )
                        Spacer(modifier = Modifier.width(4.dp))
                        Text(
                            "Ghost",
                            fontSize = 12.sp,
                            color = if (showGhostDefault) ThemeColors.accentPurple else Color.White.copy(alpha = 0.55f)
                        )
                    }
                }

                // Reset Letter + Save Letter
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.spacedBy(10.dp)
                ) {
                    if (isSelectedCustomized) {
                        Button(
                            onClick = {
                                scope.launch {
                                    LoreenCustomScriptStore.resetGlyph(selectedLetter)
                                    draftStrokes = emptyList()
                                    activeStroke = emptyList()
                                }
                            },
                            colors = ButtonDefaults.buttonColors(
                                containerColor = ThemeColors.accentPink.copy(alpha = 0.16f),
                                contentColor = ThemeColors.accentPink
                            ),
                            shape = RoundedCornerShape(12.dp),
                            modifier = Modifier.weight(1f)
                        ) {
                            Text("Reset '$selectedKey'", fontWeight = FontWeight.SemiBold)
                        }
                    }

                    Button(
                        onClick = {
                            val strokesToSave = draftStrokes
                            val letter = selectedLetter
                            haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                            scope.launch {
                                LoreenCustomScriptStore.saveGlyph(letter, strokesToSave)
                                savedToastLetter = letter
                                delay(1500)
                                if (savedToastLetter == letter) savedToastLetter = null
                            }
                        },
                        enabled = draftStrokes.isNotEmpty() && !isCompiling,
                        colors = ButtonDefaults.buttonColors(
                            containerColor = ThemeColors.accentCyan,
                            contentColor = Color.Black,
                            disabledContainerColor = Color.White.copy(alpha = 0.18f),
                            disabledContentColor = Color.White.copy(alpha = 0.45f)
                        ),
                        shape = RoundedCornerShape(12.dp),
                        modifier = Modifier.weight(1.3f)
                    ) {
                        if (isCompiling) {
                            CircularProgressIndicator(modifier = Modifier.size(16.dp), strokeWidth = 2.dp, color = Color.Black)
                        } else {
                            Text("Save Letter $selectedKey", fontWeight = FontWeight.Bold)
                        }
                    }
                }
            }

            // A–Z Letter Selector Grid
            Column(
                modifier = Modifier
                    .fillMaxWidth()
                    .clip(RoundedCornerShape(16.dp))
                    .background(Color.White.copy(alpha = 0.05f))
                    .border(1.dp, Color.White.copy(alpha = 0.10f), RoundedCornerShape(16.dp))
                    .padding(14.dp),
                verticalArrangement = Arrangement.spacedBy(10.dp)
            ) {
                Text("SELECT LETTER (A–Z)", fontSize = 10.5.sp, fontWeight = FontWeight.Bold, color = Color.White.copy(alpha = 0.55f))

                FlowRow(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.spacedBy(8.dp),
                    verticalArrangement = Arrangement.spacedBy(8.dp)
                ) {
                    for (ch in alphabet) {
                        val key = ch.toString()
                        val isSelected = (ch == selectedLetter)
                        val isCustom = config.overrides.containsKey(key)

                        Column(
                            modifier = Modifier
                                .width(48.dp)
                                .clip(RoundedCornerShape(11.dp))
                                .background(if (isSelected) ThemeColors.accentCyan.copy(alpha = 0.18f) else Color.White.copy(alpha = 0.05f))
                                .border(
                                    width = if (isSelected) 1.5.dp else 1.dp,
                                    color = when {
                                        isSelected -> ThemeColors.accentCyan
                                        isCustom -> ThemeColors.accentPurple.copy(alpha = 0.48f)
                                        else -> Color.White.copy(alpha = 0.08f)
                                    },
                                    shape = RoundedCornerShape(11.dp)
                                )
                                .clickable {
                                    selectedLetter = ch
                                    draftStrokes = config.overrides[key] ?: emptyList()
                                    activeStroke = emptyList()
                                }
                                .padding(vertical = 6.dp),
                            horizontalAlignment = Alignment.CenterHorizontally,
                            verticalArrangement = Arrangement.spacedBy(2.dp)
                        ) {
                            Box(modifier = Modifier.fillMaxWidth().padding(horizontal = 4.dp)) {
                                Text(
                                    text = key,
                                    fontFamily = activeFont,
                                    fontSize = 22.sp,
                                    color = Color.White,
                                    modifier = Modifier.align(Alignment.Center)
                                )
                                if (isCustom) {
                                    Box(
                                        modifier = Modifier
                                            .size(6.dp)
                                            .clip(CircleShape)
                                            .background(ThemeColors.accentCyan)
                                            .align(Alignment.TopEnd)
                                    )
                                }
                            }
                            Text(
                                text = key,
                                fontSize = 10.sp,
                                fontWeight = FontWeight.Bold,
                                color = if (isSelected) ThemeColors.accentCyan else Color.White.copy(alpha = 0.55f)
                            )
                        }
                    }
                }
            }
        }
    }

    if (showResetAllDialog) {
        AlertDialog(
            onDismissRequest = { showResetAllDialog = false },
            containerColor = Color(0xFF0C182D),
            title = { Text("Reset All Custom Glyphs?", color = Color.White) },
            text = {
                Text(
                    "All custom A–Z drawings will be removed and Loreen Veil will revert immediately to the official Loreen Script.",
                    color = Color.White.copy(alpha = 0.78f)
                )
            },
            confirmButton = {
                TextButton(onClick = {
                    showResetAllDialog = false
                    scope.launch {
                        LoreenCustomScriptStore.resetAllToDefaults()
                        draftStrokes = emptyList()
                        activeStroke = emptyList()
                    }
                }) {
                    Text("Reset All", color = ThemeColors.accentPink)
                }
            },
            dismissButton = {
                TextButton(onClick = { showResetAllDialog = false }) {
                    Text("Cancel", color = Color.White.copy(alpha = 0.7f))
                }
            }
        )
    }
}

@Composable
private fun StudioSegmentPill(
    label: String,
    selected: Boolean,
    enabled: Boolean,
    modifier: Modifier = Modifier,
    onClick: () -> Unit
) {
    Box(
        modifier = modifier
            .clip(RoundedCornerShape(8.dp))
            .background(if (selected) ThemeColors.accentCyan.copy(alpha = 0.22f) else Color.Transparent)
            .clickable(enabled = enabled, onClick = onClick)
            .padding(vertical = 7.dp),
        contentAlignment = Alignment.Center
    ) {
        Text(
            text = label,
            fontSize = 11.5.sp,
            fontWeight = if (selected) FontWeight.Bold else FontWeight.Medium,
            color = when {
                !enabled -> Color.White.copy(alpha = 0.3f)
                selected -> ThemeColors.accentCyan
                else -> Color.White.copy(alpha = 0.72f)
            }
        )
    }
}
