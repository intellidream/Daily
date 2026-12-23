package com.intellidream.daily.database

import android.content.Context
import android.net.Uri
import android.os.Build
import com.intellidream.daily.model.AppSettings
import com.intellidream.daily.model.PositronApprovalDecision
import com.intellidream.daily.model.PositronCachedSnapshot
import com.intellidream.daily.model.PositronCloudNodeRow
import com.intellidream.daily.model.PositronCreateMissionRequest
import com.intellidream.daily.model.PositronDiffResponse
import com.intellidream.daily.model.PositronExecutionMode
import com.intellidream.daily.model.PositronHandoffRequest
import com.intellidream.daily.model.PositronMission
import com.intellidream.daily.model.PositronMissionStatus
import com.intellidream.daily.model.PositronProjectInfo
import com.intellidream.daily.model.PositronProviderInfo
import com.intellidream.daily.model.PositronQuotaSnapshot
import com.intellidream.daily.network.PositronRemoteService
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.launch
import kotlinx.serialization.encodeToString
import kotlinx.serialization.json.Json
import kotlinx.serialization.json.jsonObject
import kotlinx.serialization.json.jsonPrimitive
import java.util.UUID

/**
 * Local-first, zero-idle-CPU repository for Orbit · Positron on Android.
 * - Hydrates instantaneously (< 1 ms) from SharedPreferences cache.
 * - Speaks OAP/1 directly over LAN when configured & reachable (0 Supabase egress).
 * - Falls back seamlessly to Lean Supabase Control Plane (`positron_nodes`, `positron_missions`).
 */
