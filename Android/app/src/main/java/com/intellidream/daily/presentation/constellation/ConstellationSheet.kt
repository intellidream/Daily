package com.intellidream.daily.presentation.constellation

import android.content.ClipData
import android.content.ClipboardManager
import android.content.ContentValues
import android.content.Context
import android.os.Build
import android.os.Environment
import android.provider.MediaStore
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.offset
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.rounded.Send
import androidx.compose.material.icons.rounded.AttachFile
import androidx.compose.material.icons.rounded.Bolt
import androidx.compose.material.icons.rounded.CameraAlt
import androidx.compose.material.icons.rounded.Close
import androidx.compose.material.icons.rounded.Computer
import androidx.compose.material.icons.rounded.ContentCopy
import androidx.compose.material.icons.rounded.ContentPaste
import androidx.compose.material.icons.rounded.Devices
import androidx.compose.material.icons.rounded.Lan
import androidx.compose.material.icons.rounded.LaptopMac
import androidx.compose.material.icons.rounded.Memory
import androidx.compose.material.icons.rounded.MusicNote
import androidx.compose.material.icons.rounded.Pause
import androidx.compose.material.icons.rounded.PhoneAndroid
import androidx.compose.material.icons.rounded.PhoneIphone
import androidx.compose.material.icons.rounded.PlayArrow
import androidx.compose.material.icons.rounded.Refresh
import androidx.compose.material.icons.rounded.SelfImprovement
import androidx.compose.material.icons.rounded.SkipNext
import androidx.compose.material.icons.rounded.SkipPrevious
import androidx.compose.material.icons.rounded.Visibility
import androidx.compose.material.icons.rounded.VisibilityOff
import androidx.compose.material.icons.rounded.VolumeDown
import androidx.compose.material.icons.rounded.VolumeOff
import androidx.compose.material.icons.rounded.VolumeUp
import androidx.compose.material.icons.rounded.Watch
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.ModalBottomSheet
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.OutlinedTextFieldDefaults
import androidx.compose.material3.Text
import androidx.compose.material3.rememberModalBottomSheetState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.hapticfeedback.HapticFeedbackType
import androidx.compose.ui.platform.LocalConfiguration
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalHapticFeedback
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import com.intellidream.daily.database.PrismRepository
import com.intellidream.daily.designsystem.LcarsFontFamily
import com.intellidream.daily.designsystem.LcarsSoundEngine
import com.intellidream.daily.designsystem.LcarsStardate
import com.intellidream.daily.designsystem.LocalDailySkin
import com.intellidream.daily.designsystem.LocalLcarsPalette
import com.intellidream.daily.designsystem.NavigationTab
import com.intellidream.daily.designsystem.ThemeColors
import com.intellidream.daily.model.AppSettings
import com.intellidream.daily.model.OrbitActivityState
import com.intellidream.daily.model.OrbitBatteryState
import com.intellidream.daily.model.OrbitConstellationDevice
import com.intellidream.daily.model.OrbitConstellationEngine
import com.intellidream.daily.model.OrbitDevicePlatform
import com.intellidream.daily.model.OrbitDropType
import com.intellidream.daily.model.OrbitNowPlaying
import com.intellidream.daily.network.OrbitConstellationService
import kotlinx.coroutines.launch

