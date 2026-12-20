package com.intellidream.daily.presentation.tagdos

import androidx.compose.animation.AnimatedVisibility
import androidx.compose.animation.expandVertically
import androidx.compose.animation.fadeIn
import androidx.compose.animation.fadeOut
import androidx.compose.animation.shrinkVertically
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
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
import androidx.compose.material.icons.rounded.AttachFile
import androidx.compose.material.icons.rounded.Check
import androidx.compose.material.icons.rounded.Description
import androidx.compose.material.icons.rounded.Edit
import androidx.compose.material.icons.rounded.KeyboardArrowDown
import androidx.compose.material.icons.rounded.KeyboardArrowUp
import androidx.compose.material3.Icon
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.OutlinedTextFieldDefaults
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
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
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.intellidream.daily.DailyApp
import com.intellidream.daily.database.TagdosRepository
import com.intellidream.daily.designsystem.LcarsFontFamily
import com.intellidream.daily.designsystem.LcarsSoundEngine
import com.intellidream.daily.designsystem.LocalDailySkin
import com.intellidream.daily.designsystem.LocalLcarsPalette
import com.intellidream.daily.designsystem.ThemeColors
import com.intellidream.daily.presentation.loreen.LoreenVeilText

/**
 * Interactive per-stream memo and attachment viewer with Markdown formatting,
 * collapsible header, and inline editing.
 * 1:1 Kotlin port of iOS [TagdosActiveMemoView.swift].
 */
