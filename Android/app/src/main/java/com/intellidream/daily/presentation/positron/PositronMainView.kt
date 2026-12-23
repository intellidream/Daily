package com.intellidream.daily.presentation.positron

import android.Manifest
import android.content.pm.PackageManager
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.animation.animateColorAsState
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.imePadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.rounded.ArrowBack
import androidx.compose.material.icons.automirrored.rounded.Send
import androidx.compose.material.icons.rounded.Add
import androidx.compose.material.icons.rounded.Check
import androidx.compose.material.icons.rounded.Close
import androidx.compose.material.icons.rounded.Code
import androidx.compose.material.icons.rounded.Laptop
import androidx.compose.material.icons.rounded.Mic
import androidx.compose.material.icons.rounded.Refresh
import androidx.compose.material.icons.rounded.Settings
import androidx.compose.material.icons.rounded.Stop
import androidx.compose.material.icons.rounded.Terminal
import androidx.compose.material.icons.rounded.Visibility
import androidx.compose.material.icons.rounded.VisibilityOff
import androidx.compose.material.icons.rounded.WarningAmber
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.LinearProgressIndicator
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.OutlinedTextFieldDefaults
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalConfiguration
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.core.content.ContextCompat
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import com.intellidream.daily.database.PositronRepository
import com.intellidream.daily.designsystem.GlassCard
import com.intellidream.daily.designsystem.LcarsFontFamily
import com.intellidream.daily.designsystem.LcarsSegmentedRule
import com.intellidream.daily.designsystem.LcarsSoundEngine
import com.intellidream.daily.designsystem.LocalDailySkin
import com.intellidream.daily.designsystem.LocalLcarsPalette
import com.intellidream.daily.designsystem.ThemeColors
import com.intellidream.daily.model.AppSettings
import com.intellidream.daily.model.PositronExecutionMode
import com.intellidream.daily.model.PositronMission
import com.intellidream.daily.model.PositronMissionStatus
import com.intellidream.daily.presentation.feedback.AndroidSpeechLocale
import com.intellidream.daily.presentation.feedback.FeedbackVoiceController
import kotlinx.coroutines.launch

private val PositronAccent = Color(0xFF818CF8)
private val PositronGreen = Color(0xFF34D399)
private val PositronAmber = Color(0xFFFBBF24)
private val PositronRed = Color(0xFFF87171)

private val DefaultModels = listOf(
    "gemini-3-pro",
    "gemini-2.5-pro",
    "gemini-2.5-flash",
    "claude-sonnet-4.5",
    "gpt-5-codex"
)

