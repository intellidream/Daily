package com.intellidream.daily.wearos.presentation.constellation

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
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.Devices
import androidx.compose.material.icons.filled.LaptopMac
import androidx.compose.material.icons.filled.PhoneAndroid
import androidx.compose.material.icons.filled.PhoneIphone
import androidx.compose.material.icons.filled.Refresh
import androidx.compose.material.icons.filled.Visibility
import androidx.compose.material.icons.filled.VisibilityOff
import androidx.compose.material.icons.filled.Watch
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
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
import androidx.compose.ui.focus.FocusRequester
import androidx.compose.ui.focus.focusRequester
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.input.rotary.onRotaryScrollEvent
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalView
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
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
import com.intellidream.daily.wearos.util.SoundAndHapticFeedback
import kotlinx.coroutines.launch

@OptIn(ExperimentalHorologistApi::class)
@Composable
fun ConstellationScreen(isPageActive: Boolean = true) {
    val context = LocalContext.current
    val view = LocalView.current
    val repo = remember { WatchConstellationRepository.getInstance(context) }

    val devices by repo.devices.collectAsState()
    val isConnected by repo.isConnected.collectAsState()
    val statusBanner by repo.statusBanner.collectAsState()
    val globalVeilOn by repo.globalLoreenVeilOn.collectAsState()
    val ackPulse by repo.hapticAckPulse.collectAsState()

    var selectedTarget by remember { mutableStateOf<WearOrbitDeviceUi?>(null) }
    val scope = rememberCoroutineScope()
    val columnState = rememberResponsiveColumnState(
        rotaryMode = ScalingLazyColumnState.RotaryMode.Scroll
    )

    // Strictly on-demand connection tied to active page visibility
    LaunchedEffect(isPageActive) {
        if (isPageActive) repo.onScreenActive()
        else repo.onScreenInactive()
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

            item {
                Row(
                    horizontalArrangement = Arrangement.spacedBy(6.dp),
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Button(
                        onClick = {
                            SoundAndHapticFeedback.playClick(context, view)
                            scope.launch { repo.broadcastLoreenVeilAll(!globalVeilOn) }
                        },
                        colors = ButtonDefaults.buttonColors(
                            backgroundColor = Color(0x2800E5FF),
                            contentColor = Color(0xFF00E5FF)
                        ),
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
                                text = if (globalVeilOn) "Unveil" else "Veil All",
                                fontSize = 11.sp,
                                fontWeight = FontWeight.SemiBold,
                                maxLines = 1,
                                softWrap = false
                            )
                        }
                    }

                    Button(
                        onClick = {
                            SoundAndHapticFeedback.playClick(context, view)
                            repo.refreshNow()
                        },
                        colors = ButtonDefaults.buttonColors(
                            backgroundColor = Color(0xFF1A2234),
                            contentColor = Color.White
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
                            .clip(RoundedCornerShape(14.dp))
                            .background(Color(0xFF141B2B))
                            .border(
                                1.dp,
                                if (dev.isOnline) Color(0xFF00E5FF).copy(alpha = 0.28f) else Color.White.copy(alpha = 0.08f),
                                RoundedCornerShape(14.dp)
                            )
                            .clickable(enabled = !dev.isLocal) {
                                SoundAndHapticFeedback.playClick(context, view)
                                selectedTarget = dev
                            }
                            .padding(horizontal = 10.dp, vertical = 8.dp),
                        verticalAlignment = Alignment.CenterVertically
                    ) {
                        Icon(
                            imageVector = icon,
                            contentDescription = null,
                            tint = if (dev.isOnline) Color(0xFF00E5FF) else Color.Gray,
                            modifier = Modifier.size(16.dp)
                        )
                        Spacer(Modifier.width(7.dp))
                        Column(modifier = Modifier.weight(1f)) {
                            Text(
                                text = dev.displayName,
                                fontSize = 12.sp,
                                fontWeight = FontWeight.SemiBold,
                                color = Color.White,
                                maxLines = 1,
                                overflow = TextOverflow.Ellipsis
                            )
                            Text(
                                text = dev.subtitle,
                                fontSize = 10.sp,
                                color = if (dev.isOnline) Color(0xFF00E676) else Color.Gray,
                                maxLines = 2,
                                lineHeight = 12.sp,
                                overflow = TextOverflow.Ellipsis
                            )
                        }
                        dev.batteryLabel?.let { bat ->
                            Spacer(Modifier.width(4.dp))
                            Text(
                                text = bat,
                                fontSize = 10.5.sp,
                                fontWeight = FontWeight.Bold,
                                color = if (dev.isLowBattery) Color(0xFFFF453A) else Color.White.copy(alpha = 0.75f),
                                maxLines = 1,
                                softWrap = false
                            )
                        }
                    }
                }
            }
        }
    }

    val target = selectedTarget
    Dialog(
        showDialog = target != null,
        onDismissRequest = { selectedTarget = null }
    ) {
        if (target != null) {
            var rotaryVol by remember(target.deviceKey) { mutableIntStateOf(50) }
            val rotaryFocus = remember(target.deviceKey) { FocusRequester() }
            LaunchedEffect(target.deviceKey) {
                runCatching { rotaryFocus.requestFocus() }
            }
            Column(
                modifier = Modifier
                    .fillMaxSize()
                    .background(Color.Black)
                    .focusRequester(rotaryFocus)
                    .onRotaryScrollEvent { ev ->
                        val step = if (ev.verticalScrollPixels > 0f) 5 else -5
                        val next = (rotaryVol + step).coerceIn(0, 100)
                        if (next != rotaryVol) {
                            rotaryVol = next
                            SoundAndHapticFeedback.playClick(context, view)
                            scope.launch { repo.sendVolume(level = next, targetKey = target.deviceKey) }
                        }
                        true
                    }
                    .focusable()
                    .verticalScroll(rememberScrollState())
                    .padding(horizontal = 14.dp, vertical = 20.dp),
                horizontalAlignment = Alignment.CenterHorizontally,
                verticalArrangement = Arrangement.spacedBy(6.dp)
            ) {
                Text(
                    text = target.displayName,
                    fontSize = 13.sp,
                    fontWeight = FontWeight.Bold,
                    color = Color(0xFF00E5FF),
                    maxLines = 1,
                    overflow = TextOverflow.Ellipsis
                )

                Button(
                    onClick = {
                        SoundAndHapticFeedback.playClick(context, view)
                        scope.launch { repo.sendFindPing(target.deviceKey) }
                        selectedTarget = null
                    },
                    colors = ButtonDefaults.buttonColors(
                        backgroundColor = Color(0x33FF9F0A),
                        contentColor = Color(0xFFFF9F0A)
                    ),
                    modifier = Modifier.fillMaxWidth(0.88f).height(34.dp)
                ) {
                    Text(
                        text = "Ring Device",
                        fontSize = 11.5.sp,
                        fontWeight = FontWeight.Bold,
                        maxLines = 1,
                        softWrap = false
                    )
                }

                Button(
                    onClick = {
                        SoundAndHapticFeedback.playClick(context, view)
                        scope.launch { repo.toggleLoreenVeilOnDevice(target.deviceKey, !target.loreenVeil) }
                        selectedTarget = null
                    },
                    colors = ButtonDefaults.buttonColors(
                        backgroundColor = Color(0x2800E5FF),
                        contentColor = Color(0xFF00E5FF)
                    ),
                    modifier = Modifier.fillMaxWidth(0.88f).height(34.dp)
                ) {
                    Text(
                        text = if (target.loreenVeil) "Lift Veil" else "Enable Veil",
                        fontSize = 11.5.sp,
                        fontWeight = FontWeight.SemiBold,
                        maxLines = 1,
                        softWrap = false
                    )
                }

                Row(horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                    DirectorChip("Prism") {
                        SoundAndHapticFeedback.playClick(context, view)
                        scope.launch { repo.sendScreenDirector("prism", target.deviceKey) }
                        selectedTarget = null
                    }
                    DirectorChip("Cosmos") {
                        SoundAndHapticFeedback.playClick(context, view)
                        scope.launch { repo.sendScreenDirector("cosmos", target.deviceKey) }
                        selectedTarget = null
                    }
                }
                Row(horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                    DirectorChip("TagDoS") {
                        SoundAndHapticFeedback.playClick(context, view)
                        scope.launch { repo.sendScreenDirector("tagdos", target.deviceKey) }
                        selectedTarget = null
                    }
                    DirectorChip("Health") {
                        SoundAndHapticFeedback.playClick(context, view)
                        scope.launch { repo.sendScreenDirector("health", target.deviceKey) }
                        selectedTarget = null
                    }
                }

                Text(
                    text = "Rotary Volume · $rotaryVol%",
                    fontSize = 10.5.sp,
                    fontWeight = FontWeight.Bold,
                    color = Color(0xFF00E5FF),
                    maxLines = 1,
                    softWrap = false
                )
                Row(horizontalArrangement = Arrangement.spacedBy(5.dp)) {
                    DirectorChip("Vol -") {
                        SoundAndHapticFeedback.playClick(context, view)
                        rotaryVol = (rotaryVol - 10).coerceIn(0, 100)
                        scope.launch { repo.sendVolume(delta = -10, targetKey = target.deviceKey) }
                    }
                    DirectorChip("Mute") {
                        SoundAndHapticFeedback.playClick(context, view)
                        scope.launch { repo.sendVolume(muted = "toggle", targetKey = target.deviceKey) }
                    }
                    DirectorChip("Vol +") {
                        SoundAndHapticFeedback.playClick(context, view)
                        rotaryVol = (rotaryVol + 10).coerceIn(0, 100)
                        scope.launch { repo.sendVolume(delta = 10, targetKey = target.deviceKey) }
                    }
                }
                Row(horizontalArrangement = Arrangement.spacedBy(5.dp)) {
                    DirectorChip("⏮") {
                        SoundAndHapticFeedback.playClick(context, view)
                        scope.launch { repo.sendMedia("previous", target.deviceKey) }
                    }
                    DirectorChip("⏯") {
                        SoundAndHapticFeedback.playClick(context, view)
                        scope.launch { repo.sendMedia("play_pause", target.deviceKey) }
                    }
                    DirectorChip("⏭") {
                        SoundAndHapticFeedback.playClick(context, view)
                        scope.launch { repo.sendMedia("next", target.deviceKey) }
                    }
                }
                Row(horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                    DirectorChip("Slide ◀") {
                        SoundAndHapticFeedback.playClick(context, view)
                        scope.launch { repo.sendSlide("prev", target.deviceKey) }
                    }
                    DirectorChip("Slide ▶") {
                        SoundAndHapticFeedback.playClick(context, view)
                        scope.launch { repo.sendSlide("next", target.deviceKey) }
                    }
                }
                if (target.platform == "windows") {
                    Button(
                        onClick = {
                            SoundAndHapticFeedback.playClick(context, view)
                            scope.launch { repo.sendLockDevice(target.deviceKey) }
                            selectedTarget = null
                        },
                        colors = ButtonDefaults.buttonColors(
                            backgroundColor = Color(0x33FF453A),
                            contentColor = Color(0xFFFF453A)
                        ),
                        modifier = Modifier.fillMaxWidth(0.88f).height(34.dp)
                    ) {
                        Text(
                            text = "Lock PC",
                            fontSize = 11.5.sp,
                            fontWeight = FontWeight.Bold,
                            maxLines = 1,
                            softWrap = false
                        )
                    }
                }
            }
        }
    }
}

@Composable
private fun DirectorChip(label: String, onClick: () -> Unit) {
    Button(
        onClick = onClick,
        colors = ButtonDefaults.buttonColors(
            backgroundColor = Color(0xFF1A2234),
            contentColor = Color.White
        ),
        modifier = Modifier.height(32.dp)
    ) {
        Text(
            text = label,
            fontSize = 11.sp,
            fontWeight = FontWeight.SemiBold,
            maxLines = 1,
            softWrap = false,
            modifier = Modifier.padding(horizontal = 8.dp)
        )
    }
}

private fun platformIcon(platform: String): ImageVector = when (platform) {
    "ios" -> Icons.Filled.PhoneIphone
    "android" -> Icons.Filled.PhoneAndroid
    "macos" -> Icons.Filled.LaptopMac
    "windows" -> Icons.Filled.Devices
    else -> Icons.Filled.Watch
}