@Composable
fun TagdosActiveMemoView(
    streamId: String,
    streamNumber: Int,
    repository: TagdosRepository,
    isPeeking: Boolean = false
) {
    val streams by repository.streams.collectAsState()
    val appSettings by DailyApp.instance.settingsRepository.settings.collectAsState()
    val isVeiled = appSettings.isLoreenVeilActiveForTagdos && !isPeeking
    val currentStream = streams.firstOrNull { it.id == streamId }

    var isCollapsed by remember { mutableStateOf(true) }
    var isEditingText by remember { mutableStateOf(false) }
    var memoDraft by remember(currentStream?.activeMemos) {
        mutableStateOf(currentStream?.activeMemos ?: "")
    }

    val hasMemos = currentStream?.activeMemos?.trim()?.isNotEmpty() == true
    val attCount = currentStream?.attachments?.size ?: 0
    val isLcars = LocalDailySkin.current.isLcars
    val p = LocalLcarsPalette.current
    val cardShape = remember(isLcars) { RoundedCornerShape(if (isLcars) 12.dp else 18.dp) }

    Row(
        modifier = Modifier
            .fillMaxWidth()
            .height(androidx.compose.foundation.layout.IntrinsicSize.Min)
            .clip(cardShape)
            .background(if (isLcars) p.surface else Color.White.copy(alpha = 0.04f))
            .then(if (isLcars) Modifier.border(1.dp, p.tertiary.copy(alpha = 0.32f), cardShape) else Modifier)
    ) {
    if (isLcars) {
        Box(Modifier.width(4.dp).fillMaxHeight().background(p.tertiary))
    }
    Column(
        modifier = Modifier
            .weight(1f)
            .padding(if (isCollapsed) 12.dp else 14.dp),
        verticalArrangement = Arrangement.spacedBy(if (isCollapsed) 0.dp else 14.dp)
    ) {
        // MARK: - Collapsible Header
        Row(
            modifier = Modifier.fillMaxWidth(),
            horizontalArrangement = Arrangement.SpaceBetween,
            verticalAlignment = Alignment.CenterVertically
        ) {
            Row(
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(8.dp),
                modifier = Modifier
                    .weight(1f)
                    .clip(RoundedCornerShape(8.dp))
                    .clickable {
                        if (isLcars) LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.TAB)
                        isCollapsed = !isCollapsed
                    }
            ) {
                Icon(
                    imageVector = Icons.Rounded.Description,
                    contentDescription = null,
                    tint = if (isLcars) p.tertiary else ThemeColors.accentCyan,
                    modifier = Modifier.size(16.dp)
                )
                Text(
                    text = if (isLcars) "ACTIVE MEMOS" else "Active Memos",
                    fontFamily = if (isLcars) LcarsFontFamily else null,
                    fontSize = 13.5.sp,
                    fontWeight = FontWeight.Bold,
                    color = if (isLcars) p.tertiary else Color.White
                )

                if (hasMemos || attCount > 0) {
                    Row(
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.spacedBy(4.dp),
                        modifier = Modifier
                            .clip(if (isLcars) RoundedCornerShape(4.dp) else CircleShape)
                            .background(if (isLcars) p.surfaceElevated else Color.White.copy(alpha = 0.08f))
                            .padding(horizontal = 6.dp, vertical = 2.dp)
                    ) {
                        if (hasMemos) {
                            Text(
                                text = if (isLcars) "MEMO" else "Memo",
                                fontFamily = if (isLcars) LcarsFontFamily else null,
                                fontSize = 9.5.sp,
                                fontWeight = FontWeight.Bold,
                                color = if (isLcars) p.accentInfo else ThemeColors.accentCyan
                            )
                        }
                        if (attCount > 0) {
                            Row(
                                verticalAlignment = Alignment.CenterVertically,
                                horizontalArrangement = Arrangement.spacedBy(2.dp)
                            ) {
                                Icon(
                                    imageVector = Icons.Rounded.AttachFile,
                                    contentDescription = null,
                                    tint = if (isLcars) p.primary else ThemeColors.accentOrange,
                                    modifier = Modifier.size(9.dp)
                                )
                                Text(
                                    text = "$attCount",
                                    fontFamily = if (isLcars) LcarsFontFamily else null,
                                    fontSize = 9.5.sp,
                                    fontWeight = FontWeight.Bold,
                                    color = if (isLcars) p.primary else ThemeColors.accentOrange
                                )
                            }
                        }
                    }
                }
            }

            Row(
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(8.dp)
            ) {
                if (!isCollapsed) {
                    Box(
                        modifier = Modifier
                            .clip(if (isLcars) RoundedCornerShape(4.dp) else CircleShape)
                            .background(
                                if (isLcars) (if (isEditingText) p.success else p.accentInfo)
                                else (if (isEditingText) ThemeColors.accentGreen else ThemeColors.accentCyan).copy(alpha = 0.18f)
                            )
                            .clickable {
                                if (isLcars) LcarsSoundEngine.play(if (isEditingText) LcarsSoundEngine.SoundEffect.CONFIRM else LcarsSoundEngine.SoundEffect.TAP)
                                if (isEditingText) {
                                    repository.updateStreamMemos(streamId, memoDraft)
                                    isEditingText = false
                                } else {
                                    memoDraft = currentStream?.activeMemos ?: ""
                                    isEditingText = true
                                }
                            }
                            .padding(horizontal = 9.dp, vertical = 4.dp)
                    ) {
                        Row(
                            verticalAlignment = Alignment.CenterVertically,
                            horizontalArrangement = Arrangement.spacedBy(3.dp)
                        ) {
                            Icon(
                                imageVector = if (isEditingText) Icons.Rounded.Check else Icons.Rounded.Edit,
                                contentDescription = null,
                                tint = if (isLcars) p.textOnPill else (if (isEditingText) ThemeColors.accentGreen else ThemeColors.accentCyan),
                                modifier = Modifier.size(11.dp)
                            )
                            Text(
                                text = if (isLcars) (if (isEditingText) "DONE" else "EDIT") else (if (isEditingText) "Done" else "Edit"),
                                fontFamily = if (isLcars) LcarsFontFamily else null,
                                fontSize = 11.sp,
                                fontWeight = FontWeight.Bold,
                                color = if (isLcars) p.textOnPill else (if (isEditingText) ThemeColors.accentGreen else ThemeColors.accentCyan)
                            )
                        }
                    }
                }

                Box(
                    modifier = Modifier
                        .size(24.dp)
                        .clip(if (isLcars) RoundedCornerShape(4.dp) else CircleShape)
                        .background(if (isLcars) p.tertiary else Color.White.copy(alpha = 0.06f))
                        .clickable {
                            if (isLcars) LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.TAB)
                            isCollapsed = !isCollapsed
                        },
                    contentAlignment = Alignment.Center
                ) {
                    Icon(
                        imageVector = if (isCollapsed) Icons.Rounded.KeyboardArrowDown else Icons.Rounded.KeyboardArrowUp,
                        contentDescription = null,
                        tint = if (isLcars) p.textOnPill else Color.White.copy(alpha = 0.45f),
                        modifier = Modifier.size(16.dp)
                    )
                }
            }
        }

        // Expanded Body
        AnimatedVisibility(
            visible = !isCollapsed,
            enter = expandVertically() + fadeIn(),
            exit = shrinkVertically() + fadeOut()
        ) {
            Column(
                modifier = Modifier.fillMaxWidth(),
                verticalArrangement = Arrangement.spacedBy(12.dp)
            ) {
                if (isEditingText) {
                    OutlinedTextField(
                        value = memoDraft,
                        onValueChange = { memoDraft = it },
                        placeholder = {
                            Text(
                                "Add reference notes, credentials, deep links, or details for Stream $streamNumber...",
                                color = Color.White.copy(alpha = 0.35f),
                                fontSize = 13.sp
                            )
                        },
                        modifier = Modifier.fillMaxWidth(),
                        minLines = 4,
                        colors = OutlinedTextFieldDefaults.colors(
                            focusedTextColor = Color.White,
                            unfocusedTextColor = Color.White,
                            focusedBorderColor = ThemeColors.accentCyan,
                            unfocusedBorderColor = Color.White.copy(alpha = 0.15f)
                        ),
                        shape = RoundedCornerShape(12.dp)
                    )
                } else {
                    if (hasMemos) {
                        LoreenVeilText(
                            text = currentStream?.activeMemos.orEmpty(),
                            isVeiled = isVeiled,
                            fontSize = 13.5.sp,
                            fontWeight = FontWeight.Normal,
                            color = Color.White.copy(alpha = 0.85f),
                            lineHeight = 19.sp,
                            modifier = Modifier
                                .fillMaxWidth()
                                .clip(RoundedCornerShape(10.dp))
                                .background(Color.White.copy(alpha = 0.03f))
                                .padding(10.dp)
                        )
                    } else {
                        Text(
                            text = "Tap 'Edit' to add reference links, credentials, or notes for Stream $streamNumber.",
                            fontSize = 12.sp,
                            fontWeight = FontWeight.Normal,
                            color = Color.White.copy(alpha = 0.40f)
                        )
                    }
                }

                // Attachments List if any
                if (attCount > 0) {
                    Column(
                        modifier = Modifier.fillMaxWidth(),
                        verticalArrangement = Arrangement.spacedBy(6.dp)
                    ) {
                        Text(
                            text = "ATTACHMENTS ($attCount)",
                            fontSize = 10.sp,
                            fontWeight = FontWeight.Bold,
                            color = Color.White.copy(alpha = 0.45f)
                        )

                        currentStream?.attachments?.forEach { att ->
                            Row(
                                modifier = Modifier
                                    .fillMaxWidth()
                                    .clip(RoundedCornerShape(8.dp))
                                    .background(Color.White.copy(alpha = 0.05f))
                                    .padding(horizontal = 10.dp, vertical = 6.dp),
                                horizontalArrangement = Arrangement.SpaceBetween,
                                verticalAlignment = Alignment.CenterVertically
                            ) {
                                Row(
                                    verticalAlignment = Alignment.CenterVertically,
                                    horizontalArrangement = Arrangement.spacedBy(6.dp)
                                ) {
                                    Icon(
                                        imageVector = Icons.Rounded.AttachFile,
                                        contentDescription = null,
                                        tint = ThemeColors.accentCyan,
                                        modifier = Modifier.size(13.dp)
                                    )
                                    Text(
                                        text = att.fileName,
                                        fontSize = 12.sp,
                                        fontWeight = FontWeight.Medium,
                                        color = Color.White
                                    )
                                }
                                Text(
                                    text = att.formattedSize,
                                    fontSize = 10.5.sp,
                                    color = Color.White.copy(alpha = 0.5f)
                                )
                            }
                        }
                    }
                }
            }
        }
    }
    }
}
