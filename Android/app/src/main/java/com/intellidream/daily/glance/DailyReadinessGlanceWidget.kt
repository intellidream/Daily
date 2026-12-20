package com.intellidream.daily.glance

import android.content.Context
import android.content.Intent
import android.net.Uri
import androidx.compose.runtime.Composable
import androidx.compose.ui.graphics.Color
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
import com.intellidream.daily.model.ReadinessSummary

class DailyReadinessGlanceReceiver : GlanceAppWidgetReceiver() {
    override val glanceAppWidget: GlanceAppWidget = DailyReadinessGlanceWidget()
}

class DailyReadinessGlanceWidget : GlanceAppWidget() {

    override val sizeMode: SizeMode = SizeMode.Exact

    private fun colorHexForScore(score: Int, hasData: Boolean): String {
        if (!hasData || score <= 0) return "#6B7280"
        return when {
            score >= 85 -> "#34C759"
            score >= 70 -> "#00C7BE"
            score >= 55 -> "#FF9500"
            else -> "#FF453A"
        }
    }

    override suspend fun provideGlance(context: Context, id: GlanceId) {
        val app = runCatching { DailyApp.instance }.getOrNull()
        val readiness: ReadinessSummary? = app?.healthRepository?.readinessAnalysis?.value

        val hasData = readiness?.hasData == true && readiness.score > 0
        val score = if (hasData) readiness!!.score else 0
        val status = if (hasData) readiness!!.status else "Unavailable"
        val headline = if (hasData) readiness!!.headline else "Wear device overnight"

        val recScore = if (hasData && readiness!!.pillars.recovery.hasData) readiness.pillars.recovery.score else 0
        val slpScore = if (hasData && readiness!!.pillars.sleep.hasData) readiness.pillars.sleep.score else 0
        val bodyScore = if (hasData && readiness!!.pillars.bodyBalance.hasData) readiness.pillars.bodyBalance.score else 0

        val contributors = if (hasData) {
            readiness!!.pillars.recovery.contributors +
                readiness.pillars.sleep.contributors +
                readiness.pillars.bodyBalance.contributors
        } else emptyList()

        val hrvText = contributors.firstOrNull { it.id == "hrv_balance" && it.isAvailable }?.formattedValue ?: "--"
        val rhrText = contributors.firstOrNull { it.id == "resting_heart_rate" && it.isAvailable }?.formattedValue ?: "--"
        val sleepText = contributors.firstOrNull { it.id == "total_sleep" && it.isAvailable }?.formattedValue ?: "--"
        val tempText = contributors.firstOrNull { it.id == "body_temperature" && it.isAvailable }?.formattedValue ?: "--"
        val activeSignals = if (hasData) readiness!!.activeSignalsCount else 0
        val sourceDevice = if (hasData) (readiness!!.primarySourceDevice ?: "Multi-Sensor") else "Syncing"

        val statusHex = colorHexForScore(score, hasData)
        val statusColor = Color(android.graphics.Color.parseColor(statusHex))

        val launchIntent = Intent(context, MainActivity::class.java).apply {
            action = "com.intellidream.daily.ACTION_OPEN_HEALTH_READINESS"
            data = Uri.parse("daily://health/readiness")
            flags = Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_CLEAR_TOP
            putExtra(MainActivity.EXTRA_TARGET_TAB, MainActivity.TAB_HEALTH)
            putExtra(MainActivity.EXTRA_HEALTH_SUBTAB, "readiness")
        }

        provideContent {
            val size = LocalSize.current
            val skin = readGlanceSkin(context)
            val isLcars = skin.isLcars
            GlanceTheme {
                LcarsGlanceWidgetRoot(
                    skin = skin,
                    title = "READINESS",
                    trailingBadge = if (hasData) status.uppercase() else "SYNCING",
                    trailingBadgeColorInt = android.graphics.Color.parseColor(statusHex),
                    size = size,
                    launchIntent = launchIntent
                ) {
                    when {
                        size.width >= 200.dp && size.height >= 215.dp -> LargeReadinessLayout(
                            hasData = hasData,
                            score = score,
                            status = status,
                            statusColor = statusColor,
                            statusHex = statusHex,
                            headline = headline,
                            recScore = recScore,
                            slpScore = slpScore,
                            bodyScore = bodyScore,
                            hrvText = hrvText,
                            rhrText = rhrText,
                            sleepText = sleepText,
                            tempText = tempText,
                            activeSignals = activeSignals,
                            sourceDevice = sourceDevice,
                            isLcars = isLcars
                        )
                        size.width >= 200.dp -> MediumReadinessLayout(
                            hasData = hasData,
                            score = score,
                            status = status,
                            statusColor = statusColor,
                            statusHex = statusHex,
                            headline = headline,
                            recScore = recScore,
                            slpScore = slpScore,
                            bodyScore = bodyScore,
                            hrvText = hrvText,
                            rhrText = rhrText,
                            sleepText = sleepText,
                            isLcars = isLcars
                        )
                        else -> SmallReadinessLayout(
                            hasData = hasData,
                            score = score,
                            status = status,
                            statusColor = statusColor,
                            statusHex = statusHex,
                            recScore = recScore,
                            slpScore = slpScore,
                            bodyScore = bodyScore,
                            isLcars = isLcars
                        )
                    }
                }
            }
        }
    }

