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

class DailySmokesGlanceReceiver : GlanceAppWidgetReceiver() {
    override val glanceAppWidget: GlanceAppWidget = DailySmokesGlanceWidget()
}

class DailySmokesGlanceWidget : GlanceAppWidget() {

    override val sizeMode: SizeMode = SizeMode.Exact

    override suspend fun provideGlance(context: Context, id: GlanceId) {
        val app = runCatching { DailyApp.instance }.getOrNull()
        val smokesLogs = app?.habitsRepository?.getTodayLogsOnce("smokes")
            ?: app?.habitsRepository?.selectedDateSmokesLogs?.value
            ?: emptyList()
        val todayTotal = smokesLogs.sumOf { it.value.toInt() }
        val baseline = app?.habitsRepository?.smokesSettings?.value?.baselineDailyCount ?: 20
        val costPerCig = app?.habitsRepository?.smokesSettings?.value?.costPerCig ?: 1.325

        var cigsCount = 0
        var heatedCount = 0
        var rolledCount = 0
        var cigarilloCount = 0
        var lastSmokeDate: Long? = null

        for (h in smokesLogs) {
            val type = h.smokeType.lowercase(Locale.ROOT)
            when {
                type.contains("cigarillo") || type.contains("cgr") -> cigarilloCount += h.value.toInt()
                type.contains("rolled") || type.contains("rol") -> rolledCount += h.value.toInt()
                type.contains("heated") || type.contains("heat") || type.contains("vape") -> heatedCount += h.value.toInt()
                else -> cigsCount += h.value.toInt()
            }
            if (lastSmokeDate == null || h.loggedAt > lastSmokeDate) {
                lastSmokeDate = h.loggedAt
            }
        }
        val spentTodayLei = todayTotal * costPerCig

        val ringColorInt = WidgetVisualGraphics.getSmokeRingColor(todayTotal, baseline)
        val lungColorInt = WidgetVisualGraphics.getLungHealthColor(todayTotal, baseline)
        val formattedTime = WidgetVisualGraphics.formatCompactTimeAgo(lastSmokeDate)

        val launchIntent = Intent(context, MainActivity::class.java).apply {
            action = "com.intellidream.daily.ACTION_OPEN_HABITS_SMOKES"
            data = Uri.parse("daily://habits/smokes")
            flags = Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_CLEAR_TOP
            putExtra(MainActivity.EXTRA_TARGET_TAB, MainActivity.TAB_HABITS)
            putExtra(MainActivity.EXTRA_HABIT_SUBTAB, "smokes")
        }

        provideContent {
            val size = LocalSize.current
            val skin = readGlanceSkin(context)
            val isLcars = skin.isLcars
            GlanceTheme {
                LcarsGlanceWidgetRoot(
                    skin = skin,
                    title = "SMOKES",
                    trailingBadge = if (size.width >= 200.dp && size.height >= 215.dp) "BASE $baseline" else formattedTime,
                    trailingBadgeColorInt = ringColorInt,
                    size = size,
                    launchIntent = launchIntent
                ) {
                    when {
                        size.width >= 200.dp && size.height >= 215.dp -> LargeSmokesLayout(
                            todayTotal = todayTotal,
                            baseline = baseline,
                            cigsCount = cigsCount,
                            heatedCount = heatedCount,
                            rolledCount = rolledCount,
                            cigarilloCount = cigarilloCount,
                            lastSmokeTime = formattedTime,
                            spentTodayLei = spentTodayLei,
                            ringColorInt = ringColorInt,
                            lungColorInt = lungColorInt,
                            isLcars = isLcars
                        )
                        size.width >= 200.dp -> MediumSmokesLayout(
                            todayTotal = todayTotal,
                            baseline = baseline,
                            formattedTime = formattedTime,
                            ringColorInt = ringColorInt,
                            lungColorInt = lungColorInt,
                            isLcars = isLcars
                        )
                        else -> SmallSmokesLayout(
                            size = size,
                            todayTotal = todayTotal,
                            baseline = baseline,
                            formattedTime = formattedTime,
                            ringColorInt = ringColorInt,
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
    private fun SmallSmokesLayout(
        size: DpSize,
        todayTotal: Int,
        baseline: Int,
        formattedTime: String,
        ringColorInt: Int,
        isLcars: Boolean = false
    ) {
        val progress = if (baseline > 0) min(todayTotal.toFloat() / baseline.toFloat(), 1f) else 0f
        val ringSize = if (isLcars) 76.dp else 72.dp
        val ringBitmap = if (isLcars) {
            WidgetVisualGraphics.createLcarsSegmentedRingBitmap(
                sizePx = 180, progress = progress, activeColorInt = ringColorInt, strokeWidthPx = 17f, segments = 20
            )
        } else {
            WidgetVisualGraphics.createCircularProgressRingBitmap(
                sizePx = 180, progress = progress, ringColorInt = ringColorInt, startColorInt = android.graphics.Color.parseColor("#00E676"), strokeWidthPx = 16f
            )
        }
        val watermarkBitmap = if (!isLcars) WidgetVisualGraphics.createVectorIconBitmap(
            icon = WidgetIconType.FLAME, sizePx = 120, colorInt = ringColorInt, opacity = 0.07f
        ) else null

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
                            Text(text = "$todayTotal", style = TextStyle(color = ColorProvider(Color.White), fontSize = 19.sp, fontWeight = FontWeight.Bold))
                            Text(text = "/ $baseline BASE", style = TextStyle(color = ColorProvider(Color(0xFFFFCC99)), fontSize = 8.sp, fontWeight = FontWeight.Bold))
                        }
                    }
                } else {
                    Row(modifier = GlanceModifier.fillMaxWidth(), verticalAlignment = Alignment.Top) {
                        Box(modifier = GlanceModifier.size(ringSize), contentAlignment = Alignment.Center) {
                            Image(provider = ImageProvider(ringBitmap), contentDescription = null, modifier = GlanceModifier.fillMaxSize())
                            Column(horizontalAlignment = Alignment.CenterHorizontally) {
                                Text(text = "$todayTotal", style = TextStyle(color = ColorProvider(Color.White), fontSize = 18.sp, fontWeight = FontWeight.Bold))
                                Text(text = "/ $baseline", style = TextStyle(color = ColorProvider(Color(0x99FFFFFF)), fontSize = 9.5.sp, fontWeight = FontWeight.Medium))
                            }
                        }
                        Spacer(modifier = GlanceModifier.defaultWeight())
                        Box(modifier = GlanceModifier.background(Color(0x1FFFFFFF)).cornerRadius(10.dp).padding(horizontal = 6.dp, vertical = 2.5.dp)) {
                            Text(text = formattedTime, style = TextStyle(color = ColorProvider(Color(0xE6FFFFFF)), fontSize = 9.5.sp, fontWeight = FontWeight.Bold))
                        }
                    }
                }

                Spacer(modifier = GlanceModifier.defaultWeight())

                Row(modifier = GlanceModifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                    SmokesActionButton(label = if (isLcars) "CIG" else "Cig", color = Color(if (isLcars) 0xFFFF5C5C else 0xFFEF4444), smokeType = "Cigarette", height = if (isLcars) 24.dp else 26.dp, isLcars = isLcars, modifier = GlanceModifier.defaultWeight())
                    Spacer(modifier = GlanceModifier.width(if (isLcars) 3.dp else 4.dp))
                    SmokesActionButton(label = if (isLcars) "HEAT" else "Heat", color = Color(if (isLcars) 0xFF5CA4FF else 0xFF3B82F6), smokeType = "Heated", height = if (isLcars) 24.dp else 26.dp, isLcars = isLcars, modifier = GlanceModifier.defaultWeight())
                }
            }
        }
    }

    // =========================================================================
    // MARK: - 2. MEDIUM LAYOUT (systemMedium: 4x2)
    // =========================================================================
    @androidx.compose.runtime.Composable
    private fun MediumSmokesLayout(
        todayTotal: Int,
        baseline: Int,
        formattedTime: String,
        ringColorInt: Int,
        lungColorInt: Int,
        isLcars: Boolean = false
    ) {
        val progress = if (baseline > 0) min(todayTotal.toFloat() / baseline.toFloat(), 1f) else 0f
        val ringBitmap = if (isLcars) {
            WidgetVisualGraphics.createLcarsSegmentedRingBitmap(
                sizePx = 220, progress = progress, activeColorInt = ringColorInt, strokeWidthPx = 19f, segments = 24
            )
        } else {
            WidgetVisualGraphics.createCircularProgressRingBitmap(
                sizePx = 230, progress = progress, ringColorInt = ringColorInt, strokeWidthPx = 18f
            )
        }
        val lungsBitmap = WidgetVisualGraphics.createVectorLungsBitmap(widthPx = 90, heightPx = 90, lungColorInt = lungColorInt)
        val flameIcon = WidgetVisualGraphics.createVectorIconBitmap(icon = WidgetIconType.FLAME, sizePx = 36, colorInt = ringColorInt)
        val barBitmap = if (isLcars) {
            WidgetVisualGraphics.createLcarsSegmentedBarBitmap(widthPx = 240, heightPx = 12, progress = progress, activeColorInt = ringColorInt, segments = 14)
        } else null

        Row(
            modifier = GlanceModifier.fillMaxSize().padding(if (isLcars) 6.dp else 12.dp),
            verticalAlignment = Alignment.CenterVertically
        ) {
            Box(modifier = GlanceModifier.size(if (isLcars) 86.dp else 92.dp), contentAlignment = Alignment.Center) {
                Image(provider = ImageProvider(ringBitmap), contentDescription = null, modifier = GlanceModifier.fillMaxSize())
                Column(horizontalAlignment = Alignment.CenterHorizontally) {
                    Image(provider = ImageProvider(lungsBitmap), contentDescription = null, modifier = GlanceModifier.size(32.dp))
                    Spacer(modifier = GlanceModifier.height(1.dp))
                    Text(text = "$todayTotal", style = TextStyle(color = ColorProvider(Color.White), fontSize = 17.sp, fontWeight = FontWeight.Bold))
                }
            }

            Spacer(modifier = GlanceModifier.width(if (isLcars) 10.dp else 14.dp))

            Column(modifier = GlanceModifier.defaultWeight().fillMaxHeight()) {
                Row(modifier = GlanceModifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                    Text(text = "$todayTotal / $baseline BASE", style = TextStyle(color = ColorProvider(if (isLcars) Color(0xFFFFCC99) else Color.White), fontSize = if (isLcars) 10.sp else 12.sp, fontWeight = FontWeight.Bold))
                    if (!isLcars) {
                        Text(text = " · $formattedTime", style = TextStyle(color = ColorProvider(Color(0xA6FFFFFF)), fontSize = 10.5.sp, fontWeight = FontWeight.Bold))
                    }
                    Spacer(modifier = GlanceModifier.defaultWeight())
                    if (!isLcars) {
                        Image(provider = ImageProvider(flameIcon), contentDescription = null, modifier = GlanceModifier.size(13.dp))
                    }
                }
                if (barBitmap != null) {
                    Spacer(modifier = GlanceModifier.height(5.dp))
                    Image(provider = ImageProvider(barBitmap), contentDescription = null, modifier = GlanceModifier.fillMaxWidth().height(7.dp))
                }
                Spacer(modifier = GlanceModifier.defaultWeight())

                Column(modifier = GlanceModifier.fillMaxWidth()) {
                    Row(modifier = GlanceModifier.fillMaxWidth()) {
                        SmokesActionButton(label = if (isLcars) "+CGR" else "Cgr", color = Color(if (isLcars) 0xFFC084FC else 0xFFA855F7), smokeType = "Cgr", height = if (isLcars) 22.dp else 24.dp, isLcars = isLcars, modifier = GlanceModifier.defaultWeight())
                        Spacer(modifier = GlanceModifier.width(if (isLcars) 3.dp else 6.dp))
                        SmokesActionButton(label = if (isLcars) "+ROL" else "Rol", color = Color(if (isLcars) 0xFFFF9933 else 0xFFF97316), smokeType = "Rol", height = if (isLcars) 22.dp else 24.dp, isLcars = isLcars, modifier = GlanceModifier.defaultWeight())
                    }
                    Spacer(modifier = GlanceModifier.height(if (isLcars) 3.dp else 4.dp))
                    Row(modifier = GlanceModifier.fillMaxWidth()) {
                        SmokesActionButton(label = if (isLcars) "+CIG" else "Cig", color = Color(if (isLcars) 0xFFFF5C5C else 0xFFEF4444), smokeType = "Cigarette", height = if (isLcars) 22.dp else 24.dp, isLcars = isLcars, modifier = GlanceModifier.defaultWeight())
                        Spacer(modifier = GlanceModifier.width(if (isLcars) 3.dp else 6.dp))
                        SmokesActionButton(label = if (isLcars) "+HEAT" else "Heat", color = Color(if (isLcars) 0xFF5CA4FF else 0xFF3B82F6), smokeType = "Heated", height = if (isLcars) 22.dp else 24.dp, isLcars = isLcars, modifier = GlanceModifier.defaultWeight())
                    }
                }
            }
        }
    }

    // =========================================================================
    // MARK: - 3. LARGE LAYOUT (systemLarge: 4x4)
    // =========================================================================
    @androidx.compose.runtime.Composable
    private fun LargeSmokesLayout(
        todayTotal: Int,
        baseline: Int,
        cigsCount: Int,
        heatedCount: Int,
        rolledCount: Int,
        cigarilloCount: Int,
        lastSmokeTime: String,
        spentTodayLei: Double,
        ringColorInt: Int,
        lungColorInt: Int,
        isLcars: Boolean = false
    ) {
        val progress = if (baseline > 0) min(todayTotal.toFloat() / baseline.toFloat(), 1f) else 0f
        val ringBitmap = if (isLcars) {
            WidgetVisualGraphics.createLcarsSegmentedRingBitmap(
                sizePx = 260, progress = progress, activeColorInt = ringColorInt, strokeWidthPx = 22f, segments = 26
            )
        } else {
            WidgetVisualGraphics.createCircularProgressRingBitmap(
                sizePx = 280, progress = progress, ringColorInt = ringColorInt, strokeWidthPx = 24f
            )
        }
        val lungsBitmap = WidgetVisualGraphics.createVectorLungsBitmap(widthPx = 120, heightPx = 120, lungColorInt = lungColorInt)
        val flameIcon = WidgetVisualGraphics.createVectorIconBitmap(icon = WidgetIconType.FLAME, sizePx = 50, colorInt = ringColorInt)
        val barBitmap = if (isLcars) {
            WidgetVisualGraphics.createLcarsSegmentedBarBitmap(widthPx = 280, heightPx = 14, progress = progress, activeColorInt = ringColorInt, segments = 16)
        } else null

        Column(modifier = GlanceModifier.fillMaxSize().padding(if (isLcars) 8.dp else 14.dp)) {
            if (!isLcars) {
                Row(modifier = GlanceModifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                    Image(provider = ImageProvider(flameIcon), contentDescription = null, modifier = GlanceModifier.size(20.dp))
                    Spacer(modifier = GlanceModifier.defaultWeight())
                    Box(modifier = GlanceModifier.background(Color(0x14FFFFFF)).cornerRadius(12.dp).padding(horizontal = 8.dp, vertical = 4.dp)) {
                        Text(text = "Base: $baseline", style = TextStyle(color = ColorProvider(Color(0xA6FFFFFF)), fontSize = 12.sp, fontWeight = FontWeight.Bold))
                    }
                }
                Spacer(modifier = GlanceModifier.height(10.dp))
            }

            Row(modifier = GlanceModifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                Box(modifier = GlanceModifier.size(if (isLcars) 108.dp else 118.dp), contentAlignment = Alignment.Center) {
                    Image(provider = ImageProvider(ringBitmap), contentDescription = null, modifier = GlanceModifier.fillMaxSize())
                    Column(horizontalAlignment = Alignment.CenterHorizontally) {
                        Image(provider = ImageProvider(lungsBitmap), contentDescription = null, modifier = GlanceModifier.size(44.dp))
                        Spacer(modifier = GlanceModifier.height(2.dp))
                        Text(text = "$todayTotal", style = TextStyle(color = ColorProvider(Color.White), fontSize = 21.sp, fontWeight = FontWeight.Bold))
                    }
                }

                Spacer(modifier = GlanceModifier.width(if (isLcars) 12.dp else 16.dp))

                Column(
                    modifier = GlanceModifier.defaultWeight()
                        .then(if (isLcars) GlanceModifier.background(Color(0xFF0B0E16)).cornerRadius(4.dp).padding(8.dp) else GlanceModifier)
                ) {
                    Row(modifier = GlanceModifier.fillMaxWidth()) {
                        TelemetryColumn("CIG", "$cigsCount", Color(if (isLcars) 0xFFFF5C5C else 0xFFEF4444), GlanceModifier.defaultWeight())
                        TelemetryColumn("HEAT", "$heatedCount", Color(if (isLcars) 0xFF5CA4FF else 0xFF3B82F6), GlanceModifier.defaultWeight())
                        TelemetryColumn("ROL", "$rolledCount", Color(if (isLcars) 0xFFFF9933 else 0xFFF97316), GlanceModifier.defaultWeight())
                        TelemetryColumn("CGR", "$cigarilloCount", Color(if (isLcars) 0xFFC084FC else 0xFFA855F7), GlanceModifier.defaultWeight())
                    }
                    if (barBitmap != null) {
                        Spacer(modifier = GlanceModifier.height(6.dp))
                        Image(provider = ImageProvider(barBitmap), contentDescription = null, modifier = GlanceModifier.fillMaxWidth().height(9.dp))
                    }
                    Spacer(modifier = GlanceModifier.height(6.dp))
                    Text(text = "Last smoke: $lastSmokeTime", style = TextStyle(color = ColorProvider(Color(0xB3FFFFFF)), fontSize = 10.5.sp, fontWeight = FontWeight.Medium))
                    Spacer(modifier = GlanceModifier.height(2.dp))
                    Text(text = String.format("Spent: %.2f Lei", spentTodayLei), style = TextStyle(color = ColorProvider(Color(0xFFFFB800)), fontSize = 10.5.sp, fontWeight = FontWeight.Bold))
                }
            }

            Spacer(modifier = GlanceModifier.defaultWeight())

            if (!isLcars) {
                Box(modifier = GlanceModifier.fillMaxWidth().height(1.dp).background(Color(0x1FFFFFFF))) {}
                Spacer(modifier = GlanceModifier.height(10.dp))
            }

            Row(modifier = GlanceModifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                SmokesActionButton(if (isLcars) "+CGR" else "Cgr", Color(if (isLcars) 0xFFC084FC else 0xFFA855F7), "Cgr", 34.dp, isLcars, GlanceModifier.defaultWeight())
                Spacer(modifier = GlanceModifier.width(if (isLcars) 3.dp else 8.dp))
                SmokesActionButton(if (isLcars) "+ROL" else "Rol", Color(if (isLcars) 0xFFFF9933 else 0xFFF97316), "Rol", 34.dp, isLcars, GlanceModifier.defaultWeight())
                Spacer(modifier = GlanceModifier.width(if (isLcars) 3.dp else 8.dp))
                SmokesActionButton(if (isLcars) "+CIG" else "Cig", Color(if (isLcars) 0xFFFF5C5C else 0xFFEF4444), "Cigarette", 34.dp, isLcars, GlanceModifier.defaultWeight())
                Spacer(modifier = GlanceModifier.width(if (isLcars) 3.dp else 8.dp))
                SmokesActionButton(if (isLcars) "+HEAT" else "Heat", Color(if (isLcars) 0xFF5CA4FF else 0xFF3B82F6), "Heated", 34.dp, isLcars, GlanceModifier.defaultWeight())
            }
        }
    }

    // =========================================================================
    // MARK: - Action Button Component
    // =========================================================================
    @androidx.compose.runtime.Composable
    private fun SmokesActionButton(
        label: String,
        color: Color,
        smokeType: String,
        height: androidx.compose.ui.unit.Dp,
        isLcars: Boolean = false,
        modifier: GlanceModifier = GlanceModifier
    ) {
        val bgTint = if (isLcars) color else color.copy(alpha = 0.15f)
        val fgColor = if (isLcars) Color.Black else color
        Box(
            modifier = modifier
                .height(height)
                .background(bgTint)
                .cornerRadius(if (isLcars) 4.dp else height / 2)
                .clickable(
                    actionRunCallback<LogSmokeActionCallback>(
                        actionParametersOf(LogSmokeActionCallback.SmokeTypeKey to smokeType)
                    )
                ),
            contentAlignment = Alignment.Center
        ) {
            Text(
                text = label,
                style = TextStyle(
                    color = ColorProvider(fgColor),
                    fontSize = if (height >= 30.dp) 12.sp else (if (isLcars) 10.sp else 11.sp),
                    fontWeight = FontWeight.Bold
                ),
                maxLines = 1
            )
        }
    }

    @androidx.compose.runtime.Composable
    private fun TelemetryColumn(
        header: String,
        value: String,
        color: Color,
        modifier: GlanceModifier
    ) {
        Column(modifier = modifier) {
            Text(
                text = header,
                style = TextStyle(
                    color = ColorProvider(Color(0x73FFFFFF)),
                    fontSize = 8.5.sp,
                    fontWeight = FontWeight.Bold
                )
            )
            Text(
                text = value,
                style = TextStyle(
                    color = ColorProvider(color),
                    fontSize = 15.sp,
                    fontWeight = FontWeight.Bold
                )
            )
        }
    }
}
