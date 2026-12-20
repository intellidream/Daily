package com.intellidream.daily.glance

import android.content.Context
import android.content.Intent
import android.net.Uri
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.unit.DpSize
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.glance.GlanceId
import androidx.glance.GlanceModifier
import androidx.glance.GlanceTheme
import androidx.glance.Image
import androidx.glance.ImageProvider
import androidx.glance.LocalSize
import androidx.glance.action.actionParametersOf
import androidx.glance.action.clickable
import androidx.glance.appwidget.GlanceAppWidget
import androidx.glance.appwidget.GlanceAppWidgetReceiver
import androidx.glance.appwidget.SizeMode
import androidx.glance.appwidget.action.actionRunCallback
import androidx.glance.appwidget.action.actionStartActivity
import androidx.glance.appwidget.appWidgetBackground
import androidx.glance.appwidget.cornerRadius
import androidx.glance.appwidget.provideContent
import androidx.glance.background
import androidx.glance.layout.Alignment
import androidx.glance.layout.Box
import androidx.glance.layout.Column
import androidx.glance.layout.Row
import androidx.glance.layout.Spacer
import androidx.glance.layout.fillMaxHeight
import androidx.glance.layout.fillMaxSize
import androidx.glance.layout.fillMaxWidth
import androidx.glance.layout.height
import androidx.glance.layout.padding
import androidx.glance.layout.size
import androidx.glance.layout.width
import androidx.glance.text.FontWeight
import androidx.glance.text.Text
import androidx.glance.text.TextStyle
import androidx.glance.unit.ColorProvider
import com.intellidream.daily.DailyApp
import com.intellidream.daily.MainActivity
import com.intellidream.daily.R
import java.util.Locale
import kotlin.math.max
import kotlin.math.min

class DailyBubblesGlanceReceiver : GlanceAppWidgetReceiver() {
    override val glanceAppWidget: GlanceAppWidget = DailyBubblesGlanceWidget()
}

class DailyBubblesGlanceWidget : GlanceAppWidget() {

    override val sizeMode: SizeMode = SizeMode.Exact


    override suspend fun provideGlance(context: Context, id: GlanceId) {
        val app = runCatching { DailyApp.instance }.getOrNull()
        val waterLogs = app?.habitsRepository?.getTodayLogsOnce("water")
            ?: app?.habitsRepository?.selectedDateWaterLogs?.value
            ?: emptyList()
        val todayMl = waterLogs.sumOf { it.value }
        val goalMl = app?.habitsRepository?.waterGoal?.value ?: 2000.0
        val progressPercent = if (goalMl > 0) min(todayMl / goalMl, 1.0) else 0.0

        var waterMl = 0.0
        var coffeeMl = 0.0
        var teaMl = 0.0

        for (h in waterLogs) {
            val drink = h.drinkType.lowercase(Locale.ROOT)
            when {
                drink.contains("coffee") || drink.contains("espresso") -> coffeeMl += h.value
                drink.contains("tea") -> teaMl += h.value
                else -> waterMl += h.value
            }
        }

        val breakdown = mutableListOf<Pair<Double, Int>>()
        if (waterMl > 0) breakdown.add(waterMl to android.graphics.Color.parseColor("#00E5FF"))
        if (coffeeMl > 0) breakdown.add(coffeeMl to android.graphics.Color.parseColor("#F59E0B"))
        if (teaMl > 0) breakdown.add(teaMl to android.graphics.Color.parseColor("#84CC16"))

        val launchIntent = Intent(context, MainActivity::class.java).apply {
            action = "com.intellidream.daily.ACTION_OPEN_HABITS_WATER"
            data = Uri.parse("daily://habits/bubbles")
            flags = Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_CLEAR_TOP
            putExtra(MainActivity.EXTRA_TARGET_TAB, MainActivity.TAB_HABITS)
            putExtra(MainActivity.EXTRA_HABIT_SUBTAB, "water")
        }

        provideContent {
            val size = LocalSize.current
            val skin = readGlanceSkin(context)
            val isLcars = skin.isLcars
            val pct = (progressPercent * 100).toInt()
            val badgeColInt = if (pct >= 100) android.graphics.Color.parseColor("#00E676") else android.graphics.Color.parseColor("#00E5FF")
            GlanceTheme {
                LcarsGlanceWidgetRoot(
                    skin = skin,
                    title = "BUBBLES",
                    trailingBadge = if (size.width >= 200.dp && size.height >= 215.dp) "$pct% GOAL" else "$pct%",
                    trailingBadgeColorInt = badgeColInt,
                    size = size,
                    launchIntent = launchIntent
                ) {
                    when {
                        size.width >= 200.dp && size.height >= 215.dp -> LargeBubblesLayout(
                            todayMl = todayMl,
                            goalMl = goalMl,
                            progressPercent = progressPercent,
                            waterMl = waterMl,
                            coffeeMl = coffeeMl,
                            teaMl = teaMl,
                            breakdown = breakdown,
                            isLcars = isLcars
                        )
                        size.width >= 200.dp -> MediumBubblesLayout(
                            todayMl = todayMl,
                            goalMl = goalMl,
                            progressPercent = progressPercent,
                            waterMl = waterMl,
                            coffeeMl = coffeeMl,
                            teaMl = teaMl,
                            breakdown = breakdown,
                            isLcars = isLcars
                        )
                        else -> SmallBubblesLayout(
                            size = size,
                            todayMl = todayMl,
                            goalMl = goalMl,
                            progressPercent = progressPercent,
                            breakdown = breakdown,
                            isLcars = isLcars
                        )
                    }
                }
            }
        }
    }

