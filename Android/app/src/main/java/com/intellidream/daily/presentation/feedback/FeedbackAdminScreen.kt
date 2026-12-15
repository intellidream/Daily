package com.intellidream.daily.presentation.feedback

import android.content.ClipData
import android.content.ClipboardManager
import android.content.Context
import android.content.Intent
import android.graphics.BitmapFactory
import android.media.MediaPlayer
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.statusBarsPadding
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.AutoAwesome
import androidx.compose.material.icons.rounded.ChevronLeft
import androidx.compose.material.icons.rounded.ContentCopy
import androidx.compose.material.icons.rounded.DeleteSweep
import androidx.compose.material.icons.rounded.PlayArrow
import androidx.compose.material.icons.rounded.Refresh
import androidx.compose.material.icons.rounded.Share
import androidx.compose.material.icons.rounded.Stop
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.HorizontalDivider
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
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateMapOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.platform.LocalConfiguration
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.window.Dialog
import androidx.compose.ui.window.DialogProperties
import com.intellidream.daily.designsystem.GlassCard
import com.intellidream.daily.designsystem.ThemeColors
import com.intellidream.daily.model.AdminFeedbackAttachment
import com.intellidream.daily.model.AdminFeedbackDetailItem
import com.intellidream.daily.model.AdminSignedMediaItem
import com.intellidream.daily.model.FeedbackKind
import com.intellidream.daily.model.FeedbackModule
import com.intellidream.daily.model.FeedbackSeverity
import com.intellidream.daily.model.FeedbackStatus
import com.intellidream.daily.model.ProposalStatus
import com.intellidream.daily.network.FeedbackRepository
import com.intellidream.daily.presentation.BiometricAuthHelper
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import kotlinx.serialization.json.Json
import kotlinx.serialization.json.JsonObject
import java.net.URL

private enum class AndroidAdminTab(val title: String) {
    INBOX("Inbox"),
    PROPOSALS("Proposals")
}