@Composable
fun PositronMainView(
    repository: PositronRepository,
    settings: AppSettings,
    onNavigateBack: () -> Unit,
    modifier: Modifier = Modifier
) {
    val context = LocalContext.current
    val scope = rememberCoroutineScope()
    val isWide = LocalConfiguration.current.screenWidthDp >= 700

    val nodes by repository.nodes.collectAsStateWithLifecycle()
    val missions by repository.missions.collectAsStateWithLifecycle()
    val projects by repository.projects.collectAsStateWithLifecycle()
    val providers by repository.providers.collectAsStateWithLifecycle()
    val quotas by repository.quotas.collectAsStateWithLifecycle()
    val selectedNodeKey by repository.selectedNodeKey.collectAsStateWithLifecycle()
    val selectedProjectSlug by repository.selectedProjectSlug.collectAsStateWithLifecycle()
    val selectedMissionId by repository.selectedMissionId.collectAsStateWithLifecycle()
    val selectedModel by repository.selectedModel.collectAsStateWithLifecycle()
    val selectedProvider by repository.selectedProvider.collectAsStateWithLifecycle()
    val selectedMode by repository.selectedMode.collectAsStateWithLifecycle()
    val useWorktree by repository.useWorktree.collectAsStateWithLifecycle()
    val isRefreshing by repository.isRefreshing.collectAsStateWithLifecycle()
    val isDispatching by repository.isDispatching.collectAsStateWithLifecycle()
    val lanConnected by repository.lanConnected.collectAsStateWithLifecycle()
    val liveLines by repository.liveStreamLines.collectAsStateWithLifecycle()
    val activeDiff by repository.activeDiff.collectAsStateWithLifecycle()
    val lastError by repository.lastError.collectAsStateWithLifecycle()
    val lastNotice by repository.lastNotice.collectAsStateWithLifecycle()

    var promptText by remember { mutableStateOf("") }
    var showPairingDialog by remember { mutableStateOf(false) }
    var showProjectDialog by remember { mutableStateOf(false) }
    var showNodeMenu by remember { mutableStateOf(false) }
    var showProjectMenu by remember { mutableStateOf(false) }
    var showProviderMenu by remember { mutableStateOf(false) }
    var showModelMenu by remember { mutableStateOf(false) }
    var showModeMenu by remember { mutableStateOf(false) }
    var isVeilPeeking by remember { mutableStateOf(false) }
    var isFollowUpMode by remember { mutableStateOf(false) }
    val isVeiled = settings.isLoreenVeilActiveForNotes && !isVeilPeeking
    val providersList = listOf("auto", "antigravity", "ollama", "claude", "codex", "copilot")
    val availableModels = remember(selectedProvider, settings.positronDefaultModel) {
        repository.modelsForProvider(selectedProvider)
    }

    // Custom RO/EN on-device microphone reusing FeedbackVoiceController (0 bytes audio by default)
    val voiceController = remember(context) { FeedbackVoiceController(context) }
    DisposableEffect(voiceController) {
        onDispose {
            voiceController.release()
            repository.closeStream()
        }
    }

    val micPermissionLauncher = rememberLauncherForActivityResult(
        contract = ActivityResultContracts.RequestPermission()
    ) { granted ->
        if (granted) {
            voiceController.startOrStop(
                scope = scope,
                currentText = promptText,
                attachOriginalAudio = false,
                onTextChanged = { promptText = it }
            )
        }
    }

    val toggleVoiceDictation: () -> Unit = {
        val granted = ContextCompat.checkSelfPermission(context, Manifest.permission.RECORD_AUDIO) ==
            PackageManager.PERMISSION_GRANTED
        if (granted) {
            voiceController.startOrStop(
                scope = scope,
                currentText = promptText,
                attachOriginalAudio = false,
                onTextChanged = { promptText = it }
            )
        } else {
            micPermissionLauncher.launch(Manifest.permission.RECORD_AUDIO)
        }
    }

    LaunchedEffect(Unit) {
        repository.refresh(force = false)
        repository.consumeStagedDraft()?.let { promptText = it }
        if (repository.consumeAutoDictate()) {
            toggleVoiceDictation()
        }
    }

    val activeMission = remember(missions, selectedMissionId) {
        missions.firstOrNull { it.id == selectedMissionId } ?: missions.firstOrNull()
    }
    val pendingApprovalMission = remember(missions) {
        missions.firstOrNull { it.isWaitingApproval }
    }
    val activeNode = remember(nodes, selectedNodeKey) {
        nodes.firstOrNull { it.deviceKey == selectedNodeKey } ?: nodes.firstOrNull { it.isOnline } ?: nodes.firstOrNull()
    }

    val dispatchNow: () -> Unit = {
        val text = promptText.trim()
        if (text.isNotEmpty() && !isDispatching) {
            if (voiceController.isRecording) voiceController.stop()
            scope.launch {
                val ok = if (isFollowUpMode && lanConnected && activeMission != null) {
                    repository.sendFollowUp(activeMission.id, text)
                } else {
                    repository.dispatchMission(text)
                }
                if (ok) promptText = ""
            }
        }
    }

    val isLcarsPos = LocalDailySkin.current.isLcars
    val lpPos = LocalLcarsPalette.current

    Column(
        modifier = modifier
            .fillMaxSize()
            .then(if (isLcarsPos) Modifier.background(Color.Black) else Modifier)
            .imePadding()
            .padding(horizontal = 16.dp, vertical = 8.dp),
        verticalArrangement = Arrangement.spacedBy(10.dp)
    ) {
        // Header bar
        Row(
            modifier = Modifier.fillMaxWidth(),
            verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.SpaceBetween
        ) {
            Row(verticalAlignment = Alignment.CenterVertically) {
                if (isLcarsPos) {
                    val backShape = remember {
                        RoundedCornerShape(topStart = 15.dp, bottomStart = 15.dp, topEnd = 3.dp, bottomEnd = 3.dp)
                    }
                    Row(
                        modifier = Modifier
                            .height(30.dp)
                            .clip(backShape)
                            .background(lpPos.primary)
                            .clickable {
                                LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.BACK)
                                onNavigateBack()
                            }
                            .padding(horizontal = 10.dp),
                        verticalAlignment = Alignment.CenterVertically,
                        horizontalArrangement = Arrangement.spacedBy(3.dp)
                    ) {
                        Icon(
                            imageVector = Icons.AutoMirrored.Rounded.ArrowBack,
                            contentDescription = "Back",
                            tint = lpPos.textOnPill,
                            modifier = Modifier.size(15.dp)
                        )
                        Text(
                            text = "BACK",
                            color = lpPos.textOnPill,
                            fontFamily = LcarsFontFamily,
                            fontSize = 11.sp,
                            fontWeight = FontWeight.Bold
                        )
                    }
                } else {
                    IconButton(onClick = onNavigateBack, modifier = Modifier.size(36.dp)) {
                        Icon(
                            imageVector = Icons.AutoMirrored.Rounded.ArrowBack,
                            contentDescription = "Back",
                            tint = Color.White
                        )
                    }
                }
                Spacer(Modifier.width(8.dp))
                Icon(
                    imageVector = Icons.Rounded.Terminal,
                    contentDescription = null,
                    tint = if (isLcarsPos) lpPos.primary else PositronAccent,
                    modifier = Modifier.size(20.dp)
                )
                Spacer(Modifier.width(8.dp))
                Column {
                    Text(
                        text = if (isLcarsPos) "POSITRON STUDIO" else "Positron Studio",
                        fontFamily = if (isLcarsPos) LcarsFontFamily else null,
                        color = if (isLcarsPos) lpPos.primary else Color.White,
                        fontSize = 18.sp,
                        fontWeight = FontWeight.Bold
                    )
                    Text(
                        text = when {
                            lanConnected -> if (isLcarsPos) "LAN FAST LANE · 0 EGRESS" else "LAN Fast Lane · 0 Egress"
                            activeNode?.isOnline == true -> if (isLcarsPos) "${activeNode.displayName.uppercase()} · ORBIT CLOUD" else "${activeNode.displayName} · Orbit Cloud"
                            else -> if (isLcarsPos) "OFFLINE CACHE" else "Offline Cache"
                        },
                        fontFamily = if (isLcarsPos) LcarsFontFamily else null,
                        color = if (isLcarsPos) lpPos.textMuted else (if (lanConnected || activeNode?.isOnline == true) PositronGreen else ThemeColors.textSecondary),
                        fontSize = 11.sp
                    )
                }
            }
            Row(verticalAlignment = Alignment.CenterVertically) {
                if (settings.isLoreenVeilActiveForNotes) {
                    IconButton(
                        onClick = { isVeilPeeking = !isVeilPeeking },
                        modifier = Modifier.size(36.dp)
                    ) {
                        Icon(
                            imageVector = if (isVeilPeeking) Icons.Rounded.Visibility else Icons.Rounded.VisibilityOff,
                            contentDescription = "Peek Loreen Veil",
                            tint = if (isVeilPeeking) PositronAccent else PositronAmber
                        )
                    }
                }
                IconButton(
                    onClick = { scope.launch { repository.refreshQuotas(force = true) } },
                    enabled = !isRefreshing,
                    modifier = Modifier.size(36.dp)
                ) {
                    if (isRefreshing) {
                        CircularProgressIndicator(
                            modifier = Modifier.size(16.dp),
                            strokeWidth = 2.dp,
                            color = PositronAccent
                        )
                    } else {
                        Icon(
                            imageVector = Icons.Rounded.Refresh,
                            contentDescription = "Refresh",
                            tint = Color.White
                        )
                    }
                }
                IconButton(
                    onClick = { showProjectDialog = true },
                    modifier = Modifier.size(36.dp)
                ) {
                    Icon(
                        imageVector = Icons.Rounded.Add,
                        contentDescription = "Projects",
                        tint = Color.White
                    )
                }
                IconButton(
                    onClick = { showPairingDialog = true },
                    modifier = Modifier.size(36.dp)
                ) {
                    Icon(
                        imageVector = Icons.Rounded.Settings,
                        contentDescription = "Pair Daemon",
                        tint = Color.White
                    )
                }
            }
        }

        if (isLcarsPos) {
            LcarsSegmentedRule(
                palette = lpPos,
                height = 14.dp,
                label = "ENGINEERING // POSITRON",
                rightEndCap = true,
                modifier = Modifier.fillMaxWidth()
            )
        }

        // Status / Error toast banner
        val bannerText = lastError ?: lastNotice ?: voiceController.statusError
        if (!bannerText.isNullOrBlank()) {
            val isErr = lastError != null || voiceController.statusError != null
            Row(
                modifier = Modifier
                    .fillMaxWidth()
                    .clip(RoundedCornerShape(12.dp))
                    .background((if (isErr) PositronRed else PositronGreen).copy(alpha = 0.16f))
                    .border(1.dp, (if (isErr) PositronRed else PositronGreen).copy(alpha = 0.4f), RoundedCornerShape(12.dp))
                    .clickable { repository.clearBanner() }
                    .padding(horizontal = 12.dp, vertical = 8.dp),
                horizontalArrangement = Arrangement.SpaceBetween,
                verticalAlignment = Alignment.CenterVertically
            ) {
                Text(
                    text = bannerText,
                    color = if (isErr) PositronRed else PositronGreen,
                    fontSize = 12.sp,
                    maxLines = 2,
                    overflow = TextOverflow.Ellipsis,
                    modifier = Modifier.weight(1f)
                )
                Icon(
                    imageVector = Icons.Rounded.Close,
                    contentDescription = "Dismiss",
                    tint = Color.White.copy(alpha = 0.7f),
                    modifier = Modifier.size(16.dp)
                )
            }
        }

        // Pending Approval Hero Banner
        pendingApprovalMission?.let { m ->
            ApprovalCard(
                mission = m,
                onApprove = { scope.launch { repository.approveOrDeny(m, approved = true) } },
                onAllowSession = { scope.launch { repository.approveOrDeny(m, approved = true, decisionOverride = "allow_session") } },
                onDeny = { scope.launch { repository.approveOrDeny(m, approved = false) } }
            )
        }

        // Node / Project / Quota Strip
        Row(
            modifier = Modifier
                .fillMaxWidth()
                .horizontalScroll(rememberScrollState()),
            horizontalArrangement = Arrangement.spacedBy(8.dp),
            verticalAlignment = Alignment.CenterVertically
        ) {
            Box {
                SelectorPill(
                    icon = Icons.Rounded.Laptop,
                    label = activeNode?.displayName ?: "No Node",
                    dotColor = if (lanConnected || activeNode?.isOnline == true) PositronGreen else Color.Gray,
                    onClick = { showNodeMenu = true }
                )
                DropdownMenu(
                    expanded = showNodeMenu,
                    onDismissRequest = { showNodeMenu = false },
                    modifier = Modifier.background(ThemeColors.panelElevated)
                ) {
                    nodes.forEach { n ->
                        DropdownMenuItem(
                            text = {
                                Text(
                                    "${n.displayName} (${if (n.isOnline) "online" else "offline"})",
                                    color = Color.White
                                )
                            },
                            onClick = {
                                showNodeMenu = false
                                repository.selectNode(n.deviceKey)
                            }
                        )
                    }
                    if (nodes.isEmpty()) {
                        DropdownMenuItem(
                            text = { Text("Pair LAN daemon in Settings", color = ThemeColors.textSecondary) },
                            onClick = {
                                showNodeMenu = false
                                showPairingDialog = true
                            }
                        )
                    }
                }
            }

            Box {
                SelectorPill(
                    icon = Icons.Rounded.Code,
                    label = projects.firstOrNull { it.slug == selectedProjectSlug }?.displayName ?: "Project",
                    onClick = { showProjectMenu = true }
                )
                DropdownMenu(
                    expanded = showProjectMenu,
                    onDismissRequest = { showProjectMenu = false },
                    modifier = Modifier.background(ThemeColors.panelElevated)
                ) {
                    projects.forEach { p ->
                        DropdownMenuItem(
                            text = { Text(p.displayName, color = Color.White) },
                            onClick = {
                                showProjectMenu = false
                                repository.selectProject(p.slug)
                            }
                        )
                    }
                    HorizontalDivider(color = Color.White.copy(alpha = 0.1f))
                    DropdownMenuItem(
                        text = { Text("+ Add / New Project", color = PositronAccent) },
                        onClick = {
                            showProjectMenu = false
                            showProjectDialog = true
                        }
                    )
                }
            }

            Box {
                SelectorPill(
                    label = if (selectedProvider == "auto") "Auto · Smart" else selectedProvider.replaceFirstChar { it.uppercase() },
                    onClick = { showProviderMenu = true }
                )
                DropdownMenu(
                    expanded = showProviderMenu,
                    onDismissRequest = { showProviderMenu = false },
                    modifier = Modifier.background(ThemeColors.panelElevated)
                ) {
                    providersList.forEach { p ->
                        val avail = if (p == "auto") true else providers.firstOrNull { it.id == p }?.available
                        DropdownMenuItem(
                            text = {
                                Row(
                                    verticalAlignment = Alignment.CenterVertically,
                                    horizontalArrangement = Arrangement.spacedBy(8.dp)
                                ) {
                                    Box(
                                        modifier = Modifier
                                            .size(7.dp)
                                            .clip(CircleShape)
                                            .background(if (avail == false) Color.Gray else PositronGreen)
                                    )
                                    Text(
                                        if (p == "auto") "Auto · Smart Router" else p.replaceFirstChar { it.uppercase() },
                                        color = if (avail == false) Color.White.copy(alpha = 0.55f) else Color.White
                                    )
                                }
                            },
                            onClick = {
                                showProviderMenu = false
                                repository.selectProvider(p)
                            }
                        )
                    }
                }
            }

            Box {
                SelectorPill(
                    label = if (selectedProvider == "auto") "Smart Model" else selectedModel.ifBlank { "default" },
                    onClick = { showModelMenu = true }
                )
                DropdownMenu(
                    expanded = showModelMenu,
                    onDismissRequest = { showModelMenu = false },
                    modifier = Modifier.background(ThemeColors.panelElevated)
                ) {
                    availableModels.forEach { m ->
                        DropdownMenuItem(
                            text = { Text(m.ifBlank { "Smart Router (Auto)" }, color = Color.White) },
                            onClick = {
                                showModelMenu = false
                                repository.selectModel(m)
                            }
                        )
                    }
                }
            }

            Box {
                SelectorPill(
                    label = selectedMode.shortName,
                    onClick = { showModeMenu = true }
                )
                DropdownMenu(
                    expanded = showModeMenu,
                    onDismissRequest = { showModeMenu = false },
                    modifier = Modifier.background(ThemeColors.panelElevated)
                ) {
                    PositronExecutionMode.entries.forEach { mode ->
                        DropdownMenuItem(
                            text = { Text(mode.displayName, color = Color.White) },
                            onClick = {
                                showModeMenu = false
                                repository.selectMode(mode)
                            }
                        )
                    }
                }
            }

            if (selectedMode != PositronExecutionMode.PLAN) {
                SelectorPill(
                    label = if (useWorktree) "Worktree" else "Direct",
                    dotColor = if (useWorktree) PositronGreen else PositronAmber,
                    onClick = { repository.setUseWorktree(!useWorktree) }
                )
            }
        }

        // Quota Cockpit Strip
        GlassCard(cornerRadius = 16.dp, padding = 12.dp) {
            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.spacedBy(12.dp)
            ) {
                QuotaBarColumn("Gemini 5h", quotas?.geminiFiveHourPct, if (isLcarsPos) lpPos.primary else PositronAccent, Modifier.weight(1f))
                QuotaBarColumn("Gemini 7d", quotas?.geminiWeeklyPct, if (isLcarsPos) lpPos.secondary else PositronGreen, Modifier.weight(1f))
                if (quotas?.thirdPartyFiveHourPct != null || isWide) {
                    QuotaBarColumn("3P 5h", quotas?.thirdPartyFiveHourPct, if (isLcarsPos) lpPos.accentInfo else PositronAmber, Modifier.weight(1f))
                }
            }
        }

        // Main adaptive workspace: Dual-Pane on unfolded RADAR, stacked on compact phones
        Box(modifier = Modifier.weight(1f).fillMaxWidth()) {
            if (isWide) {
                Row(
                    modifier = Modifier.fillMaxSize(),
                    horizontalArrangement = Arrangement.spacedBy(12.dp)
                ) {
                    MissionListPane(
                        missions = missions,
                        selectedId = activeMission?.id,
                        isVeiled = isVeiled,
                        onSelect = { repository.selectMission(it) },
                        modifier = Modifier.weight(0.38f).fillMaxHeight()
                    )
                    MissionDetailPane(
                        mission = activeMission,
                        liveLines = liveLines,
                        diffText = activeDiff?.unifiedDiff,
                        lanConnected = lanConnected,
                        isVeiled = isVeiled,
                        onLoadDiff = { id -> scope.launch { repository.loadDiff(id) } },
                        onMerge = { id -> scope.launch { repository.mergeMissionWorktree(id) } },
                        onDiscard = { id -> scope.launch { repository.discardMissionWorktree(id) } },
                        onCancel = { m -> scope.launch { repository.cancelMission(m) } },
                        onHandoff = { id, target -> scope.launch { repository.handoffMission(id, target) } },
                        modifier = Modifier.weight(0.62f).fillMaxHeight()
                    )
                }
            } else {
                LazyColumn(
                    modifier = Modifier.fillMaxSize(),
                    verticalArrangement = Arrangement.spacedBy(10.dp),
                    contentPadding = PaddingValues(bottom = 8.dp)
                ) {
                    if (activeMission != null) {
                        item(key = "active_detail") {
                            MissionDetailPane(
                                mission = activeMission,
                                liveLines = liveLines,
                                diffText = activeDiff?.unifiedDiff,
                                lanConnected = lanConnected,
                                isVeiled = isVeiled,
                                onLoadDiff = { id -> scope.launch { repository.loadDiff(id) } },
                                onMerge = { id -> scope.launch { repository.mergeMissionWorktree(id) } },
                                onDiscard = { id -> scope.launch { repository.discardMissionWorktree(id) } },
                                onCancel = { m -> scope.launch { repository.cancelMission(m) } },
                                onHandoff = { id, target -> scope.launch { repository.handoffMission(id, target) } },
                                modifier = Modifier.fillMaxWidth()
                            )
                        }
                    }
                    item(key = "missions_header") {
                        Text(
                            text = if (isLcarsPos) "MISSIONS // LOG (${missions.size})" else "MISSIONS (${missions.size})",
                            color = if (isLcarsPos) lpPos.secondary else ThemeColors.textMuted,
                            fontFamily = if (isLcarsPos) LcarsFontFamily else null,
                            fontSize = 11.sp,
                            fontWeight = FontWeight.Bold,
                            modifier = Modifier.padding(top = 4.dp)
                        )
                    }
                    items(missions, key = { it.id }) { m ->
                        MissionRowItem(
                            mission = m,
                            isSelected = m.id == activeMission?.id,
                            isVeiled = isVeiled,
                            onClick = { repository.selectMission(m.id) }
                        )
                    }
                    if (missions.isEmpty()) {
                        item(key = "empty") {
                            GlassCard(cornerRadius = 16.dp, padding = 16.dp) {
                                Text(
                                    text = "No missions yet. Speak or type a coding prompt below to launch an isolated Antigravity mission.",
                                    color = ThemeColors.textSecondary,
                                    fontSize = 13.sp
                                )
                            }
                        }
                    }
                }
            }
        }

        // Composer with custom RO/EN FeedbackVoiceController mic
        GlassCard(cornerRadius = 20.dp, padding = 10.dp) {
            Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
                if (lanConnected && activeMission != null) {
                    Row(
                        horizontalArrangement = Arrangement.spacedBy(6.dp),
                        verticalAlignment = Alignment.CenterVertically
                    ) {
                        SelectorPill(
                            label = if (isFollowUpMode) "Follow-Up" else "New Mission",
                            dotColor = if (isFollowUpMode) PositronAccent else PositronGreen,
                            onClick = { isFollowUpMode = !isFollowUpMode }
                        )
                        if (isFollowUpMode) {
                            Text(
                                text = "→ ${if (isVeiled) "Mission" else activeMission.projectSlug}",
                                color = ThemeColors.textSecondary,
                                fontSize = 11.sp,
                                maxLines = 1,
                                overflow = TextOverflow.Ellipsis
                            )
                        }
                    }
                }
                if (voiceController.isRecording) {
                    Row(
                        modifier = Modifier
                            .fillMaxWidth()
                            .clip(RoundedCornerShape(10.dp))
                            .background(PositronRed.copy(alpha = 0.16f))
                            .padding(horizontal = 10.dp, vertical = 6.dp),
                        horizontalArrangement = Arrangement.SpaceBetween,
                        verticalAlignment = Alignment.CenterVertically
                    ) {
                        Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(6.dp)) {
                            Box(
                                modifier = Modifier
                                    .size(8.dp)
                                    .clip(CircleShape)
                                    .background(PositronRed)
                            )
                            Text(
                                text = "Listening (${voiceController.speechLocale.label})… speak your coding task",
                                color = Color.White,
                                fontSize = 12.sp
                            )
                        }
                        Text(
                            text = "Stop",
                            color = PositronRed,
                            fontSize = 12.sp,
                            fontWeight = FontWeight.Bold,
                            modifier = Modifier.clickable { voiceController.stop() }
                        )
                    }
                }

                Row(
                    modifier = Modifier.fillMaxWidth(),
                    verticalAlignment = Alignment.Bottom,
                    horizontalArrangement = Arrangement.spacedBy(8.dp)
                ) {
                    // RO / EN toggle pill
                    Box(
                        modifier = Modifier
                            .clip(RoundedCornerShape(12.dp))
                            .background(if (isLcarsPos) lpPos.secondary.copy(alpha = 0.22f) else Color.White.copy(alpha = 0.10f))
                            .border(1.dp, if (isLcarsPos) lpPos.secondary.copy(alpha = 0.6f) else Color.White.copy(alpha = 0.16f), RoundedCornerShape(12.dp))
                            .clickable {
                                if (isLcarsPos) LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.TAP)
                                voiceController.speechLocale =
                                    if (voiceController.speechLocale == AndroidSpeechLocale.ROMANIAN) {
                                        AndroidSpeechLocale.ENGLISH
                                    } else {
                                        AndroidSpeechLocale.ROMANIAN
                                    }
                            }
                            .padding(horizontal = 9.dp, vertical = 10.dp)
                    ) {
                        Text(
                            text = voiceController.speechLocale.label,
                            color = if (isLcarsPos) lpPos.secondary else PositronAccent,
                            fontFamily = if (isLcarsPos) LcarsFontFamily else null,
                            fontSize = 11.sp,
                            fontWeight = FontWeight.Bold
                        )
                    }

                    OutlinedTextField(
                        value = promptText,
                        onValueChange = { promptText = it },
                        placeholder = {
                            Text(
                                if (isLcarsPos) "DIRECTIVE // BUILD, FIX, OR EXPLAIN…" else "Ask Positron to build, fix, or explain…",
                                color = if (isLcarsPos) lpPos.textMuted else ThemeColors.textMuted,
                                fontSize = 13.sp
                            )
                        },
                        maxLines = 4,
                        colors = OutlinedTextFieldDefaults.colors(
                            focusedBorderColor = if (isLcarsPos) lpPos.primary else PositronAccent.copy(alpha = 0.6f),
                            unfocusedBorderColor = if (isLcarsPos) lpPos.primary.copy(alpha = 0.45f) else Color.White.copy(alpha = 0.14f),
                            focusedTextColor = if (isLcarsPos) lpPos.textPrimary else Color.White,
                            unfocusedTextColor = if (isLcarsPos) lpPos.textPrimary else Color.White,
                            cursorColor = if (isLcarsPos) lpPos.primary else PositronAccent
                        ),
                        shape = RoundedCornerShape(if (isLcarsPos) 10.dp else 14.dp),
                        modifier = Modifier.weight(1f)
                    )

                    val micBg by animateColorAsState(
                        if (voiceController.isRecording) (if (isLcarsPos) lpPos.alert else PositronRed)
                        else (if (isLcarsPos) lpPos.tertiary.copy(alpha = 0.25f) else Color.White.copy(alpha = 0.12f)),
                        label = "micBg"
                    )
                    IconButton(
                        onClick = {
                            if (isLcarsPos) LcarsSoundEngine.play(if (voiceController.isRecording) LcarsSoundEngine.SoundEffect.BACK else LcarsSoundEngine.SoundEffect.SCAN)
                            toggleVoiceDictation()
                        },
                        modifier = Modifier
                            .size(42.dp)
                            .clip(if (isLcarsPos) RoundedCornerShape(10.dp) else CircleShape)
                            .background(micBg)
                    ) {
                        Icon(
                            imageVector = if (voiceController.isRecording) Icons.Rounded.Stop else Icons.Rounded.Mic,
                            contentDescription = "Voice Dictation",
                            tint = if (isLcarsPos && !voiceController.isRecording) lpPos.tertiary else Color.White,
                            modifier = Modifier.size(20.dp)
                        )
                    }

                    IconButton(
                        onClick = {
                            if (isLcarsPos) LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.ENGAGE)
                            dispatchNow()
                        },
                        enabled = promptText.isNotBlank() && !isDispatching,
                        modifier = Modifier
                            .size(42.dp)
                            .clip(if (isLcarsPos) RoundedCornerShape(topStart = 4.dp, bottomStart = 4.dp, topEnd = 21.dp, bottomEnd = 21.dp) else CircleShape)
                            .background(
                                if (promptText.isNotBlank() && !isDispatching) (if (isLcarsPos) lpPos.primary else PositronAccent)
                                else Color.White.copy(alpha = 0.10f)
                            )
                    ) {
                        if (isDispatching) {
                            CircularProgressIndicator(
                                modifier = Modifier.size(16.dp),
                                strokeWidth = 2.dp,
                                color = if (isLcarsPos) lpPos.textOnPill else Color.White
                            )
                        } else {
                            Icon(
                                imageVector = Icons.AutoMirrored.Rounded.Send,
                                contentDescription = "Send Mission",
                                tint = if (isLcarsPos && promptText.isNotBlank()) lpPos.textOnPill else Color.White,
                                modifier = Modifier.size(19.dp)
                            )
                        }
                    }
                }
            }
        }
    }

    if (showPairingDialog) {
        PairingDialog(
            initialUrl = settings.positronDaemonUrl,
            initialToken = settings.positronDaemonToken,
            onDismiss = { showPairingDialog = false },
            onSave = { url, token ->
                showPairingDialog = false
                repository.testAndSaveDaemon(url, token)
            }
        )
    }

    if (showProjectDialog) {
        ProjectDialog(
            lanConnected = lanConnected,
            onDismiss = { showProjectDialog = false },
            onAddExisting = { path, name ->
                scope.launch {
                    if (repository.addProject(path, name)) showProjectDialog = false
                }
            },
            onCreateNew = { name ->
                scope.launch {
                    if (repository.createProject(name)) showProjectDialog = false
                }
            }
        )
    }
}

