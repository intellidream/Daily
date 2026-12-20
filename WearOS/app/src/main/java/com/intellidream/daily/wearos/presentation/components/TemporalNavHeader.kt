package com.intellidream.daily.wearos.presentation.components

import android.view.HapticFeedbackConstants
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalView
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.wear.compose.material.Text
import com.intellidream.daily.wearos.presentation.theme.LocalWearSkin
import java.util.Locale

@Composable
fun TemporalNavHeader(
    title: String,
    canGoForward: Boolean,
    accentColor: Color,
    onPrevious: () -> Unit,
    onNext: () -> Unit,
    modifier: Modifier = Modifier
) {
    val view = LocalView.current
    val skin = LocalWearSkin.current
    val barColor = if (skin.isLcars) skin.surface else Color(0xFF161A22)
    val barBorder = if (skin.isLcars) skin.primary else Color.White.copy(alpha = 0.06f)
    val effectiveAccent = if (skin.isLcars) skin.primary else accentColor

    Row(
        modifier = modifier
            .fillMaxWidth(0.92f)
            .height(34.dp)
            .clip(skin.chipShape)
            .background(barColor)
            .border(1.dp, barBorder, skin.chipShape)
            .padding(horizontal = 4.dp),
        horizontalArrangement = Arrangement.SpaceBetween,
        verticalAlignment = Alignment.CenterVertically
    ) {
        // Previous Button (‹)
        Box(
            modifier = Modifier
                .size(width = 34.dp, height = 28.dp)
                .clip(skin.chipShape)
                .clickable {
                    view.performHapticFeedback(HapticFeedbackConstants.KEYBOARD_TAP)
                    onPrevious()
                },
            contentAlignment = Alignment.Center
        ) {
            Text(
                text = "‹",
                color = effectiveAccent,
                fontSize = 18.sp,
                fontWeight = FontWeight.Bold
            )
        }

        // Centered Date / Week Label
        Text(
            text = if (skin.isLcars) title.uppercase(Locale.getDefault()) else title,
            fontFamily = skin.titleFont,
            color = if (skin.isLcars) skin.textPrimary else Color.White,
            fontSize = 12.sp,
            fontWeight = FontWeight.SemiBold,
            textAlign = TextAlign.Center,
            maxLines = 1,
            modifier = Modifier.weight(1f)
        )

        // Next Button (›) - hidden when on current date/week
        if (canGoForward) {
            Box(
                modifier = Modifier
                    .size(width = 34.dp, height = 28.dp)
                    .clip(skin.chipShape)
                    .clickable {
                        view.performHapticFeedback(HapticFeedbackConstants.KEYBOARD_TAP)
                        onNext()
                    },
                contentAlignment = Alignment.Center
            ) {
                Text(
                    text = "›",
                    color = effectiveAccent,
                    fontSize = 18.sp,
                    fontWeight = FontWeight.Bold
                )
            }
        } else {
            // Invisible placeholder for balanced layout centering
            Box(modifier = Modifier.size(width = 34.dp, height = 28.dp))
        }
    }
}