    // =========================================================================
    // MARK: - 1. SMALL LAYOUT (systemSmall: 2x2)
    // =========================================================================
    @androidx.compose.runtime.Composable
    private fun SmallBubblesLayout(
        size: DpSize,
        todayMl: Double,
        goalMl: Double,
        progressPercent: Double,
        breakdown: List<Pair<Double, Int>>,
        isLcars: Boolean = false
    ) {
        val ringSize = if (isLcars) 76.dp else 72.dp
        val ringBitmap = if (isLcars) {
            WidgetVisualGraphics.createLcarsMultiDrinkRingBitmap(
                sizePx = 180,
                todayMl = todayMl,
                goalMl = goalMl,
                breakdown = breakdown,
                strokeWidthPx = 17f,
                segments = 20
            )
        } else {
            WidgetVisualGraphics.createMultiDrinkArcBitmap(
                sizePx = 180,
                todayMl = todayMl,
                goalMl = goalMl,
                breakdown = breakdown,
                strokeWidthPx = 16f
            )
        }
        val watermarkBitmap = if (!isLcars) WidgetVisualGraphics.createVectorIconBitmap(
            icon = WidgetIconType.DROP,
            sizePx = 120,
            colorInt = android.graphics.Color.parseColor("#00E5FF"),
            opacity = 0.07f
        ) else null

        Box(modifier = GlanceModifier.fillMaxSize()) {
            // Trailing Subtle Watermark Drop (Glass only)
            if (watermarkBitmap != null) {
                Box(
                    modifier = GlanceModifier.fillMaxSize().padding(end = 2.dp),
                    contentAlignment = Alignment.CenterEnd
                ) {
                    Image(
                        provider = ImageProvider(watermarkBitmap),
                        contentDescription = null,
                        modifier = GlanceModifier.size(46.dp)
                    )
                }
            }

            // Foreground Content
            Column(
                modifier = GlanceModifier.fillMaxSize().padding(
                    start = if (isLcars) 4.dp else 12.dp,
                    end = if (isLcars) 4.dp else 12.dp,
                    top = if (isLcars) 2.dp else 10.dp,
                    bottom = if (isLcars) 4.dp else 12.dp
                ),
                horizontalAlignment = if (isLcars) Alignment.CenterHorizontally else Alignment.Start
            ) {
                if (isLcars) {
                    Spacer(modifier = GlanceModifier.defaultWeight())
                    Box(modifier = GlanceModifier.size(ringSize), contentAlignment = Alignment.Center) {
                        Image(provider = ImageProvider(ringBitmap), contentDescription = null, modifier = GlanceModifier.fillMaxSize())
                        Column(horizontalAlignment = Alignment.CenterHorizontally) {
                            Text(
                                text = "${todayMl.toInt()}",
                                style = TextStyle(color = ColorProvider(Color.White), fontSize = 18.sp, fontWeight = FontWeight.Bold)
                            )
                            Text(
                                text = "/ ${goalMl.toInt()} ML",
                                style = TextStyle(color = ColorProvider(Color(0xFFFFCC99)), fontSize = 8.5.sp, fontWeight = FontWeight.Bold)
                            )
                        }
                    }
                } else {
                    // Top Section: Circle Hero on Left, Percentage in Top-Right
                    Row(
                        modifier = GlanceModifier.fillMaxWidth(),
                        verticalAlignment = Alignment.Top
                    ) {
                        Box(
                            modifier = GlanceModifier.size(ringSize),
                            contentAlignment = Alignment.Center
                        ) {
                            Image(
                                provider = ImageProvider(ringBitmap),
                                contentDescription = null,
                                modifier = GlanceModifier.fillMaxSize()
                            )
                            Column(
                                horizontalAlignment = Alignment.CenterHorizontally
                            ) {
                                Text(
                                    text = "${todayMl.toInt()}",
                                    style = TextStyle(
                                        color = ColorProvider(Color.White),
                                        fontSize = 17.sp,
                                        fontWeight = FontWeight.Bold
                                    )
                                )
                                Text(
                                    text = "/ ${goalMl.toInt()} ml",
                                    style = TextStyle(
                                        color = ColorProvider(Color(0x99FFFFFF)),
                                        fontSize = 9.5.sp,
                                        fontWeight = FontWeight.Medium
                                    )
                                )
                            }
                        }

                        Spacer(modifier = GlanceModifier.defaultWeight())

                        // Top-Right: Percentage Pill
                        Box(
                            modifier = GlanceModifier
                                .background(Color(0x2E00E5FF))
                                .cornerRadius(10.dp)
                                .padding(horizontal = 5.5.dp, vertical = 2.5.dp)
                        ) {
                            Text(
                                text = "${(progressPercent * 100).toInt()}%",
                                style = TextStyle(
                                    color = ColorProvider(Color(0xFF00E5FF)),
                                    fontSize = 9.5.sp,
                                    fontWeight = FontWeight.Bold
                                )
                            )
                        }
                    }
                }

                Spacer(modifier = GlanceModifier.defaultWeight())

                // Bottom 3 Quick Action Buttons: 100 (Coffee), 150 (Water), 300 (Water)
                Row(
                    modifier = GlanceModifier.fillMaxWidth(),
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    WaterActionButton(
                        label = "100",
                        amount = 100.0,
                        drinkType = "Coffee",
                        color = Color(0xFFF59E0B),
                        height = if (isLcars) 24.dp else 26.dp,
                        isLcars = isLcars,
                        modifier = GlanceModifier.defaultWeight()
                    )
                    Spacer(modifier = GlanceModifier.width(if (isLcars) 3.dp else 4.dp))
                    WaterActionButton(
                        label = "150",
                        amount = 150.0,
                        drinkType = "Water",
                        color = Color(0xFF00E5FF),
                        height = if (isLcars) 24.dp else 26.dp,
                        isLcars = isLcars,
                        modifier = GlanceModifier.defaultWeight()
                    )
                    Spacer(modifier = GlanceModifier.width(if (isLcars) 3.dp else 4.dp))
                    WaterActionButton(
                        label = "300",
                        amount = 300.0,
                        drinkType = "Water",
                        color = Color(0xFF00E5FF),
                        height = if (isLcars) 24.dp else 26.dp,
                        isLcars = isLcars,
                        modifier = GlanceModifier.defaultWeight()
                    )
                }
            }
        }
    }