@Composable
fun FeedbackAdminScreen(
    onDismiss: () -> Unit
) {
    val context = LocalContext.current
    val scope = rememberCoroutineScope()
    val repo = remember { FeedbackRepository.shared.also { it.initializeIfNeeded(context) } }
    val isWide = LocalConfiguration.current.screenWidthDp >= 600

    val inbox by repo.adminInbox.collectAsState()
    val totalCount by repo.adminTotalCount.collectAsState()
    val newCount by repo.adminNewCount.collectAsState()
    val criticalCount by repo.adminCriticalCount.collectAsState()
    val isGeminiConfigured by repo.isGeminiConfigured.collectAsState()
    val isLoadingInbox by repo.isLoadingAdminInbox.collectAsState()
    val proposals by repo.proposals.collectAsState()
    val requireBiometrics by repo.requireAdminBiometrics.collectAsState()
    val digest by repo.adminDigest.collectAsState()
    val isGeneratingDigest by repo.isGeneratingDigest.collectAsState()

    var activeTab by remember { mutableStateOf(AndroidAdminTab.INBOX) }
    var filterStatus by remember { mutableStateOf("all") }
    var filterModule by remember { mutableStateOf("all") }
    var searchQuery by remember { mutableStateOf("") }
    var selectedId by remember { mutableStateOf<String?>(null) }
    var statusToast by remember { mutableStateOf<String?>(null) }
    var showDigestDialog by remember { mutableStateOf(false) }

    DisposableEffect(Unit) {
        onDispose { repo.lockAdmin() }
    }

    LaunchedEffect(Unit) {
        repo.fetchAdminInbox()
    }

    fun refreshInbox() {
        scope.launch {
            repo.fetchAdminInbox(status = filterStatus, module = filterModule, search = searchQuery)
        }
    }

    Dialog(onDismissRequest = onDismiss, properties = DialogProperties(usePlatformDefaultWidth = false)) {
        Box(
            modifier = Modifier
                .fillMaxSize()
                .background(Brush.verticalGradient(listOf(ThemeColors.bgStop0, ThemeColors.bgStop1, ThemeColors.bgStop2)))
                .statusBarsPadding()
                .navigationBarsPadding()
        ) {
            Column(modifier = Modifier.fillMaxSize()) {
                // Header Row 1: Done + Title + AI Digest Pill + Refresh
                Row(
                    modifier = Modifier
                        .fillMaxWidth()
                        .padding(horizontal = 14.dp, vertical = 10.dp),
                    horizontalArrangement = Arrangement.SpaceBetween,
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    TextButton(onClick = {
                        repo.lockAdmin()
                        onDismiss()
                    }) {
                        Text("Done", color = ThemeColors.accentCyan, fontWeight = FontWeight.Bold, maxLines = 1)
                    }
                    Text("Feedback Hub · Admin", color = Color.White, fontSize = 15.5.sp, fontWeight = FontWeight.Bold, maxLines = 1)
                    Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                        Box(
                            modifier = Modifier
                                .clip(CircleShape)
                                .background(ThemeColors.accentCyan.copy(alpha = 0.16f))
                                .border(1.dp, ThemeColors.accentCyan.copy(alpha = 0.35f), CircleShape)
                                .clickable {
                                    showDigestDialog = true
                                    scope.launch { repo.generateAIDigest() }
                                }
                                .padding(horizontal = 10.dp, vertical = 6.dp),
                            contentAlignment = Alignment.Center
                        ) {
                            Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(4.dp)) {
                                Icon(Icons.Rounded.AutoAwesome, contentDescription = null, tint = ThemeColors.accentCyan, modifier = Modifier.size(14.dp))
                                Text("AI Digest", color = ThemeColors.accentCyan, fontSize = 11.5.sp, fontWeight = FontWeight.SemiBold, maxLines = 1)
                            }
                        }
                        IconButton(onClick = { refreshInbox() }, modifier = Modifier.size(34.dp)) {
                            Icon(Icons.Rounded.Refresh, contentDescription = "Refresh", tint = ThemeColors.accentCyan)
                        }
                    }
                }

                // Header Row 2: KPI Badges + Engine Pill + Biometric Lock + Sweep
                Row(
                    modifier = Modifier
                        .fillMaxWidth()
                        .padding(horizontal = 16.dp, vertical = 4.dp),
                    horizontalArrangement = Arrangement.SpaceBetween,
                    verticalAlignment = Alignment.CenterVertically
                ) {
                    Row(horizontalArrangement = Arrangement.spacedBy(6.dp), verticalAlignment = Alignment.CenterVertically) {
                        AdminKpiBadge("$newCount New", ThemeColors.accentCyan)
                        AdminKpiBadge("$criticalCount Crit", Color(0xFFFF6B6B))
                        AdminKpiBadge("$totalCount Total", Color.White)
                        Text(
                            if (isGeminiConfigured) "Gemini" else "Det.",
                            color = if (isGeminiConfigured) ThemeColors.success else ThemeColors.warning,
                            fontSize = 10.sp,
                            fontWeight = FontWeight.Bold,
                            maxLines = 1
                        )
                    }
                    Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(4.dp)) {
                        IconButton(
                            onClick = {
                                scope.launch {
                                    runCatching { repo.sweepExpiredMedia() }.onSuccess {
                                        statusToast = "Swept ${it.purgedAttachments} expired attachment(s)."
                                    }.onFailure {
                                        statusToast = it.message
                                    }
                                }
                            },
                            modifier = Modifier.size(32.dp)
                        ) {
                            Icon(Icons.Rounded.DeleteSweep, contentDescription = "Sweep Media", tint = ThemeColors.textSecondary, modifier = Modifier.size(18.dp))
                        }
                        Text("Lock", color = ThemeColors.textSecondary, fontSize = 11.sp, maxLines = 1)
                        Switch(
                            checked = requireBiometrics,
                            onCheckedChange = { wantEnable ->
                                val act = BiometricAuthHelper.getActivity(context)
                                if (act != null && BiometricAuthHelper.isBiometricAvailable(act)) {
                                    BiometricAuthHelper.prompt(
                                        activity = act,
                                        title = "Feedback Admin Hub",
                                        subtitle = if (wantEnable) "Confirm to require biometrics" else "Confirm to disable biometric lock",
                                        onSuccess = { repo.setRequireBiometrics(wantEnable) },
                                        onError = {}
                                    )
                                } else {
                                    repo.setRequireBiometrics(wantEnable)
                                }
                            },
                            colors = SwitchDefaults.colors(checkedTrackColor = ThemeColors.accentCyan)
                        )
                    }
                }

                Row(
                    modifier = Modifier
                        .fillMaxWidth()
                        .padding(horizontal = 16.dp, vertical = 6.dp),
                    horizontalArrangement = Arrangement.spacedBy(8.dp)
                ) {
                    AndroidAdminTab.entries.forEach { tab ->
                        val sel = activeTab == tab
                        Box(
                            modifier = Modifier
                                .weight(1f)
                                .clip(RoundedCornerShape(10.dp))
                                .background(if (sel) ThemeColors.accentCyan.copy(alpha = 0.25f) else Color.White.copy(alpha = 0.06f))
                                .clickable {
                                    activeTab = tab
                                    if (tab == AndroidAdminTab.PROPOSALS) {
                                        scope.launch { repo.fetchProposals(forceRefresh = true) }
                                    }
                                }
                                .padding(vertical = 8.dp),
                            contentAlignment = Alignment.Center
                        ) {
                            Text(tab.title, color = if (sel) Color.White else ThemeColors.textSecondary, fontSize = 12.5.sp, fontWeight = FontWeight.SemiBold)
                        }
                    }
                }

                statusToast?.let { toast ->
                    Text(
                        toast,
                        color = ThemeColors.accentCyan,
                        fontSize = 12.sp,
                        modifier = Modifier.padding(horizontal = 16.dp, vertical = 4.dp)
                    )
                }

                if (activeTab == AndroidAdminTab.PROPOSALS) {
                    LazyColumn(
                        modifier = Modifier
                            .weight(1f)
                            .padding(horizontal = 16.dp),
                        verticalArrangement = Arrangement.spacedBy(10.dp)
                    ) {
                        items(proposals, key = { it.id }) { prop ->
                            var showStatusMenu by remember { mutableStateOf(false) }
                            GlassCard(modifier = Modifier.fillMaxWidth(), cornerRadius = 14.dp, padding = 14.dp) {
                                Column(verticalArrangement = Arrangement.spacedBy(6.dp)) {
                                    Row(
                                        modifier = Modifier.fillMaxWidth(),
                                        horizontalArrangement = Arrangement.SpaceBetween,
                                        verticalAlignment = Alignment.CenterVertically
                                    ) {
                                        Text("${prop.voteCount} votes · ${FeedbackModule.fromWire(prop.module).displayName}", color = ThemeColors.accentCyan, fontSize = 11.5.sp, fontWeight = FontWeight.Bold)
                                        Box {
                                            Text(
                                                ProposalStatus.fromWire(prop.status).displayName,
                                                color = Color.White,
                                                fontSize = 11.sp,
                                                fontWeight = FontWeight.SemiBold,
                                                modifier = Modifier
                                                    .clip(CircleShape)
                                                    .background(ThemeColors.accentBlue.copy(alpha = 0.35f))
                                                    .clickable { showStatusMenu = true }
                                                    .padding(horizontal = 10.dp, vertical = 4.dp)
                                            )
                                            DropdownMenu(expanded = showStatusMenu, onDismissRequest = { showStatusMenu = false }) {
                                                ProposalStatus.entries.forEach { st ->
                                                    DropdownMenuItem(
                                                        text = { Text(st.displayName) },
                                                        onClick = {
                                                            showStatusMenu = false
                                                            scope.launch { runCatching { repo.updateProposalStatus(prop.id, st) } }
                                                        }
                                                    )
                                                }
                                            }
                                        }
                                    }
                                    Text(prop.title, color = Color.White, fontSize = 14.sp, fontWeight = FontWeight.SemiBold)
                                    Text(prop.description, color = ThemeColors.textSecondary, fontSize = 12.sp)
                                }
                            }
                        }
                    }
                } else {
                    // Filters
                    Row(
                        modifier = Modifier
                            .fillMaxWidth()
                            .padding(horizontal = 16.dp, vertical = 4.dp)
                            .horizontalScroll(rememberScrollState()),
                        horizontalArrangement = Arrangement.spacedBy(6.dp)
                    ) {
                        listOf("all" to "All")
                            .plus(FeedbackStatus.entries.map { it.wireValue to it.displayName })
                            .forEach { (wire, label) ->
                                val sel = filterStatus == wire
                                Box(
                                    modifier = Modifier
                                        .clip(CircleShape)
                                        .background(if (sel) ThemeColors.accentCyan.copy(alpha = 0.25f) else Color.White.copy(alpha = 0.06f))
                                        .clickable {
                                            filterStatus = wire
                                            refreshInbox()
                                        }
                                        .padding(horizontal = 10.dp, vertical = 5.dp)
                                ) {
                                    Text(label, color = if (sel) Color.White else ThemeColors.textSecondary, fontSize = 11.sp, fontWeight = FontWeight.SemiBold)
                                }
                            }
                    }

                    if (isWide) {
                        Row(
                            modifier = Modifier
                                .weight(1f)
                                .fillMaxWidth()
                                .padding(horizontal = 16.dp, vertical = 8.dp),
                            horizontalArrangement = Arrangement.spacedBy(12.dp)
                        ) {
                            Box(modifier = Modifier.weight(0.42f).fillMaxHeight()) {
                                AdminInboxList(
                                    items = inbox,
                                    isLoading = isLoadingInbox,
                                    selectedId = selectedId,
                                    onSelect = { selectedId = it }
                                )
                            }
                            Box(modifier = Modifier.weight(0.58f).fillMaxHeight()) {
                                val sel = selectedId
                                if (sel != null) {
                                    AdminDetailInspector(
                                        feedbackId = sel,
                                        repo = repo,
                                        showBack = false,
                                        onBack = {},
                                        onChanged = {
                                            statusToast = "Updated."
                                            refreshInbox()
                                        },
                                        onDeleted = {
                                            selectedId = null
                                            statusToast = "Feedback deleted permanently."
                                            refreshInbox()
                                        }
                                    )
                                } else {
                                    Box(modifier = Modifier.fillMaxSize(), contentAlignment = Alignment.Center) {
                                        Text("Select a feedback item to inspect", color = ThemeColors.textMuted)
                                    }
                                }
                            }
                        }
                    } else {
                        Box(modifier = Modifier.weight(1f).fillMaxWidth().padding(horizontal = 16.dp, vertical = 6.dp)) {
                            val sel = selectedId
                            if (sel != null) {
                                AdminDetailInspector(
                                    feedbackId = sel,
                                    repo = repo,
                                    showBack = true,
                                    onBack = { selectedId = null },
                                    onChanged = {
                                        statusToast = "Updated."
                                        refreshInbox()
                                    },
                                    onDeleted = {
                                        selectedId = null
                                        statusToast = "Feedback deleted permanently."
                                        refreshInbox()
                                    }
                                )
                            } else {
                                AdminInboxList(
                                    items = inbox,
                                    isLoading = isLoadingInbox,
                                    selectedId = null,
                                    onSelect = { selectedId = it }
                                )
                            }
                        }
                    }
                }
            }
        }
    }

    if (showDigestDialog) {
        AlertDialog(
            onDismissRequest = { showDigestDialog = false },
            title = { Text("AI Digest & Theme Discovery") },
            text = {
                Column(
                    modifier = Modifier.verticalScroll(rememberScrollState()),
                    verticalArrangement = Arrangement.spacedBy(8.dp)
                ) {
                    if (!isGeminiConfigured) {
                        Text(
                            "Running deterministic clustering fallback (GEMINI_API_KEY pending in Supabase Secrets).",
                            color = ThemeColors.warning,
                            fontSize = 11.5.sp
                        )
                    }
                    if (isGeneratingDigest) {
                        CircularProgressIndicator()
                    } else if (digest != null) {
                        val d = digest!!
                        Text(d.executiveSummary, fontWeight = FontWeight.SemiBold, fontSize = 13.sp)
                        d.themes.forEach { t ->
                            Column(
                                modifier = Modifier
                                    .fillMaxWidth()
                                    .clip(RoundedCornerShape(8.dp))
                                    .background(Color.Black.copy(alpha = 0.08f))
                                    .padding(8.dp)
                            ) {
                                Text("${t.clusterTitle} (${t.count} · ${t.severity.uppercase()})", fontWeight = FontWeight.Bold, fontSize = 12.sp)
                                Text(t.recommendation, fontSize = 11.5.sp)
                            }
                        }
                    }
                }
            },
            confirmButton = {
                Row {
                    digest?.let { d ->
                        TextButton(onClick = {
                            val cm = context.getSystemService(Context.CLIPBOARD_SERVICE) as ClipboardManager
                            cm.setPrimaryClip(ClipData.newPlainText("Feedback Digest", d.markdownReport))
                            statusToast = "Markdown report copied."
                        }) {
                            Icon(Icons.Rounded.ContentCopy, contentDescription = null, modifier = Modifier.size(16.dp))
                            Spacer(Modifier.width(4.dp))
                            Text("Copy")
                        }
                        TextButton(onClick = {
                            val sendIntent = Intent(Intent.ACTION_SEND).apply {
                                type = "text/markdown"
                                putExtra(Intent.EXTRA_TEXT, d.markdownReport)
                            }
                            context.startActivity(Intent.createChooser(sendIntent, "Export Digest"))
                        }) {
                            Icon(Icons.Rounded.Share, contentDescription = null, modifier = Modifier.size(16.dp))
                            Spacer(Modifier.width(4.dp))
                            Text("Share")
                        }
                    }
                    TextButton(onClick = { showDigestDialog = false }) { Text("Close") }
                }
            }
        )
    }
}

