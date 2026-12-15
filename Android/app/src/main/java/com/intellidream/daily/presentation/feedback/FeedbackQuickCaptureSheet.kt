package com.intellidream.daily.presentation.feedback

import android.Manifest
import android.content.pm.PackageManager
import android.graphics.BitmapFactory
import android.graphics.RectF
import android.os.Build
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.PickVisualMediaRequest
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.gestures.detectDragGestures
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.aspectRatio
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.statusBarsPadding
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.AutoAwesome
import androidx.compose.material.icons.rounded.CameraAlt
import androidx.compose.material.icons.rounded.CheckCircle
import androidx.compose.material.icons.rounded.Close
import androidx.compose.material.icons.rounded.Mic
import androidx.compose.material.icons.rounded.PhotoLibrary
import androidx.compose.material.icons.rounded.PlayArrow
import androidx.compose.material.icons.rounded.PrivacyTip
import androidx.compose.material.icons.rounded.Send
import androidx.compose.material.icons.rounded.Stop
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.OutlinedTextFieldDefaults
import androidx.compose.material3.Switch
import androidx.compose.material3.SwitchDefaults
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateListOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.platform.LocalConfiguration
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.window.Dialog
import androidx.compose.ui.window.DialogProperties
import androidx.core.content.ContextCompat
import com.intellidream.daily.designsystem.GlassCard
import com.intellidream.daily.designsystem.ThemeColors
import com.intellidream.daily.model.FeedbackAttachmentDraft
import com.intellidream.daily.model.FeedbackDiagnosticsBuffer
import com.intellidream.daily.model.FeedbackIngestResponse
import com.intellidream.daily.model.FeedbackKind
import com.intellidream.daily.model.FeedbackModule
import com.intellidream.daily.model.FeedbackSubmissionDraft
import com.intellidream.daily.network.FeedbackRepository
import com.intellidream.daily.presentation.BiometricAuthHelper
import kotlinx.coroutines.launch
import java.util.UUID
import kotlin.math.max
import kotlin.math.min