    // =========================================================================
    // MARK: - 2. MEDIUM LAYOUT (systemMedium: 4x2)
    // =========================================================================
    @androidx.compose.runtime.Composable
    private fun MediumBubblesLayout(
        todayMl: Double,
        goalMl: Double,
        progressPercent: Double,
        waterMl: Double,
        coffeeMl: Double,
        teaMl: Double,
        breakdown: List<Pair<Double, Int>>,
        isLcars: Boolean = false
    ) {
        val ringBitmap = if (isLcars) {
            WidgetVisualGraphics.createLcarsMultiDrinkRingBitmap(
                sizePx = 220, todayMl = todayMl, goalMl = goalMl, breakdown = breakdown, strokeWidthPx = 19f, segments = 24
            )
        } else {
            WidgetVisualGraphics.createMultiDrinkArcBitmap(
                sizePx = 230, todayMl = todayMl, goalMl = goalMl, breakdown = breakdown, strokeWidthPx = 18f
            )
        }
        val dropIcon = WidgetVisualGraphics.createVectorIconBitmap(
            icon = WidgetIconType.DROP,
            sizePx = 36,
            colorInt = android.graphics.Color.parseColor("#00E5FF")
        )
        val safeGoal = max(1.0, goalMl)
        val barBitmap = if (isLcars) {
            WidgetVisualGraphics.createLcarsProportionalBarBitmap(
                widthPx = 260,
                heightPx = 12,
                segments = listOf(
                    (waterMl / safeGoal).toFloat() to android.graphics.Color.parseColor("#00E5FF"),
                    (coffeeMl / safeGoal).toFloat() to android.graphics.Color.parseColor("#F59E0B"),
                    (teaMl / safeGoal).toFloat() to android.graphics.Color.parseColor("#84CC16")
                ),
                totalBlocks = 16
            )
        } else null

        Row(
            modifier = GlanceModifier.fillMaxSize().padding(if (isLcars) 6.dp else 12.dp),
            verticalAlignment = Alignment.CenterVertically
        ) {
            // Left Hero: 92x92 Circle
            Box(
                modifier = GlanceModifier.size(if (isLcars) 86.dp else 92.dp),
                contentAlignment = Alignment.Center
            ) {
                Image(
                    provider = ImageProvider(ringBitmap),
                    contentDescription = null,
                    modifier = GlanceModifier.fillMaxSize()
                )
                Column(horizontalAlignment = Alignment.CenterHorizontally) {
                    Text(
                        text = "${todayMl.toInt()}",
                        style = TextStyle(color = ColorProvider(Color.White), fontSize = 20.sp, fontWeight = FontWeight.Bold)
                    )
                    Text(
                        text = "of ${goalMl.toInt()} ml",
                        style = TextStyle(color = ColorProvider(if (isLcars) Color(0xFFFFCC99) else Color(0x80FFFFFF)), fontSize = 9.sp, fontWeight = FontWeight.Medium)
                    )
                }
            }

            Spacer(modifier = GlanceModifier.width(if (isLcars) 10.dp else 14.dp))

            Column(modifier = GlanceModifier.defaultWeight().fillMaxHeight()) {
                if (!isLcars) {
                    Row(modifier = GlanceModifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                        Text(
                            text = "${(progressPercent * 100).toInt()}%",
                            style = TextStyle(color = ColorProvider(Color(0xFF00E5FF)), fontSize = 14.sp, fontWeight = FontWeight.Bold)
                        )
                        Spacer(modifier = GlanceModifier.defaultWeight())
                        Image(provider = ImageProvider(dropIcon), contentDescription = null, modifier = GlanceModifier.size(13.dp))
                    }
                    Spacer(modifier = GlanceModifier.height(3.dp))
                } else {
                    val remaining = max(0.0, goalMl - todayMl).toInt()
                    Text(
                        text = if (remaining > 0) "$remaining ML LEFT" else "GOAL MET",
                        style = TextStyle(color = ColorProvider(if (remaining > 0) Color(0xFFFFCC99) else Color(0xFF00E676)), fontSize = 10.sp, fontWeight = FontWeight.Bold)
                    )
                    if (barBitmap != null) {
                        Spacer(modifier = GlanceModifier.height(4.dp))
                        Image(provider = ImageProvider(barBitmap), contentDescription = null, modifier = GlanceModifier.fillMaxWidth().height(7.dp))
                    }
                    Spacer(modifier = GlanceModifier.height(4.dp))
                }

                // Breakdown Labels
                Row(modifier = GlanceModifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                    Text(
                        text = if (isLcars) "WTR ${waterMl.toInt()}" else "${waterMl.toInt()} ml",
                        style = TextStyle(color = ColorProvider(Color(0xFF00E5FF)), fontSize = 9.5.sp, fontWeight = FontWeight.Bold)
                    )
                    if (coffeeMl > 0) {
                        Spacer(modifier = GlanceModifier.width(8.dp))
                        Text(
                            text = if (isLcars) "COF ${coffeeMl.toInt()}" else "${coffeeMl.toInt()} ml",
                            style = TextStyle(color = ColorProvider(Color(0xFFF59E0B)), fontSize = 9.5.sp, fontWeight = FontWeight.Bold)
                        )
                    }
                    if (teaMl > 0) {
                        Spacer(modifier = GlanceModifier.width(8.dp))
                        Text(
                            text = if (isLcars) "TEA ${teaMl.toInt()}" else "${teaMl.toInt()} ml",
                            style = TextStyle(color = ColorProvider(Color(0xFF84CC16)), fontSize = 9.5.sp, fontWeight = FontWeight.Bold)
                        )
                    }
                }

                Spacer(modifier = GlanceModifier.defaultWeight())

                Column(modifier = GlanceModifier.fillMaxWidth()) {
                    Row(modifier = GlanceModifier.fillMaxWidth()) {
                        WaterActionButton(if (isLcars) "+300 WTR" else "300", 300.0, "Water", Color(0xFF00E5FF), if (isLcars) 22.dp else 24.dp, isLcars, GlanceModifier.defaultWeight())
                        Spacer(modifier = GlanceModifier.width(if (isLcars) 3.dp else 6.dp))
                        WaterActionButton(if (isLcars) "+150 WTR" else "150", 150.0, "Water", Color(0xFF00E5FF), if (isLcars) 22.dp else 24.dp, isLcars, GlanceModifier.defaultWeight())
                    }
                    Spacer(modifier = GlanceModifier.height(if (isLcars) 3.dp else 4.dp))
                    Row(modifier = GlanceModifier.fillMaxWidth()) {
                        WaterActionButton(if (isLcars) "+100 COF" else "100", 100.0, "Coffee", Color(0xFFF59E0B), if (isLcars) 22.dp else 24.dp, isLcars, GlanceModifier.defaultWeight())
                        Spacer(modifier = GlanceModifier.width(if (isLcars) 3.dp else 6.dp))
                        WaterActionButton(if (isLcars) "+200 TEA" else "200", 200.0, "Tea", Color(0xFF84CC16), if (isLcars) 22.dp else 24.dp, isLcars, GlanceModifier.defaultWeight())
                    }
                }
            }
        }
    }

