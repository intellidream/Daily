package com.intellidream.daily.presentation.constellation

import android.Manifest
import android.annotation.SuppressLint
import android.content.ContentValues
import android.content.Context
import android.content.pm.PackageManager
import android.graphics.ImageFormat
import android.graphics.SurfaceTexture
import android.hardware.camera2.CameraCaptureSession
import android.hardware.camera2.CameraCharacteristics
import android.hardware.camera2.CameraDevice
import android.hardware.camera2.CameraManager
import android.hardware.camera2.CaptureRequest
import android.media.ImageReader
import android.os.Build
import android.os.Handler
import android.os.HandlerThread
import android.provider.MediaStore
import android.view.Surface
import android.view.TextureView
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
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.statusBarsPadding
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.Cameraswitch
import androidx.compose.material.icons.rounded.Close
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.hapticfeedback.HapticFeedbackType
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalHapticFeedback
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.viewinterop.AndroidView
import androidx.compose.ui.window.Dialog
import androidx.compose.ui.window.DialogProperties
import androidx.core.content.ContextCompat
import com.intellidream.daily.designsystem.ThemeColors
import com.intellidream.daily.model.OrbitCameraShutterRequest
import com.intellidream.daily.network.OrbitConstellationService
import kotlinx.coroutines.delay

