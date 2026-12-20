package com.intellidream.daily.wearos.presentation.components

import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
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
import androidx.compose.material.icons.filled.Add
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.wear.compose.material.Icon
import androidx.wear.compose.material.Text
import com.intellidream.daily.wearos.presentation.theme.LocalWearSkin

/**
 * Modern Wear Material 3 styled quick-add action chip with native vector icons.
 * Complies with Google Wear OS 48dp touch target guidelines and Pixel Watch styling.
 */
@Composable
fun QuickAddChip(
    icon: ImageVector,
    title: String,
    accentColor: Color,
    onClick: () -> Unit,
    modifier: Modifier = Modifier,
    iconTint: Color = accentColor
) {
    val tokens = LocalWearSkin.current
    val effectiveAccent = if (tokens.isLcars) tokens.primary else accentColor
    val effectiveTint = if (tokens.isLcars) tokens.primary else iconTint
    val borderColor = if (tokens.isLcars) tokens.primary else tokens.border
    val borderWidth = if (tokens.isLcars) 1.5.dp else 1.dp

    val context = androidx.compose.ui.platform.LocalContext.current
    val view = androidx.compose.ui.platform.LocalView.current
    Box(
        modifier = modifier
            .fillMaxWidth(0.92f)
            .height(48.dp)
            .clip(tokens.chipShape)
            .background(tokens.surface)
            .border(borderWidth, borderColor, tokens.chipShape)
            .clickable {
                if (tokens.isLcars) {
                    com.intellidream.daily.wearos.util.SoundAndHapticFeedback.playLcarsChirp(
                        context, view,
                        cue = com.intellidream.daily.wearos.util.SoundAndHapticFeedback.LcarsCue.TAP
                    )
                }
                onClick()
            }
            .padding(horizontal = 12.dp),
        contentAlignment = Alignment.CenterStart
    ) {
        Row(
            modifier = Modifier.fillMaxWidth(),
            verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.SpaceBetween
        ) {
            Row(
                verticalAlignment = Alignment.CenterVertically,
                modifier = Modifier.weight(1f, fill = false)
            ) {
                // Circular icon container
                Box(
                    modifier = Modifier
                        .size(32.dp)
                        .clip(CircleShape)
                        .background(effectiveAccent.copy(alpha = 0.16f)),
                    contentAlignment = Alignment.Center
                ) {
                    Icon(
                        imageVector = icon,
                        contentDescription = null,
                        tint = effectiveTint,
                        modifier = Modifier.size(17.dp)
                    )
                }

                Spacer(Modifier.width(10.dp))

                Text(
                    text = title,
                    fontSize = 13.sp,
                    fontFamily = tokens.titleFont,
                    fontWeight = FontWeight.SemiBold,
                    color = tokens.textPrimary,
                    maxLines = 1,
                    softWrap = false,
                    overflow = TextOverflow.Ellipsis
                )
            }

            // Right accent indicator (+)
            Box(
                modifier = Modifier
                    .size(24.dp)
                    .clip(CircleShape)
                    .background(Color.White.copy(alpha = 0.08f)),
                contentAlignment = Alignment.Center
            ) {
                Icon(
                    imageVector = Icons.Filled.Add,
                    contentDescription = null,
                    tint = effectiveAccent,
                    modifier = Modifier.size(14.dp)
                )
            }
        }
    }
}
