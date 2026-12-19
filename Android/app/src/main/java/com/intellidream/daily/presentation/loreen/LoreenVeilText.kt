package com.intellidream.daily.presentation.loreen

import androidx.compose.animation.core.Animatable
import androidx.compose.animation.core.CubicBezierEasing
import androidx.compose.animation.core.tween
import androidx.compose.foundation.layout.Box
import androidx.compose.material3.LocalTextStyle
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clipToBounds
import androidx.compose.ui.draw.drawWithContent
import androidx.compose.ui.graphics.BlendMode
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.CompositingStrategy
import androidx.compose.ui.graphics.TileMode
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.text.font.Font
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextDecoration
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.TextUnit
import com.intellidream.daily.R
import kotlin.math.PI
import kotlin.math.sin

/** Static singleton font family — zero allocations inside LazyColumn/scrollables. */
val LoreenFontFamily = FontFamily(Font(R.font.loreen_regular))

private val SparkleCyan = Color(0xFF38E8FF)
private val SparkleWhite = Color.White
private val SparkleViolet = Color(0xFFB885FF)
private val SweepEasing = CubicBezierEasing(0.22f, 0.85f, 0.32f, 1.0f)

/**
 * Renders text in either Loreen Script or the system font with a locked-120Hz
 * Draw-Phase Optical Prism Sweep on transitions.
 * `morphProgress.value` is read strictly inside `drawWithContent` so animations incur
 * zero Compose recompositions and zero relayout passes, and at rest only a single bare `Text`
 * is emitted with zero extra layers.
 */
@Composable
fun LoreenVeilText(
    text: String,
    isVeiled: Boolean,
    color: Color,
    fontSize: TextUnit,
    modifier: Modifier = Modifier,
    fontWeight: FontWeight? = null,
    maxLines: Int = Int.MAX_VALUE,
    overflow: TextOverflow = TextOverflow.Clip,
    textDecoration: TextDecoration? = null,
    lineHeight: TextUnit = TextUnit.Unspecified
) {
    var previousVeiled by remember { mutableStateOf(isVeiled) }
    var outgoingVeiled by remember { mutableStateOf<Boolean?>(null) }
    val morphProgress = remember { Animatable(1f) }
    val activeLoreenFont by LoreenCustomScriptStore.activeFontFamily.collectAsState()

    LaunchedEffect(isVeiled) {
        if (isVeiled != previousVeiled) {
            outgoingVeiled = previousVeiled
            previousVeiled = isVeiled
            morphProgress.snapTo(0f)
            morphProgress.animateTo(
                targetValue = 1f,
                animationSpec = tween(durationMillis = 340, easing = SweepEasing)
            )
            outgoingVeiled = null
        }
    }

    val outVeiled = outgoingVeiled
    if (outVeiled == null) {
        Text(
            text = text,
            color = color,
            fontSize = fontSize,
            fontWeight = if (isVeiled) FontWeight.Normal else fontWeight,
            fontFamily = if (isVeiled) activeLoreenFont else LocalTextStyle.current.fontFamily,
            maxLines = maxLines,
            overflow = overflow,
            textDecoration = textDecoration,
            lineHeight = lineHeight,
            modifier = modifier
        )
        return
    }

    val tint = if (isVeiled) SparkleViolet else SparkleCyan
    Box(modifier = modifier) {
        Text(
            text = text,
            color = color,
            fontSize = fontSize,
            fontWeight = if (isVeiled) FontWeight.Normal else fontWeight,
            fontFamily = if (isVeiled) activeLoreenFont else LocalTextStyle.current.fontFamily,
            maxLines = maxLines,
            overflow = overflow,
            textDecoration = textDecoration,
            lineHeight = lineHeight,
            modifier = Modifier
                .graphicsLayer { compositingStrategy = CompositingStrategy.Offscreen }
                .drawWithContent {
                    val p = morphProgress.value
                    val w = size.width
                    drawContent()
                    if (w <= 1f) return@drawWithContent

                    val feather = 0.24f
                    val lead = p * (1f + feather)
                    val trail = lead - feather
                    val startX = trail * w
                    val endX = lead * w

                    drawRect(
                        brush = Brush.horizontalGradient(
                            colors = listOf(Color.White, Color.Transparent),
                            startX = startX,
                            endX = endX,
                            tileMode = TileMode.Clamp
                        ),
                        blendMode = BlendMode.DstIn
                    )

                    val env = sin(p * PI).toFloat().coerceIn(0f, 1f)
                    if (env > 0.01f) {
                        drawRect(
                            brush = Brush.horizontalGradient(
                                colors = listOf(
                                    Color.Transparent,
                                    tint.copy(alpha = 0.45f * env),
                                    SparkleWhite.copy(alpha = 0.72f * env),
                                    tint.copy(alpha = 0.30f * env),
                                    Color.Transparent
                                ),
                                startX = (trail - 0.08f) * w,
                                endX = (lead + 0.08f) * w,
                                tileMode = TileMode.Clamp
                            ),
                            blendMode = BlendMode.SrcAtop
                        )
                    }
                }
        )

        Text(
            text = text,
            color = color,
            fontSize = fontSize,
            fontWeight = if (outVeiled) FontWeight.Normal else fontWeight,
            fontFamily = if (outVeiled) activeLoreenFont else FontFamily.Default,
            maxLines = maxLines,
            overflow = overflow,
            textDecoration = textDecoration,
            lineHeight = lineHeight,
            modifier = Modifier
                .matchParentSize()
                .clipToBounds()
                .graphicsLayer { compositingStrategy = CompositingStrategy.Offscreen }
                .drawWithContent {
                    val p = morphProgress.value
                    val w = size.width
                    drawContent()
                    if (w <= 1f) return@drawWithContent

                    val feather = 0.24f
                    val lead = p * (1f + feather)
                    val trail = lead - feather

                    drawRect(
                        brush = Brush.horizontalGradient(
                            colors = listOf(Color.Transparent, Color.White),
                            startX = trail * w,
                            endX = lead * w,
                            tileMode = TileMode.Clamp
                        ),
                        blendMode = BlendMode.DstIn
                    )
                }
        )
    }
}
