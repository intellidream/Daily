package com.intellidream.daily.wearos.presentation.constellation

import androidx.compose.foundation.Canvas
import androidx.compose.foundation.focusable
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
import androidx.compose.foundation.text.BasicTextField
import androidx.compose.foundation.text.KeyboardActions
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.filled.Send
import androidx.compose.material.icons.filled.Add
import androidx.compose.material.icons.filled.Air
import androidx.compose.material.icons.filled.Article
import androidx.compose.material.icons.filled.AttachMoney
import androidx.compose.material.icons.filled.AutoAwesome
import androidx.compose.material.icons.filled.Bolt
import androidx.compose.material.icons.filled.CalendarMonth
import androidx.compose.material.icons.filled.CameraAlt
import androidx.compose.material.icons.filled.Checklist
import androidx.compose.material.icons.filled.ChevronLeft
import androidx.compose.material.icons.filled.ChevronRight
import androidx.compose.material.icons.filled.Close
import androidx.compose.material.icons.filled.Cloud
import androidx.compose.material.icons.filled.Devices
import androidx.compose.material.icons.filled.Favorite
import androidx.compose.material.icons.filled.FlashlightOff
import androidx.compose.material.icons.filled.FlashlightOn
import androidx.compose.material.icons.filled.Home
import androidx.compose.material.icons.filled.Hub
import androidx.compose.material.icons.filled.LaptopMac
import androidx.compose.material.icons.filled.LocalFireDepartment
import androidx.compose.material.icons.filled.Lock
import androidx.compose.material.icons.filled.MusicNote
import androidx.compose.material.icons.filled.NightsStay
import androidx.compose.material.icons.filled.NotificationsActive
import androidx.compose.material.icons.filled.Pause
import androidx.compose.material.icons.filled.PhoneAndroid
import androidx.compose.material.icons.filled.PhoneIphone
import androidx.compose.material.icons.filled.PieChart
import androidx.compose.material.icons.filled.PlayArrow
import androidx.compose.material.icons.filled.Public
import androidx.compose.material.icons.filled.Refresh
import androidx.compose.material.icons.filled.Remove
import androidx.compose.material.icons.filled.SkipNext
import androidx.compose.material.icons.filled.SkipPrevious
import androidx.compose.material.icons.filled.Timer
import androidx.compose.material.icons.filled.Tune
import androidx.compose.material.icons.filled.Vibration
import androidx.compose.material.icons.filled.Visibility
import androidx.compose.material.icons.filled.VisibilityOff
import androidx.compose.material.icons.filled.VolumeDown
import androidx.compose.material.icons.filled.VolumeOff
import androidx.compose.material.icons.filled.VolumeUp
import androidx.compose.material.icons.filled.Watch
import androidx.compose.material.icons.filled.WaterDrop
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableFloatStateOf
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.rememberUpdatedState
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.focus.FocusRequester
import androidx.compose.ui.focus.focusRequester
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.SolidColor
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.input.rotary.onRotaryScrollEvent
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalView
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.ImeAction
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.wear.compose.foundation.ExperimentalWearFoundationApi
import androidx.wear.compose.foundation.HierarchicalFocusCoordinator
import androidx.wear.compose.material.Button
import androidx.wear.compose.material.ButtonDefaults
import androidx.wear.compose.material.Icon
import androidx.wear.compose.material.Text
import androidx.wear.compose.material.dialog.Dialog
import com.google.android.horologist.annotations.ExperimentalHorologistApi
import com.google.android.horologist.compose.layout.ScalingLazyColumn
import com.google.android.horologist.compose.layout.ScalingLazyColumnState
import com.google.android.horologist.compose.layout.ScreenScaffold
import com.google.android.horologist.compose.layout.rememberResponsiveColumnState
import com.intellidream.daily.wearos.data.WatchConstellationRepository
import com.intellidream.daily.wearos.data.WearOrbitDeviceUi
import com.intellidream.daily.wearos.data.WearOrbitDropUi
import com.intellidream.daily.wearos.presentation.theme.LocalWearSkin
import com.intellidream.daily.wearos.util.SoundAndHapticFeedback
import kotlinx.coroutines.Job
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch

@OptIn(ExperimentalHorologistApi::class, ExperimentalWearFoundationApi::class)
@Composable
fun ConstellationScreen(isPageActive: Boolean = true) {
    val context = LocalContext.current
    val view = LocalView.current
    val tokens = LocalWearSkin.current
    val repo = remember { WatchConstellationRepository.getInstance(context) }

    val devices by repo.devices.collectAsState()
    val incomingDrops by repo.incomingDrops.collectAsState()
    val isConnected by repo.isConnected.collectAsState()
    val statusBanner by repo.statusBanner.collectAsState()
    val globalVeilOn by repo.globalLoreenVeilOn.collectAsState()
    val ackPulse by repo.hapticAckPulse.collectAsState()
    val mutedDevices by repo.mutedDevices.collectAsState()
    val breathingPhase by repo.activeBreathingPhase.collectAsState()
    val pendingAutoOpen by repo.pendingAutoOpenDevice.collectAsState()

    var selectedTarget by remember { mutableStateOf<WearOrbitDeviceUi?>(null) }
    var preferredMediaKey by remember { mutableStateOf<String?>(null) }
    var quickDropTarget by remember { mutableStateOf<WearOrbitDeviceUi?>(null) }
    var quickDropText by remember { mutableStateOf("") }
    val activeMediaList = remember(devices) {
        devices.filter { it.isOnline && it.nowPlaying?.hasContent == true }
    }
    val activeMediaDevice = remember(activeMediaList, preferredMediaKey) {
        val pref = preferredMediaKey
        (if (!pref.isNullOrBlank()) activeMediaList.firstOrNull { it.deviceKey.equals(pref, ignoreCase = true) } else null)
            ?: activeMediaList.sortedWith(
                compareByDescending<WearOrbitDeviceUi> { it.nowPlaying?.isPlaying == true }
                    .thenByDescending { it.nowPlaying?.updatedAtMs ?: 0L }
            ).firstOrNull()
    }
    val scope = rememberCoroutineScope()
    val columnState = rememberResponsiveColumnState(
        rotaryMode = ScalingLazyColumnState.RotaryMode.Scroll
    )

    // Strictly on-demand connection tied to active page visibility
    LaunchedEffect(isPageActive) {
        if (isPageActive) repo.onScreenActive()
        else repo.onScreenInactive()
    }
    LaunchedEffect(isPageActive, pendingAutoOpen) {
        if (isPageActive && pendingAutoOpen != null) {
            repo.consumePendingAutoOpenDevice()?.let { selectedTarget = it }
        }
    }
    DisposableEffect(Unit) {
        onDispose { repo.onScreenInactive() }
    }
    LaunchedEffect(ackPulse) {
        if (ackPulse > 0) SoundAndHapticFeedback.playSuccess(context, view)
    }

    ScreenScaffold(scrollState = columnState) {
        ScalingLazyColumn(
            columnState = columnState,
            modifier = Modifier.fillMaxSize()
        ) {
            item {
                if (tokens.isLcars) {
                    Row(
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.spacedBy(4.dp),
                        modifier = Modifier.fillMaxWidth(0.76f).padding(top = 4.dp, bottom = 2.dp)
                    ) {
                        Box(
                            modifier = Modifier
                                .weight(1f)
                                .height(16.dp)
                                .clip(tokens.chipShape)
                                .background(tokens.primary)
                                .padding(horizontal = 8.dp),
                            contentAlignment = Alignment.CenterStart
                        ) {
                            Text(
                                text = "SUBSPACE MESH",
                                fontFamily = tokens.titleFont,
                                fontSize = 10.sp,
                                fontWeight = FontWeight.Bold,
                                color = tokens.textOnBar,
                                maxLines = 1,
                                softWrap = false
                            )
                        }
                        Box(
                            modifier = Modifier
                                .size(12.dp)
                                .clip(CircleShape)
                                .background(if (isConnected) tokens.highlight else tokens.alert)
                        )
                    }
                } else {
                    Row(
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.Center,
                        modifier = Modifier.padding(top = 4.dp, bottom = 2.dp)
                    ) {
                        Box(
                            modifier = Modifier
                                .size(6.dp)
                                .clip(CircleShape)
                                .background(if (isConnected) Color(0xFF00E676) else Color(0xFFFF9F0A))
                        )
                        Spacer(Modifier.width(5.dp))
                        Text(
                            text = "CONSTELLATION",
                            fontSize = 11.sp,
                            fontWeight = FontWeight.Bold,
                            color = Color(0xFF00E5FF),
                            letterSpacing = 0.6.sp,
                            maxLines = 1,
                            softWrap = false
                        )
                    }
                }
            }

            item {
                Row(
                    horizontalArrangement = Arrangement.spacedBy(6.dp),
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Button(
                        onClick = {
                            if (tokens.isLcars) SoundAndHapticFeedback.playLcarsChirp(context, view, cue = SoundAndHapticFeedback.LcarsCue.TAP)
                            else SoundAndHapticFeedback.playClick(context, view)
                            scope.launch { repo.broadcastLoreenVeilAll(!globalVeilOn) }
                        },
                        colors = ButtonDefaults.buttonColors(
                            backgroundColor = if (tokens.isLcars) tokens.primary else Color(0x2800E5FF),
                            contentColor = if (tokens.isLcars) tokens.textOnBar else Color(0xFF00E5FF)
                        ),
                        shape = tokens.chipShape,
                        modifier = Modifier.height(34.dp)
                    ) {
                        Row(
                            verticalAlignment = Alignment.CenterVertically,
                            horizontalArrangement = Arrangement.spacedBy(4.dp),
                            modifier = Modifier.padding(horizontal = 8.dp)
                        ) {
                            Icon(
                                imageVector = if (globalVeilOn) Icons.Filled.VisibilityOff else Icons.Filled.Visibility,
                                contentDescription = null,
                                modifier = Modifier.size(14.dp)
                            )
                            Text(
                                text = if (tokens.isLcars) (if (globalVeilOn) "UNVEIL" else "VEIL") else (if (globalVeilOn) "Unveil" else "Veil All"),
                                fontFamily = tokens.titleFont,
                                fontSize = 11.sp,
                                fontWeight = FontWeight.Bold,
                                maxLines = 1,
                                softWrap = false
                            )
                        }
                    }

                    Button(
                        onClick = {
                            if (tokens.isLcars) SoundAndHapticFeedback.playLcarsChirp(context, view, cue = SoundAndHapticFeedback.LcarsCue.ENGAGE)
                            else SoundAndHapticFeedback.playClick(context, view)
                            val next = breathingPhase == null
                            scope.launch { repo.sendSyncedBreathing(active = next) }
                        },
                        colors = ButtonDefaults.buttonColors(
                            backgroundColor = if (tokens.isLcars) (if (breathingPhase != null) tokens.highlight else tokens.secondary) else (if (breathingPhase != null) Color(0xFF00E5FF) else Color(0xFF1A2234)),
                            contentColor = if (tokens.isLcars) tokens.textOnBar else (if (breathingPhase != null) Color.Black else Color(0xFF00E5FF))
                        ),
                        modifier = Modifier.size(34.dp)
                    ) {
                        Icon(
                            imageVector = Icons.Filled.Air,
                            contentDescription = "Breathe",
                            modifier = Modifier.size(15.dp)
                        )
                    }

                    Button(
                        onClick = {
                            if (tokens.isLcars) SoundAndHapticFeedback.playLcarsChirp(context, view, cue = SoundAndHapticFeedback.LcarsCue.TAB)
                            else SoundAndHapticFeedback.playClick(context, view)
                            repo.refreshNow()
                        },
                        colors = ButtonDefaults.buttonColors(
                            backgroundColor = if (tokens.isLcars) tokens.accent else Color(0xFF1A2234),
                            contentColor = if (tokens.isLcars) tokens.textOnBar else Color.White
                        ),
                        modifier = Modifier.size(34.dp)
                    ) {
                        Icon(
                            imageVector = Icons.Filled.Refresh,
                            contentDescription = "Refresh",
                            modifier = Modifier.size(15.dp)
                        )
                    }
                }
            }

            val phaseText = breathingPhase
            if (phaseText != null) {
                item {
                    PillActionChip(
                        icon = Icons.Filled.Air,
                        label = "$phaseText · Stop",
                        tint = Color(0xFF00E5FF),
                        bgColor = Color(0x2800E5FF),
                        modifier = Modifier.fillMaxWidth(0.92f)
                    ) {
                        SoundAndHapticFeedback.playClick(context, view)
                        scope.launch { repo.sendSyncedBreathing(active = false) }
                    }
                }
            }

            if (statusBanner != null) {
                item {
                    Text(
                        text = statusBanner ?: "",
                        fontSize = 10.sp,
                        color = Color(0xFF00E5FF),
                        maxLines = 2,
                        lineHeight = 13.sp
                    )
                }
            }

            val mediaDevice = activeMediaDevice
            val mediaNp = mediaDevice?.nowPlaying
            if (mediaDevice != null && mediaNp != null) {
                item(key = "now_playing_banner") {
                    val accent = if (tokens.isLcars) tokens.primary else Color(0xFF00E5FF)
                    val subtitleLine = remember(mediaNp.app, mediaDevice.displayName) {
                        if (!mediaNp.app.isNullOrBlank()) "${mediaNp.app} · ${mediaDevice.displayName}" else mediaDevice.displayName
                    }
                    Column(
                        modifier = Modifier
                            .fillMaxWidth(0.92f)
                            .clip(RoundedCornerShape(14.dp))
                            .background(if (tokens.isLcars) tokens.surface else Color(0xFF101E2E))
                            .border(1.dp, if (tokens.isLcars) tokens.primary.copy(alpha = 0.7f) else accent.copy(alpha = 0.35f), RoundedCornerShape(14.dp))
                            .padding(horizontal = 9.dp, vertical = 7.dp),
                        verticalArrangement = Arrangement.spacedBy(5.dp)
                    ) {
                        Row(
                            verticalAlignment = Alignment.CenterVertically,
                            horizontalArrangement = Arrangement.spacedBy(5.dp)
                        ) {
                            Icon(
                                imageVector = if (mediaNp.isPlaying) Icons.Filled.MusicNote else Icons.Filled.Pause,
                                contentDescription = null,
                                tint = accent,
                                modifier = Modifier.size(12.dp)
                            )
                            Column(modifier = Modifier.weight(1f)) {
                                Text(
                                    text = mediaNp.displayLine,
                                    fontSize = 10.5.sp,
                                    fontWeight = FontWeight.SemiBold,
                                    color = Color.White,
                                    maxLines = 1,
                                    overflow = TextOverflow.Ellipsis
                                )
                                Text(
                                    text = subtitleLine,
                                    fontSize = 8.5.sp,
                                    color = if (tokens.isLcars) tokens.accent else accent.copy(alpha = 0.85f),
                                    maxLines = 1,
                                    overflow = TextOverflow.Ellipsis
                                )
                            }
                            if (activeMediaList.size > 1) {
                                Text(
                                    text = "${activeMediaList.size}›",
                                    fontSize = 9.sp,
                                    fontWeight = FontWeight.Bold,
                                    color = Color.White,
                                    maxLines = 1,
                                    softWrap = false,
                                    modifier = Modifier
                                        .clip(CircleShape)
                                        .background(Color.White.copy(alpha = 0.14f))
                                        .clickable {
                                            val idx = activeMediaList.indexOfFirst { it.deviceKey == mediaDevice.deviceKey }
                                            if (idx >= 0) preferredMediaKey = activeMediaList[(idx + 1) % activeMediaList.size].deviceKey
                                        }
                                        .padding(horizontal = 6.dp, vertical = 2.dp)
                                )
                            }
                        }
                        Row(
                            horizontalArrangement = Arrangement.spacedBy(5.dp),
                            verticalAlignment = Alignment.CenterVertically
                        ) {
                            Button(
                                onClick = {
                                    SoundAndHapticFeedback.playClick(context, view)
                                    scope.launch { repo.sendMedia("previous", mediaDevice.deviceKey) }
                                },
                                colors = ButtonDefaults.buttonColors(backgroundColor = Color.White.copy(alpha = 0.14f), contentColor = Color.White),
                                modifier = Modifier.size(28.dp)
                            ) { Icon(Icons.Filled.SkipPrevious, contentDescription = "Prev", modifier = Modifier.size(14.dp)) }
                            Button(
                                onClick = {
                                    SoundAndHapticFeedback.playClick(context, view)
                                    scope.launch { repo.sendMedia("play_pause", mediaDevice.deviceKey) }
                                },
                                colors = ButtonDefaults.buttonColors(
                                    backgroundColor = if (tokens.isLcars) tokens.primary else accent.copy(alpha = 0.25f),
                                    contentColor = if (tokens.isLcars) tokens.textOnBar else accent
                                ),
                                modifier = Modifier.size(30.dp)
                            ) {
                                Icon(
                                    if (mediaNp.isPlaying) Icons.Filled.Pause else Icons.Filled.PlayArrow,
                                    contentDescription = "Play/Pause",
                                    modifier = Modifier.size(15.dp)
                                )
                            }
                            Button(
                                onClick = {
                                    SoundAndHapticFeedback.playClick(context, view)
                                    scope.launch { repo.sendMedia("next", mediaDevice.deviceKey) }
                                },
                                colors = ButtonDefaults.buttonColors(backgroundColor = Color.White.copy(alpha = 0.14f), contentColor = Color.White),
                                modifier = Modifier.size(28.dp)
                            ) { Icon(Icons.Filled.SkipNext, contentDescription = "Next", modifier = Modifier.size(14.dp)) }
                            if (mediaDevice.canVolume) {
                                Button(
                                    onClick = {
                                        SoundAndHapticFeedback.playClick(context, view)
                                        scope.launch { repo.sendVolume(delta = -10, targetKey = mediaDevice.deviceKey) }
                                    },
                                    colors = ButtonDefaults.buttonColors(backgroundColor = Color.White.copy(alpha = 0.10f), contentColor = Color.White),
                                    modifier = Modifier.size(26.dp)
                                ) { Icon(Icons.Filled.VolumeDown, contentDescription = "Vol -", modifier = Modifier.size(13.dp)) }
                                Button(
                                    onClick = {
                                        SoundAndHapticFeedback.playClick(context, view)
                                        scope.launch { repo.sendVolume(delta = 10, targetKey = mediaDevice.deviceKey) }
                                    },
                                    colors = ButtonDefaults.buttonColors(backgroundColor = Color.White.copy(alpha = 0.10f), contentColor = Color.White),
                                    modifier = Modifier.size(26.dp)
                                ) { Icon(Icons.Filled.VolumeUp, contentDescription = "Vol +", modifier = Modifier.size(13.dp)) }
                            }
                        }
                    }
                }
            }

            if (incomingDrops.isNotEmpty()) {
                item {
                    Text(
                        text = "INCOMING DROPS",
                        fontSize = 9.5.sp,
                        fontWeight = FontWeight.Bold,
                        color = Color.White.copy(alpha = 0.55f)
                    )
                }
                items(incomingDrops.size.coerceAtMost(4), key = { idx -> "drop_${incomingDrops[idx].id}" }) { idx ->
                    val drop: WearOrbitDropUi = incomingDrops[idx]
                    Row(
                        modifier = Modifier
                            .fillMaxWidth(0.92f)
                            .clip(RoundedCornerShape(12.dp))
                            .background(Color(0xFF141B2B))
                            .padding(horizontal = 9.dp, vertical = 7.dp),
                        verticalAlignment = Alignment.Top
                    ) {
                        Column(modifier = Modifier.weight(1f)) {
                            Text(
                                text = drop.sourceDeviceName,
                                fontSize = 9.5.sp,
                                fontWeight = FontWeight.Bold,
                                color = Color(0xFF00E5FF),
                                maxLines = 1,
                                overflow = TextOverflow.Ellipsis
                            )
                            Text(
                                text = drop.displayPreview,
                                fontSize = 11.sp,
                                color = Color.White,
                                maxLines = 3,
                                lineHeight = 14.sp,
                                overflow = TextOverflow.Ellipsis
                            )
                        }
                        Spacer(Modifier.width(4.dp))
                        Icon(
                            imageVector = Icons.Filled.Close,
                            contentDescription = "Dismiss",
                            tint = Color.White.copy(alpha = 0.65f),
                            modifier = Modifier
                                .size(20.dp)
                                .clickable {
                                    SoundAndHapticFeedback.playClick(context, view)
                                    scope.launch { repo.consumeDrop(drop.id) }
                                }
                                .padding(3.dp)
                        )
                    }
                }
            }

            if (devices.isEmpty()) {
                item {
                    Text(
                        text = "Connecting to Mesh...",
                        fontSize = 11.sp,
                        color = Color.White.copy(alpha = 0.6f)
                    )
                }
            } else {
                items(devices.size, key = { idx -> devices[idx].deviceKey }) { idx ->
                    val dev = devices[idx]
                    val icon = remember(dev.platform) { platformIcon(dev.platform) }
                    Row(
                        modifier = Modifier
                            .fillMaxWidth(0.92f)
                            .clip(tokens.cardShape)
                            .background(if (tokens.isLcars) tokens.surface else Color(0xFF141B2B))
                            .border(
                                1.dp,
                                if (tokens.isLcars) (if (dev.isOnline) tokens.primary.copy(alpha = 0.45f) else tokens.border)
                                else (if (dev.isOnline) Color(0xFF00E5FF).copy(alpha = 0.28f) else Color.White.copy(alpha = 0.08f)),
                                tokens.cardShape
                            )
                            .clickable(enabled = !dev.isLocal) {
                                if (tokens.isLcars) SoundAndHapticFeedback.playLcarsChirp(context, view, cue = SoundAndHapticFeedback.LcarsCue.TAP)
                                else SoundAndHapticFeedback.playClick(context, view)
                                repo.recordLastControlledDevice(dev)
                                selectedTarget = dev
                            }
                            .padding(horizontal = 10.dp, vertical = 8.dp),
                        verticalAlignment = Alignment.CenterVertically
                    ) {
                        if (tokens.isLcars) {
                            Box(
                                modifier = Modifier
                                    .width(4.dp)
                                    .height(26.dp)
                                    .background(if (dev.isOnline) tokens.primary else tokens.alert)
                            )
                            Spacer(Modifier.width(6.dp))
                        }
                        Icon(
                            imageVector = icon,
                            contentDescription = null,
                            tint = if (dev.isOnline) (if (tokens.isLcars) tokens.highlight else Color(0xFF00E5FF)) else Color.Gray,
                            modifier = Modifier.size(16.dp)
                        )
                        Spacer(Modifier.width(7.dp))
                        Column(modifier = Modifier.weight(1f)) {
                            Text(
                                text = dev.displayName,
                                fontFamily = tokens.titleFont,
                                fontSize = 12.sp,
                                fontWeight = if (tokens.isLcars) FontWeight.Bold else FontWeight.SemiBold,
                                color = if (tokens.isLcars) tokens.textPrimary else Color.White,
                                maxLines = 1,
                                overflow = TextOverflow.Ellipsis
                            )
                            Text(
                                text = dev.subtitle,
                                fontSize = 10.sp,
                                color = if (dev.isOnline) (if (tokens.isLcars) tokens.secondary else Color(0xFF00E676)) else Color.Gray,
                                maxLines = 2,
                                lineHeight = 12.sp,
                                overflow = TextOverflow.Ellipsis
                            )
                        }
                        dev.batteryLabel?.let { bat ->
                            Spacer(Modifier.width(4.dp))
                            Text(
                                text = bat,
                                fontFamily = tokens.titleFont,
                                fontSize = 10.5.sp,
                                fontWeight = FontWeight.Bold,
                                color = if (dev.isLowBattery) (if (tokens.isLcars) tokens.alert else Color(0xFFFF453A)) else (if (tokens.isLcars) tokens.textPrimary else Color.White.copy(alpha = 0.75f)),
                                maxLines = 1,
                                softWrap = false
                            )
                        }
                    }
                }
            }
        }
    }

    val target = remember(selectedTarget, devices) {
        selectedTarget?.let { sel -> devices.firstOrNull { it.deviceKey == sel.deviceKey } ?: sel }
    }
    Dialog(
        showDialog = target != null,
        onDismissRequest = { selectedTarget = null }
    ) {
        if (target != null) {
            var rotaryVol by remember(target.deviceKey) { mutableIntStateOf(target.volumePct ?: 50) }
            var crownVolMode by remember(target.deviceKey) { mutableStateOf(false) }
            LaunchedEffect(target.volumePct, crownVolMode) {
                if (!crownVolMode && target.volumePct != null) {
                    rotaryVol = target.volumePct
                }
            }
            val dialogColumnState = rememberResponsiveColumnState(
                rotaryMode = ScalingLazyColumnState.RotaryMode.Scroll
            )

            Box(
                modifier = Modifier
                    .fillMaxSize()
                    .background(Color.Black)
            ) {
                if (crownVolMode) {
                    CrownVolumeOverlay(
                        target = target,
                        volume = rotaryVol,
                        isMuted = mutedDevices.contains(target.deviceKey),
                        onVolumeChange = { next ->
                            rotaryVol = next
                            SoundAndHapticFeedback.playClick(context, view)
                        },
                        onCommitVolume = { finalVol ->
                            scope.launch { repo.sendVolume(level = finalVol, targetKey = target.deviceKey) }
                        },
                        onToggleMute = {
                            SoundAndHapticFeedback.playClick(context, view)
                            scope.launch { repo.toggleMute(target.deviceKey) }
                        },
                        onDone = {
                            SoundAndHapticFeedback.playClick(context, view)
                            crownVolMode = false
                        }
                    )
                } else {
                    val isWatchTarget = target.platform == "watchos" || target.platform == "wearos"
                    val showScreenDir = !isWatchTarget && target.canScreenDirector
                    val showVeil = !isWatchTarget && target.canLoreenVeil
                    val showVol = !isWatchTarget && target.canVolume
                    val showMedia = !isWatchTarget && target.canMedia
                    val showSlides = !isWatchTarget && target.canSlides
                    val showShutter = !isWatchTarget && (target.platform == "ios" || target.platform == "android" || target.canCameraShutter)
                    val showTorch = !isWatchTarget && (target.platform == "ios" || target.platform == "android" || target.canTorch)
                    val showShortcuts = !isWatchTarget && (target.platform == "macos" || target.platform == "ios" || target.canShortcuts)
                    val showLock = target.platform == "windows" || target.platform == "linux" || target.canLock

                    HierarchicalFocusCoordinator(requiresFocus = { true }) {
                        ScreenScaffold(scrollState = dialogColumnState) {
                            ScalingLazyColumn(
                                columnState = dialogColumnState,
                                modifier = Modifier.fillMaxSize()
                            ) {
                                item {
                                    Text(
                                        text = target.displayName,
                                        fontSize = 13.sp,
                                        fontWeight = FontWeight.Bold,
                                        color = Color(0xFF00E5FF),
                                        maxLines = 1,
                                        overflow = TextOverflow.Ellipsis
                                    )
                                }

                                if (statusBanner != null) {
                                    item {
                                        Text(
                                            text = statusBanner ?: "",
                                            fontSize = 10.sp,
                                            color = Color(0xFF00E5FF),
                                            maxLines = 2,
                                            lineHeight = 13.sp
                                        )
                                    }
                                }

                                item {
                                    Row(
                                        horizontalArrangement = Arrangement.spacedBy(6.dp),
                                        modifier = Modifier.fillMaxWidth(0.92f)
                                    ) {
                                        PillActionChip(
                                            icon = Icons.Filled.NotificationsActive,
                                            label = "Ring",
                                            tint = Color(0xFFFF9F0A),
                                            bgColor = Color(0x33FF9F0A),
                                            modifier = Modifier.weight(1f)
                                        ) {
                                            SoundAndHapticFeedback.playClick(context, view)
                                            scope.launch { repo.sendFindPing(target.deviceKey) }
                                        }
                                        PillActionChip(
                                            icon = Icons.Filled.Vibration,
                                            label = "Nudge",
                                            tint = Color(0xFF60A5FA),
                                            bgColor = Color(0x283A82F6),
                                            modifier = Modifier.weight(1f)
                                        ) {
                                            SoundAndHapticFeedback.playClick(context, view)
                                            scope.launch { repo.sendHapticNudge(targetKey = target.deviceKey) }
                                        }
                                    }
                                }

                                if (showVeil) {
                                    item {
                                        PillActionChip(
                                            icon = if (target.loreenVeil) Icons.Filled.Visibility else Icons.Filled.VisibilityOff,
                                            label = if (target.loreenVeil) "Lift Veil" else "Enable Veil",
                                            tint = Color(0xFF00E5FF),
                                            bgColor = Color(0x2800E5FF),
                                            modifier = Modifier.fillMaxWidth(0.92f)
                                        ) {
                                            SoundAndHapticFeedback.playClick(context, view)
                                            scope.launch { repo.toggleLoreenVeilOnDevice(target.deviceKey, !target.loreenVeil) }
                                        }
                                    }
                                }

                                if (showScreenDir) {
                                    item {
                                        Row(horizontalArrangement = Arrangement.spacedBy(6.dp), modifier = Modifier.fillMaxWidth(0.92f)) {
                                            PillActionChip(icon = Icons.Filled.Home, label = "Home", modifier = Modifier.weight(1f)) {
                                                SoundAndHapticFeedback.playClick(context, view)
                                                scope.launch { repo.sendScreenDirector("dashboard", target.deviceKey) }
                                            }
                                            PillActionChip(icon = Icons.Filled.AutoAwesome, label = "Habits", modifier = Modifier.weight(1f)) {
                                                SoundAndHapticFeedback.playClick(context, view)
                                                scope.launch { repo.sendScreenDirector("habits", target.deviceKey) }
                                            }
                                        }
                                    }
                                    item {
                                        Row(horizontalArrangement = Arrangement.spacedBy(6.dp), modifier = Modifier.fillMaxWidth(0.92f)) {
                                            PillActionChip(icon = Icons.Filled.Favorite, label = "Health", modifier = Modifier.weight(1f)) {
                                                SoundAndHapticFeedback.playClick(context, view)
                                                scope.launch { repo.sendScreenDirector("health", target.deviceKey) }
                                            }
                                            PillActionChip(icon = Icons.Filled.Checklist, label = "TagDoS", modifier = Modifier.weight(1f)) {
                                                SoundAndHapticFeedback.playClick(context, view)
                                                scope.launch { repo.sendScreenDirector("tagdos", target.deviceKey) }
                                            }
                                        }
                                    }
                                    item {
                                        Row(horizontalArrangement = Arrangement.spacedBy(6.dp), modifier = Modifier.fillMaxWidth(0.92f)) {
                                            PillActionChip(icon = Icons.Filled.AttachMoney, label = "Finances", modifier = Modifier.weight(1f)) {
                                                SoundAndHapticFeedback.playClick(context, view)
                                                scope.launch { repo.sendScreenDirector("finances", target.deviceKey) }
                                            }
                                            PillActionChip(icon = Icons.Filled.Cloud, label = "Weather", modifier = Modifier.weight(1f)) {
                                                SoundAndHapticFeedback.playClick(context, view)
                                                scope.launch { repo.sendScreenDirector("weather", target.deviceKey) }
                                            }
                                        }
                                    }
                                    item {
                                        Row(horizontalArrangement = Arrangement.spacedBy(6.dp), modifier = Modifier.fillMaxWidth(0.92f)) {
                                            PillActionChip(icon = Icons.Filled.NightsStay, label = "Cosmos", modifier = Modifier.weight(1f)) {
                                                SoundAndHapticFeedback.playClick(context, view)
                                                scope.launch { repo.sendScreenDirector("cosmos", target.deviceKey) }
                                            }
                                            PillActionChip(icon = Icons.Filled.Article, label = "News", modifier = Modifier.weight(1f)) {
                                                SoundAndHapticFeedback.playClick(context, view)
                                                scope.launch { repo.sendScreenDirector("news", target.deviceKey) }
                                            }
                                        }
                                    }
                                    item {
                                        Row(horizontalArrangement = Arrangement.spacedBy(6.dp), modifier = Modifier.fillMaxWidth(0.92f)) {
                                            PillActionChip(icon = Icons.Filled.Public, label = "Prism", modifier = Modifier.weight(1f)) {
                                                SoundAndHapticFeedback.playClick(context, view)
                                                scope.launch { repo.sendScreenDirector("prism", target.deviceKey) }
                                            }
                                            if (target.platform == "windows") {
                                                PillActionChip(icon = Icons.Filled.CalendarMonth, label = "Calendar", modifier = Modifier.weight(1f)) {
                                                    SoundAndHapticFeedback.playClick(context, view)
                                                    scope.launch { repo.sendScreenDirector("calendar", target.deviceKey) }
                                                }
                                            }
                                        }
                                    }
                                } else if (isWatchTarget) {
                                    item {
                                        Row(horizontalArrangement = Arrangement.spacedBy(6.dp), modifier = Modifier.fillMaxWidth(0.92f)) {
                                            PillActionChip(icon = Icons.Filled.Home, label = "Home", modifier = Modifier.weight(1f)) {
                                                SoundAndHapticFeedback.playClick(context, view)
                                                scope.launch { repo.sendScreenDirector("dashboard", target.deviceKey) }
                                            }
                                            PillActionChip(icon = Icons.Filled.WaterDrop, label = "Bubbles", modifier = Modifier.weight(1f)) {
                                                SoundAndHapticFeedback.playClick(context, view)
                                                scope.launch { repo.sendScreenDirector("bubbles", target.deviceKey) }
                                            }
                                        }
                                    }
                                    item {
                                        Row(horizontalArrangement = Arrangement.spacedBy(6.dp), modifier = Modifier.fillMaxWidth(0.92f)) {
                                            PillActionChip(icon = Icons.Filled.LocalFireDepartment, label = "Smokes", modifier = Modifier.weight(1f)) {
                                                SoundAndHapticFeedback.playClick(context, view)
                                                scope.launch { repo.sendScreenDirector("smokes", target.deviceKey) }
                                            }
                                            PillActionChip(icon = Icons.Filled.Checklist, label = "TagDoS", modifier = Modifier.weight(1f)) {
                                                SoundAndHapticFeedback.playClick(context, view)
                                                scope.launch { repo.sendScreenDirector("tagdos", target.deviceKey) }
                                            }
                                        }
                                    }
                                    item {
                                        Row(horizontalArrangement = Arrangement.spacedBy(6.dp), modifier = Modifier.fillMaxWidth(0.92f)) {
                                            PillActionChip(icon = Icons.Filled.Favorite, label = "Pulse", modifier = Modifier.weight(1f)) {
                                                SoundAndHapticFeedback.playClick(context, view)
                                                scope.launch { repo.sendScreenDirector("pulse", target.deviceKey) }
                                            }
                                            PillActionChip(icon = Icons.Filled.PieChart, label = "Orbit", modifier = Modifier.weight(1f)) {
                                                SoundAndHapticFeedback.playClick(context, view)
                                                scope.launch { repo.sendScreenDirector("orbit", target.deviceKey) }
                                            }
                                        }
                                    }
                                    item {
                                        PillActionChip(icon = Icons.Filled.Hub, label = "Mesh", modifier = Modifier.fillMaxWidth(0.92f)) {
                                            SoundAndHapticFeedback.playClick(context, view)
                                            scope.launch { repo.sendScreenDirector("constellation", target.deviceKey) }
                                        }
                                    }
                                }

                                if (showVol) {
                                    item {
                                        PillActionChip(
                                            icon = Icons.Filled.Tune,
                                            label = "Crown Vol · $rotaryVol%",
                                            tint = Color(0xFF00E5FF),
                                            bgColor = Color(0x2200E5FF),
                                            modifier = Modifier.fillMaxWidth(0.92f)
                                        ) {
                                            SoundAndHapticFeedback.playClick(context, view)
                                            crownVolMode = true
                                        }
                                    }

                                    item {
                                        val isTargetMuted = mutedDevices.contains(target.deviceKey)
                                        Row(
                                            horizontalArrangement = Arrangement.spacedBy(6.dp),
                                            modifier = Modifier.fillMaxWidth(0.92f)
                                        ) {
                                            IconPillChip(
                                                icon = Icons.Filled.Remove,
                                                contentDescription = "Volume Down",
                                                modifier = Modifier.weight(1f)
                                            ) {
                                                SoundAndHapticFeedback.playClick(context, view)
                                                rotaryVol = (rotaryVol - 10).coerceIn(0, 100)
                                                scope.launch { repo.sendVolume(delta = -10, targetKey = target.deviceKey) }
                                            }
                                            IconPillChip(
                                                icon = if (isTargetMuted) Icons.Filled.VolumeOff else Icons.Filled.VolumeUp,
                                                contentDescription = if (isTargetMuted) "Unmute" else "Mute",
                                                tint = if (isTargetMuted) Color(0xFFFF453A) else Color(0xFF00E5FF),
                                                bgColor = if (isTargetMuted) Color(0x33FF453A) else Color(0xFF1A2234),
                                                modifier = Modifier.weight(1f)
                                            ) {
                                                SoundAndHapticFeedback.playClick(context, view)
                                                scope.launch { repo.toggleMute(target.deviceKey) }
                                            }
                                            IconPillChip(
                                                icon = Icons.Filled.Add,
                                                contentDescription = "Volume Up",
                                                modifier = Modifier.weight(1f)
                                            ) {
                                                SoundAndHapticFeedback.playClick(context, view)
                                                rotaryVol = (rotaryVol + 10).coerceIn(0, 100)
                                                scope.launch { repo.sendVolume(delta = 10, targetKey = target.deviceKey) }
                                            }
                                        }
                                    }
                                }

                                if (showMedia) {
                                    item {
                                        Row(
                                            horizontalArrangement = Arrangement.spacedBy(6.dp),
                                            modifier = Modifier.fillMaxWidth(0.92f)
                                        ) {
                                            IconPillChip(
                                                icon = Icons.Filled.SkipPrevious,
                                                contentDescription = "Previous",
                                                modifier = Modifier.weight(1f)
                                            ) {
                                                SoundAndHapticFeedback.playClick(context, view)
                                                scope.launch { repo.sendMedia("previous", target.deviceKey) }
                                            }
                                            IconPillChip(
                                                icon = Icons.Filled.PlayArrow,
                                                contentDescription = "Play/Pause",
                                                modifier = Modifier.weight(1f)
                                            ) {
                                                SoundAndHapticFeedback.playClick(context, view)
                                                scope.launch { repo.sendMedia("play_pause", target.deviceKey) }
                                            }
                                            IconPillChip(
                                                icon = Icons.Filled.SkipNext,
                                                contentDescription = "Next",
                                                modifier = Modifier.weight(1f)
                                            ) {
                                                SoundAndHapticFeedback.playClick(context, view)
                                                scope.launch { repo.sendMedia("next", target.deviceKey) }
                                            }
                                        }
                                    }
                                }

                                if (showSlides) {
                                    item {
                                        Row(
                                            horizontalArrangement = Arrangement.spacedBy(6.dp),
                                            modifier = Modifier.fillMaxWidth(0.92f)
                                        ) {
                                            PillActionChip(
                                                icon = Icons.Filled.ChevronLeft,
                                                label = "Prev",
                                                modifier = Modifier.weight(1f)
                                            ) {
                                                SoundAndHapticFeedback.playClick(context, view)
                                                scope.launch { repo.sendSlide("prev", target.deviceKey) }
                                            }
                                            PillActionChip(
                                                icon = Icons.Filled.ChevronRight,
                                                label = "Next",
                                                modifier = Modifier.weight(1f)
                                            ) {
                                                SoundAndHapticFeedback.playClick(context, view)
                                                scope.launch { repo.sendSlide("next", target.deviceKey) }
                                            }
                                        }
                                    }
                                }

                                if (showShutter) {
                                    item {
                                        Row(
                                            horizontalArrangement = Arrangement.spacedBy(6.dp),
                                            modifier = Modifier.fillMaxWidth(0.92f)
                                        ) {
                                            PillActionChip(
                                                icon = Icons.Filled.CameraAlt,
                                                label = "Snap",
                                                modifier = Modifier.weight(1f)
                                            ) {
                                                SoundAndHapticFeedback.playClick(context, view)
                                                scope.launch { repo.sendCameraShutter("snap", 0, target.deviceKey) }
                                            }
                                            PillActionChip(
                                                icon = Icons.Filled.Timer,
                                                label = "3s",
                                                modifier = Modifier.weight(1f)
                                            ) {
                                                SoundAndHapticFeedback.playClick(context, view)
                                                scope.launch { repo.sendCameraShutter("snap", 3, target.deviceKey) }
                                            }
                                        }
                                    }
                                }

                                if (showTorch) {
                                    item {
                                        val lit = target.torchOn == true
                                        PillActionChip(
                                            icon = if (lit) Icons.Filled.FlashlightOn else Icons.Filled.FlashlightOff,
                                            label = if (lit) "Torch ON" else "Torch",
                                            tint = if (lit) Color(0xFFFFD60A) else Color.White,
                                            bgColor = if (lit) Color(0x33FFD60A) else Color(0xFF1A2234),
                                            modifier = Modifier.fillMaxWidth(0.92f)
                                        ) {
                                            SoundAndHapticFeedback.playClick(context, view)
                                            scope.launch { repo.sendTorchToggle(targetKey = target.deviceKey) }
                                        }
                                    }
                                }

                                if (showShortcuts) {
                                    item {
                                        val p1 = if (target.platform == "macos") "Lock Mac" else "Focus"
                                        val p2 = if (target.platform == "macos") "Focus" else "Low Power"
                                        Row(
                                            horizontalArrangement = Arrangement.spacedBy(6.dp),
                                            modifier = Modifier.fillMaxWidth(0.92f)
                                        ) {
                                            PillActionChip(
                                                icon = Icons.Filled.Bolt,
                                                label = p1,
                                                tint = Color(0xFF00E5FF),
                                                bgColor = Color(0x2200E5FF),
                                                modifier = Modifier.weight(1f)
                                            ) {
                                                SoundAndHapticFeedback.playClick(context, view)
                                                scope.launch { repo.sendShortcutRun(p1, target.deviceKey) }
                                            }
                                            PillActionChip(
                                                icon = Icons.Filled.Bolt,
                                                label = p2,
                                                tint = Color(0xFF00E5FF),
                                                bgColor = Color(0x2200E5FF),
                                                modifier = Modifier.weight(1f)
                                            ) {
                                                SoundAndHapticFeedback.playClick(context, view)
                                                scope.launch { repo.sendShortcutRun(p2, target.deviceKey) }
                                            }
                                        }
                                    }
                                }

                                if (showLock) {
                                    item {
                                        PillActionChip(
                                            icon = Icons.Filled.Lock,
                                            label = "Lock PC",
                                            tint = Color(0xFFFF453A),
                                            bgColor = Color(0x33FF453A),
                                            modifier = Modifier.fillMaxWidth(0.92f)
                                        ) {
                                            SoundAndHapticFeedback.playClick(context, view)
                                            scope.launch { repo.sendLockDevice(target.deviceKey) }
                                        }
                                    }
                                }

                                item {
                                    PillActionChip(
                                        icon = Icons.AutoMirrored.Filled.Send,
                                        label = "Quick Drop",
                                        tint = Color(0xFF00E5FF),
                                        bgColor = Color(0x2200E5FF),
                                        modifier = Modifier.fillMaxWidth(0.92f)
                                    ) {
                                        SoundAndHapticFeedback.playClick(context, view)
                                        quickDropTarget = target
                                    }
                                }
                            }
                        }
                    }
                }
            }
        }
    }

    val composerTarget = quickDropTarget
    Dialog(
        showDialog = composerTarget != null,
        onDismissRequest = {
            quickDropText = ""
            quickDropTarget = null
        }
    ) {
        if (composerTarget != null) {
            Box(
                modifier = Modifier
                    .fillMaxSize()
                    .background(Color.Black)
                    .padding(horizontal = 16.dp),
                contentAlignment = Alignment.Center
            ) {
                Column(
                    horizontalAlignment = Alignment.CenterHorizontally,
                    verticalArrangement = Arrangement.spacedBy(8.dp),
                    modifier = Modifier.fillMaxWidth()
                ) {
                    Text(
                        text = "Drop → ${composerTarget.displayName}",
                        fontSize = 11.sp,
                        fontWeight = FontWeight.Bold,
                        color = Color(0xFF00E5FF),
                        maxLines = 1,
                        overflow = TextOverflow.Ellipsis
                    )
                    Box(
                        modifier = Modifier
                            .fillMaxWidth()
                            .clip(RoundedCornerShape(14.dp))
                            .background(Color(0xFF1A2234))
                            .border(1.dp, Color(0xFF00E5FF).copy(alpha = 0.45f), RoundedCornerShape(14.dp))
                            .padding(horizontal = 10.dp, vertical = 8.dp)
                    ) {
                        if (quickDropText.isEmpty()) {
                            Text(
                                text = "Voice / keyboard note...",
                                fontSize = 12.sp,
                                color = Color.White.copy(alpha = 0.4f)
                            )
                        }
                        BasicTextField(
                            value = quickDropText,
                            onValueChange = { quickDropText = it },
                            singleLine = true,
                            textStyle = TextStyle(color = Color.White, fontSize = 12.sp),
                            cursorBrush = SolidColor(Color(0xFF00E5FF)),
                            keyboardOptions = KeyboardOptions(imeAction = ImeAction.Send),
                            keyboardActions = KeyboardActions(
                                onSend = {
                                    val msg = quickDropText.trim()
                                    if (msg.isNotEmpty()) {
                                        quickDropText = ""
                                        quickDropTarget = null
                                        scope.launch { repo.sendQuickDrop(msg, composerTarget.deviceKey) }
                                    }
                                }
                            ),
                            modifier = Modifier.fillMaxWidth()
                        )
                    }
                    Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                        PillActionChip(
                            icon = Icons.Filled.Close,
                            label = "Cancel",
                            modifier = Modifier.weight(1f)
                        ) {
                            quickDropText = ""
                            quickDropTarget = null
                        }
                        PillActionChip(
                            icon = Icons.AutoMirrored.Filled.Send,
                            label = "Send",
                            tint = Color(0xFF00E5FF),
                            bgColor = Color(0x2800E5FF),
                            modifier = Modifier.weight(1f)
                        ) {
                            val msg = quickDropText.trim()
                            if (msg.isNotEmpty()) {
                                quickDropText = ""
                                quickDropTarget = null
                                SoundAndHapticFeedback.playClick(context, view)
                                scope.launch { repo.sendQuickDrop(msg, composerTarget.deviceKey) }
                            }
                        }
                    }
                }
            }
        }
    }
}

