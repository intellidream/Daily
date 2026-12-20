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
import androidx.glance.layout.Spacer
import androidx.glance.layout.fillMaxSize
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

        Column(
            modifier = GlanceModifier
                .fillMaxSize()
                .background(if (isLcars) Color.Black else Color.Transparent)
                .clickable(actionStartActivity<MainActivity>()),
            verticalAlignment = Alignment.CenterVertically,
            horizontalAlignment = Alignment.CenterHorizontally
        ) {
            if (isLcars) {
                Box(
                    modifier = GlanceModifier
                        .background(primaryColor)
                        .padding(horizontal = 12.dp, vertical = 3.dp),
                    contentAlignment = Alignment.Center
                ) {
                    Text(
                        text = "LCARS // MESH",
                        style = TextStyle(
                            color = ColorProvider(Color.Black),
                            fontSize = 10.sp,
                            fontWeight = FontWeight.Bold
                        )
                    )
                }
            } else {
                Text(
                    text = "ORBIT MESH",
                    style = TextStyle(
                        color = ColorProvider(primaryColor),
                        fontSize = 11.sp,
                        fontWeight = FontWeight.Bold
                    )
                )
            }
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
