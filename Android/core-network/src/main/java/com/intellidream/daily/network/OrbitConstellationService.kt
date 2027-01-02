package com.intellidream.daily.network

import android.content.Context
import android.net.Uri
import android.os.Build
import android.provider.OpenableColumns
import com.intellidream.daily.model.OrbitActivityState
import com.intellidream.daily.model.OrbitAiOffloadResult
import com.intellidream.daily.model.OrbitBatteryGuardianEvent
import com.intellidream.daily.model.OrbitBatteryGuardianState
import com.intellidream.daily.model.OrbitBatteryState
import com.intellidream.daily.model.OrbitCameraShareControlRequest
import com.intellidream.daily.model.OrbitCameraShareInvite
import com.intellidream.daily.model.OrbitCameraShareSenderEvent
import com.intellidream.daily.model.OrbitCameraShutterRequest
import com.intellidream.daily.model.OrbitCameraStreamSession
import com.intellidream.daily.model.OrbitCommandAck
import com.intellidream.daily.model.OrbitConstellationDevice
import com.intellidream.daily.model.OrbitConstellationEngine
import com.intellidream.daily.model.OrbitDeviceCapabilities
import com.intellidream.daily.model.OrbitDeviceFormFactor
import com.intellidream.daily.model.OrbitDevicePlatform
import com.intellidream.daily.model.OrbitDeviceRecord
import com.intellidream.daily.model.OrbitDropItem
import com.intellidream.daily.model.OrbitDropType
import com.intellidream.daily.model.OrbitFindRingAlert
import com.intellidream.daily.model.OrbitHandoffContext
import com.intellidream.daily.model.OrbitNowPlaying
import com.intellidream.daily.model.OrbitPresencePayload
import com.intellidream.daily.model.OrbitRemoteAction
import com.intellidream.daily.model.OrbitRemoteCommand
import com.intellidream.daily.model.OrbitSyncedBreathingSession
import io.github.jan.supabase.auth.auth
import io.github.jan.supabase.postgrest.postgrest
import io.github.jan.supabase.postgrest.query.Order
import io.github.jan.supabase.realtime.PostgresAction
import io.github.jan.supabase.realtime.RealtimeChannel
import io.github.jan.supabase.realtime.broadcast
import io.github.jan.supabase.realtime.broadcastFlow
import io.github.jan.supabase.realtime.channel
import io.github.jan.supabase.realtime.postgresChangeFlow
import io.github.jan.supabase.realtime.realtime
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.async
import kotlinx.coroutines.coroutineScope
import kotlinx.coroutines.delay
import kotlinx.coroutines.isActive
import java.util.Locale
import java.util.concurrent.ConcurrentHashMap
import java.util.concurrent.atomic.AtomicInteger
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import okhttp3.MediaType
import okhttp3.MediaType.Companion.toMediaType
import okhttp3.OkHttpClient
import okhttp3.Request
import okhttp3.RequestBody
import okhttp3.RequestBody.Companion.toRequestBody
import okio.BufferedSink
import kotlinx.serialization.SerialName
import kotlinx.serialization.Serializable
import kotlinx.serialization.encodeToString
import kotlinx.serialization.json.Json
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.decodeFromJsonElement
import kotlinx.serialization.json.encodeToJsonElement
import kotlinx.serialization.json.jsonObject
import java.io.BufferedOutputStream
import java.io.File
import java.io.FileOutputStream
import java.time.Instant
import java.util.UUID