@Composable
private fun ApprovalCard(
    mission: PositronMission,
    onApprove: () -> Unit,
    onAllowSession: () -> Unit,
    onDeny: () -> Unit
) {
    val approval = mission.pendingApproval ?: return
    val isLcars = LocalDailySkin.current.isLcars
    val lp = LocalLcarsPalette.current
    GlassCard(
        cornerRadius = 16.dp,
        padding = 14.dp
    ) {
        Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
            Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                Icon(
                    imageVector = Icons.Rounded.WarningAmber,
                    contentDescription = null,
                    tint = if (isLcars) lp.primary else PositronAmber,
                    modifier = Modifier.size(18.dp)
                )
                Text(
                    text = if (isLcars) approval.title.uppercase() else approval.title,
                    color = if (isLcars) lp.primary else PositronAmber,
                    fontFamily = if (isLcars) LcarsFontFamily else null,
                    fontSize = 13.5.sp,
                    fontWeight = FontWeight.Bold,
                    modifier = Modifier.weight(1f)
                )
            }
            approval.commandPreview?.takeIf { it.isNotBlank() }?.let { cmd ->
                Text(
                    text = cmd,
                    color = if (isLcars) lp.accentInfo else Color.White,
                    fontFamily = FontFamily.Monospace,
                    fontSize = 11.5.sp,
                    maxLines = 4,
                    overflow = TextOverflow.Ellipsis,
                    modifier = Modifier
                        .fillMaxWidth()
                        .clip(RoundedCornerShape(10.dp))
                        .background(Color.Black.copy(alpha = if (isLcars) 0.85f else 0.35f))
                        .padding(10.dp)
                )
            }
            Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                Button(
                    onClick = {
                        if (isLcars) LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.CONFIRM)
                        onApprove()
                    },
                    colors = ButtonDefaults.buttonColors(containerColor = if (isLcars) lp.success else PositronGreen),
                    shape = if (isLcars) RoundedCornerShape(topStart = 18.dp, bottomStart = 18.dp, topEnd = 4.dp, bottomEnd = 4.dp) else ButtonDefaults.shape,
                    modifier = Modifier.weight(1f)
                ) {
                    Text(if (isLcars) "APPROVE" else "Approve", color = if (isLcars) lp.textOnPill else Color.Black, fontFamily = if (isLcars) LcarsFontFamily else null, fontSize = 12.sp, fontWeight = FontWeight.Bold, maxLines = 1)
                }
                Button(
                    onClick = {
                        if (isLcars) LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.CONFIRM)
                        onAllowSession()
                    },
                    colors = ButtonDefaults.buttonColors(containerColor = if (isLcars) lp.secondary else Color.White.copy(alpha = 0.14f)),
                    shape = if (isLcars) RoundedCornerShape(4.dp) else ButtonDefaults.shape,
                    modifier = Modifier.weight(1f)
                ) {
                    Text(if (isLcars) "SESSION" else "Session", color = if (isLcars) lp.textOnPill else Color.White, fontFamily = if (isLcars) LcarsFontFamily else null, fontSize = 12.sp, fontWeight = FontWeight.Bold, maxLines = 1)
                }
                Button(
                    onClick = {
                        if (isLcars) LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.ALERT)
                        onDeny()
                    },
                    colors = ButtonDefaults.buttonColors(containerColor = if (isLcars) lp.alert else PositronRed.copy(alpha = 0.25f)),
                    shape = if (isLcars) RoundedCornerShape(topStart = 4.dp, bottomStart = 4.dp, topEnd = 18.dp, bottomEnd = 18.dp) else ButtonDefaults.shape,
                    modifier = Modifier.weight(1f)
                ) {
                    Text(if (isLcars) "DENY" else "Deny", color = if (isLcars) lp.textOnPill else PositronRed, fontFamily = if (isLcars) LcarsFontFamily else null, fontSize = 12.sp, fontWeight = FontWeight.Bold, maxLines = 1)
                }
            }
        }
    }
}

