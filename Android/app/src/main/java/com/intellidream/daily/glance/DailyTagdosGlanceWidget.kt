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
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.TextUnit
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.core.content.res.ResourcesCompat
import androidx.glance.GlanceId
import androidx.glance.GlanceModifier
import androidx.glance.GlanceTheme
import androidx.glance.Image
import androidx.glance.ImageProvider
import androidx.glance.LocalContext
import androidx.glance.LocalSize
import androidx.glance.action.Action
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
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale

data class WidgetPill(
    val id: String,
    val text: String,
    val type: String
)

data class WidgetStream(
    val id: String,
    val title: String,
    val drivingPillId: String?,
    val drivingPillText: String,
    val drivingPillType: String,
    val activePillsCount: Int,
    val reminderTime: String?,
    val pills: List<WidgetPill>
)

class DailyTagdosGlanceReceiver : GlanceAppWidgetReceiver() {
    override val glanceAppWidget: GlanceAppWidget = DailyTagdosGlanceWidget()
}

class DailyTagdosGlanceWidget : GlanceAppWidget() {

    override val sizeMode: SizeMode = SizeMode.Exact

    @Volatile
    private var loreenTypefaceCache: Typeface? = null

    @Volatile
    private var loreenTypefaceCacheKey: String? = null

    private fun getLoreenTypeface(context: Context): Typeface? {
        val customFile = com.intellidream.daily.presentation.loreen.LoreenCustomScriptStore
            .getActiveCustomFontFile(context)
        val desiredKey = customFile?.absolutePath ?: "__default__"
        if (loreenTypefaceCacheKey == desiredKey && loreenTypefaceCache != null) {
            return loreenTypefaceCache
        }
        val loaded = if (customFile != null) {
            runCatching { Typeface.createFromFile(customFile) }.getOrNull()
        } else {
            runCatching { ResourcesCompat.getFont(context, R.font.loreen_regular) }.getOrNull()
        }
        if (loaded != null) {
            loreenTypefaceCache = loaded
            loreenTypefaceCacheKey = desiredKey
            return loaded
        }
        return runCatching { ResourcesCompat.getFont(context, R.font.loreen_regular) }.getOrNull()
    }