@Composable
private fun CrownVolumeOverlay(
    target: WearOrbitDeviceUi,
    volume: Int,
    isMuted: Boolean,
    onVolumeChange: (Int) -> Unit,
    onCommitVolume: (Int) -> Unit,
    onToggleMute: () -> Unit,
    onDone: () -> Unit
) {
    val focusRequester = remember(target.deviceKey) { FocusRequester() }
    val currentVol by rememberUpdatedState(volume)
    val coroutineScope = rememberCoroutineScope()
    var rotaryAccum by remember { mutableFloatStateOf(0f) }
    var debounceJob by remember { mutableStateOf<Job?>(null) }

    LaunchedEffect(Unit) {
        runCatching { focusRequester.requestFocus() }
    }
    DisposableEffect(Unit) {
        onDispose { debounceJob?.cancel() }
    }

    val accent = if (isMuted) Color(0xFFFF453A) else Color(0xFF00E5FF)

    Box(
        modifier = Modifier
            .fillMaxSize()
            .background(Color.Black)
            .onRotaryScrollEvent { ev ->
                rotaryAccum += ev.verticalScrollPixels
                val threshold = 36f
                val steps = (rotaryAccum / threshold).toInt()
                if (steps != 0) {
                    rotaryAccum -= steps * threshold
                    val next = (currentVol + steps * 5).coerceIn(0, 100)
                    if (next != currentVol) {
                        onVolumeChange(next)
                        debounceJob?.cancel()
                        debounceJob = coroutineScope.launch {
                            delay(150L)
                            onCommitVolume(next)
                        }
                    }
                }
                true
            }
            .focusRequester(focusRequester)
            .focusable(),
        contentAlignment = Alignment.Center
    ) {
        Canvas(
            modifier = Modifier
                .fillMaxSize()
                .padding(10.dp)
        ) {
            val stroke = Stroke(width = 6.dp.toPx(), cap = StrokeCap.Round)
            drawArc(
                color = Color.White.copy(alpha = 0.12f),
                startAngle = 0f,
                sweepAngle = 360f,
                useCenter = false,
                style = stroke
            )
            drawArc(
                color = accent,
                startAngle = -90f,
                sweepAngle = 360f * (volume.coerceIn(0, 100) / 100f),
                useCenter = false,
                style = stroke
            )
        }

        Column(
            horizontalAlignment = Alignment.CenterHorizontally,
            verticalArrangement = Arrangement.Center,
            modifier = Modifier
                .fillMaxSize()
                .padding(horizontal = 24.dp, vertical = 20.dp)
        ) {
            Spacer(Modifier.weight(1f))
            Text(
                text = target.displayName,
                fontSize = 11.sp,
                fontWeight = FontWeight.SemiBold,
                color = Color.White.copy(alpha = 0.78f),
                maxLines = 1,
                overflow = TextOverflow.Ellipsis
            )
            Spacer(Modifier.height(2.dp))
            Text(
                text = "$volume%",
                fontSize = 30.sp,
                fontWeight = FontWeight.Bold,
                color = accent
            )
            Text(
                text = "TURN CROWN",
                fontSize = 9.sp,
                fontWeight = FontWeight.Bold,
                letterSpacing = 0.8.sp,
                color = Color.White.copy(alpha = 0.55f)
            )
            Spacer(Modifier.weight(1f))
            Row(
                horizontalArrangement = Arrangement.spacedBy(8.dp),
                verticalAlignment = Alignment.CenterVertically
            ) {
                IconPillChip(
                    icon = if (isMuted) Icons.Filled.VolumeOff else Icons.Filled.VolumeUp,
                    contentDescription = if (isMuted) "Unmute" else "Mute",
                    tint = if (isMuted) Color(0xFFFF453A) else Color(0xFF00E5FF),
                    bgColor = if (isMuted) Color(0x33FF453A) else Color(0xFF1A2234),
                    modifier = Modifier.width(46.dp),
                    onClick = onToggleMute
                )
                PillActionChip(
                    icon = Icons.Filled.Tune,
                    label = "Done",
                    tint = Color.Black,
                    bgColor = Color(0xFF00E5FF),
                    onClick = onDone
                )
            }
        }
    }
}