@Composable
private fun AdminInboxList(
    items: List<com.intellidream.daily.model.AdminFeedbackSummary>,
    isLoading: Boolean,
    selectedId: String?,
    onSelect: (String) -> Unit
) {
    if (isLoading && items.isEmpty()) {
        Box(modifier = Modifier.fillMaxSize(), contentAlignment = Alignment.Center) {
            CircularProgressIndicator(color = ThemeColors.accentCyan)
        }
    } else if (items.isEmpty()) {
        Box(modifier = Modifier.fillMaxSize(), contentAlignment = Alignment.Center) {
            Text("No feedback matches current filters.", color = ThemeColors.textMuted)
        }
    } else {
        LazyColumn(verticalArrangement = Arrangement.spacedBy(8.dp)) {
            items(items, key = { it.id }) { item ->
                val isSelected = item.id == selectedId
                GlassCard(
                    modifier = Modifier
                        .fillMaxWidth()
                        .border(
                            width = if (isSelected) 1.5.dp else 0.dp,
                            color = if (isSelected) ThemeColors.accentCyan else Color.Transparent,
                            shape = RoundedCornerShape(14.dp)
                        )
                        .clickable { onSelect(item.id) },
                    cornerRadius = 14.dp,
                    padding = 12.dp
                ) {
                    Column(verticalArrangement = Arrangement.spacedBy(5.dp)) {
                        Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween) {
                            Text(
                                "${FeedbackKind.fromWire(item.kind).displayName.uppercase()} · ${FeedbackModule.fromWire(item.module).displayName}",
                                color = ThemeColors.accentCyan,
                                fontSize = 10.5.sp,
                                fontWeight = FontWeight.Bold
                            )
                            Text(
                                "${item.platform.uppercase()} · ${item.severity.uppercase()}",
                                color = if (item.severity == "critical") Color(0xFFFF6B6B) else ThemeColors.textMuted,
                                fontSize = 10.sp,
                                fontFamily = FontFamily.Monospace
                            )
                        }
                        Text(item.title.ifBlank { item.body }, color = Color.White, fontSize = 13.5.sp, fontWeight = FontWeight.SemiBold, maxLines = 1)
                        Text(item.aiSummary ?: item.body, color = ThemeColors.textSecondary, fontSize = 11.5.sp, maxLines = 2)
                        Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween) {
                            Text(FeedbackStatus.fromWire(item.status).displayName, color = ThemeColors.accentBlue, fontSize = 10.5.sp, fontWeight = FontWeight.Bold)
                            if ((item.attachmentCount ?: 0) > 0) {
                                Text("${item.attachmentCount} media", color = ThemeColors.textMuted, fontSize = 10.5.sp)
                            }
                        }
                    }
                }
            }
        }
    }
}