    @Composable
    private fun SmallReadinessLayout(
        hasData: Boolean,
        score: Int,
        status: String,
        statusColor: Color,
        statusHex: String,
        recScore: Int,
        slpScore: Int,
        bodyScore: Int,
        isLcars: Boolean = false
    ) {
        val gaugeBitmap = if (isLcars) {
            WidgetVisualGraphics.createLcarsSegmentedRingBitmap(
                sizePx = 150, progress = if (hasData) score / 100f else 0f,
                activeColorInt = android.graphics.Color.parseColor(statusHex), strokeWidthPx = 14f, segments = 20
            )
        } else {
            WidgetVisualGraphics.createMiniMetricGaugeBitmap(
                sizePx = 130, progress = if (hasData) score / 100f else 0f,
                colorInt = android.graphics.Color.parseColor(statusHex), strokeWidthPx = 12f
            )
        }

        Column(
            modifier = GlanceModifier.fillMaxSize().padding(if (isLcars) 4.dp else 12.dp),
            horizontalAlignment = Alignment.CenterHorizontally
        ) {
            if (!isLcars) {
                Row(modifier = GlanceModifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                    Text(text = "⚡ READINESS", style = TextStyle(color = ColorProvider(Color(0x99FFFFFF)), fontSize = 8.5.sp, fontWeight = FontWeight.Bold))
                }
            }

            Spacer(modifier = GlanceModifier.defaultWeight())

            Box(modifier = GlanceModifier.size(if (isLcars) 72.dp else 62.dp), contentAlignment = Alignment.Center) {
                Image(provider = ImageProvider(gaugeBitmap), contentDescription = null, modifier = GlanceModifier.fillMaxSize())
                Column(horizontalAlignment = Alignment.CenterHorizontally) {
                    Text(text = if (hasData) "$score" else "--", style = TextStyle(color = ColorProvider(Color.White), fontSize = if (isLcars) 20.sp else 18.sp, fontWeight = FontWeight.Bold))
                    Text(text = if (isLcars) "/100" else status, style = TextStyle(color = ColorProvider(if (isLcars) Color(0xFFFFCC99) else statusColor), fontSize = 7.5.sp, fontWeight = FontWeight.Bold), maxLines = 1)
                }
            }

            Spacer(modifier = GlanceModifier.defaultWeight())

            Row(modifier = GlanceModifier.fillMaxWidth(), horizontalAlignment = Alignment.CenterHorizontally) {
                PillarChip("R", recScore, isLcars)
                Spacer(modifier = GlanceModifier.width(if (isLcars) 3.dp else 4.dp))
                PillarChip("S", slpScore, isLcars)
                Spacer(modifier = GlanceModifier.width(if (isLcars) 3.dp else 4.dp))
                PillarChip("B", bodyScore, isLcars)
            }
        }
    }

