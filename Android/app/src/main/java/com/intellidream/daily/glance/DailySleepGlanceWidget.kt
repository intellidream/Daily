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
import androidx.glance.action.clickable
import androidx.glance.appwidget.GlanceAppWidget
import androidx.glance.appwidget.GlanceAppWidgetReceiver
import androidx.glance.appwidget.SizeMode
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
import com.intellidream.daily.model.HealthMetricType
import com.intellidream.daily.model.SleepSession
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale
import kotlin.math.min
import kotlin.math.roundToInt

class DailySleepGlanceReceiver : GlanceAppWidgetReceiver() {
    override val glanceAppWidget: GlanceAppWidget = DailySleepGlanceWidget()
}

class DailySleepGlanceWidget : GlanceAppWidget() {

    override val sizeMode: SizeMode = SizeMode.Exact

    override suspend fun provideGlance(context: Context, id: GlanceId) {
        val app = runCatching { DailyApp.instance }.getOrNull()
        val session = app?.healthRepository?.primarySleepSession?.value
        val hasData = session != null && session.asleepSeconds > 0

        val sleepScore = if (hasData) (session?.sleepScore ?: 0) else 0
        val totalMinutes = if (hasData) (session!!.asleepSeconds / 60.0).roundToInt() else 0
        val asleepHours = totalMinutes / 60
        val asleepMins = totalMinutes % 60
        val totalAsleepFormatted = if (hasData) "${asleepHours}h ${asleepMins}m" else "--"
        val inBedTotalMins = if (hasData) (session!!.durationSeconds / 60.0).roundToInt() else 0
        val timeInBedFormatted = if (hasData) "${inBedTotalMins / 60}h ${inBedTotalMins % 60}m" else "--"
        val efficiencyPercent = if (hasData) session!!.efficiencyPercent else 0
        val restorativePercent = if (hasData) session!!.restorativePercent else 0
        val sleepQualityRating = when {
            !hasData -> "No Data"
            sleepScore >= 85 -> "Optimal"
            sleepScore >= 75 -> "Great"
            sleepScore >= 60 -> "Fair"
            else -> "Deficit"
        }

        val timeFormatter = SimpleDateFormat("HH:mm", Locale.getDefault())
        val bedtimeFormatted = if (hasData && session!!.startTime > 0) timeFormatter.format(Date(session.startTime)) else "--:--"
        val wakeTimeFormatted = if (hasData && session!!.endTime > 0) timeFormatter.format(Date(session.endTime)) else "--:--"

        val deepSec = if (hasData) (session?.deepSeconds?.takeIf { it > 0 } ?: 0.0) else 0.0
        val remSec = if (hasData) (session?.remSeconds?.takeIf { it > 0 } ?: 0.0) else 0.0
        val lightSec = if (hasData) (session?.lightSeconds?.takeIf { it > 0 } ?: 0.0) else 0.0
        val awakeSec = if (hasData) (session?.awakeSeconds?.takeIf { it > 0 } ?: 0.0) else 0.0

        val deepFormatted = if (hasData && deepSec > 0) SleepSession.formatTimeSpan(deepSec) else "--"
        val remFormatted = if (hasData && remSec > 0) SleepSession.formatTimeSpan(remSec) else "--"
        val lightFormatted = if (hasData && lightSec > 0) SleepSession.formatTimeSpan(lightSec) else "--"
        val awakeFormatted = if (hasData && awakeSec > 0) SleepSession.formatTimeSpan(awakeSec) else "--"

        val restingHr = app?.healthRepository?.restingBpm?.value?.takeIf { it > 0.0 } ?: 0.0
        val hrvMs = app?.healthRepository?.currentVitals?.value?.get(HealthMetricType.HRV_SDNN)?.value?.takeIf { it > 0.0 } ?: 0.0
        val sourceDevice = if (hasData) (session?.sourceDevice?.takeIf { it.isNotBlank() } ?: "Wearable") else "Daily"

        val launchIntent = Intent(context, MainActivity::class.java).apply {
            action = "com.intellidream.daily.ACTION_OPEN_HEALTH_SLEEP"
            data = Uri.parse("daily://health/sleep")
            flags = Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_CLEAR_TOP
            putExtra(MainActivity.EXTRA_TARGET_TAB, MainActivity.TAB_HEALTH)
            putExtra(MainActivity.EXTRA_HEALTH_SUBTAB, "sleep")
        }

        provideContent {
            val size = LocalSize.current
            val skin = readGlanceSkin(context)
            val isLcars = skin.isLcars
            val isLarge = size.width >= 200.dp && size.height >= 215.dp
            GlanceTheme {
                LcarsGlanceWidgetRoot(
                    skin = skin,
                    title = "SLEEP",
                    trailingBadge = if (!hasData) "NO DATA" else (if (isLarge) sleepQualityRating else totalAsleepFormatted),
                    trailingBadgeColorInt = android.graphics.Color.parseColor(if (hasData) "#00E5FF" else "#6B7280"),
                    size = size,
                    launchIntent = launchIntent
                ) {
                    when {
                        isLarge -> LargeSleepLayout(
                            sleepScore = sleepScore,
                            totalAsleepFormatted = totalAsleepFormatted,
                            timeInBedFormatted = timeInBedFormatted,
                            efficiencyPercent = efficiencyPercent,
                            restorativePercent = restorativePercent,
                            sleepQualityRating = sleepQualityRating,
                            bedtimeFormatted = bedtimeFormatted,
                            wakeTimeFormatted = wakeTimeFormatted,
                            deepSec = deepSec,
                            remSec = remSec,
                            lightSec = lightSec,
                            awakeSec = awakeSec,
                            deepFormatted = deepFormatted,
                            remFormatted = remFormatted,
                            lightFormatted = lightFormatted,
                            awakeFormatted = awakeFormatted,
                            restingHr = restingHr,
                            hrvMs = hrvMs,
                            sourceDevice = sourceDevice,
                            isLcars = isLcars
                        )
                        size.width >= 200.dp -> MediumSleepLayout(
                            sleepScore = sleepScore,
                            totalAsleepFormatted = totalAsleepFormatted,
                            timeInBedFormatted = timeInBedFormatted,
                            efficiencyPercent = efficiencyPercent,
                            restorativePercent = restorativePercent,
                            bedtimeFormatted = bedtimeFormatted,
                            wakeTimeFormatted = wakeTimeFormatted,
                            deepSec = deepSec,
                            remSec = remSec,
                            lightSec = lightSec,
                            awakeSec = awakeSec,
                            deepFormatted = deepFormatted,
                            remFormatted = remFormatted,
                            lightFormatted = lightFormatted,
                            awakeFormatted = awakeFormatted,
                            sourceDevice = sourceDevice,
                            isLcars = isLcars
                        )
                        else -> SmallSleepLayout(
                            size = size,
                            sleepScore = sleepScore,
                            totalAsleepFormatted = totalAsleepFormatted,
                            bedtimeFormatted = bedtimeFormatted,
                            wakeTimeFormatted = wakeTimeFormatted,
                            efficiencyPercent = efficiencyPercent,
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
    private fun SmallSleepLayout(
        size: DpSize,
        sleepScore: Int,
        totalAsleepFormatted: String,
        bedtimeFormatted: String,
        wakeTimeFormatted: String,
        efficiencyPercent: Int,
        isLcars: Boolean = false
    ) {
        val ringSize = if (isLcars) 76.dp else 72.dp
        val ringBitmap = if (isLcars) {
            WidgetVisualGraphics.createLcarsSegmentedRingBitmap(
                sizePx = 180,
                progress = (sleepScore / 100f).coerceIn(0f, 1f),
                activeColorInt = android.graphics.Color.parseColor("#00E5FF"),
                secondaryColorInt = android.graphics.Color.parseColor("#8B5CF6"),
                strokeWidthPx = 17f,
                segments = 20
            )
        } else {
            WidgetVisualGraphics.createSleepScoreRingBitmap(sizePx = 180, score = sleepScore, strokeWidthPx = 16f)
        }
        val watermarkBitmap = if (!isLcars) WidgetVisualGraphics.createVectorIconBitmap(
            icon = WidgetIconType.MOON_STARS, sizePx = 120, colorInt = android.graphics.Color.parseColor("#8B5CF6"), opacity = 0.07f
        ) else null
        val moonIcon = WidgetVisualGraphics.createVectorIconBitmap(
            icon = WidgetIconType.MOON,
            sizePx = 20,
            colorInt = android.graphics.Color.parseColor("#8B5CF6")
        )
        val sparklesIcon = WidgetVisualGraphics.createVectorIconBitmap(
            icon = WidgetIconType.SPARKLES,
            sizePx = 20,
            colorInt = android.graphics.Color.parseColor("#00E5FF")
        )

        Box(modifier = GlanceModifier.fillMaxSize()) {
            if (watermarkBitmap != null) {
                Box(modifier = GlanceModifier.fillMaxSize().padding(end = 2.dp), contentAlignment = Alignment.CenterEnd) {
                    Image(provider = ImageProvider(watermarkBitmap), contentDescription = null, modifier = GlanceModifier.size(46.dp))
                }
            }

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
                            Text(text = "$sleepScore", style = TextStyle(color = ColorProvider(Color.White), fontSize = 20.sp, fontWeight = FontWeight.Bold))
                            Text(text = "/ 100", style = TextStyle(color = ColorProvider(Color(0xFFFFCC99)), fontSize = 8.5.sp, fontWeight = FontWeight.Bold))
                        }
                    }
                    Spacer(modifier = GlanceModifier.defaultWeight())
                    Row(modifier = GlanceModifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                        Box(modifier = GlanceModifier.defaultWeight().height(22.dp).background(Color(0xFF8B5CF6)).cornerRadius(4.dp), contentAlignment = Alignment.Center) {
                            Text(text = "$bedtimeFormatted-$wakeTimeFormatted", style = TextStyle(color = ColorProvider(Color.Black), fontSize = 8.sp, fontWeight = FontWeight.Bold), maxLines = 1)
                        }
                        Spacer(modifier = GlanceModifier.width(3.dp))
                        Box(modifier = GlanceModifier.defaultWeight().height(22.dp).background(Color(0xFF00E5FF)).cornerRadius(4.dp), contentAlignment = Alignment.Center) {
                            Text(text = "$efficiencyPercent% EFF", style = TextStyle(color = ColorProvider(Color.Black), fontSize = 8.5.sp, fontWeight = FontWeight.Bold), maxLines = 1)
                        }
                    }
                } else {
                    Row(modifier = GlanceModifier.fillMaxWidth(), verticalAlignment = Alignment.Top) {
                        Box(modifier = GlanceModifier.size(ringSize), contentAlignment = Alignment.Center) {
                            Image(provider = ImageProvider(ringBitmap), contentDescription = null, modifier = GlanceModifier.fillMaxSize())
                            Column(horizontalAlignment = Alignment.CenterHorizontally) {
                                Text(text = "$sleepScore", style = TextStyle(color = ColorProvider(Color.White), fontSize = 18.sp, fontWeight = FontWeight.Bold))
                                Text(text = "/ 100", style = TextStyle(color = ColorProvider(Color(0x99FFFFFF)), fontSize = 9.5.sp, fontWeight = FontWeight.Medium))
                            }
                        }
                        Spacer(modifier = GlanceModifier.defaultWeight())
                        Box(modifier = GlanceModifier.background(Color(0x2E8B5CF6)).cornerRadius(10.dp).padding(horizontal = 5.5.dp, vertical = 2.5.dp)) {
                            Text(text = totalAsleepFormatted, style = TextStyle(color = ColorProvider(Color(0xFFA855F7)), fontSize = 9.5.sp, fontWeight = FontWeight.Bold))
                        }
                    }
                    Spacer(modifier = GlanceModifier.defaultWeight())
                    Row(modifier = GlanceModifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                        Box(modifier = GlanceModifier.defaultWeight().height(24.dp).background(Color(0x248B5CF6)).cornerRadius(12.dp).padding(horizontal = 4.dp), contentAlignment = Alignment.Center) {
                            Row(verticalAlignment = Alignment.CenterVertically) {
                                Image(provider = ImageProvider(moonIcon), contentDescription = null, modifier = GlanceModifier.size(8.dp))
                                Spacer(modifier = GlanceModifier.width(2.dp))
                                Text(text = "$bedtimeFormatted-$wakeTimeFormatted", style = TextStyle(color = ColorProvider(Color(0xFFA855F7)), fontSize = 8.5.sp, fontWeight = FontWeight.Bold))
                            }
                        }
                        Spacer(modifier = GlanceModifier.width(4.dp))
                        Box(modifier = GlanceModifier.defaultWeight().height(24.dp).background(Color(0x2400E5FF)).cornerRadius(12.dp).padding(horizontal = 4.dp), contentAlignment = Alignment.Center) {
                            Row(verticalAlignment = Alignment.CenterVertically) {
                                Image(provider = ImageProvider(sparklesIcon), contentDescription = null, modifier = GlanceModifier.size(8.dp))
                                Spacer(modifier = GlanceModifier.width(2.dp))
                                Text(text = "$efficiencyPercent% Eff", style = TextStyle(color = ColorProvider(Color(0xFF00E5FF)), fontSize = 9.sp, fontWeight = FontWeight.Bold))
                            }
                        }
                    }
                }
            }
        }
    }

    // =========================================================================
    // MARK: - 2. MEDIUM LAYOUT (systemMedium: 4x2)
    // =========================================================================
    @androidx.compose.runtime.Composable
    private fun MediumSleepLayout(
        sleepScore: Int,
        totalAsleepFormatted: String,
        timeInBedFormatted: String,
        efficiencyPercent: Int,
        restorativePercent: Int,
        bedtimeFormatted: String,
        wakeTimeFormatted: String,
        deepSec: Double,
        remSec: Double,
        lightSec: Double,
        awakeSec: Double,
        deepFormatted: String,
        remFormatted: String,
        lightFormatted: String,
        awakeFormatted: String,
        sourceDevice: String,
        isLcars: Boolean = false
    ) {
        val total = maxOf(1.0, remSec + deepSec + lightSec + awakeSec)
        val ringBitmap = if (isLcars) {
            WidgetVisualGraphics.createLcarsSegmentedRingBitmap(
                sizePx = 210, progress = (sleepScore / 100f).coerceIn(0f, 1f),
                activeColorInt = android.graphics.Color.parseColor("#00E5FF"),
                secondaryColorInt = android.graphics.Color.parseColor("#8B5CF6"),
                strokeWidthPx = 19f, segments = 24
            )
        } else {
            WidgetVisualGraphics.createSleepScoreRingBitmap(sizePx = 225, score = sleepScore, strokeWidthPx = 18f)
        }
        val hypnogramBitmap = if (isLcars) {
            WidgetVisualGraphics.createLcarsProportionalBarBitmap(
                widthPx = 320, heightPx = 14,
                segments = listOf(
                    (remSec / total).toFloat() to android.graphics.Color.parseColor("#8B5CF6"),
                    (deepSec / total).toFloat() to android.graphics.Color.parseColor("#6366F1"),
                    (lightSec / total).toFloat() to android.graphics.Color.parseColor("#00E5FF"),
                    (awakeSec / total).toFloat() to android.graphics.Color.parseColor("#EF4444")
                ),
                totalBlocks = 18
            )
        } else {
            WidgetVisualGraphics.createSleepHypnogramBarBitmap(widthPx = 400, heightPx = 16, deepSec = deepSec, remSec = remSec, lightSec = lightSec, awakeSec = awakeSec)
        }
        val moonStarsIcon = WidgetVisualGraphics.createVectorIconBitmap(
            icon = WidgetIconType.MOON_STARS,
            sizePx = 28,
            colorInt = android.graphics.Color.parseColor("#A855F7")
        )
        val watchIcon = WidgetVisualGraphics.createVectorIconBitmap(
            icon = WidgetIconType.APPLE_WATCH,
            sizePx = 24,
            colorInt = android.graphics.Color.argb(130, 255, 255, 255)
        )

        Row(
            modifier = GlanceModifier.fillMaxSize().padding(12.dp),
            verticalAlignment = Alignment.CenterVertically
        ) {
            // Left Hero: 88x88 Radial Sleep Score Ring
            Box(
                modifier = GlanceModifier.size(88.dp),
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
                        text = totalAsleepFormatted,
                        style = TextStyle(
                            color = ColorProvider(Color.White),
                            fontSize = 16.sp,
                            fontWeight = FontWeight.Bold
                        )
                    )
                    Spacer(modifier = GlanceModifier.height(1.dp))
                    Box(
                        modifier = GlanceModifier
                            .background(Color(0x2E00E5FF))
                            .cornerRadius(8.dp)
                            .padding(horizontal = 5.dp, vertical = 1.5.dp)
                    ) {
                        Text(
                            text = "$sleepScore pts",
                            style = TextStyle(
                                color = ColorProvider(Color(0xFF00E5FF)),
                                fontSize = 10.sp,
                                fontWeight = FontWeight.Bold
                            )
                        )
                    }
                }
            }

            Spacer(modifier = GlanceModifier.width(14.dp))

            // Right Column: Telemetry & Hypnogram Architecture
            Column(
                modifier = GlanceModifier.defaultWeight().fillMaxHeight()
            ) {
                // Header Row: Schedule & Restorative Badge
                Row(
                    modifier = GlanceModifier.fillMaxWidth(),
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Row(verticalAlignment = Alignment.CenterVertically) {
                        Image(
                            provider = ImageProvider(moonStarsIcon),
                            contentDescription = null,
                            modifier = GlanceModifier.size(9.dp)
                        )
                        Spacer(modifier = GlanceModifier.width(4.dp))
                        Text(
                            text = "$bedtimeFormatted ➔ $wakeTimeFormatted",
                            style = TextStyle(
                                color = ColorProvider(Color(0xE6FFFFFF)),
                                fontSize = 10.sp,
                                fontWeight = FontWeight.Bold
                            )
                        )
                    }

                    Spacer(modifier = GlanceModifier.defaultWeight())

                    Box(
                        modifier = GlanceModifier
                            .background(Color(0x26A855F7))
                            .cornerRadius(10.dp)
                            .padding(horizontal = 5.dp, vertical = 2.dp)
                    ) {
                        Text(
                            text = "$efficiencyPercent% Eff · $restorativePercent% Rest",
                            style = TextStyle(
                                color = ColorProvider(Color(0xFFA855F7)),
                                fontSize = 8.5.sp,
                                fontWeight = FontWeight.Bold
                            )
                        )
                    }
                }

                Spacer(modifier = GlanceModifier.height(4.dp))

                // Multi-Stage Proportional Bar
                Image(
                    provider = ImageProvider(hypnogramBitmap),
                    contentDescription = null,
                    modifier = GlanceModifier.fillMaxWidth().height(7.dp)
                )

                Spacer(modifier = GlanceModifier.height(4.dp))

                // 4 Mini Stage Metric Capsules
                Row(
                    modifier = GlanceModifier.fillMaxWidth(),
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    MiniStagePill("REM", remFormatted, Color(0xFF8B5CF6), GlanceModifier.defaultWeight())
                    Spacer(modifier = GlanceModifier.width(3.dp))
                    MiniStagePill("Deep", deepFormatted, Color(0xFF6366F1), GlanceModifier.defaultWeight())
                    Spacer(modifier = GlanceModifier.width(3.dp))
                    MiniStagePill("Light", lightFormatted, Color(0xFF00E5FF), GlanceModifier.defaultWeight())
                    Spacer(modifier = GlanceModifier.width(3.dp))
                    MiniStagePill("Awake", awakeFormatted, Color(0xFFEF4444), GlanceModifier.defaultWeight())
                }

                Spacer(modifier = GlanceModifier.defaultWeight())

                // In-Bed and Source Row
                Row(
                    modifier = GlanceModifier.fillMaxWidth(),
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Text(
                        text = "$timeInBedFormatted in bed",
                        style = TextStyle(
                            color = ColorProvider(Color(0x80FFFFFF)),
                            fontSize = 9.sp,
                            fontWeight = FontWeight.Medium
                        )
                    )

                    Spacer(modifier = GlanceModifier.defaultWeight())

                    Row(verticalAlignment = Alignment.CenterVertically) {
                        Image(
                            provider = ImageProvider(watchIcon),
                            contentDescription = null,
                            modifier = GlanceModifier.size(8.dp)
                        )
                        Spacer(modifier = GlanceModifier.width(3.dp))
                        Text(
                            text = sourceDevice,
                            style = TextStyle(
                                color = ColorProvider(Color(0x80FFFFFF)),
                                fontSize = 8.5.sp,
                                fontWeight = FontWeight.Medium
                            )
                        )
                    }
                }
            }
        }
    }