@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun ConstellationSheet(
    constellationService: OrbitConstellationService,
    prismRepository: PrismRepository,
    settings: AppSettings,
    onSelectTab: (NavigationTab) -> Unit,
    onDismiss: () -> Unit
) {
    val sheetState = rememberModalBottomSheetState(skipPartiallyExpanded = true)
    val devices by constellationService.devices.collectAsStateWithLifecycle()
    val drops by constellationService.incomingDrops.collectAsStateWithLifecycle()
    val isConnected by constellationService.isConnected.collectAsStateWithLifecycle()
    val lastAckToast by constellationService.lastAckToast.collectAsStateWithLifecycle()
    val lastStatusIsError by constellationService.lastStatusIsError.collectAsStateWithLifecycle()
    val activeBreathing by constellationService.activeBreathingSession.collectAsStateWithLifecycle()
    val aiOffloadResult by constellationService.lastAiOffloadResult.collectAsStateWithLifecycle()
    val isAiOffloadPending by constellationService.isAiOffloadPending.collectAsStateWithLifecycle()
    val lanEnabled by constellationService.lanFastLaneEnabled.collectAsStateWithLifecycle()
    val lanPeerCount by constellationService.lanPeerCount.collectAsStateWithLifecycle()
    val downloadingDropIds by constellationService.downloadingDropIds.collectAsStateWithLifecycle()
    val isUploadingFile by constellationService.isUploadingFile.collectAsStateWithLifecycle()
    val pendingCamInvite by constellationService.pendingCameraInvite.collectAsStateWithLifecycle()
    val scope = rememberCoroutineScope()
    val context = LocalContext.current
    val haptic = LocalHapticFeedback.current
    val isFoldable = LocalConfiguration.current.screenWidthDp >= 600

    var selectedTargetKey by remember { mutableStateOf<String?>(null) }
    var preferredMediaDeviceKey by remember { mutableStateOf<String?>(null) }
    var quickDropText by remember { mutableStateOf("") }
    var aiPromptText by remember { mutableStateOf("") }
    var showLocalCamera by remember { mutableStateOf(false) }
    var initialCameraShareTargetKey by remember { mutableStateOf<String?>(null) }
    val selectedTarget = remember(devices, selectedTargetKey) {
        devices.firstOrNull { it.deviceKey == selectedTargetKey && !it.isLocalDevice }
    }
    val isSelectedTargetWatch = selectedTarget?.platform == OrbitDevicePlatform.WATCHOS ||
        selectedTarget?.platform == OrbitDevicePlatform.WEAROS
    val filePickerLauncher = rememberLauncherForActivityResult(ActivityResultContracts.OpenDocument()) { uri ->
        if (uri != null) {
            scope.launch {
                constellationService.sendFileDrop(uri, selectedTargetKey)
            }
        }
    }
    val activeTab = remember(prismRepository) { prismRepository.activeTab() }

    val isLcars = LocalDailySkin.current.isLcars
    val palette = LocalLcarsPalette.current

    ModalBottomSheet(
        onDismissRequest = onDismiss,
        sheetState = sheetState,
        containerColor = if (isLcars) Color.Black else ThemeColors.panelSurface,
        contentColor = if (isLcars) palette.textBright else Color.White,
        dragHandle = {
            if (isLcars) {
                Row(
                    modifier = Modifier.padding(top = 12.dp, bottom = 6.dp),
                    horizontalArrangement = Arrangement.spacedBy(4.dp)
                ) {
                    Box(modifier = Modifier.width(36.dp).height(6.dp).clip(CircleShape).background(palette.primary))
                    Box(modifier = Modifier.width(18.dp).height(6.dp).clip(CircleShape).background(palette.secondary))
                }
            } else {
                Box(
                    modifier = Modifier
                        .padding(vertical = 12.dp)
                        .width(32.dp)
                        .height(4.dp)
                        .clip(CircleShape)
                        .background(Color.White.copy(alpha = 0.35f))
                )
            }
        }
    ) {
        Column(
            modifier = Modifier
                .fillMaxWidth()
                .navigationBarsPadding()
                .padding(horizontal = 18.dp, vertical = 8.dp)
                .verticalScroll(rememberScrollState()),
            verticalArrangement = Arrangement.spacedBy(12.dp)
        ) {
            if (isLcars) {
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.spacedBy(4.dp),
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Box(
                        modifier = Modifier
                            .weight(1.6f)
                            .height(16.dp)
                            .clip(CircleShape)
                            .background(palette.primary)
                            .padding(horizontal = 10.dp),
                        contentAlignment = Alignment.CenterStart
                    ) {
                        Text(
                            text = "SUBSPACE MESH",
                            color = palette.textOnPill,
                            fontFamily = LcarsFontFamily,
                            fontSize = 10.sp,
                            fontWeight = FontWeight.Bold,
                            maxLines = 1,
                            softWrap = false
                        )
                    }
                    Box(modifier = Modifier.weight(0.4f).height(16.dp).clip(CircleShape).background(palette.tertiary))
                    Box(
                        modifier = Modifier
                            .weight(1.0f)
                            .height(16.dp)
                            .clip(CircleShape)
                            .background(palette.secondary)
                            .padding(horizontal = 10.dp),
                        contentAlignment = Alignment.CenterEnd
                    ) {
                        Text(
                            text = LcarsStardate.currentString(),
                            color = palette.textOnPill,
                            fontFamily = LcarsFontFamily,
                            fontSize = 10.sp,
                            fontWeight = FontWeight.Bold,
                            maxLines = 1,
                            softWrap = false
                        )
                    }
                }
            }
            // Header
            Row(
                modifier = Modifier.fillMaxWidth(),
                verticalAlignment = Alignment.CenterVertically
            ) {
                Icon(
                    imageVector = Icons.Rounded.Devices,
                    contentDescription = null,
                    tint = if (isLcars) palette.primary else ThemeColors.accentCyan,
                    modifier = Modifier.size(20.dp)
                )
                Spacer(modifier = Modifier.width(8.dp))
                Column(modifier = Modifier.weight(1f)) {
                    Text(
                        text = if (isLcars) "ORBIT CONSTELLATION // MESH" else "Orbit Constellation",
                        fontFamily = if (isLcars) LcarsFontFamily else null,
                        fontSize = 17.sp,
                        fontWeight = FontWeight.Bold,
                        color = if (isLcars) palette.textBright else Color.White
                    )
                    Text(
                        text = if (isConnected) {
                            if (isLcars) "MESH LIVE · ${devices.count { it.isOnline }} ONLINE" else "Mesh Live · ${devices.count { it.isOnline }} online"
                        } else {
                            if (isLcars) "LINKING TO MESH..." else "Connecting to Mesh..."
                        },
                        fontFamily = if (isLcars) LcarsFontFamily else null,
                        fontSize = 11.5.sp,
                        color = if (isLcars) palette.secondary else Color.White.copy(alpha = 0.65f)
                    )
                }
                IconButton(onClick = {
                    if (isLcars) LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.SCAN)
                    haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                    scope.launch { constellationService.refreshFleetAndDrops() }
                }) {
                    Icon(
                        imageVector = Icons.Rounded.Refresh,
                        contentDescription = "Refresh",
                        tint = if (isLcars) palette.primary else ThemeColors.accentCyan
                    )
                }
            }

            if (!lastAckToast.isNullOrBlank()) {
                val tint = if (lastStatusIsError) Color(0xFFFF9F0A) else Color(0xFF34C759)
                Row(
                    modifier = Modifier
                        .fillMaxWidth()
                        .clip(RoundedCornerShape(12.dp))
                        .background(tint.copy(alpha = 0.16f))
                        .border(1.dp, tint.copy(alpha = 0.35f), RoundedCornerShape(12.dp))
                        .padding(horizontal = 12.dp, vertical = 8.dp),
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Text(
                        text = lastAckToast.orEmpty(),
                        fontSize = 12.sp,
                        fontWeight = FontWeight.SemiBold,
                        color = Color.White,
                        modifier = Modifier.weight(1f)
                    )
                    IconButton(
                        onClick = { constellationService.clearAckToast() },
                        modifier = Modifier.size(22.dp)
                    ) {
                        Icon(
                            imageVector = Icons.Rounded.Close,
                            contentDescription = "Dismiss",
                            tint = Color.White.copy(alpha = 0.65f),
                            modifier = Modifier.size(14.dp)
                        )
                    }
                }
            }

            // Active Target Bar
            val remoteOnline = devices.count { !it.isLocalDevice && it.isOnline }
            Row(
                modifier = Modifier
                    .fillMaxWidth()
                    .clip(RoundedCornerShape(10.dp))
                    .background(Color.White.copy(alpha = 0.06f))
                    .padding(horizontal = 12.dp, vertical = 7.dp),
                verticalAlignment = Alignment.CenterVertically
            ) {
                Text(
                    text = if (selectedTarget != null) {
                        "Target: ${selectedTarget.displayName}"
                    } else if (remoteOnline > 0) {
                        "Target: All Fleet ($remoteOnline online)"
                    } else {
                        "Target: 24h Drop Inbox (no remote online)"
                    },
                    fontSize = 11.5.sp,
                    color = Color.White.copy(alpha = 0.8f),
                    modifier = Modifier.weight(1f)
                )
                if (selectedTarget != null) {
                    Text(
                        text = "All Fleet",
                        fontSize = 11.sp,
                        fontWeight = FontWeight.Bold,
                        color = ThemeColors.accentCyan,
                        modifier = Modifier.clickable { selectedTargetKey = null }
                    )
                }
            }

            if (pendingCamInvite != null) {
                val inv = pendingCamInvite!!
                Row(
                    modifier = Modifier
                        .fillMaxWidth()
                        .clip(RoundedCornerShape(12.dp))
                        .background(ThemeColors.accentCyan.copy(alpha = 0.14f))
                        .border(1.dp, ThemeColors.accentCyan.copy(alpha = 0.45f), RoundedCornerShape(12.dp))
                        .padding(10.dp),
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(8.dp)
                ) {
                    Column(modifier = Modifier.weight(1f)) {
                        Text(
                            text = "${inv.sourceDeviceName} wants to share camera",
                            color = Color.White,
                            fontSize = 12.5.sp,
                            fontWeight = FontWeight.Bold
                        )
                        Text(
                            text = "LAN Fast Lane auto-connects (0 B egress)",
                            color = Color.White.copy(alpha = 0.7f),
                            fontSize = 11.sp
                        )
                    }
                    Text(
                        text = "Accept",
                        color = Color.Black,
                        fontSize = 11.5.sp,
                        fontWeight = FontWeight.Bold,
                        modifier = Modifier
                            .clip(CircleShape)
                            .background(Color(0xFF34C759))
                            .clickable {
                                haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                                scope.launch {
                                    constellationService.acceptCameraShare(inv)
                                    onDismiss()
                                }
                            }
                            .padding(horizontal = 12.dp, vertical = 6.dp)
                    )
                    Text(
                        text = "Decline",
                        color = Color.White.copy(alpha = 0.85f),
                        fontSize = 11.5.sp,
                        modifier = Modifier
                            .clip(CircleShape)
                            .background(Color.White.copy(alpha = 0.12f))
                            .clickable {
                                scope.launch { constellationService.declineCameraShare(inv) }
                            }
                            .padding(horizontal = 10.dp, vertical = 6.dp)
                    )
                }
            }

            // Global Continuity Bar
            Row(
                modifier = Modifier
                    .fillMaxWidth()
                    .horizontalScroll(rememberScrollState()),
                horizontalArrangement = Arrangement.spacedBy(8.dp)
            ) {
                val isVeiled = settings.loreenVeilEnabled
                ActionChip(
                    icon = if (isVeiled) Icons.Rounded.VisibilityOff else Icons.Rounded.Visibility,
                    label = if (isVeiled) "Veil Active (All)" else "Loreen Veil All",
                    accent = ThemeColors.accentCyan,
                    highlighted = isVeiled
                ) {
                    haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                    scope.launch { constellationService.broadcastLoreenVeilAll(!isVeiled) }
                }

                ActionChip(
                    icon = Icons.Rounded.ContentPaste,
                    label = "Drop Clipboard",
                    accent = Color.White,
                    highlighted = false
                ) {
                    haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                    val cm = context.getSystemService(Context.CLIPBOARD_SERVICE) as? ClipboardManager
                    val clip = cm?.primaryClip?.getItemAt(0)?.coerceToText(context)?.toString()?.trim().orEmpty()
                    if (clip.isNotEmpty()) {
                        val isUrl = clip.startsWith("http://", true) || clip.startsWith("https://", true)
                        scope.launch {
                            constellationService.sendDrop(
                                text = if (isUrl) null else clip,
                                url = if (isUrl) clip else null,
                                title = null,
                                type = if (isUrl) OrbitDropType.LINK else OrbitDropType.CLIPBOARD_TEXT,
                                targetDeviceKey = selectedTargetKey
                            )
                        }
                    } else {
                        constellationService.reportLocalNotice("Clipboard is empty — copy text or a link first", isError = true)
                    }
                }

                if (activeTab != null && !activeTab.isPrivate && activeTab.url.isNotBlank() && activeTab.url != "about:blank") {
                    ActionChip(
                        icon = Icons.AutoMirrored.Rounded.Send,
                        label = "Beam Tab",
                        accent = ThemeColors.accentBlue,
                        highlighted = true
                    ) {
                        haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                        scope.launch {
                            constellationService.beamPrism(
                                url = activeTab.url,
                                title = activeTab.title.ifBlank { activeTab.domain },
                                targetDeviceKey = selectedTargetKey
                            )
                        }
                    }
                }

                ActionChip(
                    icon = Icons.Rounded.SelfImprovement,
                    label = if (activeBreathing != null) "Stop Breath" else "Breathe Sync",
                    accent = if (activeBreathing != null) Color(0xFFFF9F0A) else ThemeColors.accentCyan,
                    highlighted = activeBreathing != null
                ) {
                    haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                    scope.launch { constellationService.sendSyncedBreathing(active = activeBreathing == null) }
                }

                ActionChip(
                    icon = Icons.Rounded.Lan,
                    label = if (lanEnabled) "LAN · $lanPeerCount" else "LAN Off",
                    accent = if (lanEnabled) Color(0xFF00E676) else Color.White.copy(alpha = 0.7f),
                    highlighted = lanEnabled
                ) {
                    haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                    scope.launch { constellationService.setLanFastLaneEnabled(!lanEnabled) }
                }

                ActionChip(
                    icon = Icons.Rounded.CameraAlt,
                    label = "Camera",
                    accent = Color.White,
                    highlighted = false
                ) {
                    haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                    initialCameraShareTargetKey = null
                    showLocalCamera = true
                }
            }

            val activeMediaList = remember(devices) {
                devices.filter { it.isOnline && it.nowPlaying?.hasContent == true }
            }
            val activeMediaDevice = remember(devices, preferredMediaDeviceKey) {
                OrbitConstellationEngine.selectActiveMediaDevice(devices, preferredMediaDeviceKey)
            }
            if (activeMediaDevice?.nowPlaying != null) {
                val np = activeMediaDevice.nowPlaying!!
                OrbitNowPlayingBanner(
                    device = activeMediaDevice,
                    nowPlaying = np,
                    activeCount = activeMediaList.size,
                    isLcars = isLcars,
                    accent = if (isLcars) palette.primary else ThemeColors.accentCyan,
                    surfaceColor = if (isLcars) palette.surfaceElevated else ThemeColors.accentCyan.copy(alpha = 0.12f),
                    borderColor = if (isLcars) palette.primary else ThemeColors.accentCyan.copy(alpha = 0.35f),
                    onCycleDevice = {
                        val idx = activeMediaList.indexOfFirst { it.deviceKey == activeMediaDevice.deviceKey }
                        if (activeMediaList.size > 1 && idx >= 0) {
                            preferredMediaDeviceKey = activeMediaList[(idx + 1) % activeMediaList.size].deviceKey
                        }
                    },
                    onMediaOp = { op ->
                        haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                        if (activeMediaDevice.isLocalDevice) {
                            OrbitSystemRemoteController.handleMedia(context, op)
                            constellationService.updateLocalState(
                                nowPlaying = OrbitSystemRemoteController.readCurrentNowPlaying(context),
                                updateNowPlaying = true
                            )
                        } else {
                            scope.launch { constellationService.sendMedia(op, activeMediaDevice.deviceKey) }
                        }
                    },
                    onVolumeAction = { delta, muteToggle ->
                        haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                        if (activeMediaDevice.isLocalDevice) {
                            OrbitSystemRemoteController.handleVolume(context, null, delta, if (muteToggle) "toggle" else null)
                        } else {
                            scope.launch {
                                constellationService.sendVolume(null, delta, if (muteToggle) "toggle" else null, activeMediaDevice.deviceKey)
                            }
                        }
                    }
                )
            }

            if (aiOffloadResult != null) {
                val res = aiOffloadResult!!
                Column(
                    modifier = Modifier
                        .fillMaxWidth()
                        .clip(RoundedCornerShape(12.dp))
                        .background(Color(0xFF9C27B0).copy(alpha = 0.16f))
                        .border(1.dp, Color(0xFFCE93D8).copy(alpha = 0.35f), RoundedCornerShape(12.dp))
                        .padding(10.dp),
                    verticalArrangement = Arrangement.spacedBy(5.dp)
                ) {
                    Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                        Icon(Icons.Rounded.Memory, contentDescription = null, tint = Color(0xFFCE93D8), modifier = Modifier.size(15.dp))
                        Text(
                            text = "${res.sourceDeviceName} · ${res.engine}" + if (res.latencyMs > 0) " (${res.latencyMs}ms)" else "",
                            fontSize = 11.5.sp,
                            fontWeight = FontWeight.Bold,
                            color = Color.White,
                            modifier = Modifier.weight(1f)
                        )
                        Text(
                            text = "Copy",
                            fontSize = 11.sp,
                            fontWeight = FontWeight.Bold,
                            color = ThemeColors.accentCyan,
                            modifier = Modifier.clickable {
                                val cm = context.getSystemService(Context.CLIPBOARD_SERVICE) as? ClipboardManager
                                cm?.setPrimaryClip(ClipData.newPlainText("Orbit AI", res.text))
                                constellationService.reportLocalNotice("Copied AI response")
                            }
                        )
                        IconButton(onClick = { constellationService.clearAiOffloadResult() }, modifier = Modifier.size(20.dp)) {
                            Icon(Icons.Rounded.Close, contentDescription = "Dismiss", tint = Color.White.copy(alpha = 0.6f), modifier = Modifier.size(13.dp))
                        }
                    }
                    Text(text = res.text, fontSize = 12.sp, color = Color.White.copy(alpha = 0.92f))
                }
            }

            if (isFoldable) {
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.spacedBy(14.dp)
                ) {
                    Column(modifier = Modifier.weight(1f), verticalArrangement = Arrangement.spacedBy(8.dp)) {
                        FleetSection(devices, selectedTargetKey) { key ->
                            selectedTargetKey = if (selectedTargetKey == key) null else key
                        }
                    }
                    Column(modifier = Modifier.weight(1f), verticalArrangement = Arrangement.spacedBy(10.dp)) {
                        TargetDeckSection(
                            target = selectedTarget,
                            onRing = { key ->
                                haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                                scope.launch { constellationService.sendFindPing(key) }
                            },
                            onDirect = { module, key ->
                                scope.launch { constellationService.sendScreenDirector(module, key) }
                            },
                            onToggleVeil = { key, enabled ->
                                scope.launch { constellationService.toggleLoreenVeilOnDevice(key, enabled) }
                            },
                            onVolume = { key, delta, muted ->
                                haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                                scope.launch { constellationService.sendVolume(delta = delta, muted = muted, targetDeviceKey = key) }
                            },
                            onMedia = { key, op ->
                                haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                                scope.launch { constellationService.sendMedia(op, key) }
                            },
                            onSlide = { key, dir ->
                                haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                                scope.launch { constellationService.sendSlide(dir, key) }
                            },
                            onLock = { key ->
                                haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                                scope.launch { constellationService.sendLockDevice(key) }
                            },
                            onShutter = { key, op, delaySec ->
                                haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                                scope.launch { constellationService.sendCameraShutter(op, delaySec, key) }
                            },
                            onShareCamera = { key ->
                                haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                                initialCameraShareTargetKey = key
                                showLocalCamera = true
                            },
                            onNudge = { key ->
                                haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                                scope.launch { constellationService.sendHapticNudge(targetDeviceKey = key) }
                            },
                            onTorch = { key ->
                                haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                                scope.launch { constellationService.sendTorchToggle(targetDeviceKey = key) }
                            },
                            onShortcut = { key, name ->
                                haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                                scope.launch { constellationService.sendShortcutRun(name, key) }
                            },
                            onAskAi = { key, prompt, mode ->
                                haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                                scope.launch { constellationService.sendAiOffload(prompt, mode, key) }
                            },
                            isAiPending = isAiOffloadPending,
                            aiPromptText = aiPromptText,
                            onAiPromptChange = { aiPromptText = it },
                            onSummarizeClipboardAi = { key ->
                                val cm = context.getSystemService(Context.CLIPBOARD_SERVICE) as? ClipboardManager
                                val clip = cm?.primaryClip?.getItemAt(0)?.coerceToText(context)?.toString()?.trim().orEmpty()
                                if (clip.isEmpty()) {
                                    constellationService.reportLocalNotice("Clipboard is empty", isError = true)
                                } else {
                                    haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                                    scope.launch { constellationService.sendAiOffload("Summarize concisely:\n$clip", "summarize", key) }
                                }
                            }
                        )
                        if (drops.isNotEmpty()) {
                            DropsSection(drops, downloadingDropIds, constellationService, prismRepository, onSelectTab, onDismiss)
                        }
                    }
                }
            } else {
                FleetSection(devices, selectedTargetKey) { key ->
                    selectedTargetKey = if (selectedTargetKey == key) null else key
                }
                if (selectedTarget != null) {
                    TargetDeckSection(
                        target = selectedTarget,
                        onRing = { key ->
                            haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                            scope.launch { constellationService.sendFindPing(key) }
                        },
                        onDirect = { module, key ->
                            scope.launch { constellationService.sendScreenDirector(module, key) }
                        },
                        onToggleVeil = { key, enabled ->
                            scope.launch { constellationService.toggleLoreenVeilOnDevice(key, enabled) }
                        },
                        onVolume = { key, delta, muted ->
                            haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                            scope.launch { constellationService.sendVolume(delta = delta, muted = muted, targetDeviceKey = key) }
                        },
                        onMedia = { key, op ->
                            haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                            scope.launch { constellationService.sendMedia(op, key) }
                        },
                        onSlide = { key, dir ->
                            haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                            scope.launch { constellationService.sendSlide(dir, key) }
                        },
                        onLock = { key ->
                            haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                            scope.launch { constellationService.sendLockDevice(key) }
                        },
                        onShutter = { key, op, delaySec ->
                            haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                            scope.launch { constellationService.sendCameraShutter(op, delaySec, key) }
                        },
                        onShareCamera = { key ->
                            haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                            initialCameraShareTargetKey = key
                            showLocalCamera = true
                        },
                        onNudge = { key ->
                            haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                            scope.launch { constellationService.sendHapticNudge(targetDeviceKey = key) }
                        },
                        onTorch = { key ->
                            haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                            scope.launch { constellationService.sendTorchToggle(targetDeviceKey = key) }
                        },
                        onShortcut = { key, name ->
                            haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                            scope.launch { constellationService.sendShortcutRun(name, key) }
                        },
                        onAskAi = { key, prompt, mode ->
                            haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                            scope.launch { constellationService.sendAiOffload(prompt, mode, key) }
                        },
                        isAiPending = isAiOffloadPending,
                        aiPromptText = aiPromptText,
                        onAiPromptChange = { aiPromptText = it },
                        onSummarizeClipboardAi = { key ->
                            val cm = context.getSystemService(Context.CLIPBOARD_SERVICE) as? ClipboardManager
                            val clip = cm?.primaryClip?.getItemAt(0)?.coerceToText(context)?.toString()?.trim().orEmpty()
                            if (clip.isEmpty()) {
                                constellationService.reportLocalNotice("Clipboard is empty", isError = true)
                            } else {
                                haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                                scope.launch { constellationService.sendAiOffload("Summarize concisely:\n$clip", "summarize", key) }
                            }
                        }
                    )
                }
                if (drops.isNotEmpty()) {
                    DropsSection(drops, downloadingDropIds, constellationService, prismRepository, onSelectTab, onDismiss)
                }
            }

            if (isUploadingFile) {
                Row(
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(8.dp),
                    modifier = Modifier.padding(bottom = 6.dp)
                ) {
                    CircularProgressIndicator(modifier = Modifier.size(14.dp), strokeWidth = 2.dp, color = ThemeColors.accentCyan)
                    Text("Sending file...", fontSize = 11.5.sp, color = Color.White.copy(alpha = 0.78f))
                }
            }

            // Quick Drop Composer
            Row(
                modifier = Modifier.fillMaxWidth(),
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(6.dp)
            ) {
                IconButton(
                    enabled = !isSelectedTargetWatch && !isUploadingFile,
                    onClick = {
                        haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                        filePickerLauncher.launch(arrayOf("*/*"))
                    }
                ) {
                    Icon(
                        imageVector = Icons.Rounded.AttachFile,
                        contentDescription = "Send File",
                        tint = if (isSelectedTargetWatch || isUploadingFile) Color.White.copy(alpha = 0.25f) else ThemeColors.accentCyan
                    )
                }
                OutlinedTextField(
                    value = quickDropText,
                    onValueChange = { quickDropText = it },
                    placeholder = { Text("Send quick note or URL...", fontSize = 13.sp, color = Color.White.copy(alpha = 0.45f)) },
                    singleLine = true,
                    colors = OutlinedTextFieldDefaults.colors(
                        focusedTextColor = Color.White,
                        unfocusedTextColor = Color.White,
                        focusedBorderColor = ThemeColors.accentCyan,
                        unfocusedBorderColor = Color.White.copy(alpha = 0.2f)
                    ),
                    shape = RoundedCornerShape(22.dp),
                    modifier = Modifier.weight(1f)
                )
                IconButton(
                    onClick = {
                        val trimmed = quickDropText.trim()
                        if (trimmed.isNotEmpty()) {
                            haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                            quickDropText = ""
                            val isUrl = trimmed.startsWith("http://", true) || trimmed.startsWith("https://", true)
                            scope.launch {
                                constellationService.sendDrop(
                                    text = if (isUrl) null else trimmed,
                                    url = if (isUrl) trimmed else null,
                                    title = null,
                                    type = if (isUrl) OrbitDropType.LINK else OrbitDropType.QUICK_NOTE,
                                    targetDeviceKey = selectedTargetKey
                                )
                            }
                        }
                    }
                ) {
                    Icon(
                        imageVector = Icons.AutoMirrored.Rounded.Send,
                        contentDescription = "Send Drop",
                        tint = if (quickDropText.isBlank()) Color.White.copy(alpha = 0.35f) else ThemeColors.accentCyan
                    )
                }
            }
            Spacer(modifier = Modifier.height(8.dp))
        }
    }

    if (showLocalCamera) {
        OrbitRemoteCameraDialog(
            request = null,
            constellationService = constellationService,
            initialShareTargetKey = initialCameraShareTargetKey,
            onDismiss = {
                showLocalCamera = false
                initialCameraShareTargetKey = null
            }
        )
    }
}