    @Composable
    private fun MediumReadinessLayout(
        hasData: Boolean,
        score: Int,
        status: String,
        statusColor: Color,
        statusHex: String,
        headline: String,
        recScore: Int,
        slpScore: Int,
        bodyScore: Int,
        hrvText: String,
        rhrText: String,
        sleepText: String,
        isLcars: Boolean = false
    ) {
        val gaugeBitmap = if (isLcars) {
            WidgetVisualGraphics.createLcarsSegmentedRingBitmap(
                sizePx = 160, progress = if (hasData) score / 100f else 0f,
                activeColorInt = android.graphics.Color.parseColor(statusHex), strokeWidthPx = 15f, segments = 22
            )
        } else {
            WidgetVisualGraphics.createMiniMetricGaugeBitmap(
                sizePx = 130, progress = if (hasData) score / 100f else 0f,
                colorInt = android.graphics.Color.parseColor(statusHex), strokeWidthPx = 12f
            )
        }

        Row(
            modifier = GlanceModifier.fillMaxSize().padding(if (isLcars) 6.dp else 12.dp),
            verticalAlignment = Alignment.CenterVertically
        ) {
            Column(
                modifier = GlanceModifier.width(92.dp).fillMaxHeight(),
                horizontalAlignment = Alignment.CenterHorizontally
            ) {
                if (!isLcars) {
                    Text(text = "⚡ READINESS", style = TextStyle(color = ColorProvider(Color(0x99FFFFFF)), fontSize = 8.5.sp, fontWeight = FontWeight.Bold))
                    Spacer(modifier = GlanceModifier.height(4.dp))
                } else {
                    Spacer(modifier = GlanceModifier.defaultWeight())
                }
                Box(modifier = GlanceModifier.size(if (isLcars) 68.dp else 58.dp), contentAlignment = Alignment.Center) {
                    Image(provider = ImageProvider(gaugeBitmap), contentDescription = null, modifier = GlanceModifier.fillMaxSize())
                    Column(horizontalAlignment = Alignment.CenterHorizontally) {
                        Text(text = if (hasData) "$score" else "--", style = TextStyle(color = ColorProvider(Color.White), fontSize = if (isLcars) 19.sp else 17.sp, fontWeight = FontWeight.Bold))
                        Text(text = if (isLcars) "/100" else status, style = TextStyle(color = ColorProvider(if (isLcars) Color(0xFFFFCC99) else statusColor), fontSize = 7.5.sp, fontWeight = FontWeight.Bold), maxLines = 1)
                    }
                }
                Spacer(modifier = GlanceModifier.height(4.dp))
                Text(text = headline, style = TextStyle(color = ColorProvider(if (isLcars) Color(0xFFFFCC99) else Color(0xCCFFFFFF)), fontSize = 8.5.sp, fontWeight = FontWeight.Medium), maxLines = 1)
                if (isLcars) Spacer(modifier = GlanceModifier.defaultWeight())
            }

            Spacer(modifier = GlanceModifier.width(10.dp))

            Column(modifier = GlanceModifier.defaultWeight().fillMaxHeight()) {
                PillarLine("Recovery", recScore, isLcars)
                Spacer(modifier = GlanceModifier.height(4.dp))
                PillarLine("Sleep", slpScore, isLcars)
                Spacer(modifier = GlanceModifier.height(4.dp))
                PillarLine("Body Balance", bodyScore, isLcars)
                Spacer(modifier = GlanceModifier.defaultWeight())
                Row(modifier = GlanceModifier.fillMaxWidth()) {
                    VitalTile("HRV", hrvText, Color(0xFF00E5FF), GlanceModifier.defaultWeight(), isLcars)
                    Spacer(modifier = GlanceModifier.width(4.dp))
                    VitalTile("RHR", rhrText, Color(if (isLcars) 0xFFFF5C75 else 0xFFFF2D55), GlanceModifier.defaultWeight(), isLcars)
                    Spacer(modifier = GlanceModifier.width(4.dp))
                    VitalTile("SLP", sleepText, Color(0xFF34C759), GlanceModifier.defaultWeight(), isLcars)
                }
            }
        }
    }

