package com.intellidream.daily.wearos.presentation.positron

import android.app.Activity
import android.content.Intent
import android.speech.RecognizerIntent
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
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
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.Check
import androidx.compose.material.icons.filled.Close
import androidx.compose.material.icons.filled.Mic
import androidx.compose.material.icons.filled.Refresh
import androidx.compose.material.icons.filled.Terminal
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalView
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.wear.compose.material.Icon
import androidx.wear.compose.material.Text
import com.google.android.horologist.annotations.ExperimentalHorologistApi
import com.google.android.horologist.compose.layout.ScalingLazyColumn
import com.google.android.horologist.compose.layout.ScreenScaffold
import com.google.android.horologist.compose.layout.rememberResponsiveColumnState
import com.intellidream.daily.wearos.data.WatchPositronRepository
import com.intellidream.daily.wearos.data.WearPositronMissionUi
import com.intellidream.daily.wearos.presentation.theme.LcarsPillShape
import com.intellidream.daily.wearos.presentation.theme.LocalWearSkin
import com.intellidream.daily.wearos.presentation.theme.WearLcarsHeaderPill
import com.intellidream.daily.wearos.util.SoundAndHapticFeedback
import kotlinx.coroutines.launch

private val PositronIndigo = Color(0xFF818CF8)
private val PositronEmerald = Color(0xFF34D399)
private val PositronAmber = Color(0xFFFBBF24)
private val PositronRed = Color(0xFFF87171)

