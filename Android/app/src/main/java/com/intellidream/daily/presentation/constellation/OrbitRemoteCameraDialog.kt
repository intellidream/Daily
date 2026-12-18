package com.intellidream.daily.presentation.constellation

import android.Manifest
import android.annotation.SuppressLint
import android.content.ContentValues
import android.content.Context
import android.content.pm.PackageManager
import android.graphics.Bitmap
import android.graphics.BitmapFactory
import android.graphics.ImageFormat
import android.graphics.Matrix
import android.graphics.Rect
import android.graphics.SurfaceTexture
import android.graphics.YuvImage
import android.hardware.camera2.CameraCaptureSession
import android.hardware.camera2.CameraCharacteristics
import android.hardware.camera2.CameraDevice
import android.hardware.camera2.CameraManager
import android.hardware.camera2.CaptureRequest
import android.media.Image
import android.media.ImageReader
import android.media.MediaRecorder
import android.net.Uri
import android.os.Build
import android.os.Handler
import android.os.HandlerThread
import android.os.ParcelFileDescriptor
import android.provider.MediaStore
import android.view.Surface
import android.view.TextureView
import android.view.WindowManager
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
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.statusBarsPadding
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.Cameraswitch
import androidx.compose.material.icons.rounded.Close
import androidx.compose.material.icons.rounded.FiberManualRecord
import androidx.compose.material.icons.rounded.FlashlightOff
import androidx.compose.material.icons.rounded.FlashlightOn
import androidx.compose.material.icons.rounded.Stop
import androidx.compose.material.icons.rounded.Videocam
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableFloatStateOf
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableLongStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.hapticfeedback.HapticFeedbackType
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalHapticFeedback
import androidx.compose.ui.platform.LocalView
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.viewinterop.AndroidView
import androidx.compose.ui.window.Dialog
import androidx.compose.ui.window.DialogProperties
import androidx.compose.ui.window.DialogWindowProvider
import androidx.core.content.ContextCompat
import com.intellidream.daily.designsystem.ThemeColors
import com.intellidream.daily.model.OrbitCameraShutterRequest
import com.intellidream.daily.model.OrbitConstellationEngine
import com.intellidream.daily.model.OrbitDevicePlatform
import com.intellidream.daily.network.OrbitConstellationService
import kotlinx.coroutines.delay
import kotlinx.coroutines.isActive
import kotlinx.coroutines.launch
import java.io.ByteArrayOutputStream
import java.util.Locale
import java.util.concurrent.atomic.AtomicBoolean
import java.util.concurrent.atomic.AtomicInteger