@Composable
fun FeedbackQuickCaptureSheet(
    initialModule: FeedbackModule = FeedbackModule.DASHBOARD,
    isAuthenticated: Boolean = true,
    suggestedSnapshotBytes: ByteArray? = null,
    onDismiss: () -> Unit
) {
    val context = LocalContext.current
    val scope = rememberCoroutineScope()
    val repo = remember { FeedbackRepository.shared.also { it.initializeIfNeeded(context) } }
    val voice = remember { FeedbackVoiceController(context) }

    DisposableEffect(Unit) {
        onDispose { voice.release() }
    }

    var kind by remember { mutableStateOf(FeedbackKind.BUG) }
    var module by remember { mutableStateOf(initialModule) }
    var title by remember { mutableStateOf("") }
    var bodyText by remember { mutableStateOf("") }
    var attachOriginalAudio by remember { mutableStateOf(false) }
    var usedVoiceStt by remember { mutableStateOf(false) }

    val attachments = remember { mutableStateListOf<FeedbackAttachmentDraft>() }
    var suggestedSnapshot by remember { mutableStateOf(suggestedSnapshotBytes) }
    var redactingTarget by remember { mutableStateOf<FeedbackAttachmentDraft?>(null) }

    var isAnonymous by remember { mutableStateOf(false) }
    var includeBasicContext by remember { mutableStateOf(true) }
    var includeDiagnostics by remember { mutableStateOf(false) }
    var allowAiTriage by remember { mutableStateOf(true) }
    var allowPublicPromotion by remember { mutableStateOf(false) }
    var showDiagnosticsPreview by remember { mutableStateOf(false) }

    var isSubmitting by remember { mutableStateOf(false) }
    var errorMessage by remember { mutableStateOf<String?>(null) }
    var ingestResult by remember { mutableStateOf<FeedbackIngestResponse?>(null) }

    val appVersion = remember {
        runCatching {
            val pi = context.packageManager.getPackageInfo(context.packageName, 0)
            "${pi.versionName ?: "1.0"} (${pi.longVersionCode})"
        }.getOrDefault("1.0")
    }
    val osVersion = remember { "Android ${Build.VERSION.RELEASE} (API ${Build.VERSION.SDK_INT})" }
    val deviceClass = remember(LocalConfiguration.current.screenWidthDp) {
        if (context.resources.configuration.screenWidthDp >= 600) "foldable_tablet" else "phone"
    }

    fun addImageBytes(raw: ByteArray, attKind: String) {
        if (attachments.count { it.kind != "audio" } >= 3) return
        errorMessage = null
        val processed = FeedbackMediaHelper.compressImage(raw)
        if (processed == null) {
            errorMessage = "Image could not be compressed under 512 KB."
            return
        }
        attachments.add(
            FeedbackAttachmentDraft(
                id = UUID.randomUUID().toString(),
                kind = attKind,
                bytes = processed.imageBytes,
                thumbnailBytes = processed.thumbnailBytes,
                mimeType = processed.mimeType,
                width = processed.width,
                height = processed.height,
                isRedacted = false
            )
        )
    }

    val audioPermissionLauncher = rememberLauncherForActivityResult(
        ActivityResultContracts.RequestPermission()
    ) { granted ->
        if (granted) {
            usedVoiceStt = true
            voice.startOrStop(scope, bodyText, attachOriginalAudio) { updated ->
                bodyText = updated
            }
        } else {
            errorMessage = "Microphone permission is required for voice feedback."
        }
    }

    val photoPickerLauncher = rememberLauncherForActivityResult(
        ActivityResultContracts.PickVisualMedia()
    ) { uri ->
        if (uri != null) {
            runCatching {
                context.contentResolver.openInputStream(uri)?.use { it.readBytes() }
            }.getOrNull()?.let { bytes ->
                addImageBytes(bytes, "image")
            }
        }
    }

    Dialog(
        onDismissRequest = onDismiss,
        properties = DialogProperties(usePlatformDefaultWidth = false)
    ) {
        Box(
            modifier = Modifier
                .fillMaxSize()
                .background(
                    Brush.verticalGradient(
                        listOf(ThemeColors.bgStop0, ThemeColors.bgStop1, ThemeColors.bgStop2)
                    )
                )
                .statusBarsPadding()
                .navigationBarsPadding()
        ) {
            val res = ingestResult
            if (res != null) {
                Column(
                    modifier = Modifier
                        .fillMaxSize()
                        .padding(28.dp),
                    verticalArrangement = Arrangement.Center,
                    horizontalAlignment = Alignment.CenterHorizontally
                ) {
                    Icon(
                        imageVector = Icons.Rounded.CheckCircle,
                        contentDescription = null,
                        tint = ThemeColors.success,
                        modifier = Modifier.size(56.dp)
                    )
                    Spacer(Modifier.height(14.dp))
                    Text("Feedback Sent", color = Color.White, fontSize = 21.sp, fontWeight = FontWeight.Bold)
                    Spacer(Modifier.height(6.dp))
                    Text(res.title, color = ThemeColors.accentCyan, fontSize = 14.sp, fontWeight = FontWeight.SemiBold)
                    res.aiSummary?.takeIf { it.isNotBlank() }?.let { summary ->
                        Spacer(Modifier.height(8.dp))
                        Text(summary, color = ThemeColors.textSecondary, fontSize = 13.sp)
                    }
                    Spacer(Modifier.height(20.dp))
                    Button(
                        onClick = onDismiss,
                        colors = ButtonDefaults.buttonColors(containerColor = ThemeColors.accentBlue)
                    ) {
                        Text("Done", color = Color.White, fontWeight = FontWeight.Bold)
                    }
                }
            } else {
                Column(modifier = Modifier.fillMaxSize()) {
                    // Header
                    Row(
                        modifier = Modifier
                            .fillMaxWidth()
                            .padding(horizontal = 16.dp, vertical = 12.dp),
                        horizontalArrangement = Arrangement.SpaceBetween,
                        verticalAlignment = Alignment.CenterVertically
                    ) {
                        TextButton(onClick = onDismiss) {
                            Text("Cancel", color = ThemeColors.textSecondary)
                        }
                        Text("Feedback Hub", color = Color.White, fontSize = 17.sp, fontWeight = FontWeight.Bold)
                        Button(
                            enabled = !isSubmitting && isAuthenticated && bodyText.trim().isNotEmpty(),
                            onClick = {
                                if (voice.isRecording) voice.stop()
                                isSubmitting = true
                                errorMessage = null
                                val finalAttachments = attachments.toMutableList()
                                val audioBytes = voice.recordedAudioBytes
                                val hasAudio = audioBytes != null
                                if (audioBytes != null) {
                                    finalAttachments.add(
                                        FeedbackAttachmentDraft(
                                            id = UUID.randomUUID().toString(),
                                            kind = "audio",
                                            bytes = audioBytes,
                                            mimeType = "audio/mp4",
                                            durationSec = voice.recordedDurationSec ?: 1.0
                                        )
                                    )
                                }
                                val inputMethod = when {
                                    hasAudio -> "voice_hybrid"
                                    usedVoiceStt -> "voice_stt"
                                    else -> "text"
                                }
                                val draft = FeedbackSubmissionDraft(
                                    kind = kind,
                                    module = module,
                                    title = title,
                                    body = bodyText,
                                    inputMethod = inputMethod,
                                    isAnonymous = isAnonymous,
                                    allowFollowup = !isAnonymous,
                                    allowPublicPromotion = if (kind == FeedbackKind.IDEA) allowPublicPromotion else false,
                                    aiConsent = allowAiTriage,
                                    includeBasicContext = includeBasicContext,
                                    includeDiagnostics = includeDiagnostics,
                                    appVersion = appVersion,
                                    osVersion = osVersion,
                                    deviceClass = deviceClass,
                                    attachments = finalAttachments
                                )
                                scope.launch {
                                    try {
                                        ingestResult = repo.submitFeedback(draft)
                                    } catch (e: Exception) {
                                        errorMessage = e.message ?: "Failed to submit feedback."
                                    } finally {
                                        isSubmitting = false
                                    }
                                }
                            },
                            colors = ButtonDefaults.buttonColors(containerColor = ThemeColors.accentCyan)
                        ) {
                            if (isSubmitting) {
                                CircularProgressIndicator(modifier = Modifier.size(16.dp), strokeWidth = 2.dp, color = Color.Black)
                            } else {
                                Icon(Icons.Rounded.Send, contentDescription = null, tint = Color.Black, modifier = Modifier.size(16.dp))
                                Spacer(Modifier.width(4.dp))
                                Text("Send", color = Color.Black, fontWeight = FontWeight.Bold)
                            }
                        }
                    }

                    Column(
                        modifier = Modifier
                            .weight(1f)
                            .verticalScroll(rememberScrollState())
                            .padding(horizontal = 16.dp, vertical = 8.dp),
                        verticalArrangement = Arrangement.spacedBy(12.dp)
                    ) {
                        if (!isAuthenticated) {
                            GlassCard(modifier = Modifier.fillMaxWidth(), cornerRadius = 14.dp, padding = 12.dp) {
                                Text(
                                    "Sign in with your DayOne account to submit feedback (you can still choose Anonymous mode before sending).",
                                    color = ThemeColors.warning,
                                    fontSize = 12.sp
                                )
                            }
                        }

                        (errorMessage ?: voice.statusError)?.let { err ->
                            GlassCard(modifier = Modifier.fillMaxWidth(), cornerRadius = 12.dp, padding = 10.dp) {
                                Text(err, color = Color(0xFFFF6B6B), fontSize = 12.5.sp)
                            }
                        }

                        // Kind & Module
                        GlassCard(modifier = Modifier.fillMaxWidth(), cornerRadius = 16.dp, padding = 14.dp) {
                            Column(verticalArrangement = Arrangement.spacedBy(10.dp)) {
                                Text("Type & Area", color = ThemeColors.textSecondary, fontSize = 12.sp, fontWeight = FontWeight.SemiBold)
                                Row(
                                    modifier = Modifier.horizontalScroll(rememberScrollState()),
                                    horizontalArrangement = Arrangement.spacedBy(8.dp)
                                ) {
                                    FeedbackKind.entries.forEach { k ->
                                        val selected = kind == k
                                        Box(
                                            modifier = Modifier
                                                .clip(CircleShape)
                                                .background(if (selected) ThemeColors.accentCyan.copy(alpha = 0.25f) else Color.White.copy(alpha = 0.06f))
                                                .border(1.dp, if (selected) ThemeColors.accentCyan else Color.White.copy(alpha = 0.12f), CircleShape)
                                                .clickable { kind = k }
                                                .padding(horizontal = 12.dp, vertical = 7.dp)
                                        ) {
                                            Text(k.displayName, color = if (selected) Color.White else ThemeColors.textSecondary, fontSize = 12.sp, fontWeight = FontWeight.SemiBold)
                                        }
                                    }
                                }

                                Row(
                                    modifier = Modifier.horizontalScroll(rememberScrollState()),
                                    horizontalArrangement = Arrangement.spacedBy(6.dp)
                                ) {
                                    FeedbackModule.entries.forEach { m ->
                                        val selected = module == m
                                        Box(
                                            modifier = Modifier
                                                .clip(RoundedCornerShape(8.dp))
                                                .background(if (selected) ThemeColors.accentBlue.copy(alpha = 0.35f) else Color.White.copy(alpha = 0.05f))
                                                .clickable { module = m }
                                                .padding(horizontal = 10.dp, vertical = 5.dp)
                                        ) {
                                            Text(m.displayName, color = if (selected) Color.White else ThemeColors.textSecondary, fontSize = 11.5.sp)
                                        }
                                    }
                                }

                                OutlinedTextField(
                                    value = title,
                                    onValueChange = { title = it },
                                    placeholder = { Text("Optional short title", color = ThemeColors.textMuted) },
                                    singleLine = true,
                                    modifier = Modifier.fillMaxWidth(),
                                    colors = OutlinedTextFieldDefaults.colors(
                                        focusedTextColor = Color.White,
                                        unfocusedTextColor = Color.White,
                                        focusedBorderColor = ThemeColors.accentCyan,
                                        unfocusedBorderColor = Color.White.copy(alpha = 0.15f)
                                    )
                                )
                            }
                        }

                        // Text + Voice
                        GlassCard(modifier = Modifier.fillMaxWidth(), cornerRadius = 16.dp, padding = 14.dp) {
                            Column(verticalArrangement = Arrangement.spacedBy(10.dp)) {
                                Row(
                                    modifier = Modifier.fillMaxWidth(),
                                    horizontalArrangement = Arrangement.SpaceBetween,
                                    verticalAlignment = Alignment.CenterVertically
                                ) {
                                    Text("Details", color = Color.White, fontSize = 13.sp, fontWeight = FontWeight.SemiBold)
                                    Row(horizontalArrangement = Arrangement.spacedBy(6.dp), verticalAlignment = Alignment.CenterVertically) {
                                        AndroidSpeechLocale.entries.forEach { loc ->
                                            val sel = voice.speechLocale == loc
                                            Box(
                                                modifier = Modifier
                                                    .clip(RoundedCornerShape(8.dp))
                                                    .background(if (sel) ThemeColors.accentCyan.copy(alpha = 0.25f) else Color.White.copy(alpha = 0.06f))
                                                    .clickable(enabled = !voice.isRecording) { voice.speechLocale = loc }
                                                    .padding(horizontal = 8.dp, vertical = 5.dp)
                                            ) {
                                                Text(loc.label, color = Color.White, fontSize = 11.sp, fontWeight = FontWeight.Bold)
                                            }
                                        }

                                        Box(
                                            modifier = Modifier
                                                .clip(CircleShape)
                                                .background(if (voice.isRecording) Color.Red else ThemeColors.accentBlue)
                                                .clickable {
                                                    val granted = ContextCompat.checkSelfPermission(context, Manifest.permission.RECORD_AUDIO) == PackageManager.PERMISSION_GRANTED
                                                    if (granted) {
                                                        usedVoiceStt = true
                                                        voice.startOrStop(scope, bodyText, attachOriginalAudio) { updated ->
                                                            bodyText = updated
                                                        }
                                                    } else {
                                                        audioPermissionLauncher.launch(Manifest.permission.RECORD_AUDIO)
                                                    }
                                                }
                                                .padding(horizontal = 12.dp, vertical = 6.dp)
                                        ) {
                                            Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(4.dp)) {
                                                Icon(
                                                    if (voice.isRecording) Icons.Rounded.Stop else Icons.Rounded.Mic,
                                                    contentDescription = null,
                                                    tint = Color.White,
                                                    modifier = Modifier.size(15.dp)
                                                )
                                                Text(
                                                    if (voice.isRecording) "${voice.elapsedSeconds.toInt()}s" else "Speak",
                                                    color = Color.White,
                                                    fontSize = 12.sp,
                                                    fontWeight = FontWeight.SemiBold
                                                )
                                            }
                                        }
                                    }
                                }

                                OutlinedTextField(
                                    value = bodyText,
                                    onValueChange = { bodyText = it },
                                    placeholder = { Text("Describe the issue or tap Speak for on-device dictation...", color = ThemeColors.textMuted) },
                                    minLines = 4,
                                    maxLines = 7,
                                    modifier = Modifier.fillMaxWidth(),
                                    colors = OutlinedTextFieldDefaults.colors(
                                        focusedTextColor = Color.White,
                                        unfocusedTextColor = Color.White,
                                        focusedBorderColor = ThemeColors.accentCyan,
                                        unfocusedBorderColor = Color.White.copy(alpha = 0.15f)
                                    )
                                )

                                Row(
                                    modifier = Modifier.fillMaxWidth(),
                                    horizontalArrangement = Arrangement.SpaceBetween,
                                    verticalAlignment = Alignment.CenterVertically
                                ) {
                                    Text(
                                        "Attach original audio (<=60s · 30d TTL)",
                                        color = ThemeColors.textSecondary,
                                        fontSize = 11.5.sp,
                                        modifier = Modifier.weight(1f)
                                    )
                                    Switch(
                                        checked = attachOriginalAudio,
                                        enabled = !voice.isRecording,
                                        onCheckedChange = { attachOriginalAudio = it },
                                        colors = SwitchDefaults.colors(checkedTrackColor = ThemeColors.accentCyan)
                                    )
                                }

                                voice.recordedAudioBytes?.let { audioBytes ->
                                    Row(
                                        modifier = Modifier
                                            .fillMaxWidth()
                                            .clip(RoundedCornerShape(10.dp))
                                            .background(ThemeColors.accentCyan.copy(alpha = 0.12f))
                                            .padding(horizontal = 10.dp, vertical = 6.dp),
                                        verticalAlignment = Alignment.CenterVertically,
                                        horizontalArrangement = Arrangement.SpaceBetween
                                    ) {
                                        Row(
                                            verticalAlignment = Alignment.CenterVertically,
                                            modifier = Modifier.clickable { voice.togglePlayback() }
                                        ) {
                                            Icon(
                                                if (voice.isPlayingPreview) Icons.Rounded.Stop else Icons.Rounded.PlayArrow,
                                                contentDescription = null,
                                                tint = ThemeColors.accentCyan
                                            )
                                            Text(
                                                "Audio ${voice.recordedDurationSec?.toInt() ?: 0}s (${audioBytes.size / 1024} KB)",
                                                color = ThemeColors.accentCyan,
                                                fontSize = 12.sp,
                                                fontWeight = FontWeight.SemiBold
                                            )
                                        }
                                        IconButton(onClick = { voice.clearRecordedAudio() }, modifier = Modifier.size(24.dp)) {
                                            Icon(Icons.Rounded.Close, contentDescription = "Remove audio", tint = Color.Red)
                                        }
                                    }
                                }
                            }
                        }

                        // Screenshots + Opt-in RAM Snapshot Chip + Redaction
                        GlassCard(modifier = Modifier.fillMaxWidth(), cornerRadius = 16.dp, padding = 14.dp) {
                            Column(verticalArrangement = Arrangement.spacedBy(10.dp)) {
                                Row(
                                    modifier = Modifier.fillMaxWidth(),
                                    horizontalArrangement = Arrangement.SpaceBetween,
                                    verticalAlignment = Alignment.CenterVertically
                                ) {
                                    Text("Screenshots (${attachments.count { it.kind != "audio" }}/3)", color = Color.White, fontSize = 13.sp, fontWeight = FontWeight.SemiBold)
                                    Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                                        Box(
                                            modifier = Modifier
                                                .clip(RoundedCornerShape(8.dp))
                                                .background(Color.White.copy(alpha = 0.08f))
                                                .clickable(enabled = attachments.count { it.kind != "audio" } < 3) {
                                                    val act = BiometricAuthHelper.getActivity(context) ?: return@clickable
                                                    scope.launch {
                                                        val jpg = FeedbackMediaHelper.captureWindowJpeg(act)
                                                        if (jpg != null) {
                                                            addImageBytes(jpg, "screenshot")
                                                            suggestedSnapshot = null
                                                        }
                                                    }
                                                }
                                                .padding(horizontal = 10.dp, vertical = 6.dp)
                                        ) {
                                            Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(4.dp)) {
                                                Icon(Icons.Rounded.CameraAlt, contentDescription = null, tint = ThemeColors.accentCyan, modifier = Modifier.size(14.dp))
                                                Text("Snap", color = ThemeColors.accentCyan, fontSize = 12.sp, fontWeight = FontWeight.SemiBold)
                                            }
                                        }

                                        Box(
                                            modifier = Modifier
                                                .clip(RoundedCornerShape(8.dp))
                                                .background(Color.White.copy(alpha = 0.08f))
                                                .clickable(enabled = attachments.count { it.kind != "audio" } < 3) {
                                                    photoPickerLauncher.launch(PickVisualMediaRequest(ActivityResultContracts.PickVisualMedia.ImageOnly))
                                                }
                                                .padding(horizontal = 10.dp, vertical = 6.dp)
                                        ) {
                                            Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(4.dp)) {
                                                Icon(Icons.Rounded.PhotoLibrary, contentDescription = null, tint = ThemeColors.accentCyan, modifier = Modifier.size(14.dp))
                                                Text("Photos", color = ThemeColors.accentCyan, fontSize = 12.sp, fontWeight = FontWeight.SemiBold)
                                            }
                                        }
                                    }
                                }

                                val pendingSnap = suggestedSnapshot
                                if (pendingSnap != null && attachments.count { it.kind != "audio" } < 3) {
                                    Row(
                                        modifier = Modifier
                                            .fillMaxWidth()
                                            .clip(RoundedCornerShape(10.dp))
                                            .background(ThemeColors.accentCyan.copy(alpha = 0.12f))
                                            .border(1.dp, ThemeColors.accentCyan.copy(alpha = 0.35f), RoundedCornerShape(10.dp))
                                            .padding(horizontal = 10.dp, vertical = 8.dp),
                                        verticalAlignment = Alignment.CenterVertically,
                                        horizontalArrangement = Arrangement.SpaceBetween
                                    ) {
                                        Row(
                                            modifier = Modifier
                                                .weight(1f)
                                                .clickable {
                                                    addImageBytes(pendingSnap, "screenshot")
                                                    suggestedSnapshot = null
                                                },
                                            verticalAlignment = Alignment.CenterVertically,
                                            horizontalArrangement = Arrangement.spacedBy(6.dp)
                                        ) {
                                            Icon(Icons.Rounded.AutoAwesome, contentDescription = null, tint = ThemeColors.accentCyan, modifier = Modifier.size(16.dp))
                                            Text(
                                                "Attach screenshot of ${module.displayName}",
                                                color = ThemeColors.accentCyan,
                                                fontSize = 12.sp,
                                                fontWeight = FontWeight.SemiBold
                                            )
                                        }
                                        IconButton(onClick = { suggestedSnapshot = null }, modifier = Modifier.size(22.dp)) {
                                            Icon(Icons.Rounded.Close, contentDescription = "Discard", tint = ThemeColors.textMuted, modifier = Modifier.size(16.dp))
                                        }
                                    }
                                }

                                if (attachments.isNotEmpty()) {
                                    Row(
                                        modifier = Modifier.horizontalScroll(rememberScrollState()),
                                        horizontalArrangement = Arrangement.spacedBy(10.dp)
                                    ) {
                                        attachments.toList().forEach { att ->
                                            val bmp = remember(att.id, att.bytes.size, att.isRedacted) {
                                                val src = att.thumbnailBytes ?: att.bytes
                                                BitmapFactory.decodeByteArray(src, 0, src.size)?.asImageBitmap()
                                            }
                                            if (bmp != null) {
                                                Box(modifier = Modifier.width(108.dp)) {
                                                    Column(
                                                        modifier = Modifier.clickable { redactingTarget = att },
                                                        horizontalAlignment = Alignment.CenterHorizontally
                                                    ) {
                                                        Image(
                                                            bitmap = bmp,
                                                            contentDescription = null,
                                                            contentScale = ContentScale.Crop,
                                                            modifier = Modifier
                                                                .fillMaxWidth()
                                                                .height(74.dp)
                                                                .clip(RoundedCornerShape(8.dp))
                                                                .border(
                                                                    1.5.dp,
                                                                    if (att.isRedacted) ThemeColors.success else Color.White.copy(alpha = 0.2f),
                                                                    RoundedCornerShape(8.dp)
                                                                )
                                                        )
                                                        Text(
                                                            if (att.isRedacted) "Redacted · ${att.bytes.size / 1024} KB" else "Tap to Blur",
                                                            color = if (att.isRedacted) ThemeColors.success else ThemeColors.textMuted,
                                                            fontSize = 10.sp
                                                        )
                                                    }
                                                    Box(
                                                        modifier = Modifier
                                                            .align(Alignment.TopEnd)
                                                            .padding(2.dp)
                                                            .size(20.dp)
                                                            .clip(CircleShape)
                                                            .background(Color.Black.copy(alpha = 0.7f))
                                                            .clickable { attachments.remove(att) },
                                                        contentAlignment = Alignment.Center
                                                    ) {
                                                        Icon(Icons.Rounded.Close, contentDescription = "Remove", tint = Color.White, modifier = Modifier.size(13.dp))
                                                    }
                                                }
                                            }
                                        }
                                    }
                                }
                            }
                        }

                        // Privacy & Telemetry
                        GlassCard(modifier = Modifier.fillMaxWidth(), cornerRadius = 16.dp, padding = 14.dp) {
                            Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
                                Row(
                                    modifier = Modifier.fillMaxWidth(),
                                    horizontalArrangement = Arrangement.SpaceBetween,
                                    verticalAlignment = Alignment.CenterVertically
                                ) {
                                    Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                                        Icon(Icons.Rounded.PrivacyTip, contentDescription = null, tint = ThemeColors.accentCyan, modifier = Modifier.size(16.dp))
                                        Text("Privacy & Telemetry", color = ThemeColors.accentCyan, fontSize = 13.sp, fontWeight = FontWeight.SemiBold)
                                    }
                                    Text(
                                        "Preview JSON",
                                        color = ThemeColors.accentCyan,
                                        fontSize = 12.sp,
                                        fontWeight = FontWeight.SemiBold,
                                        modifier = Modifier.clickable { showDiagnosticsPreview = true }
                                    )
                                }

                                FeedbackToggleRow("Submit Anonymously (no user ID)", isAnonymous) { isAnonymous = it }
                                FeedbackToggleRow("App version & current module", includeBasicContext) { includeBasicContext = it }
                                FeedbackToggleRow("Sanitized error log (<=16 KB · no PII)", includeDiagnostics) { includeDiagnostics = it }
                                FeedbackToggleRow("AI categorization (no PII, no training)", allowAiTriage) { allowAiTriage = it }
                                if (kind == FeedbackKind.IDEA) {
                                    FeedbackToggleRow("Allow public Feature Board promotion", allowPublicPromotion) { allowPublicPromotion = it }
                                }
                            }
                        }

                        Text(
                            "GDPR Notice: Stored in EU (eu-west-1). Voice clips auto-delete after 30 days; resolved screenshots after 90 days. Identified submissions can be permanently deleted anytime in Settings -> Feedback Hub.",
                            color = ThemeColors.textMuted,
                            fontSize = 11.sp,
                            modifier = Modifier.padding(bottom = 16.dp)
                        )
                    }
                }
            }
        }
    }

    if (showDiagnosticsPreview) {
        val jsonText = remember(module, includeBasicContext, includeDiagnostics) {
            FeedbackDiagnosticsBuffer.shared.buildPrettyPreviewJson(
                module = module,
                appVersion = appVersion,
                osVersion = osVersion,
                deviceClass = deviceClass,
                includeBasicContext = includeBasicContext,
                includeLogs = includeDiagnostics
            )
        }
        AlertDialog(
            onDismissRequest = { showDiagnosticsPreview = false },
            title = { Text("Exact Telemetry Payload") },
            text = {
                Text(
                    jsonText,
                    fontFamily = FontFamily.Monospace,
                    fontSize = 11.sp,
                    modifier = Modifier.verticalScroll(rememberScrollState())
                )
            },
            confirmButton = {
                TextButton(onClick = { showDiagnosticsPreview = false }) { Text("Done") }
            }
        )
    }

    val targetRedaction = redactingTarget
    if (targetRedaction != null) {
        AndroidFeedbackRedactionDialog(
            attachment = targetRedaction,
            onDismiss = { redactingTarget = null },
            onApply = { redactedBytes ->
                val compressed = FeedbackMediaHelper.compressImage(redactedBytes)
                if (compressed != null) {
                    val idx = attachments.indexOfFirst { it.id == targetRedaction.id }
                    if (idx >= 0) {
                        attachments[idx] = targetRedaction.copy(
                            bytes = compressed.imageBytes,
                            thumbnailBytes = compressed.thumbnailBytes,
                            width = compressed.width,
                            height = compressed.height,
                            isRedacted = true
                        )
                    }
                }
                redactingTarget = null
            }
        )
    }
}