@Composable
private fun ActionChip(
    icon: ImageVector,
    label: String,
    accent: Color,
    highlighted: Boolean,
    onClick: () -> Unit
) {
    Row(
        modifier = Modifier
            .clip(CircleShape)
            .background(if (highlighted) accent.copy(alpha = 0.16f) else Color.White.copy(alpha = 0.09f))
            .border(1.dp, (if (highlighted) accent else Color.White).copy(alpha = 0.28f), CircleShape)
            .clickable(onClick = onClick)
            .padding(horizontal = 12.dp, vertical = 8.dp),
        verticalAlignment = Alignment.CenterVertically,
        horizontalArrangement = Arrangement.spacedBy(6.dp)
    ) {
        Icon(imageVector = icon, contentDescription = null, tint = accent, modifier = Modifier.size(14.dp))
        Text(text = label, color = Color.White, fontSize = 12.sp, fontWeight = FontWeight.SemiBold, maxLines = 1)
    }
}

@Composable
private fun OrbitNowPlayingBanner(
    device: OrbitConstellationDevice,
    nowPlaying: OrbitNowPlaying,
    activeCount: Int,
    isLcars: Boolean,
    accent: Color,
    surfaceColor: Color,
    borderColor: Color,
    onCycleDevice: () -> Unit,
    onMediaOp: (String) -> Unit,
    onVolumeAction: (delta: Int?, muteToggle: Boolean) -> Unit
) {
    Column(
        modifier = Modifier
            .fillMaxWidth()
            .clip(RoundedCornerShape(12.dp))
            .background(surfaceColor)
            .border(1.dp, borderColor, RoundedCornerShape(12.dp))
            .padding(10.dp),
        verticalArrangement = Arrangement.spacedBy(7.dp)
    ) {
        Row(
            modifier = Modifier.fillMaxWidth(),
            verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.spacedBy(8.dp)
        ) {
            Icon(
                imageVector = if (nowPlaying.isPlaying) Icons.Rounded.MusicNote else Icons.Rounded.Pause,
                contentDescription = null,
                tint = accent,
                modifier = Modifier.size(15.dp)
            )
            Column(modifier = Modifier.weight(1f)) {
                val appPart = if (!nowPlaying.app.isNullOrBlank()) "${nowPlaying.app} on " else ""
                Text(
                    text = "${if (nowPlaying.isPlaying) "NOW PLAYING" else "PAUSED"} · $appPart${device.displayName}".uppercase(),
                    color = accent,
                    fontFamily = if (isLcars) LcarsFontFamily else null,
                    fontSize = 9.5.sp,
                    fontWeight = FontWeight.Bold,
                    maxLines = 1,
                    overflow = TextOverflow.Ellipsis
                )
                Text(
                    text = nowPlaying.displayLine,
                    color = Color.White,
                    fontSize = 12.5.sp,
                    fontWeight = FontWeight.SemiBold,
                    maxLines = 1,
                    overflow = TextOverflow.Ellipsis
                )
            }
            if (activeCount > 1) {
                Text(
                    text = "$activeCount ›",
                    color = Color.White,
                    fontSize = 10.sp,
                    fontWeight = FontWeight.Bold,
                    modifier = Modifier
                        .clip(CircleShape)
                        .background(Color.White.copy(alpha = 0.14f))
                        .clickable(onClick = onCycleDevice)
                        .padding(horizontal = 8.dp, vertical = 3.dp)
                )
            }
        }
        Row(
            verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.spacedBy(6.dp)
        ) {
            IconButton(
                onClick = { onMediaOp("previous") },
                modifier = Modifier.size(30.dp).clip(CircleShape).background(Color.White.copy(alpha = 0.12f))
            ) { Icon(Icons.Rounded.SkipPrevious, contentDescription = "Previous", tint = Color.White, modifier = Modifier.size(16.dp)) }
            IconButton(
                onClick = { onMediaOp("play_pause") },
                modifier = Modifier.size(32.dp).clip(CircleShape).background(accent.copy(alpha = 0.25f))
            ) { Icon(if (nowPlaying.isPlaying) Icons.Rounded.Pause else Icons.Rounded.PlayArrow, contentDescription = "Play/Pause", tint = accent, modifier = Modifier.size(18.dp)) }
            IconButton(
                onClick = { onMediaOp("next") },
                modifier = Modifier.size(30.dp).clip(CircleShape).background(Color.White.copy(alpha = 0.12f))
            ) { Icon(Icons.Rounded.SkipNext, contentDescription = "Next", tint = Color.White, modifier = Modifier.size(16.dp)) }
            if (device.capabilities.canVolume) {
                Spacer(modifier = Modifier.width(2.dp))
                IconButton(
                    onClick = { onVolumeAction(-10, false) },
                    modifier = Modifier.size(30.dp).clip(CircleShape).background(Color.White.copy(alpha = 0.10f))
                ) { Icon(Icons.Rounded.VolumeDown, contentDescription = "Vol -", tint = Color.White, modifier = Modifier.size(15.dp)) }
                IconButton(
                    onClick = { onVolumeAction(null, true) },
                    modifier = Modifier.size(30.dp).clip(CircleShape).background(Color.White.copy(alpha = 0.10f))
                ) {
                    Icon(
                        if (device.capabilities.isMuted == true) Icons.Rounded.VolumeOff else Icons.Rounded.VolumeUp,
                        contentDescription = "Mute",
                        tint = if (device.capabilities.isMuted == true) Color(0xFFFF5252) else Color.White,
                        modifier = Modifier.size(15.dp)
                    )
                }
                IconButton(
                    onClick = { onVolumeAction(10, false) },
                    modifier = Modifier.size(30.dp).clip(CircleShape).background(Color.White.copy(alpha = 0.10f))
                ) { Icon(Icons.Rounded.VolumeUp, contentDescription = "Vol +", tint = Color.White, modifier = Modifier.size(15.dp)) }
            }
        }
    }
}