@Composable
private fun MissionListPane(
    missions: List<PositronMission>,
    selectedId: String?,
    isVeiled: Boolean,
    onSelect: (String) -> Unit,
    modifier: Modifier = Modifier
) {
    LazyColumn(
        modifier = modifier,
        verticalArrangement = Arrangement.spacedBy(8.dp)
    ) {
        items(missions, key = { it.id }) { m ->
            MissionRowItem(mission = m, isSelected = m.id == selectedId, isVeiled = isVeiled, onClick = { onSelect(m.id) })
        }
    }
}

@Composable
private fun MissionRowItem(
    mission: PositronMission,
    isSelected: Boolean,
    isVeiled: Boolean,
    onClick: () -> Unit
) {
    val isLcars = LocalDailySkin.current.isLcars
    val lp = LocalLcarsPalette.current
    val statusColor = if (isLcars) {
        when (mission.status) {
            PositronMissionStatus.AWAITING_APPROVAL -> lp.primary
            PositronMissionStatus.RUNNING, PositronMissionStatus.QUEUED -> lp.accentInfo
            PositronMissionStatus.COMPLETED -> lp.success
            PositronMissionStatus.FAILED -> lp.alert
            PositronMissionStatus.CANCELLED -> lp.textMuted
        }
    } else {
        when (mission.status) {
            PositronMissionStatus.AWAITING_APPROVAL -> PositronAmber
            PositronMissionStatus.RUNNING, PositronMissionStatus.QUEUED -> PositronAccent
            PositronMissionStatus.COMPLETED -> PositronGreen
            PositronMissionStatus.FAILED -> PositronRed
            PositronMissionStatus.CANCELLED -> Color.Gray
        }
    }
    Row(
        modifier = Modifier
            .fillMaxWidth()
            .clip(
                if (isLcars) RoundedCornerShape(topStart = 2.dp, bottomStart = 2.dp, topEnd = 12.dp, bottomEnd = 12.dp)
                else RoundedCornerShape(14.dp)
            )
            .background(
                if (isLcars) {
                    if (isSelected) statusColor.copy(alpha = 0.18f) else lp.surfaceElevated
                } else {
                    if (isSelected) PositronAccent.copy(alpha = 0.20f) else Color.White.copy(alpha = 0.06f)
                }
            )
            .then(
                if (isLcars && isSelected) Modifier.border(
                    1.5.dp,
                    statusColor.copy(alpha = 0.75f),
                    RoundedCornerShape(topStart = 2.dp, bottomStart = 2.dp, topEnd = 12.dp, bottomEnd = 12.dp)
                ) else if (!isLcars) Modifier.border(
                    1.dp,
                    if (isSelected) PositronAccent.copy(alpha = 0.55f) else Color.White.copy(alpha = 0.10f),
                    RoundedCornerShape(14.dp)
                ) else Modifier
            )
            .clickable {
                if (isLcars) LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.TAP)
                onClick()
            },
        verticalAlignment = Alignment.CenterVertically
    ) {
        if (isLcars) {
            Box(
                modifier = Modifier
                    .width(5.dp)
                    .height(54.dp)
                    .background(statusColor)
            )
        }
        Row(
            modifier = Modifier
                .weight(1f)
                .padding(horizontal = 12.dp, vertical = 10.dp),
            verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.spacedBy(10.dp)
        ) {
            if (!isLcars) {
                Box(
                    modifier = Modifier
                        .size(8.dp)
                        .clip(CircleShape)
                        .background(statusColor)
                )
            }
            Column(modifier = Modifier.weight(1f)) {
                Text(
                    text = if (isVeiled) "Mission ••••" else mission.displayTitle,
                    color = if (isLcars) lp.textPrimary else Color.White,
                    fontFamily = if (isLcars) LcarsFontFamily else null,
                    fontSize = 13.sp,
                    fontWeight = if (isLcars) FontWeight.Bold else FontWeight.SemiBold,
                    maxLines = 1,
                    overflow = TextOverflow.Ellipsis
                )
                Text(
                    text = "${if (isVeiled) "repo" else mission.projectSlug} · ${mission.provider} · ${if (isLcars) mission.status.displayName.uppercase() else mission.status.displayName}",
                    color = if (isLcars) lp.textMuted else ThemeColors.textSecondary,
                    fontSize = 11.sp,
                    maxLines = 1
                )
            }
            if (isLcars) {
                Box(
                    modifier = Modifier
                        .clip(RoundedCornerShape(50))
                        .background(statusColor)
                        .padding(horizontal = 7.dp, vertical = 2.dp)
                ) {
                    Text(
                        text = mission.status.displayName.uppercase(),
                        color = lp.textOnPill,
                        fontFamily = LcarsFontFamily,
                        fontSize = 9.5.sp,
                        fontWeight = FontWeight.Bold
                    )
                }
            }
        }
    }
}