    @Composable
    private fun LargeReadinessLayout(
        hasData: Boolean,
        score: Int,
        status: String,
        statusColor: Color,
        statusHex: String,
        headline: String,
        recScore: Int,
        slpScore: Int,
        bodyScore: Int,
        hrvText: String,
        rhrText: String,
        sleepText: String,
        tempText: String,
        activeSignals: Int,
        sourceDevice: String,
        isLcars: Boolean = false
    ) {
        val gaugeBitmap = if (isLcars) {
            WidgetVisualGraphics.createLcarsSegmentedRingBitmap(
                sizePx = 180, progress = if (hasData) score / 100f else 0f,
                activeColorInt = android.graphics.Color.parseColor(statusHex), strokeWidthPx = 16f, segments = 24
            )
        } else {
            WidgetVisualGraphics.createMiniMetricGaugeBitmap(
                sizePx = 150, progress = if (hasData) score / 100f else 0f,
                colorInt = android.graphics.Color.parseColor(statusHex), strokeWidthPx = 14f
            )
        }

        Column(modifier = GlanceModifier.fillMaxSize().padding(if (isLcars) 8.dp else 14.dp)) {
            Row(modifier = GlanceModifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                Box(modifier = GlanceModifier.size(if (isLcars) 78.dp else 70.dp), contentAlignment = Alignment.Center) {
                    Image(provider = ImageProvider(gaugeBitmap), contentDescription = null, modifier = GlanceModifier.fillMaxSize())
                    Column(horizontalAlignment = Alignment.CenterHorizontally) {
                        Text(text = if (hasData) "$score" else "--", style = TextStyle(color = ColorProvider(Color.White), fontSize = 22.sp, fontWeight = FontWeight.Bold))
                        Text(text = "/100", style = TextStyle(color = ColorProvider(Color(0x99FFFFFF)), fontSize = 8.sp, fontWeight = FontWeight.Bold))
                    }
                }
                Spacer(modifier = GlanceModifier.width(12.dp))
                Column(modifier = GlanceModifier.defaultWeight()) {
                    if (!isLcars) {
                        Row(modifier = GlanceModifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                            Text(text = "⚡ READINESS", style = TextStyle(color = ColorProvider(Color(0x99FFFFFF)), fontSize = 9.sp, fontWeight = FontWeight.Bold))
                            Spacer(modifier = GlanceModifier.defaultWeight())
                            Box(modifier = GlanceModifier.background(statusColor.copy(alpha = 0.20f)).cornerRadius(10.dp).padding(horizontal = 7.dp, vertical = 2.dp)) {
                                Text(text = status, style = TextStyle(color = ColorProvider(statusColor), fontSize = 9.sp, fontWeight = FontWeight.Bold))
                            }
                        }
                        Spacer(modifier = GlanceModifier.height(3.dp))
                    }
                    Text(text = headline, style = TextStyle(color = ColorProvider(Color.White), fontSize = 13.sp, fontWeight = FontWeight.Bold), maxLines = 2)
                    Spacer(modifier = GlanceModifier.height(2.dp))
                    Text(text = "$activeSignals/10 signals · $sourceDevice", style = TextStyle(color = ColorProvider(if (isLcars) Color(0xFFFFCC99) else Color(0x99FFFFFF)), fontSize = 9.5.sp), maxLines = 1)
                }
            }

            Spacer(modifier = GlanceModifier.height(10.dp))

            Column(
                modifier = GlanceModifier.fillMaxWidth()
                    .background(if (isLcars) Color(0xFF0B0E16) else Color.White.copy(alpha = 0.06f))
                    .cornerRadius(if (isLcars) 4.dp else 12.dp)
                    .padding(10.dp)
            ) {
                PillarLine("Recovery (40%)", recScore, isLcars)
                Spacer(modifier = GlanceModifier.height(5.dp))
                PillarLine("Sleep (35%)", slpScore, isLcars)
                Spacer(modifier = GlanceModifier.height(5.dp))
                PillarLine("Body Balance (25%)", bodyScore, isLcars)
            }

            Spacer(modifier = GlanceModifier.height(8.dp))

            Row(modifier = GlanceModifier.fillMaxWidth()) {
                VitalTile("HRV", hrvText, Color(0xFF00E5FF), GlanceModifier.defaultWeight(), isLcars)
                Spacer(modifier = GlanceModifier.width(6.dp))
                VitalTile("RHR", rhrText, Color(if (isLcars) 0xFFFF5C75 else 0xFFFF2D55), GlanceModifier.defaultWeight(), isLcars)
            }
            Spacer(modifier = GlanceModifier.height(6.dp))
            Row(modifier = GlanceModifier.fillMaxWidth()) {
                VitalTile("SLEEP", sleepText, Color(0xFF00C7BE), GlanceModifier.defaultWeight(), isLcars)
                Spacer(modifier = GlanceModifier.width(6.dp))
                VitalTile("TEMP", tempText, Color(0xFFFFB800), GlanceModifier.defaultWeight(), isLcars)
            }
        }
    }