@Composable
fun OrbitRemoteCameraDialog(
    request: OrbitCameraShutterRequest?,
    constellationService: OrbitConstellationService,
    initialShareTargetKey: String? = null,
    onDismiss: () -> Unit
) {
    val context = LocalContext.current
    val haptic = LocalHapticFeedback.current
    val scope = rememberCoroutineScope()
    val view = LocalView.current

    val devices by constellationService.devices.collectAsState()
    val outgoingSessionId by constellationService.activeOutgoingCameraSessionId.collectAsState()
    val outgoingTargetKey by constellationService.outgoingCameraTargetKey.collectAsState()
    val incomingControl by constellationService.incomingCameraControl.collectAsState()
    val latestSenderEvent by constellationService.latestCameraSenderEvent.collectAsState()

    var hasPermission by remember {
        mutableStateOf(
            ContextCompat.checkSelfPermission(context, Manifest.permission.CAMERA) == PackageManager.PERMISSION_GRANTED
        )
    }
    var useFront by remember { mutableStateOf(false) }
    var statusText by remember { mutableStateOf("Ready") }
    var countdown by remember { mutableIntStateOf(0) }
    var flashPulse by remember { mutableStateOf(false) }
    var currentZoom by remember { mutableFloatStateOf(1.0f) }
    var availableZooms by remember { mutableStateOf(listOf(1.0, 2.0)) }
    var torchOn by remember { mutableStateOf(false) }
    var isRecording by remember { mutableStateOf(false) }
    var recStartedAtMs by remember { mutableLongStateOf(0L) }
    var recElapsedSec by remember { mutableIntStateOf(0) }

    var handledReqId by remember { mutableStateOf<String?>(null) }
    var handledCtrlId by remember { mutableStateOf<String?>(null) }
    var handledSenderEvId by remember { mutableStateOf<String?>(null) }
    var startedInitialTarget by remember { mutableStateOf(false) }

    val isLiveSharing = outgoingSessionId != null
    val shareTargetCandidates = remember(devices) {
        devices.filter {
            !it.isLocalDevice && it.isOnline &&
                it.platform != OrbitDevicePlatform.WATCHOS &&
                it.platform != OrbitDevicePlatform.WEAROS
        }
    }
    val liveTargetName = remember(devices, outgoingTargetKey) {
        devices.firstOrNull { it.deviceKey == outgoingTargetKey }?.displayName ?: "Receiver"
    }

    val permLauncher = rememberLauncherForActivityResult(ActivityResultContracts.RequestMultiplePermissions()) { result ->
        val camGranted = result[Manifest.permission.CAMERA] == true ||
            ContextCompat.checkSelfPermission(context, Manifest.permission.CAMERA) == PackageManager.PERMISSION_GRANTED
        hasPermission = camGranted
        if (!camGranted) statusText = "Camera permission denied"
    }

    LaunchedEffect(Unit) {
        val needed = buildList {
            if (ContextCompat.checkSelfPermission(context, Manifest.permission.CAMERA) != PackageManager.PERMISSION_GRANTED) {
                add(Manifest.permission.CAMERA)
            }
            if (ContextCompat.checkSelfPermission(context, Manifest.permission.RECORD_AUDIO) != PackageManager.PERMISSION_GRANTED) {
                add(Manifest.permission.RECORD_AUDIO)
            }
        }
        if (needed.isNotEmpty()) {
            permLauncher.launch(needed.toTypedArray())
        }
    }

    fun syncRemoteStatus() {
        val sid = constellationService.activeOutgoingCameraSessionId.value ?: return
        val target = constellationService.outgoingCameraTargetKey.value ?: return
        scope.launch {
            constellationService.publishCameraStatus(
                sessionId = sid,
                targetDeviceKey = target,
                facing = if (useFront) "front" else "back",
                zoom = currentZoom.toDouble(),
                torchOn = torchOn,
                isRecording = isRecording,
                recStartedAtMs = if (isRecording && recStartedAtMs > 0L) recStartedAtMs else null,
                availableZooms = availableZooms
            )
        }
    }

    val controller = remember(context) {
        Camera2StudioController(
            context = context.applicationContext,
            onFrame = { jpegBytes -> constellationService.pushOutgoingCameraFrame(jpegBytes) },
            onCapsUpdated = { zooms, zoom ->
                availableZooms = zooms
                currentZoom = zoom
                if (constellationService.activeOutgoingCameraSessionId.value != null) {
                    syncRemoteStatus()
                }
            },
            onStatusMsg = { msg -> statusText = msg }
        )
    }

    fun startSharing(targetDeviceKey: String) {
        haptic.performHapticFeedback(HapticFeedbackType.LongPress)
        controller.setLiveSharing(true)
        statusText = "Inviting receiver..."
        val facing = if (useFront) "front" else "back"
        val zooms = availableZooms
        scope.launch {
            constellationService.startCameraShare(
                targetDeviceKey = targetDeviceKey,
                facing = facing,
                availableZooms = zooms
            )
        }
    }

    LaunchedEffect(isLiveSharing, hasPermission) {
        controller.setLiveSharing(isLiveSharing)
    }

    LaunchedEffect(initialShareTargetKey, hasPermission) {
        if (!startedInitialTarget && hasPermission && !initialShareTargetKey.isNullOrBlank()) {
            startedInitialTarget = true
            startSharing(initialShareTargetKey)
        }
    }

    LaunchedEffect(isRecording) {
        while (isActive && isRecording) {
            if (recStartedAtMs > 0L) {
                recElapsedSec = ((System.currentTimeMillis() - recStartedAtMs) / 1000L).toInt().coerceAtLeast(0)
            }
            delay(1000L)
        }
        if (!isRecording) recElapsedSec = 0
    }

    LaunchedEffect(latestSenderEvent?.id) {
        val ev = latestSenderEvent ?: return@LaunchedEffect
        if (ev.id == handledSenderEvId) return@LaunchedEffect
        handledSenderEvId = ev.id
        when (ev.op) {
            "accept" -> {
                statusText = "Streaming to ${ev.peerDeviceName}"
                syncRemoteStatus()
            }
            "stop" -> {
                controller.setLiveSharing(false)
                if (isRecording) {
                    val savedMsg = controller.stopRecording()
                    isRecording = false
                    recStartedAtMs = 0L
                    constellationService.reportLocalNotice(savedMsg)
                }
                statusText = "${ev.peerDeviceName} ended stream"
                if (!initialShareTargetKey.isNullOrBlank()) {
                    controller.release()
                    onDismiss()
                }
            }
            "decline" -> {
                controller.setLiveSharing(false)
                statusText = "${ev.peerDeviceName} declined"
            }
        }
    }

    LaunchedEffect(incomingControl?.id) {
        val ctrl = incomingControl ?: return@LaunchedEffect
        if (ctrl.id == handledCtrlId) return@LaunchedEffect
        handledCtrlId = ctrl.id
        when (ctrl.cmd) {
            "flip" -> {
                if (isRecording) {
                    val savedMsg = controller.stopRecording()
                    isRecording = false
                    recStartedAtMs = 0L
                    constellationService.reportLocalNotice(savedMsg)
                }
                useFront = !useFront
                torchOn = false
                currentZoom = 1.0f
                statusText = if (useFront) "Front camera" else "Rear camera"
            }
            "zoom" -> {
                val target = ctrl.value?.toFloatOrNull()
                if (target != null) {
                    currentZoom = controller.setZoom(target)
                }
            }
            "torch" -> {
                val next = when (ctrl.value?.lowercase()) {
                    "on", "true" -> true
                    "off", "false" -> false
                    else -> !torchOn
                }
                torchOn = if (!useFront) controller.setTorch(next) else false
            }
            "rec_start" -> {
                if (!isRecording) {
                    val now = System.currentTimeMillis()
                    val waitMs = ((ctrl.syncTsMs ?: now) - now).coerceIn(0L, 1500L)
                    if (waitMs > 0L) delay(waitMs)
                    val ok = controller.startRecording()
                    if (ok) {
                        isRecording = true
                        recStartedAtMs = System.currentTimeMillis()
                        statusText = "Recording 1080p..."
                    }
                }
            }
            "rec_stop" -> {
                if (isRecording) {
                    val savedMsg = controller.stopRecording()
                    isRecording = false
                    recStartedAtMs = 0L
                    statusText = savedMsg
                    constellationService.reportLocalNotice(savedMsg)
                }
            }
            "snap" -> {
                flashPulse = true
                controller.captureJpeg { ok, msg ->
                    statusText = msg
                    if (ok) constellationService.reportLocalNotice("Photo saved to Pictures/Orbit")
                }
                delay(140L)
                flashPulse = false
            }
        }
        delay(200L)
        syncRemoteStatus()
    }

    LaunchedEffect(request?.id, hasPermission) {
        val req = request ?: return@LaunchedEffect
        if (!hasPermission || req.id == handledReqId) return@LaunchedEffect
        handledReqId = req.id
        when (req.op) {
            "flip" -> {
                useFront = !useFront
                torchOn = false
                statusText = if (useFront) "Front camera" else "Rear camera"
            }
            "snap" -> {
                if (req.delaySec > 0) {
                    for (sec in req.delaySec downTo 1) {
                        countdown = sec
                        haptic.performHapticFeedback(HapticFeedbackType.TextHandleMove)
                        delay(1000L)
                    }
                    countdown = 0
                } else {
                    delay(650L)
                }
                flashPulse = true
                haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                controller.captureJpeg { ok, msg ->
                    statusText = msg
                    if (ok) constellationService.reportLocalNotice("Photo saved to Pictures/Orbit")
                }
                delay(150L)
                flashPulse = false
            }
        }
    }

    DisposableEffect(Unit) {
        onDispose {
            controller.release()
            if (constellationService.activeOutgoingCameraSessionId.value != null) {
                scope.launch { constellationService.stopOutgoingCameraShare() }
            }
        }
    }

    val keepScreenOn = isLiveSharing || isRecording
    DisposableEffect(keepScreenOn) {
        val win = (view.parent as? DialogWindowProvider)?.window
        if (keepScreenOn) win?.addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
        else win?.clearFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
        onDispose { win?.clearFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON) }
    }

    Dialog(
        onDismissRequest = {
            controller.release()
            if (constellationService.activeOutgoingCameraSessionId.value != null) {
                scope.launch { constellationService.stopOutgoingCameraShare() }
            }
            onDismiss()
        },
        properties = DialogProperties(usePlatformDefaultWidth = false)
    ) {
        Box(
            modifier = Modifier
                .fillMaxSize()
                .background(Color.Black)
        ) {
            if (hasPermission) {
                AndroidView(
                    factory = { ctx ->
                        TextureView(ctx).also { tv ->
                            controller.attachTextureView(tv, useFront)
                        }
                    },
                    update = { tv ->
                        controller.switchFacing(tv, useFront)
                    },
                    modifier = Modifier.fillMaxSize()
                )
            } else {
                Text(
                    text = statusText,
                    color = Color.White,
                    fontSize = 14.sp,
                    modifier = Modifier.align(Alignment.Center)
                )
            }

            if (flashPulse) {
                Box(
                    modifier = Modifier
                        .fillMaxSize()
                        .background(Color.White.copy(alpha = 0.78f))
                )
            }

            if (countdown > 0) {
                Text(
                    text = "$countdown",
                    fontSize = 72.sp,
                    fontWeight = FontWeight.ExtraBold,
                    color = ThemeColors.accentCyan,
                    modifier = Modifier.align(Alignment.Center)
                )
            }

            Column(
                modifier = Modifier
                    .fillMaxWidth()
                    .statusBarsPadding()
                    .padding(horizontal = 16.dp, vertical = 12.dp)
                    .align(Alignment.TopCenter),
                horizontalAlignment = Alignment.CenterHorizontally,
                verticalArrangement = Arrangement.spacedBy(8.dp)
            ) {
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.SpaceBetween,
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    IconButton(
                        onClick = {
                            controller.release()
                            if (constellationService.activeOutgoingCameraSessionId.value != null) {
                                scope.launch { constellationService.stopOutgoingCameraShare() }
                            }
                            onDismiss()
                        },
                        modifier = Modifier
                            .size(40.dp)
                            .clip(CircleShape)
                            .background(Color.Black.copy(alpha = 0.55f))
                    ) {
                        Icon(Icons.Rounded.Close, contentDescription = "Close", tint = Color.White)
                    }

                    if (isLiveSharing) {
                        Row(
                            verticalAlignment = Alignment.CenterVertically,
                            horizontalArrangement = Arrangement.spacedBy(6.dp),
                            modifier = Modifier
                                .clip(CircleShape)
                                .background(Color.Black.copy(alpha = 0.68f))
                                .border(1.dp, Color(0xFFFF453A).copy(alpha = 0.7f), CircleShape)
                                .padding(horizontal = 12.dp, vertical = 6.dp)
                        ) {
                            Box(
                                modifier = Modifier
                                    .size(8.dp)
                                    .clip(CircleShape)
                                    .background(Color(0xFFFF453A))
                            )
                            Text(
                                text = "LIVE → $liveTargetName · LAN",
                                color = Color.White,
                                fontSize = 11.5.sp,
                                fontWeight = FontWeight.Bold
                            )
                        }
                    } else {
                        Text(
                            text = request?.let { "Shutter · ${it.sourceDeviceName}" } ?: "Orbit Studio Camera",
                            color = Color.White,
                            fontSize = 12.sp,
                            fontWeight = FontWeight.Bold,
                            modifier = Modifier
                                .clip(CircleShape)
                                .background(Color.Black.copy(alpha = 0.55f))
                                .padding(horizontal = 12.dp, vertical = 6.dp)
                        )
                    }

                    IconButton(
                        onClick = {
                            if (isRecording) {
                                val savedMsg = controller.stopRecording()
                                isRecording = false
                                recStartedAtMs = 0L
                                constellationService.reportLocalNotice(savedMsg)
                            }
                            useFront = !useFront
                            torchOn = false
                            currentZoom = 1.0f
                            syncRemoteStatus()
                        },
                        modifier = Modifier
                            .size(40.dp)
                            .clip(CircleShape)
                            .background(Color.Black.copy(alpha = 0.55f))
                    ) {
                        Icon(Icons.Rounded.Cameraswitch, contentDescription = "Flip", tint = Color.White)
                    }
                }

                if (isRecording) {
                    Row(
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.spacedBy(6.dp),
                        modifier = Modifier
                            .clip(CircleShape)
                            .background(Color(0xFFFF453A).copy(alpha = 0.36f))
                            .padding(horizontal = 12.dp, vertical = 4.dp)
                    ) {
                        Box(modifier = Modifier.size(7.dp).clip(CircleShape).background(Color(0xFFFF453A)))
                        Text(
                            text = String.format(Locale.US, "REC %02d:%02d · 1080p", recElapsedSec / 60, recElapsedSec % 60),
                            color = Color.White,
                            fontSize = 11.5.sp,
                            fontWeight = FontWeight.Bold,
                            fontFamily = FontFamily.Monospace
                        )
                    }
                }
            }

            Column(
                modifier = Modifier
                    .align(Alignment.BottomCenter)
                    .fillMaxWidth()
                    .padding(bottom = 24.dp),
                horizontalAlignment = Alignment.CenterHorizontally,
                verticalArrangement = Arrangement.spacedBy(10.dp)
            ) {
                if (!isLiveSharing && shareTargetCandidates.isNotEmpty()) {
                    Row(
                        modifier = Modifier
                            .fillMaxWidth()
                            .horizontalScroll(rememberScrollState())
                            .padding(horizontal = 16.dp),
                        horizontalArrangement = Arrangement.spacedBy(8.dp),
                        verticalAlignment = Alignment.CenterVertically
                    ) {
                        Icon(
                            imageVector = Icons.Rounded.Videocam,
                            contentDescription = null,
                            tint = ThemeColors.accentCyan,
                            modifier = Modifier.size(18.dp)
                        )
                        shareTargetCandidates.forEach { peer ->
                            Box(
                                modifier = Modifier
                                    .clip(CircleShape)
                                    .background(ThemeColors.accentBlue.copy(alpha = 0.32f))
                                    .border(1.dp, ThemeColors.accentCyan.copy(alpha = 0.48f), CircleShape)
                                    .clickable { startSharing(peer.deviceKey) }
                                    .padding(horizontal = 12.dp, vertical = 7.dp)
                            ) {
                                Text(
                                    text = "Share → ${peer.displayName}",
                                    color = Color.White,
                                    fontSize = 11.5.sp,
                                    fontWeight = FontWeight.Bold
                                )
                            }
                        }
                    }
                }

                // Studio Controls: Zoom + Torch + REC + Stop Live
                Row(
                    horizontalArrangement = Arrangement.spacedBy(8.dp),
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    if (availableZooms.size > 1) {
                        availableZooms.forEach { factor ->
                            val fFloat = factor.toFloat()
                            ZoomPillChip(
                                label = OrbitConstellationEngine.formatZoomLabel(factor),
                                selected = kotlin.math.abs(currentZoom - fFloat) < 0.18f
                            ) {
                                currentZoom = controller.setZoom(fFloat)
                                syncRemoteStatus()
                            }
                        }
                    }

                    if (!useFront) {
                        IconButton(
                            onClick = {
                                torchOn = controller.setTorch(!torchOn)
                                syncRemoteStatus()
                            },
                            modifier = Modifier
                                .size(34.dp)
                                .clip(CircleShape)
                                .background(if (torchOn) Color(0xFFFFD60A).copy(alpha = 0.28f) else Color.Black.copy(alpha = 0.55f))
                        ) {
                            Icon(
                                imageVector = if (torchOn) Icons.Rounded.FlashlightOn else Icons.Rounded.FlashlightOff,
                                contentDescription = "Torch",
                                tint = if (torchOn) Color(0xFFFFD60A) else Color.White,
                                modifier = Modifier.size(16.dp)
                            )
                        }
                    }

                    Row(
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.spacedBy(4.dp),
                        modifier = Modifier
                            .clip(CircleShape)
                            .background(if (isRecording) Color(0xFFFF453A) else Color.Black.copy(alpha = 0.62f))
                            .clickable {
                                if (isRecording) {
                                    val savedMsg = controller.stopRecording()
                                    isRecording = false
                                    recStartedAtMs = 0L
                                    statusText = savedMsg
                                    constellationService.reportLocalNotice(savedMsg)
                                } else {
                                    if (controller.startRecording()) {
                                        isRecording = true
                                        recStartedAtMs = System.currentTimeMillis()
                                        statusText = "Recording 1080p..."
                                    }
                                }
                                syncRemoteStatus()
                            }
                            .padding(horizontal = 11.dp, vertical = 7.dp)
                    ) {
                        Icon(
                            imageVector = if (isRecording) Icons.Rounded.Stop else Icons.Rounded.FiberManualRecord,
                            contentDescription = "Record",
                            tint = if (isRecording) Color.White else Color(0xFFFF453A),
                            modifier = Modifier.size(14.dp)
                        )
                        Text(
                            text = if (isRecording) "Stop" else "REC",
                            color = if (isRecording) Color.White else Color(0xFFFF453A),
                            fontSize = 11.5.sp,
                            fontWeight = FontWeight.Bold
                        )
                    }

                    if (isLiveSharing) {
                        Box(
                            modifier = Modifier
                                .clip(CircleShape)
                                .background(Color(0xFFFF453A).copy(alpha = 0.78f))
                                .clickable {
                                    controller.setLiveSharing(false)
                                    scope.launch { constellationService.stopOutgoingCameraShare() }
                                }
                                .padding(horizontal = 11.dp, vertical = 7.dp)
                        ) {
                            Text("Stop Live", color = Color.White, fontSize = 11.5.sp, fontWeight = FontWeight.Bold)
                        }
                    }
                }

                Text(
                    text = statusText,
                    color = Color.White,
                    fontSize = 12.sp,
                    fontWeight = FontWeight.SemiBold,
                    modifier = Modifier
                        .clip(CircleShape)
                        .background(Color.Black.copy(alpha = 0.55f))
                        .padding(horizontal = 12.dp, vertical = 5.dp)
                )

                Box(
                    modifier = Modifier
                        .size(70.dp)
                        .clip(CircleShape)
                        .border(4.dp, Color.White, CircleShape)
                        .padding(6.dp)
                        .clip(CircleShape)
                        .background(Color.White)
                        .clickable(enabled = hasPermission) {
                            haptic.performHapticFeedback(HapticFeedbackType.LongPress)
                            controller.captureJpeg { ok, msg ->
                                statusText = msg
                                if (ok) constellationService.reportLocalNotice("Photo saved to Pictures/Orbit")
                            }
                        }
                )
            }
        }
    }
}