@OptIn(ExperimentalHorologistApi::class)
@Composable
fun PositronScreen(isPageActive: Boolean) {
    val context = LocalContext.current
    val view = LocalView.current
    val skin = LocalWearSkin.current
    val posTitle = remember(skin.isLcars) { if (skin.isLcars) "ENG // POSITRON" else "POSITRON" }
    val posAccent = remember(skin.isLcars, skin.info) { if (skin.isLcars) skin.info else PositronIndigo }
    val posCardShape = remember(skin.isLcars, skin.cardShape) { if (skin.isLcars) skin.cardShape else RoundedCornerShape(14.dp) }
    val posCardBg = remember(skin.isLcars, skin.surface) { if (skin.isLcars) skin.surface else Color(0xFF1A2240) }
    val scope = rememberCoroutineScope()
    val repo = remember(context) { WatchPositronRepository.getInstance(context) }
    val state by repo.state.collectAsState()
    val columnState = rememberResponsiveColumnState()

    var pendingVoiceText by remember { mutableStateOf<String?>(null) }
    var projectIdx by remember { mutableIntStateOf(0) }

    LaunchedEffect(isPageActive) {
        if (isPageActive) {
            repo.refresh(force = false)
        }
    }

    val voiceLauncher = rememberLauncherForActivityResult(
        contract = ActivityResultContracts.StartActivityForResult()
    ) { result ->
        if (result.resultCode == Activity.RESULT_OK) {
            val spoken = result.data
                ?.getStringArrayListExtra(RecognizerIntent.EXTRA_RESULTS)
                ?.firstOrNull()
                ?.trim()
            if (!spoken.isNullOrEmpty()) {
                pendingVoiceText = spoken
            }
        }
    }

    val recentMissions = remember(state.missions) { state.missions.take(3) }
    val selectedProject = remember(state.projectSlugs, projectIdx) {
        val list = state.projectSlugs
        if (list.isEmpty()) "daily" else list[projectIdx % list.size]
    }
    val g5Progress = remember(state.gemini5hPct) { ((state.gemini5hPct ?: 0) / 100f).coerceIn(0f, 1f) }
    val gwProgress = remember(state.geminiWeeklyPct) { ((state.geminiWeeklyPct ?: 0) / 100f).coerceIn(0f, 1f) }
    val nodeDotColor = remember(state.isOnline) { if (state.isOnline) PositronEmerald else Color.Gray }

    ScreenScaffold(scrollState = columnState) {
        ScalingLazyColumn(
            columnState = columnState,
            modifier = Modifier.fillMaxSize()
        ) {
            // Header
            item(key = "header") {
                Column(
                    horizontalAlignment = Alignment.CenterHorizontally,
                    modifier = Modifier.fillMaxWidth().padding(bottom = 4.dp)
                ) {
                    if (skin.isLcars) {
                        WearLcarsHeaderPill(
                            title = posTitle,
                            accent = posAccent,
                            code = if (state.isOnline) "ON" else "OFF"
                        )
                    } else {
                        Row(verticalAlignment = Alignment.CenterVertically) {
                            Icon(
                                imageVector = Icons.Filled.Terminal,
                                contentDescription = null,
                                tint = posAccent,
                                modifier = Modifier.size(14.dp)
                            )
                            Spacer(Modifier.width(4.dp))
                            Text(
                                text = posTitle,
                                fontFamily = skin.titleFont,
                                fontSize = 11.sp,
                                fontWeight = FontWeight.Bold,
                                color = posAccent,
                                maxLines = 1,
                                softWrap = false
                            )
                        }
                    }
                    Row(verticalAlignment = Alignment.CenterVertically) {
                        Box(
                            modifier = Modifier
                                .size(6.dp)
                                .clip(CircleShape)
                                .background(nodeDotColor)
                        )
                        Spacer(Modifier.width(4.dp))
                        Text(
                            text = state.nodeName,
                            fontSize = 10.sp,
                            color = Color.White.copy(alpha = 0.78f),
                            maxLines = 1,
                            overflow = TextOverflow.Ellipsis
                        )
                    }
                }
            }

            // Pending Approval Card (top priority)
            state.pendingApproval?.let { pending ->
                item(key = "approval_${pending.id}") {
                    WearApprovalCard(
                        mission = pending,
                        onApprove = {
                            SoundAndHapticFeedback.playClick(context, view)
                            val reqId = pending.pendingRequestId ?: return@WearApprovalCard
                            scope.launch { repo.respondToApproval(pending.id, reqId, approved = true) }
                        },
                        onDeny = {
                            SoundAndHapticFeedback.playClick(context, view)
                            val reqId = pending.pendingRequestId ?: return@WearApprovalCard
                            scope.launch { repo.respondToApproval(pending.id, reqId, approved = false) }
                        }
                    )
                }
            }

            // Voice confirmation card when dictated text is captured
            pendingVoiceText?.let { text ->
                item(key = "voice_confirm") {
                    Column(
                        modifier = Modifier
                            .fillMaxWidth(0.94f)
                            .clip(posCardShape)
                            .background(posCardBg)
                            .border(1.dp, posAccent.copy(alpha = 0.55f), posCardShape)
                            .padding(9.dp),
                        verticalArrangement = Arrangement.spacedBy(6.dp)
                    ) {
                        Text(
                            text = text,
                            fontSize = 11.sp,
                            lineHeight = 14.sp,
                            color = Color.White,
                            maxLines = 3,
                            overflow = TextOverflow.Ellipsis
                        )
                        Box(
                            modifier = Modifier
                                .clip(RoundedCornerShape(50))
                                .background(Color.White.copy(alpha = 0.12f))
                                .clickable { projectIdx += 1 }
                                .padding(horizontal = 8.dp, vertical = 3.dp)
                        ) {
                            Text(
                                text = "Repo: $selectedProject",
                                fontSize = 9.5.sp,
                                color = PositronIndigo,
                                maxLines = 1,
                                softWrap = false
                            )
                        }
                        Row(
                            modifier = Modifier.fillMaxWidth(),
                            horizontalArrangement = Arrangement.spacedBy(6.dp)
                        ) {
                            WearActionChip(
                                label = if (state.isSending) "…" else "Send",
                                bg = PositronEmerald,
                                fg = Color.Black,
                                modifier = Modifier.weight(1f),
                                onClick = {
                                    if (!state.isSending) {
                                        SoundAndHapticFeedback.playLogAdded(context, view)
                                        scope.launch {
                                            if (repo.dispatchVoiceMission(text, selectedProject)) {
                                                pendingVoiceText = null
                                            }
                                        }
                                    }
                                }
                            )
                            WearActionChip(
                                label = "Cancel",
                                bg = Color.White.copy(alpha = 0.14f),
                                fg = Color.White,
                                modifier = Modifier.weight(1f),
                                onClick = { pendingVoiceText = null }
                            )
                        }
                    }
                }
            }

            // Primary Voice Prompt Button
            item(key = "voice_btn") {
                Box(
                    modifier = Modifier
                        .fillMaxWidth(0.92f)
                        .height(40.dp)
                        .clip(if (skin.isLcars) LcarsPillShape else RoundedCornerShape(50))
                        .background(if (skin.isLcars) skin.primary else PositronIndigo.copy(alpha = 0.28f))
                        .then(
                            if (skin.isLcars) Modifier
                            else Modifier.border(1.dp, PositronIndigo.copy(alpha = 0.65f), RoundedCornerShape(50))
                        )
                        .clickable {
                            SoundAndHapticFeedback.playClick(context, view)
                            val intent = Intent(RecognizerIntent.ACTION_RECOGNIZE_SPEECH).apply {
                                putExtra(
                                    RecognizerIntent.EXTRA_LANGUAGE_MODEL,
                                    RecognizerIntent.LANGUAGE_MODEL_FREE_FORM
                                )
                                putExtra(RecognizerIntent.EXTRA_PROMPT, "Positron coding prompt")
                            }
                            runCatching { voiceLauncher.launch(intent) }
                        },
                    contentAlignment = Alignment.Center
                ) {
                    Row(verticalAlignment = Alignment.CenterVertically) {
                        Icon(
                            imageVector = Icons.Filled.Mic,
                            contentDescription = null,
                            tint = if (skin.isLcars) skin.textOnBar else Color.White,
                            modifier = Modifier.size(15.dp)
                        )
                        Spacer(Modifier.width(5.dp))
                        Text(
                            text = if (skin.isLcars) "VOICE PROMPT" else "Voice Prompt",
                            fontFamily = skin.titleFont,
                            fontSize = 11.5.sp,
                            fontWeight = FontWeight.Bold,
                            color = if (skin.isLcars) skin.textOnBar else Color.White,
                            maxLines = 1,
                            softWrap = false
                        )
                    }
                }
            }

            // Quota Mini Bars
            item(key = "quotas") {
                Column(
                    modifier = Modifier
                        .fillMaxWidth(0.94f)
                        .clip(posCardShape)
                        .background(if (skin.isLcars) posCardBg else Color(0xFF101929))
                        .border(1.dp, if (skin.isLcars) posAccent else Color.White.copy(alpha = 0.10f), posCardShape)
                        .padding(horizontal = 10.dp, vertical = 8.dp),
                    verticalArrangement = Arrangement.spacedBy(5.dp)
                ) {
                    WearQuotaBar("5h", state.gemini5hPct, g5Progress, if (skin.isLcars) skin.primary else PositronIndigo)
                    WearQuotaBar("7d", state.geminiWeeklyPct, gwProgress, if (skin.isLcars) skin.highlight else PositronEmerald)
                }
            }

            // Status Banner
            state.statusBanner?.let { banner ->
                item(key = "banner") {
                    Text(
                        text = banner,
                        fontSize = 10.sp,
                        color = PositronEmerald,
                        textAlign = TextAlign.Center,
                        maxLines = 2
                    )
                }
            }

            // Recent Missions
            if (recentMissions.isNotEmpty()) {
                recentMissions.forEach { m ->
                    item(key = "m_${m.id}") {
                        WearMissionRow(m)
                    }
                }
            }

            // Refresh Chip
            item(key = "refresh") {
                Box(
                    modifier = Modifier
                        .clip(if (skin.isLcars) LcarsPillShape else RoundedCornerShape(50))
                        .background(if (skin.isLcars) skin.secondary else Color.White.copy(alpha = 0.10f))
                        .clickable {
                            SoundAndHapticFeedback.playClick(context, view)
                            scope.launch { repo.refresh(force = true) }
                        }
                        .padding(horizontal = 14.dp, vertical = 7.dp)
                ) {
                    Row(verticalAlignment = Alignment.CenterVertically) {
                        Icon(
                            imageVector = Icons.Filled.Refresh,
                            contentDescription = null,
                            tint = if (skin.isLcars) skin.textOnBar else Color.White,
                            modifier = Modifier.size(13.dp)
                        )
                        Spacer(Modifier.width(4.dp))
                        Text(
                            text = if (state.isRefreshing) (if (skin.isLcars) "SYNCING…" else "Syncing…") else (if (skin.isLcars) "REFRESH" else "Refresh"),
                            fontFamily = skin.titleFont,
                            fontSize = 10.5.sp,
                            fontWeight = FontWeight.Bold,
                            color = if (skin.isLcars) skin.textOnBar else Color.White,
                            maxLines = 1,
                            softWrap = false
                        )
                    }
                }
            }

            item(key = "bottom_spacer") {
                Spacer(Modifier.height(16.dp))
            }
        }
    }
}

