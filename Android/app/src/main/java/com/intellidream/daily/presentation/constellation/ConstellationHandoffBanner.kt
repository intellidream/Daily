package com.intellidream.daily.presentation.constellation

import androidx.compose.animation.AnimatedVisibility
import androidx.compose.animation.fadeIn
import androidx.compose.animation.fadeOut
import androidx.compose.animation.slideInVertically
import androidx.compose.animation.slideOutVertically
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.gestures.detectVerticalDragGestures
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.offset
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.rounded.ArrowForward
import androidx.compose.material.icons.rounded.Close
import androidx.compose.material.icons.rounded.Devices
import androidx.compose.material.icons.rounded.Videocam
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableFloatStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import kotlinx.coroutines.launch
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.shadow
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.hapticfeedback.HapticFeedbackType
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.platform.LocalHapticFeedback
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.IntOffset
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import com.intellidream.daily.database.PrismRepository
import com.intellidream.daily.designsystem.LcarsFontFamily
import com.intellidream.daily.designsystem.LcarsSoundEngine
import com.intellidream.daily.designsystem.LocalDailySkin
import com.intellidream.daily.designsystem.LocalLcarsPalette
import com.intellidream.daily.designsystem.ThemeColors
import com.intellidream.daily.network.OrbitConstellationService
import kotlin.math.roundToInt