    override suspend fun provideGlance(context: Context, id: GlanceId) {
        val app = runCatching { DailyApp.instance }.getOrNull()
        val isLoreenVeiled = runCatching {
            app?.settingsRepository?.getLatest()?.isLoreenVeilActiveForWidgets
        }.getOrNull() ?: false
        val repoStreams = app?.tagdosRepository?.streams?.value ?: emptyList()
        val hhmmFormat = SimpleDateFormat("HH:mm", Locale.getDefault())

        val streams = if (repoStreams.isNotEmpty()) {
            repoStreams.map { s ->
                val pills = s.activePills.map {
                    WidgetPill(
                        id = it.id,
                        text = it.rawText,
                        type = it.type.name.lowercase(Locale.ROOT)
                    )
                }
                val drivingPill = s.drivingPill ?: s.activePills.firstOrNull()
                val driving = drivingPill?.rawText ?: "TAG"
                val drivingType = drivingPill?.type?.name?.lowercase(Locale.ROOT) ?: "standard"
                val candidateTimes = buildList {
                    s.streamReminder?.let { add(hhmmFormat.format(Date(it))) }
                    s.clusters.forEach { c ->
                        c.reminderTime?.let { add(hhmmFormat.format(Date(it))) }
                    }
                }
                WidgetStream(
                    id = s.id,
                    title = s.displayTitle,
                    drivingPillId = drivingPill?.id,
                    drivingPillText = driving,
                    drivingPillType = drivingType,
                    activePillsCount = s.activePills.size,
                    reminderTime = candidateTimes.minOrNull(),
                    pills = pills
                )
            }
        } else {
            val s1 = WidgetStream(
                id = "",
                title = "Daily Ops",
                drivingPillId = null,
                drivingPillText = "MG",
                drivingPillType = "standard",
                activePillsCount = 8,
                reminderTime = "17:30",
                pills = listOf(
                    WidgetPill("", "MG", "standard"),
                    WidgetPill("", "GM", "standard"),
                    WidgetPill("", "TG", "standard"),
                    WidgetPill("", "FSH", "standard"),
                    WidgetPill("", "C\$T", "financial")
                )
            )
            val s2 = WidgetStream(
                id = "",
                title = "Work & Code",
                drivingPillId = null,
                drivingPillText = "WRK",
                drivingPillType = "standard",
                activePillsCount = 4,
                reminderTime = "11:00",
                pills = listOf(
                    WidgetPill("", "WRK", "standard"),
                    WidgetPill("", "PRJ", "standard"),
                    WidgetPill("", "REV", "standard"),
                    WidgetPill("", "MET", "standard")
                )
            )
            listOf(s1, s2)
        }

        val stream1 = streams.firstOrNull()
            ?: WidgetStream("", "Stream 1", null, "TAG", "standard", 0, null, emptyList())
        val stream2 = streams.getOrNull(1)
            ?: WidgetStream("", "Stream 2", null, "TAG", "standard", 0, null, emptyList())
        val totalActivePills = streams.sumOf { it.activePillsCount }
        val nextReminderFormatted = streams.mapNotNull { it.reminderTime }.minOrNull()

        val launchIntent = Intent(context, MainActivity::class.java).apply {
            action = "com.intellidream.daily.ACTION_OPEN_TAGDOS"
            data = Uri.parse("daily://tagdos")
            flags = Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_CLEAR_TOP
            putExtra(MainActivity.EXTRA_TARGET_TAB, MainActivity.TAB_TAGDOS)
        }

        provideContent {
            val size = LocalSize.current
            val skin = readGlanceSkin(context)
            val isLcars = skin.isLcars
            val badge = if (size.width >= 200.dp && size.height >= 215.dp) {
                nextReminderFormatted ?: "$totalActivePills ACTIVE"
            } else {
                stream1.reminderTime ?: "$totalActivePills"
            }
            val badgeColor = android.graphics.Color.parseColor(if (stream1.reminderTime != null || nextReminderFormatted != null) "#00E5FF" else "#CC99CC")
            GlanceTheme {
                LcarsGlanceWidgetRoot(
                    skin = skin,
                    title = "TAGDOS",
                    trailingBadge = badge,
                    trailingBadgeColorInt = badgeColor,
                    size = size,
                    launchIntent = launchIntent
                ) {
                    when {
                        size.width >= 200.dp && size.height >= 215.dp -> LargeTagdosLayout(
                            streams = streams,
                            totalActivePills = totalActivePills,
                            nextReminderFormatted = nextReminderFormatted,
                            isVeiled = isLoreenVeiled,
                            isLcars = isLcars
                        )
                        size.width >= 200.dp -> MediumTagdosLayout(
                            stream1 = stream1,
                            stream2 = stream2,
                            isVeiled = isLoreenVeiled,
                            isLcars = isLcars
                        )
                        else -> SmallTagdosLayout(
                            stream1 = stream1,
                            totalActivePills = totalActivePills,
                            isVeiled = isLoreenVeiled,
                            isLcars = isLcars
                        )
                    }
                }
            }
        }
    }

    private fun buildOpenAction(context: Context, streamId: String, pillId: String? = null): Action {
        val uriStr = when {
            streamId.isNotBlank() && !pillId.isNullOrBlank() ->
                "daily://tagdos?streamId=${Uri.encode(streamId)}&pillId=${Uri.encode(pillId)}&edit=1"
            streamId.isNotBlank() ->
                "daily://tagdos?streamId=${Uri.encode(streamId)}"
            else ->
                "daily://tagdos"
        }
        val intent = Intent(context, MainActivity::class.java).apply {
            action = "com.intellidream.daily.ACTION_TAGDOS_${streamId}_${pillId.orEmpty()}"
            data = Uri.parse(uriStr)
            flags = Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_CLEAR_TOP
            putExtra(MainActivity.EXTRA_TARGET_TAB, MainActivity.TAB_TAGDOS)
        }
        return actionStartActivity(intent)
    }

