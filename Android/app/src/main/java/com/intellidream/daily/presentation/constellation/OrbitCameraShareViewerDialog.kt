package com.intellidream.daily.presentation.constellation

import android.graphics.BitmapFactory
import android.view.WindowManager
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.statusBarsPadding
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.Cameraswitch
import androidx.compose.material.icons.rounded.Close
import androidx.compose.material.icons.rounded.FiberManualRecord
import androidx.compose.material.icons.rounded.FlashlightOff
import androidx.compose.material.icons.rounded.FlashlightOn
import androidx.compose.material.icons.rounded.Stop
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableLongStateOf
import androidx.compose.runtime.mutableStateMapOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.platform.LocalConfiguration
import androidx.compose.ui.platform.LocalView
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.window.Dialog
import androidx.compose.ui.window.DialogProperties
import androidx.compose.ui.window.DialogWindowProvider
import com.intellidream.daily.designsystem.ThemeColors
import com.intellidream.daily.model.OrbitCameraStreamSession
import com.intellidream.daily.network.OrbitConstellationService
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.delay
import kotlinx.coroutines.isActive
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import java.util.Locale
import java.util.concurrent.ConcurrentHashMap
import java.util.concurrent.atomic.AtomicBoolean
import kotlin.math.abs

@Composable
fun OrbitCameraShareViewerDialog(
    constellationService: OrbitConstellationService,
    onDismiss: () -> Unit
) {
    val cams by constellationService.activeIncomingCameras.collectAsState()
    val scope = rememberCoroutineScope()
    val view = LocalView.current
    val isFoldable = LocalConfiguration.current.screenWidthDp >= 600

    val frameBitmaps = remember { mutableStateMapOf<String, ImageBitmap>() }
    val decodingFlags = remember { ConcurrentHashMap<String, AtomicBoolean>() }
    var nowMs by remember { mutableLongStateOf(System.currentTimeMillis()) }

    LaunchedEffect(Unit) {
        while (isActive) {
            nowMs = System.currentTimeMillis()
            delay(1000L)
        }
    }

    DisposableEffect(constellationService) {
        constellationService.onIncomingCameraFrame = { sid, jpegBytes ->
            val gate = decodingFlags.getOrPut(sid) { AtomicBoolean(false) }
            if (gate.compareAndSet(false, true)) {
                scope.launch(Dispatchers.Default) {
                    try {
                        val bmp = BitmapFactory.decodeByteArray(jpegBytes, 0, jpegBytes.size)?.asImageBitmap()
                        if (bmp != null) {
                            withContext(Dispatchers.Main) {
                                frameBitmaps[sid] = bmp
                            }
                        }
                    } finally {
                        gate.set(false)
                    }
                }
            }
        }
        constellationService.onCameraSessionRemoved = { sid ->
            scope.launch(Dispatchers.Main) {
                frameBitmaps.remove(sid)
            }
        }
        onDispose {
            constellationService.onIncomingCameraFrame = null
            constellationService.onCameraSessionRemoved = null
        }
    }

    DisposableEffect(Unit) {
        val win = (view.parent as? DialogWindowProvider)?.window
        win?.addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
        onDispose {
            win?.clearFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
        }
    }

    Dialog(
        onDismissRequest = {
            scope.launch { constellationService.stopAllIncomingCameras() }
            onDismiss()
        },
        properties = DialogProperties(usePlatformDefaultWidth = false)
    ) {
        Box(
            modifier = Modifier
                .fillMaxSize()
                .background(Color.Black)
        ) {
            if (cams.isEmpty()) {
                Column(
                    modifier = Modifier.align(Alignment.Center),
                    horizontalAlignment = Alignment.CenterHorizontally,
                    verticalArrangement = Arrangement.spacedBy(10.dp)
                ) {
                    CircularProgressIndicator(color = ThemeColors.accentCyan)
                    Text("Waiting for camera stream...", color = Color.White.copy(alpha = 0.78f), fontSize = 13.sp)
                    Box(
                        modifier = Modifier
                            .clip(CircleShape)
                            .background(ThemeColors.accentCyan)
                            .clickable {
                                scope.launch { constellationService.stopAllIncomingCameras() }
                                onDismiss()
                            }
                            .padding(horizontal = 16.dp, vertical = 8.dp)
                    ) {
                        Text("Close", color = Color.Black, fontWeight = FontWeight.Bold, fontSize = 13.sp)
                    }
                }
            } else if (cams.size >= 2 && isFoldable) {
                Row(
                    modifier = Modifier
                        .fillMaxSize()
                        .padding(8.dp),
                    horizontalArrangement = Arrangement.spacedBy(8.dp)
                ) {
                    cams.take(2).forEach { cam ->
                        ViewerCameraCard(
                            session = cam,
                            bitmap = frameBitmaps[cam.sessionId],
                            nowMs = nowMs,
                            constellationService = constellationService,
                            modifier = Modifier
                                .weight(1f)
                                .fillMaxHeight()
                        )
                    }
                }
            } else {
                ViewerCameraCard(
                    session = cams.first(),
                    bitmap = frameBitmaps[cams.first().sessionId],
                    nowMs = nowMs,
                    constellationService = constellationService,
                    modifier = Modifier.fillMaxSize()
                )
            }
        }
    }
}

