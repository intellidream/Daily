package com.intellidream.daily.presentation.dashboard

import androidx.compose.foundation.ExperimentalFoundationApi
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.combinedClickable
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
import androidx.compose.material.icons.rounded.ChevronRight
import androidx.compose.material.icons.rounded.Mic
import androidx.compose.material.icons.rounded.Terminal
import androidx.compose.material3.Icon
import androidx.compose.material3.LinearProgressIndicator
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.remember
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import com.intellidream.daily.database.PositronRepository
import com.intellidream.daily.designsystem.GlassCard
import com.intellidream.daily.designsystem.ThemeColors
import com.intellidream.daily.model.DashboardWidgetSize
import com.intellidream.daily.model.PositronMissionStatus

private val PositronIndigo = Color(0xFF818CF8)
private val PositronEmerald = Color(0xFF34D399)
private val PositronAmber = Color(0xFFFBBF24)

@OptIn(ExperimentalFoundationApi::class)
@Composable
fun PositronDashboardCard(
    size: DashboardWidgetSize,
    repository: PositronRepository,
    onOpenStudio: (autoVoice: Boolean) -> Unit,
    onLongClick: () -> Unit = {}
) {
    val nodes by repository.nodes.collectAsStateWithLifecycle()
    val missions by repository.missions.collectAsStateWithLifecycle()
    val quotas by repository.quotas.collectAsStateWithLifecycle()
    val lanConnected by repository.lanConnected.collectAsStateWithLifecycle()

    val primaryNode = remember(nodes) { nodes.firstOrNull { it.isOnline } ?: nodes.firstOrNull() }
    val pendingApprovalCount = remember(missions) { missions.count { it.isWaitingApproval } }
    val latestMission = remember(missions) { missions.firstOrNull() }
    val gemini5h = quotas?.geminiFiveHourPct
    val geminiWeekly = quotas?.geminiWeeklyPct
    val statusOnline = lanConnected || (primaryNode?.isOnline == true)

    val cardModifier = when (size) {
        DashboardWidgetSize.Small -> Modifier.fillMaxWidth().height(155.dp)
        DashboardWidgetSize.Tall, DashboardWidgetSize.Large -> Modifier.fillMaxWidth().height(324.dp)
        DashboardWidgetSize.Wide -> Modifier.fillMaxWidth()
    }

    GlassCard(
        panelCode = "10-ENG",
        modifier = cardModifier.combinedClickable(
            onClick = { onOpenStudio(false) },
            onLongClick = onLongClick
        ),
        cornerRadius = 20.dp,
        padding = if (size == DashboardWidgetSize.Small) 14.dp else 18.dp
    ) {
        when (size) {
            DashboardWidgetSize.Small -> {
                Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        horizontalArrangement = Arrangement.SpaceBetween,
                        verticalAlignment = Alignment.CenterVertically
                    ) {
                        Icon(
                            imageVector = Icons.Rounded.Terminal,
                            contentDescription = null,
                            tint = PositronIndigo,
                            modifier = Modifier.size(16.dp)
                        )
                        Box(
                            modifier = Modifier
                                .size(8.dp)
                                .clip(CircleShape)
                                .background(
                                    when {
                                        pendingApprovalCount > 0 -> PositronAmber
                                        statusOnline -> PositronEmerald
                                        else -> Color.White.copy(alpha = 0.25f)
                                    }
                                )
                        )
                    }
                    Spacer(modifier = Modifier.weight(1f))
                    Text(
                        text = if (gemini5h != null) "${gemini5h}%" else "Positron",
                        color = Color.White,
                        fontSize = 18.sp,
                        fontWeight = FontWeight.Bold
                    )
                    Text(
                        text = when {
                            pendingApprovalCount > 0 -> "$pendingApprovalCount approval"
                            primaryNode != null -> "${primaryNode.displayName} · 5h"
                            else -> "Agentic studio"
                        },
                        color = if (pendingApprovalCount > 0) PositronAmber else ThemeColors.textSecondary,
                        fontSize = 11.sp,
                        maxLines = 1,
                        overflow = TextOverflow.Ellipsis
                    )
                }
            }

            else -> {
                Column(verticalArrangement = Arrangement.spacedBy(12.dp)) {
                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        horizontalArrangement = Arrangement.SpaceBetween,
                        verticalAlignment = Alignment.CenterVertically
                    ) {
                        Row(
                            horizontalArrangement = Arrangement.spacedBy(7.dp),
                            verticalAlignment = Alignment.CenterVertically
                        ) {
                            Icon(
                                imageVector = Icons.Rounded.Terminal,
                                contentDescription = null,
                                tint = PositronIndigo,
                                modifier = Modifier.size(17.dp)
                            )
                            Text(
                                text = "Positron Studio",
                                color = PositronIndigo,
                                fontSize = 14.sp,
                                fontWeight = FontWeight.SemiBold
                            )
                            if (statusOnline) {
                                Box(
                                    modifier = Modifier
                                        .size(7.dp)
                                        .clip(CircleShape)
                                        .background(PositronEmerald)
                                )
                            }
                        }
                        Row(verticalAlignment = Alignment.CenterVertically) {
                            Text(
                                text = when {
                                    pendingApprovalCount > 0 -> "$pendingApprovalCount Approve"
                                    lanConnected -> "LAN"
                                    primaryNode != null -> primaryNode.displayName
                                    else -> "Cloud"
                                },
                                color = if (pendingApprovalCount > 0) PositronAmber else ThemeColors.textSecondary,
                                fontSize = 11.sp,
                                fontWeight = FontWeight.SemiBold
                            )
                            Icon(
                                imageVector = Icons.Rounded.ChevronRight,
                                contentDescription = null,
                                tint = PositronIndigo,
                                modifier = Modifier.size(14.dp)
                            )
                        }
                    }

                    // Mini Quota Bars
                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        horizontalArrangement = Arrangement.spacedBy(12.dp)
                    ) {
                        QuotaMiniBar(
                            label = "Gemini 5h",
                            percent = gemini5h,
                            color = PositronIndigo,
                            modifier = Modifier.weight(1f)
                        )
                        QuotaMiniBar(
                            label = "Weekly",
                            percent = geminiWeekly,
                            color = PositronEmerald,
                            modifier = Modifier.weight(1f)
                        )
                    }

                    latestMission?.let { m ->
                        val badgeColor = when (m.status) {
                            PositronMissionStatus.AWAITING_APPROVAL -> PositronAmber
                            PositronMissionStatus.RUNNING, PositronMissionStatus.QUEUED -> PositronIndigo
                            PositronMissionStatus.COMPLETED -> PositronEmerald
                            else -> Color(0xFFFF6B6B)
                        }
                        Row(
                            modifier = Modifier.fillMaxWidth(),
                            verticalAlignment = Alignment.CenterVertically,
                            horizontalArrangement = Arrangement.spacedBy(8.dp)
                        ) {
                            Box(
                                modifier = Modifier
                                    .size(7.dp)
                                    .clip(CircleShape)
                                    .background(badgeColor)
                            )
                            Text(
                                text = m.displayTitle,
                                color = Color.White,
                                fontSize = 12.5.sp,
                                maxLines = 1,
                                overflow = TextOverflow.Ellipsis,
                                modifier = Modifier.weight(1f)
                            )
                            Text(
                                text = m.projectSlug,
                                color = ThemeColors.textMuted,
                                fontSize = 11.sp,
                                maxLines = 1
                            )
                        }
                    }

                    // Quick action pills
                    Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                        Row(
                            modifier = Modifier
                                .clip(RoundedCornerShape(50))
                                .background(PositronIndigo.copy(alpha = 0.22f))
                                .border(1.dp, PositronIndigo.copy(alpha = 0.45f), RoundedCornerShape(50))
                                .clickable { onOpenStudio(false) }
                                .padding(horizontal = 12.dp, vertical = 6.dp),
                            verticalAlignment = Alignment.CenterVertically
                        ) {
                            Icon(
                                imageVector = Icons.Rounded.Terminal,
                                contentDescription = null,
                                tint = Color.White,
                                modifier = Modifier.size(13.dp)
                            )
                            Spacer(Modifier.width(5.dp))
                            Text(
                                text = "Prompt",
                                color = Color.White,
                                fontSize = 11.5.sp,
                                fontWeight = FontWeight.SemiBold,
                                maxLines = 1
                            )
                        }
                        Row(
                            modifier = Modifier
                                .clip(RoundedCornerShape(50))
                                .background(Color.White.copy(alpha = 0.10f))
                                .border(1.dp, Color.White.copy(alpha = 0.18f), RoundedCornerShape(50))
                                .clickable { onOpenStudio(true) }
                                .padding(horizontal = 12.dp, vertical = 6.dp),
                            verticalAlignment = Alignment.CenterVertically
                        ) {
                            Icon(
                                imageVector = Icons.Rounded.Mic,
                                contentDescription = null,
                                tint = PositronIndigo,
                                modifier = Modifier.size(13.dp)
                            )
                            Spacer(Modifier.width(5.dp))
                            Text(
                                text = "Voice",
                                color = Color.White,
                                fontSize = 11.5.sp,
                                fontWeight = FontWeight.SemiBold,
                                maxLines = 1
                            )
                        }
                    }
                }
            }
        }
    }
}

@Composable
private fun QuotaMiniBar(
    label: String,
    percent: Int?,
    color: Color,
    modifier: Modifier = Modifier
) {
    Column(modifier = modifier, verticalArrangement = Arrangement.spacedBy(4.dp)) {
        Row(
            modifier = Modifier.fillMaxWidth(),
            horizontalArrangement = Arrangement.SpaceBetween
        ) {
            Text(label, color = ThemeColors.textSecondary, fontSize = 10.5.sp)
            Text(
                text = if (percent != null) "$percent%" else "—",
                color = Color.White,
                fontSize = 10.5.sp,
                fontWeight = FontWeight.Bold
            )
        }
        LinearProgressIndicator(
            progress = { ((percent ?: 0) / 100f).coerceIn(0f, 1f) },
            modifier = Modifier
                .fillMaxWidth()
                .height(5.dp)
                .clip(RoundedCornerShape(4.dp)),
            color = when {
                (percent ?: 100) < 15 -> Color(0xFFFF6B6B)
                (percent ?: 100) < 35 -> PositronAmber
                else -> color
            },
            trackColor = Color.White.copy(alpha = 0.10f)
        )
    }
}
