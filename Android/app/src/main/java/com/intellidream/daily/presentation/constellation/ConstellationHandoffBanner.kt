package com.intellidream.daily.presentation.constellation

import androidx.compose.animation.AnimatedVisibility
import androidx.compose.animation.fadeIn
import androidx.compose.animation.fadeOut
import androidx.compose.animation.slideInVertically
import androidx.compose.animation.slideOutVertically
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.rounded.ArrowForward
import androidx.compose.material.icons.rounded.Close
import androidx.compose.material.icons.rounded.Devices
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import com.intellidream.daily.database.PrismRepository
import com.intellidream.daily.designsystem.ThemeColors
import com.intellidream.daily.network.OrbitConstellationService

@Composable
fun ConstellationHandoffBanner(
    constellationService: OrbitConstellationService,
    prismRepository: PrismRepository,
    onOpenPrismUrl: (String, String?) -> Unit,
    modifier: Modifier = Modifier
) {
    val toast by constellationService.lastAckToast.collectAsStateWithLifecycle()
    val ringAlert by constellationService.activeFindRingAlert.collectAsStateWithLifecycle()
    val candidate by constellationService.activeHandoffCandidate.collectAsStateWithLifecycle()
    val currentUrl = prismRepository.activeTab()?.url

    val showCandidate = ringAlert == null &&
        toast == null &&
        candidate?.handoff?.url != null &&
        candidate?.handoff?.url != currentUrl

    AnimatedVisibility(
        visible = ringAlert != null || toast != null || showCandidate,
        enter = fadeIn() + slideInVertically { -it },
        exit = fadeOut() + slideOutVertically { -it },
        modifier = modifier
    ) {
        if (ringAlert != null) {
            Row(
                modifier = Modifier
                    .clip(CircleShape)
                    .background(Color(0xD9060B16))
                    .border(1.5.dp, Color(0xFFFF9F0A), CircleShape)
                    .padding(horizontal = 12.dp, vertical = 7.dp),
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(8.dp)
            ) {
                Text(
                    text = "Ringing from ${ringAlert?.sourceDeviceName}",
                    color = Color.White,
                    fontSize = 11.5.sp,
                    fontWeight = FontWeight.SemiBold,
                    maxLines = 1,
                    overflow = TextOverflow.Ellipsis,
                    modifier = Modifier.widthIn(max = 180.dp)
                )
                Text(
                    text = "Stop",
                    color = Color.Black,
                    fontSize = 11.sp,
                    fontWeight = FontWeight.Bold,
                    modifier = Modifier
                        .clip(CircleShape)
                        .background(Color(0xFFFF9F0A))
                        .clickable { constellationService.stopFindRing() }
                        .padding(horizontal = 10.dp, vertical = 3.dp)
                )
            }
        } else if (toast != null) {
            Row(
                modifier = Modifier
                    .clip(CircleShape)
                    .background(Color(0xCC060B16))
                    .border(1.dp, ThemeColors.accentCyan.copy(alpha = 0.35f), CircleShape)
                    .padding(horizontal = 12.dp, vertical = 7.dp),
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(8.dp)
            ) {
                Icon(Icons.Rounded.Devices, contentDescription = null, tint = ThemeColors.accentCyan, modifier = Modifier.size(14.dp))
                Text(
                    text = toast ?: "",
                    color = Color.White,
                    fontSize = 11.5.sp,
                    fontWeight = FontWeight.SemiBold,
                    maxLines = 1,
                    overflow = TextOverflow.Ellipsis,
                    modifier = Modifier.widthIn(max = 220.dp)
                )
                Icon(
                    imageVector = Icons.Rounded.Close,
                    contentDescription = "Dismiss",
                    tint = Color.White.copy(alpha = 0.65f),
                    modifier = Modifier
                        .size(14.dp)
                        .clickable { constellationService.clearAckToast() }
                )
            }
        } else if (showCandidate) {
            val c = candidate ?: return@AnimatedVisibility
            val handoff = c.handoff ?: return@AnimatedVisibility
            val url = handoff.url ?: return@AnimatedVisibility
            Row(
                modifier = Modifier
                    .clip(CircleShape)
                    .background(Color(0xC2060B16))
                    .border(1.dp, ThemeColors.accentBlue.copy(alpha = 0.38f), CircleShape)
                    .clickable { onOpenPrismUrl(url, handoff.title) }
                    .padding(horizontal = 12.dp, vertical = 7.dp),
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(6.dp)
            ) {
                Icon(Icons.Rounded.Devices, contentDescription = null, tint = ThemeColors.accentBlue, modifier = Modifier.size(14.dp))
                Text(
                    text = "${c.displayName}: ${handoff.title}",
                    color = Color.White,
                    fontSize = 11.5.sp,
                    fontWeight = FontWeight.SemiBold,
                    maxLines = 1,
                    overflow = TextOverflow.Ellipsis,
                    modifier = Modifier.widthIn(max = 210.dp)
                )
                Icon(Icons.AutoMirrored.Rounded.ArrowForward, contentDescription = null, tint = ThemeColors.accentCyan, modifier = Modifier.size(13.dp))
            }
        }
    }
}