@Composable
private fun ViewerCameraCard(
    session: OrbitCameraStreamSession,
    bitmap: ImageBitmap?,
    nowMs: Long,
    constellationService: OrbitConstellationService,
    modifier: Modifier = Modifier
) {
    val scope = rememberCoroutineScope()

    Box(
        modifier = modifier
            .clip(RoundedCornerShape(16.dp))
            .background(Color.Black)
    ) {
        if (bitmap != null) {
            Image(
                bitmap = bitmap,
                contentDescription = session.deviceName,
                contentScale = ContentScale.Fit,
                modifier = Modifier.fillMaxSize()
            )
        } else {
            Column(
                modifier = Modifier.align(Alignment.Center),
                horizontalAlignment = Alignment.CenterHorizontally,
                verticalArrangement = Arrangement.spacedBy(10.dp)
            ) {
                CircularProgressIndicator(color = ThemeColors.accentCyan)
                Text(session.statusText, color = Color.White.copy(alpha = 0.78f), fontSize = 12.5.sp)
                Box(
                    modifier = Modifier
                        .clip(CircleShape)
                        .background(ThemeColors.accentCyan)
                        .clickable { constellationService.retryIncomingCamera(session.sessionId) }
                        .padding(horizontal = 14.dp, vertical = 6.dp)
                ) {
                    Text("Retry", color = Color.Black, fontWeight = FontWeight.Bold, fontSize = 12.sp)
                }
            }
        }

        // Top Overlay
        Row(
            modifier = Modifier
                .fillMaxWidth()
                .statusBarsPadding()
                .padding(horizontal = 14.dp, vertical = 12.dp)
                .align(Alignment.TopCenter),
            horizontalArrangement = Arrangement.SpaceBetween,
            verticalAlignment = Alignment.CenterVertically
        ) {
            IconButton(
                onClick = { scope.launch { constellationService.disconnectIncomingCamera(session.sessionId) } },
                modifier = Modifier
                    .size(38.dp)
                    .clip(CircleShape)
                    .background(Color.Black.copy(alpha = 0.62f))
            ) {
                Icon(Icons.Rounded.Close, contentDescription = "Close", tint = Color.White)
            }

            Row(
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(6.dp),
                modifier = Modifier
                    .clip(CircleShape)
                    .background(Color.Black.copy(alpha = 0.65f))
                    .padding(horizontal = 12.dp, vertical = 6.dp)
            ) {
                Box(
                    modifier = Modifier
                        .size(7.dp)
                        .clip(CircleShape)
                        .background(if (session.isConnected) Color(0xFF34C759) else Color(0xFFFF9F0A))
                )
                Text(session.deviceName, color = Color.White, fontSize = 12.sp, fontWeight = FontWeight.Bold)
                Text(
                    text = "${session.fps} fps · LAN",
                    color = ThemeColors.accentCyan,
                    fontSize = 11.sp,
                    fontWeight = FontWeight.SemiBold,
                    fontFamily = FontFamily.Monospace
                )
            }

            if (session.isRecording && session.recStartedAtMs != null) {
                val sec = ((nowMs - session.recStartedAtMs!!) / 1000L).toInt().coerceAtLeast(0)
                Row(
                    verticalAlignment = Alignment.CenterVertically,
                    horizontalArrangement = Arrangement.spacedBy(4.dp),
                    modifier = Modifier
                        .clip(CircleShape)
                        .background(Color(0xFFFF453A).copy(alpha = 0.8f))
                        .padding(horizontal = 9.dp, vertical = 5.dp)
                ) {
                    Box(modifier = Modifier.size(6.dp).clip(CircleShape).background(Color.White))
                    Text(
                        text = String.format(Locale.US, "%02d:%02d", sec / 60, sec % 60),
                        color = Color.White,
                        fontSize = 11.sp,
                        fontWeight = FontWeight.Bold,
                        fontFamily = FontFamily.Monospace
                    )
                }
            } else {
                Spacer(modifier = Modifier.size(38.dp))
            }
        }

        // Bottom Controls
        Row(
            modifier = Modifier
                .align(Alignment.BottomCenter)
                .padding(bottom = 24.dp),
            horizontalArrangement = Arrangement.spacedBy(8.dp),
            verticalAlignment = Alignment.CenterVertically
        ) {
            IconButton(
                onClick = { scope.launch { constellationService.sendCameraControl(session.sessionId, session.deviceKey, "flip") } },
                modifier = Modifier
                    .size(36.dp)
                    .clip(CircleShape)
                    .background(Color.Black.copy(alpha = 0.65f))
            ) {
                Icon(Icons.Rounded.Cameraswitch, contentDescription = "Flip", tint = Color.White, modifier = Modifier.size(16.dp))
            }

            if (session.availableZooms.size > 1) {
                session.availableZooms.forEach { factor ->
                    val valStr = String.format(Locale.US, "%.2f", factor)
                    val selected = abs(session.zoom - factor) < 0.18
                    Box(
                        modifier = Modifier
                            .clip(CircleShape)
                            .background(if (selected) ThemeColors.accentCyan else Color.Black.copy(alpha = 0.65f))
                            .clickable {
                                scope.launch { constellationService.sendCameraControl(session.sessionId, session.deviceKey, "zoom", valStr) }
                            }
                            .padding(horizontal = 10.dp, vertical = 7.dp)
                    ) {
                        Text(
                            com.intellidream.daily.model.OrbitConstellationEngine.formatZoomLabel(factor),
                            color = if (selected) Color.Black else Color.White,
                            fontSize = 11.5.sp,
                            fontWeight = FontWeight.Bold
                        )
                    }
                }
            }

            if (session.facing == "back") {
                IconButton(
                    onClick = { scope.launch { constellationService.sendCameraControl(session.sessionId, session.deviceKey, "torch", "toggle") } },
                    modifier = Modifier
                        .size(36.dp)
                        .clip(CircleShape)
                        .background(if (session.torchOn) Color(0xFFFFD60A).copy(alpha = 0.32f) else Color.Black.copy(alpha = 0.65f))
                ) {
                    Icon(
                        imageVector = if (session.torchOn) Icons.Rounded.FlashlightOn else Icons.Rounded.FlashlightOff,
                        contentDescription = "Torch",
                        tint = if (session.torchOn) Color(0xFFFFD60A) else Color.White,
                        modifier = Modifier.size(16.dp)
                    )
                }
            }

            Row(
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.spacedBy(4.dp),
                modifier = Modifier
                    .clip(CircleShape)
                    .background(if (session.isRecording) Color(0xFFFF453A) else Color(0xFFFF453A).copy(alpha = 0.48f))
                    .clickable {
                        val cmd = if (session.isRecording) "rec_stop" else "rec_start"
                        scope.launch { constellationService.sendCameraControl(session.sessionId, session.deviceKey, cmd) }
                    }
                    .padding(horizontal = 11.dp, vertical = 7.dp)
            ) {
                Icon(
                    imageVector = if (session.isRecording) Icons.Rounded.Stop else Icons.Rounded.FiberManualRecord,
                    contentDescription = "Rec",
                    tint = Color.White,
                    modifier = Modifier.size(14.dp)
                )
                Text(if (session.isRecording) "Stop" else "REC", color = Color.White, fontSize = 11.5.sp, fontWeight = FontWeight.Bold)
            }
        }
    }
}