@Composable
private fun FeedbackToggleRow(label: String, checked: Boolean, onCheckedChange: (Boolean) -> Unit) {
    Row(
        modifier = Modifier.fillMaxWidth(),
        horizontalArrangement = Arrangement.SpaceBetween,
        verticalAlignment = Alignment.CenterVertically
    ) {
        Text(label, color = Color.White.copy(alpha = 0.92f), fontSize = 12.5.sp, modifier = Modifier.weight(1f))
        Switch(
            checked = checked,
            onCheckedChange = onCheckedChange,
            colors = SwitchDefaults.colors(checkedTrackColor = ThemeColors.accentCyan)
        )
    }
}

@Composable
private fun AndroidFeedbackRedactionDialog(
    attachment: FeedbackAttachmentDraft,
    onDismiss: () -> Unit,
    onApply: (ByteArray) -> Unit
) {
    val bmp = remember(attachment.id) {
        BitmapFactory.decodeByteArray(attachment.bytes, 0, attachment.bytes.size)?.asImageBitmap()
    }
    val rects = remember { mutableStateListOf<RectF>() }
    var dragStart by remember { mutableStateOf<Offset?>(null) }
    var dragEnd by remember { mutableStateOf<Offset?>(null) }
    val aspect = (attachment.width ?: 9).toFloat() / max(1, attachment.height ?: 16).toFloat()

    Dialog(onDismissRequest = onDismiss, properties = DialogProperties(usePlatformDefaultWidth = false)) {
        Column(
            modifier = Modifier
                .fillMaxSize()
                .background(ThemeColors.bgStop0)
                .statusBarsPadding()
                .navigationBarsPadding()
                .padding(16.dp),
            verticalArrangement = Arrangement.spacedBy(12.dp)
        ) {
            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.SpaceBetween,
                verticalAlignment = Alignment.CenterVertically
            ) {
                TextButton(onClick = onDismiss) { Text("Cancel", color = ThemeColors.textSecondary) }
                Text("Drag to Blur / Redact", color = Color.White, fontWeight = FontWeight.Bold)
                Row {
                    TextButton(enabled = rects.isNotEmpty(), onClick = { if (rects.isNotEmpty()) rects.removeAt(rects.lastIndex) }) {
                        Text("Undo")
                    }
                    TextButton(
                        enabled = rects.isNotEmpty(),
                        onClick = {
                            val out = FeedbackMediaHelper.applyRedactionRects(attachment.bytes, rects.toList()) ?: attachment.bytes
                            onApply(out)
                        }
                    ) {
                        Text("Apply", color = ThemeColors.accentCyan, fontWeight = FontWeight.Bold)
                    }
                }
            }

            if (bmp != null) {
                Box(
                    modifier = Modifier
                        .weight(1f)
                        .fillMaxWidth(),
                    contentAlignment = Alignment.Center
                ) {
                    Box(
                        modifier = Modifier
                            .fillMaxWidth()
                            .aspectRatio(aspect)
                            .pointerInput(Unit) {
                                detectDragGestures(
                                    onDragStart = { start ->
                                        dragStart = start
                                        dragEnd = start
                                    },
                                    onDrag = { change, _ ->
                                        dragEnd = change.position
                                    },
                                    onDragEnd = {
                                        val s = dragStart
                                        val e = dragEnd
                                        if (s != null && e != null && size.width > 0 && size.height > 0) {
                                            val left = (min(s.x, e.x) / size.width).coerceIn(0f, 1f)
                                            val top = (min(s.y, e.y) / size.height).coerceIn(0f, 1f)
                                            val right = (max(s.x, e.x) / size.width).coerceIn(0f, 1f)
                                            val bottom = (max(s.y, e.y) / size.height).coerceIn(0f, 1f)
                                            if (right - left > 0.01f && bottom - top > 0.01f) {
                                                rects.add(RectF(left, top, right, bottom))
                                            }
                                        }
                                        dragStart = null
                                        dragEnd = null
                                    }
                                )
                            }
                    ) {
                        Image(bitmap = bmp, contentDescription = null, modifier = Modifier.fillMaxSize(), contentScale = ContentScale.FillBounds)
                        Canvas(modifier = Modifier.fillMaxSize()) {
                            for (r in rects) {
                                drawRect(
                                    color = Color(0xEB121721),
                                    topLeft = Offset(r.left * size.width, r.top * size.height),
                                    size = Size((r.right - r.left) * size.width, (r.bottom - r.top) * size.height)
                                )
                            }
                            val s = dragStart
                            val e = dragEnd
                            if (s != null && e != null) {
                                drawRect(
                                    color = Color(0xB3121721),
                                    topLeft = Offset(min(s.x, e.x), min(s.y, e.y)),
                                    size = Size(kotlin.math.abs(e.x - s.x), kotlin.math.abs(e.y - s.y))
                                )
                            }
                        }
                    }
                }
            }
        }
    }
}