@Composable
private fun AdminDetailInspector(
    feedbackId: String,
    repo: FeedbackRepository,
    showBack: Boolean,
    onBack: () -> Unit,
    onChanged: () -> Unit,
    onDeleted: () -> Unit
) {
    val scope = rememberCoroutineScope()
    var detail by remember(feedbackId) { mutableStateOf<AdminFeedbackDetailItem?>(null) }
    var attachments by remember(feedbackId) { mutableStateOf<List<AdminFeedbackAttachment>>(emptyList()) }
    var signedMedia by remember(feedbackId) { mutableStateOf<List<AdminSignedMediaItem>>(emptyList()) }
    var isLoadingMedia by remember(feedbackId) { mutableStateOf(false) }
    val loadedBitmaps = remember(feedbackId) { mutableStateMapOf<String, ImageBitmap>() }

    var editStatus by remember(feedbackId) { mutableStateOf(FeedbackStatus.NEW) }
    var editSeverity by remember(feedbackId) { mutableStateOf(FeedbackSeverity.MEDIUM) }
    var editAdminNotes by remember(feedbackId) { mutableStateOf("") }
    var editPublicReply by remember(feedbackId) { mutableStateOf("") }
    var showPromoteDialog by remember { mutableStateOf(false) }

    var mediaPlayer by remember { mutableStateOf<MediaPlayer?>(null) }
    var playingId by remember { mutableStateOf<String?>(null) }

    DisposableEffect(feedbackId) {
        onDispose {
            runCatching { mediaPlayer?.stop() }
            runCatching { mediaPlayer?.release() }
        }
    }

    LaunchedEffect(feedbackId) {
        runCatching { repo.fetchAdminDetail(feedbackId) }.onSuccess { res ->
            detail = res.item
            attachments = res.attachments
            editStatus = FeedbackStatus.fromWire(res.item.status)
            editSeverity = FeedbackSeverity.fromWire(res.item.severity)
            editAdminNotes = res.item.adminNotes ?: ""
            editPublicReply = res.item.publicReply ?: ""
        }
    }

    val item = detail
    if (item == null) {
        Box(modifier = Modifier.fillMaxSize(), contentAlignment = Alignment.Center) {
            CircularProgressIndicator(color = ThemeColors.accentCyan)
        }
        return
    }

    Column(
        modifier = Modifier
            .fillMaxSize()
            .verticalScroll(rememberScrollState()),
        verticalArrangement = Arrangement.spacedBy(12.dp)
    ) {
        if (showBack) {
            Row(
                modifier = Modifier
                    .clickable { onBack() }
                    .padding(vertical = 4.dp),
                verticalAlignment = Alignment.CenterVertically
            ) {
                Icon(Icons.Rounded.ChevronLeft, contentDescription = "Back", tint = ThemeColors.accentCyan)
                Text("Back to Inbox", color = ThemeColors.accentCyan, fontWeight = FontWeight.SemiBold, fontSize = 13.sp)
            }
        }

        GlassCard(modifier = Modifier.fillMaxWidth(), cornerRadius = 14.dp, padding = 14.dp) {
            Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
                Text(
                    "${item.kind.uppercase()} · ${item.module} · ${item.platform} ${item.appVersion}",
                    color = ThemeColors.accentCyan,
                    fontSize = 11.sp,
                    fontFamily = FontFamily.Monospace
                )
                Text(item.title.ifBlank { "Feedback" }, color = Color.White, fontSize = 16.sp, fontWeight = FontWeight.Bold)
                Text(item.body, color = Color.White.copy(alpha = 0.92f), fontSize = 13.sp)
                item.aiSummary?.takeIf { it.isNotBlank() }?.let { summary ->
                    Text(
                        "AI: $summary",
                        color = ThemeColors.textSecondary,
                        fontSize = 12.sp,
                        modifier = Modifier
                            .fillMaxWidth()
                            .clip(RoundedCornerShape(8.dp))
                            .background(ThemeColors.accentCyan.copy(alpha = 0.1f))
                            .padding(8.dp)
                    )
                }
            }
        }

        if (attachments.isNotEmpty()) {
            GlassCard(modifier = Modifier.fillMaxWidth(), cornerRadius = 14.dp, padding = 14.dp) {
                Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
                    Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween, verticalAlignment = Alignment.CenterVertically) {
                        Text("Attachments (${attachments.size})", color = Color.White, fontSize = 13.sp, fontWeight = FontWeight.SemiBold)
                        if (signedMedia.isEmpty()) {
                            Text(
                                if (isLoadingMedia) "Loading..." else "Load Media (Lazy)",
                                color = ThemeColors.accentCyan,
                                fontSize = 12.sp,
                                fontWeight = FontWeight.Bold,
                                modifier = Modifier.clickable(enabled = !isLoadingMedia) {
                                    isLoadingMedia = true
                                    scope.launch {
                                        val loaded = runCatching { repo.fetchSignedMediaUrls(item.id) }.getOrDefault(emptyList())
                                        signedMedia = loaded
                                        withContext(Dispatchers.IO) {
                                            for (m in loaded) {
                                                if (m.kind != "audio" && !m.signedUrl.isNullOrBlank()) {
                                                    runCatching {
                                                        val bytes = URL(m.signedUrl).openStream().use { it.readBytes() }
                                                        BitmapFactory.decodeByteArray(bytes, 0, bytes.size)?.asImageBitmap()
                                                    }.getOrNull()?.let { bmp ->
                                                        loadedBitmaps[m.attachmentId] = bmp
                                                    }
                                                }
                                            }
                                        }
                                        isLoadingMedia = false
                                    }
                                }
                            )
                        }
                    }

                    signedMedia.forEach { m ->
                        if (m.kind == "audio") {
                            Row(
                                modifier = Modifier
                                    .clip(RoundedCornerShape(8.dp))
                                    .background(ThemeColors.accentCyan.copy(alpha = 0.14f))
                                    .clickable {
                                        if (playingId == m.attachmentId) {
                                            runCatching { mediaPlayer?.stop() }
                                            playingId = null
                                        } else if (!m.signedUrl.isNullOrBlank()) {
                                            runCatching { mediaPlayer?.release() }
                                            val mp = MediaPlayer().apply {
                                                setDataSource(m.signedUrl)
                                                setOnPreparedListener { start() }
                                                setOnCompletionListener { playingId = null }
                                                prepareAsync()
                                            }
                                            mediaPlayer = mp
                                            playingId = m.attachmentId
                                        }
                                    }
                                    .padding(horizontal = 10.dp, vertical = 6.dp),
                                verticalAlignment = Alignment.CenterVertically
                            ) {
                                Icon(if (playingId == m.attachmentId) Icons.Rounded.Stop else Icons.Rounded.PlayArrow, contentDescription = null, tint = ThemeColors.accentCyan)
                                Text("Audio (${m.durationSec?.toInt() ?: 0}s)", color = ThemeColors.accentCyan, fontSize = 12.sp, fontWeight = FontWeight.SemiBold)
                            }
                        } else {
                            val bmp = loadedBitmaps[m.attachmentId]
                            if (bmp != null) {
                                Image(
                                    bitmap = bmp,
                                    contentDescription = null,
                                    contentScale = ContentScale.Fit,
                                    modifier = Modifier.fillMaxWidth().height(220.dp).clip(RoundedCornerShape(8.dp))
                                )
                            }
                        }
                    }
                }
            }
        }

        item.diagnosticsJson?.let { diagObj ->
            val pretty = remember(diagObj) {
                Json { prettyPrint = true }.encodeToString(JsonObject.serializer(), diagObj)
            }
            GlassCard(modifier = Modifier.fillMaxWidth(), cornerRadius = 14.dp, padding = 12.dp) {
                Column(verticalArrangement = Arrangement.spacedBy(4.dp)) {
                    Text("Sanitized Diagnostics JSON", color = ThemeColors.textSecondary, fontSize = 11.5.sp, fontWeight = FontWeight.Bold)
                    Text(pretty, color = ThemeColors.accentCyan, fontSize = 10.5.sp, fontFamily = FontFamily.Monospace)
                }
            }
        }

        GlassCard(modifier = Modifier.fillMaxWidth(), cornerRadius = 14.dp, padding = 14.dp) {
            Column(verticalArrangement = Arrangement.spacedBy(10.dp)) {
                Text("Triage & Reply", color = Color.White, fontSize = 13.sp, fontWeight = FontWeight.SemiBold)
                Row(
                    modifier = Modifier.horizontalScroll(rememberScrollState()),
                    horizontalArrangement = Arrangement.spacedBy(6.dp)
                ) {
                    FeedbackStatus.entries.forEach { st ->
                        val sel = editStatus == st
                        Box(
                            modifier = Modifier
                                .clip(CircleShape)
                                .background(if (sel) ThemeColors.accentCyan.copy(alpha = 0.28f) else Color.White.copy(alpha = 0.06f))
                                .clickable { editStatus = st }
                                .padding(horizontal = 9.dp, vertical = 5.dp)
                        ) {
                            Text(st.displayName, color = Color.White, fontSize = 11.sp)
                        }
                    }
                }
                Row(horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                    FeedbackSeverity.entries.forEach { sev ->
                        val sel = editSeverity == sev
                        Box(
                            modifier = Modifier
                                .clip(CircleShape)
                                .background(if (sel) ThemeColors.accentBlue.copy(alpha = 0.35f) else Color.White.copy(alpha = 0.06f))
                                .clickable { editSeverity = sev }
                                .padding(horizontal = 9.dp, vertical = 5.dp)
                        ) {
                            Text(sev.displayName, color = Color.White, fontSize = 11.sp)
                        }
                    }
                }

                OutlinedTextField(
                    value = editAdminNotes,
                    onValueChange = { editAdminNotes = it },
                    label = { Text("Private Admin Notes") },
                    minLines = 2,
                    modifier = Modifier.fillMaxWidth(),
                    colors = OutlinedTextFieldDefaults.colors(focusedTextColor = Color.White, unfocusedTextColor = Color.White)
                )

                OutlinedTextField(
                    value = editPublicReply,
                    onValueChange = { editPublicReply = it },
                    enabled = !item.isAnonymous,
                    label = { Text(if (item.isAnonymous) "Anonymous (no replies)" else "Public Reply") },
                    minLines = 2,
                    modifier = Modifier.fillMaxWidth(),
                    colors = OutlinedTextFieldDefaults.colors(focusedTextColor = Color.White, unfocusedTextColor = Color.White)
                )

                Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    Button(
                        onClick = {
                            scope.launch {
                                runCatching {
                                    repo.updateFeedback(
                                        feedbackId = item.id,
                                        status = editStatus,
                                        severity = editSeverity,
                                        adminNotes = editAdminNotes,
                                        publicReply = if (item.isAnonymous) null else editPublicReply
                                    )
                                }.onSuccess {
                                    detail = it
                                    onChanged()
                                }
                            }
                        },
                        colors = ButtonDefaults.buttonColors(containerColor = ThemeColors.accentCyan),
                        modifier = Modifier.weight(1f)
                    ) {
                        Text("Save Triage", color = Color.Black, fontWeight = FontWeight.Bold, maxLines = 1)
                    }

                    Button(
                        onClick = { showPromoteDialog = true },
                        colors = ButtonDefaults.buttonColors(containerColor = ThemeColors.accentBlue),
                        modifier = Modifier.weight(1f)
                    ) {
                        Text("Promote", color = Color.White, fontWeight = FontWeight.SemiBold, maxLines = 1)
                    }

                    TextButton(onClick = {
                        scope.launch {
                            runCatching { repo.deleteMyFeedback(item.id) }.onSuccess { onDeleted() }
                        }
                    }) {
                        Text("Delete", color = Color(0xFFFF6B6B), fontWeight = FontWeight.SemiBold, maxLines = 1)
                    }
                }
            }
        }
    }

    if (showPromoteDialog) {
        var propTitle by remember { mutableStateOf(item.title.ifBlank { "Community Idea" }) }
        var propDesc by remember { mutableStateOf(item.aiSummary ?: item.body) }
        AlertDialog(
            onDismissRequest = { showPromoteDialog = false },
            title = { Text("Promote to Feature Board") },
            text = {
                Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
                    if (!item.allowPublicPromotion) {
                        Text("User did not opt in to public promotion. Ensure text is PII-free.", color = ThemeColors.warning, fontSize = 11.5.sp)
                    }
                    OutlinedTextField(value = propTitle, onValueChange = { propTitle = it }, label = { Text("Title") })
                    OutlinedTextField(value = propDesc, onValueChange = { propDesc = it }, label = { Text("Description") }, minLines = 3)
                }
            },
            confirmButton = {
                TextButton(onClick = {
                    scope.launch {
                        runCatching {
                            repo.promoteToProposal(
                                feedbackId = item.id,
                                title = propTitle,
                                description = propDesc,
                                module = FeedbackModule.fromWire(item.module),
                                status = ProposalStatus.PLANNED,
                                forceCleanManual = !item.allowPublicPromotion
                            )
                        }.onSuccess {
                            showPromoteDialog = false
                            onChanged()
                        }
                    }
                }) { Text("Publish") }
            },
            dismissButton = {
                TextButton(onClick = { showPromoteDialog = false }) { Text("Cancel") }
            }
        )
    }
}

@Composable
private fun AdminKpiBadge(text: String, color: Color) {
    Box(
        modifier = Modifier
            .clip(RoundedCornerShape(6.dp))
            .background(color.copy(alpha = 0.14f))
            .border(1.dp, color.copy(alpha = 0.32f), RoundedCornerShape(6.dp))
            .padding(horizontal = 7.dp, vertical = 3.dp)
    ) {
        Text(
            text = text,
            color = color,
            fontSize = 10.5.sp,
            fontWeight = FontWeight.Bold,
            fontFamily = FontFamily.Monospace,
            maxLines = 1
        )
    }
}