class PositronRepository(
    context: Context,
    private val remoteService: PositronRemoteService,
    private val settingsRepository: SettingsRepository
) {
    private val appContext = context.applicationContext
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.IO)
    private val json = Json {
        ignoreUnknownKeys = true
        encodeDefaults = true
        isLenient = true
    }
    private val prefs by lazy {
        appContext.getSharedPreferences(PREFS_NAME, Context.MODE_PRIVATE)
    }

    val localDeviceKey: String by lazy {
        val existing = prefs.getString(KEY_DEVICE_KEY, null)
        if (!existing.isNullOrBlank()) existing
        else {
            val fresh = "orbit-android-${UUID.randomUUID().toString().lowercase()}"
            prefs.edit().putString(KEY_DEVICE_KEY, fresh).apply()
            fresh
        }
    }

    val localDeviceName: String = Build.MODEL?.takeIf { it.isNotBlank() } ?: "Android"

    private val _nodes = MutableStateFlow<List<PositronCloudNodeRow>>(emptyList())
    val nodes: StateFlow<List<PositronCloudNodeRow>> = _nodes.asStateFlow()

    private val _missions = MutableStateFlow<List<PositronMission>>(emptyList())
    val missions: StateFlow<List<PositronMission>> = _missions.asStateFlow()

    private val _projects = MutableStateFlow<List<PositronProjectInfo>>(emptyList())
    val projects: StateFlow<List<PositronProjectInfo>> = _projects.asStateFlow()

    private val _providers = MutableStateFlow<List<PositronProviderInfo>>(emptyList())
    val providers: StateFlow<List<PositronProviderInfo>> = _providers.asStateFlow()

    private val _quotas = MutableStateFlow<PositronQuotaSnapshot?>(null)
    val quotas: StateFlow<PositronQuotaSnapshot?> = _quotas.asStateFlow()

    private val _selectedNodeKey = MutableStateFlow<String?>(null)
    val selectedNodeKey: StateFlow<String?> = _selectedNodeKey.asStateFlow()

    private val _selectedProjectSlug = MutableStateFlow<String?>(null)
    val selectedProjectSlug: StateFlow<String?> = _selectedProjectSlug.asStateFlow()

    private val _selectedMissionId = MutableStateFlow<String?>(null)
    val selectedMissionId: StateFlow<String?> = _selectedMissionId.asStateFlow()

    private val _selectedModel = MutableStateFlow("gemini-3-pro")
    val selectedModel: StateFlow<String> = _selectedModel.asStateFlow()

    private val _selectedProvider = MutableStateFlow("antigravity")
    val selectedProvider: StateFlow<String> = _selectedProvider.asStateFlow()

    private val _stagedPrompt = MutableStateFlow<String?>(null)
    val stagedPrompt: StateFlow<String?> = _stagedPrompt.asStateFlow()

    private val _selectedMode = MutableStateFlow(PositronExecutionMode.SAFE_WORKTREE)
    val selectedMode: StateFlow<PositronExecutionMode> = _selectedMode.asStateFlow()

    private val _useWorktree = MutableStateFlow(true)
    val useWorktree: StateFlow<Boolean> = _useWorktree.asStateFlow()

    private val _isRefreshing = MutableStateFlow(false)
    val isRefreshing: StateFlow<Boolean> = _isRefreshing.asStateFlow()

    private val _isDispatching = MutableStateFlow(false)
    val isDispatching: StateFlow<Boolean> = _isDispatching.asStateFlow()

    private val _lanConnected = MutableStateFlow(false)
    val lanConnected: StateFlow<Boolean> = _lanConnected.asStateFlow()

    private val _liveStreamLines = MutableStateFlow<List<String>>(emptyList())
    val liveStreamLines: StateFlow<List<String>> = _liveStreamLines.asStateFlow()

    private val _activeDiff = MutableStateFlow<PositronDiffResponse?>(null)
    val activeDiff: StateFlow<PositronDiffResponse?> = _activeDiff.asStateFlow()

    private val _lastError = MutableStateFlow<String?>(null)
    val lastError: StateFlow<String?> = _lastError.asStateFlow()

    private val _lastNotice = MutableStateFlow<String?>(null)
    val lastNotice: StateFlow<String?> = _lastNotice.asStateFlow()

    private val _pendingAutoDictate = MutableStateFlow(false)
    val pendingAutoDictate: StateFlow<Boolean> = _pendingAutoDictate.asStateFlow()

    private var closeActiveStream: (() -> Unit)? = null
    private var lastRefreshMs: Long = 0L

    init {
        hydrateFromCache()
        val s = settingsRepository.settings.value
        if (s.positronDefaultModel.isNotBlank()) _selectedModel.value = s.positronDefaultModel
        _selectedMode.value = PositronExecutionMode.fromWire(s.positronDefaultMode)
        if (s.positronDefaultNodeKey.isNotBlank()) _selectedNodeKey.value = s.positronDefaultNodeKey
    }

    fun requestAutoDictate() {
        _pendingAutoDictate.value = true
    }

    fun consumeAutoDictate(): Boolean {
        val flag = _pendingAutoDictate.value
        _pendingAutoDictate.value = false
        return flag
    }

    fun clearBanner() {
        _lastError.value = null
        _lastNotice.value = null
    }

    fun selectNode(nodeKey: String) {
        _selectedNodeKey.value = nodeKey
        scope.launch { settingsRepository.updateSettings { it.copy(positronDefaultNodeKey = nodeKey) } }
        val node = _nodes.value.firstOrNull { it.deviceKey == nodeKey }
        if (node != null && !_lanConnected.value) {
            node.projectsJson?.let { projs ->
                _projects.value = projs
                if (_selectedProjectSlug.value == null || projs.none { it.slug == _selectedProjectSlug.value }) {
                    _selectedProjectSlug.value = projs.firstOrNull()?.slug
                }
            }
            node.providersJson?.let { _providers.value = it }
            node.quotaSnapshotJson?.let { _quotas.value = it }
        }
    }

    fun selectProject(slug: String) {
        _selectedProjectSlug.value = slug
    }

    fun selectMission(missionId: String?) {
        _selectedMissionId.value = missionId
        _activeDiff.value = null
        closeStream()
        val mission = _missions.value.firstOrNull { it.id == missionId }
        if (mission != null && _lanConnected.value) {
            if (mission.status.isActive) {
                openStream(mission.id)
            }
        }
    }

    fun selectModel(model: String) {
        _selectedModel.value = model
        scope.launch { settingsRepository.updateSettings { it.copy(positronDefaultModel = model) } }
    }

    fun selectProvider(provider: String) {
        _selectedProvider.value = provider
        val list = modelsForProvider(provider)
        if (list.isNotEmpty()) _selectedModel.value = list.first()
    }

    fun modelsForProvider(provider: String): List<String> {
        if (provider == "auto") return listOf("")
        val found = _providers.value.firstOrNull { it.id == provider }?.models
        if (!found.isNullOrEmpty()) return found.map { it.id }
        return when (provider) {
            "ollama" -> listOf("gemma4:31b", "qwen3-coder-next:latest")
            "claude" -> listOf("claude-sonnet-4-5", "claude-opus-4-1", "claude-haiku-4-5")
            "codex" -> listOf("gpt-5-codex", "o4-mini")
            "copilot" -> listOf("gpt-5", "claude-sonnet-4.5", "o4-mini")
            else -> listOf("gemini-4-neon-high", "gemini-4-carbon-high", "gemini-4-hydrogen-low", "gemini-3-pro")
        }
    }

    fun stageDraft(prompt: String) {
        _stagedPrompt.value = prompt
    }

    fun consumeStagedDraft(): String? {
        val v = _stagedPrompt.value
        _stagedPrompt.value = null
        return v
    }

    suspend fun handoffMission(missionId: String, targetProvider: String, targetModel: String? = null) {
        val s = settingsRepository.settings.value
        val url = s.positronDaemonUrl.trim()
        val token = s.positronDaemonToken.trim()
        if (!_lanConnected.value || url.isEmpty() || token.isEmpty()) {
            _lastError.value = "Handoff requires LAN daemon connection."
            return
        }
        runCatching {
            val created = remoteService.handoffMission(
                baseUrl = url,
                token = token,
                missionId = missionId,
                request = PositronHandoffRequest(targetProvider = targetProvider, targetModel = targetModel)
            )
            _missions.value = listOf(created) + _missions.value.filterNot { it.id == created.id }
            _selectedMissionId.value = created.id
            openStream(created.id)
            _lastNotice.value = "Handed off to $targetProvider"
            persistCache()
        }.onFailure { err ->
            _lastError.value = err.message ?: "Handoff failed."
        }
    }

    fun selectMode(mode: PositronExecutionMode) {
        _selectedMode.value = mode
        scope.launch { settingsRepository.updateSettings { it.copy(positronDefaultMode = mode.wireValue) } }
    }

    fun setUseWorktree(enabled: Boolean) {
        _useWorktree.value = enabled
    }

    suspend fun refresh(force: Boolean = false) {
        val now = System.currentTimeMillis()
        if (!force && now - lastRefreshMs < REFRESH_TTL_MS && (_nodes.value.isNotEmpty() || _missions.value.isNotEmpty())) {
            return
        }
        if (_isRefreshing.value) return
        _isRefreshing.value = true
        _lastError.value = null
        try {
            val s = settingsRepository.settings.value
            val lanOk = tryRefreshLan(s)
            _lanConnected.value = lanOk

            // Always refresh Lean Supabase Control Plane so multi-node status stays fresh when online
            runCatching {
                val cloudNodes = remoteService.fetchCloudNodes()
                val cloudMissions = remoteService.fetchCloudMissions(limit = 25L).map { it.toMission() }
                if (cloudNodes.isNotEmpty()) {
                    _nodes.value = cloudNodes
                    val currentKey = _selectedNodeKey.value
                    val chosen = cloudNodes.firstOrNull { it.deviceKey == currentKey }
                        ?: cloudNodes.firstOrNull { it.isOnline }
                        ?: cloudNodes.firstOrNull()
                    if (chosen != null) {
                        _selectedNodeKey.value = chosen.deviceKey
                        if (!lanOk) {
                            _projects.value = chosen.projectsJson.orEmpty()
                            _providers.value = chosen.providersJson.orEmpty()
                            _quotas.value = chosen.quotaSnapshotJson
                        }
                    }
                }
                if (!lanOk) {
                    _missions.value = cloudMissions
                } else if (cloudMissions.isNotEmpty()) {
                    val daemonIds = _missions.value.map { it.id }.toSet()
                    val merged = _missions.value + cloudMissions.filter { it.id !in daemonIds }
                    _missions.value = merged
                }
            }.onFailure { err ->
                if (!lanOk) {
                    _lastError.value = err.message ?: "Unable to reach Positron Cloud."
                }
            }

            if (_selectedProjectSlug.value == null || _projects.value.none { it.slug == _selectedProjectSlug.value }) {
                _selectedProjectSlug.value = _projects.value.firstOrNull()?.slug
            }
            if (_selectedMissionId.value == null && _missions.value.isNotEmpty()) {
                _selectedMissionId.value = _missions.value.firstOrNull()?.id
            }

            lastRefreshMs = System.currentTimeMillis()
            persistCache()
        } finally {
            _isRefreshing.value = false
        }
    }

    private suspend fun tryRefreshLan(settings: AppSettings): Boolean {
        val url = settings.positronDaemonUrl.trim()
        val token = settings.positronDaemonToken.trim()
        if (url.isEmpty() || token.isEmpty()) return false
        return runCatching {
            val health = remoteService.fetchHealth(url, token)
            if (!health.nodeKey.isNullOrBlank() && _selectedNodeKey.value.isNullOrBlank()) {
                _selectedNodeKey.value = health.nodeKey
            }
            val projs = remoteService.fetchProjects(url, token)
            val provs = remoteService.fetchProviders(url, token)
            val quotaSnap = remoteService.fetchQuotas(url, token, refresh = false)
            val list = remoteService.listDaemonMissions(url, token, limit = 50)
            _projects.value = projs
            _providers.value = provs
            _quotas.value = quotaSnap
            _missions.value = list
            true
        }.getOrDefault(false)
    }

    suspend fun refreshQuotas(force: Boolean = true) {
        val s = settingsRepository.settings.value
        val url = s.positronDaemonUrl.trim()
        val token = s.positronDaemonToken.trim()
        if (_lanConnected.value && url.isNotEmpty() && token.isNotEmpty()) {
            runCatching {
                val snap = remoteService.fetchQuotas(url, token, refresh = force)
                _quotas.value = snap
                persistCache()
                _lastNotice.value = "Quotas refreshed from daemon."
            }.onFailure { err ->
                _lastError.value = err.message ?: "Quota refresh failed."
            }
        } else {
            refresh(force = true)
        }
    }

    suspend fun dispatchMission(prompt: String): Boolean {
        val trimmed = prompt.trim()
        if (trimmed.isEmpty()) return false
        val projectSlug = _selectedProjectSlug.value
            ?: _projects.value.firstOrNull()?.slug
            ?: run {
                _lastError.value = "Select a project first."
                return false
            }

        _isDispatching.value = true
        _lastError.value = null
        return try {
            val s = settingsRepository.settings.value
            val url = s.positronDaemonUrl.trim()
            val token = s.positronDaemonToken.trim()

            if (_lanConnected.value && url.isNotEmpty() && token.isNotEmpty()) {
                val created = remoteService.createDaemonMission(
                    baseUrl = url,
                    token = token,
                    payload = PositronCreateMissionRequest(
                        projectSlug = projectSlug,
                        provider = _selectedProvider.value,
                        model = _selectedModel.value.ifBlank { null },
                        mode = _selectedMode.value,
                        useWorktree = _useWorktree.value && _selectedMode.value != PositronExecutionMode.PLAN,
                        prompt = trimmed,
                        sourceDeviceKey = localDeviceKey,
                        sourceDeviceName = localDeviceName
                    )
                )
                _missions.value = listOf(created) + _missions.value.filterNot { it.id == created.id }
                _selectedMissionId.value = created.id
                openStream(created.id)
                _lastNotice.value = "Dispatched over LAN to $projectSlug"
            } else {
                val targetKey = _selectedNodeKey.value
                    ?: _nodes.value.firstOrNull { it.isOnline }?.deviceKey
                    ?: _nodes.value.firstOrNull()?.deviceKey
                    ?: error("No Positron node online. Start daemon on your Mac or Windows PC.")

                val missionId = remoteService.dispatchCloudMission(
                    targetNodeKey = targetKey,
                    sourceDeviceKey = localDeviceKey,
                    sourceDeviceName = localDeviceName,
                    projectSlug = projectSlug,
                    provider = _selectedProvider.value,
                    model = _selectedModel.value.ifBlank { null },
                    mode = _selectedMode.value,
                    prompt = trimmed
                )
                val optimistic = PositronMission(
                    id = missionId,
                    projectSlug = projectSlug,
                    provider = _selectedProvider.value,
                    model = _selectedModel.value.ifBlank { null },
                    mode = _selectedMode.value,
                    promptText = trimmed,
                    sourceDeviceKey = localDeviceKey,
                    sourceDeviceName = localDeviceName,
                    status = PositronMissionStatus.QUEUED
                )
                _missions.value = listOf(optimistic) + _missions.value.filterNot { it.id == missionId }
                _selectedMissionId.value = missionId
                _lastNotice.value = "Queued via Orbit Cloud → $projectSlug"
            }
            persistCache()
            true
        } catch (e: Exception) {
            _lastError.value = e.message ?: "Failed to dispatch mission."
            false
        } finally {
            _isDispatching.value = false
        }
    }

    suspend fun sendFollowUp(missionId: String, prompt: String): Boolean {
        val trimmed = prompt.trim()
        if (trimmed.isEmpty()) return false
        val s = settingsRepository.settings.value
        val url = s.positronDaemonUrl.trim()
        val token = s.positronDaemonToken.trim()
        if (!_lanConnected.value || url.isEmpty() || token.isEmpty()) {
            _lastError.value = "Follow-up requires LAN daemon connection."
            return false
        }
        _isDispatching.value = true
        _lastError.value = null
        return try {
            val updated = remoteService.sendFollowUp(url, token, missionId, trimmed)
            _missions.value = _missions.value.map { if (it.id == updated.id) updated else it }
            _selectedMissionId.value = updated.id
            openStream(updated.id)
            _lastNotice.value = "Follow-up sent."
            persistCache()
            true
        } catch (e: Exception) {
            _lastError.value = e.message ?: "Follow-up failed."
            false
        } finally {
            _isDispatching.value = false
        }
    }

    suspend fun approveOrDeny(mission: PositronMission, approved: Boolean, decisionOverride: String? = null) {
        val reqId = mission.pendingApproval?.requestId ?: return
        val decision = decisionOverride ?: if (approved) "allow" else "deny"
        val isAllow = decision == "allow" || decision == "allow_session"
        _lastError.value = null
        runCatching {
            val s = settingsRepository.settings.value
            val url = s.positronDaemonUrl.trim()
            val token = s.positronDaemonToken.trim()
            if (_lanConnected.value && url.isNotEmpty() && token.isNotEmpty()) {
                remoteService.submitDaemonApproval(
                    baseUrl = url,
                    token = token,
                    missionId = mission.id,
                    decision = PositronApprovalDecision(requestId = reqId, decision = decision)
                )
            } else {
                remoteService.submitCloudApprovalDecision(
                    missionId = mission.id,
                    requestId = reqId,
                    approved = isAllow,
                    decisionOverride = decision
                )
            }
            _missions.value = _missions.value.map {
                if (it.id == mission.id) {
                    it.copy(
                        pendingApproval = null,
                        status = if (isAllow) PositronMissionStatus.RUNNING else PositronMissionStatus.CANCELLED
                    )
                } else it
            }
            _lastNotice.value = when (decision) {
                "allow_session" -> "Allowed for session."
                "allow" -> "Approved."
                else -> "Denied."
            }
            persistCache()
        }.onFailure { err ->
            _lastError.value = err.message ?: "Approval submission failed."
        }
    }

    suspend fun cancelMission(mission: PositronMission) {
        _lastError.value = null
        runCatching {
            val s = settingsRepository.settings.value
            val url = s.positronDaemonUrl.trim()
            val token = s.positronDaemonToken.trim()
            if (_lanConnected.value && url.isNotEmpty() && token.isNotEmpty()) {
                remoteService.cancelDaemonMission(url, token, mission.id)
            } else {
                remoteService.cancelCloudMission(mission.id)
            }
            _missions.value = _missions.value.map {
                if (it.id == mission.id) it.copy(status = PositronMissionStatus.CANCELLED, pendingApproval = null)
                else it
            }
            _lastNotice.value = "Mission cancelled."
            persistCache()
        }.onFailure { err ->
            _lastError.value = err.message ?: "Cancel failed."
        }
    }

    suspend fun loadDiff(missionId: String) {
        val s = settingsRepository.settings.value
        val url = s.positronDaemonUrl.trim()
        val token = s.positronDaemonToken.trim()
        if (!_lanConnected.value || url.isEmpty() || token.isEmpty()) {
            _lastNotice.value = "Connect via LAN daemon to inspect full git diff."
            return
        }
        runCatching {
            _activeDiff.value = remoteService.fetchDiff(url, token, missionId)
        }.onFailure { err ->
            _lastError.value = err.message ?: "Failed to load diff."
        }
    }

    suspend fun mergeMissionWorktree(missionId: String) {
        val s = settingsRepository.settings.value
        val url = s.positronDaemonUrl.trim()
        val token = s.positronDaemonToken.trim()
        if (!_lanConnected.value || url.isEmpty() || token.isEmpty()) return
        runCatching {
            remoteService.mergeWorktree(url, token, missionId)
            _lastNotice.value = "Worktree merged cleanly."
            _activeDiff.value = null
        }.onFailure { err ->
            _lastError.value = err.message ?: "Merge failed."
        }
    }

    suspend fun discardMissionWorktree(missionId: String) {
        val s = settingsRepository.settings.value
        val url = s.positronDaemonUrl.trim()
        val token = s.positronDaemonToken.trim()
        if (!_lanConnected.value || url.isEmpty() || token.isEmpty()) return
        runCatching {
            remoteService.discardWorktree(url, token, missionId)
            _lastNotice.value = "Worktree discarded."
            _activeDiff.value = null
        }.onFailure { err ->
            _lastError.value = err.message ?: "Discard failed."
        }
    }

    suspend fun addProject(path: String, displayName: String? = null): Boolean {
        val s = settingsRepository.settings.value
        val url = s.positronDaemonUrl.trim()
        val token = s.positronDaemonToken.trim()
        if (url.isEmpty() || token.isEmpty()) {
            _lastError.value = "Pair LAN daemon to register projects."
            return false
        }
        return runCatching {
            val added = remoteService.addProject(url, token, path.trim(), displayName?.trim()?.ifBlank { null })
            _projects.value = (_projects.value.filterNot { it.slug == added.slug } + added).sortedBy { it.displayName }
            _selectedProjectSlug.value = added.slug
            _lastNotice.value = "Added project ${added.displayName}"
            persistCache()
            true
        }.getOrElse { err ->
            _lastError.value = err.message ?: "Failed to add project."
            false
        }
    }

    suspend fun createProject(name: String): Boolean {
        val s = settingsRepository.settings.value
        val url = s.positronDaemonUrl.trim()
        val token = s.positronDaemonToken.trim()
        if (url.isEmpty() || token.isEmpty()) {
            _lastError.value = "Pair LAN daemon to create projects."
            return false
        }
        return runCatching {
            val created = remoteService.createProject(url, token, name.trim())
            _projects.value = (_projects.value.filterNot { it.slug == created.slug } + created).sortedBy { it.displayName }
            _selectedProjectSlug.value = created.slug
            _lastNotice.value = "Created project ${created.displayName}"
            persistCache()
            true
        }.getOrElse { err ->
            _lastError.value = err.message ?: "Failed to create project."
            false
        }
    }

    fun applyPairingUri(uri: Uri): Boolean {
        val host = uri.getQueryParameter("host")?.trim().orEmpty()
        val port = uri.getQueryParameter("port")?.trim().orEmpty().ifBlank { "19850" }
        val urlParam = uri.getQueryParameter("url")?.trim().orEmpty()
        val token = uri.getQueryParameter("token")?.trim().orEmpty()
        val resolvedUrl = when {
            urlParam.isNotBlank() -> urlParam
            host.isNotBlank() -> "http://$host:$port"
            else -> ""
        }
        if (resolvedUrl.isBlank() || token.isBlank()) return false
        scope.launch {
            settingsRepository.updateSettings {
                it.copy(
                    positronEnabled = true,
                    positronDaemonUrl = resolvedUrl,
                    positronDaemonToken = token
                )
            }
            refresh(force = true)
        }
        _lastNotice.value = "Paired with $resolvedUrl"
        return true
    }

    fun testAndSaveDaemon(url: String, token: String) {
        val cleanUrl = url.trim().trimEnd('/')
        val cleanToken = token.trim()
        scope.launch {
            settingsRepository.updateSettings {
                it.copy(
                    positronDaemonUrl = cleanUrl,
                    positronDaemonToken = cleanToken
                )
            }
            refresh(force = true)
            if (_lanConnected.value) {
                _lastNotice.value = "LAN Fast Lane connected ($cleanUrl)"
            }
        }
    }

    fun closeStream() {
        runCatching { closeActiveStream?.invoke() }
        closeActiveStream = null
        _liveStreamLines.value = emptyList()
    }

    private fun openStream(missionId: String) {
        closeStream()
        val s = settingsRepository.settings.value
        val url = s.positronDaemonUrl.trim()
        val token = s.positronDaemonToken.trim()
        if (url.isEmpty() || token.isEmpty()) return

        closeActiveStream = runCatching {
            remoteService.openMissionStream(
                baseUrl = url,
                token = token,
                missionId = missionId,
                onMessage = { text ->
                    val line = parseStreamLine(text) ?: return@openMissionStream
                    _liveStreamLines.value = (_liveStreamLines.value + line).takeLast(120)
                }
            )
        }.getOrNull()
    }

    private fun parseStreamLine(raw: String): String? {
        return runCatching {
            val obj = json.parseToJsonElement(raw).jsonObject
            val type = obj["type"]?.jsonPrimitive?.content ?: return null
            val payload = obj["payload"]?.jsonObject
            when (type) {
                "assistant_delta", "message_delta" -> payload?.get("text")?.jsonPrimitive?.content
                "tool_call" -> {
                    val title = payload?.get("title")?.jsonPrimitive?.content ?: "Tool call"
                    "⚙ $title"
                }
                "approval_requested" -> "✋ Approval requested"
                "status_changed" -> {
                    val st = payload?.get("status")?.jsonPrimitive?.content ?: return null
                    "• Status: $st"
                }
                "error" -> payload?.get("message")?.jsonPrimitive?.content?.let { "⚠ $it" }
                else -> null
            }
        }.getOrNull()
    }

    private fun hydrateFromCache() {
        val raw = prefs.getString(KEY_CACHE, null) ?: return
        runCatching {
            val snap = json.decodeFromString<PositronCachedSnapshot>(raw)
            _nodes.value = snap.nodes
            _projects.value = snap.projects
            _providers.value = snap.providers
            _quotas.value = snap.quotas
            _missions.value = snap.missions
            _selectedNodeKey.value = snap.nodes.firstOrNull { it.isOnline }?.deviceKey
                ?: snap.nodes.firstOrNull()?.deviceKey
            _selectedProjectSlug.value = snap.projects.firstOrNull()?.slug
            _selectedMissionId.value = snap.missions.firstOrNull()?.id
        }
    }

    private fun persistCache() {
        runCatching {
            val snap = PositronCachedSnapshot(
                nodes = _nodes.value,
                projects = _projects.value,
                providers = _providers.value,
                quotas = _quotas.value,
                missions = _missions.value.take(25),
                updatedAtMs = System.currentTimeMillis()
            )
            prefs.edit().putString(KEY_CACHE, json.encodeToString(snap)).apply()
        }
    }

    companion object {
        private const val PREFS_NAME = "positron_cache_v1"
        private const val KEY_DEVICE_KEY = "positron_device_key"
        private const val KEY_CACHE = "positron_snapshot_json"
        private const val REFRESH_TTL_MS = 15_000L
    }
}