@Composable
private fun PillActionChip(
    icon: ImageVector,
    label: String,
    modifier: Modifier = Modifier,
    tint: Color = Color.White,
    bgColor: Color = Color(0xFF1A2234),
    onClick: () -> Unit
) {
    Row(
        modifier = modifier
            .height(34.dp)
            .clip(RoundedCornerShape(17.dp))
            .background(bgColor)
            .border(1.dp, Color.White.copy(alpha = 0.08f), RoundedCornerShape(17.dp))
            .clickable(onClick = onClick)
            .padding(horizontal = 8.dp),
        verticalAlignment = Alignment.CenterVertically,
        horizontalArrangement = Arrangement.Center
    ) {
        Icon(
            imageVector = icon,
            contentDescription = null,
            tint = tint,
            modifier = Modifier.size(13.dp)
        )
        Spacer(Modifier.width(4.dp))
        Text(
            text = label,
            fontSize = 10.5.sp,
            fontWeight = FontWeight.SemiBold,
            color = tint,
            maxLines = 1,
            softWrap = false,
            overflow = TextOverflow.Ellipsis
        )
    }
}

@Composable
private fun IconPillChip(
    icon: ImageVector,
    contentDescription: String,
    modifier: Modifier = Modifier,
    tint: Color = Color.White,
    bgColor: Color = Color(0xFF1A2234),
    onClick: () -> Unit
) {
    Box(
        modifier = modifier
            .height(34.dp)
            .clip(RoundedCornerShape(17.dp))
            .background(bgColor)
            .border(1.dp, Color.White.copy(alpha = 0.08f), RoundedCornerShape(17.dp))
            .clickable(onClick = onClick),
        contentAlignment = Alignment.Center
    ) {
        Icon(
            imageVector = icon,
            contentDescription = contentDescription,
            tint = tint,
            modifier = Modifier.size(16.dp)
        )
    }
}

internal fun platformIcon(platform: String): ImageVector = when (platform) {
    "ios" -> Icons.Filled.PhoneIphone
    "android" -> Icons.Filled.PhoneAndroid
    "macos" -> Icons.Filled.LaptopMac
    "windows" -> Icons.Filled.Devices
    "linux" -> Icons.Filled.Devices
    else -> Icons.Filled.Watch
}
