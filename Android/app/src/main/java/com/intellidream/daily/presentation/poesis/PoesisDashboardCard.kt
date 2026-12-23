package com.intellidream.daily.presentation.poesis

import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.AutoStories
import androidx.compose.material.icons.filled.Mic
import androidx.compose.material.icons.filled.VisibilityOff
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.remember
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.intellidream.daily.database.PoesisRepository
import com.intellidream.daily.designsystem.LcarsSoundEngine
import com.intellidream.daily.designsystem.LocalDailySkin
import com.intellidream.daily.designsystem.LocalLcarsPalette
import com.intellidream.daily.model.DashboardWidgetSize
import com.intellidream.daily.presentation.loreen.LoreenCustomScriptStore

@Composable
fun PoesisDashboardCard(
    size: DashboardWidgetSize,
    isLoreenVeilGlobal: Boolean,
    onTap: () -> Unit,
    onDictate: () -> Unit,
    modifier: Modifier = Modifier
) {
    val context = LocalContext.current
    val repo = remember(context) { PoesisRepository(context) }
    val entries by repo.entriesFlow.collectAsState(initial = emptyList())
    val activeLoreenFont by LoreenCustomScriptStore.activeFontFamily.collectAsState()
    val latest = entries.firstOrNull()
    val draftsCount = remember(entries) { entries.count { it.isDraft } }

    val skin = LocalDailySkin.current
    val isLcars = skin.isLcars
    val p = LocalLcarsPalette.current
    val accent = if (isLcars) p.tertiary else Color(0xFFC4B5FD)
    val veiled = isLoreenVeilGlobal || (latest?.isVeiled == true)
    val shape = RoundedCornerShape(if (isLcars) 12.dp else 20.dp)

    Box(
        modifier = modifier
            .fillMaxWidth()
            .clip(shape)
            .background(
                if (isLcars) Brush.linearGradient(listOf(p.surface, p.surface))
                else Brush.linearGradient(listOf(Color(0xFF141B2D), Color(0xFF1A1530)))
            )
            .border(1.dp, accent.copy(alpha = if (isLcars) 0.35f else 0.28f), shape)
            .clickable {
                if (isLcars) LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.TAB)
                onTap()
            }
            .padding(14.dp)
    ) {
        Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
            Row(verticalAlignment = Alignment.CenterVertically) {
                Box(
                    modifier = Modifier
                        .size(26.dp)
                        .clip(RoundedCornerShape(if (isLcars) 5.dp else 7.dp))
                        .background(if (isLcars) accent else accent.copy(alpha = 0.18f)),
                    contentAlignment = Alignment.Center
                ) {
                    Icon(
                        imageVector = Icons.Filled.AutoStories,
                        contentDescription = null,
                        tint = if (isLcars) p.textOnPill else accent,
                        modifier = Modifier.size(14.dp)
                    )
                }
                Spacer(Modifier.width(8.dp))
                Column(modifier = Modifier.weight(1f)) {
                    Text(
                        text = if (isLcars) "PERSONAL LOG" else "Poesis & Journal",
                        color = if (isLcars) p.textPrimary else Color.White,
                        fontSize = 13.sp,
                        fontWeight = FontWeight.Bold,
                        maxLines = 1
                    )
                    if (isLcars && latest != null) {
                        Text(
                            text = "SD ${latest.stardate}",
                            color = p.textMuted,
                            fontSize = 9.5.sp,
                            fontFamily = FontFamily.Monospace
                        )
                    }
                }
                Box(
                    modifier = Modifier
                        .size(28.dp)
                        .clip(if (isLcars) RoundedCornerShape(6.dp) else CircleShape)
                        .background(if (isLcars) p.primary else accent)
                        .clickable {
                            if (isLcars) LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.CONFIRM)
                            onDictate()
                        },
                    contentAlignment = Alignment.Center
                ) {
                    Icon(
                        imageVector = Icons.Filled.Mic,
                        contentDescription = "Dictate",
                        tint = if (isLcars) p.textOnPill else Color.Black,
                        modifier = Modifier.size(14.dp)
                    )
                }
            }

            if (latest != null) {
                Row(
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(6.dp)
                ) {
                    Text(
                        text = if (isLcars) latest.entryKind.lcarsLabel else latest.entryKind.displayName,
                        color = if (isLcars) p.textOnPill else accent,
                        fontSize = 9.5.sp,
                        fontWeight = FontWeight.Bold,
                        modifier = Modifier
                            .clip(CircleShape)
                            .background(if (isLcars) p.secondary else accent.copy(alpha = 0.18f))
                            .padding(horizontal = 7.dp, vertical = 2.dp)
                    )
                    if (veiled) {
                        Icon(
                            imageVector = Icons.Filled.VisibilityOff,
                            contentDescription = null,
                            tint = accent.copy(alpha = 0.8f),
                            modifier = Modifier.size(11.dp)
                        )
                    }
                    if (latest.isDraft) {
                        Text("DRAFT", color = Color(0xFFFF9800), fontSize = 9.sp, fontWeight = FontWeight.Bold)
                    }
                }
                Text(
                    text = latest.displayTitle,
                    color = Color.White,
                    fontSize = 15.sp,
                    fontWeight = FontWeight.Bold,
                    fontFamily = if (veiled) activeLoreenFont else FontFamily.Serif,
                    maxLines = 1,
                    overflow = TextOverflow.Ellipsis
                )
                if (latest.excerpt.isNotBlank()) {
                    Text(
                        text = latest.excerpt,
                        color = if (isLcars) p.textMuted else Color.White.copy(alpha = 0.72f),
                        fontSize = 12.5.sp,
                        lineHeight = 17.sp,
                        fontFamily = if (veiled) activeLoreenFont else FontFamily.Serif,
                        maxLines = if (size == DashboardWidgetSize.Tall || size == DashboardWidgetSize.Large) 4 else 2,
                        overflow = TextOverflow.Ellipsis
                    )
                }
            } else {
                Text(
                    text = if (isLcars) "NO LOGS RECORDED" else "Begin Your Folio",
                    color = Color.White.copy(alpha = 0.9f),
                    fontSize = 13.5.sp,
                    fontWeight = FontWeight.SemiBold,
                    fontFamily = FontFamily.Serif
                )
                Text(
                    text = "Write or dictate poems, prose, and reflections in RO/EN.",
                    color = Color.White.copy(alpha = 0.55f),
                    fontSize = 11.5.sp,
                    maxLines = 2
                )
            }

            Row(horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                Text(
                    text = if (isLcars) "${entries.size} LOGS" else "${entries.size} entries",
                    color = if (isLcars) p.textMuted else Color.White.copy(alpha = 0.5f),
                    fontSize = 10.sp
                )
                if (draftsCount > 0) {
                    Text("· $draftsCount drafts", color = Color(0xFFFF9800), fontSize = 10.sp)
                }
            }
        }
    }
}