@Composable
fun ConstellationHandoffBanner(
    constellationService: OrbitConstellationService,
    prismRepository: PrismRepository,
    onOpenPrismUrl: (String, String?) -> Unit,
    modifier: Modifier = Modifier
) {
    val toast by constellationService.lastAckToast.collectAsStateWithLifecycle()
    val ringAlert by constellationService.activeFindRingAlert.collectAsStateWithLifecycle()
    val camInvite by constellationService.pendingCameraInvite.collectAsStateWithLifecycle()
    val candidate by constellationService.activeHandoffCandidate.collectAsStateWithLifecycle()
    val dismissedKey by constellationService.dismissedHandoffKey.collectAsStateWithLifecycle()
    val currentUrl = prismRepository.activeTab()?.url
    val haptic = LocalHapticFeedback.current
    val scope = rememberCoroutineScope()
    val isLcars = LocalDailySkin.current.isLcars
    val palette = LocalLcarsPalette.current
    val dismissThresholdPx = with(LocalDensity.current) { 24.dp.toPx() }
    var dragOffsetY by remember { mutableFloatStateOf(0f) }

    val candidateUrl = candidate?.handoff?.url
    val candidateKey = if (candidate != null && !candidateUrl.isNullOrBlank()) "${candidate!!.deviceKey}|$candidateUrl" else null
    val showCandidate = ringAlert == null &&
        camInvite == null &&
        toast == null &&
        !candidateUrl.isNullOrBlank() &&
        candidateUrl != currentUrl &&
        candidateKey != dismissedKey

    AnimatedVisibility(
        visible = ringAlert != null || camInvite != null || toast != null || showCandidate,
        enter = fadeIn() + slideInVertically { -it },
        exit = fadeOut() + slideOutVertically { -it },
        modifier = modifier.padding(horizontal = 12.dp)
    ) {
        if (ringAlert != null) {
            Row(
                modifier = Modifier
                    .heightIn(min = 44.dp)
                    .then(if (!isLcars) Modifier.shadow(10.dp, CircleShape) else Modifier)
                    .clip(CircleShape)
                    .background(if (isLcars) Color.Black else ThemeColors.panelCanvas.copy(alpha = 0.88f))
                    .border(1.5.dp, if (isLcars) palette.alert else Color(0xFFFF9F0A), CircleShape)
                    .padding(start = 14.dp, end = 8.dp, top = 6.dp, bottom = 6.dp),
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(10.dp)
            ) {
                Text(
                    text = if (isLcars) "RINGING · ${ringAlert?.sourceDeviceName?.uppercase()}" else "Ringing from ${ringAlert?.sourceDeviceName}",
                    color = if (isLcars) palette.textBright else Color.White,
                    fontFamily = if (isLcars) LcarsFontFamily else null,
                    fontSize = 12.sp,
                    fontWeight = if (isLcars) FontWeight.Bold else FontWeight.SemiBold,
                    maxLines = 1,
                    overflow = TextOverflow.Ellipsis,
                    modifier = Modifier.widthIn(max = 190.dp)
                )
                Text(
                    text = if (isLcars) "STOP" else "Stop",
                    color = if (isLcars) palette.textOnPill else Color.Black,
                    fontFamily = if (isLcars) LcarsFontFamily else null,
                    fontSize = 11.5.sp,
                    fontWeight = FontWeight.Bold,
                    modifier = Modifier
                        .clip(CircleShape)
                        .background(if (isLcars) palette.alert else Color(0xFFFF9F0A))
                        .clickable {
                            if (isLcars) LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.BACK)
                            haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                            constellationService.stopFindRing()
                        }
                        .padding(horizontal = 14.dp, vertical = 6.dp)
                )
            }
        } else if (camInvite != null) {
            val inv = camInvite!!
            Row(
                modifier = Modifier
                    .heightIn(min = 44.dp)
                    .then(if (!isLcars) Modifier.shadow(10.dp, CircleShape) else Modifier)
                    .clip(CircleShape)
                    .background(if (isLcars) Color.Black else ThemeColors.panelCanvas.copy(alpha = 0.88f))
                    .border(1.5.dp, if (isLcars) palette.primary else ThemeColors.accentCyan.copy(alpha = 0.72f), CircleShape)
                    .padding(start = 14.dp, end = 6.dp, top = 6.dp, bottom = 6.dp),
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(8.dp)
            ) {
                Icon(
                    imageVector = Icons.Rounded.Videocam,
                    contentDescription = null,
                    tint = if (isLcars) palette.primary else ThemeColors.accentCyan,
                    modifier = Modifier.size(16.dp)
                )
                Text(
                    text = if (isLcars) "CAMERA · ${inv.sourceDeviceName.uppercase()}" else "${inv.sourceDeviceName} wants to share camera",
                    color = if (isLcars) palette.textBright else Color.White,
                    fontFamily = if (isLcars) LcarsFontFamily else null,
                    fontSize = 12.sp,
                    fontWeight = if (isLcars) FontWeight.Bold else FontWeight.SemiBold,
                    maxLines = 1,
                    overflow = TextOverflow.Ellipsis,
                    modifier = Modifier.widthIn(max = 175.dp)
                )
                Text(
                    text = if (isLcars) "ACCEPT" else "Accept",
                    color = if (isLcars) palette.textOnPill else Color.Black,
                    fontFamily = if (isLcars) LcarsFontFamily else null,
                    fontSize = 11.5.sp,
                    fontWeight = FontWeight.Bold,
                    modifier = Modifier
                        .clip(CircleShape)
                        .background(if (isLcars) palette.success else Color(0xFF34C759))
                        .clickable {
                            if (isLcars) LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.CONFIRM)
                            haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                            scope.launch { constellationService.acceptCameraShare(inv) }
                        }
                        .padding(horizontal = 12.dp, vertical = 6.dp)
                )
                Box(
                    contentAlignment = Alignment.Center,
                    modifier = Modifier
                        .size(30.dp)
                        .clip(CircleShape)
                        .background(if (isLcars) palette.alert else Color.White.copy(alpha = 0.14f))
                        .clickable {
                            if (isLcars) LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.BACK)
                            haptic.performHapticFeedback(HapticFeedbackType.TextHandleMove)
                            scope.launch { constellationService.declineCameraShare(inv) }
                        }
                ) {
                    Icon(Icons.Rounded.Close, contentDescription = "Decline", tint = if (isLcars) palette.textOnPill else Color.White, modifier = Modifier.size(14.dp))
                }
            }
        } else if (toast != null) {
            Row(
                modifier = Modifier
                    .offset { IntOffset(0, dragOffsetY.coerceAtMost(0f).roundToInt()) }
                    .pointerInput(Unit) {
                        detectVerticalDragGestures(
                            onDragEnd = {
                                if (dragOffsetY < -dismissThresholdPx) {
                                    haptic.performHapticFeedback(HapticFeedbackType.TextHandleMove)
                                    constellationService.clearAckToast()
                                }
                                dragOffsetY = 0f
                            },
                            onDragCancel = { dragOffsetY = 0f }
                        ) { _, dragAmount ->
                            dragOffsetY = (dragOffsetY + dragAmount).coerceAtMost(0f)
                        }
                    }
                    .heightIn(min = 44.dp)
                    .then(if (!isLcars) Modifier.shadow(10.dp, CircleShape) else Modifier)
                    .clip(CircleShape)
                    .background(if (isLcars) Color.Black else ThemeColors.panelCanvas.copy(alpha = 0.85f))
                    .border(if (isLcars) 1.5.dp else 1.dp, if (isLcars) palette.primary else ThemeColors.accentCyan.copy(alpha = 0.40f), CircleShape)
                    .padding(start = 14.dp, end = 4.dp, top = 4.dp, bottom = 4.dp),
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(6.dp)
            ) {
                Icon(Icons.Rounded.Devices, contentDescription = null, tint = if (isLcars) palette.primary else ThemeColors.accentCyan, modifier = Modifier.size(15.dp))
                Text(
                    text = if (isLcars) (toast ?: "").uppercase() else (toast ?: ""),
                    color = if (isLcars) palette.textBright else Color.White,
                    fontFamily = if (isLcars) LcarsFontFamily else null,
                    fontSize = 12.sp,
                    fontWeight = if (isLcars) FontWeight.Bold else FontWeight.SemiBold,
                    maxLines = 1,
                    overflow = TextOverflow.Ellipsis,
                    modifier = Modifier.widthIn(max = 220.dp)
                )
                Box(
                    contentAlignment = Alignment.Center,
                    modifier = Modifier
                        .size(40.dp)
                        .clip(CircleShape)
                        .clickable {
                            haptic.performHapticFeedback(HapticFeedbackType.TextHandleMove)
                            constellationService.clearAckToast()
                        }
                ) {
                    Box(
                        contentAlignment = Alignment.Center,
                        modifier = Modifier
                            .size(28.dp)
                            .clip(CircleShape)
                            .background(Color.White.opacityCompat(0.14f))
                    ) {
                        Icon(
                            imageVector = Icons.Rounded.Close,
                            contentDescription = "Dismiss",
                            tint = Color.White.copy(alpha = 0.88f),
                            modifier = Modifier.size(14.dp)
                        )
                    }
                }
            }
        } else if (showCandidate) {
            val c = candidate ?: return@AnimatedVisibility
            val handoff = c.handoff ?: return@AnimatedVisibility
            val url = handoff.url ?: return@AnimatedVisibility
            Row(
                modifier = Modifier
                    .offset { IntOffset(0, dragOffsetY.coerceAtMost(0f).roundToInt()) }
                    .pointerInput(candidateKey) {
                        detectVerticalDragGestures(
                            onDragEnd = {
                                if (dragOffsetY < -dismissThresholdPx) {
                                    haptic.performHapticFeedback(HapticFeedbackType.TextHandleMove)
                                    constellationService.dismissActiveHandoff()
                                }
                                dragOffsetY = 0f
                            },
                            onDragCancel = { dragOffsetY = 0f }
                        ) { _, dragAmount ->
                            dragOffsetY = (dragOffsetY + dragAmount).coerceAtMost(0f)
                        }
                    }
                    .heightIn(min = 44.dp)
                    .then(if (!isLcars) Modifier.shadow(10.dp, CircleShape) else Modifier)
                    .clip(CircleShape)
                    .background(if (isLcars) Color.Black else ThemeColors.panelCanvas.copy(alpha = 0.83f))
                    .border(if (isLcars) 1.5.dp else 1.dp, if (isLcars) palette.secondary else ThemeColors.accentBlue.copy(alpha = 0.42f), CircleShape)
                    .padding(start = 14.dp, end = 4.dp, top = 2.dp, bottom = 2.dp),
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(4.dp)
            ) {
                Row(
                    modifier = Modifier
                        .heightIn(min = 40.dp)
                        .clip(CircleShape)
                        .clickable {
                            if (isLcars) LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.SCAN)
                            haptic.performHapticFeedback(HapticFeedbackType.TextHandleMove)
                            onOpenPrismUrl(url, handoff.title)
                        }
                        .padding(end = 6.dp),
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(6.dp)
                ) {
                    Icon(Icons.Rounded.Devices, contentDescription = null, tint = if (isLcars) palette.secondary else ThemeColors.accentBlue, modifier = Modifier.size(15.dp))
                    Text(
                        text = if (isLcars) "DROP · ${c.displayName.uppercase()}: ${handoff.title.uppercase()}" else "${c.displayName}: ${handoff.title}",
                        color = if (isLcars) palette.textBright else Color.White,
                        fontFamily = if (isLcars) LcarsFontFamily else null,
                        fontSize = 12.sp,
                        fontWeight = if (isLcars) FontWeight.Bold else FontWeight.SemiBold,
                        maxLines = 1,
                        overflow = TextOverflow.Ellipsis,
                        modifier = Modifier.widthIn(max = 205.dp)
                    )
                    Icon(Icons.AutoMirrored.Rounded.ArrowForward, contentDescription = null, tint = if (isLcars) palette.primary else ThemeColors.accentCyan, modifier = Modifier.size(14.dp))
                }
                Box(
                    contentAlignment = Alignment.Center,
                    modifier = Modifier
                        .size(40.dp)
                        .clip(CircleShape)
                        .clickable {
                            haptic.performHapticFeedback(HapticFeedbackType.TextHandleMove)
                            constellationService.dismissActiveHandoff()
                        }
                ) {
                    Box(
                        contentAlignment = Alignment.Center,
                        modifier = Modifier
                            .size(28.dp)
                            .clip(CircleShape)
                            .background(Color.White.copy(alpha = 0.14f))
                    ) {
                        Icon(
                            imageVector = Icons.Rounded.Close,
                            contentDescription = "Dismiss",
                            tint = Color.White.copy(alpha = 0.88f),
                            modifier = Modifier.size(14.dp)
                        )
                    }
                }
            }
        }
    }
}

private fun Color.opacityCompat(alpha: Float): Color = copy(alpha = alpha)
