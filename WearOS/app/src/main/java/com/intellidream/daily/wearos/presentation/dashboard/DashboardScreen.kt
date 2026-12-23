package com.intellidream.daily.wearos.presentation.dashboard

import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.AutoAwesome
import androidx.compose.material.icons.filled.Bolt
import androidx.compose.material.icons.filled.ChevronRight
import androidx.compose.material.icons.filled.Devices
import androidx.compose.material.icons.filled.Favorite
import androidx.compose.material.icons.filled.FormatListBulleted
import androidx.compose.material.icons.filled.LocalFireDepartment
import androidx.compose.material.icons.filled.Public
import androidx.compose.material.icons.filled.Terminal
import androidx.compose.material.icons.filled.WaterDrop
import androidx.compose.runtime.Composable
import androidx.compose.runtime.Immutable
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.remember
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalView
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.wear.compose.material.Icon
import androidx.wear.compose.material.Text
import com.google.android.horologist.annotations.ExperimentalHorologistApi
import com.google.android.horologist.compose.layout.ScalingLazyColumn
import com.google.android.horologist.compose.layout.ScalingLazyColumnState
import com.google.android.horologist.compose.layout.ScreenScaffold
import com.google.android.horologist.compose.layout.rememberResponsiveColumnState
import com.intellidream.daily.wearos.data.WatchConstellationRepository
import com.intellidream.daily.wearos.data.WatchPositronRepository
import com.intellidream.daily.wearos.data.WatchPulseRepository
import com.intellidream.daily.wearos.data.WatchSessionManager
import com.intellidream.daily.wearos.data.WatchSmartLedgerRepository
import com.intellidream.daily.wearos.data.WatchTagdosRepository
import com.intellidream.daily.wearos.data.WearOrbitDeviceUi
import com.intellidream.daily.wearos.presentation.constellation.platformIcon
import com.intellidream.daily.wearos.presentation.theme.DailyWearColors
import com.intellidream.daily.wearos.presentation.theme.LocalWearSkin
import com.intellidream.daily.wearos.presentation.theme.WearLcarsHeaderPill
import com.intellidream.daily.wearos.util.SoundAndHapticFeedback
import java.text.SimpleDateFormat
import java.util.Calendar
import java.util.Date
import java.util.Locale
import kotlin.math.PI
import kotlin.math.roundToInt
import kotlin.math.sin

@Immutable
private data class BubblesDashSummary(
    val waterMl: Int,
    val coffeeMl: Int,
    val totalMl: Int,
    val pct: Int,
    val waterProg: Float,
    val coffeeProg: Float
)

@Immutable
private data class SmokesDashSummary(
    val cigCount: Int,
    val heatCount: Int,
    val total: Int,
    val remainingProg: Float,
    val ringColor: Color,
    val cravingText: String,
    val cravingColor: Color
)

@Immutable
private data class TagdosDashSummary(
    val activeCount: Int,
    val drivingCode: String?,
    val drivingText: String?,
    val drivingColor: Color
)

@Immutable
private data class PulseDashSummary(
    val scoreText: String,
    val scoreLabel: String,
    val readinessColor: Color,
    val stressText: String,
    val stressColor: Color,
    val durationText: String,
    val stepsText: String
)

@Immutable
private data class OrbitDashSummary(
    val temp: Int,
    val condition: String,
    val timeOfDay: String
)