    // =========================================================================
    // MARK: - 3. LARGE LAYOUT (systemLarge: 4x4)
    // =========================================================================
    @androidx.compose.runtime.Composable
    private fun LargeBubblesLayout(
        todayMl: Double,
        goalMl: Double,
        progressPercent: Double,
        waterMl: Double,
        coffeeMl: Double,
        teaMl: Double,
        breakdown: List<Pair<Double, Int>>,
        isLcars: Boolean = false
    ) {
        val ringBitmap = if (isLcars) {
            WidgetVisualGraphics.createLcarsMultiDrinkRingBitmap(
                sizePx = 260, todayMl = todayMl, goalMl = goalMl, breakdown = breakdown, strokeWidthPx = 22f, segments = 26
            )
        } else {
            WidgetVisualGraphics.createMultiDrinkArcBitmap(
                sizePx = 280, todayMl = todayMl, goalMl = goalMl, breakdown = breakdown, strokeWidthPx = 22f
            )
        }
        val dropIcon = WidgetVisualGraphics.createVectorIconBitmap(
            icon = WidgetIconType.DROP,
            sizePx = 50,
            colorInt = android.graphics.Color.parseColor("#00E5FF")
        )
        val safeGoal = max(1.0, goalMl)
        val barBitmap = if (isLcars) {
            WidgetVisualGraphics.createLcarsProportionalBarBitmap(
                widthPx = 300,
                heightPx = 14,
                segments = listOf(
                    (waterMl / safeGoal).toFloat() to android.graphics.Color.parseColor("#00E5FF"),
                    (coffeeMl / safeGoal).toFloat() to android.graphics.Color.parseColor("#F59E0B"),
                    (teaMl / safeGoal).toFloat() to android.graphics.Color.parseColor("#84CC16")
                ),
                totalBlocks = 18
            )
        } else null

        Column(
            modifier = GlanceModifier.fillMaxSize().padding(if (isLcars) 8.dp else 14.dp)
        ) {
            if (!isLcars) {
                Row(
                    modifier = GlanceModifier.fillMaxWidth(),
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Image(provider = ImageProvider(dropIcon), contentDescription = null, modifier = GlanceModifier.size(20.dp))
                    Spacer(modifier = GlanceModifier.defaultWeight())
                    Box(
                        modifier = GlanceModifier.background(Color(0x2400E676)).cornerRadius(12.dp).padding(horizontal = 8.dp, vertical = 4.dp)
                    ) {
                        Text(
                            text = "${(progressPercent * 100).toInt()}% Goal",
                            style = TextStyle(color = ColorProvider(Color(0xFF00E676)), fontSize = 12.sp, fontWeight = FontWeight.Bold)
                        )
                    }
                }
                Spacer(modifier = GlanceModifier.height(10.dp))
            }

            Row(modifier = GlanceModifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                Box(modifier = GlanceModifier.size(if (isLcars) 108.dp else 118.dp), contentAlignment = Alignment.Center) {
                    Image(provider = ImageProvider(ringBitmap), contentDescription = null, modifier = GlanceModifier.fillMaxSize())
                    Column(horizontalAlignment = Alignment.CenterHorizontally) {
                        Text(
                            text = "${todayMl.toInt()}",
                            style = TextStyle(color = ColorProvider(Color.White), fontSize = 23.sp, fontWeight = FontWeight.Bold)
                        )
                        Text(
                            text = "of ${goalMl.toInt()} ml",
                            style = TextStyle(color = ColorProvider(if (isLcars) Color(0xFFFFCC99) else Color(0x8CFFFFFF)), fontSize = 9.5.sp, fontWeight = FontWeight.Medium)
                        )
                    }
                }

                Spacer(modifier = GlanceModifier.width(if (isLcars) 12.dp else 16.dp))

                Column(
                    modifier = GlanceModifier.defaultWeight()
                        .then(if (isLcars) GlanceModifier.background(Color(0xFF0B0E16)).cornerRadius(4.dp).padding(8.dp) else GlanceModifier)
                ) {
                    Text(
                        text = "WATER",
                        style = TextStyle(color = ColorProvider(if (isLcars) Color(0xFF00E5FF) else Color(0x73FFFFFF)), fontSize = 8.5.sp, fontWeight = FontWeight.Bold)
                    )
                    Text(
                        text = "${waterMl.toInt()} ml",
                        style = TextStyle(color = ColorProvider(Color(0xFF00E5FF)), fontSize = 14.sp, fontWeight = FontWeight.Bold)
                    )
                    if (coffeeMl > 0) {
                        Spacer(modifier = GlanceModifier.height(4.dp))
                        Text(
                            text = "COFFEE",
                            style = TextStyle(color = ColorProvider(if (isLcars) Color(0xFFF59E0B) else Color(0x73FFFFFF)), fontSize = 8.5.sp, fontWeight = FontWeight.Bold)
                        )
                        Text(
                            text = "${coffeeMl.toInt()} ml",
                            style = TextStyle(color = ColorProvider(Color(0xFFF59E0B)), fontSize = 14.sp, fontWeight = FontWeight.Bold)
                        )
                    }
                    if (barBitmap != null) {
                        Spacer(modifier = GlanceModifier.height(6.dp))
                        Image(provider = ImageProvider(barBitmap), contentDescription = null, modifier = GlanceModifier.fillMaxWidth().height(9.dp))
                    }
                    Spacer(modifier = GlanceModifier.height(4.dp))
                    val remaining = max(0.0, goalMl - todayMl)
                    val remainingText = if (remaining > 0) "${remaining.toInt()} ml remaining" else "Goal completed"
                    val remainingColor = if (remaining > 0) Color(0xA6FFFFFF) else Color(0xFF00E676)
                    Text(
                        text = remainingText,
                        style = TextStyle(color = ColorProvider(remainingColor), fontSize = 10.5.sp, fontWeight = FontWeight.Medium)
                    )
                }
            }

            Spacer(modifier = GlanceModifier.defaultWeight())

            if (!isLcars) {
                Box(modifier = GlanceModifier.fillMaxWidth().height(1.dp).background(Color(0x1FFFFFFF))) {}
                Spacer(modifier = GlanceModifier.height(10.dp))
            }

            Row(modifier = GlanceModifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                WaterActionButton(if (isLcars) "+300" else "300", 300.0, "Water", Color(0xFF00E5FF), 34.dp, isLcars, GlanceModifier.defaultWeight())
                Spacer(modifier = GlanceModifier.width(if (isLcars) 3.dp else 8.dp))
                WaterActionButton(if (isLcars) "+150" else "150", 150.0, "Water", Color(0xFF00E5FF), 34.dp, isLcars, GlanceModifier.defaultWeight())
                Spacer(modifier = GlanceModifier.width(if (isLcars) 3.dp else 8.dp))
                WaterActionButton(if (isLcars) "+100" else "100", 100.0, "Coffee", Color(0xFFF59E0B), 34.dp, isLcars, GlanceModifier.defaultWeight())
                Spacer(modifier = GlanceModifier.width(if (isLcars) 3.dp else 8.dp))
                WaterActionButton(if (isLcars) "+200" else "200", 200.0, "Tea", Color(0xFF84CC16), 34.dp, isLcars, GlanceModifier.defaultWeight())
            }
        }
    }