    private fun buildQuickAction(streamId: String, pillId: String, actionType: String): Action {
        return actionRunCallback<TagdosPillActionCallback>(
            actionParametersOf(
                TagdosPillActionCallback.StreamIdKey to streamId,
                TagdosPillActionCallback.PillIdKey to pillId,
                TagdosPillActionCallback.ActionKey to actionType
            )
        )
    }

    @androidx.compose.runtime.Composable
    private fun QuickActionButtons(streamId: String, pillId: String, compact: Boolean = false, isLcars: Boolean = false) {
        val boxSize = if (compact) 18.dp else 22.dp
        val outerRadius = if (isLcars) 4.dp else (if (compact) 9.dp else 11.dp)
        val innerRadius = if (isLcars) 3.dp else (if (compact) 8.dp else 10.dp)
        val fontSize = if (compact) 9.sp else 10.sp
        if (isLcars) {
            Row(verticalAlignment = Alignment.CenterVertically) {
                Box(
                    modifier = GlanceModifier.size(boxSize).background(Color(0xFF34D399)).cornerRadius(outerRadius).clickable(buildQuickAction(streamId, pillId, "done")),
                    contentAlignment = Alignment.Center
                ) {
                    Text(text = "✓", style = TextStyle(color = ColorProvider(Color.Black), fontSize = fontSize, fontWeight = FontWeight.Bold))
                }
                Spacer(modifier = GlanceModifier.width(3.dp))
                Box(
                    modifier = GlanceModifier.size(boxSize).background(Color(0xFF55CCFF)).cornerRadius(outerRadius).clickable(buildQuickAction(streamId, pillId, "recycle")),
                    contentAlignment = Alignment.Center
                ) {
                    Text(text = "↻", style = TextStyle(color = ColorProvider(Color.Black), fontSize = fontSize, fontWeight = FontWeight.Bold))
                }
            }
            return
        }
        Row(verticalAlignment = Alignment.CenterVertically) {
            Box(
                modifier = GlanceModifier
                    .size(boxSize)
                    .background(Color(0x8800E676))
                    .cornerRadius(outerRadius)
                    .padding(1.dp)
                    .clickable(buildQuickAction(streamId, pillId, "done")),
                contentAlignment = Alignment.Center
            ) {
                Box(
                    modifier = GlanceModifier
                        .fillMaxSize()
                        .background(Color(0xFF0D3026))
                        .cornerRadius(innerRadius),
                    contentAlignment = Alignment.Center
                ) {
                    Text(
                        text = "✓",
                        style = TextStyle(
                            color = ColorProvider(Color(0xFF00E676)),
                            fontSize = fontSize,
                            fontWeight = FontWeight.Bold
                        )
                    )
                }
            }
            Spacer(modifier = GlanceModifier.width(3.dp))
            Box(
                modifier = GlanceModifier
                    .size(boxSize)
                    .background(Color(0x8800E5FF))
                    .cornerRadius(outerRadius)
                    .padding(1.dp)
                    .clickable(buildQuickAction(streamId, pillId, "recycle")),
                contentAlignment = Alignment.Center
            ) {
                Box(
                    modifier = GlanceModifier
                        .fillMaxSize()
                        .background(Color(0xFF0D2B3D))
                        .cornerRadius(innerRadius),
                    contentAlignment = Alignment.Center
                ) {
                    Text(
                        text = "↻",
                        style = TextStyle(
                            color = ColorProvider(Color(0xFF00E5FF)),
                            fontSize = fontSize,
                            fontWeight = FontWeight.Bold
                        )
                    )
                }
            }
        }
    }

