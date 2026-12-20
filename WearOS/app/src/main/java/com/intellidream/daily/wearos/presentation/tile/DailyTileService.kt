package com.intellidream.daily.wearos.presentation.tile

import android.content.Context
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.glance.GlanceModifier
import androidx.glance.LocalContext
import androidx.glance.action.actionStartActivity
import androidx.glance.action.clickable
import androidx.glance.background
import androidx.glance.layout.Alignment
import androidx.glance.layout.Box
import androidx.glance.layout.Column
import androidx.glance.layout.Row
import androidx.glance.layout.Spacer
import androidx.glance.layout.fillMaxSize
import androidx.glance.layout.fillMaxWidth
import androidx.glance.layout.height
import androidx.glance.layout.padding
import androidx.glance.layout.width
import androidx.glance.text.FontWeight
import androidx.glance.text.Text
import androidx.glance.text.TextStyle
import androidx.glance.unit.ColorProvider
import androidx.glance.wear.tiles.GlanceTileService
import com.intellidream.daily.wearos.data.WatchSessionManager
import com.intellidream.daily.wearos.presentation.MainActivity
import kotlin.math.roundToInt

class DailyTileService : GlanceTileService() {
    @androidx.compose.runtime.Composable
    override fun Content() {
        val context = LocalContext.current
        var waterStr = "0"
        var smokesStr = "0"
        var waterGoal = 2000
        var smokesGoal = 20
        var isLcars = false
        var primaryColor = Color(0xFF38BDF8)
        var secondaryColor = Color(0xFFFFCC99)
        var infoColor = Color(0xFF99CCFF)

        try {
            val prefs = context.getSharedPreferences(WatchSessionManager.PREFS_NAME, Context.MODE_PRIVATE)
            waterStr = prefs.getString(WatchSessionManager.KEY_WATER_TOTAL, "0") ?: "0"
            smokesStr = prefs.getString(WatchSessionManager.KEY_SMOKES_TOTAL, "0") ?: "0"
            waterGoal = prefs.getString(WatchSessionManager.KEY_WATER_GOAL, null)?.toIntOrNull() ?: 2000
            smokesGoal = prefs.getString(WatchSessionManager.KEY_SMOKES_GOAL, null)?.toIntOrNull() ?: 20
            val skinKey = prefs.getString(WatchSessionManager.KEY_UI_SKIN, null)
            if (skinKey == "lcars_classic") {
                isLcars = true
                primaryColor = Color(0xFFFF9900)
                secondaryColor = Color(0xFFFFCC99)
                infoColor = Color(0xFF99CCFF)
            } else if (skinKey == "lcars_picard") {
                isLcars = true
                primaryColor = Color(0xFF55CCFF)
                secondaryColor = Color(0xFFF5A623)
                infoColor = Color(0xFF88E0FF)
            }
        } catch (ignored: Exception) {}

        if (isLcars) {
            val waterVal = waterStr.filter { it.isDigit() }.toIntOrNull() ?: 0
            val smokesVal = smokesStr.filter { it.isDigit() }.toIntOrNull() ?: 0
            val waterPct = (waterVal.toFloat() / waterGoal.coerceAtLeast(1)).coerceIn(0f, 1f)
            val smokesPct = (smokesVal.toFloat() / smokesGoal.coerceAtLeast(1)).coerceIn(0f, 1f)
            val smokesColor = when {
                smokesPct < 0.4f -> Color(0xFF34D399)
                smokesPct < 0.75f -> Color(0xFFFFB800)
                else -> Color(0xFFFF5C5C)
            }

            Column(
                modifier = GlanceModifier
                    .fillMaxSize()
                    .background(Color.Black)
                    .padding(horizontal = 18.dp, vertical = 14.dp)
                    .clickable(actionStartActivity<MainActivity>()),
                verticalAlignment = Alignment.CenterVertically,
                horizontalAlignment = Alignment.CenterHorizontally
            ) {
                // Authentic LCARS header strip with original title
                Row(
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalAlignment = Alignment.CenterHorizontally
                ) {
                    Box(modifier = GlanceModifier.width(12.dp).height(14.dp).background(secondaryColor)) {}
                    Spacer(modifier = GlanceModifier.width(3.dp))
                    Box(
                        modifier = GlanceModifier
                            .background(primaryColor)
                            .padding(horizontal = 10.dp, vertical = 2.dp),
                        contentAlignment = Alignment.Center
                    ) {
                        Text(
                            text = "DAYONE",
                            style = TextStyle(color = ColorProvider(Color.Black), fontSize = 10.sp, fontWeight = FontWeight.Bold)
                        )
                    }
                    Spacer(modifier = GlanceModifier.width(3.dp))
                    Box(modifier = GlanceModifier.width(12.dp).height(14.dp).background(infoColor)) {}
                }

                Spacer(modifier = GlanceModifier.height(10.dp))

                // Bubbles Telemetry Block + Segmented Bar
                Row(modifier = GlanceModifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                    Text(text = "BUBBLES", style = TextStyle(color = ColorProvider(Color(0xFF00E5FF)), fontSize = 9.sp, fontWeight = FontWeight.Bold))
                    Spacer(modifier = GlanceModifier.defaultWeight())
                    Text(text = "$waterStr / ${waterGoal}ml", style = TextStyle(color = ColorProvider(Color.White), fontSize = 11.sp, fontWeight = FontWeight.Bold))
                }
                Spacer(modifier = GlanceModifier.height(3.dp))
                LcarsTileSegmentedBar(progress = waterPct, activeColor = Color(0xFF00E5FF))

                Spacer(modifier = GlanceModifier.height(10.dp))

                // Smokes Telemetry Block + Segmented Bar
                Row(modifier = GlanceModifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                    Text(text = "SMOKES", style = TextStyle(color = ColorProvider(smokesColor), fontSize = 9.sp, fontWeight = FontWeight.Bold))
                    Spacer(modifier = GlanceModifier.defaultWeight())
                    Text(text = "$smokesStr / $smokesGoal", style = TextStyle(color = ColorProvider(Color.White), fontSize = 11.sp, fontWeight = FontWeight.Bold))
                }
                Spacer(modifier = GlanceModifier.height(3.dp))
                LcarsTileSegmentedBar(progress = smokesPct, activeColor = smokesColor)

                Spacer(modifier = GlanceModifier.height(10.dp))

                Box(
                    modifier = GlanceModifier
                        .background(primaryColor)
                        .padding(horizontal = 14.dp, vertical = 4.dp),
                    contentAlignment = Alignment.Center
                ) {
                    Text(
                        text = "OPEN",
                        style = TextStyle(color = ColorProvider(Color.Black), fontSize = 9.5.sp, fontWeight = FontWeight.Bold)
                    )
                }
            }
            return
        }

        // Liquid Glass / Default (100% untouched)
        Column(
            modifier = GlanceModifier
                .fillMaxSize()
                .background(Color.Transparent)
                .clickable(actionStartActivity<MainActivity>()),
            verticalAlignment = Alignment.CenterVertically,
            horizontalAlignment = Alignment.CenterHorizontally
        ) {
            Text(
                text = "DAYONE ORBIT",
                style = TextStyle(
                    color = ColorProvider(Color(0xFF9E9E9E)),
                    fontSize = 11.sp,
                    fontWeight = FontWeight.Bold
                )
            )
            Spacer(modifier = GlanceModifier.height(8.dp))

            Row(
                modifier = GlanceModifier.fillMaxWidth(),
                verticalAlignment = Alignment.CenterVertically,
                horizontalAlignment = Alignment.CenterHorizontally
            ) {
                Text(
                    text = "💧 $waterStr",
                    style = TextStyle(
                        color = ColorProvider(primaryColor),
                        fontSize = 20.sp,
                        fontWeight = FontWeight.Bold
                    )
                )
                Text(
                    text = " / ${waterGoal}ml",
                    style = TextStyle(
                        color = ColorProvider(Color(0xFF9CA3AF)),
                        fontSize = 12.sp
                    )
                )
            }

            Spacer(modifier = GlanceModifier.height(6.dp))

            Row(
                modifier = GlanceModifier.fillMaxWidth(),
                verticalAlignment = Alignment.CenterVertically,
                horizontalAlignment = Alignment.CenterHorizontally
            ) {
                Text(
                    text = "🔥 $smokesStr",
                    style = TextStyle(
                        color = ColorProvider(Color(0xFFEF4444)),
                        fontSize = 20.sp,
                        fontWeight = FontWeight.Bold
                    )
                )
                Text(
                    text = " / $smokesGoal max",
                    style = TextStyle(
                        color = ColorProvider(Color(0xFF9CA3AF)),
                        fontSize = 12.sp
                    )
                )
            }
        }
    }

    @androidx.compose.runtime.Composable
    private fun LcarsTileSegmentedBar(progress: Float, activeColor: Color, segments: Int = 10) {
        val lit = if (progress > 0f) (progress * segments).roundToInt().coerceIn(1, segments) else 0
        Row(modifier = GlanceModifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
            for (i in 0 until segments) {
                Box(
                    modifier = GlanceModifier
                        .defaultWeight()
                        .height(7.dp)
                        .background(if (i < lit) activeColor else Color(0xFF181C26))
                ) {}
                if (i < segments - 1) {
                    Spacer(modifier = GlanceModifier.width(2.dp))
                }
            }
        }
    }
}
