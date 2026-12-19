package com.intellidream.daily.designsystem

import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.drawWithCache
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp

enum class LcarsElbowCorner {
    TopLeft,
    TopRight,
    BottomLeft,
    BottomRight
}

/**
 * Pure vector LCARS sweeping L-elbow cached via `drawWithCache` for zero per-frame allocations at 120Hz.
 */
@Composable
fun LcarsElbow(
    corner: LcarsElbowCorner,
    color: Color,
    armWidth: Dp = 16.dp,
    barHeight: Dp = 20.dp,
    outerRadius: Dp = 18.dp,
    innerRadius: Dp = 10.dp,
    modifier: Modifier = Modifier
) {
    Spacer(
        modifier = modifier.drawWithCache {
            val w = size.width.coerceAtLeast(armWidth.toPx() + 2f)
            val h = size.height.coerceAtLeast(barHeight.toPx() + 2f)
            val a = armWidth.toPx().coerceAtMost(w * 0.6f)
            val b = barHeight.toPx().coerceAtMost(h * 0.8f)
            val rOut = outerRadius.toPx().coerceAtMost(minOf(w * 0.5f, h * 0.9f))
            val rIn = innerRadius.toPx().coerceAtMost((minOf(w - a, h - b)).coerceAtLeast(0f))

            val path = Path().apply {
                when (corner) {
                    LcarsElbowCorner.TopLeft -> {
                        moveTo(0f, h)
                        lineTo(0f, rOut)
                        quadraticTo(0f, 0f, rOut, 0f)
                        lineTo(w, 0f)
                        lineTo(w, b)
                        lineTo(a + rIn, b)
                        quadraticTo(a, b, a, b + rIn)
                        lineTo(a, h)
                        close()
                    }
                    LcarsElbowCorner.TopRight -> {
                        moveTo(w, h)
                        lineTo(w, rOut)
                        quadraticTo(w, 0f, w - rOut, 0f)
                        lineTo(0f, 0f)
                        lineTo(0f, b)
                        lineTo(w - a - rIn, b)
                        quadraticTo(w - a, b, w - a, b + rIn)
                        lineTo(w - a, h)
                        close()
                    }
                    LcarsElbowCorner.BottomLeft -> {
                        moveTo(0f, 0f)
                        lineTo(0f, h - rOut)
                        quadraticTo(0f, h, rOut, h)
                        lineTo(w, h)
                        lineTo(w, h - b)
                        lineTo(a + rIn, h - b)
                        quadraticTo(a, h - b, a, h - b - rIn)
                        lineTo(a, 0f)
                        close()
                    }
                    LcarsElbowCorner.BottomRight -> {
                        moveTo(w, 0f)
                        lineTo(w, h - rOut)
                        quadraticTo(w, h, w - rOut, h)
                        lineTo(0f, h)
                        lineTo(0f, h - b)
                        lineTo(w - a - rIn, h - b)
                        quadraticTo(w - a, h - b, w - a, h - b - rIn)
                        lineTo(w - a, 0f)
                        close()
                    }
                }
            }
            onDrawBehind {
                drawPath(path = path, color = color)
            }
        }
    )
}

/**
 * Horizontal LCARS segmented bar locked to exact [height] so top/bottom edges align pixel-for-pixel
 * with [LcarsElbow] (barHeight = height).
 */
@Composable
fun LcarsSegmentedRule(
    palette: LcarsPalette,
    height: Dp = 20.dp,
    label: String? = null,
    rightEndCap: Boolean = true,
    modifier: Modifier = Modifier
) {
    Row(
        modifier = modifier.height(height),
        horizontalArrangement = Arrangement.spacedBy(3.dp),
        verticalAlignment = Alignment.CenterVertically
    ) {
        Box(
            modifier = Modifier
                .weight(1f)
                .fillMaxHeight()
                .background(palette.secondary)
        )
        Box(
            modifier = Modifier
                .width(24.dp)
                .fillMaxHeight()
                .background(palette.tertiary)
        )
        if (!label.isNullOrEmpty()) {
            Text(
                text = label,
                color = palette.primary,
                fontFamily = LcarsFontFamily,
                fontWeight = FontWeight.Bold,
                fontSize = (height.value * 0.78f).coerceAtLeast(10f).sp,
                lineHeight = height.value.sp,
                maxLines = 1,
                modifier = Modifier.padding(horizontal = 3.dp)
            )
        }
        Box(
            modifier = Modifier
                .width(16.dp)
                .fillMaxHeight()
                .background(palette.quaternary)
        )
        if (rightEndCap) {
            val endShape = RoundedCornerShape(
                topStart = 0.dp,
                bottomStart = 0.dp,
                topEnd = height * 0.5f,
                bottomEnd = height * 0.5f
            )
            Box(
                modifier = Modifier
                    .width(14.dp)
                    .fillMaxHeight()
                    .background(palette.accentInfo, shape = endShape)
            )
        }
    }
}