@Composable
private fun FleetSection(
    devices: List<OrbitConstellationDevice>,
    selectedTargetKey: String?,
    onSelect: (String) -> Unit
) {
    Text(
        text = "FLEET PRESENCE",
        fontSize = 10.5.sp,
        fontWeight = FontWeight.Bold,
        color = Color.White.copy(alpha = 0.55f)
    )
    Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
        devices.forEach { device ->
            val selected = selectedTargetKey == device.deviceKey
            Row(
                modifier = Modifier
                    .fillMaxWidth()
                    .clip(RoundedCornerShape(14.dp))
                    .background(if (selected) Color.White.copy(alpha = 0.12f) else Color.White.copy(alpha = 0.06f))
                    .border(
                        1.dp,
                        if (selected) ThemeColors.accentCyan.copy(alpha = 0.5f) else Color.White.copy(alpha = 0.08f),
                        RoundedCornerShape(14.dp)
                    )
                    .clickable(enabled = !device.isLocalDevice) { onSelect(device.deviceKey) }
                    .padding(11.dp),
                verticalAlignment = Alignment.CenterVertically
            ) {
                Box {
                    Box(
                        modifier = Modifier
                            .size(34.dp)
                            .clip(RoundedCornerShape(10.dp))
                            .background(Color.White.copy(alpha = 0.09f)),
                        contentAlignment = Alignment.Center
                    ) {
                        Icon(
                            imageVector = platformIcon(device.platform),
                            contentDescription = null,
                            tint = if (device.isOnline) Color.White else Color.White.copy(alpha = 0.45f),
                            modifier = Modifier.size(18.dp)
                        )
                    }
                    Box(
                        modifier = Modifier
                            .align(Alignment.BottomEnd)
                            .offset(x = 2.dp, y = 2.dp)
                            .size(9.dp)
                            .clip(CircleShape)
                            .background(stateColor(device.state, device.isOnline))
                            .border(1.5.dp, ThemeColors.panelSurface, CircleShape)
                    )
                }

                Spacer(modifier = Modifier.width(10.dp))

                Column(modifier = Modifier.weight(1f)) {
                    Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                        Text(
                            text = device.displayName,
                            color = Color.White,
                            fontSize = 13.5.sp,
                            fontWeight = FontWeight.SemiBold,
                            maxLines = 1,
                            overflow = TextOverflow.Ellipsis
                        )
                        if (device.isLocalDevice) {
                            Text(
                                text = "THIS",
                                color = ThemeColors.accentCyan,
                                fontSize = 9.sp,
                                fontWeight = FontWeight.Bold,
                                modifier = Modifier
                                    .clip(CircleShape)
                                    .background(ThemeColors.accentCyan.copy(alpha = 0.16f))
                                    .padding(horizontal = 5.dp, vertical = 1.dp)
                            )
                        }
                        if (device.loreenVeil) {
                            Icon(
                                imageVector = Icons.Rounded.VisibilityOff,
                                contentDescription = "Loreen Veil Active",
                                tint = ThemeColors.accentCyan,
                                modifier = Modifier.size(12.dp)
                            )
                        }
                    }

                    val sub = buildString {
                        append(if (device.isOnline) device.state.displayLabel else "Offline")
                        if (device.isOnline && !device.activeModule.isNullOrBlank()) {
                            append(" · ${device.activeModule!!.replaceFirstChar { it.uppercase() }}")
                        }
                        device.handoff?.let { append(" · ${it.title}") }
                    }
                    Text(
                        text = sub,
                        color = if (device.isOnline) Color.White.copy(alpha = 0.7f) else Color.Gray,
                        fontSize = 11.sp,
                        maxLines = 1,
                        overflow = TextOverflow.Ellipsis
                    )

                    val np = device.nowPlaying
                    if (device.isOnline && np?.hasContent == true) {
                        Row(
                            verticalAlignment = Alignment.CenterVertically,
                            horizontalArrangement = Arrangement.spacedBy(4.dp)
                        ) {
                            Icon(
                                imageVector = if (np.isPlaying) Icons.Rounded.MusicNote else Icons.Rounded.Pause,
                                contentDescription = null,
                                tint = if (np.isPlaying) ThemeColors.accentCyan else Color.White.copy(alpha = 0.6f),
                                modifier = Modifier.size(11.dp)
                            )
                            Text(
                                text = if (!np.app.isNullOrBlank()) "${np.displayLine} · ${np.app}" else np.displayLine,
                                color = if (np.isPlaying) ThemeColors.accentCyan else Color.White.copy(alpha = 0.65f),
                                fontSize = 10.5.sp,
                                fontWeight = FontWeight.SemiBold,
                                maxLines = 1,
                                overflow = TextOverflow.Ellipsis
                            )
                        }
                    }
                }

                device.batteryPct?.let { pct ->
                    Row(verticalAlignment = Alignment.CenterVertically) {
                        if (device.batteryState == OrbitBatteryState.CHARGING) {
                            Icon(
                                imageVector = Icons.Rounded.Bolt,
                                contentDescription = null,
                                tint = Color(0xFF00E676),
                                modifier = Modifier.size(13.dp)
                            )
                        }
                        Text(
                            text = "$pct%",
                            color = if (pct <= 15) Color(0xFFFF453A) else Color.White.copy(alpha = 0.8f),
                            fontSize = 11.5.sp,
                            fontWeight = FontWeight.Bold
                        )
                    }
                }
            }
        }
    }
}