    @androidx.compose.runtime.Composable
    private fun GlanceLoreenText(
        text: String,
        isVeiled: Boolean,
        color: Color,
        fontSize: TextUnit,
        fontWeight: FontWeight = FontWeight.Bold,
        maxLines: Int = 1,
        maxWidthDp: Dp? = null,
        modifier: GlanceModifier = GlanceModifier
    ) {
        val context = LocalContext.current
        val typeface = if (isVeiled) getLoreenTypeface(context) else null
        if (!isVeiled || typeface == null) {
            Text(
                text = text,
                modifier = modifier,
                maxLines = maxLines,
                style = TextStyle(
                    color = ColorProvider(color),
                    fontSize = fontSize,
                    fontWeight = fontWeight
                )
            )
            return
        }

        val dm = context.resources.displayMetrics
        val textSizePx = TypedValue.applyDimension(TypedValue.COMPLEX_UNIT_SP, fontSize.value, dm)
        val paint = TextPaint(Paint.ANTI_ALIAS_FLAG or Paint.SUBPIXEL_TEXT_FLAG).apply {
            this.color = color.toArgb()
            this.textSize = textSizePx
            this.typeface = typeface
            if (fontWeight == FontWeight.Bold) {
                isFakeBoldText = true
            }
        }
        val maxPx = maxWidthDp?.let {
            TypedValue.applyDimension(TypedValue.COMPLEX_UNIT_DIP, it.value, dm)
        }
        val displayStr = if (maxPx != null && paint.measureText(text) > maxPx) {
            TextUtils.ellipsize(text, paint, maxPx, TextUtils.TruncateAt.END).toString()
        } else {
            text
        }
        val measuredW = paint.measureText(displayStr).toInt().coerceAtLeast(2)
        val fm = paint.fontMetrics
        val measuredH = kotlin.math.ceil((fm.descent - fm.ascent).toDouble()).toInt().coerceAtLeast(2)
        val bitmap = Bitmap.createBitmap(measuredW, measuredH, Bitmap.Config.ARGB_8888)
        Canvas(bitmap).drawText(displayStr, 0f, -fm.ascent, paint)
        val widthDp = (measuredW / dm.density).dp
        val heightDp = (measuredH / dm.density).dp
        Image(
            provider = ImageProvider(bitmap),
            contentDescription = text,
            modifier = modifier.width(widthDp).height(heightDp)
        )
    }