class OrbitConstellationService(
    private val context: Context,
    private val clientManager: SupabaseClientManager = SupabaseClientManager
) {
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.IO)
    private val json = Json {
        ignoreUnknownKeys = true
        encodeDefaults = true
        isLenient = true
    }

    private val prefs by lazy {
        context.getSharedPreferences("orbit_constellation_prefs", Context.MODE_PRIVATE)
    }

    val localDeviceKey: String by lazy {
        val existing = prefs.getString("device_key_v1", null)
        if (!existing.isNullOrBlank()) {
            existing
        } else {
            val fresh = "orbit-${UUID.randomUUID().toString().lowercase()}"
            prefs.edit().putString("device_key_v1", fresh).apply()
            fresh
        }
    }

    private var localDisplayName: String = "${Build.MANUFACTURER} ${Build.MODEL}".trim()
    private var localFormFactor: OrbitDeviceFormFactor = OrbitDeviceFormFactor.PHONE
    private var localCapabilities = OrbitDeviceCapabilities(
        canBeam = true,
        canClipboard = true,
        canScreenDirector = true,
        canLoreenVeil = true,
        canVolume = true,
        canLock = false,
        canFindRing = true,
        canMedia = true,
        canSlides = false,
        canAiOffload = false,
        canCameraShutter = true,
        canTorch = true,
        canNudge = true,
        canShortcuts = false
    )

    private var localState: OrbitActivityState = OrbitActivityState.ACTIVE
    private var localBatteryPct: Int? = null
    private var localBatteryState: OrbitBatteryState = OrbitBatteryState.UNKNOWN
    private var localActiveModule: String = "dashboard"
    private var localHandoff: OrbitHandoffContext? = null
    private var localNowPlaying: OrbitNowPlaying? = null
    private var localLoreenVeil: Boolean = false
    private var localVolumePct: Int? = null
    private var localIsMuted: Boolean? = null
    private var localTorchOn: Boolean? = null
    private var localLastInteractionMs: Long = System.currentTimeMillis()

    private val _devices = MutableStateFlow<List<OrbitConstellationDevice>>(emptyList())
    val devices: StateFlow<List<OrbitConstellationDevice>> = _devices.asStateFlow()

    private val _incomingDrops = MutableStateFlow<List<OrbitDropItem>>(emptyList())
    val incomingDrops: StateFlow<List<OrbitDropItem>> = _incomingDrops.asStateFlow()

    private val _activeHandoffCandidate = MutableStateFlow<OrbitConstellationDevice?>(null)
    val activeHandoffCandidate: StateFlow<OrbitConstellationDevice?> = _activeHandoffCandidate.asStateFlow()

    private val _isConnected = MutableStateFlow(false)
    val isConnected: StateFlow<Boolean> = _isConnected.asStateFlow()

    private val _lastAckToast = MutableStateFlow<String?>(null)
    val lastAckToast: StateFlow<String?> = _lastAckToast.asStateFlow()

    private val _lastStatusIsError = MutableStateFlow(false)
    val lastStatusIsError: StateFlow<Boolean> = _lastStatusIsError.asStateFlow()

    private val _activeFindRingAlert = MutableStateFlow<OrbitFindRingAlert?>(null)
    val activeFindRingAlert: StateFlow<OrbitFindRingAlert?> = _activeFindRingAlert.asStateFlow()

    private val _activeBreathingSession = MutableStateFlow<OrbitSyncedBreathingSession?>(null)
    val activeBreathingSession: StateFlow<OrbitSyncedBreathingSession?> = _activeBreathingSession.asStateFlow()

    private val _lastAiOffloadResult = MutableStateFlow<OrbitAiOffloadResult?>(null)
    val lastAiOffloadResult: StateFlow<OrbitAiOffloadResult?> = _lastAiOffloadResult.asStateFlow()

    private val _isAiOffloadPending = MutableStateFlow(false)
    val isAiOffloadPending: StateFlow<Boolean> = _isAiOffloadPending.asStateFlow()

    private val _pendingCameraRequest = MutableStateFlow<OrbitCameraShutterRequest?>(null)
    val pendingCameraRequest: StateFlow<OrbitCameraShutterRequest?> = _pendingCameraRequest.asStateFlow()

    private val _lanFastLaneEnabled = MutableStateFlow(prefs.getBoolean("lan_fast_lane_enabled_v1", false))
    val lanFastLaneEnabled: StateFlow<Boolean> = _lanFastLaneEnabled.asStateFlow()

    private val _dismissedHandoffKey = MutableStateFlow<String?>(null)
    val dismissedHandoffKey: StateFlow<String?> = _dismissedHandoffKey.asStateFlow()

    private val _downloadingDropIds = MutableStateFlow<Set<String>>(emptySet())
    val downloadingDropIds: StateFlow<Set<String>> = _downloadingDropIds.asStateFlow()

    private val _isUploadingFile = MutableStateFlow(false)
    val isUploadingFile: StateFlow<Boolean> = _isUploadingFile.asStateFlow()

    private val _pendingCameraInvite = MutableStateFlow<OrbitCameraShareInvite?>(null)
    val pendingCameraInvite: StateFlow<OrbitCameraShareInvite?> = _pendingCameraInvite.asStateFlow()

    private val _activeIncomingCameras = MutableStateFlow<List<OrbitCameraStreamSession>>(emptyList())
    val activeIncomingCameras: StateFlow<List<OrbitCameraStreamSession>> = _activeIncomingCameras.asStateFlow()

    private val _isMultiCamDirectorPresented = MutableStateFlow(false)
    val isMultiCamDirectorPresented: StateFlow<Boolean> = _isMultiCamDirectorPresented.asStateFlow()

    private val _activeOutgoingCameraSessionId = MutableStateFlow<String?>(null)
    val activeOutgoingCameraSessionId: StateFlow<String?> = _activeOutgoingCameraSessionId.asStateFlow()

    private val _outgoingCameraTargetKey = MutableStateFlow<String?>(null)
    val outgoingCameraTargetKey: StateFlow<String?> = _outgoingCameraTargetKey.asStateFlow()

    private val _outgoingCameraViewers = MutableStateFlow<Set<String>>(emptySet())
    val outgoingCameraViewers: StateFlow<Set<String>> = _outgoingCameraViewers.asStateFlow()

    private val _incomingCameraControl = MutableStateFlow<OrbitCameraShareControlRequest?>(null)
    val incomingCameraControl: StateFlow<OrbitCameraShareControlRequest?> = _incomingCameraControl.asStateFlow()

    private val _latestCameraSenderEvent = MutableStateFlow<OrbitCameraShareSenderEvent?>(null)
    val latestCameraSenderEvent: StateFlow<OrbitCameraShareSenderEvent?> = _latestCameraSenderEvent.asStateFlow()

    private val lanFastLane = OrbitLanFastLaneManager(context).apply {
        onIncomingMessage = { event, payloadJson ->
            val obj = runCatching { json.parseToJsonElement(payloadJson).jsonObject }.getOrNull()
            if (obj != null) {
                scope.launch {
                    if (event == "cmd") {
                        handleIncomingBroadcastCommand(obj)
                    } else if (event == "ack") {
                        handleIncomingAck(obj)
                    }
                }
            }
        }
    }
    val lanPeerCount: StateFlow<Int> = lanFastLane.peerCount

    var onLoreenVeilCommand: (suspend (Boolean) -> Boolean)? = null
    var onPrismBeamCommand: (suspend (url: String, title: String?) -> Unit)? = null
    var onScreenDirectorCommand: (suspend (module: String) -> Unit)? = null
    var onFindPingReceived: ((OrbitFindRingAlert) -> Unit)? = null
    var onFindRingStopped: (() -> Unit)? = null
    var onVolumeCommand: ((level: Int?, delta: Int?, muted: String?) -> Pair<Boolean, String>)? = null
    var onReadVolumeState: (() -> Pair<Int?, Boolean?>)? = null
    var onReadNowPlaying: (() -> OrbitNowPlaying?)? = null
    var onMediaCommand: ((op: String) -> Pair<Boolean, String>)? = null
    var onTorchCommand: ((mode: String) -> Triple<Boolean, Boolean, String>)? = null
    var onReadTorchState: (() -> Boolean?)? = null
    var onHapticNudgeCommand: ((sourceName: String, label: String) -> Unit)? = null
    var onDropNotification: ((OrbitDropItem) -> Unit)? = null
    @Volatile var onIncomingCameraFrame: ((sessionId: String, jpegBytes: ByteArray) -> Unit)? = null
    var onCameraSessionRemoved: ((sessionId: String) -> Unit)? = null
    var onCameraInviteNotification: ((OrbitCameraShareInvite) -> Unit)? = null

    @Volatile private var lanAutoEnabledForCameraShare = false
    private var autoLanReleaseJob: Job? = null
    @Volatile private var outgoingCameraToken: String? = null
    private val incomingCameraConnectJobs = ConcurrentHashMap<String, Job>()
    private val incomingCameraStreamJobs = ConcurrentHashMap<String, Job>()
    private val incomingFrameCounts = ConcurrentHashMap<String, AtomicInteger>()
    private var incomingFpsJob: Job? = null

    private var realtimeChannel: RealtimeChannel? = null
    private var dropsChannel: RealtimeChannel? = null
    private val channelJobs = mutableListOf<Job>()
    private var presencePublishJob: Job? = null
    private var activeUserId: String? = null

    private val livePresences = mutableMapOf<String, OrbitPresencePayload>()
    private var dbRecords: List<OrbitDeviceRecord> = emptyList()
    private val processedCmdOrder = ArrayDeque<String>()
    private val processedCmdSet = mutableSetOf<String>()
    private val notifiedDropOrder = ArrayDeque<String>()
    private val notifiedDropSet = mutableSetOf<String>()
    private val hostedFileTokensByDropId = mutableMapOf<String, String>()

    private var lastDbUpsertMs: Long = 0L
    private var lastDbSig: String = ""
    private var lastPublishedSig: String = ""
    private var lastPublishedMs: Long = 0L
    private var localDropPushGuardUntilMs: Long = 0L
    private var dropsRefetchJob: Job? = null
    private var toastDismissJob: Job? = null

    private var localPushProvider: String = prefs.getString("push_provider_v1", "none") ?: "none"
    private var localPushToken: String? = prefs.getString("push_token_v1", null)
    private var guardianState = OrbitBatteryGuardianState()
    private val httpClient by lazy { OkHttpClient() }

    suspend fun registerPushToken(token: String) {
        val cleaned = token.trim()
        if (cleaned.isEmpty()) return
        localPushProvider = "fcm"
        localPushToken = cleaned
        prefs.edit()
            .putString("push_provider_v1", "fcm")
            .putString("push_token_v1", cleaned)
            .apply()
        val uid = activeUserId ?: clientManager.client.auth.currentUserOrNull()?.id?.lowercase() ?: return
        upsertLocalDeviceRecord(userId = uid, force = true)
    }

    fun configure(displayName: String, formFactor: OrbitDeviceFormFactor) {
        localDisplayName = displayName.ifBlank { "Android" }
        localFormFactor = formFactor
        rebuildMergedDevices()
    }

    suspend fun start() {
        val ready = clientManager.ensureSessionReady()
        val userId = if (ready) clientManager.client.auth.currentUserOrNull()?.id?.lowercase() else null
        if (userId.isNullOrBlank()) return

        if (realtimeChannel != null && activeUserId == userId) {
            publishPresenceNow()
            return
        }

        stop(clearCameraAndLan = false)
        activeUserId = userId

        try {
            val channel = clientManager.client.channel("orbit_remote:$userId") {
                presence {
                    key = localDeviceKey
                }
            }

            val presenceFlow = channel.presenceChangeFlow()
            val cmdFlow = channel.broadcastFlow<JsonObject>(event = "cmd")
            val ackFlow = channel.broadcastFlow<JsonObject>(event = "ack")

            channelJobs += scope.launch {
                presenceFlow.collect { action ->
                    val joins = action.joins.values.mapNotNull { p ->
                        runCatching { json.decodeFromJsonElement<OrbitPresencePayload>(p.state) }.getOrNull()
                    }
                    val leaves = action.leaves.values.mapNotNull { p ->
                        runCatching { json.decodeFromJsonElement<OrbitPresencePayload>(p.state) }.getOrNull()
                    }
                    val updated = OrbitConstellationEngine.applyPresenceDiff(
                        current = livePresences,
                        joins = joins,
                        leaves = leaves,
                        localDeviceKey = localDeviceKey
                    )
                    livePresences.clear()
                    livePresences.putAll(updated)
                    livePresences[localDeviceKey] = buildPresencePayload()
                    rebuildMergedDevices()
                }
            }

            channelJobs += scope.launch {
                cmdFlow.collect { raw ->
                    handleIncomingBroadcastCommand(raw)
                }
            }

            channelJobs += scope.launch {
                ackFlow.collect { raw ->
                    handleIncomingAck(raw)
                }
            }

            channel.subscribe(blockUntilSubscribed = true)
            realtimeChannel = channel
            _isConnected.value = true

            publishPresenceNow()
            upsertLocalDeviceRecord(userId = userId, force = true)
            fetchDurableFleetAndDrops(userId)
            setupDropsRealtime(userId)
            if (_lanFastLaneEnabled.value && !lanFastLane.isRunning) {
                lanFastLane.start(userId, localDeviceKey, OrbitDevicePlatform.ANDROID.wireValue)
            }
        } catch (e: Exception) {
            _isConnected.value = false
            android.util.Log.w("OrbitConstellation", "Start failed: ${e.message}")
        }
    }

    suspend fun stop() {
        stop(clearCameraAndLan = true)
    }

    private suspend fun stop(clearCameraAndLan: Boolean) {
        presencePublishJob?.cancel()
        presencePublishJob = null
        dropsRefetchJob?.cancel()
        dropsRefetchJob = null
        toastDismissJob?.cancel()
        toastDismissJob = null
        channelJobs.forEach { it.cancel() }
        channelJobs.clear()

        realtimeChannel?.let { ch ->
            runCatching { ch.untrack() }
            runCatching { clientManager.client.realtime.removeChannel(ch) }
        }
        realtimeChannel = null

        dropsChannel?.let { ch ->
            runCatching { clientManager.client.realtime.removeChannel(ch) }
        }
        dropsChannel = null
        if (clearCameraAndLan) {
            cleanupAllCameraShareStateOnStop()
            lanFastLane.stop()
        }
        _isConnected.value = false
    }

    fun updateLocalState(
        state: OrbitActivityState? = null,
        batteryPct: Int? = null,
        batteryState: OrbitBatteryState? = null,
        activeModule: String? = null,
        handoff: OrbitHandoffContext? = null,
        clearHandoff: Boolean = false,
        nowPlaying: OrbitNowPlaying? = null,
        updateNowPlaying: Boolean = false,
        loreenVeil: Boolean? = null,
        volumePct: Int? = null,
        isMuted: Boolean? = null,
        torchOn: Boolean? = null,
        interactionOccurred: Boolean = false
    ) {
        if (state != null) localState = state
        if (batteryPct != null) localBatteryPct = batteryPct.coerceIn(0, 100)
        if (batteryState != null) localBatteryState = batteryState
        if (activeModule != null) localActiveModule = activeModule
        if (clearHandoff) {
            localHandoff = null
        } else if (handoff != null) {
            localHandoff = handoff
        }
        if (loreenVeil != null) localLoreenVeil = loreenVeil
        if (updateNowPlaying) localNowPlaying = nowPlaying
        if (volumePct != null) localVolumePct = volumePct.coerceIn(0, 100)
        if (isMuted != null) localIsMuted = isMuted
        if (torchOn != null) localTorchOn = torchOn
        if (interactionOccurred) localLastInteractionMs = System.currentTimeMillis()

        val payload = buildPresencePayload()
        livePresences[localDeviceKey] = payload
        rebuildMergedDevices()

        if (!_isConnected.value) return
        val sig = presenceSignature(payload)
        val nowMs = System.currentTimeMillis()
        val shouldHeartbeat = interactionOccurred && (nowMs - lastPublishedMs) >= 60_000L
        val needsDbHeartbeat = localState != OrbitActivityState.OFFLINE && (nowMs - lastDbUpsertMs) >= 240_000L
        if (sig != lastPublishedSig || shouldHeartbeat || needsDbHeartbeat) {
            presencePublishJob?.cancel()
            presencePublishJob = scope.launch {
                delay(1500L)
                publishPresenceNow()
                activeUserId?.let { upsertLocalDeviceRecord(it, force = false) }
            }
        }
    }

    fun reportLocalNotice(message: String, isError: Boolean = false) {
        _lastStatusIsError.value = isError
        _lastAckToast.value = message
        toastDismissJob?.cancel()
        toastDismissJob = scope.launch {
            delay(5_000L)
            if (_lastAckToast.value == message) {
                _lastAckToast.value = null
                _lastStatusIsError.value = false
            }
        }
    }

    suspend fun refreshFleetAndDrops() {
        val uid = activeUserId ?: clientManager.client.auth.currentUserOrNull()?.id?.lowercase() ?: return
        fetchDurableFleetAndDrops(uid)
    }

    suspend fun broadcastLoreenVeilAll(enabled: Boolean) {
        onLoreenVeilCommand?.invoke(enabled)
        updateLocalState(loreenVeil = enabled, interactionOccurred = true)

        val cmd = OrbitRemoteCommand(
            cmdId = UUID.randomUUID().toString().lowercase(),
            sourceDeviceKey = localDeviceKey,
            sourceDeviceName = localDisplayName,
            targetDeviceKey = "all",
            action = OrbitRemoteAction.LOREEN_VEIL_SET,
            payload = mapOf("enabled" to enabled.toString()),
            issuedAtMs = System.currentTimeMillis(),
            ttlMs = 30_000L
        )
        reportLocalNotice(if (enabled) "Loreen Veil sent to fleet" else "Loreen Veil lifted across fleet")
        if (!_isConnected.value) start()
        sendBroadcastCommand(cmd)
    }

    suspend fun toggleLoreenVeilOnDevice(targetDeviceKey: String, enabled: Boolean) {
        val cmd = OrbitRemoteCommand(
            cmdId = UUID.randomUUID().toString().lowercase(),
            sourceDeviceKey = localDeviceKey,
            sourceDeviceName = localDisplayName,
            targetDeviceKey = targetDeviceKey,
            action = OrbitRemoteAction.LOREEN_VEIL_SET,
            payload = mapOf("enabled" to enabled.toString()),
            issuedAtMs = System.currentTimeMillis(),
            ttlMs = 30_000L
        )
        reportLocalNotice("${if (enabled) "Veil" else "Unveil"} sent → ${targetName(targetDeviceKey)}")
        if (!_isConnected.value) start()
        sendBroadcastCommand(cmd)
    }

    suspend fun beamPrism(url: String, title: String?, targetDeviceKey: String?) {
        val target = targetDeviceKey ?: "all"
        val dropId = UUID.randomUUID().toString().lowercase()
        val cmd = OrbitRemoteCommand(
            cmdId = UUID.randomUUID().toString().lowercase(),
            sourceDeviceKey = localDeviceKey,
            sourceDeviceName = localDisplayName,
            targetDeviceKey = target,
            action = OrbitRemoteAction.PRISM_BEAM,
            payload = mapOf("url" to url, "title" to (title ?: url), "drop_id" to dropId),
            issuedAtMs = System.currentTimeMillis(),
            ttlMs = 30_000L
        )
        val destLabel = destinationLabel(target)
        val onlineRemotes = onlineRemoteCount(targetDeviceKey)
        reportLocalNotice(
            if (onlineRemotes > 0) "Beamed \"${truncatedLabel(title ?: url)}\" → $destLabel"
            else "Saved to 24h Inbox · $destLabel offline (delivers on wake)"
        )
        localDropPushGuardUntilMs = System.currentTimeMillis() + 2500L
        if (!_isConnected.value) start()
        coroutineScope {
            val b = async { sendBroadcastCommand(cmd) }
            val d = async { insertDurableDrop(dropId, targetDeviceKey, OrbitDropType.PRISM_BEAM, title, url, null) }
            b.await()
            d.await()
        }
    }

    suspend fun sendDrop(
        text: String?,
        url: String? = null,
        title: String? = null,
        type: OrbitDropType = OrbitDropType.CLIPBOARD_TEXT,
        targetDeviceKey: String? = null
    ) {
        val target = targetDeviceKey ?: "all"
        val dropId = UUID.randomUUID().toString().lowercase()
        val genericTitles = setOf("Quick Drop", "Shared Link", "Watch Link", "Watch Drop", "Clipboard Drop", "Clipboard", "Clipboard Link", "Clipboard Text")
        val normalizedTitle = title?.trim()?.takeIf { it.isNotEmpty() && !genericTitles.contains(it) }
        val payload = buildMap {
            put("drop_type", type.wireValue)
            put("drop_id", dropId)
            if (!text.isNullOrBlank()) put("text", text)
            if (!url.isNullOrBlank()) put("url", url)
            if (normalizedTitle != null) put("title", normalizedTitle)
        }
        val cmd = OrbitRemoteCommand(
            cmdId = UUID.randomUUID().toString().lowercase(),
            sourceDeviceKey = localDeviceKey,
            sourceDeviceName = localDisplayName,
            targetDeviceKey = target,
            action = OrbitRemoteAction.ORBIT_DROP,
            payload = payload,
            issuedAtMs = System.currentTimeMillis(),
            ttlMs = 30_000L
        )
        val previewItem = OrbitDropItem(
            id = dropId,
            userId = activeUserId ?: "",
            sourceDeviceKey = localDeviceKey,
            sourceDeviceName = localDisplayName,
            targetDeviceKey = if (target == "all") null else target,
            dropType = type,
            title = normalizedTitle,
            url = url,
            contentText = text
        )
        val destLabel = destinationLabel(target)
        val onlineRemotes = onlineRemoteCount(targetDeviceKey)
        reportLocalNotice(
            if (onlineRemotes > 0) "Dropped ${type.displayLabel} → $destLabel"
            else "Sent ${type.displayLabel} → $destLabel (Push + 24h Inbox)"
        )
        localDropPushGuardUntilMs = System.currentTimeMillis() + 2500L
        if (!_isConnected.value) start()
        val pushExtra = buildMap {
            put("drop_id", dropId)
            put("drop_type", type.wireValue)
            if (!text.isNullOrBlank()) put("text", text.take(400))
            if (!url.isNullOrBlank()) put("url", url)
            if (normalizedTitle != null) put("title", normalizedTitle)
        }
        coroutineScope {
            val b = async { sendBroadcastCommand(cmd) }
            val d = async { insertDurableDrop(dropId, targetDeviceKey, type, normalizedTitle, url, text) }
            val p = async {
                invokeRemoteDispatch(
                    action = "wake_drop",
                    targetDeviceKey = target,
                    title = previewItem.notificationTitle,
                    body = previewItem.notificationBody,
                    cmdId = dropId,
                    extra = pushExtra
                )
            }
            b.await()
            d.await()
            p.await()
        }
    }

    suspend fun sendFileDrop(uri: Uri, targetDeviceKey: String? = null) {
        val maxLanBytes = 250L * 1024L * 1024L
        val maxCloudBytes = 25L * 1024L * 1024L

        if (!targetDeviceKey.isNullOrBlank()) {
            val dev = _devices.value.firstOrNull { it.deviceKey == targetDeviceKey }
            if (dev?.platform == OrbitDevicePlatform.WATCHOS || dev?.platform == OrbitDevicePlatform.WEAROS) {
                reportLocalNotice("Watches only support Quick Note & URL drops", isError = true)
                return
            }
        }

        val resolver = context.contentResolver
        var fileName = "OrbitFile.bin"
        var fileSize = -1L
        runCatching {
            resolver.query(uri, null, null, null, null)?.use { cursor ->
                if (cursor.moveToFirst()) {
                    val nameIdx = cursor.getColumnIndex(OpenableColumns.DISPLAY_NAME)
                    val sizeIdx = cursor.getColumnIndex(OpenableColumns.SIZE)
                    if (nameIdx >= 0) fileName = cursor.getString(nameIdx) ?: fileName
                    if (sizeIdx >= 0 && !cursor.isNull(sizeIdx)) fileSize = cursor.getLong(sizeIdx)
                }
            }
        }
        if (fileSize <= 0L) {
            fileSize = runCatching {
                resolver.openAssetFileDescriptor(uri, "r")?.use { it.length } ?: -1L
            }.getOrDefault(-1L)
        }
        if (fileSize <= 0L) {
            reportLocalNotice("Cannot determine file size or file empty", isError = true)
            return
        }
        val mimeType = resolver.getType(uri) ?: "application/octet-stream"
        val target = targetDeviceKey ?: "all"
        val useLan = !targetDeviceKey.isNullOrBlank() && lanFastLane.probePeer(target)

        if (useLan && fileSize > maxLanBytes) {
            reportLocalNotice("File exceeds 250 MB LAN limit", isError = true)
            return
        }
        if (!useLan && fileSize > maxCloudBytes) {
            reportLocalNotice("File exceeds 25 MB Cloud limit (enable LAN for up to 250 MB)", isError = true)
            return
        }

        val dropId = UUID.randomUUID().toString().lowercase()
        var transport = "cloud"
        var storagePath: String? = null
        var lanToken: String? = null

        if (useLan) {
            transport = "lan"
            val tok = UUID.randomUUID().toString().replace("-", "").lowercase()
            lanToken = tok
            hostedFileTokensByDropId[dropId] = tok
            lanFastLane.registerHostedFile(tok, fileName, fileSize) {
                runCatching { resolver.openInputStream(uri) }.getOrNull()
            }
        } else {
            val uid = activeUserId ?: clientManager.client.auth.currentUserOrNull()?.id?.lowercase()
            val token = clientManager.client.auth.currentAccessTokenOrNull()
            if (uid.isNullOrBlank() || token.isNullOrBlank()) {
                reportLocalNotice("Sign in required for Cloud File Drop", isError = true)
                return
            }
            val rawExt = fileName.substringAfterLast('.', "").lowercase().filter { it in 'a'..'z' || it in '0'..'9' }.take(10)
            val asciiBlobName = if (rawExt.isEmpty()) "blob.bin" else "blob.$rawExt"
            val remotePath = "$uid/$dropId/$asciiBlobName"
            val uploadUrl = "${SupabaseClientManager.SUPABASE_URL}/storage/v1/object/orbit-drops/$remotePath"
            _isUploadingFile.value = true
            var uploadStatus = 0
            val ok = try {
                withContext(Dispatchers.IO) {
                    val streamingBody = object : RequestBody() {
                        override fun contentType(): MediaType = mimeType.toMediaType()
                        override fun contentLength(): Long = fileSize
                        override fun writeTo(sink: BufferedSink) {
                            resolver.openInputStream(uri)?.use { input ->
                                val buf = ByteArray(65_536)
                                while (true) {
                                    val r = input.read(buf)
                                    if (r <= 0) break
                                    sink.write(buf, 0, r)
                                }
                            }
                        }
                    }
                    val req = Request.Builder()
                        .url(uploadUrl)
                        .addHeader("Authorization", "Bearer $token")
                        .addHeader("apikey", SupabaseClientManager.SUPABASE_ANON_KEY)
                        .addHeader("x-upsert", "true")
                        .post(streamingBody)
                        .build()
                    httpClient.newCall(req).execute().use { resp ->
                        uploadStatus = resp.code
                        resp.isSuccessful
                    }
                }
            } finally {
                _isUploadingFile.value = false
            }
            if (!ok) {
                reportLocalNotice("File upload failed (HTTP $uploadStatus)", isError = true)
                return
            }
            storagePath = remotePath
        }

        val payload = buildMap {
            put("drop_type", OrbitDropType.FILE.wireValue)
            put("drop_id", dropId)
            put("file_name", fileName)
            put("file_size", fileSize.toString())
            put("mime_type", mimeType)
            put("transport", transport)
            if (storagePath != null) put("storage_path", storagePath)
            if (lanToken != null) put("lan_token", lanToken)
        }
        val cmd = OrbitRemoteCommand(
            cmdId = UUID.randomUUID().toString().lowercase(),
            sourceDeviceKey = localDeviceKey,
            sourceDeviceName = localDisplayName,
            targetDeviceKey = target,
            action = OrbitRemoteAction.ORBIT_DROP,
            payload = payload,
            issuedAtMs = System.currentTimeMillis(),
            ttlMs = 45_000L
        )
        val previewItem = OrbitDropItem(
            id = dropId,
            sourceDeviceKey = localDeviceKey,
            sourceDeviceName = localDisplayName,
            dropType = OrbitDropType.FILE,
            fileName = fileName,
            fileSize = fileSize,
            mimeType = mimeType,
            storagePath = storagePath,
            lanToken = lanToken,
            transport = transport
        )
        localDropPushGuardUntilMs = System.currentTimeMillis() + 2500L
        if (!_isConnected.value) start()

        val pushExtra = mapOf(
            "drop_id" to dropId,
            "drop_type" to OrbitDropType.FILE.wireValue,
            "file_name" to fileName,
            "file_size" to fileSize.toString(),
            "transport" to transport,
            "exclude_watches" to "true"
        )
        coroutineScope {
            val b = async { sendBroadcastCommand(cmd) }
            val d = async {
                insertDurableDrop(
                    id = dropId,
                    targetDeviceKey = targetDeviceKey,
                    dropType = OrbitDropType.FILE,
                    title = fileName,
                    url = null,
                    contentText = null,
                    fileName = fileName,
                    fileSize = fileSize,
                    mimeType = mimeType,
                    storagePath = storagePath,
                    lanToken = lanToken,
                    transport = transport
                )
            }
            val p = async {
                invokeRemoteDispatch(
                    action = "wake_drop",
                    targetDeviceKey = target,
                    title = previewItem.notificationTitle,
                    body = previewItem.notificationBody,
                    cmdId = dropId,
                    extra = pushExtra
                )
            }
            b.await()
            d.await()
            p.await()
        }
        reportLocalNotice("Sent $fileName → ${destinationLabel(target)} (${transport.uppercase()})")
    }

    suspend fun downloadFileDrop(drop: OrbitDropItem): File? = withContext(Dispatchers.IO) {
        _downloadingDropIds.value = _downloadingDropIds.value + drop.id
        try {
            val safeName = (drop.fileName ?: drop.title ?: "OrbitDrop.bin").replace("/", "_")
            val dir = File(context.cacheDir, "orbit_drops/${drop.id}")
            dir.mkdirs()
            val destFile = File(dir, safeName)
            if (destFile.exists() && destFile.length() > 0L) return@withContext destFile

            val tok = drop.lanToken
            if (!tok.isNullOrBlank() && lanFastLane.hasPeer(drop.sourceDeviceKey)) {
                val lanOk = lanFastLane.downloadFile(tok, drop.sourceDeviceKey, destFile)
                if (lanOk && destFile.exists() && destFile.length() > 0L) {
                    return@withContext destFile
                }
            }

            val path = drop.storagePath?.takeIf { it.isNotBlank() } ?: return@withContext null
            val token = clientManager.client.auth.currentAccessTokenOrNull() ?: return@withContext null
            val url = "${SupabaseClientManager.SUPABASE_URL}/storage/v1/object/authenticated/orbit-drops/$path"
            val req = Request.Builder()
                .url(url)
                .addHeader("Authorization", "Bearer $token")
                .addHeader("apikey", SupabaseClientManager.SUPABASE_ANON_KEY)
                .build()
            val ok = runCatching {
                httpClient.newCall(req).execute().use { resp ->
                    if (!resp.isSuccessful) return@use false
                    val bodyStream = resp.body?.byteStream() ?: return@use false
                    bodyStream.use { src ->
                        BufferedOutputStream(FileOutputStream(destFile), 65_536).use { out ->
                            val buf = ByteArray(65_536)
                            while (true) {
                                val r = src.read(buf)
                                if (r <= 0) break
                                out.write(buf, 0, r)
                            }
                            out.flush()
                        }
                    }
                    true
                }
            }.getOrDefault(false)
            if (ok && destFile.exists()) destFile else null
        } finally {
            _downloadingDropIds.value = _downloadingDropIds.value - drop.id
        }
    }

    fun markDropNotified(dropId: String): Boolean {
        val key = dropId.trim().lowercase()
        if (key.isEmpty()) return false
        synchronized(notifiedDropSet) {
            if (!notifiedDropSet.add(key)) return false
            notifiedDropOrder.addLast(key)
            if (notifiedDropOrder.size > 200) {
                notifiedDropSet.remove(notifiedDropOrder.removeFirst())
            }
            return true
        }
    }

    fun handleIncomingPushDrop(
        dropId: String,
        sourceDeviceKey: String,
        sourceDeviceName: String,
        dropTypeRaw: String,
        title: String?,
        body: String?,
        url: String?,
        fileName: String?,
        fileSize: Long?,
        transport: String?
    ) {
        markDropNotified(dropId)
        if (sourceDeviceKey == localDeviceKey) return
        val dropType = OrbitDropType.entries.firstOrNull { it.wireValue == dropTypeRaw } ?: OrbitDropType.QUICK_NOTE
        if (_incomingDrops.value.none { it.id == dropId }) {
            val item = OrbitDropItem(
                id = dropId,
                userId = activeUserId ?: "",
                sourceDeviceKey = sourceDeviceKey,
                sourceDeviceName = sourceDeviceName,
                dropType = dropType,
                title = title,
                url = url,
                contentText = if (dropType == OrbitDropType.FILE) null else body,
                fileName = fileName,
                fileSize = fileSize,
                transport = transport
            )
            prependUniqueDrop(item)
            reportLocalNotice("$sourceDeviceName: ${truncatedLabel(item.displayPreview, 44)}")
        }
        scope.launch { refreshFleetAndDrops() }
    }

    suspend fun sendScreenDirector(module: String, targetDeviceKey: String) {
        val cmdId = UUID.randomUUID().toString().lowercase()
        val cmd = OrbitRemoteCommand(
            cmdId = cmdId,
            sourceDeviceKey = localDeviceKey,
            sourceDeviceName = localDisplayName,
            targetDeviceKey = targetDeviceKey,
            action = OrbitRemoteAction.SCREEN_DIRECTOR,
            payload = mapOf("module" to module),
            issuedAtMs = System.currentTimeMillis(),
            ttlMs = 15_000L
        )
        reportLocalNotice("Directed ${targetName(targetDeviceKey)} → $module")
        if (!_isConnected.value) start()
        val targetDev = _devices.value.firstOrNull { it.deviceKey == targetDeviceKey }
        val isWatchTarget = targetDev?.platform == OrbitDevicePlatform.WATCHOS || targetDev?.platform == OrbitDevicePlatform.WEAROS
        if (isWatchTarget) {
            coroutineScope {
                val b = async { sendBroadcastCommand(cmd) }
                val p = async {
                    invokeRemoteDispatch(
                        action = "screen_director",
                        targetDeviceKey = targetDeviceKey,
                        title = "Open ${module.replaceFirstChar { it.uppercase() }}",
                        body = "$localDisplayName → ${module.replaceFirstChar { it.uppercase() }}",
                        cmdId = cmdId,
                        extra = mapOf("module" to module)
                    )
                }
                b.await()
                p.await()
            }
        } else {
            sendBroadcastCommand(cmd)
        }
    }

    suspend fun sendFindPing(targetDeviceKey: String) {
        val cmdId = UUID.randomUUID().toString().lowercase()
        val targetLabel = if (targetDeviceKey == "all") "All Devices" else targetName(targetDeviceKey)
        reportLocalNotice("Ringing $targetLabel...")
        val cmd = OrbitRemoteCommand(
            cmdId = cmdId,
            sourceDeviceKey = localDeviceKey,
            sourceDeviceName = localDisplayName,
            targetDeviceKey = targetDeviceKey,
            action = OrbitRemoteAction.FIND_PING,
            payload = mapOf("title" to "Find My Device"),
            issuedAtMs = System.currentTimeMillis(),
            ttlMs = 30_000L
        )
        if (!_isConnected.value) start()
        coroutineScope {
            val b = async { sendBroadcastCommand(cmd) }
            val p = async {
                invokeRemoteDispatch(
                    action = "find_ping",
                    targetDeviceKey = targetDeviceKey,
                    title = "Find My Device",
                    body = "$localDisplayName is ringing this device",
                    cmdId = cmdId
                )
            }
            b.await()
            val sent = p.await()
            if (sent > 0) {
                reportLocalNotice("Ring sent → $targetLabel (Push + Live)")
            }
        }
    }

    fun handleIncomingFindPing(sourceDeviceKey: String, sourceDeviceName: String, cmdId: String) {
        if (sourceDeviceKey == localDeviceKey) return
        val alert = OrbitFindRingAlert(
            id = cmdId,
            sourceDeviceKey = sourceDeviceKey,
            sourceDeviceName = sourceDeviceName
        )
        _activeFindRingAlert.value = alert
        onFindPingReceived?.invoke(alert)
        reportLocalNotice("$sourceDeviceName is ringing this device")
    }

    fun stopFindRing() {
        if (_activeFindRingAlert.value != null) {
            _activeFindRingAlert.value = null
        }
        onFindRingStopped?.invoke()
    }

    suspend fun sendVolume(level: Int? = null, delta: Int? = null, muted: String? = null, targetDeviceKey: String) {
        val payload = buildMap {
            if (level != null) put("level", level.coerceIn(0, 100).toString())
            if (delta != null) put("delta", delta.toString())
            if (!muted.isNullOrBlank()) put("muted", muted)
        }
        val cmd = OrbitRemoteCommand(
            cmdId = UUID.randomUUID().toString().lowercase(),
            sourceDeviceKey = localDeviceKey,
            sourceDeviceName = localDisplayName,
            targetDeviceKey = targetDeviceKey,
            action = OrbitRemoteAction.VOLUME_SET,
            payload = payload,
            issuedAtMs = System.currentTimeMillis(),
            ttlMs = 10_000L
        )
        val label = when {
            muted != null -> "Mute toggle"
            delta != null -> "Vol ${if (delta >= 0) "+" else ""}$delta%"
            else -> "Vol ${level ?: 0}%"
        }
        reportLocalNotice("$label → ${targetName(targetDeviceKey)}")
        if (!_isConnected.value) start()
        sendBroadcastCommand(cmd)
    }

    suspend fun sendMedia(op: String, targetDeviceKey: String) {
        val cmd = OrbitRemoteCommand(
            cmdId = UUID.randomUUID().toString().lowercase(),
            sourceDeviceKey = localDeviceKey,
            sourceDeviceName = localDisplayName,
            targetDeviceKey = targetDeviceKey,
            action = OrbitRemoteAction.MEDIA_TOGGLE,
            payload = mapOf("op" to op),
            issuedAtMs = System.currentTimeMillis(),
            ttlMs = 10_000L
        )
        reportLocalNotice("Media $op → ${targetName(targetDeviceKey)}")
        if (!_isConnected.value) start()
        sendBroadcastCommand(cmd)
    }

    suspend fun sendSlide(direction: String, targetDeviceKey: String) {
        val cmd = OrbitRemoteCommand(
            cmdId = UUID.randomUUID().toString().lowercase(),
            sourceDeviceKey = localDeviceKey,
            sourceDeviceName = localDisplayName,
            targetDeviceKey = targetDeviceKey,
            action = OrbitRemoteAction.SLIDE_STEP,
            payload = mapOf("direction" to direction),
            issuedAtMs = System.currentTimeMillis(),
            ttlMs = 10_000L
        )
        reportLocalNotice("Slide $direction → ${targetName(targetDeviceKey)}")
        if (!_isConnected.value) start()
        sendBroadcastCommand(cmd)
    }

    suspend fun sendLockDevice(targetDeviceKey: String) {
        val cmd = OrbitRemoteCommand(
            cmdId = UUID.randomUUID().toString().lowercase(),
            sourceDeviceKey = localDeviceKey,
            sourceDeviceName = localDisplayName,
            targetDeviceKey = targetDeviceKey,
            action = OrbitRemoteAction.LOCK_DEVICE,
            payload = emptyMap(),
            issuedAtMs = System.currentTimeMillis(),
            ttlMs = 10_000L
        )
        reportLocalNotice("Locking ${targetName(targetDeviceKey)}...")
        if (!_isConnected.value) start()
        sendBroadcastCommand(cmd)
    }

    suspend fun setLanFastLaneEnabled(enabled: Boolean) {
        autoLanReleaseJob?.cancel()
        autoLanReleaseJob = null
        lanAutoEnabledForCameraShare = false
        _lanFastLaneEnabled.value = enabled
        prefs.edit().putBoolean("lan_fast_lane_enabled_v1", enabled).apply()
        if (enabled) {
            val uid = activeUserId ?: clientManager.client.auth.currentUserOrNull()?.id?.lowercase()
            if (!uid.isNullOrBlank()) {
                lanFastLane.start(uid, localDeviceKey, OrbitDevicePlatform.ANDROID.wireValue)
                reportLocalNotice("LAN Fast Lane enabled")
            }
        } else {
            lanFastLane.stop()
            reportLocalNotice("LAN Fast Lane off")
        }
    }

    private suspend fun ensureLanFastLaneForCameraShare() {
        autoLanReleaseJob?.cancel()
        autoLanReleaseJob = null
        if (lanFastLane.isRunning) {
            _lanFastLaneEnabled.value = true
            return
        }
        val uid = activeUserId ?: clientManager.client.auth.currentUserOrNull()?.id?.lowercase() ?: return
        lanAutoEnabledForCameraShare = true
        _lanFastLaneEnabled.value = true
        lanFastLane.start(uid, localDeviceKey, OrbitDevicePlatform.ANDROID.wireValue)
    }

    private fun releaseLanFastLaneIfAutoEnabled() {
        autoLanReleaseJob?.cancel()
        if (!lanAutoEnabledForCameraShare) {
            autoLanReleaseJob = null
            return
        }
        if (_activeOutgoingCameraSessionId.value != null || _activeIncomingCameras.value.isNotEmpty()) {
            autoLanReleaseJob = null
            return
        }
        // Keep Auto-LAN warm for 45s so back-to-back Camera Share sessions reconnect immediately.
        autoLanReleaseJob = scope.launch {
            delay(45_000L)
            autoLanReleaseJob = null
            if (!lanAutoEnabledForCameraShare) return@launch
            if (_activeOutgoingCameraSessionId.value != null || _activeIncomingCameras.value.isNotEmpty()) return@launch
            lanAutoEnabledForCameraShare = false
            lanFastLane.stop()
            _lanFastLaneEnabled.value = prefs.getBoolean("lan_fast_lane_enabled_v1", false)
        }
    }

    private fun cleanupAllCameraShareStateOnStop() {
        autoLanReleaseJob?.cancel()
        autoLanReleaseJob = null
        incomingFpsJob?.cancel()
        incomingFpsJob = null
        incomingCameraConnectJobs.values.forEach { it.cancel() }
        incomingCameraConnectJobs.clear()
        incomingCameraStreamJobs.values.forEach { it.cancel() }
        incomingCameraStreamJobs.clear()
        incomingFrameCounts.clear()
        outgoingCameraToken?.let { lanFastLane.unregisterCameraStream(it) }
        outgoingCameraToken = null
        _activeOutgoingCameraSessionId.value = null
        _outgoingCameraTargetKey.value = null
        _outgoingCameraViewers.value = emptySet()
        _activeIncomingCameras.value = emptyList()
        _pendingCameraInvite.value = null
        _isMultiCamDirectorPresented.value = false
        if (lanAutoEnabledForCameraShare) {
            lanAutoEnabledForCameraShare = false
            _lanFastLaneEnabled.value = prefs.getBoolean("lan_fast_lane_enabled_v1", false)
        }
    }

    private fun maxIncomingCameraSlots(): Int {
        return if (localFormFactor == OrbitDeviceFormFactor.FOLDABLE) 2 else 1
    }

    suspend fun startCameraShare(
        targetDeviceKey: String,
        facing: String = "back",
        availableZooms: List<Double> = listOf(1.0, 2.0)
    ): Pair<String, String>? {
        if (!_isConnected.value) start()
        ensureLanFastLaneForCameraShare()
        outgoingCameraToken?.let { lanFastLane.unregisterCameraStream(it) }
        val sessionId = UUID.randomUUID().toString().lowercase()
        val cameraToken = UUID.randomUUID().toString().replace("-", "").lowercase()
        val zoomStr = (if (availableZooms.isEmpty()) listOf(1.0) else availableZooms)
            .joinToString(",") { String.format(Locale.US, "%.2f", it) }
        outgoingCameraToken = cameraToken
        _activeOutgoingCameraSessionId.value = sessionId
        _outgoingCameraTargetKey.value = targetDeviceKey
        _outgoingCameraViewers.value = emptySet()
        _latestCameraSenderEvent.value = null
        _lastAckToast.value = null
        lanFastLane.registerCameraStream(cameraToken)

        val targetLabel = if (targetDeviceKey == "all") "Fleet" else targetName(targetDeviceKey)
        val cmdId = UUID.randomUUID().toString().lowercase()
        val cmd = OrbitRemoteCommand(
            cmdId = cmdId,
            sourceDeviceKey = localDeviceKey,
            sourceDeviceName = localDisplayName,
            targetDeviceKey = targetDeviceKey,
            action = OrbitRemoteAction.CAMERA_SHARE,
            payload = mapOf(
                "op" to "invite",
                "session_id" to sessionId,
                "camera_token" to cameraToken,
                "facing" to facing,
                "zoom_options" to zoomStr,
                "platform" to OrbitDevicePlatform.ANDROID.wireValue
            ),
            issuedAtMs = System.currentTimeMillis(),
            ttlMs = 45_000L
        )
        reportLocalNotice("Camera Share invite → $targetLabel")
        sendSignalingCommand(cmd)
        val senderName = localDisplayName
        scope.launch {
            invokeRemoteDispatch(
                action = "camera_share",
                targetDeviceKey = targetDeviceKey,
                title = "Camera Share · $senderName",
                body = "$senderName wants to share camera",
                cmdId = cmdId,
                extra = mapOf(
                    "session_id" to sessionId,
                    "camera_token" to cameraToken,
                    "facing" to facing,
                    "zoom_options" to zoomStr,
                    "platform" to OrbitDevicePlatform.ANDROID.wireValue,
                    "exclude_watches" to "true"
                )
            )
        }
        return sessionId to cameraToken
    }

    suspend fun stopOutgoingCameraShare(notifyPeers: Boolean = true) {
        val sessionId = _activeOutgoingCameraSessionId.value ?: run {
            releaseLanFastLaneIfAutoEnabled()
            return
        }
        val targetKey = _outgoingCameraTargetKey.value ?: "all"
        val viewers = _outgoingCameraViewers.value
        outgoingCameraToken?.let { lanFastLane.unregisterCameraStream(it) }
        outgoingCameraToken = null
        _activeOutgoingCameraSessionId.value = null
        _outgoingCameraTargetKey.value = null
        _outgoingCameraViewers.value = emptySet()

        if (notifyPeers) {
            val recipients = if (viewers.isEmpty()) listOf(targetKey) else viewers.toList()
            for (dest in recipients) {
                val cmd = OrbitRemoteCommand(
                    cmdId = UUID.randomUUID().toString().lowercase(),
                    sourceDeviceKey = localDeviceKey,
                    sourceDeviceName = localDisplayName,
                    targetDeviceKey = dest,
                    action = OrbitRemoteAction.CAMERA_SHARE,
                    payload = mapOf("op" to "stop", "session_id" to sessionId),
                    issuedAtMs = System.currentTimeMillis(),
                    ttlMs = 15_000L
                )
                sendSignalingCommand(cmd)
            }
        }
        releaseLanFastLaneIfAutoEnabled()
        reportLocalNotice("Camera Share stopped")
    }

    fun pushOutgoingCameraFrame(jpegBytes: ByteArray) {
        val tok = outgoingCameraToken ?: return
        lanFastLane.pushCameraFrame(tok, jpegBytes)
    }

    suspend fun acceptCameraShare(invite: OrbitCameraShareInvite) {
        if (_pendingCameraInvite.value?.sessionId == invite.sessionId) {
            _pendingCameraInvite.value = null
        }
        if (!_isConnected.value) start()
        ensureLanFastLaneForCameraShare()

        val cap = maxIncomingCameraSlots()
        _activeIncomingCameras.value.firstOrNull { it.deviceKey == invite.sourceDeviceKey }?.let {
            removeIncomingCameraLocalState(it.sessionId)
        }
        while (_activeIncomingCameras.value.size >= cap) {
            val oldest = _activeIncomingCameras.value.firstOrNull() ?: break
            disconnectIncomingCamera(oldest.sessionId)
        }

        val session = OrbitCameraStreamSession(
            sessionId = invite.sessionId,
            cameraToken = invite.cameraToken,
            deviceKey = invite.sourceDeviceKey,
            deviceName = invite.sourceDeviceName,
            platform = invite.sourcePlatform,
            facing = invite.facing,
            availableZooms = invite.availableZooms,
            statusText = "Discovering LAN peer..."
        )
        _activeIncomingCameras.value = _activeIncomingCameras.value + session
        _isMultiCamDirectorPresented.value = true
        ensureIncomingCameraFpsTimer()

        val acceptCmd = OrbitRemoteCommand(
            cmdId = UUID.randomUUID().toString().lowercase(),
            sourceDeviceKey = localDeviceKey,
            sourceDeviceName = localDisplayName,
            targetDeviceKey = invite.sourceDeviceKey,
            action = OrbitRemoteAction.CAMERA_SHARE,
            payload = mapOf(
                "op" to "accept",
                "session_id" to invite.sessionId,
                "camera_token" to invite.cameraToken
            ),
            issuedAtMs = System.currentTimeMillis(),
            ttlMs = 20_000L
        )
        sendSignalingCommand(acceptCmd)
        startIncomingCameraConnectionLoop(session)
    }

    suspend fun declineCameraShare(invite: OrbitCameraShareInvite) {
        if (_pendingCameraInvite.value?.sessionId == invite.sessionId) {
            _pendingCameraInvite.value = null
        }
        val cmd = OrbitRemoteCommand(
            cmdId = UUID.randomUUID().toString().lowercase(),
            sourceDeviceKey = localDeviceKey,
            sourceDeviceName = localDisplayName,
            targetDeviceKey = invite.sourceDeviceKey,
            action = OrbitRemoteAction.CAMERA_SHARE,
            payload = mapOf("op" to "decline", "session_id" to invite.sessionId),
            issuedAtMs = System.currentTimeMillis(),
            ttlMs = 15_000L
        )
        if (!_isConnected.value) start()
        sendSignalingCommand(cmd)
    }

    suspend fun disconnectIncomingCamera(sessionId: String) {
        val targetKey = _activeIncomingCameras.value.firstOrNull { it.sessionId == sessionId }?.deviceKey
        removeIncomingCameraLocalState(sessionId)
        if (_activeIncomingCameras.value.isEmpty()) {
            _isMultiCamDirectorPresented.value = false
        }
        if (targetKey != null) {
            val cmd = OrbitRemoteCommand(
                cmdId = UUID.randomUUID().toString().lowercase(),
                sourceDeviceKey = localDeviceKey,
                sourceDeviceName = localDisplayName,
                targetDeviceKey = targetKey,
                action = OrbitRemoteAction.CAMERA_SHARE,
                payload = mapOf("op" to "stop", "session_id" to sessionId),
                issuedAtMs = System.currentTimeMillis(),
                ttlMs = 15_000L
            )
            sendSignalingCommand(cmd)
        }
        releaseLanFastLaneIfAutoEnabled()
    }

    suspend fun stopAllIncomingCameras() {
        val sessions = _activeIncomingCameras.value
        sessions.forEach { removeIncomingCameraLocalState(it.sessionId) }
        _isMultiCamDirectorPresented.value = false
        for (s in sessions) {
            val cmd = OrbitRemoteCommand(
                cmdId = UUID.randomUUID().toString().lowercase(),
                sourceDeviceKey = localDeviceKey,
                sourceDeviceName = localDisplayName,
                targetDeviceKey = s.deviceKey,
                action = OrbitRemoteAction.CAMERA_SHARE,
                payload = mapOf("op" to "stop", "session_id" to s.sessionId),
                issuedAtMs = System.currentTimeMillis(),
                ttlMs = 15_000L
            )
            sendSignalingCommand(cmd)
        }
        releaseLanFastLaneIfAutoEnabled()
    }

    fun retryIncomingCamera(sessionId: String) {
        val session = _activeIncomingCameras.value.firstOrNull { it.sessionId == sessionId } ?: return
        updateIncomingSession(sessionId) { it.copy(isConnected = false, fps = 0, statusText = "Reconnecting LAN...") }
        startIncomingCameraConnectionLoop(session)
    }

    suspend fun sendCameraControl(
        sessionId: String,
        targetDeviceKey: String,
        cmdName: String,
        value: String? = null,
        syncTsMs: Long? = null
    ) {
        val payload = buildMap {
            put("op", "control")
            put("session_id", sessionId)
            put("cmd", cmdName)
            if (value != null) put("value", value)
            if (syncTsMs != null) put("sync_ts_ms", syncTsMs.toString())
        }
        val cmd = OrbitRemoteCommand(
            cmdId = UUID.randomUUID().toString().lowercase(),
            sourceDeviceKey = localDeviceKey,
            sourceDeviceName = localDisplayName,
            targetDeviceKey = targetDeviceKey,
            action = OrbitRemoteAction.CAMERA_SHARE,
            payload = payload,
            issuedAtMs = System.currentTimeMillis(),
            ttlMs = 15_000L
        )
        sendSignalingCommand(cmd)
    }

    suspend fun sendRecordAllCameras(start: Boolean) {
        val sessions = _activeIncomingCameras.value
        if (sessions.isEmpty()) return
        val syncTs = System.currentTimeMillis() + 250L
        val cmdName = if (start) "rec_start" else "rec_stop"
        coroutineScope {
            sessions.map { s ->
                async { sendCameraControl(s.sessionId, s.deviceKey, cmdName, syncTsMs = syncTs) }
            }.forEach { it.await() }
        }
    }

    suspend fun publishCameraStatus(
        sessionId: String,
        targetDeviceKey: String,
        facing: String,
        zoom: Double,
        torchOn: Boolean,
        isRecording: Boolean,
        recStartedAtMs: Long?,
        availableZooms: List<Double>? = null
    ) {
        val payload = buildMap {
            put("op", "status")
            put("session_id", sessionId)
            put("facing", facing)
            put("zoom", String.format(Locale.US, "%.2f", zoom))
            put("torch_on", torchOn.toString())
            put("is_recording", isRecording.toString())
            if (recStartedAtMs != null) put("rec_started_at_ms", recStartedAtMs.toString())
            if (!availableZooms.isNullOrEmpty()) {
                put("zoom_options", availableZooms.joinToString(",") { String.format(Locale.US, "%.2f", it) })
            }
        }
        val cmd = OrbitRemoteCommand(
            cmdId = UUID.randomUUID().toString().lowercase(),
            sourceDeviceKey = localDeviceKey,
            sourceDeviceName = localDisplayName,
            targetDeviceKey = targetDeviceKey,
            action = OrbitRemoteAction.CAMERA_SHARE,
            payload = payload,
            issuedAtMs = System.currentTimeMillis(),
            ttlMs = 15_000L
        )
        sendSignalingCommand(cmd)
    }

    fun handleIncomingPushCameraInvite(
        sessionId: String,
        cameraToken: String,
        sourceDeviceKey: String,
        sourceDeviceName: String,
        facing: String,
        platformRaw: String? = null,
        zoomOptionsRaw: String? = null
    ) {
        if (sourceDeviceKey == localDeviceKey || sessionId.isBlank() || cameraToken.isBlank()) return
        if (processedCmdSet.contains("cam_inv_$sessionId")) return
        recordProcessedCmdId("cam_inv_$sessionId")
        val platform = platformRaw?.let { raw ->
            OrbitDevicePlatform.entries.firstOrNull { it.wireValue.equals(raw, ignoreCase = true) }
        } ?: _devices.value.firstOrNull { it.deviceKey == sourceDeviceKey }?.platform ?: OrbitDevicePlatform.IOS
        _lastAckToast.value = null
        val invite = OrbitCameraShareInvite(
            sessionId = sessionId,
            cameraToken = cameraToken,
            sourceDeviceKey = sourceDeviceKey,
            sourceDeviceName = sourceDeviceName,
            sourcePlatform = platform,
            facing = facing,
            availableZooms = OrbitConstellationEngine.parseZoomOptions(zoomOptionsRaw)
        )
        _pendingCameraInvite.value = invite
        onCameraInviteNotification?.invoke(invite)
        scope.launch {
            ensureLanFastLaneForCameraShare()
            releaseLanFastLaneIfAutoEnabled()
        }
        reportLocalNotice("$sourceDeviceName wants to share camera")
    }

    private fun updateIncomingSession(sessionId: String, transform: (OrbitCameraStreamSession) -> OrbitCameraStreamSession) {
        _activeIncomingCameras.value = _activeIncomingCameras.value.map {
            if (it.sessionId == sessionId) transform(it) else it
        }
    }

    private fun removeIncomingCameraLocalState(sessionId: String) {
        incomingCameraConnectJobs.remove(sessionId)?.cancel()
        incomingCameraStreamJobs.remove(sessionId)?.cancel()
        incomingFrameCounts.remove(sessionId)
        _activeIncomingCameras.value = _activeIncomingCameras.value.filterNot { it.sessionId == sessionId }
        onCameraSessionRemoved?.invoke(sessionId)
        if (_activeIncomingCameras.value.isEmpty()) {
            incomingFpsJob?.cancel()
            incomingFpsJob = null
        }
    }

    private fun ensureIncomingCameraFpsTimer() {
        if (incomingFpsJob != null) return
        incomingFpsJob = scope.launch {
            while (isActive) {
                delay(1000L)
                val list = _activeIncomingCameras.value
                if (list.isEmpty()) continue
                var changed = false
                val updated = list.map { session ->
                    val fps = incomingFrameCounts[session.sessionId]?.getAndSet(0) ?: 0
                    if (fps != session.fps) changed = true
                    session.copy(fps = fps)
                }
                if (changed) {
                    _activeIncomingCameras.value = updated
                }
            }
        }
    }

    private fun startIncomingCameraConnectionLoop(session: OrbitCameraStreamSession, attempt: Int = 0) {
        val sid = session.sessionId
        incomingCameraConnectJobs.remove(sid)?.cancel()
        incomingCameraStreamJobs.remove(sid)?.cancel()
        incomingCameraConnectJobs[sid] = scope.launch {
            ensureLanFastLaneForCameraShare()
            val deadline = System.currentTimeMillis() + 15_000L
            while (isActive && System.currentTimeMillis() < deadline) {
                if (lanFastLane.hasPeer(session.deviceKey)) break
                delay(300L)
            }
            if (!isActive) return@launch
            if (!lanFastLane.hasPeer(session.deviceKey)) {
                updateIncomingSession(sid) {
                    it.copy(isConnected = false, statusText = "LAN peer not found (same Wi-Fi?)")
                }
                return@launch
            }
            updateIncomingSession(sid) { it.copy(statusText = "Connecting LAN stream...") }
            val counter = incomingFrameCounts.getOrPut(sid) { AtomicInteger(0) }
            val connectStart = System.currentTimeMillis()
            val job = lanFastLane.subscribeCameraStream(
                cameraToken = session.cameraToken,
                sourceDeviceKey = session.deviceKey,
                onFrame = { bytes ->
                    counter.incrementAndGet()
                    onIncomingCameraFrame?.invoke(sid, bytes)
                },
                onConnected = { connected ->
                    if (connected) {
                        updateIncomingSession(sid) {
                            it.copy(isConnected = true, statusText = "Live · LAN")
                        }
                    } else if (attempt < 2 && System.currentTimeMillis() - connectStart < 3_000L) {
                        updateIncomingSession(sid) {
                            it.copy(isConnected = false, statusText = "Retrying stream...")
                        }
                        scope.launch {
                            delay(600L)
                            val current = _activeIncomingCameras.value.firstOrNull { it.sessionId == sid }
                            if (current != null) {
                                startIncomingCameraConnectionLoop(current, attempt + 1)
                            }
                        }
                    } else {
                        updateIncomingSession(sid) {
                            it.copy(isConnected = false, statusText = "Stream disconnected")
                        }
                    }
                }
            )
            incomingCameraStreamJobs[sid] = job
        }
    }

    suspend fun sendSyncedBreathing(active: Boolean, durationSec: Int = 64, label: String = "Orbit Focus Breath") {
        val cmdId = UUID.randomUUID().toString().lowercase()
        _activeBreathingSession.value = if (active) {
            OrbitSyncedBreathingSession(cmdId, localDisplayName, label, durationSec)
        } else null

        val cmd = OrbitRemoteCommand(
            cmdId = cmdId,
            sourceDeviceKey = localDeviceKey,
            sourceDeviceName = localDisplayName,
            targetDeviceKey = "all",
            action = OrbitRemoteAction.SYNCED_BREATHING,
            payload = mapOf(
                "active" to active.toString(),
                "duration_sec" to durationSec.toString(),
                "label" to label
            ),
            issuedAtMs = System.currentTimeMillis(),
            ttlMs = 15_000L
        )
        reportLocalNotice(if (active) "Started Focus Breath (${durationSec}s)" else "Stopped Focus Breath")
        if (!_isConnected.value) start()
        sendBroadcastCommand(cmd)
    }

    suspend fun sendAiOffload(prompt: String, mode: String = "brief", targetDeviceKey: String) {
        val clean = OrbitConstellationEngine.sanitizeAiPrompt(prompt)
        if (clean.isEmpty()) {
            reportLocalNotice("Enter a prompt for Windows 11 AI", isError = true)
            return
        }
        _isAiOffloadPending.value = true
        val cmd = OrbitRemoteCommand(
            cmdId = UUID.randomUUID().toString().lowercase(),
            sourceDeviceKey = localDeviceKey,
            sourceDeviceName = localDisplayName,
            targetDeviceKey = targetDeviceKey,
            action = OrbitRemoteAction.AI_OFFLOAD_REQUEST,
            payload = mapOf("prompt" to clean, "mode" to mode),
            issuedAtMs = System.currentTimeMillis(),
            ttlMs = 45_000L
        )
        reportLocalNotice("Offloading to ${targetName(targetDeviceKey)} NPU...")
        if (!_isConnected.value) start()
        sendBroadcastCommand(cmd)
    }

    suspend fun sendCameraShutter(op: String = "snap", delaySec: Int = 0, targetDeviceKey: String) {
        val clamped = delaySec.coerceIn(0, 10)
        val cmd = OrbitRemoteCommand(
            cmdId = UUID.randomUUID().toString().lowercase(),
            sourceDeviceKey = localDeviceKey,
            sourceDeviceName = localDisplayName,
            targetDeviceKey = targetDeviceKey,
            action = OrbitRemoteAction.CAMERA_SHUTTER,
            payload = mapOf("op" to op, "delay_sec" to clamped.toString()),
            issuedAtMs = System.currentTimeMillis(),
            ttlMs = 15_000L
        )
        reportLocalNotice("Shutter ($op) → ${targetName(targetDeviceKey)}")
        if (!_isConnected.value) start()
        sendBroadcastCommand(cmd)
    }

    suspend fun sendTorchToggle(mode: String = "toggle", targetDeviceKey: String) {
        val cmd = OrbitRemoteCommand(
            cmdId = UUID.randomUUID().toString().lowercase(),
            sourceDeviceKey = localDeviceKey,
            sourceDeviceName = localDisplayName,
            targetDeviceKey = targetDeviceKey,
            action = OrbitRemoteAction.TORCH_TOGGLE,
            payload = mapOf("mode" to mode),
            issuedAtMs = System.currentTimeMillis(),
            ttlMs = 10_000L
        )
        reportLocalNotice("Torch → ${targetName(targetDeviceKey)}")
        if (!_isConnected.value) start()
        sendBroadcastCommand(cmd)
    }

    suspend fun sendHapticNudge(label: String = "Ping", targetDeviceKey: String) {
        val cmdId = UUID.randomUUID().toString().lowercase()
        val cmd = OrbitRemoteCommand(
            cmdId = cmdId,
            sourceDeviceKey = localDeviceKey,
            sourceDeviceName = localDisplayName,
            targetDeviceKey = targetDeviceKey,
            action = OrbitRemoteAction.HAPTIC_NUDGE,
            payload = mapOf("label" to label),
            issuedAtMs = System.currentTimeMillis(),
            ttlMs = 15_000L
        )
        reportLocalNotice("Nudge → ${targetName(targetDeviceKey)}")
        if (!_isConnected.value) start()
        coroutineScope {
            val b = async { sendBroadcastCommand(cmd) }
            val p = async {
                invokeRemoteDispatch(
                    action = "haptic_nudge",
                    targetDeviceKey = targetDeviceKey,
                    title = "Nudge · $localDisplayName",
                    body = label,
                    cmdId = cmdId
                )
            }
            b.await()
            p.await()
        }
    }

    fun handleIncomingPushNudge(sourceDeviceKey: String, sourceDeviceName: String, cmdId: String) {
        if (sourceDeviceKey == localDeviceKey) return
        if (processedCmdSet.contains(cmdId)) return
        recordProcessedCmdId(cmdId)
        reportLocalNotice("Nudge from $sourceDeviceName")
    }

    fun dismissActiveHandoff() {
        val candidate = _activeHandoffCandidate.value ?: return
        val url = candidate.handoff?.url?.takeIf { it.isNotBlank() } ?: return
        _dismissedHandoffKey.value = "${candidate.deviceKey}|$url"
    }

    suspend fun sendShortcutRun(name: String, targetDeviceKey: String) {
        val trimmed = name.trim()
        if (trimmed.isEmpty()) return
        val cmd = OrbitRemoteCommand(
            cmdId = UUID.randomUUID().toString().lowercase(),
            sourceDeviceKey = localDeviceKey,
            sourceDeviceName = localDisplayName,
            targetDeviceKey = targetDeviceKey,
            action = OrbitRemoteAction.SHORTCUT_RUN,
            payload = mapOf("name" to trimmed),
            issuedAtMs = System.currentTimeMillis(),
            ttlMs = 15_000L
        )
        reportLocalNotice("Shortcut \"$trimmed\" → ${targetName(targetDeviceKey)}")
        if (!_isConnected.value) start()
        sendBroadcastCommand(cmd)
    }

    fun clearPendingCameraRequest() {
        _pendingCameraRequest.value = null
    }

    fun clearAiOffloadResult() {
        _lastAiOffloadResult.value = null
        _isAiOffloadPending.value = false
    }

    suspend fun evaluateAndDispatchBatteryGuardian(batteryPct: Int?, batteryState: OrbitBatteryState) {
        val (event, nextState) = OrbitConstellationEngine.evaluateBatteryGuardian(
            pct = batteryPct,
            batteryState = batteryState,
            state = guardianState
        )
        guardianState = nextState
        if (event == null || batteryPct == null) return

        val (title, body) = when (event) {
            OrbitBatteryGuardianEvent.LOW_BATTERY ->
                "$localDisplayName Battery Low ($batteryPct%)" to "Plug in $localDisplayName soon."
            OrbitBatteryGuardianEvent.CHARGED_FULL ->
                "$localDisplayName Charged ($batteryPct%)" to "Battery is full and ready to unplug."
        }
        invokeRemoteDispatch(
            action = "battery_guardian",
            targetDeviceKey = "active",
            title = title,
            body = body,
            cmdId = UUID.randomUUID().toString().lowercase(),
            extra = mapOf("guardian_event" to event.wireValue, "battery_pct" to batteryPct.toString())
        )
    }

    suspend fun consumeDrop(drop: OrbitDropItem) {
        _incomingDrops.value = _incomingDrops.value.filterNot { it.id == drop.id }
        hostedFileTokensByDropId.remove(drop.id)?.let { lanFastLane.unregisterHostedFile(it) }
        val uid = activeUserId ?: return
        runCatching {
            val storagePath = drop.storagePath
            if (!storagePath.isNullOrBlank()) {
                val token = clientManager.client.auth.currentAccessTokenOrNull()
                if (!token.isNullOrBlank()) {
                    withContext(Dispatchers.IO) {
                        val req = Request.Builder()
                            .url("${SupabaseClientManager.SUPABASE_URL}/storage/v1/object/orbit-drops/$storagePath")
                            .addHeader("Authorization", "Bearer $token")
                            .addHeader("apikey", SupabaseClientManager.SUPABASE_ANON_KEY)
                            .delete()
                            .build()
                        httpClient.newCall(req).execute().close()
                    }
                }
            }
            clientManager.client.postgrest["orbit_drops"].update(
                { set("is_consumed", true) }
            ) {
                filter {
                    eq("id", drop.id)
                    eq("user_id", uid)
                }
            }
        }
    }

    fun clearAckToast() {
        toastDismissJob?.cancel()
        toastDismissJob = null
        _lastAckToast.value = null
        _lastStatusIsError.value = false
    }

    private fun buildPresencePayload(): OrbitPresencePayload {
        return OrbitPresencePayload(
            deviceKey = localDeviceKey,
            displayName = localDisplayName,
            platform = OrbitDevicePlatform.ANDROID,
            formFactor = localFormFactor,
            state = localState,
            batteryPct = localBatteryPct,
            batteryState = localBatteryState,
            activeModule = localActiveModule,
            handoff = localHandoff,
            nowPlaying = localNowPlaying,
            loreenVeil = localLoreenVeil,
            lastInteractionMs = localLastInteractionMs,
            capabilities = localCapabilities.copy(
                loreenVeilActive = localLoreenVeil,
                volumePct = localVolumePct,
                isMuted = localIsMuted,
                torchOn = localTorchOn
            )
        )
    }

    private fun presenceSignature(payload: OrbitPresencePayload): String {
        val np = payload.nowPlaying
        return "${payload.state.wireValue}|${payload.batteryPct ?: -1}|${payload.batteryState.wireValue}|${payload.activeModule ?: ""}|${payload.handoff?.url ?: ""}|${payload.handoff?.title ?: ""}|${payload.loreenVeil}|${localVolumePct ?: -1}|${localIsMuted}|${localTorchOn}|${np?.title ?: ""}|${np?.artist ?: ""}|${np?.status ?: ""}"
    }

    private suspend fun publishPresenceNow() {
        val ch = realtimeChannel ?: return
        val payload = buildPresencePayload()
        val sig = presenceSignature(payload)
        livePresences[localDeviceKey] = payload
        rebuildMergedDevices()
        runCatching {
            val obj = json.encodeToJsonElement(payload).jsonObject
            ch.track(obj)
            lastPublishedSig = sig
            lastPublishedMs = System.currentTimeMillis()
        }
    }

    private suspend fun handleIncomingBroadcastCommand(raw: JsonObject) {
        val inner = if (raw.containsKey("cmd_id") || raw.containsKey("action")) raw else (raw["payload"]?.jsonObject ?: raw)
        val cmd = runCatching { json.decodeFromJsonElement<OrbitRemoteCommand>(inner) }.getOrNull() ?: return
        val nowMs = System.currentTimeMillis()
        if (!OrbitConstellationEngine.shouldProcessCommand(cmd, localDeviceKey, nowMs, processedCmdSet)) {
            return
        }
        recordProcessedCmdId(cmd.cmdId)

        when (cmd.action) {
            OrbitRemoteAction.LOREEN_VEIL_SET -> {
                val enabled = cmd.payload["enabled"]?.equals("true", ignoreCase = true) == true
                val applied = onLoreenVeilCommand?.invoke(enabled) ?: false
                if (applied) {
                    updateLocalState(loreenVeil = enabled)
                    publishPresenceNow()
                    activeUserId?.let { upsertLocalDeviceRecord(it, force = true) }
                    sendAck(cmd, true, if (enabled) "Loreen Veil enabled" else "Loreen Veil lifted")
                } else {
                    sendAck(cmd, false, "Loreen Veil locked on $localDisplayName")
                }
            }

            OrbitRemoteAction.PRISM_BEAM -> {
                val url = cmd.payload["url"]
                if (!url.isNullOrBlank()) {
                    val title = cmd.payload["title"]
                    onPrismBeamCommand?.invoke(url, title)
                    reportLocalNotice("Prism Beam from ${cmd.sourceDeviceName}")
                    sendAck(cmd, true, "Opened in Prism")
                }
            }

            OrbitRemoteAction.ORBIT_DROP -> {
                val typeWire = cmd.payload["drop_type"] ?: "clipboard_text"
                val dropType = OrbitDropType.entries.firstOrNull { it.wireValue == typeWire } ?: OrbitDropType.CLIPBOARD_TEXT
                val dropId = cmd.payload["drop_id"]?.takeIf { it.isNotBlank() } ?: UUID.randomUUID().toString()
                val item = OrbitDropItem(
                    id = dropId,
                    userId = activeUserId ?: "",
                    sourceDeviceKey = cmd.sourceDeviceKey,
                    sourceDeviceName = cmd.sourceDeviceName,
                    targetDeviceKey = if (cmd.targetDeviceKey == "all") null else cmd.targetDeviceKey,
                    dropType = dropType,
                    title = cmd.payload["title"],
                    url = cmd.payload["url"],
                    contentText = cmd.payload["text"],
                    fileName = cmd.payload["file_name"],
                    fileSize = cmd.payload["file_size"]?.toLongOrNull(),
                    mimeType = cmd.payload["mime_type"],
                    storagePath = cmd.payload["storage_path"],
                    lanToken = cmd.payload["lan_token"],
                    transport = cmd.payload["transport"]
                )
                prependUniqueDrop(item)
                reportLocalNotice("${cmd.sourceDeviceName}: ${truncatedLabel(item.displayPreview, 44)}")
                if (markDropNotified(item.id)) {
                    onDropNotification?.invoke(item)
                }
                sendAck(cmd, true, "Drop received")
            }

            OrbitRemoteAction.SCREEN_DIRECTOR -> {
                val module = cmd.payload["module"]
                if (!module.isNullOrBlank()) {
                    onScreenDirectorCommand?.invoke(module)
                    reportLocalNotice("${cmd.sourceDeviceName} → $module")
                    sendAck(cmd, true, "Switched to $module")
                }
            }

            OrbitRemoteAction.FIND_PING -> {
                handleIncomingFindPing(cmd.sourceDeviceKey, cmd.sourceDeviceName, cmd.cmdId)
                sendAck(cmd, true, "Ringing now")
            }

            OrbitRemoteAction.VOLUME_SET -> {
                val lvl = cmd.payload["level"]?.toIntOrNull()
                val delta = cmd.payload["delta"]?.toIntOrNull()
                val muted = cmd.payload["muted"]
                val (ok, msg) = onVolumeCommand?.invoke(lvl, delta, muted) ?: (false to "Volume handler unavailable")
                sendAck(cmd, ok, msg)
                onReadVolumeState?.invoke()?.let { (pct, isM) ->
                    if (pct != null) localVolumePct = pct.coerceIn(0, 100)
                    if (isM != null) localIsMuted = isM
                    publishPresenceNow()
                    activeUserId?.let { upsertLocalDeviceRecord(it, force = false) }
                }
            }

            OrbitRemoteAction.MEDIA_TOGGLE -> {
                val op = cmd.payload["op"] ?: "play_pause"
                val (ok, msg) = onMediaCommand?.invoke(op) ?: (false to "Media handler unavailable")
                sendAck(cmd, ok, msg)
                if (ok) {
                    scope.launch {
                        delay(350L)
                        localNowPlaying = onReadNowPlaying?.invoke()
                        publishPresenceNow()
                    }
                }
            }

            OrbitRemoteAction.SYNCED_BREATHING -> {
                val active = cmd.payload["active"]?.equals("true", ignoreCase = true) == true
                if (active) {
                    val dur = cmd.payload["duration_sec"]?.toIntOrNull() ?: 64
                    val label = cmd.payload["label"] ?: "Orbit Focus Breath"
                    _activeBreathingSession.value = OrbitSyncedBreathingSession(cmd.cmdId, cmd.sourceDeviceName, label, dur)
                    reportLocalNotice("Focus Breath started by ${cmd.sourceDeviceName}")
                    sendAck(cmd, true, "Breathing synced")
                } else {
                    _activeBreathingSession.value = null
                    sendAck(cmd, true, "Breathing stopped")
                }
            }

            OrbitRemoteAction.AI_OFFLOAD_REQUEST -> {
                sendAck(cmd, false, "NPU AI offload runs on Windows 11")
            }

            OrbitRemoteAction.AI_OFFLOAD_RESULT -> {
                val reqCmdId = cmd.payload["request_cmd_id"] ?: cmd.cmdId
                val engine = cmd.payload["engine"] ?: "Windows AI"
                val text = cmd.payload["text"] ?: ""
                val latency = cmd.payload["latency_ms"]?.toIntOrNull() ?: 0
                _isAiOffloadPending.value = false
                _lastAiOffloadResult.value = OrbitAiOffloadResult(
                    id = cmd.cmdId,
                    requestCmdId = reqCmdId,
                    sourceDeviceName = cmd.sourceDeviceName,
                    engine = engine,
                    text = text,
                    latencyMs = latency
                )
                reportLocalNotice("AI ready ($engine)")
            }

            OrbitRemoteAction.CAMERA_SHUTTER -> {
                val op = cmd.payload["op"] ?: "snap"
                val delaySec = (cmd.payload["delay_sec"]?.toIntOrNull() ?: 0).coerceIn(0, 10)
                _pendingCameraRequest.value = OrbitCameraShutterRequest(
                    id = cmd.cmdId,
                    sourceDeviceKey = cmd.sourceDeviceKey,
                    sourceDeviceName = cmd.sourceDeviceName,
                    op = op,
                    delaySec = delaySec
                )
                reportLocalNotice("Camera ($op) from ${cmd.sourceDeviceName}")
                sendAck(cmd, true, "Camera triggered ($op)")
            }

            OrbitRemoteAction.TORCH_TOGGLE -> {
                val mode = cmd.payload["mode"] ?: "toggle"
                val handler = onTorchCommand
                if (handler != null) {
                    val (ok, torchIsOn, msg) = handler(mode)
                    localTorchOn = torchIsOn
                    publishPresenceNow()
                    activeUserId?.let { upsertLocalDeviceRecord(it, force = false) }
                    sendAck(cmd, ok, msg)
                } else {
                    sendAck(cmd, false, "Torch unavailable on $localDisplayName")
                }
            }

            OrbitRemoteAction.HAPTIC_NUDGE -> {
                val label = cmd.payload["label"] ?: "Ping"
                onHapticNudgeCommand?.invoke(cmd.sourceDeviceName, label)
                reportLocalNotice("Nudge from ${cmd.sourceDeviceName}")
                sendAck(cmd, true, "Nudged")
            }

            OrbitRemoteAction.CAMERA_SHARE -> {
                handleCameraShareCommand(cmd)
            }

            else -> Unit
        }
    }

    private suspend fun handleCameraShareCommand(cmd: OrbitRemoteCommand) {
        val op = cmd.payload["op"] ?: ""
        val sid = cmd.payload["session_id"] ?: ""
        when (op) {
            "invite" -> {
                val token = cmd.payload["camera_token"] ?: ""
                if (sid.isBlank() || token.isBlank()) return
                val facing = cmd.payload["facing"] ?: "back"
                handleIncomingPushCameraInvite(
                    sessionId = sid,
                    cameraToken = token,
                    sourceDeviceKey = cmd.sourceDeviceKey,
                    sourceDeviceName = cmd.sourceDeviceName,
                    facing = facing,
                    platformRaw = cmd.payload["platform"],
                    zoomOptionsRaw = cmd.payload["zoom_options"]
                )
            }
            "accept" -> {
                if (sid != _activeOutgoingCameraSessionId.value) return
                _outgoingCameraViewers.value = _outgoingCameraViewers.value + cmd.sourceDeviceKey
                _latestCameraSenderEvent.value = OrbitCameraShareSenderEvent(
                    id = cmd.cmdId,
                    sessionId = sid,
                    op = "accept",
                    peerDeviceKey = cmd.sourceDeviceKey,
                    peerDeviceName = cmd.sourceDeviceName
                )
                reportLocalNotice("Live on ${cmd.sourceDeviceName}")
            }
            "decline" -> {
                if (sid != _activeOutgoingCameraSessionId.value) return
                _latestCameraSenderEvent.value = OrbitCameraShareSenderEvent(
                    id = cmd.cmdId,
                    sessionId = sid,
                    op = "decline",
                    peerDeviceKey = cmd.sourceDeviceKey,
                    peerDeviceName = cmd.sourceDeviceName
                )
                reportLocalNotice("${cmd.sourceDeviceName} declined camera share")
                if (_outgoingCameraViewers.value.isEmpty()) {
                    stopOutgoingCameraShare()
                }
            }
            "stop" -> {
                if (_pendingCameraInvite.value?.sessionId == sid) {
                    _pendingCameraInvite.value = null
                }
                if (_activeIncomingCameras.value.any { it.sessionId == sid }) {
                    removeIncomingCameraLocalState(sid)
                    if (_activeIncomingCameras.value.isEmpty()) {
                        _isMultiCamDirectorPresented.value = false
                    }
                    releaseLanFastLaneIfAutoEnabled()
                    reportLocalNotice("${cmd.sourceDeviceName} stopped camera share")
                }
                if (sid == _activeOutgoingCameraSessionId.value) {
                    _outgoingCameraViewers.value = _outgoingCameraViewers.value - cmd.sourceDeviceKey
                    if (_outgoingCameraViewers.value.isEmpty()) {
                        _latestCameraSenderEvent.value = OrbitCameraShareSenderEvent(
                            id = cmd.cmdId,
                            sessionId = sid,
                            op = "stop",
                            peerDeviceKey = cmd.sourceDeviceKey,
                            peerDeviceName = cmd.sourceDeviceName
                        )
                        stopOutgoingCameraShare(notifyPeers = false)
                    }
                }
            }
            "control" -> {
                if (sid != _activeOutgoingCameraSessionId.value) return
                _incomingCameraControl.value = OrbitCameraShareControlRequest(
                    id = cmd.cmdId,
                    sessionId = sid,
                    sourceDeviceKey = cmd.sourceDeviceKey,
                    sourceDeviceName = cmd.sourceDeviceName,
                    cmd = cmd.payload["cmd"] ?: "",
                    value = cmd.payload["value"],
                    syncTsMs = cmd.payload["sync_ts_ms"]?.toLongOrNull()
                )
            }
            "status" -> {
                updateIncomingSession(sid) { s ->
                    val rec = cmd.payload["is_recording"]?.let { it == "true" } ?: s.isRecording
                    val recTs = if (rec) {
                        cmd.payload["rec_started_at_ms"]?.toLongOrNull() ?: s.recStartedAtMs
                    } else null
                    val zoomOpts = cmd.payload["zoom_options"]
                        ?.takeIf { it.isNotBlank() }
                        ?.let { OrbitConstellationEngine.parseZoomOptions(it) }
                        ?: s.availableZooms
                    s.copy(
                        facing = cmd.payload["facing"] ?: s.facing,
                        zoom = cmd.payload["zoom"]?.toDoubleOrNull() ?: s.zoom,
                        availableZooms = zoomOpts,
                        torchOn = cmd.payload["torch_on"]?.let { it == "true" } ?: s.torchOn,
                        isRecording = rec,
                        recStartedAtMs = recTs
                    )
                }
            }
        }
    }

    private fun handleIncomingAck(raw: JsonObject) {
        val inner = if (raw.containsKey("cmd_id") && raw.containsKey("device_key")) raw else (raw["payload"]?.jsonObject ?: raw)
        val ack = runCatching { json.decodeFromJsonElement<OrbitCommandAck>(inner) }.getOrNull() ?: return
        if (ack.deviceKey != localDeviceKey) {
            reportLocalNotice("${ack.deviceName}: ${ack.message}", isError = !ack.ok)
        }
    }

    private suspend fun sendSignalingCommand(cmd: OrbitRemoteCommand) {
        if (_lanFastLaneEnabled.value && cmd.targetDeviceKey != "all") {
            val payloadStr = json.encodeToString(cmd)
            lanFastLane.send("cmd", payloadStr, cmd.targetDeviceKey)
        }
        val ch = realtimeChannel ?: return
        runCatching {
            val obj = json.encodeToJsonElement(cmd).jsonObject
            ch.broadcast("cmd", obj)
        }
    }

    private suspend fun sendBroadcastCommand(cmd: OrbitRemoteCommand) {
        if (_lanFastLaneEnabled.value && cmd.targetDeviceKey != "all") {
            val payloadStr = json.encodeToString(cmd)
            if (lanFastLane.send("cmd", payloadStr, cmd.targetDeviceKey)) {
                return
            }
        }
        val ch = realtimeChannel ?: return
        runCatching {
            val obj = json.encodeToJsonElement(cmd).jsonObject
            ch.broadcast("cmd", obj)
        }
    }

    private suspend fun sendAck(cmd: OrbitRemoteCommand, ok: Boolean, message: String) {
        val ack = OrbitCommandAck(cmd.cmdId, localDeviceKey, localDisplayName, ok, message)
        if (_lanFastLaneEnabled.value) {
            val payloadStr = json.encodeToString(ack)
            if (lanFastLane.send("ack", payloadStr, cmd.sourceDeviceKey)) {
                return
            }
        }
        val ch = realtimeChannel ?: return
        runCatching {
            ch.broadcast("ack", json.encodeToJsonElement(ack).jsonObject)
        }
    }

    @Serializable
    private data class DeviceUpsertRow(
        @SerialName("user_id") val userId: String,
        @SerialName("device_key") val deviceKey: String,
        @SerialName("display_name") val displayName: String,
        val platform: String,
        @SerialName("form_factor") val formFactor: String,
        @SerialName("push_provider") val pushProvider: String = "none",
        @SerialName("push_token") val pushToken: String? = null,
        @SerialName("push_env") val pushEnv: String = "production",
        val capabilities: OrbitDeviceCapabilities,
        @SerialName("last_battery_pct") val lastBatteryPct: Int?,
        @SerialName("last_battery_state") val lastBatteryState: String,
        @SerialName("last_state") val lastState: String,
        @SerialName("last_active_module") val lastActiveModule: String,
        @SerialName("last_seen_at") val lastSeenAt: String,
        @SerialName("is_active") val isActive: Boolean = true
    )

    @Serializable
    private data class DropInsertRow(
        val id: String,
        @SerialName("user_id") val userId: String,
        @SerialName("source_device_key") val sourceDeviceKey: String,
        @SerialName("source_device_name") val sourceDeviceName: String,
        @SerialName("target_device_key") val targetDeviceKey: String?,
        @SerialName("drop_type") val dropType: String,
        val title: String?,
        val url: String?,
        @SerialName("content_text") val contentText: String?,
        @SerialName("file_name") val fileName: String? = null,
        @SerialName("file_size") val fileSize: Long? = null,
        @SerialName("mime_type") val mimeType: String? = null,
        @SerialName("storage_path") val storagePath: String? = null,
        @SerialName("lan_token") val lanToken: String? = null,
        val transport: String = "cloud"
    )

    private suspend fun upsertLocalDeviceRecord(userId: String, force: Boolean) {
        val sig = "${localState.wireValue}-${localBatteryPct ?: -1}-${localBatteryState.wireValue}-$localActiveModule-$localLoreenVeil-${localVolumePct ?: -1}-${localIsMuted}-${localTorchOn}"
        val now = System.currentTimeMillis()
        if (!force && (now - lastDbUpsertMs) < 240_000L && sig == lastDbSig) return
        lastDbUpsertMs = now
        lastDbSig = sig

        val row = DeviceUpsertRow(
            userId = userId,
            deviceKey = localDeviceKey,
            displayName = localDisplayName,
            platform = OrbitDevicePlatform.ANDROID.wireValue,
            formFactor = localFormFactor.wireValue,
            pushProvider = localPushProvider,
            pushToken = localPushToken,
            pushEnv = "production",
            capabilities = localCapabilities.copy(
                loreenVeilActive = localLoreenVeil,
                volumePct = localVolumePct,
                isMuted = localIsMuted,
                torchOn = localTorchOn
            ),
            lastBatteryPct = localBatteryPct,
            lastBatteryState = localBatteryState.wireValue,
            lastState = localState.wireValue,
            lastActiveModule = localActiveModule,
            lastSeenAt = Instant.now().toString()
        )
        runCatching {
            clientManager.client.postgrest["orbit_devices"].upsert(row) {
                onConflict = "user_id,device_key"
            }
        }
    }

    private suspend fun fetchDurableFleetAndDrops(userId: String) = coroutineScope {
        val f = async { fetchDurableFleet(userId) }
        val d = async { fetchDurableDrops(userId) }
        f.await()
        d.await()
    }

    private suspend fun fetchDurableFleet(userId: String) {
        runCatching {
            val fetched = clientManager.client.postgrest["orbit_devices"].select {
                filter {
                    eq("user_id", userId)
                    eq("is_active", true)
                }
                order("last_seen_at", Order.DESCENDING)
            }.decodeList<OrbitDeviceRecord>()
            dbRecords = fetched
            rebuildMergedDevices()
        }
    }

    private suspend fun fetchDurableDrops(userId: String) {
        runCatching {
            val nowIso = Instant.now().toString()
            val fetchedDrops = clientManager.client.postgrest["orbit_drops"].select {
                filter {
                    eq("user_id", userId)
                    eq("is_consumed", false)
                    gt("expires_at", nowIso)
                }
                order("created_at", Order.DESCENDING)
                limit(20)
            }.decodeList<OrbitDropItem>()

            fetchedDrops.filter { drop ->
                drop.sourceDeviceKey != localDeviceKey &&
                    (drop.targetDeviceKey == null || drop.targetDeviceKey == "all" || drop.targetDeviceKey == localDeviceKey)
            }.reversed().forEach { prependUniqueDrop(it) }
        }
    }

    private suspend fun insertDurableDrop(
        id: String,
        targetDeviceKey: String?,
        dropType: OrbitDropType,
        title: String?,
        url: String?,
        contentText: String?,
        fileName: String? = null,
        fileSize: Long? = null,
        mimeType: String? = null,
        storagePath: String? = null,
        lanToken: String? = null,
        transport: String = "cloud"
    ) {
        val uid = activeUserId ?: return
        val row = DropInsertRow(
            id = id,
            userId = uid,
            sourceDeviceKey = localDeviceKey,
            sourceDeviceName = localDisplayName,
            targetDeviceKey = if (targetDeviceKey == "all") null else targetDeviceKey,
            dropType = dropType.wireValue,
            title = title,
            url = url,
            contentText = contentText,
            fileName = fileName,
            fileSize = fileSize,
            mimeType = mimeType,
            storagePath = storagePath,
            lanToken = lanToken,
            transport = transport
        )
        runCatching {
            clientManager.client.postgrest["orbit_drops"].insert(row)
        }
    }

    private suspend fun setupDropsRealtime(userId: String) {
        if (dropsChannel != null) return
        runCatching {
            val ch = clientManager.client.channel("orbit_drops_$userId")
            val changes = ch.postgresChangeFlow<PostgresAction>(schema = "public") {
                table = "orbit_drops"
            }
            channelJobs += scope.launch {
                changes.collect {
                    if (System.currentTimeMillis() < localDropPushGuardUntilMs) return@collect
                    dropsRefetchJob?.cancel()
                    dropsRefetchJob = scope.launch {
                        delay(300L)
                        fetchDurableDrops(userId)
                    }
                }
            }
            ch.subscribe(blockUntilSubscribed = false)
            dropsChannel = ch
        }
    }

    private fun rebuildMergedDevices() {
        val merged = OrbitConstellationEngine.mergeFleet(dbRecords, livePresences, localDeviceKey)
        if (_devices.value != merged) {
            _devices.value = merged
        }
        val candidate = OrbitConstellationEngine.selectHandoffCandidate(merged, localDeviceKey)
        if (_activeHandoffCandidate.value != candidate) {
            _activeHandoffCandidate.value = candidate
        }
    }

    private fun destinationLabel(target: String): String {
        if (target == "all") {
            val count = onlineRemoteCount(null)
            return if (count > 0) "Fleet ($count online)" else "Fleet"
        }
        return targetName(target)
    }

    private fun onlineRemoteCount(targetDeviceKey: String?): Int {
        if (!targetDeviceKey.isNullOrBlank() && targetDeviceKey != "all") {
            return if (_devices.value.any { it.deviceKey == targetDeviceKey && it.isOnline }) 1 else 0
        }
        return _devices.value.count { !it.isLocalDevice && it.isOnline }
    }

    private fun truncatedLabel(text: String, limit: Int = 26): String {
        val clean = text.trim()
        return if (clean.length <= limit) clean else clean.take(limit - 1) + "…"
    }

    @Serializable
    private data class RemoteDispatchRequest(
        val action: String,
        @SerialName("source_device_key") val sourceDeviceKey: String,
        @SerialName("source_device_name") val sourceDeviceName: String,
        @SerialName("target_device_key") val targetDeviceKey: String,
        val title: String,
        val body: String,
        @SerialName("cmd_id") val cmdId: String,
        val extra: Map<String, String> = emptyMap()
    )

    @Serializable
    private data class RemoteDispatchResponse(val sent: Int = 0)

    private suspend fun invokeRemoteDispatch(
        action: String,
        targetDeviceKey: String,
        title: String,
        body: String,
        cmdId: String,
        extra: Map<String, String> = emptyMap()
    ): Int = withContext(Dispatchers.IO) {
        val token = clientManager.client.auth.currentAccessTokenOrNull() ?: return@withContext 0
        val payloadJson = json.encodeToString(
            RemoteDispatchRequest(
                action = action,
                sourceDeviceKey = localDeviceKey,
                sourceDeviceName = localDisplayName,
                targetDeviceKey = targetDeviceKey,
                title = title,
                body = body,
                cmdId = cmdId,
                extra = extra
            )
        )
        runCatching {
            val req = Request.Builder()
                .url("${SupabaseClientManager.SUPABASE_URL}/functions/v1/orbit-remote-dispatch")
                .addHeader("Authorization", "Bearer $token")
                .addHeader("apikey", SupabaseClientManager.SUPABASE_ANON_KEY)
                .post(payloadJson.toRequestBody("application/json; charset=utf-8".toMediaType()))
                .build()
            httpClient.newCall(req).execute().use { resp ->
                if (!resp.isSuccessful) return@runCatching 0
                val raw = resp.body?.string().orEmpty()
                json.decodeFromString<RemoteDispatchResponse>(raw).sent
            }
        }.getOrDefault(0)
    }

    private fun recordProcessedCmdId(cmdId: String) {
        processedCmdSet.add(cmdId)
        processedCmdOrder.addLast(cmdId)
        if (processedCmdOrder.size > 100) {
            val removed = processedCmdOrder.removeFirst()
            processedCmdSet.remove(removed)
        }
    }

    private fun prependUniqueDrop(item: OrbitDropItem) {
        val current = _incomingDrops.value
        if (current.none { it.id == item.id }) {
            _incomingDrops.value = (listOf(item) + current).take(25)
        }
    }

    private fun targetName(deviceKey: String): String {
        return _devices.value.firstOrNull { it.deviceKey == deviceKey }?.displayName ?: "Device"
    }
}