    // =========================================================================
    // MARK: - 3. LARGE LAYOUT (systemLarge: 4x4)
    // =========================================================================
    @androidx.compose.runtime.Composable
    private fun LargeSleepLayout(
        sleepScore: Int,
        totalAsleepFormatted: String,
        timeInBedFormatted: String,
        efficiencyPercent: Int,
        restorativePercent: Int,
        sleepQualityRating: String,
        bedtimeFormatted: String,
        wakeTimeFormatted: String,
        deepSec: Double,
        remSec: Double,
        lightSec: Double,
        awakeSec: Double,
        deepFormatted: String,
        remFormatted: String,
        lightFormatted: String,
        awakeFormatted: String,
        restingHr: Double,
        hrvMs: Double,
        sourceDevice: String,
        isLcars: Boolean = false
    ) {
        val total = maxOf(1.0, remSec + deepSec + lightSec + awakeSec)
        val ringBitmap = if (isLcars) {
            WidgetVisualGraphics.createLcarsSegmentedRingBitmap(
                sizePx = 220, progress = (sleepScore / 100f).coerceIn(0f, 1f),
                activeColorInt = android.graphics.Color.parseColor("#00E5FF"),
                secondaryColorInt = android.graphics.Color.parseColor("#8B5CF6"),
                strokeWidthPx = 20f, segments = 26
            )
        } else {
            WidgetVisualGraphics.createSleepScoreRingBitmap(sizePx = 240, score = sleepScore, strokeWidthPx = 20f)
        }
        val hypnogramBitmap = if (isLcars) {
            WidgetVisualGraphics.createLcarsProportionalBarBitmap(
                widthPx = 340, heightPx = 18,
                segments = listOf(
                    (remSec / total).toFloat() to android.graphics.Color.parseColor("#8B5CF6"),
                    (deepSec / total).toFloat() to android.graphics.Color.parseColor("#6366F1"),
                    (lightSec / total).toFloat() to android.graphics.Color.parseColor("#00E5FF"),
                    (awakeSec / total).toFloat() to android.graphics.Color.parseColor("#EF4444")
                ),
                totalBlocks = 22
            )
        } else {
            WidgetVisualGraphics.createSleepHypnogramBarBitmap(widthPx = 600, heightPx = 22, deepSec = deepSec, remSec = remSec, lightSec = lightSec, awakeSec = awakeSec)
        }
        val moonZzzIcon = WidgetVisualGraphics.createVectorIconBitmap(
            icon = WidgetIconType.MOON_ZZZ,
            sizePx = 36,
            colorInt = android.graphics.Color.parseColor("#A855F7")
        )
        val watchIcon = WidgetVisualGraphics.createVectorIconBitmap(
            icon = WidgetIconType.APPLE_WATCH,
            sizePx = 24,
            colorInt = android.graphics.Color.argb(180, 255, 255, 255)
        )
        val heartIcon = WidgetVisualGraphics.createVectorIconBitmap(
            icon = WidgetIconType.HEART,
            sizePx = 24,
            colorInt = android.graphics.Color.parseColor("#EF4444")
        )
        val ecgIcon = WidgetVisualGraphics.createVectorIconBitmap(
            icon = WidgetIconType.ECG,
            sizePx = 24,
            colorInt = android.graphics.Color.parseColor("#00E5FF")
        )
        val sparklesIcon = WidgetVisualGraphics.createVectorIconBitmap(
            icon = WidgetIconType.SPARKLES,
            sizePx = 24,
            colorInt = android.graphics.Color.parseColor("#A855F7")
        )

        Column(
            modifier = GlanceModifier.fillMaxSize().padding(if (isLcars) 8.dp else 14.dp)
        ) {
            if (!isLcars) {
                Row(
                    modifier = GlanceModifier.fillMaxWidth(),
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Row(verticalAlignment = Alignment.CenterVertically) {
                        Image(provider = ImageProvider(moonZzzIcon), contentDescription = null, modifier = GlanceModifier.size(13.dp))
                        Spacer(modifier = GlanceModifier.width(6.dp))
                        Text(text = "SLEEP STUDIO", style = TextStyle(color = ColorProvider(Color(0xFFA855F7)), fontSize = 11.sp, fontWeight = FontWeight.Bold))
                    }
                    Spacer(modifier = GlanceModifier.defaultWeight())
                    Box(modifier = GlanceModifier.background(Color(0x1AFFFFFF)).cornerRadius(12.dp).padding(horizontal = 7.dp, vertical = 2.5.dp)) {
                        Row(verticalAlignment = Alignment.CenterVertically) {
                            Image(provider = ImageProvider(watchIcon), contentDescription = null, modifier = GlanceModifier.size(9.dp))
                            Spacer(modifier = GlanceModifier.width(4.dp))
                            Text(text = sourceDevice, style = TextStyle(color = ColorProvider(Color(0xBFFFFFFF)), fontSize = 9.sp, fontWeight = FontWeight.Medium))
                        }
                    }
                    Spacer(modifier = GlanceModifier.width(6.dp))
                    Box(modifier = GlanceModifier.background(Color(0x2E00E5FF)).cornerRadius(12.dp).padding(horizontal = 6.dp, vertical = 2.5.dp)) {
                        Text(text = sleepQualityRating, style = TextStyle(color = ColorProvider(Color(0xFF00E5FF)), fontSize = 9.5.sp, fontWeight = FontWeight.Bold))
                    }
                }
                Spacer(modifier = GlanceModifier.height(10.dp))
            }

            // Hero Row: Score Radial Gauge + Primary Stats
            Row(
                modifier = GlanceModifier.fillMaxWidth(),
                verticalAlignment = Alignment.CenterVertically
            ) {
                Box(
                    modifier = GlanceModifier.size(92.dp),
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
                            text = "$sleepScore",
                            style = TextStyle(
                                color = ColorProvider(Color.White),
                                fontSize = 26.sp,
                                fontWeight = FontWeight.Bold
                            )
                        )
                        Text(
                            text = "SCORE",
                            style = TextStyle(
                                color = ColorProvider(Color(0xFF00E5FF)),
                                fontSize = 8.5.sp,
                                fontWeight = FontWeight.Bold
                            )
                        )
                    }
                }

                Spacer(modifier = GlanceModifier.width(16.dp))

                Column(modifier = GlanceModifier.defaultWeight()) {
                    Text(
                        text = totalAsleepFormatted,
                        style = TextStyle(
                            color = ColorProvider(Color.White),
                            fontSize = 26.sp,
                            fontWeight = FontWeight.Bold
                        )
                    )
                    Text(
                        text = "$timeInBedFormatted in bed • $efficiencyPercent% efficiency",
                        style = TextStyle(
                            color = ColorProvider(Color(0x99FFFFFF)),
                            fontSize = 11.sp,
                            fontWeight = FontWeight.Medium
                        )
                    )
                    Spacer(modifier = GlanceModifier.height(2.dp))
                    Text(
                        text = "Bed $bedtimeFormatted  ·  Wake $wakeTimeFormatted",
                        style = TextStyle(
                            color = ColorProvider(Color.White),
                            fontSize = 10.sp,
                            fontWeight = FontWeight.Bold
                        )
                    )
                }
            }