    // =========================================================================
    // MARK: - 1. SMALL LAYOUT (systemSmall: 2x2)
    // =========================================================================
    @androidx.compose.runtime.Composable
    private fun SmallTagdosLayout(
        stream1: WidgetStream,
        totalActivePills: Int,
        isVeiled: Boolean,
        isLcars: Boolean = false
    ) {
        val context = LocalContext.current
        val driving = stream1.drivingPillText
        val nextTags = stream1.pills.drop(1).take(2).joinToString(" ➔ ") { it.text }
        val pillColor = resolvePillColor(stream1.drivingPillType)

        val watermarkBitmap = if (!isLcars) WidgetVisualGraphics.createVectorIconBitmap(
            icon = WidgetIconType.CHECKLIST,
            sizePx = 120,
            colorInt = android.graphics.Color.parseColor("#A855F7"),
            opacity = 0.06f
        ) else null
        val checklistIcon = WidgetVisualGraphics.createVectorIconBitmap(
            icon = WidgetIconType.CHECKLIST,
            sizePx = 28,
            colorInt = android.graphics.Color.parseColor("#A855F7")
        )
        val starIcon = WidgetVisualGraphics.createVectorIconBitmap(
            icon = WidgetIconType.STAR_FILL,
            sizePx = 20,
            colorInt = android.graphics.Color.parseColor("#FFB800")
        )
        val chevronIcon = WidgetVisualGraphics.createVectorIconBitmap(
            icon = WidgetIconType.CHEVRON_RIGHT,
            sizePx = 20,
            colorInt = android.graphics.Color.parseColor("#00E5FF")
        )

        Box(modifier = GlanceModifier.fillMaxSize()) {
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

            Column(
                modifier = GlanceModifier.fillMaxSize().padding(
                    start = if (isLcars) 4.dp else 12.dp,
                    end = if (isLcars) 4.dp else 12.dp,
                    top = if (isLcars) 4.dp else 10.dp,
                    bottom = if (isLcars) 4.dp else 12.dp
                )
            ) {
                if (!isLcars) {
                    Row(
                        modifier = GlanceModifier.fillMaxWidth(),
                        verticalAlignment = Alignment.CenterVertically
                    ) {
                        Row(verticalAlignment = Alignment.CenterVertically) {
                            Image(provider = ImageProvider(checklistIcon), contentDescription = null, modifier = GlanceModifier.size(11.dp))
                            Spacer(modifier = GlanceModifier.width(4.dp))
                            Text(text = "Tagdos", style = TextStyle(color = ColorProvider(Color(0xFFA855F7)), fontSize = 10.sp, fontWeight = FontWeight.Bold))
                        }
                        Spacer(modifier = GlanceModifier.defaultWeight())
                        if (stream1.reminderTime != null) {
                            Box(modifier = GlanceModifier.background(Color(0x2E00E5FF)).cornerRadius(10.dp).padding(horizontal = 5.dp, vertical = 2.dp)) {
                                Text(text = stream1.reminderTime, style = TextStyle(color = ColorProvider(Color(0xFF00E5FF)), fontSize = 9.sp, fontWeight = FontWeight.Bold))
                            }
                        } else {
                            Box(modifier = GlanceModifier.background(Color(0x1AFFFFFF)).cornerRadius(10.dp).padding(horizontal = 5.dp, vertical = 2.dp)) {
                                Text(text = "$totalActivePills", style = TextStyle(color = ColorProvider(Color(0xB3FFFFFF)), fontSize = 9.sp, fontWeight = FontWeight.Bold))
                            }
                        }
                    }
                }

                Spacer(modifier = GlanceModifier.defaultWeight())

                Column {
                    Text(
                        text = "FOCUS TAG",
                        style = TextStyle(color = ColorProvider(if (isLcars) Color(0xFFFFCC99) else Color(0x73FFFFFF)), fontSize = 8.sp, fontWeight = FontWeight.Bold)
                    )
                    Spacer(modifier = GlanceModifier.height(2.dp))
                    Row(modifier = GlanceModifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                        Box(
                            modifier = GlanceModifier
                                .background(if (isLcars) pillColor else pillColor.copy(alpha = 0.15f))
                                .cornerRadius(if (isLcars) 4.dp else 10.dp)
                                .clickable(buildOpenAction(context, stream1.id, stream1.drivingPillId))
                                .padding(horizontal = 7.dp, vertical = 3.dp)
                        ) {
                            Row(verticalAlignment = Alignment.CenterVertically) {
                                GlanceLoreenText(
                                    text = driving,
                                    isVeiled = isVeiled,
                                    color = if (isLcars) Color.Black else pillColor,
                                    fontSize = 16.sp,
                                    fontWeight = FontWeight.Bold,
                                    maxWidthDp = 64.dp
                                )
                                if (!isLcars) {
                                    Spacer(modifier = GlanceModifier.width(3.dp))
                                    Image(provider = ImageProvider(starIcon), contentDescription = null, modifier = GlanceModifier.size(8.dp))
                                }
                            }
                        }

                        Spacer(modifier = GlanceModifier.defaultWeight())

                        if (stream1.id.isNotBlank() && !stream1.drivingPillId.isNullOrBlank()) {
                            QuickActionButtons(streamId = stream1.id, pillId = stream1.drivingPillId, isLcars = isLcars)
                        }
                    }

                    if (nextTags.isNotEmpty()) {
                        Spacer(modifier = GlanceModifier.height(3.dp))
                        GlanceLoreenText(
                            text = if (isVeiled) nextTags else "Next: $nextTags",
                            isVeiled = isVeiled,
                            color = Color(0xA6FFFFFF),
                            fontSize = 9.sp,
                            fontWeight = FontWeight.Medium,
                            maxWidthDp = 112.dp
                        )
                    }
                }

                Spacer(modifier = GlanceModifier.defaultWeight())

                Row(modifier = GlanceModifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                    Text(
                        text = "$totalActivePills Active",
                        style = TextStyle(color = ColorProvider(if (isLcars) Color(0xFFFFCC99) else Color(0x99FFFFFF)), fontSize = 8.5.sp, fontWeight = FontWeight.Bold)
                    )
                    Spacer(modifier = GlanceModifier.defaultWeight())
                    Image(provider = ImageProvider(chevronIcon), contentDescription = null, modifier = GlanceModifier.size(8.dp))
                }
            }
        }
    }