@Composable
private fun TargetDeckSection(
    target: OrbitConstellationDevice?,
    onRing: (String) -> Unit,
    onDirect: (String, String) -> Unit,
    onToggleVeil: (String, Boolean) -> Unit,
    onVolume: (String, Int?, String?) -> Unit,
    onMedia: (String, String) -> Unit,
    onSlide: (String, String) -> Unit,
    onLock: (String) -> Unit,
    onShutter: (String, String, Int) -> Unit,
    onShareCamera: (String) -> Unit,
    onNudge: (String) -> Unit,
    onTorch: (String) -> Unit,
    onShortcut: (String, String) -> Unit,
    onAskAi: (String, String, String) -> Unit,
    isAiPending: Boolean,
    aiPromptText: String,
    onAiPromptChange: (String) -> Unit,
    onSummarizeClipboardAi: (String) -> Unit
) {
    Column(
        modifier = Modifier
            .fillMaxWidth()
            .clip(RoundedCornerShape(14.dp))
            .background(Color.White.copy(alpha = 0.05f))
            .padding(12.dp),
        verticalArrangement = Arrangement.spacedBy(8.dp)
    ) {
        if (target == null) {
            Text("CONTINUITY DECK", fontSize = 10.5.sp, fontWeight = FontWeight.Bold, color = Color.White.copy(alpha = 0.55f))
            Text(
                text = "Tap any remote device to direct its screen or toggle Loreen Veil.",
                fontSize = 12.sp,
                color = Color.White.copy(alpha = 0.65f)
            )
        } else {
            val isWatch = target.platform == OrbitDevicePlatform.WATCHOS || target.platform == OrbitDevicePlatform.WEAROS
            var shortcutInput by remember(target.deviceKey) { mutableStateOf("") }
            Text(
                text = "DIRECT ${target.displayName.uppercase()}",
                fontSize = 10.5.sp,
                fontWeight = FontWeight.Bold,
                color = Color.White.copy(alpha = 0.55f)
            )
            Row(
                modifier = Modifier
                    .fillMaxWidth()
                    .horizontalScroll(rememberScrollState()),
                horizontalArrangement = Arrangement.spacedBy(6.dp)
            ) {
                if (target.capabilities.canFindRing) {
                    Box(
                        modifier = Modifier
                            .clip(RoundedCornerShape(10.dp))
                            .background(Color(0xFFFF9F0A).copy(alpha = 0.22f))
                            .clickable { onRing(target.deviceKey) }
                            .padding(horizontal = 12.dp, vertical = 7.dp)
                    ) {
                        Text("Ring", fontSize = 11.5.sp, fontWeight = FontWeight.Bold, color = Color(0xFFFF9F0A))
                    }
                }
                if (target.capabilities.canNudge) {
                    Box(
                        modifier = Modifier
                            .clip(RoundedCornerShape(10.dp))
                            .background(ThemeColors.accentBlue.copy(alpha = 0.22f))
                            .clickable { onNudge(target.deviceKey) }
                            .padding(horizontal = 12.dp, vertical = 7.dp)
                    ) {
                        Text("Nudge", fontSize = 11.5.sp, fontWeight = FontWeight.Bold, color = ThemeColors.accentBlue)
                    }
                }
                if (!isWatch) {
                    Box(
                        modifier = Modifier
                            .clip(RoundedCornerShape(10.dp))
                            .background(ThemeColors.accentCyan.copy(alpha = 0.18f))
                            .clickable { onShareCamera(target.deviceKey) }
                            .padding(horizontal = 12.dp, vertical = 7.dp)
                    ) {
                        Text("Share Cam", fontSize = 11.5.sp, fontWeight = FontWeight.Bold, color = ThemeColors.accentCyan)
                    }
                }
                if (!isWatch && target.capabilities.canLoreenVeil) {
                    Box(
                        modifier = Modifier
                            .clip(RoundedCornerShape(10.dp))
                            .background(ThemeColors.accentCyan.copy(alpha = 0.16f))
                            .clickable { onToggleVeil(target.deviceKey, !target.loreenVeil) }
                            .padding(horizontal = 12.dp, vertical = 7.dp)
                    ) {
                        Text(
                            text = if (target.loreenVeil) "Unveil" else "Veil",
                            fontSize = 11.5.sp,
                            fontWeight = FontWeight.SemiBold,
                            color = ThemeColors.accentCyan
                        )
                    }
                }
            }

            if (!isWatch && target.capabilities.canScreenDirector) {
                val desktopModules = buildList {
                    add("dashboard" to "Home")
                    add("habits" to "Habits")
                    add("health" to "Health")
                    add("tagdos" to "TagDoS")
                    add("finances" to "Finances")
                    add("weather" to "Weather")
                    add("cosmos" to "Cosmos")
                    add("news" to "News")
                    add("prism" to "Prism")
                    if (target.platform == OrbitDevicePlatform.WINDOWS) add("calendar" to "Calendar")
                }
                Column(verticalArrangement = Arrangement.spacedBy(6.dp)) {
                    desktopModules.chunked(3).forEach { rowItems ->
                        Row(
                            modifier = Modifier.fillMaxWidth(),
                            horizontalArrangement = Arrangement.spacedBy(6.dp)
                        ) {
                            rowItems.forEach { (mod, label) ->
                                Box(
                                    contentAlignment = Alignment.Center,
                                    modifier = Modifier
                                        .weight(1f)
                                        .clip(RoundedCornerShape(10.dp))
                                        .background(Color.White.copy(alpha = 0.1f))
                                        .clickable { onDirect(mod, target.deviceKey) }
                                        .padding(horizontal = 6.dp, vertical = 7.dp)
                                ) {
                                    Text(label, fontSize = 11.sp, fontWeight = FontWeight.SemiBold, color = Color.White, maxLines = 1, overflow = TextOverflow.Ellipsis)
                                }
                            }
                            repeat(3 - rowItems.size) { Spacer(modifier = Modifier.weight(1f)) }
                        }
                    }
                }
            } else if (isWatch) {
                val watchModules = listOf(
                    "dashboard" to "Home",
                    "bubbles" to "Bubbles",
                    "smokes" to "Smokes",
                    "tagdos" to "TagDoS",
                    "pulse" to "Pulse",
                    "orbit" to "Orbit",
                    "constellation" to "Mesh"
                )
                Column(verticalArrangement = Arrangement.spacedBy(6.dp)) {
                    watchModules.chunked(3).forEach { rowItems ->
                        Row(
                            modifier = Modifier.fillMaxWidth(),
                            horizontalArrangement = Arrangement.spacedBy(6.dp)
                        ) {
                            rowItems.forEach { (mod, label) ->
                                Box(
                                    contentAlignment = Alignment.Center,
                                    modifier = Modifier
                                        .weight(1f)
                                        .clip(RoundedCornerShape(10.dp))
                                        .background(Color.White.copy(alpha = 0.1f))
                                        .clickable { onDirect(mod, target.deviceKey) }
                                        .padding(horizontal = 6.dp, vertical = 7.dp)
                                ) {
                                    Text(label, fontSize = 11.sp, fontWeight = FontWeight.SemiBold, color = Color.White, maxLines = 1, overflow = TextOverflow.Ellipsis)
                                }
                            }
                            repeat(3 - rowItems.size) { Spacer(modifier = Modifier.weight(1f)) }
                        }
                    }
                }
            }

            if (!isWatch && (target.capabilities.canVolume || target.capabilities.canMedia || target.capabilities.canSlides || target.capabilities.canLock)) {
                Row(
                    modifier = Modifier
                        .fillMaxWidth()
                        .horizontalScroll(rememberScrollState()),
                    horizontalArrangement = Arrangement.spacedBy(6.dp)
                ) {
                    if (target.capabilities.canVolume) {
                        RemoteDeckChip("Vol -") { onVolume(target.deviceKey, -10, null) }
                        RemoteDeckChip("Mute") { onVolume(target.deviceKey, null, "toggle") }
                        RemoteDeckChip("Vol +") { onVolume(target.deviceKey, 10, null) }
                    }
                    if (target.capabilities.canMedia) {
                        RemoteDeckChip("⏮") { onMedia(target.deviceKey, "previous") }
                        RemoteDeckChip("⏯") { onMedia(target.deviceKey, "play_pause") }
                        RemoteDeckChip("⏭") { onMedia(target.deviceKey, "next") }
                    }
                    if (target.capabilities.canSlides) {
                        RemoteDeckChip("Slide ◀") { onSlide(target.deviceKey, "prev") }
                        RemoteDeckChip("Slide ▶") { onSlide(target.deviceKey, "next") }
                    }
                    if (target.capabilities.canLock) {
                        Box(
                            modifier = Modifier
                                .clip(RoundedCornerShape(10.dp))
                                .background(Color(0xFFFF453A).copy(alpha = 0.22f))
                                .clickable { onLock(target.deviceKey) }
                                .padding(horizontal = 10.dp, vertical = 7.dp)
                        ) {
                            Text("Lock PC", fontSize = 11.5.sp, fontWeight = FontWeight.Bold, color = Color(0xFFFF453A))
                        }
                    }
                }
            }

            val supportsTorch = !isWatch && (target.capabilities.canTorch || target.platform == OrbitDevicePlatform.IOS || target.platform == OrbitDevicePlatform.ANDROID)
            val supportsShutter = !isWatch && (target.platform == OrbitDevicePlatform.IOS || target.platform == OrbitDevicePlatform.ANDROID || target.capabilities.canCameraShutter)
            if (supportsShutter || supportsTorch) {
                Row(
                    modifier = Modifier
                        .fillMaxWidth()
                        .horizontalScroll(rememberScrollState()),
                    horizontalArrangement = Arrangement.spacedBy(6.dp),
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    if (supportsShutter) {
                        Text("Cam:", fontSize = 11.sp, fontWeight = FontWeight.Bold, color = Color.White.copy(alpha = 0.65f))
                        RemoteDeckChip("Snap") { onShutter(target.deviceKey, "snap", 0) }
                        RemoteDeckChip("Timer 3s") { onShutter(target.deviceKey, "snap", 3) }
                        RemoteDeckChip("Flip") { onShutter(target.deviceKey, "flip", 0) }
                    }
                    if (supportsTorch) {
                        val torchLit = target.capabilities.torchOn == true
                        Box(
                            modifier = Modifier
                                .clip(RoundedCornerShape(10.dp))
                                .background(if (torchLit) Color(0xFFFFD60A).copy(alpha = 0.24f) else Color.White.copy(alpha = 0.1f))
                                .clickable { onTorch(target.deviceKey) }
                                .padding(horizontal = 10.dp, vertical = 7.dp)
                        ) {
                            Text(
                                text = if (torchLit) "Torch ON" else "Torch",
                                fontSize = 11.5.sp,
                                fontWeight = FontWeight.Bold,
                                color = if (torchLit) Color(0xFFFFD60A) else Color.White
                            )
                        }
                    }
                }
            }

            if (!isWatch && (target.capabilities.canShortcuts || target.platform == OrbitDevicePlatform.MACOS || target.platform == OrbitDevicePlatform.IOS)) {
                val presets = if (target.platform == OrbitDevicePlatform.MACOS) listOf("Lock Mac", "Play Pause", "Focus") else listOf("Focus", "Low Power", "Home")
                Column(
                    modifier = Modifier
                        .fillMaxWidth()
                        .clip(RoundedCornerShape(10.dp))
                        .background(ThemeColors.accentCyan.copy(alpha = 0.08f))
                        .padding(8.dp),
                    verticalArrangement = Arrangement.spacedBy(6.dp)
                ) {
                    Row(
                        modifier = Modifier
                            .fillMaxWidth()
                            .horizontalScroll(rememberScrollState()),
                        horizontalArrangement = Arrangement.spacedBy(6.dp),
                        verticalAlignment = Alignment.CenterVertically
                    ) {
                        Icon(Icons.Rounded.Bolt, contentDescription = null, tint = ThemeColors.accentCyan, modifier = Modifier.size(14.dp))
                        Text("Shortcuts:", fontSize = 11.sp, fontWeight = FontWeight.Bold, color = ThemeColors.accentCyan)
                        presets.forEach { preset ->
                            RemoteDeckChip(preset) { onShortcut(target.deviceKey, preset) }
                        }
                    }
                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.spacedBy(6.dp)
                    ) {
                        OutlinedTextField(
                            value = shortcutInput,
                            onValueChange = { shortcutInput = it },
                            placeholder = { Text("Run Apple Shortcut...", fontSize = 12.sp, color = Color.White.copy(alpha = 0.45f)) },
                            singleLine = true,
                            colors = OutlinedTextFieldDefaults.colors(
                                focusedTextColor = Color.White,
                                unfocusedTextColor = Color.White,
                                focusedBorderColor = ThemeColors.accentCyan,
                                unfocusedBorderColor = Color.White.copy(alpha = 0.2f)
                            ),
                            shape = RoundedCornerShape(14.dp),
                            modifier = Modifier.weight(1f)
                        )
                        RemoteDeckChip("Run") {
                            val s = shortcutInput
                            shortcutInput = ""
                            onShortcut(target.deviceKey, s)
                        }
                    }
                }
            }

            if (target.platform == OrbitDevicePlatform.WINDOWS || target.capabilities.canAiOffload) {
                Column(
                    modifier = Modifier
                        .fillMaxWidth()
                        .clip(RoundedCornerShape(10.dp))
                        .background(Color(0xFF9C27B0).copy(alpha = 0.14f))
                        .padding(8.dp),
                    verticalArrangement = Arrangement.spacedBy(6.dp)
                ) {
                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        verticalAlignment = Alignment.CenterVertically
                    ) {
                        Icon(Icons.Rounded.Memory, contentDescription = null, tint = Color(0xFFCE93D8), modifier = Modifier.size(14.dp))
                        Spacer(modifier = Modifier.width(5.dp))
                        Text("Ask Win11 AI (NPU)", fontSize = 11.sp, fontWeight = FontWeight.Bold, color = Color.White, modifier = Modifier.weight(1f))
                        if (isAiPending) {
                            CircularProgressIndicator(modifier = Modifier.size(14.dp), strokeWidth = 2.dp, color = Color(0xFFCE93D8))
                        } else {
                            RemoteDeckChip("Summarize Clip") { onSummarizeClipboardAi(target.deviceKey) }
                        }
                    }
                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.spacedBy(6.dp)
                    ) {
                        OutlinedTextField(
                            value = aiPromptText,
                            onValueChange = onAiPromptChange,
                            placeholder = { Text("Prompt Phi-Silica NPU...", fontSize = 12.sp, color = Color.White.copy(alpha = 0.45f)) },
                            singleLine = true,
                            colors = OutlinedTextFieldDefaults.colors(
                                focusedTextColor = Color.White,
                                unfocusedTextColor = Color.White,
                                focusedBorderColor = Color(0xFFCE93D8),
                                unfocusedBorderColor = Color.White.copy(alpha = 0.2f)
                            ),
                            shape = RoundedCornerShape(14.dp),
                            modifier = Modifier.weight(1f)
                        )
                        RemoteDeckChip("Ask") {
                            val p = aiPromptText
                            onAiPromptChange("")
                            onAskAi(target.deviceKey, p, "brief")
                        }
                    }
                }
            }
        }
    }
}