@Composable
private fun MissionDetailPane(
    mission: PositronMission?,
    liveLines: List<String>,
    diffText: String?,
    lanConnected: Boolean,
    isVeiled: Boolean,
    onLoadDiff: (String) -> Unit,
    onMerge: (String) -> Unit,
    onDiscard: (String) -> Unit,
    onCancel: (PositronMission) -> Unit,
    onHandoff: (String, String) -> Unit,
    modifier: Modifier = Modifier
) {
    var showHandoffMenu by remember { mutableStateOf(false) }
    GlassCard(cornerRadius = 18.dp, padding = 14.dp, modifier = modifier) {
        if (mission == null) {
            Text(
                text = "Select a mission or send a prompt below.",
                color = ThemeColors.textSecondary,
                fontSize = 13.sp
            )
            return@GlassCard
        }

        Column(
            modifier = Modifier
                .fillMaxWidth()
                .heightIn(max = 360.dp)
                .verticalScroll(rememberScrollState()),
            verticalArrangement = Arrangement.spacedBy(8.dp)
        ) {
            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.SpaceBetween,
                verticalAlignment = Alignment.CenterVertically
            ) {
                Column(modifier = Modifier.weight(1f)) {
                    Text(
                        text = if (isVeiled) "Hidden Mission" else mission.displayTitle,
                        color = Color.White,
                        fontSize = 15.sp,
                        fontWeight = FontWeight.Bold
                    )
                    Text(
                        text = "${if (isVeiled) "repo" else mission.projectSlug} · ${mission.provider} · ${mission.model ?: "default"} · ${mission.mode.shortName}",
                        color = ThemeColors.textSecondary,
                        fontSize = 11.sp
                    )
                }
                if (lanConnected) {
                    Box {
                        TextButton(onClick = { showHandoffMenu = true }) {
                            Text("Handoff", color = PositronAccent, fontSize = 12.sp)
                        }
                        DropdownMenu(
                            expanded = showHandoffMenu,
                            onDismissRequest = { showHandoffMenu = false },
                            modifier = Modifier.background(ThemeColors.panelElevated)
                        ) {
                            listOf("antigravity", "ollama", "claude", "copilot", "codex")
                                .filter { it != mission.provider }
                                .forEach { target ->
                                    DropdownMenuItem(
                                        text = { Text("Continue on ${target.replaceFirstChar { it.uppercase() }}", color = Color.White) },
                                        onClick = {
                                            showHandoffMenu = false
                                            onHandoff(mission.id, target)
                                        }
                                    )
                                }
                        }
                    }
                }
                if (mission.status.isActive) {
                    TextButton(onClick = { onCancel(mission) }) {
                        Text("Cancel", color = PositronRed, fontSize = 12.sp)
                    }
                }
            }

            if (!mission.summaryMarkdown.isNullOrBlank()) {
                Text(
                    text = mission.summaryMarkdown.orEmpty(),
                    color = Color.White.copy(alpha = 0.9f),
                    fontSize = 12.5.sp,
                    lineHeight = 18.sp
                )
            }

            if (liveLines.isNotEmpty()) {
                Text(
                    text = liveLines.takeLast(12).joinToString("\n"),
                    color = PositronGreen,
                    fontFamily = FontFamily.Monospace,
                    fontSize = 11.sp,
                    modifier = Modifier
                        .fillMaxWidth()
                        .clip(RoundedCornerShape(10.dp))
                        .background(Color.Black.copy(alpha = 0.35f))
                        .padding(10.dp)
                )
            }

            if (!mission.errorMessage.isNullOrBlank()) {
                Text(
                    text = mission.errorMessage.orEmpty(),
                    color = PositronRed,
                    fontSize = 12.sp
                )
            }

            val filesCount = mission.filesChanged?.size ?: 0
            if (lanConnected || filesCount > 0) {
                Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    TextButton(onClick = { onLoadDiff(mission.id) }) {
                        Text(
                            text = if (filesCount > 0) "Diff ($filesCount)" else "Load Diff",
                            color = PositronAccent,
                            fontSize = 12.sp
                        )
                    }
                    if (lanConnected && !mission.worktreeBranch.isNullOrBlank()) {
                        TextButton(onClick = { onMerge(mission.id) }) {
                            Text("Merge", color = PositronGreen, fontSize = 12.sp)
                        }
                        TextButton(onClick = { onDiscard(mission.id) }) {
                            Text("Discard", color = PositronRed, fontSize = 12.sp)
                        }
                    }
                }
            }

            if (!diffText.isNullOrBlank()) {
                Text(
                    text = diffText.take(4000),
                    color = Color(0xFFE2E8F0),
                    fontFamily = FontFamily.Monospace,
                    fontSize = 10.5.sp,
                    lineHeight = 15.sp,
                    modifier = Modifier
                        .fillMaxWidth()
                        .clip(RoundedCornerShape(10.dp))
                        .background(Color.Black.copy(alpha = 0.45f))
                        .padding(10.dp)
                )
            }
        }
    }
}