    // =========================================================================
    // MARK: - 2. MEDIUM LAYOUT (systemMedium: 4x2)
    // =========================================================================
    @androidx.compose.runtime.Composable
    private fun MediumTagdosLayout(
        stream1: WidgetStream,
        stream2: WidgetStream,
        isVeiled: Boolean,
        isLcars: Boolean = false
    ) {
        val context = LocalContext.current
        val pillColor = resolvePillColor(stream1.drivingPillType)
        val checklistIcon = WidgetVisualGraphics.createVectorIconBitmap(
            icon = WidgetIconType.CHECKLIST,
            sizePx = 28,
            colorInt = android.graphics.Color.parseColor("#A855F7")
        )
        val bellIcon = WidgetVisualGraphics.createVectorIconBitmap(
            icon = WidgetIconType.BELL,
            sizePx = 20,
            colorInt = android.graphics.Color.parseColor("#00E5FF")
        )

        Row(
            modifier = GlanceModifier.fillMaxSize().padding(12.dp),
            verticalAlignment = Alignment.CenterVertically
        ) {
            Column(
                modifier = GlanceModifier.width(100.dp).fillMaxHeight()
            ) {
                if (!isLcars) {
                    Row(verticalAlignment = Alignment.CenterVertically) {
                        Image(provider = ImageProvider(checklistIcon), contentDescription = null, modifier = GlanceModifier.size(11.dp))
                        Spacer(modifier = GlanceModifier.width(4.dp))
                        Text(text = "Tagdos", style = TextStyle(color = ColorProvider(Color(0xFFA855F7)), fontSize = 10.sp, fontWeight = FontWeight.Bold))
                    }
                    Spacer(modifier = GlanceModifier.height(4.dp))
                }

                Box(
                    modifier = GlanceModifier
                        .background(if (isLcars) pillColor else pillColor.copy(alpha = 0.14f))
                        .cornerRadius(if (isLcars) 4.dp else 10.dp)
                        .clickable(buildOpenAction(context, stream1.id, stream1.drivingPillId))
                        .padding(horizontal = 8.dp, vertical = 4.dp)
                ) {
                    Column {
                        GlanceLoreenText(
                            text = stream1.drivingPillText,
                            isVeiled = isVeiled,
                            color = if (isLcars) Color.Black else pillColor,
                            fontSize = 16.sp,
                            fontWeight = FontWeight.Bold,
                            maxWidthDp = 82.dp
                        )
                        GlanceLoreenText(
                            text = stream1.title,
                            isVeiled = isVeiled,
                            color = if (isLcars) Color(0xCC000000) else Color(0x8CFFFFFF),
                            fontSize = 8.5.sp,
                            fontWeight = FontWeight.Medium,
                            maxWidthDp = 82.dp
                        )
                    }
                }

                Spacer(modifier = GlanceModifier.defaultWeight())

                Row(verticalAlignment = Alignment.CenterVertically) {
                    if (stream1.id.isNotBlank() && !stream1.drivingPillId.isNullOrBlank()) {
                        QuickActionButtons(streamId = stream1.id, pillId = stream1.drivingPillId, compact = true, isLcars = isLcars)
                    }
                    if (stream1.reminderTime != null) {
                        Spacer(modifier = GlanceModifier.width(4.dp))
                        Box(
                            modifier = GlanceModifier
                                .background(Color(0x2900E5FF))
                                .cornerRadius(10.dp)
                                .padding(horizontal = 5.dp, vertical = 2.dp)
                        ) {
                            Row(verticalAlignment = Alignment.CenterVertically) {
                                Image(
                                    provider = ImageProvider(bellIcon),
                                    contentDescription = null,
                                    modifier = GlanceModifier.size(7.dp)
                                )
                                Spacer(modifier = GlanceModifier.width(2.dp))
                                Text(
                                    text = stream1.reminderTime,
                                    style = TextStyle(
                                        color = ColorProvider(Color(0xFF00E5FF)),
                                        fontSize = 8.sp,
                                        fontWeight = FontWeight.Bold
                                    )
                                )
                            }
                        }
                    }
                }
            }

            Spacer(modifier = GlanceModifier.width(8.dp))

            Box(modifier = GlanceModifier.width(1.dp).fillMaxHeight().background(Color(0x1FFFFFFF))) {}

            Spacer(modifier = GlanceModifier.width(10.dp))

            Column(
                modifier = GlanceModifier.defaultWeight().fillMaxHeight()
            ) {
                StreamRow(stream1, isVeiled = isVeiled, isLcars = isLcars)
                Spacer(modifier = GlanceModifier.height(6.dp))
                StreamRow(stream2, isVeiled = isVeiled, isLcars = isLcars)
            }
        }
    }