@Composable
private fun RemoteDeckChip(label: String, onClick: () -> Unit) {
    Box(
        modifier = Modifier
            .clip(RoundedCornerShape(10.dp))
            .background(Color.White.copy(alpha = 0.1f))
            .clickable(onClick = onClick)
            .padding(horizontal = 10.dp, vertical = 7.dp)
    ) {
        Text(label, fontSize = 11.5.sp, fontWeight = FontWeight.SemiBold, color = Color.White)
    }
}

@Composable
private fun DropsSection(
    drops: List<com.intellidream.daily.model.OrbitDropItem>,
    downloadingDropIds: Set<String>,
    constellationService: OrbitConstellationService,
    prismRepository: PrismRepository,
    onSelectTab: (NavigationTab) -> Unit,
    onDismiss: () -> Unit
) {
    val scope = rememberCoroutineScope()
    val context = LocalContext.current

    Text("INCOMING DROPS", fontSize = 10.5.sp, fontWeight = FontWeight.Bold, color = Color.White.copy(alpha = 0.55f))
    Column(verticalArrangement = Arrangement.spacedBy(6.dp)) {
        drops.take(5).forEach { drop ->
            val isBusy = downloadingDropIds.contains(drop.id)
            Row(
                modifier = Modifier
                    .fillMaxWidth()
                    .clip(RoundedCornerShape(12.dp))
                    .background(Color.White.copy(alpha = 0.07f))
                    .padding(10.dp),
                verticalAlignment = Alignment.CenterVertically
            ) {
                Column(modifier = Modifier.weight(1f)) {
                    Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(5.dp)) {
                        Text(
                            text = "${drop.dropType.displayLabel} · ${drop.sourceDeviceName}",
                            color = ThemeColors.accentCyan,
                            fontSize = 10.sp,
                            fontWeight = FontWeight.Bold
                        )
                        if (drop.dropType == OrbitDropType.FILE && !drop.transport.isNullOrBlank()) {
                            Text(
                                text = drop.transport!!.uppercase(),
                                color = if (drop.transport == "lan") Color(0xFF00E676) else Color.White.copy(alpha = 0.78f),
                                fontSize = 8.5.sp,
                                fontWeight = FontWeight.Bold,
                                modifier = Modifier
                                    .clip(RoundedCornerShape(6.dp))
                                    .background((if (drop.transport == "lan") Color(0xFF00E676) else Color.White).copy(alpha = 0.14f))
                                    .padding(horizontal = 4.dp, vertical = 1.dp)
                            )
                        }
                    }
                    Text(
                        text = drop.displayPreview,
                        color = Color.White,
                        fontSize = 12.sp,
                        maxLines = 3,
                        overflow = TextOverflow.Ellipsis
                    )
                }
                if (drop.dropType == OrbitDropType.FILE) {
                    if (isBusy) {
                        CircularProgressIndicator(modifier = Modifier.size(16.dp).padding(end = 6.dp), strokeWidth = 2.dp, color = ThemeColors.accentCyan)
                    } else {
                        Text(
                            text = "Save",
                            color = ThemeColors.accentCyan,
                            fontSize = 12.sp,
                            fontWeight = FontWeight.Bold,
                            modifier = Modifier
                                .clickable {
                                    scope.launch {
                                        val downloaded = constellationService.downloadFileDrop(drop)
                                        if (downloaded == null) {
                                            constellationService.reportLocalNotice("File download failed", isError = true)
                                            return@launch
                                        }
                                        val savedOk = saveFileToDownloads(context, downloaded, drop.fileName ?: downloaded.name, drop.mimeType)
                                        if (savedOk) {
                                            constellationService.reportLocalNotice("Saved ${drop.fileName ?: downloaded.name} to Downloads/Orbit")
                                            constellationService.consumeDrop(drop)
                                        } else {
                                            constellationService.reportLocalNotice("Failed to save file to Downloads", isError = true)
                                        }
                                    }
                                }
                                .padding(horizontal = 8.dp, vertical = 4.dp)
                        )
                    }
                } else if (!drop.url.isNullOrBlank()) {
                    Text(
                        text = "Open",
                        color = ThemeColors.accentBlue,
                        fontSize = 12.sp,
                        fontWeight = FontWeight.Bold,
                        modifier = Modifier
                            .clickable {
                                prismRepository.requestOpenUrlInPrism(drop.url!!, drop.title, openInNewTab = true)
                                onSelectTab(NavigationTab.Prism)
                                scope.launch { constellationService.consumeDrop(drop) }
                                onDismiss()
                            }
                            .padding(horizontal = 8.dp, vertical = 4.dp)
                    )
                } else if (!drop.contentText.isNullOrBlank()) {
                    IconButton(onClick = {
                        val cm = context.getSystemService(Context.CLIPBOARD_SERVICE) as? ClipboardManager
                        cm?.setPrimaryClip(ClipData.newPlainText("Orbit Drop", drop.contentText))
                        scope.launch { constellationService.consumeDrop(drop) }
                    }) {
                        Icon(Icons.Rounded.ContentCopy, contentDescription = "Copy", tint = ThemeColors.accentCyan, modifier = Modifier.size(16.dp))
                    }
                }
                IconButton(onClick = { scope.launch { constellationService.consumeDrop(drop) } }) {
                    Icon(Icons.Rounded.Close, contentDescription = "Dismiss", tint = Color.White.copy(alpha = 0.5f), modifier = Modifier.size(16.dp))
                }
            }
        }
    }
}