            Spacer(modifier = GlanceModifier.height(10.dp))

            // Proportional Stage Architecture Section
            Column(modifier = GlanceModifier.fillMaxWidth()) {
                // Header & Bar
                Row(
                    modifier = GlanceModifier.fillMaxWidth(),
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Text(
                        text = "STAGE ARCHITECTURE",
                        style = TextStyle(
                            color = ColorProvider(Color(0x73FFFFFF)),
                            fontSize = 9.sp,
                            fontWeight = FontWeight.Bold
                        )
                    )
                    Spacer(modifier = GlanceModifier.defaultWeight())
                    Text(
                        text = "$restorativePercent% Restorative",
                        style = TextStyle(
                            color = ColorProvider(Color(0xFFA855F7)),
                            fontSize = 9.sp,
                            fontWeight = FontWeight.Bold
                        )
                    )
                }

                Spacer(modifier = GlanceModifier.height(4.dp))

                Image(
                    provider = ImageProvider(hypnogramBitmap),
                    contentDescription = null,
                    modifier = GlanceModifier.fillMaxWidth().height(10.dp)
                )

                Spacer(modifier = GlanceModifier.height(8.dp))

                // 4-Column Stage Breakdown Grid
                val asleepTotal = maxOf(1.0, remSec + deepSec + lightSec)
                val bedTotal = maxOf(asleepTotal, remSec + deepSec + lightSec + awakeSec)
                val remPctStr = if (remSec > 0) "${((remSec / asleepTotal) * 100.0).roundToInt()}%" else "0%"
                val deepPctStr = if (deepSec > 0) "${((deepSec / asleepTotal) * 100.0).roundToInt()}%" else "0%"
                val lightPctStr = if (lightSec > 0) "${((lightSec / asleepTotal) * 100.0).roundToInt()}%" else "0%"
                val awakePctStr = if (awakeSec > 0) "${((awakeSec / bedTotal) * 100.0).roundToInt()}%" else "0%"
                Row(
                    modifier = GlanceModifier.fillMaxWidth(),
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    LargeStageCard("REM", remFormatted, remPctStr, Color(0xFF8B5CF6), GlanceModifier.defaultWeight())
                    Spacer(modifier = GlanceModifier.width(6.dp))
                    LargeStageCard("Deep", deepFormatted, deepPctStr, Color(0xFF6366F1), GlanceModifier.defaultWeight())
                    Spacer(modifier = GlanceModifier.width(6.dp))
                    LargeStageCard("Light", lightFormatted, lightPctStr, Color(0xFF00E5FF), GlanceModifier.defaultWeight())
                    Spacer(modifier = GlanceModifier.width(6.dp))
                    LargeStageCard("Awake", awakeFormatted, awakePctStr, Color(0xFFEF4444), GlanceModifier.defaultWeight())
                }
            }