@Composable
fun OrbitRemoteCameraDialog(
    request: OrbitCameraShutterRequest?,
    constellationService: OrbitConstellationService,
    onDismiss: () -> Unit
) {
    val context = LocalContext.current
    val haptic = LocalHapticFeedback.current

    var hasPermission by remember {
        mutableStateOf(
            ContextCompat.checkSelfPermission(context, Manifest.permission.CAMERA) == PackageManager.PERMISSION_GRANTED
        )
    }
    var useFront by remember { mutableStateOf(false) }
    var statusText by remember { mutableStateOf("Ready") }
    var countdown by remember { mutableIntStateOf(0) }
    var flashPulse by remember { mutableStateOf(false) }
    var handledReqId by remember { mutableStateOf<String?>(null) }

    val permLauncher = rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()) { granted ->
        hasPermission = granted
        if (!granted) statusText = "Camera permission denied"
    }

    LaunchedEffect(Unit) {
        if (!hasPermission) {
            permLauncher.launch(Manifest.permission.CAMERA)
        }
    }

    val controller = remember(context) { Camera2ShutterController(context.applicationContext) }
    DisposableEffect(Unit) {
        onDispose { controller.release() }
    }

    LaunchedEffect(request?.id, hasPermission) {
        val req = request ?: return@LaunchedEffect
        if (!hasPermission || req.id == handledReqId) return@LaunchedEffect
        handledReqId = req.id
        when (req.op) {
            "flip" -> {
                useFront = !useFront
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

    Dialog(
        onDismissRequest = {
            controller.release()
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

            Row(
                modifier = Modifier
                    .fillMaxWidth()
                    .statusBarsPadding()
                    .padding(horizontal = 16.dp, vertical = 12.dp)
                    .align(Alignment.TopCenter),
                horizontalArrangement = Arrangement.SpaceBetween,
                verticalAlignment = Alignment.CenterVertically
            ) {
                IconButton(
                    onClick = {
                        controller.release()
                        onDismiss()
                    },
                    modifier = Modifier
                        .size(40.dp)
                        .clip(CircleShape)
                        .background(Color.Black.copy(alpha = 0.55f))
                ) {
                    Icon(Icons.Rounded.Close, contentDescription = "Close", tint = Color.White)
                }

                Text(
                    text = request?.let { "Shutter · ${it.sourceDeviceName}" } ?: "Orbit Remote Camera",
                    color = Color.White,
                    fontSize = 12.sp,
                    fontWeight = FontWeight.Bold,
                    modifier = Modifier
                        .clip(CircleShape)
                        .background(Color.Black.copy(alpha = 0.55f))
                        .padding(horizontal = 12.dp, vertical = 6.dp)
                )

                IconButton(
                    onClick = { useFront = !useFront },
                    modifier = Modifier
                        .size(40.dp)
                        .clip(CircleShape)
                        .background(Color.Black.copy(alpha = 0.55f))
                ) {
                    Icon(Icons.Rounded.Cameraswitch, contentDescription = "Flip", tint = Color.White)
                }
            }

            Column(
                modifier = Modifier
                    .align(Alignment.BottomCenter)
                    .padding(bottom = 28.dp),
                horizontalAlignment = Alignment.CenterHorizontally,
                verticalArrangement = Arrangement.spacedBy(10.dp)
            ) {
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
                        .size(72.dp)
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

private class Camera2ShutterController(private val context: Context) {
    private val cameraManager = context.getSystemService(Context.CAMERA_SERVICE) as CameraManager
    private var bgThread: HandlerThread? = null
    private var bgHandler: Handler? = null
    private var cameraDevice: CameraDevice? = null
    private var captureSession: CameraCaptureSession? = null
    private var imageReader: ImageReader? = null
    private var previewSurface: Surface? = null
    private var currentFront: Boolean? = null
    private var attachedTextureView: TextureView? = null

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
            openCamera(tv, front)
        }
    }

    @SuppressLint("MissingPermission")
    private fun openCamera(tv: TextureView, front: Boolean) {
        closeCameraOnly()
        currentFront = front
        ensureThread()

        val targetLens = if (front) CameraCharacteristics.LENS_FACING_FRONT else CameraCharacteristics.LENS_FACING_BACK
        val camId = cameraManager.cameraIdList.firstOrNull { id ->
            cameraManager.getCameraCharacteristics(id).get(CameraCharacteristics.LENS_FACING) == targetLens
        } ?: cameraManager.cameraIdList.firstOrNull() ?: return

        val reader = ImageReader.newInstance(1920, 1440, ImageFormat.JPEG, 2)
        imageReader = reader
        val st = tv.surfaceTexture ?: return
        st.setDefaultBufferSize(1280, 960)
        previewSurface = Surface(st)

        runCatching {
            cameraManager.openCamera(camId, object : CameraDevice.StateCallback() {
                override fun onOpened(camera: CameraDevice) {
                    cameraDevice = camera
                    createPreviewSession(camera, previewSurface ?: return, reader)
                }
                override fun onDisconnected(camera: CameraDevice) {
                    camera.close()
                    cameraDevice = null
                }
                override fun onError(camera: CameraDevice, error: Int) {
                    camera.close()
                    cameraDevice = null
                }
            }, bgHandler)
        }
    }

    @Suppress("DEPRECATION")
    private fun createPreviewSession(camera: CameraDevice, surface: Surface, reader: ImageReader) {
        runCatching {
            camera.createCaptureSession(listOf(surface, reader.surface), object : CameraCaptureSession.StateCallback() {
                override fun onConfigured(session: CameraCaptureSession) {
                    captureSession = session
                    val req = camera.createCaptureRequest(CameraDevice.TEMPLATE_PREVIEW).apply {
                        addTarget(surface)
                        set(CaptureRequest.CONTROL_AF_MODE, CaptureRequest.CONTROL_AF_MODE_CONTINUOUS_PICTURE)
                    }.build()
                    runCatching { session.setRepeatingRequest(req, null, bgHandler) }
                }
                override fun onConfigureFailed(session: CameraCaptureSession) {}
            }, bgHandler)
        }
    }

    fun captureJpeg(onDone: (Boolean, String) -> Unit) {
        val cam = cameraDevice ?: return onDone(false, "Camera warming up")
        val sess = captureSession ?: return onDone(false, "Session not ready")
        val reader = imageReader ?: return onDone(false, "Reader missing")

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
            }.build()
            sess.capture(captureReq, null, bgHandler)
        }.onFailure {
            onDone(false, "Capture error")
        }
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
        runCatching { captureSession?.close() }
        captureSession = null
        runCatching { cameraDevice?.close() }
        cameraDevice = null
        runCatching { imageReader?.close() }
        imageReader = null
        runCatching { previewSurface?.release() }
        previewSurface = null
    }

    fun release() {
        closeCameraOnly()
        attachedTextureView = null
        runCatching { bgThread?.quitSafely() }
        bgThread = null
        bgHandler = null
    }
}
