package com.intellidream.daily.wearos.presentation.tile

import android.content.Context
import androidx.compose.runtime.Composable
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

class ConstellationTileService : GlanceTileService() {
    @Composable
    override fun Content() {
        val context = LocalContext.current
        val prefs = context.getSharedPreferences(WatchSessionManager.PREFS_NAME, Context.MODE_PRIVATE)
        val onlineCount = runCatching { prefs.getInt("constellation_online_count", 0) }.getOrDefault(0)
        val skinKey = runCatching { prefs.getString(WatchSessionManager.KEY_UI_SKIN, null) }.getOrNull()
        val isLcars = skinKey == "lcars_classic" || skinKey == "lcars_picard"
        val primaryColor = when (skinKey) {
            "lcars_classic" -> Color(0xFFFF9900)
            "lcars_picard" -> Color(0xFF55CCFF)
            else -> Color(0xFF00E5FF)
        }
        val secondaryColor = if (skinKey == "lcars_picard") Color(0xFFF5A623) else Color(0xFFFFCC99)
        val infoColor = if (skinKey == "lcars_picard") Color(0xFF88E0FF) else Color(0xFF99CCFF)

        if (isLcars) {
            val activeSegs = onlineCount.coerceIn(0, 6)
            Column(
                modifier = GlanceModifier
                    .fillMaxSize()
                    .background(Color.Black)
                    .padding(horizontal = 20.dp, vertical = 14.dp)
                    .clickable(actionStartActivity<MainActivity>()),
                verticalAlignment = Alignment.CenterVertically,
                horizontalAlignment = Alignment.CenterHorizontally
            ) {
                Row(
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalAlignment = Alignment.CenterHorizontally
                ) {
                    Box(modifier = GlanceModifier.width(10.dp).height(14.dp).background(secondaryColor)) {}
                    Spacer(modifier = GlanceModifier.width(3.dp))
                    Box(
                        modifier = GlanceModifier
                            .background(primaryColor)
                            .padding(horizontal = 10.dp, vertical = 2.dp),
                        contentAlignment = Alignment.Center
                    ) {
                        Text(
                            text = "ORBIT MESH",
                            style = TextStyle(color = ColorProvider(Color.Black), fontSize = 9.5.sp, fontWeight = FontWeight.Bold)
                        )
                    }
                    Spacer(modifier = GlanceModifier.width(3.dp))
                    Box(modifier = GlanceModifier.width(10.dp).height(14.dp).background(infoColor)) {}
                }

                Spacer(modifier = GlanceModifier.height(8.dp))

                Text(
                    text = "$onlineCount",
                    style = TextStyle(color = ColorProvider(Color.White), fontSize = 32.sp, fontWeight = FontWeight.Bold)
                )
                Text(
                    text = if (onlineCount == 1) "DEVICE LIVE" else "DEVICES LIVE",
                    style = TextStyle(color = ColorProvider(secondaryColor), fontSize = 9.5.sp, fontWeight = FontWeight.Bold)
                )

                Spacer(modifier = GlanceModifier.height(8.dp))

                // Segmented 6-node status bar
                Row(modifier = GlanceModifier.fillMaxWidth().padding(horizontal = 10.dp)) {
                    for (i in 0 until 6) {
                        Box(
                            modifier = GlanceModifier
                                .defaultWeight()
                                .height(6.dp)
                                .background(if (i < activeSegs) Color(0xFF34D399) else Color(0xFF181C26))
                        ) {}
                        if (i < 5) Spacer(modifier = GlanceModifier.width(2.5.dp))
                    }
                }

                Spacer(modifier = GlanceModifier.height(10.dp))

                Box(
                    modifier = GlanceModifier
                        .background(primaryColor)
                        .padding(horizontal = 14.dp, vertical = 4.dp),
                    contentAlignment = Alignment.Center
                ) {
                    Text(
                        text = "OPEN DECK",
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
                text = "ORBIT MESH",
                style = TextStyle(
                    color = ColorProvider(primaryColor),
                    fontSize = 11.sp,
                    fontWeight = FontWeight.Bold
                )
            )
            Spacer(modifier = GlanceModifier.height(6.dp))
            Text(
                text = "$onlineCount",
                style = TextStyle(
                    color = ColorProvider(Color.White),
                    fontSize = 30.sp,
                    fontWeight = FontWeight.Bold
                )
            )
            Text(
                text = if (onlineCount == 1) "device live" else "devices live",
                style = TextStyle(
                    color = ColorProvider(Color(0xFF9CA3AF)),
                    fontSize = 11.sp
                )
            )
            Spacer(modifier = GlanceModifier.height(8.dp))
            Text(
                text = "Tap to open Deck",
                style = TextStyle(
                    color = ColorProvider(primaryColor),
                    fontSize = 11.sp,
                    fontWeight = FontWeight.Bold
                )
            )
        }
    }
}