@Composable
private fun WearApprovalCard(
    mission: WearPositronMissionUi,
    onApprove: () -> Unit,
    onDeny: () -> Unit
) {
    val skin = LocalWearSkin.current
    Column(
        modifier = Modifier
            .fillMaxWidth(0.94f)
            .clip(if (skin.isLcars) skin.cardShape else RoundedCornerShape(14.dp))
            .background(if (skin.isLcars) skin.surface else Color(0xFF2B2110))
            .border(1.dp, if (skin.isLcars) skin.alert else PositronAmber.copy(alpha = 0.65f), if (skin.isLcars) skin.cardShape else RoundedCornerShape(14.dp))
            .padding(9.dp),
        verticalArrangement = Arrangement.spacedBy(6.dp)
    ) {
        Text(
            text = "APPROVAL NEEDED",
            fontFamily = skin.titleFont,
            fontSize = 9.sp,
            fontWeight = FontWeight.Bold,
            color = if (skin.isLcars) skin.alert else PositronAmber,
            maxLines = 1,
            softWrap = false
        )
        Text(
            text = mission.pendingCommand ?: mission.title,
            fontSize = 10.5.sp,
            lineHeight = 13.sp,
            color = Color.White,
            maxLines = 2,
            overflow = TextOverflow.Ellipsis
        )
        Row(
            modifier = Modifier.fillMaxWidth(),
            horizontalArrangement = Arrangement.spacedBy(6.dp)
        ) {
            WearActionChip(if (skin.isLcars) "APPROVE" else "Approve", PositronEmerald, Color.Black, Modifier.weight(1f), onApprove)
            WearActionChip(if (skin.isLcars) "DENY" else "Deny", if (skin.isLcars) skin.alert else PositronRed.copy(alpha = 0.30f), if (skin.isLcars) skin.textOnBar else PositronRed, Modifier.weight(1f), onDeny)
        }
    }
}