    // =========================================================================
    // MARK: - 3. LARGE LAYOUT (systemLarge: 4x4)
    // =========================================================================
    @androidx.compose.runtime.Composable
    private fun LargeTagdosLayout(
        streams: List<WidgetStream>,
        totalActivePills: Int,
        nextReminderFormatted: String?,
        isVeiled: Boolean,
        isLcars: Boolean = false
    ) {
        val checklistIcon = WidgetVisualGraphics.createVectorIconBitmap(
            icon = WidgetIconType.CHECKLIST,
            sizePx = 36,
            colorInt = android.graphics.Color.parseColor("#A855F7")
        )
        val bellIcon = WidgetVisualGraphics.createVectorIconBitmap(
            icon = WidgetIconType.BELL,
            sizePx = 20,
            colorInt = android.graphics.Color.parseColor("#FFB800")
        )
        val arrowCircleIcon = WidgetVisualGraphics.createVectorIconBitmap(
            icon = WidgetIconType.ARROW_UP_RIGHT_CIRCLE,
            sizePx = 24,
            colorInt = android.graphics.Color.parseColor("#00E5FF")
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
                        Image(provider = ImageProvider(checklistIcon), contentDescription = null, modifier = GlanceModifier.size(13.dp))
                        Spacer(modifier = GlanceModifier.width(6.dp))
                        Text(text = "Tagdos & Notes", style = TextStyle(color = ColorProvider(Color(0xFFA855F7)), fontSize = 11.sp, fontWeight = FontWeight.Bold))
                    }
                    Spacer(modifier = GlanceModifier.defaultWeight())
                    Box(modifier = GlanceModifier.background(Color(0x2900E5FF)).cornerRadius(12.dp).padding(horizontal = 6.dp, vertical = 2.5.dp)) {
                        Text(text = "$totalActivePills Active Tags", style = TextStyle(color = ColorProvider(Color(0xFF00E5FF)), fontSize = 9.sp, fontWeight = FontWeight.Bold))
                    }
                    if (nextReminderFormatted != null) {
                        Spacer(modifier = GlanceModifier.width(6.dp))
                        Box(modifier = GlanceModifier.background(Color(0x29FFB800)).cornerRadius(12.dp).padding(horizontal = 5.dp, vertical = 2.5.dp)) {
                            Row(verticalAlignment = Alignment.CenterVertically) {
                                Image(provider = ImageProvider(bellIcon), contentDescription = null, modifier = GlanceModifier.size(7.dp))
                                Spacer(modifier = GlanceModifier.width(2.dp))
                                Text(text = nextReminderFormatted, style = TextStyle(color = ColorProvider(Color(0xFFFFB800)), fontSize = 9.sp, fontWeight = FontWeight.Bold))
                            }
                        }
                    }
                }
                Spacer(modifier = GlanceModifier.height(8.dp))
                Box(modifier = GlanceModifier.fillMaxWidth().height(1.dp).background(Color(0x1FFFFFFF))) {}
                Spacer(modifier = GlanceModifier.height(8.dp))
            }

            Column(modifier = GlanceModifier.fillMaxWidth()) {
                for (stream in streams.take(5)) {
                    Box(
                        modifier = GlanceModifier.fillMaxWidth()
                            .padding(bottom = 5.dp)
                            .then(if (isLcars) GlanceModifier.background(Color(0xFF0B0E16)).cornerRadius(4.dp).padding(6.dp) else GlanceModifier)
                    ) {
                        StreamRow(stream, isVeiled = isVeiled, isLcars = isLcars)
                    }
                }
            }

            Spacer(modifier = GlanceModifier.defaultWeight())

            Row(
                modifier = GlanceModifier.fillMaxWidth(),
                verticalAlignment = Alignment.CenterVertically
            ) {
                Text(
                    text = "Tap any tag to edit · ✓ Done · ↻ Recycle",
                    style = TextStyle(
                        color = ColorProvider(Color(0x73FFFFFF)),
                        fontSize = 8.5.sp,
                        fontWeight = FontWeight.Medium
                    )
                )
                Spacer(modifier = GlanceModifier.defaultWeight())
                Image(
                    provider = ImageProvider(arrowCircleIcon),
                    contentDescription = null,
                    modifier = GlanceModifier.size(10.dp)
                )
            }
        }
    }

    @androidx.compose.runtime.Composable
    private fun StreamRow(stream: WidgetStream, isVeiled: Boolean, isLcars: Boolean = false) {
        val context = LocalContext.current
        Column(modifier = GlanceModifier.fillMaxWidth()) {
            Row(
                modifier = GlanceModifier.fillMaxWidth(),
                verticalAlignment = Alignment.CenterVertically
            ) {
                GlanceLoreenText(
                    text = stream.title,
                    isVeiled = isVeiled,
                    color = Color(0xB3FFFFFF),
                    fontSize = 9.sp,
                    fontWeight = FontWeight.Bold,
                    maxLines = 1,
                    maxWidthDp = 120.dp,
                    modifier = GlanceModifier.defaultWeight().clickable(buildOpenAction(context, stream.id, null))
                )
                if (stream.reminderTime != null) {
                    Box(modifier = GlanceModifier.padding(start = 4.dp)) {
                        Text(
                            text = stream.reminderTime,
                            style = TextStyle(
                                color = ColorProvider(Color(0xFF00E5FF)),
                                fontSize = 8.sp,
                                fontWeight = FontWeight.Medium
                            )
                        )
                    }
                }
            }

            Spacer(modifier = GlanceModifier.height(2.5.dp))

            Row(modifier = GlanceModifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                Row(
                    modifier = GlanceModifier.defaultWeight(),
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    val visible = stream.pills.take(4)
                    for (pill in visible) {
                        val color = resolvePillColor(pill.type)
                        Box(modifier = GlanceModifier.padding(end = 3.5.dp)) {
                            Box(
                                modifier = GlanceModifier
                                    .background(if (isLcars) color else color.copy(alpha = 0.14f))
                                    .cornerRadius(if (isLcars) 3.dp else 8.dp)
                                    .clickable(buildOpenAction(context, stream.id, pill.id))
                                    .padding(horizontal = 4.5.dp, vertical = 2.dp)
                            ) {
                                GlanceLoreenText(
                                    text = pill.text,
                                    isVeiled = isVeiled,
                                    color = if (isLcars) Color.Black else color,
                                    fontSize = 8.5.sp,
                                    fontWeight = FontWeight.Bold,
                                    maxWidthDp = 42.dp
                                )
                            }
                        }
                    }
                    if (stream.activePillsCount > 4) {
                        Text(
                            text = "+${stream.activePillsCount - 4}",
                            style = TextStyle(
                                color = ColorProvider(Color(0x66FFFFFF)),
                                fontSize = 7.5.sp,
                                fontWeight = FontWeight.Bold
                            )
                        )
                    }
                }
                if (stream.id.isNotBlank() && !stream.drivingPillId.isNullOrBlank()) {
                    Box(modifier = GlanceModifier.padding(start = 4.dp)) {
                        QuickActionButtons(streamId = stream.id, pillId = stream.drivingPillId, compact = true, isLcars = isLcars)
                    }
                }
            }
        }
    }

    private fun resolvePillColor(type: String?): Color {
        return when (type) {
            "financial" -> Color(0xFF00E676)
            "urgent" -> Color(0xFFFF2D55)
            "temporalmetrics", "temporalormetric" -> Color(0xFFFFB800)
            else -> Color(0xFF00E5FF)
        }
    }
}