@OptIn(ExperimentalHorologistApi::class)
@Composable
fun DashboardScreen(
    sessionManager: WatchSessionManager,
    isPageActive: Boolean = true,
    onNavigateToPage: (Int) -> Unit,
    onOpenConstellationTarget: (WearOrbitDeviceUi) -> Unit
) {
    val context = LocalContext.current
    val view = LocalView.current
    val skin = LocalWearSkin.current
    val headerTitle = remember(skin.isLcars) { if (skin.isLcars) "DAYONE // CMD" else "DayOne" }
    val dashCardShape = remember(skin.isLcars, skin.cardShape) { if (skin.isLcars) skin.cardShape else RoundedCornerShape(14.dp) }
    val bubblesBg = remember(skin.isLcars, skin.surface) { if (skin.isLcars) skin.surface else Color(0xFF0D1B2A) }
    val bubblesBorder = remember(skin.isLcars, skin.primary) { if (skin.isLcars) skin.primary else Color(0x3838BDF8) }
    val smokesBorder = remember(skin.isLcars, skin.alert) { if (skin.isLcars) skin.alert else Color(0x38FF453A) }
    val meshBorder = remember(skin.isLcars, skin.highlight) { if (skin.isLcars) skin.highlight else Color(0x4200E5FF) }
    val tagdosBg = remember(skin.isLcars, skin.surface) { if (skin.isLcars) skin.surface else Color(0xFF141820) }
    val tagdosBorder = remember(skin.isLcars, skin.accent) { if (skin.isLcars) skin.accent else Color(0x2900E5FF) }
    val pulseBorder = remember(skin.isLcars, skin.secondary) { if (skin.isLcars) skin.secondary else Color(0x2EFF2D55) }
    val orbitBorder = remember(skin.isLcars, skin.info) { if (skin.isLcars) skin.info else Color(0x2E10B981) }
    val columnState = rememberResponsiveColumnState(
        rotaryMode = ScalingLazyColumnState.RotaryMode.Scroll
    )

    val tagdosRepo = remember { WatchTagdosRepository.getInstance(context) }
    val pulseRepo = remember { WatchPulseRepository.getInstance(context) }
    val ledgerRepo = remember { WatchSmartLedgerRepository.getInstance(context) }
    val constellationRepo = remember { WatchConstellationRepository.getInstance(context) }

    val refreshTrigger by sessionManager.dataRefreshTrigger.collectAsState()
    val waterGoal by sessionManager.bubblesGoal.collectAsState()
    val smokesGoal by sessionManager.smokesGoal.collectAsState()
    val streams by tagdosRepo.streams.collectAsState()
    val pulseSnap by pulseRepo.snapshot.collectAsState()
    val ledgerParsed by ledgerRepo.parsed.collectAsState()
    val lastControlled by constellationRepo.lastControlledDevice.collectAsState()
    val cachedDevices by constellationRepo.devices.collectAsState()

    val localDateFormat = remember { SimpleDateFormat("yyyy-MM-dd", Locale.getDefault()) }
    val todayDateStr = remember(refreshTrigger) { localDateFormat.format(Date()) }

    val bubblesSummary = remember(refreshTrigger, waterGoal, todayDateStr) {
        val logs = sessionManager.getBubblesLogs(todayDateStr)
            ?: sessionManager.cachedBubblesLogs
            ?: emptyList()
        var w = 0
        var c = 0
        for (l in logs) {
            if (l.isCoffeeDrink) c += l.value.toInt() else w += l.value.toInt()
        }
        val tot = w + c
        val goal = maxOf(1, waterGoal)
        val pct = ((tot.toDouble() / goal.toDouble()) * 100.0).roundToInt()
        val wProg = (w.toFloat() / goal.toFloat()).coerceIn(0f, 1f)
        val cProg = (c.toFloat() / goal.toFloat()).coerceIn(0f, (1f - wProg).coerceAtLeast(0f))
        BubblesDashSummary(w, c, tot, pct, wProg, cProg)
    }

    val smokesSummary = remember(refreshTrigger, smokesGoal, todayDateStr) {
        val logs = sessionManager.getSmokesLogs(todayDateStr)
            ?: sessionManager.cachedSmokesLogs
            ?: emptyList()
        var cig = 0
        var heat = 0
        for (l in logs) {
            val qty = maxOf(1, l.value.toInt())
            if (l.isHeatedSmoke) heat += qty else cig += qty
        }
        val tot = cig + heat
        val goal = maxOf(1, smokesGoal)
        val remaining = maxOf(0, goal - tot)
        val prog = (remaining.toFloat() / goal.toFloat()).coerceIn(0f, 1f)
        val ratio = tot.toFloat() / goal.toFloat()
        val rColor = when {
            tot > goal -> DailyWearColors.SmokeRed
            ratio <= 0.6f -> DailyWearColors.SmokeGreen
            ratio <= 1.0f -> Color(0xFFEAB308)
            else -> DailyWearColors.SmokeRed
        }
        val craving = sessionManager.getFormattedTimeSinceLastSmoke()
        val isWarn = sessionManager.isCravingWarning()
        val cColor = when {
            isWarn -> DailyWearColors.CoffeeOrange
            craving.contains("Smoke-Free") -> Color(0xFF10B981)
            craving.contains("h") && !craving.startsWith("0h") -> Color(0xFF10B981)
            else -> Color(0xFFEAB308)
        }
        SmokesDashSummary(cig, heat, tot, prog, rColor, craving, cColor)
    }

    val resolvedLastDevice = remember(lastControlled, cachedDevices) {
        val last = lastControlled
        if (last != null) {
            cachedDevices.firstOrNull { it.deviceKey == last.deviceKey }
                ?: WearOrbitDeviceUi(
                    deviceKey = last.deviceKey,
                    displayName = last.displayName,
                    platform = last.platform,
                    subtitle = "Tap to control",
                    batteryLabel = null,
                    isLowBattery = false,
                    loreenVeil = false,
                    isLocal = false,
                    isOnline = false
                )
        } else {
            cachedDevices.firstOrNull { !it.isLocal }
        }
    }

    val tagdosSummary = remember(streams) {
        val activeCount = streams.sumOf { it.activePills.size }
        var code: String? = null
        var pill: String? = null
        var color = Color(0xFF00E5FF)
        for (s in streams) {
            val d = s.drivingPill
            if (d != null) {
                code = s.streamShortCode
                pill = d.rawText
                color = s.streamColor
                break
            }
        }
        TagdosDashSummary(activeCount, code, pill, color)
    }

    val pulseSummary = remember(pulseSnap) {
        val hasEff = pulseSnap.hasSleepData || pulseSnap.readinessScore != null
        val effScore = pulseSnap.readinessScore ?: pulseSnap.sleepScore
        val scoreText = if (hasEff) "$effScore" else "--"
        val scoreLabel = if (pulseSnap.readinessScore != null) "Ready" else "Sleep"
        val rColor = when {
            !hasEff -> Color.White.copy(alpha = 0.6f)
            effScore >= 85 -> Color(0xFF34C759)
            effScore >= 70 -> Color(0xFF00C7BE)
            effScore >= 55 -> Color(0xFFFBBF24)
            else -> Color(0xFFF87171)
        }
        val sText = if (pulseSnap.hasStressData) "Stress ${pulseSnap.stressScore}" else "Stress --"
        val sColor = when {
            !pulseSnap.hasStressData -> Color(0xFF38BDF8)
            pulseSnap.stressScore <= 25 -> Color(0xFF00E5FF)
            pulseSnap.stressScore <= 50 -> Color(0xFF34D399)
            pulseSnap.stressScore <= 75 -> Color(0xFFFBBF24)
            else -> Color(0xFFF87171)
        }
        PulseDashSummary(
            scoreText = scoreText,
            scoreLabel = scoreLabel,
            readinessColor = rColor,
            stressText = sText,
            stressColor = sColor,
            durationText = pulseSnap.sleepDurationFormatted,
            stepsText = pulseSnap.stepsText
        )
    }

    val hour = remember(refreshTrigger) { Calendar.getInstance().get(Calendar.HOUR_OF_DAY) }
    val orbitSummary = remember(hour) {
        val high = 21
        val low = 11
        val radians = ((hour - 6) / 24.0) * 2.0 * PI
        val tempFraction = (sin(radians - PI / 2.0) + 1.0) / 2.0
        val current = low + ((high - low) * tempFraction).roundToInt()
        val cond = when {
            hour in 6..10 -> "Clear"
            hour in 11..15 -> "Partly sunny"
            hour in 16..19 -> "Dusk"
            else -> "Clear"
        }
        val tod = when {
            hour < 12 -> "Morning"
            hour < 18 -> "Afternoon"
            else -> "Evening"
        }
        OrbitDashSummary(current, cond, tod)
    }

    ScreenScaffold(scrollState = columnState) {
        ScalingLazyColumn(
            columnState = columnState,
            modifier = Modifier.fillMaxSize()
        ) {
            // Header
            item(key = "header") {
                if (skin.isLcars) {
                    WearLcarsHeaderPill(
                        title = headerTitle,
                        accent = skin.primary,
                        code = orbitSummary.timeOfDay.uppercase()
                    )
                } else {
                    Row(
                        modifier = Modifier
                            .fillMaxWidth(0.92f)
                            .padding(top = 2.dp, bottom = 2.dp),
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.SpaceBetween
                    ) {
                        Row(verticalAlignment = Alignment.CenterVertically) {
                            Icon(
                                imageVector = Icons.Filled.AutoAwesome,
                                contentDescription = null,
                                tint = Color(0xFF00E5FF),
                                modifier = Modifier.size(14.dp)
                            )
                            Spacer(Modifier.width(4.dp))
                            Text(
                                text = headerTitle,
                                fontFamily = skin.titleFont,
                                fontSize = 15.sp,
                                fontWeight = FontWeight.Bold,
                                color = Color.White,
                                maxLines = 1,
                                softWrap = false
                            )
                        }
                        Text(
                            text = orbitSummary.timeOfDay,
                            fontFamily = skin.titleFont,
                            fontSize = 10.sp,
                            fontWeight = FontWeight.Medium,
                            color = Color.White.copy(alpha = 0.55f),
                            maxLines = 1,
                            softWrap = false
                        )
                    }
                }
            }

            // 1. Bubbles At-a-Glance + Quick Add (+150 ml Water)
            item(key = "bubbles") {
                Row(
                    modifier = Modifier
                        .fillMaxWidth(0.94f)
                        .clip(dashCardShape)
                        .background(bubblesBg)
                        .border(1.dp, bubblesBorder, dashCardShape)
                        .padding(horizontal = 9.dp, vertical = 8.dp),
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(6.dp)
                ) {
                    Row(
                        modifier = Modifier
                            .weight(1f)
                            .clickable {
                                SoundAndHapticFeedback.playClick(context, view)
                                onNavigateToPage(1)
                            },
                        verticalAlignment = Alignment.CenterVertically
                    ) {
                        Box(
                            modifier = Modifier.size(30.dp),
                            contentAlignment = Alignment.Center
                        ) {
                            Canvas(modifier = Modifier.fillMaxSize()) {
                                val sw = 3.5.dp.toPx()
                                val half = sw / 2f
                                val arcSize = Size(size.width - sw, size.height - sw)
                                val topLeft = Offset(half, half)
                                drawArc(
                                    color = Color.White.copy(alpha = 0.12f),
                                    startAngle = -90f,
                                    sweepAngle = 360f,
                                    useCenter = false,
                                    topLeft = topLeft,
                                    size = arcSize,
                                    style = Stroke(width = sw, cap = StrokeCap.Round)
                                )
                                val wSweep = bubblesSummary.waterProg * 360f
                                if (wSweep > 0f) {
                                    drawArc(
                                        color = DailyWearColors.WaterCyan,
                                        startAngle = -90f,
                                        sweepAngle = wSweep,
                                        useCenter = false,
                                        topLeft = topLeft,
                                        size = arcSize,
                                        style = Stroke(width = sw, cap = StrokeCap.Round)
                                    )
                                }
                                val cSweep = bubblesSummary.coffeeProg * 360f
                                if (cSweep > 0f) {
                                    drawArc(
                                        color = DailyWearColors.CoffeeOrange,
                                        startAngle = -90f + wSweep,
                                        sweepAngle = cSweep,
                                        useCenter = false,
                                        topLeft = topLeft,
                                        size = arcSize,
                                        style = Stroke(width = sw, cap = StrokeCap.Round)
                                    )
                                }
                            }
                            Icon(
                                imageVector = Icons.Filled.WaterDrop,
                                contentDescription = null,
                                tint = DailyWearColors.WaterCyan,
                                modifier = Modifier.size(11.dp)
                            )
                        }

                        Spacer(Modifier.width(7.dp))

                        Column {
                            Text(
                                text = "BUBBLES",
                                fontSize = 8.sp,
                                fontWeight = FontWeight.Bold,
                                color = Color(0xFF38BDF8),
                                letterSpacing = 0.5.sp,
                                maxLines = 1,
                                softWrap = false
                            )
                            Text(
                                text = "${bubblesSummary.totalMl} ml",
                                fontSize = 14.sp,
                                fontWeight = FontWeight.Bold,
                                color = Color.White,
                                maxLines = 1,
                                softWrap = false
                            )
                            Text(
                                text = "/ $waterGoal ml · ${bubblesSummary.pct}%",
                                fontSize = 9.sp,
                                color = Color.White.copy(alpha = 0.6f),
                                maxLines = 1,
                                overflow = TextOverflow.Ellipsis
                            )
                        }
                    }

                    Box(
                        modifier = Modifier
                            .height(34.dp)
                            .clip(RoundedCornerShape(10.dp))
                            .background(Color(0x3338BDF8))
                            .border(1.dp, Color(0x5938BDF8), RoundedCornerShape(10.dp))
                            .clickable {
                                SoundAndHapticFeedback.playLogAdded(context, view)
                                sessionManager.logWater(150, "Small Water", 0)
                            }
                            .padding(horizontal = 9.dp),
                        contentAlignment = Alignment.Center
                    ) {
                        Row(verticalAlignment = Alignment.CenterVertically) {
                            Icon(
                                imageVector = Icons.Filled.WaterDrop,
                                contentDescription = null,
                                tint = Color(0xFF38BDF8),
                                modifier = Modifier.size(11.dp)
                            )
                            Spacer(Modifier.width(2.dp))
                            Text(
                                text = "+150",
                                fontSize = 10.5.sp,
                                fontWeight = FontWeight.Bold,
                                color = Color(0xFF38BDF8),
                                maxLines = 1,
                                softWrap = false
                            )
                        }
                    }
                }
            }

            // 2. Smokes At-a-Glance + Quick Add (+1 Cig / +1 Heat)
            item(key = "smokes") {
                Column(
                    modifier = Modifier
                        .fillMaxWidth(0.94f)
                        .clip(RoundedCornerShape(14.dp))
                        .background(Color(0xFF1C1418))
                        .border(1.dp, Color(0x38FF453A), RoundedCornerShape(14.dp))
                        .padding(horizontal = 9.dp, vertical = 8.dp)
                ) {
                    Row(
                        modifier = Modifier
                            .fillMaxWidth()
                            .clickable {
                                SoundAndHapticFeedback.playClick(context, view)
                                onNavigateToPage(2)
                            },
                        verticalAlignment = Alignment.CenterVertically
                    ) {
                        Box(
                            modifier = Modifier.size(30.dp),
                            contentAlignment = Alignment.Center
                        ) {
                            Canvas(modifier = Modifier.fillMaxSize()) {
                                val sw = 3.5.dp.toPx()
                                val half = sw / 2f
                                val arcSize = Size(size.width - sw, size.height - sw)
                                val topLeft = Offset(half, half)
                                drawArc(
                                    color = Color.White.copy(alpha = 0.12f),
                                    startAngle = -90f,
                                    sweepAngle = 360f,
                                    useCenter = false,
                                    topLeft = topLeft,
                                    size = arcSize,
                                    style = Stroke(width = sw, cap = StrokeCap.Round)
                                )
                                val sweep = smokesSummary.remainingProg * 360f
                                if (sweep > 0f) {
                                    drawArc(
                                        color = smokesSummary.ringColor,
                                        startAngle = -90f,
                                        sweepAngle = sweep,
                                        useCenter = false,
                                        topLeft = topLeft,
                                        size = arcSize,
                                        style = Stroke(width = sw, cap = StrokeCap.Round)
                                    )
                                }
                            }
                            Icon(
                                imageVector = Icons.Filled.LocalFireDepartment,
                                contentDescription = null,
                                tint = DailyWearColors.SmokeRed,
                                modifier = Modifier.size(11.dp)
                            )
                        }

                        Spacer(Modifier.width(7.dp))

                        Column(modifier = Modifier.weight(1f)) {
                            Row(
                                modifier = Modifier.fillMaxWidth(),
                                horizontalArrangement = Arrangement.SpaceBetween,
                                verticalAlignment = Alignment.CenterVertically
                            ) {
                                Text(
                                    text = "SMOKES",
                                    fontSize = 8.sp,
                                    fontWeight = FontWeight.Bold,
                                    color = Color(0xFFFF453A),
                                    letterSpacing = 0.5.sp,
                                    maxLines = 1,
                                    softWrap = false
                                )
                                Text(
                                    text = "${smokesSummary.cigCount}c · ${smokesSummary.heatCount}h",
                                    fontSize = 9.sp,
                                    color = Color.White.copy(alpha = 0.6f),
                                    maxLines = 1,
                                    softWrap = false
                                )
                            }
                            Row(verticalAlignment = Alignment.Bottom) {
                                Text(
                                    text = "${smokesSummary.total}",
                                    fontSize = 14.sp,
                                    fontWeight = FontWeight.Bold,
                                    color = if (smokesSummary.total > smokesGoal) DailyWearColors.SmokeRed else Color.White,
                                    maxLines = 1,
                                    softWrap = false
                                )
                                Spacer(Modifier.width(4.dp))
                                Text(
                                    text = "/ $smokesGoal",
                                    fontSize = 10.sp,
                                    color = Color.White.copy(alpha = 0.55f),
                                    maxLines = 1,
                                    softWrap = false
                                )
                            }
                            Text(
                                text = smokesSummary.cravingText,
                                fontSize = 9.sp,
                                fontWeight = FontWeight.SemiBold,
                                color = smokesSummary.cravingColor,
                                maxLines = 1,
                                overflow = TextOverflow.Ellipsis
                            )
                        }

                        Spacer(Modifier.width(4.dp))

                        Icon(
                            imageVector = Icons.Filled.ChevronRight,
                            contentDescription = null,
                            tint = Color.White.copy(alpha = 0.35f),
                            modifier = Modifier.size(14.dp)
                        )
                    }

                    Spacer(Modifier.height(7.dp))

                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        horizontalArrangement = Arrangement.spacedBy(6.dp)
                    ) {
                        Box(
                            modifier = Modifier
                                .weight(1f)
                                .height(30.dp)
                                .clip(RoundedCornerShape(10.dp))
                                .background(Color(0x33FF453A))
                                .border(1.dp, Color(0x59FF453A), RoundedCornerShape(10.dp))
                                .clickable {
                                    SoundAndHapticFeedback.playLogAdded(context, view)
                                    sessionManager.logSmoke("Cigarette", 0)
                                },
                            contentAlignment = Alignment.Center
                        ) {
                            Row(verticalAlignment = Alignment.CenterVertically) {
                                Icon(
                                    imageVector = Icons.Filled.LocalFireDepartment,
                                    contentDescription = null,
                                    tint = Color(0xFFFF6961),
                                    modifier = Modifier.size(11.dp)
                                )
                                Spacer(Modifier.width(3.dp))
                                Text(
                                    text = "+1 Cig",
                                    fontSize = 10.5.sp,
                                    fontWeight = FontWeight.Bold,
                                    color = Color(0xFFFF6961),
                                    maxLines = 1,
                                    softWrap = false
                                )
                            }
                        }

                        Box(
                            modifier = Modifier
                                .weight(1f)
                                .height(30.dp)
                                .clip(RoundedCornerShape(10.dp))
                                .background(Color(0x3D5E5CE6))
                                .border(1.dp, Color(0x5960A5FA), RoundedCornerShape(10.dp))
                                .clickable {
                                    SoundAndHapticFeedback.playLogAdded(context, view)
                                    sessionManager.logSmoke("Heated Tobacco", 0)
                                },
                            contentAlignment = Alignment.Center
                        ) {
                            Row(verticalAlignment = Alignment.CenterVertically) {
                                Icon(
                                    imageVector = Icons.Filled.Bolt,
                                    contentDescription = null,
                                    tint = Color(0xFF60A5FA),
                                    modifier = Modifier.size(11.dp)
                                )
                                Spacer(Modifier.width(3.dp))
                                Text(
                                    text = "+1 Heat",
                                    fontSize = 10.5.sp,
                                    fontWeight = FontWeight.Bold,
                                    color = Color(0xFF60A5FA),
                                    maxLines = 1,
                                    softWrap = false
                                )
                            }
                        }
                    }
                }
            }

            // 3. Constellation / Mesh Dual Shortcut
            item(key = "constellation") {
                val targetDev = resolvedLastDevice
                Row(
                    modifier = Modifier
                        .fillMaxWidth(0.94f)
                        .clip(RoundedCornerShape(14.dp))
                        .background(Color(0xFF141B2B))
                        .border(1.dp, Color(0x4200E5FF), RoundedCornerShape(14.dp))
                        .padding(horizontal = 9.dp, vertical = 8.dp),
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(6.dp)
                ) {
                    if (targetDev != null) {
                        val targetIcon = remember(targetDev.platform) { platformIcon(targetDev.platform) }
                        Row(
                            modifier = Modifier
                                .weight(1f)
                                .clickable {
                                    SoundAndHapticFeedback.playClick(context, view)
                                    onOpenConstellationTarget(targetDev)
                                },
                            verticalAlignment = Alignment.CenterVertically
                        ) {
                            Icon(
                                imageVector = targetIcon,
                                contentDescription = null,
                                tint = Color(0xFF00E5FF),
                                modifier = Modifier.size(16.dp)
                            )
                            Spacer(Modifier.width(7.dp))
                            Column {
                                Text(
                                    text = "LAST DEVICE",
                                    fontSize = 8.sp,
                                    fontWeight = FontWeight.Bold,
                                    color = Color(0xFF00E5FF),
                                    letterSpacing = 0.5.sp,
                                    maxLines = 1,
                                    softWrap = false
                                )
                                Text(
                                    text = targetDev.displayName,
                                    fontSize = 11.5.sp,
                                    fontWeight = FontWeight.SemiBold,
                                    color = Color.White,
                                    maxLines = 1,
                                    overflow = TextOverflow.Ellipsis
                                )
                                Text(
                                    text = if (targetDev.isOnline) "Live · Control" else "Tap to control",
                                    fontSize = 9.sp,
                                    color = if (targetDev.isOnline) Color(0xFF00E676) else Color.White.copy(alpha = 0.55f),
                                    maxLines = 1,
                                    overflow = TextOverflow.Ellipsis
                                )
                            }
                        }
                    } else {
                        Row(
                            modifier = Modifier
                                .weight(1f)
                                .clickable {
                                    SoundAndHapticFeedback.playClick(context, view)
                                    onNavigateToPage(6)
                                },
                            verticalAlignment = Alignment.CenterVertically
                        ) {
                            Icon(
                                imageVector = Icons.Filled.Devices,
                                contentDescription = null,
                                tint = Color(0xFF00E5FF),
                                modifier = Modifier.size(16.dp)
                            )
                            Spacer(Modifier.width(7.dp))
                            Column {
                                Text(
                                    text = "CONSTELLATION",
                                    fontSize = 8.sp,
                                    fontWeight = FontWeight.Bold,
                                    color = Color(0xFF00E5FF),
                                    letterSpacing = 0.5.sp,
                                    maxLines = 1,
                                    softWrap = false
                                )
                                Text(
                                    text = "Orbit Mesh",
                                    fontSize = 11.5.sp,
                                    fontWeight = FontWeight.SemiBold,
                                    color = Color.White,
                                    maxLines = 1,
                                    softWrap = false
                                )
                                Text(
                                    text = "Tap to connect",
                                    fontSize = 9.sp,
                                    color = Color.White.copy(alpha = 0.55f),
                                    maxLines = 1,
                                    softWrap = false
                                )
                            }
                        }
                    }

                    Box(
                        modifier = Modifier
                            .height(32.dp)
                            .clip(RoundedCornerShape(10.dp))
                            .background(Color(0x2900E5FF))
                            .border(1.dp, Color(0x5200E5FF), RoundedCornerShape(10.dp))
                            .clickable {
                                SoundAndHapticFeedback.playClick(context, view)
                                onNavigateToPage(6)
                            }
                            .padding(horizontal = 8.dp),
                        contentAlignment = Alignment.Center
                    ) {
                        Row(verticalAlignment = Alignment.CenterVertically) {
                            Icon(
                                imageVector = Icons.Filled.Devices,
                                contentDescription = "Constellation",
                                tint = Color(0xFF00E5FF),
                                modifier = Modifier.size(11.dp)
                            )
                            Spacer(Modifier.width(3.dp))
                            Text(
                                text = "Mesh",
                                fontSize = 10.sp,
                                fontWeight = FontWeight.Bold,
                                color = Color(0xFF00E5FF),
                                maxLines = 1,
                                softWrap = false
                            )
                        }
                    }
                }
            }

            // 4. TagDoS Shortcut Card
            item(key = "tagdos") {
                Column(
                    modifier = Modifier
                        .fillMaxWidth(0.94f)
                        .clip(dashCardShape)
                        .background(tagdosBg)
                        .border(1.dp, tagdosBorder, dashCardShape)
                        .clickable {
                            SoundAndHapticFeedback.playClick(context, view)
                            onNavigateToPage(3)
                        }
                        .padding(horizontal = 9.dp, vertical = 8.dp)
                ) {
                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.SpaceBetween
                    ) {
                        Row(verticalAlignment = Alignment.CenterVertically) {
                            Icon(
                                imageVector = Icons.Filled.FormatListBulleted,
                                contentDescription = null,
                                tint = Color(0xFF00E5FF),
                                modifier = Modifier.size(11.dp)
                            )
                            Spacer(Modifier.width(4.dp))
                            Text(
                                text = "TAGDOS",
                                fontSize = 8.5.sp,
                                fontWeight = FontWeight.Bold,
                                color = Color(0xFF00E5FF),
                                letterSpacing = 0.5.sp,
                                maxLines = 1,
                                softWrap = false
                            )
                        }
                        Row(verticalAlignment = Alignment.CenterVertically) {
                            Text(
                                text = "${tagdosSummary.activeCount} active",
                                fontSize = 9.sp,
                                fontWeight = FontWeight.SemiBold,
                                color = Color.White.copy(alpha = 0.65f),
                                maxLines = 1,
                                softWrap = false
                            )
                            Spacer(Modifier.width(2.dp))
                            Icon(
                                imageVector = Icons.Filled.ChevronRight,
                                contentDescription = null,
                                tint = Color.White.copy(alpha = 0.35f),
                                modifier = Modifier.size(12.dp)
                            )
                        }
                    }

                    Spacer(Modifier.height(4.dp))

                    val dCode = tagdosSummary.drivingCode
                    val dText = tagdosSummary.drivingText
                    if (dCode != null && dText != null) {
                        Row(verticalAlignment = Alignment.CenterVertically) {
                            Box(
                                modifier = Modifier
                                    .clip(RoundedCornerShape(8.dp))
                                    .background(tagdosSummary.drivingColor.copy(alpha = 0.22f))
                                    .padding(horizontal = 5.dp, vertical = 1.dp)
                            ) {
                                Text(
                                    text = dCode,
                                    fontSize = 9.sp,
                                    fontWeight = FontWeight.Bold,
                                    color = tagdosSummary.drivingColor,
                                    maxLines = 1,
                                    softWrap = false
                                )
                            }
                            Spacer(Modifier.width(5.dp))
                            Text(
                                text = dText,
                                fontSize = 11.sp,
                                fontWeight = FontWeight.SemiBold,
                                color = Color.White,
                                maxLines = 1,
                                overflow = TextOverflow.Ellipsis
                            )
                        }
                    } else {
                        Text(
                            text = "All streams clear ✓",
                            fontSize = 10.5.sp,
                            fontWeight = FontWeight.Medium,
                            color = Color(0xFF34D399),
                            maxLines = 1,
                            softWrap = false
                        )
                    }
                }
            }

            // 5. Pulse Studio Shortcut Card
            item(key = "pulse") {
                Column(
                    modifier = Modifier
                        .fillMaxWidth(0.94f)
                        .clip(dashCardShape)
                        .background(tagdosBg)
                        .border(1.dp, pulseBorder, dashCardShape)
                        .clickable {
                            SoundAndHapticFeedback.playClick(context, view)
                            onNavigateToPage(4)
                        }
                        .padding(horizontal = 9.dp, vertical = 8.dp)
                ) {
                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.SpaceBetween
                    ) {
                        Row(verticalAlignment = Alignment.CenterVertically) {
                            Icon(
                                imageVector = Icons.Filled.Favorite,
                                contentDescription = null,
                                tint = Color(0xFFFF2D55),
                                modifier = Modifier.size(11.dp)
                            )
                            Spacer(Modifier.width(4.dp))
                            Text(
                                text = "PULSE STUDIO",
                                fontSize = 8.5.sp,
                                fontWeight = FontWeight.Bold,
                                color = Color(0xFFFF2D55),
                                letterSpacing = 0.5.sp,
                                maxLines = 1,
                                softWrap = false
                            )
                        }
                        Row(verticalAlignment = Alignment.CenterVertically) {
                            Text(
                                text = pulseSummary.durationText,
                                fontSize = 9.sp,
                                fontWeight = FontWeight.SemiBold,
                                color = Color.White.copy(alpha = 0.65f),
                                maxLines = 1,
                                softWrap = false
                            )
                            Spacer(Modifier.width(2.dp))
                            Icon(
                                imageVector = Icons.Filled.ChevronRight,
                                contentDescription = null,
                                tint = Color.White.copy(alpha = 0.35f),
                                modifier = Modifier.size(12.dp)
                            )
                        }
                    }

                    Spacer(Modifier.height(4.dp))

                    Row(
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.spacedBy(8.dp)
                    ) {
                        Row(verticalAlignment = Alignment.Bottom) {
                            Text(
                                text = pulseSummary.scoreText,
                                fontSize = 14.sp,
                                fontWeight = FontWeight.Bold,
                                color = pulseSummary.readinessColor,
                                maxLines = 1,
                                softWrap = false
                            )
                            Spacer(Modifier.width(3.dp))
                            Text(
                                text = pulseSummary.scoreLabel,
                                fontSize = 9.sp,
                                color = Color.White.copy(alpha = 0.6f),
                                maxLines = 1,
                                softWrap = false
                            )
                        }

                        Box(
                            modifier = Modifier
                                .width(1.dp)
                                .height(14.dp)
                                .background(Color.White.copy(alpha = 0.12f))
                        )

                        Column {
                            Text(
                                text = pulseSummary.stressText,
                                fontSize = 10.sp,
                                fontWeight = FontWeight.Bold,
                                color = pulseSummary.stressColor,
                                maxLines = 1,
                                softWrap = false
                            )
                            Text(
                                text = pulseSummary.stepsText,
                                fontSize = 9.sp,
                                color = Color.White.copy(alpha = 0.6f),
                                maxLines = 1,
                                overflow = TextOverflow.Ellipsis
                            )
                        }
                    }
                }
            }

            // 6. Orbit Context Shortcut Card
            item(key = "orbit") {
                Column(
                    modifier = Modifier
                        .fillMaxWidth(0.94f)
                        .clip(RoundedCornerShape(14.dp))
                        .background(Color(0xFF101D2D))
                        .border(1.dp, Color(0x2E10B981), RoundedCornerShape(14.dp))
                        .clickable {
                            SoundAndHapticFeedback.playClick(context, view)
                            onNavigateToPage(5)
                        }
                        .padding(horizontal = 9.dp, vertical = 8.dp)
                ) {
                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.SpaceBetween
                    ) {
                        Row(verticalAlignment = Alignment.CenterVertically) {
                            Icon(
                                imageVector = Icons.Filled.Public,
                                contentDescription = null,
                                tint = Color(0xFF38BDF8),
                                modifier = Modifier.size(11.dp)
                            )
                            Spacer(Modifier.width(4.dp))
                            Text(
                                text = "ORBIT CONTEXT",
                                fontSize = 8.5.sp,
                                fontWeight = FontWeight.Bold,
                                color = Color(0xFF38BDF8),
                                letterSpacing = 0.5.sp,
                                maxLines = 1,
                                softWrap = false
                            )
                        }
                        Row(verticalAlignment = Alignment.CenterVertically) {
                            Text(
                                text = "${orbitSummary.temp}° · ${orbitSummary.condition}",
                                fontSize = 9.sp,
                                fontWeight = FontWeight.SemiBold,
                                color = Color.White.copy(alpha = 0.7f),
                                maxLines = 1,
                                softWrap = false
                            )
                            Spacer(Modifier.width(2.dp))
                            Icon(
                                imageVector = Icons.Filled.ChevronRight,
                                contentDescription = null,
                                tint = Color.White.copy(alpha = 0.35f),
                                modifier = Modifier.size(12.dp)
                            )
                        }
                    }

                    Spacer(Modifier.height(4.dp))

                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        horizontalArrangement = Arrangement.SpaceBetween,
                        verticalAlignment = Alignment.Bottom
                    ) {
                        Text(
                            text = ledgerParsed.netWorthFormatted,
                            fontSize = 12.5.sp,
                            fontWeight = FontWeight.Bold,
                            color = Color(0xFF34D399),
                            maxLines = 1,
                            overflow = TextOverflow.Ellipsis
                        )
                        Text(
                            text = ledgerParsed.netWorthEURFormatted,
                            fontSize = 9.5.sp,
                            fontWeight = FontWeight.SemiBold,
                            fontFamily = FontFamily.Monospace,
                            color = Color.White.copy(alpha = 0.6f),
                            maxLines = 1,
                            softWrap = false
                        )
                    }
                }
            }

            // 7. Positron Studio Cockpit Card (zero network requests; reads local cache only)
            item(key = "positron") {
                val positronRepo = remember(context) { WatchPositronRepository.getInstance(context) }
                val positronState by positronRepo.state.collectAsState()
                val positronBadgeText = remember(positronState.pendingApproval, positronState.gemini5hPct) {
                    when {
                        positronState.pendingApproval != null -> "APPROVE"
                        positronState.gemini5hPct != null -> "${positronState.gemini5hPct}% 5h"
                        else -> "READY"
                    }
                }
                val positronBadgeColor = remember(positronState.pendingApproval) {
                    if (positronState.pendingApproval != null) Color(0xFFFBBF24) else Color(0xFF818CF8)
                }
                Column(
                    modifier = Modifier
                        .fillMaxWidth(0.94f)
                        .clip(RoundedCornerShape(14.dp))
                        .background(Color(0xFF141830))
                        .border(1.dp, positronBadgeColor.copy(alpha = 0.35f), RoundedCornerShape(14.dp))
                        .clickable {
                            SoundAndHapticFeedback.playClick(context, view)
                            onNavigateToPage(7)
                        }
                        .padding(horizontal = 9.dp, vertical = 8.dp)
                ) {
                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.SpaceBetween
                    ) {
                        Row(verticalAlignment = Alignment.CenterVertically) {
                            Icon(
                                imageVector = Icons.Filled.Terminal,
                                contentDescription = null,
                                tint = Color(0xFF818CF8),
                                modifier = Modifier.size(11.dp)
                            )
                            Spacer(Modifier.width(4.dp))
                            Text(
                                text = "POSITRON",
                                fontSize = 8.5.sp,
                                fontWeight = FontWeight.Bold,
                                color = Color(0xFF818CF8),
                                letterSpacing = 0.5.sp,
                                maxLines = 1,
                                softWrap = false
                            )
                        }
                        Row(verticalAlignment = Alignment.CenterVertically) {
                            Text(
                                text = positronBadgeText,
                                fontSize = 9.sp,
                                fontWeight = FontWeight.Bold,
                                color = positronBadgeColor,
                                maxLines = 1,
                                softWrap = false
                            )
                            Spacer(Modifier.width(2.dp))
                            Icon(
                                imageVector = Icons.Filled.ChevronRight,
                                contentDescription = null,
                                tint = Color.White.copy(alpha = 0.35f),
                                modifier = Modifier.size(12.dp)
                            )
                        }
                    }
                    Spacer(Modifier.height(3.dp))
                    Text(
                        text = positronState.nodeName,
                        fontSize = 10.sp,
                        color = Color.White.copy(alpha = 0.72f),
                        maxLines = 1,
                        overflow = TextOverflow.Ellipsis
                    )
                }
            }

            item(key = "poesis_card") {
                val poesisShape = remember { RoundedCornerShape(14.dp) }
                Column(
                    modifier = Modifier
                        .fillMaxWidth(0.94f)
                        .clip(poesisShape)
                        .background(Color(0xFF171429))
                        .border(1.dp, Color(0xFFC4B5FD).copy(alpha = 0.3f), poesisShape)
                        .clickable {
                            SoundAndHapticFeedback.playClick(context, view)
                            onNavigateToPage(8)
                        }
                        .padding(horizontal = 9.dp, vertical = 8.dp)
                ) {
                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.SpaceBetween
                    ) {
                        Text(
                            text = if (skin.isLcars) "PERSONAL LOG" else "POESIS",
                            fontSize = 8.5.sp,
                            fontWeight = FontWeight.Bold,
                            color = Color(0xFFC4B5FD),
                            letterSpacing = 0.5.sp,
                            maxLines = 1,
                            softWrap = false
                        )
                        Icon(
                            imageVector = Icons.Filled.ChevronRight,
                            contentDescription = null,
                            tint = Color.White.copy(alpha = 0.35f),
                            modifier = Modifier.size(12.dp)
                        )
                    }
                    Spacer(Modifier.height(2.dp))
                    Text(
                        text = "Dictate poem or log",
                        fontSize = 10.sp,
                        color = Color.White.copy(alpha = 0.72f),
                        maxLines = 1,
                        overflow = TextOverflow.Ellipsis
                    )
                }
            }

            item(key = "bottom_spacer") {
                Spacer(Modifier.height(18.dp))
            }
        }
    }
}