@Composable
private fun WearActionChip(
    label: String,
    bg: Color,
    fg: Color,
    modifier: Modifier = Modifier,
    onClick: () -> Unit
) {
    val skin = LocalWearSkin.current
    Box(
        modifier = modifier
            .height(30.dp)
            .clip(if (skin.isLcars) LcarsPillShape else RoundedCornerShape(50))
            .background(bg)
            .clickable(onClick = onClick),
        contentAlignment = Alignment.Center
    ) {
        Text(
            text = label,
            fontFamily = skin.titleFont,
            fontSize = 10.5.sp,
            fontWeight = FontWeight.Bold,
            color = fg,
            maxLines = 1,
            softWrap = false
        )
    }
}

@Composable
private fun WearQuotaBar(label: String, pct: Int?, progress: Float, tint: Color) {
    val barColor = remember(pct, tint) {
        when {
            (pct ?: 100) < 15 -> PositronRed
            (pct ?: 100) < 35 -> PositronAmber
            else -> tint
        }
    }
    Row(
        modifier = Modifier.fillMaxWidth(),
        verticalAlignment = Alignment.CenterVertically,
        horizontalArrangement = Arrangement.spacedBy(6.dp)
    ) {
        Text(
            text = label,
            fontSize = 9.5.sp,
            color = Color.White.copy(alpha = 0.65f),
            modifier = Modifier.width(20.dp),
            maxLines = 1,
            softWrap = false
        )
        Box(
            modifier = Modifier
                .weight(1f)
                .height(5.dp)
                .clip(RoundedCornerShape(4.dp))
                .background(Color.White.copy(alpha = 0.12f))
        ) {
            Box(
                modifier = Modifier
                    .fillMaxWidth(progress)
                    .height(5.dp)
                    .clip(RoundedCornerShape(4.dp))
                    .background(barColor)
            )
        }
        Text(
            text = if (pct != null) "$pct%" else "—",
            fontSize = 9.5.sp,
            fontWeight = FontWeight.Bold,
            color = Color.White,
            modifier = Modifier.width(28.dp),
            textAlign = TextAlign.End,
            maxLines = 1,
            softWrap = false
        )
    }
}

@Composable
private fun WearMissionRow(m: WearPositronMissionUi) {
    val skin = LocalWearSkin.current
    val dotColor = remember(m.status) {
        when (m.status) {
            "awaiting_approval" -> PositronAmber
            "running", "queued" -> PositronIndigo
            "completed" -> PositronEmerald
            else -> PositronRed
        }
    }
    Row(
        modifier = Modifier
            .fillMaxWidth(0.94f)
            .clip(if (skin.isLcars) skin.cardShape else RoundedCornerShape(12.dp))
            .background(if (skin.isLcars) skin.surface else Color.White.copy(alpha = 0.06f))
            .then(
                if (skin.isLcars) Modifier.border(1.dp, dotColor.copy(alpha = 0.65f), skin.cardShape)
                else Modifier
            )
            .padding(horizontal = 9.dp, vertical = 7.dp),
        verticalAlignment = Alignment.CenterVertically,
        horizontalArrangement = Arrangement.spacedBy(7.dp)
    ) {
        Box(
            modifier = Modifier
                .size(6.dp)
                .clip(CircleShape)
                .background(dotColor)
        )
        Column(modifier = Modifier.weight(1f)) {
            Text(
                text = m.title,
                fontSize = 10.5.sp,
                lineHeight = 13.sp,
                color = Color.White,
                maxLines = 2,
                overflow = TextOverflow.Ellipsis
            )
            Text(
                text = m.projectSlug,
                fontSize = 9.sp,
                color = Color.White.copy(alpha = 0.52f),
                maxLines = 1,
                softWrap = false
            )
        }
    }
}