private fun saveFileToDownloads(context: Context, source: java.io.File, fileName: String, mimeType: String?): Boolean {
    return runCatching {
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
            val values = ContentValues().apply {
                put(MediaStore.Downloads.DISPLAY_NAME, fileName)
                put(MediaStore.Downloads.MIME_TYPE, mimeType ?: "application/octet-stream")
                put(MediaStore.Downloads.RELATIVE_PATH, "${Environment.DIRECTORY_DOWNLOADS}/Orbit")
            }
            val uri = context.contentResolver.insert(MediaStore.Downloads.EXTERNAL_CONTENT_URI, values) ?: return false
            context.contentResolver.openOutputStream(uri)?.use { out ->
                source.inputStream().use { input -> input.copyTo(out) }
            } ?: return false
            true
        } else {
            val dir = java.io.File(Environment.getExternalStoragePublicDirectory(Environment.DIRECTORY_DOWNLOADS), "Orbit")
            dir.mkdirs()
            source.copyTo(java.io.File(dir, fileName), overwrite = true)
            true
        }
    }.getOrDefault(false)
}

private fun platformIcon(platform: OrbitDevicePlatform): ImageVector = when (platform) {
    OrbitDevicePlatform.IOS -> Icons.Rounded.PhoneIphone
    OrbitDevicePlatform.ANDROID -> Icons.Rounded.PhoneAndroid
    OrbitDevicePlatform.MACOS -> Icons.Rounded.LaptopMac
    OrbitDevicePlatform.WINDOWS -> Icons.Rounded.Devices
    OrbitDevicePlatform.LINUX -> Icons.Rounded.Computer
    OrbitDevicePlatform.WATCHOS, OrbitDevicePlatform.WEAROS -> Icons.Rounded.Watch
}

private fun stateColor(state: OrbitActivityState, online: Boolean): Color {
    if (!online) return Color.Gray
    return when (state) {
        OrbitActivityState.ACTIVE -> Color(0xFF00E676)
        OrbitActivityState.IDLE -> Color(0xFFFF9F0A)
        OrbitActivityState.LOCKED -> Color(0xFFFFD60A)
        OrbitActivityState.BACKGROUND -> ThemeColors.accentCyan
        OrbitActivityState.OFFLINE -> Color.Gray
    }
}