    @Composable
    private fun PillarChip(label: String, score: Int, isLcars: Boolean = false) {
        val hex = colorHexForScore(score, score > 0)
        val col = Color(android.graphics.Color.parseColor(hex))
        Box(
            modifier = GlanceModifier
                .background(if (isLcars) (if (score > 0) col else Color(0xFF283040)) else col.copy(alpha = 0.16f))
                .cornerRadius(if (isLcars) 4.dp else 8.dp)
                .padding(horizontal = 6.dp, vertical = 2.5.dp)
        ) {
            Text(
                text = if (score > 0) "$label $score" else "$label --",
                style = TextStyle(color = ColorProvider(if (isLcars && score > 0) Color.Black else col), fontSize = 8.sp, fontWeight = FontWeight.Bold),
                maxLines = 1
            )
        }
    }

    @Composable
    private fun PillarLine(title: String, score: Int, isLcars: Boolean = false) {
        val hex = colorHexForScore(score, score > 0)
        val col = Color(android.graphics.Color.parseColor(hex))
        Column(modifier = GlanceModifier.fillMaxWidth()) {
            Row(modifier = GlanceModifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                Text(text = title, style = TextStyle(color = ColorProvider(Color(0xDDFFFFFF)), fontSize = 9.5.sp, fontWeight = FontWeight.Bold), modifier = GlanceModifier.defaultWeight(), maxLines = 1)
                Text(text = if (score > 0) "$score" else "--", style = TextStyle(color = ColorProvider(col), fontSize = 10.sp, fontWeight = FontWeight.Bold), maxLines = 1)
            }
            if (isLcars) {
                val barBmp = WidgetVisualGraphics.createLcarsSegmentedBarBitmap(
                    widthPx = 240, heightPx = 10, progress = (score / 100f).coerceIn(0f, 1f),
                    activeColorInt = android.graphics.Color.parseColor(hex), segments = 14
                )
                Spacer(modifier = GlanceModifier.height(2.dp))
                Image(provider = ImageProvider(barBmp), contentDescription = null, modifier = GlanceModifier.fillMaxWidth().height(5.5.dp))
            }
        }
    }

    @Composable
    private fun VitalTile(label: String, value: String, color: Color, modifier: GlanceModifier, isLcars: Boolean = false) {
        Column(
            modifier = modifier
                .background(if (isLcars) Color(0xFF0B0E16) else Color.White.copy(alpha = 0.06f))
                .cornerRadius(if (isLcars) 4.dp else 9.dp)
                .padding(horizontal = 8.dp, vertical = 5.dp)
        ) {
            Text(text = label, style = TextStyle(color = ColorProvider(if (isLcars) color else Color(0x88FFFFFF)), fontSize = 7.5.sp, fontWeight = FontWeight.Bold), maxLines = 1)
            Text(text = value, style = TextStyle(color = ColorProvider(if (isLcars) Color.White else color), fontSize = 11.sp, fontWeight = FontWeight.Bold), maxLines = 1)
        }
    }
}