@Composable
private fun QuotaBarColumn(
    label: String,
    percent: Int?,
    color: Color,
    modifier: Modifier = Modifier
) {
    Column(modifier = modifier, verticalArrangement = Arrangement.spacedBy(4.dp)) {
        Row(
            modifier = Modifier.fillMaxWidth(),
            horizontalArrangement = Arrangement.SpaceBetween
        ) {
            Text(label, color = ThemeColors.textSecondary, fontSize = 10.5.sp, maxLines = 1)
            Text(
                text = if (percent != null) "$percent%" else "—",
                color = Color.White,
                fontSize = 10.5.sp,
                fontWeight = FontWeight.Bold
            )
        }
        LinearProgressIndicator(
            progress = { ((percent ?: 0) / 100f).coerceIn(0f, 1f) },
            modifier = Modifier
                .fillMaxWidth()
                .height(6.dp)
                .clip(RoundedCornerShape(4.dp)),
            color = when {
                (percent ?: 100) < 15 -> PositronRed
                (percent ?: 100) < 35 -> PositronAmber
                else -> color
            },
            trackColor = Color.White.copy(alpha = 0.12f)
        )
    }
}

@Composable
private fun SelectorPill(
    label: String,
    icon: androidx.compose.ui.graphics.vector.ImageVector? = null,
    dotColor: Color? = null,
    onClick: () -> Unit
) {
    val isLcars = LocalDailySkin.current.isLcars
    val lp = LocalLcarsPalette.current
    Row(
        modifier = Modifier
            .clip(RoundedCornerShape(if (isLcars) 8.dp else 50.dp))
            .background(if (isLcars) lp.surfaceElevated else Color.White.copy(alpha = 0.08f))
            .border(1.dp, if (isLcars) lp.primary.copy(alpha = 0.55f) else Color.White.copy(alpha = 0.14f), RoundedCornerShape(if (isLcars) 8.dp else 50.dp))
            .clickable {
                if (isLcars) LcarsSoundEngine.play(LcarsSoundEngine.SoundEffect.TAP)
                onClick()
            }
            .padding(horizontal = 11.dp, vertical = 7.dp),
        verticalAlignment = Alignment.CenterVertically,
        horizontalArrangement = Arrangement.spacedBy(6.dp)
    ) {
        if (dotColor != null) {
            Box(Modifier.size(7.dp).clip(CircleShape).background(dotColor))
        }
        if (icon != null) {
            Icon(icon, contentDescription = null, tint = if (isLcars) lp.primary else PositronAccent, modifier = Modifier.size(13.dp))
        }
        Text(
            if (isLcars) label.uppercase() else label,
            color = if (isLcars) lp.textPrimary else Color.White,
            fontFamily = if (isLcars) LcarsFontFamily else null,
            fontSize = 11.5.sp,
            fontWeight = if (isLcars) FontWeight.Bold else FontWeight.SemiBold,
            maxLines = 1
        )
    }
}