            Spacer(modifier = GlanceModifier.defaultWeight())

            // Bottom Nocturnal Vitals Row
            Row(
                modifier = GlanceModifier.fillMaxWidth(),
                verticalAlignment = Alignment.CenterVertically
            ) {
                VitalCard("RESTING HR", "${restingHr.toInt()}", "bpm", heartIcon, Color(0xFFEF4444), GlanceModifier.defaultWeight())
                Spacer(modifier = GlanceModifier.width(6.dp))
                VitalCard("HRV SDNN", "${hrvMs.toInt()}", "ms", ecgIcon, Color(0xFF00E5FF), GlanceModifier.defaultWeight())
                Spacer(modifier = GlanceModifier.width(6.dp))
                VitalCard("RESTORATIVE", "$restorativePercent", "%", sparklesIcon, Color(0xFFA855F7), GlanceModifier.defaultWeight())
            }
        }
    }

    // =========================================================================
    // MARK: - Components
    // =========================================================================
    @androidx.compose.runtime.Composable
    private fun MiniStagePill(
        label: String,
        duration: String,
        color: Color,
        modifier: GlanceModifier
    ) {
        Box(
            modifier = modifier
                .background(Color(0x14FFFFFF))
                .cornerRadius(6.dp)
                .padding(horizontal = 4.dp, vertical = 2.dp)
        ) {
            Column {
                Text(
                    text = label,
                    style = TextStyle(color = ColorProvider(color), fontSize = 7.5.sp, fontWeight = FontWeight.Bold)
                )
                Text(
                    text = duration,
                    style = TextStyle(color = ColorProvider(Color.White), fontSize = 8.5.sp, fontWeight = FontWeight.Bold)
                )
            }
        }
    }

    @androidx.compose.runtime.Composable
    private fun LargeStageCard(
        label: String,
        duration: String,
        percent: String,
        color: Color,
        modifier: GlanceModifier
    ) {
        Box(
            modifier = modifier
                .background(Color(0x14FFFFFF))
                .cornerRadius(8.dp)
                .padding(6.dp)
        ) {
            Column {
                Text(
                    text = label,
                    style = TextStyle(color = ColorProvider(color), fontSize = 9.sp, fontWeight = FontWeight.Bold)
                )
                Text(
                    text = duration,
                    style = TextStyle(color = ColorProvider(Color.White), fontSize = 11.sp, fontWeight = FontWeight.Bold)
                )
                Text(
                    text = percent,
                    style = TextStyle(color = ColorProvider(Color(0x80FFFFFF)), fontSize = 8.5.sp, fontWeight = FontWeight.Medium)
                )
            }
        }
    }

    @androidx.compose.runtime.Composable
    private fun VitalCard(
        title: String,
        value: String,
        unit: String,
        iconBitmap: android.graphics.Bitmap,
        color: Color,
        modifier: GlanceModifier
    ) {
        Box(
            modifier = modifier
                .background(Color(0x14FFFFFF))
                .cornerRadius(8.dp)
                .padding(horizontal = 6.dp, vertical = 4.dp)
        ) {
            Row(verticalAlignment = Alignment.CenterVertically) {
                Image(
                    provider = ImageProvider(iconBitmap),
                    contentDescription = null,
                    modifier = GlanceModifier.size(10.dp)
                )
                Spacer(modifier = GlanceModifier.width(4.dp))
                Column {
                    Text(
                        text = title,
                        style = TextStyle(color = ColorProvider(Color(0x73FFFFFF)), fontSize = 7.5.sp, fontWeight = FontWeight.Bold)
                    )
                    Text(
                        text = "$value $unit",
                        style = TextStyle(color = ColorProvider(Color.White), fontSize = 10.sp, fontWeight = FontWeight.Bold)
                    )
                }
            }
        }
    }
}
