package com.intellidream.daily.glance

import android.content.Context
import android.content.Intent
import android.graphics.Bitmap
import android.graphics.Canvas
import android.graphics.Paint
import android.graphics.Typeface
import android.net.Uri
import android.text.TextPaint
import android.text.TextUtils
import android.util.TypedValue
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.toArgb
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.core.content.res.ResourcesCompat
import androidx.glance.GlanceId
import androidx.glance.GlanceModifier
import androidx.glance.Image
import androidx.glance.ImageProvider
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
import com.intellidream.daily.DailyApp
import com.intellidream.daily.MainActivity
import com.intellidream.daily.R
import com.intellidream.daily.database.PoesisRepository
import com.intellidream.daily.presentation.loreen.LoreenCustomScriptStore

class DailyPoesisGlanceReceiver : GlanceAppWidgetReceiver() {
    override val glanceAppWidget: GlanceAppWidget = DailyPoesisGlanceWidget()
}

class DailyPoesisGlanceWidget : GlanceAppWidget() {
    override val sizeMode: SizeMode = SizeMode.Exact

    private fun getLoreenTypeface(context: Context): Typeface? {
        val customFile = LoreenCustomScriptStore.getActiveCustomFontFile(context)
        if (customFile != null) {
            runCatching { Typeface.createFromFile(customFile) }.getOrNull()?.let { return it }
        }
        return runCatching { ResourcesCompat.getFont(context, R.font.loreen_regular) }.getOrNull()
    }

    @androidx.compose.runtime.Composable
    private fun GlanceLoreenLine(
        context: Context,
        text: String,
        isVeiled: Boolean,
        color: Color,
        fontSizeSp: Float,
        bold: Boolean,
        maxWidthDp: Float
    ) {
        val typeface = if (isVeiled) getLoreenTypeface(context) else null
        if (!isVeiled || typeface == null) {
            Text(
                text = text,
                maxLines = if (bold) 1 else 3,
                style = TextStyle(
                    color = ColorProvider(color),
                    fontSize = fontSizeSp.sp,
                    fontWeight = if (bold) FontWeight.Bold else FontWeight.Normal
                )
            )
            return
        }
        val dm = context.resources.displayMetrics
        val paint = TextPaint(Paint.ANTI_ALIAS_FLAG or Paint.SUBPIXEL_TEXT_FLAG).apply {
            this.color = color.toArgb()
            this.textSize = TypedValue.applyDimension(TypedValue.COMPLEX_UNIT_SP, fontSizeSp, dm)
            this.typeface = typeface
        }
        val maxPx = TypedValue.applyDimension(TypedValue.COMPLEX_UNIT_DIP, maxWidthDp, dm)
        val display = if (paint.measureText(text) > maxPx) {
            TextUtils.ellipsize(text, paint, maxPx, TextUtils.TruncateAt.END).toString()
        } else text
        val w = paint.measureText(display).toInt().coerceAtLeast(2)
        val fm = paint.fontMetrics
        val h = kotlin.math.ceil((fm.descent - fm.ascent).toDouble()).toInt().coerceAtLeast(2)
        val bmp = Bitmap.createBitmap(w, h, Bitmap.Config.ARGB_8888)
        Canvas(bmp).drawText(display, 0f, -fm.ascent, paint)
        Image(
            provider = ImageProvider(bmp),
            contentDescription = text,
            modifier = GlanceModifier.width((w / dm.density).dp).height((h / dm.density).dp)
        )
    }

    override suspend fun provideGlance(context: Context, id: GlanceId) {
        val prefs = context.getSharedPreferences(PoesisRepository.PREFS_NAME, Context.MODE_PRIVATE)
        val title = prefs.getString(PoesisRepository.KEY_SNAP_TITLE, null) ?: "Begin Your Folio"
        val excerpt = prefs.getString(PoesisRepository.KEY_SNAP_EXCERPT, null) ?: "Tap to write or dictate in RO/EN."
        val entryId = prefs.getString(PoesisRepository.KEY_SNAP_ID, null)
        val kind = prefs.getString(PoesisRepository.KEY_SNAP_KIND, null) ?: "Poem"
        val stardate = prefs.getString(PoesisRepository.KEY_SNAP_STARDATE, "") ?: ""
        val count = prefs.getInt(PoesisRepository.KEY_SNAP_COUNT, 0)
        val entryVeiled = prefs.getBoolean(PoesisRepository.KEY_SNAP_VEILED, false)
        val settings = runCatching { DailyApp.instance.settingsRepository.getLatest() }.getOrNull()
        val isVeiled = entryVeiled || (settings?.isLoreenVeilActiveForWidgets == true) || (settings?.isLoreenVeilActiveForPoesis == true)

        val skin = readGlanceSkin(context)
        val isLcars = skin.isLcars
        val lcarsPalette = LcarsGlancePalette.forSkin(skin)

        val openUri = if (entryId != null) "daily://poesis?entryId=$entryId" else "daily://poesis"
        val openIntent = Intent(context, MainActivity::class.java).apply {
            action = Intent.ACTION_VIEW
            data = Uri.parse(openUri)
            flags = Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_CLEAR_TOP
        }
        val dictateIntent = Intent(context, MainActivity::class.java).apply {
            action = Intent.ACTION_VIEW
            data = Uri.parse("daily://poesis?action=dictate")
            flags = Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_CLEAR_TOP
        }

        val bgColor = if (isLcars) Color.Black else Color(0xFF0E1324)
        val accent = if (isLcars) lcarsPalette.primary else Color(0xFFC4B5FD)

        provideContent {
            Column(
                modifier = GlanceModifier
                    .fillMaxSize()
                    .appWidgetBackground()
                    .cornerRadius(18.dp)
                    .background(bgColor)
                    .clickable(actionStartActivity(openIntent))
                    .padding(14.dp)
            ) {
                Row(
                    modifier = GlanceModifier.fillMaxWidth(),
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Text(
                        text = if (isLcars) "PERSONAL LOG" else "Poesis",
                        style = TextStyle(color = ColorProvider(accent), fontSize = 11.sp, fontWeight = FontWeight.Bold)
                    )
                    Spacer(modifier = GlanceModifier.defaultWeight())
                    Text(
                        text = "MIC",
                        style = TextStyle(color = ColorProvider(Color.Black), fontSize = 10.sp, fontWeight = FontWeight.Bold),
                        modifier = GlanceModifier
                            .background(accent)
                            .cornerRadius(10.dp)
                            .clickable(actionStartActivity(dictateIntent))
                            .padding(horizontal = 8.dp, vertical = 3.dp)
                    )
                }
                Spacer(modifier = GlanceModifier.height(6.dp))
                Text(
                    text = if (isLcars && stardate.isNotBlank()) "SD $stardate" else "$kind · $count entries",
                    style = TextStyle(color = ColorProvider(Color.White.copy(alpha = 0.6f)), fontSize = 10.sp)
                )
                Spacer(modifier = GlanceModifier.height(4.dp))
                GlanceLoreenLine(context, title, isVeiled, Color.White, 14f, bold = true, maxWidthDp = 240f)
                Spacer(modifier = GlanceModifier.height(3.dp))
                GlanceLoreenLine(context, excerpt, isVeiled, Color.White.copy(alpha = 0.78f), 11.5f, bold = false, maxWidthDp = 240f)
            }
        }
    }
}