@Composable
private fun PairingDialog(
    initialUrl: String,
    initialToken: String,
    onDismiss: () -> Unit,
    onSave: (String, String) -> Unit
) {
    var url by remember { mutableStateOf(initialUrl.ifBlank { "http://192.168.1.10:19850" }) }
    var token by remember { mutableStateOf(initialToken) }

    AlertDialog(
        onDismissRequest = onDismiss,
        containerColor = ThemeColors.panelElevated,
        title = { Text("Pair Positron Daemon", color = Color.White) },
        text = {
            Column(verticalArrangement = Arrangement.spacedBy(10.dp)) {
                Text(
                    "Connect directly over LAN for 0-egress streaming, or leave blank to use Orbit Cloud.",
                    color = ThemeColors.textSecondary,
                    fontSize = 12.sp
                )
                OutlinedTextField(
                    value = url,
                    onValueChange = { url = it },
                    label = { Text("Daemon LAN URL") },
                    singleLine = true,
                    modifier = Modifier.fillMaxWidth()
                )
                OutlinedTextField(
                    value = token,
                    onValueChange = { token = it },
                    label = { Text("Bearer Token") },
                    singleLine = true,
                    modifier = Modifier.fillMaxWidth()
                )
            }
        },
        confirmButton = {
            Button(
                onClick = { onSave(url, token) },
                colors = ButtonDefaults.buttonColors(containerColor = PositronAccent)
            ) {
                Text("Save & Test", color = Color.White)
            }
        },
        dismissButton = {
            TextButton(onClick = onDismiss) { Text("Cancel", color = ThemeColors.textSecondary) }
        }
    )
}