@Composable
private fun ZoomPillChip(label: String, selected: Boolean, onClick: () -> Unit) {
    Box(
        modifier = Modifier
            .clip(CircleShape)
            .background(if (selected) ThemeColors.accentCyan else Color.Black.copy(alpha = 0.55f))
            .clickable(onClick = onClick)
            .padding(horizontal = 10.dp, vertical = 6.dp)
    ) {
        Text(
            text = label,
            color = if (selected) Color.Black else Color.White,
            fontSize = 11.5.sp,
            fontWeight = FontWeight.Bold
        )
    }
}

private class Camera2StudioController(
    private val context: Context,
    private val onFrame: (ByteArray) -> Unit,
    private val onCapsUpdated: (zooms: List<Double>, currentZoom: Float) -> Unit,
    private val onStatusMsg: (String) -> Unit
) {
    private val cameraManager = context.getSystemService(Context.CAMERA_SERVICE) as CameraManager
    private var bgThread: HandlerThread? = null
    private var bgHandler: Handler? = null
    private var cameraDevice: CameraDevice? = null
    private var captureSession: CameraCaptureSession? = null
    private var jpegReader: ImageReader? = null
    private var streamReader: ImageReader? = null
    private var previewSurface: Surface? = null
    private var mediaRecorder: MediaRecorder? = null
    private var recorderPfd: ParcelFileDescriptor? = null
    private var recordingUri: Uri? = null

    private var activeCamId: String? = null
    private var sensorOrientation: Int = 90
    private var minZoomRatio: Float = 1.0f
    private var maxZoomRatio: Float = 4.0f
    private var currentZoomRatio: Float = 1.0f
    private var currentTorch: Boolean = false
    private var currentFront: Boolean? = null
    private var attachedTextureView: TextureView? = null
    private val liveSharing = AtomicBoolean(false)
    private val isRecordingVideo = AtomicBoolean(false)
    private val pendingFrameSnap = AtomicBoolean(false)
    private val openGeneration = AtomicInteger(0)
    private var snapCallback: ((Boolean, String) -> Unit)? = null
    private var lastFrameEmitMs: Long = 0L

    fun setLiveSharing(enabled: Boolean) {
        liveSharing.set(enabled)
        lastFrameEmitMs = 0L
    }

    fun attachTextureView(tv: TextureView, front: Boolean) {
        attachedTextureView = tv
        tv.surfaceTextureListener = object : TextureView.SurfaceTextureListener {
            override fun onSurfaceTextureAvailable(surface: SurfaceTexture, width: Int, height: Int) {
                openCamera(tv, front)
            }
            override fun onSurfaceTextureSizeChanged(surface: SurfaceTexture, width: Int, height: Int) {}
            override fun onSurfaceTextureDestroyed(surface: SurfaceTexture): Boolean {
                release()
                return true
            }
            override fun onSurfaceTextureUpdated(surface: SurfaceTexture) {}
        }
        if (tv.isAvailable) {
            openCamera(tv, front)
        }
    }

    fun switchFacing(tv: TextureView, front: Boolean) {
        if (currentFront != null && currentFront != front && tv.isAvailable) {
            if (isRecordingVideo.get()) stopRecording()
            currentTorch = false
            currentZoomRatio = 1.0f
            openCamera(tv, front)
        }
    }

    fun setZoom(factor: Float): Float {
        val clamped = factor.coerceIn(minZoomRatio, maxZoomRatio)
        currentZoomRatio = clamped
        updateRepeatingRequest()
        return clamped
    }

    fun setTorch(on: Boolean): Boolean {
        val hasFlash = activeCamId?.let { id ->
            runCatching { cameraManager.getCameraCharacteristics(id).get(CameraCharacteristics.FLASH_INFO_AVAILABLE) == true }.getOrDefault(false)
        } ?: false
        currentTorch = if (hasFlash && currentFront != true) on else false
        updateRepeatingRequest()
        return currentTorch
    }

    @SuppressLint("MissingPermission")
    private fun openCamera(tv: TextureView, front: Boolean) {
        val st = tv.surfaceTexture ?: return
        st.setDefaultBufferSize(1280, 960)
        currentFront = front
        ensureThread()
        val handler = bgHandler ?: return
        val gen = openGeneration.incrementAndGet()

        handler.post {
            if (gen != openGeneration.get()) return@post
            closeCameraOnly()
            lastFrameEmitMs = 0L

            val targetLens = if (front) CameraCharacteristics.LENS_FACING_FRONT else CameraCharacteristics.LENS_FACING_BACK
            val camId = cameraManager.cameraIdList.firstOrNull { id ->
                cameraManager.getCameraCharacteristics(id).get(CameraCharacteristics.LENS_FACING) == targetLens
            } ?: cameraManager.cameraIdList.firstOrNull() ?: return@post
            activeCamId = camId

            val chars = cameraManager.getCameraCharacteristics(camId)
            sensorOrientation = chars.get(CameraCharacteristics.SENSOR_ORIENTATION) ?: 90
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) {
                val zRange = chars.get(CameraCharacteristics.CONTROL_ZOOM_RATIO_RANGE)
                minZoomRatio = zRange?.lower ?: 1.0f
                maxZoomRatio = (zRange?.upper ?: 4.0f).coerceAtMost(8.0f)
            } else {
                minZoomRatio = 1.0f
                maxZoomRatio = 1.0f
            }
            currentZoomRatio = 1.0f.coerceIn(minZoomRatio, maxZoomRatio)
            val computedZooms: List<Double> = if (front) {
                buildList {
                    if (minZoomRatio <= 0.85f) {
                        add(kotlin.math.round(minZoomRatio * 10.0) / 10.0)
                    }
                    add(1.0)
                    if (maxZoomRatio >= 1.5f) add(1.5)
                    if (maxZoomRatio >= 1.95f) add(2.0)
                }
            } else {
                buildList {
                    if (minZoomRatio <= 0.55f) {
                        add(0.5)
                    } else if (minZoomRatio <= 0.8f) {
                        add(kotlin.math.round(minZoomRatio * 10.0) / 10.0)
                    }
                    add(1.0)
                    if (maxZoomRatio >= 1.95f) add(2.0)
                }
            }
            Handler(context.mainLooper).post {
                if (gen == openGeneration.get()) {
                    onCapsUpdated(computedZooms, currentZoomRatio)
                }
            }

            val yuvReader = ImageReader.newInstance(960, 720, ImageFormat.YUV_420_888, 2)
            yuvReader.setOnImageAvailableListener({ r ->
                val img = r.acquireLatestImage() ?: return@setOnImageAvailableListener
                img.use { image ->
                    val wantSnap = pendingFrameSnap.compareAndSet(true, false)
                    val nowMs = System.currentTimeMillis()
                    val wantLive = liveSharing.get() && (nowMs - lastFrameEmitMs >= 45L)
                    if (!wantSnap && !wantLive) return@use
                    if (wantLive) lastFrameEmitMs = nowMs

                    val rotatedJpeg = encodeYuvImageToOrientedJpeg(image, front = (currentFront == true), quality = if (wantSnap) 90 else 68)
                    if (rotatedJpeg != null) {
                        if (wantLive) onFrame(rotatedJpeg)
                        if (wantSnap) {
                            val saved = saveToMediaStore(rotatedJpeg)
                            val cb = snapCallback
                            snapCallback = null
                            Handler(context.mainLooper).post {
                                cb?.invoke(saved, if (saved) "Saved to Pictures/Orbit ✓" else "Save failed")
                            }
                        }
                    }
                }
            }, handler)
            streamReader = yuvReader

            jpegReader = if (!isRecordingVideo.get()) ImageReader.newInstance(1920, 1440, ImageFormat.JPEG, 2) else null
            previewSurface = Surface(st)

            runCatching {
                cameraManager.openCamera(camId, object : CameraDevice.StateCallback() {
                    override fun onOpened(camera: CameraDevice) {
                        if (gen != openGeneration.get()) {
                            runCatching { camera.close() }
                            return
                        }
                        cameraDevice = camera
                        createActiveSession(camera, gen)
                    }
                    override fun onDisconnected(camera: CameraDevice) {
                        runCatching { camera.close() }
                        if (cameraDevice === camera) cameraDevice = null
                    }
                    override fun onError(camera: CameraDevice, error: Int) {
                        runCatching { camera.close() }
                        if (cameraDevice === camera) cameraDevice = null
                    }
                }, handler)
            }
        }
    }

    @Suppress("DEPRECATION")
    private fun createActiveSession(camera: CameraDevice, expectedGen: Int = openGeneration.get()) {
        if (expectedGen != openGeneration.get()) return
        val prev = previewSurface ?: return
        val yuv = streamReader ?: return
        val surfaces = buildList {
            add(prev)
            add(yuv.surface)
            val recSurface = if (isRecordingVideo.get()) runCatching { mediaRecorder?.surface }.getOrNull() else null
            if (recSurface != null) {
                add(recSurface)
            } else {
                jpegReader?.surface?.let { add(it) }
            }
        }
        runCatching { captureSession?.close() }
        captureSession = null
        runCatching {
            camera.createCaptureSession(surfaces, object : CameraCaptureSession.StateCallback() {
                override fun onConfigured(session: CameraCaptureSession) {
                    if (expectedGen != openGeneration.get()) {
                        runCatching { session.close() }
                        return
                    }
                    captureSession = session
                    updateRepeatingRequest(surfacesToTarget = if (isRecordingVideo.get()) listOfNotNull(prev, yuv.surface, runCatching { mediaRecorder?.surface }.getOrNull()) else listOf(prev, yuv.surface))
                    if (isRecordingVideo.get()) {
                        runCatching { mediaRecorder?.start() }.onFailure {
                            Handler(context.mainLooper).post { onStatusMsg("Recorder start failed") }
                        }
                    }
                }
                override fun onConfigureFailed(session: CameraCaptureSession) {
                    Handler(context.mainLooper).post { onStatusMsg("Camera session failed") }
                }
            }, bgHandler)
        }
    }

    private fun updateRepeatingRequest(surfacesToTarget: List<Surface>? = null) {
        val cam = cameraDevice ?: return
        val sess = captureSession ?: return
        val prev = previewSurface ?: return
        val yuv = streamReader ?: return
        val recSurface = if (isRecordingVideo.get()) runCatching { mediaRecorder?.surface }.getOrNull() else null
        val targets = surfacesToTarget ?: listOfNotNull(prev, yuv.surface, recSurface)
        val template = if (isRecordingVideo.get()) CameraDevice.TEMPLATE_RECORD else CameraDevice.TEMPLATE_PREVIEW
        runCatching {
            val builder = cam.createCaptureRequest(template).apply {
                targets.forEach { addTarget(it) }
                set(
                    CaptureRequest.CONTROL_AF_MODE,
                    if (isRecordingVideo.get() || liveSharing.get()) CaptureRequest.CONTROL_AF_MODE_CONTINUOUS_VIDEO else CaptureRequest.CONTROL_AF_MODE_CONTINUOUS_PICTURE
                )
                if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) {
                    set(CaptureRequest.CONTROL_ZOOM_RATIO, currentZoomRatio)
                }
                set(
                    CaptureRequest.FLASH_MODE,
                    if (currentTorch && currentFront != true) CaptureRequest.FLASH_MODE_TORCH else CaptureRequest.FLASH_MODE_OFF
                )
            }
            sess.setRepeatingRequest(builder.build(), null, bgHandler)
        }
    }

    fun startRecording(): Boolean {
        val cam = cameraDevice ?: return false
        if (isRecordingVideo.get()) return true

        val hasAudio = ContextCompat.checkSelfPermission(context, Manifest.permission.RECORD_AUDIO) == PackageManager.PERMISSION_GRANTED
        val cv = ContentValues().apply {
            put(MediaStore.Video.Media.DISPLAY_NAME, "Orbit_${System.currentTimeMillis()}.mp4")
            put(MediaStore.Video.Media.MIME_TYPE, "video/mp4")
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
                put(MediaStore.Video.Media.RELATIVE_PATH, "Movies/Orbit")
                put(MediaStore.Video.Media.IS_PENDING, 1)
            }
        }
        val uri = context.contentResolver.insert(MediaStore.Video.Media.EXTERNAL_CONTENT_URI, cv) ?: return false
        val pfd = runCatching { context.contentResolver.openFileDescriptor(uri, "w") }.getOrNull() ?: return false

        val mr = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) MediaRecorder(context) else @Suppress("DEPRECATION") MediaRecorder()
        val videoSize = activeCamId?.let { id ->
            runCatching {
                cameraManager.getCameraCharacteristics(id)
                    .get(CameraCharacteristics.SCALER_STREAM_CONFIGURATION_MAP)
                    ?.getOutputSizes(MediaRecorder::class.java)
                    ?.filter { it.width <= 1920 && it.height <= 1080 }
                    ?.maxByOrNull { it.width * it.height }
            }.getOrNull()
        }
        val recW = videoSize?.width ?: 1920
        val recH = videoSize?.height ?: 1080
        val ok = runCatching {
            if (hasAudio) mr.setAudioSource(MediaRecorder.AudioSource.MIC)
            mr.setVideoSource(MediaRecorder.VideoSource.SURFACE)
            mr.setOutputFormat(MediaRecorder.OutputFormat.MPEG_4)
            mr.setOutputFile(pfd.fileDescriptor)
            mr.setVideoEncodingBitRate(12_000_000)
            mr.setVideoFrameRate(30)
            mr.setVideoSize(recW, recH)
            mr.setVideoEncoder(MediaRecorder.VideoEncoder.H264)
            if (hasAudio) {
                mr.setAudioEncoder(MediaRecorder.AudioEncoder.AAC)
                mr.setAudioEncodingBitRate(128_000)
                mr.setAudioSamplingRate(44_100)
            }
            mr.setOrientationHint(if (currentFront == true) (sensorOrientation % 360) else (sensorOrientation % 360))
            mr.prepare()
            true
        }.getOrDefault(false)

        if (!ok) {
            runCatching { mr.release() }
            runCatching { pfd.close() }
            runCatching { context.contentResolver.delete(uri, null, null) }
            onStatusMsg("1080p recorder unavailable")
            return false
        }

        recordingUri = uri
        recorderPfd = pfd
        mediaRecorder = mr
        isRecordingVideo.set(true)
        createActiveSession(cam)
        return true
    }

    fun stopRecording(): String {
        if (!isRecordingVideo.compareAndSet(true, false)) return "Ready"
        val savedOk = runCatching {
            mediaRecorder?.stop()
            true
        }.getOrDefault(false)
        runCatching { mediaRecorder?.reset() }
        runCatching { mediaRecorder?.release() }
        mediaRecorder = null
        runCatching { recorderPfd?.close() }
        recorderPfd = null

        val uri = recordingUri
        recordingUri = null
        if (uri != null) {
            if (savedOk && Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
                val done = ContentValues().apply { put(MediaStore.Video.Media.IS_PENDING, 0) }
                runCatching { context.contentResolver.update(uri, done, null, null) }
            } else if (!savedOk) {
                runCatching { context.contentResolver.delete(uri, null, null) }
            }
        }
        cameraDevice?.let { createActiveSession(it) }
        return if (savedOk) "Saved 1080p clip to Movies/Orbit ✓" else "Recording stopped"
    }

    fun captureJpeg(onDone: (Boolean, String) -> Unit) {
        if (liveSharing.get() || isRecordingVideo.get() || jpegReader == null) {
            snapCallback = onDone
            pendingFrameSnap.set(true)
            return
        }
        val cam = cameraDevice ?: return onDone(false, "Camera warming up")
        val sess = captureSession ?: return onDone(false, "Session not ready")
        val reader = jpegReader ?: return onDone(false, "Reader missing")

        reader.setOnImageAvailableListener({ r ->
            val img = r.acquireLatestImage() ?: return@setOnImageAvailableListener
            img.use {
                val buf = it.planes[0].buffer
                val bytes = ByteArray(buf.remaining())
                buf.get(bytes)
                val saved = saveToMediaStore(bytes)
                Handler(context.mainLooper).post {
                    onDone(saved, if (saved) "Saved to Pictures/Orbit ✓" else "Save failed")
                }
            }
        }, bgHandler)

        runCatching {
            val captureReq = cam.createCaptureRequest(CameraDevice.TEMPLATE_STILL_CAPTURE).apply {
                addTarget(reader.surface)
                set(CaptureRequest.CONTROL_AF_MODE, CaptureRequest.CONTROL_AF_MODE_CONTINUOUS_PICTURE)
                set(CaptureRequest.JPEG_ORIENTATION, sensorOrientation)
            }.build()
            sess.capture(captureReq, null, bgHandler)
        }.onFailure {
            onDone(false, "Capture error")
        }
    }

    private fun encodeYuvImageToOrientedJpeg(image: Image, front: Boolean, quality: Int): ByteArray? {
        return runCatching {
            val width = image.width
            val height = image.height
            val nv21 = yuv420888ToNv21(image)
            val yuv = YuvImage(nv21, ImageFormat.NV21, width, height, null)
            val rawOut = ByteArrayOutputStream(width * height / 4)
            yuv.compressToJpeg(Rect(0, 0, width, height), quality, rawOut)
            val rawBytes = rawOut.toByteArray()

            val rotDeg = sensorOrientation % 360
            if (rotDeg == 0 && !front) return@runCatching rawBytes

            val bmp = BitmapFactory.decodeByteArray(rawBytes, 0, rawBytes.size) ?: return@runCatching rawBytes
            val matrix = Matrix()
            if (rotDeg != 0) matrix.postRotate(rotDeg.toFloat())
            if (front) {
                matrix.postScale(-1f, 1f)
            }
            val rotated = Bitmap.createBitmap(bmp, 0, 0, bmp.width, bmp.height, matrix, false)
            if (rotated !== bmp) bmp.recycle()
            val finalOut = ByteArrayOutputStream(rawBytes.size)
            rotated.compress(Bitmap.CompressFormat.JPEG, quality, finalOut)
            rotated.recycle()
            finalOut.toByteArray()
        }.getOrNull()
    }

    private fun yuv420888ToNv21(image: Image): ByteArray {
        val width = image.width
        val height = image.height
        val ySize = width * height
        val uvSize = width * height / 4
        val nv21 = ByteArray(ySize + uvSize * 2)

        val yPlane = image.planes[0]
        val uPlane = image.planes[1]
        val vPlane = image.planes[2]

        val yBuffer = yPlane.buffer
        val uBuffer = uPlane.buffer
        val vBuffer = vPlane.buffer

        val yRowStride = yPlane.rowStride
        val yPixelStride = yPlane.pixelStride
        var pos = 0
        if (yPixelStride == 1 && yRowStride == width) {
            yBuffer.get(nv21, 0, ySize)
            pos = ySize
        } else {
            val rowBuf = ByteArray(yRowStride)
            for (row in 0 until height) {
                val len = minOf(yRowStride, yBuffer.remaining())
                yBuffer.position(row * yRowStride)
                yBuffer.get(rowBuf, 0, len)
                if (yPixelStride == 1) {
                    System.arraycopy(rowBuf, 0, nv21, pos, width)
                    pos += width
                } else {
                    for (col in 0 until width) {
                        nv21[pos++] = rowBuf[col * yPixelStride]
                    }
                }
            }
        }

        val chromaHeight = height / 2
        val chromaWidth = width / 2
        val uRowStride = uPlane.rowStride
        val vRowStride = vPlane.rowStride
        val uPixelStride = uPlane.pixelStride
        val vPixelStride = vPlane.pixelStride

        for (row in 0 until chromaHeight) {
            for (col in 0 until chromaWidth) {
                val vIdx = row * vRowStride + col * vPixelStride
                val uIdx = row * uRowStride + col * uPixelStride
                nv21[pos++] = vBuffer.get(vIdx)
                nv21[pos++] = uBuffer.get(uIdx)
            }
        }
        return nv21
    }

    private fun saveToMediaStore(bytes: ByteArray): Boolean = runCatching {
        val cv = ContentValues().apply {
            put(MediaStore.Images.Media.DISPLAY_NAME, "Orbit_${System.currentTimeMillis()}.jpg")
            put(MediaStore.Images.Media.MIME_TYPE, "image/jpeg")
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
                put(MediaStore.Images.Media.RELATIVE_PATH, "Pictures/Orbit")
            }
        }
        val uri = context.contentResolver.insert(MediaStore.Images.Media.EXTERNAL_CONTENT_URI, cv) ?: return false
        context.contentResolver.openOutputStream(uri)?.use { it.write(bytes) } ?: return false
        true
    }.getOrDefault(false)

    private fun ensureThread() {
        if (bgThread == null) {
            bgThread = HandlerThread("OrbitCamera2").also {
                it.start()
                bgHandler = Handler(it.looper)
            }
        }
    }

    private fun closeCameraOnly() {
        if (isRecordingVideo.get()) stopRecording()
        runCatching { captureSession?.close() }
        captureSession = null
        runCatching { cameraDevice?.close() }
        cameraDevice = null
        runCatching { streamReader?.close() }
        streamReader = null
        runCatching { jpegReader?.close() }
        jpegReader = null
        runCatching { previewSurface?.release() }
        previewSurface = null
    }

    fun release() {
        openGeneration.incrementAndGet()
        liveSharing.set(false)
        closeCameraOnly()
        attachedTextureView = null
        runCatching { bgThread?.quitSafely() }
        bgThread = null
        bgHandler = null
    }
}