    // =========================================================================
    // MARK: - Action Button Component
    // =========================================================================
    @androidx.compose.runtime.Composable
    private fun WaterActionButton(
        label: String,
        amount: Double,
        drinkType: String,
        color: Color,
        height: androidx.compose.ui.unit.Dp,
        isLcars: Boolean = false,
        modifier: GlanceModifier = GlanceModifier
    ) {
        val bgTint = if (isLcars) color else color.copy(alpha = 0.14f)
        val fgColor = if (isLcars) Color.Black else color
        Box(
            modifier = modifier
                .height(height)
                .background(bgTint)
                .cornerRadius(if (isLcars) 4.dp else height / 2)
                .clickable(
                    actionRunCallback<LogWaterActionCallback>(
                        actionParametersOf(
                            LogWaterActionCallback.AmountKey to amount,
                            LogWaterActionCallback.DrinkKey to drinkType
                        )
                    )
                ),
            contentAlignment = Alignment.Center
        ) {
            Text(
                text = label,
                style = TextStyle(
                    color = ColorProvider(fgColor),
                    fontSize = if (height >= 30.dp) 12.sp else (if (isLcars) 9.5.sp else 11.sp),
                    fontWeight = FontWeight.Bold
                ),
                maxLines = 1
            )
        }
    }
}