@Composable
private fun ProjectDialog(
    lanConnected: Boolean,
    onDismiss: () -> Unit,
    onAddExisting: (String, String?) -> Unit,
    onCreateNew: (String) -> Unit
) {
    var newName by remember { mutableStateOf("") }
    var existingPath by remember { mutableStateOf("") }

    AlertDialog(
        onDismissRequest = onDismiss,
        containerColor = ThemeColors.panelElevated,
        title = { Text("Projects", color = Color.White) },
        text = {
            Column(verticalArrangement = Arrangement.spacedBy(12.dp)) {
                if (!lanConnected) {
                    Text(
                        "Connect to your Mac or Windows daemon over LAN to register or create new project folders.",
                        color = ThemeColors.textSecondary,
                        fontSize = 12.sp
                    )
                } else {
                    OutlinedTextField(
                        value = newName,
                        onValueChange = { newName = it },
                        label = { Text("New project name") },
                        singleLine = true,
                        modifier = Modifier.fillMaxWidth()
                    )
                    Button(
                        onClick = { if (newName.isNotBlank()) onCreateNew(newName) },
                        enabled = newName.isNotBlank(),
                        colors = ButtonDefaults.buttonColors(containerColor = PositronGreen)
                    ) {
                        Text("Create Empty Git Repo", color = Color.Black)
                    }
                    HorizontalDivider(color = Color.White.copy(alpha = 0.12f))
                    OutlinedTextField(
                        value = existingPath,
                        onValueChange = { existingPath = it },
                        label = { Text("Existing folder path on host") },
                        singleLine = true,
                        modifier = Modifier.fillMaxWidth()
                    )
                    Button(
                        onClick = { if (existingPath.isNotBlank()) onAddExisting(existingPath, null) },
                        enabled = existingPath.isNotBlank(),
                        colors = ButtonDefaults.buttonColors(containerColor = PositronAccent)
                    ) {
                        Text("Register Existing Folder", color = Color.White)
                    }
                }
            }
        },
        confirmButton = {
            TextButton(onClick = onDismiss) { Text("Close", color = ThemeColors.textSecondary) }
        }
    )
}
