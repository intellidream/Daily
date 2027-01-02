package com.intellidream.daily.wearos.data

import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.os.BatteryManager
import android.os.Build
import android.os.VibrationAttributes
import android.os.VibrationEffect
import android.os.Vibrator
import android.os.VibratorManager
import androidx.compose.runtime.Immutable
import com.google.firebase.messaging.FirebaseMessaging
import io.github.jan.supabase.auth.auth
import io.github.jan.supabase.postgrest.postgrest
import io.github.jan.supabase.postgrest.query.Order
import io.github.jan.supabase.realtime.RealtimeChannel
import io.github.jan.supabase.realtime.broadcast
import io.github.jan.supabase.realtime.broadcastFlow
import io.github.jan.supabase.realtime.channel
import io.github.jan.supabase.realtime.realtime
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.async
import kotlinx.coroutines.coroutineScope
import kotlinx.coroutines.delay
import kotlinx.coroutines.isActive
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import kotlinx.serialization.SerialName
import kotlinx.serialization.Serializable
import kotlinx.serialization.encodeToString
import kotlinx.serialization.json.Json
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.decodeFromJsonElement
import kotlinx.serialization.json.encodeToJsonElement
import kotlinx.serialization.json.intOrNull
import kotlinx.serialization.json.jsonObject
import kotlinx.serialization.json.jsonPrimitive
import java.net.HttpURLConnection
import java.net.URL
import java.time.Instant
import java.util.UUID

@Immutable
data class WearOrbitDropUi(
    val id: String,
    val sourceDeviceKey: String,
    val sourceDeviceName: String,
    val dropType: String,
    val displayPreview: String
)

@Serializable
private data class WearOrbitDropRow(
    val id: String,
    @SerialName("user_id") val userId: String = "",
    @SerialName("source_device_key") val sourceDeviceKey: String = "",
    @SerialName("source_device_name") val sourceDeviceName: String = "Orbit Device",
    @SerialName("target_device_key") val targetDeviceKey: String? = null,
    @SerialName("drop_type") val dropType: String = "quick_note",
    val title: String? = null,
    val url: String? = null,
    @SerialName("content_text") val contentText: String? = null
) {
    fun toUiOrNull(): WearOrbitDropUi? {
        if (dropType == "file") return null
        val generic = setOf("Quick Drop", "Shared Link", "Watch Link", "Watch Drop", "Clipboard Drop", "Clipboard", "Clipboard Link", "Clipboard Text")
        val txt = contentText?.trim()?.takeIf { it.isNotEmpty() }
        val u = url?.trim()?.takeIf { it.isNotEmpty() }
        val t = title?.trim()?.takeIf { it.isNotEmpty() && !generic.contains(it) }
        val preview = when {
            txt != null -> txt
            u != null && t != null && t != u -> "$t · $u"
            u != null -> u
            t != null -> t
            else -> ""
        }
        if (preview.isEmpty()) return null
        return WearOrbitDropUi(
            id = id,
            sourceDeviceKey = sourceDeviceKey,
            sourceDeviceName = sourceDeviceName,
            dropType = dropType,
            displayPreview = preview
        )
    }
}

@Serializable
data class WearOrbitCapabilities(
    @SerialName("can_beam") val canBeam: Boolean = false,
    @SerialName("can_clipboard") val canClipboard: Boolean = true,
    @SerialName("can_screen_director") val canScreenDirector: Boolean = false,
    @SerialName("can_loreen_veil") val canLoreenVeil: Boolean = true,
    @SerialName("can_volume") val canVolume: Boolean = false,
    @SerialName("can_lock") val canLock: Boolean = false,
    @SerialName("can_find_ring") val canFindRing: Boolean = true,
    @SerialName("can_media") val canMedia: Boolean = false,
    @SerialName("can_slides") val canSlides: Boolean = false,
    @SerialName("can_camera_shutter") val canCameraShutter: Boolean = false,
    @SerialName("loreen_veil_active") val loreenVeilActive: Boolean = false,
    @SerialName("volume_pct") val volumePct: Int? = null,
    @SerialName("is_muted") val isMuted: Boolean? = null,
    @SerialName("can_torch") val canTorch: Boolean = false,
    @SerialName("torch_on") val torchOn: Boolean? = null,
    @SerialName("can_nudge") val canNudge: Boolean = true,
    @SerialName("can_shortcuts") val canShortcuts: Boolean = false,
    @SerialName("can_watch_director") val canWatchDirector: Boolean = false
)

@Serializable
data class WearOrbitHandoff(
    val type: String = "prism_tab",
    val title: String = "",
    val url: String? = null
)

@Immutable
@Serializable
data class WearOrbitNowPlaying(
    val title: String = "",
    val artist: String? = null,
    val app: String? = null,
    val status: String = "playing",
    @SerialName("updated_at_ms") val updatedAtMs: Long = 0L
) {
    val isPlaying: Boolean get() = status.equals("playing", ignoreCase = true)
    val hasContent: Boolean get() = title.isNotBlank()
    val displayLine: String
        get() = if (!artist.isNullOrBlank()) "${title.trim()} — ${artist.trim()}" else title.trim()
}

@Serializable
data class WearOrbitPresencePayload(
    @SerialName("device_key") val deviceKey: String,
    @SerialName("display_name") val displayName: String = "Wear OS Watch",
    val platform: String = "wearos",
    @SerialName("form_factor") val formFactor: String = "watch",
    val state: String = "active",
    @SerialName("battery_pct") val batteryPct: Int? = null,
    @SerialName("battery_state") val batteryState: String = "unknown",
    @SerialName("active_module") val activeModule: String? = "constellation",
    val handoff: WearOrbitHandoff? = null,
    @SerialName("now_playing") val nowPlaying: WearOrbitNowPlaying? = null,
    @SerialName("loreen_veil") val loreenVeil: Boolean = false,
    @SerialName("last_interaction_ms") val lastInteractionMs: Long = 0L,
    val capabilities: WearOrbitCapabilities = WearOrbitCapabilities()
)

@Serializable
data class WearOrbitDeviceRecord(
    @SerialName("device_key") val deviceKey: String,
    @SerialName("display_name") val displayName: String,
    val platform: String,
    @SerialName("form_factor") val formFactor: String = "watch",
    @SerialName("last_battery_pct") val lastBatteryPct: Int? = null,
    @SerialName("last_battery_state") val lastBatteryState: String? = null,
    @SerialName("last_state") val lastState: String = "offline",
    @SerialName("last_active_module") val lastActiveModule: String? = null,
    val capabilities: WearOrbitCapabilities = WearOrbitCapabilities(),
    @SerialName("is_active") val isActive: Boolean = true
)

@Serializable
data class WearOrbitCommand(
    @SerialName("cmd_id") val cmdId: String,
    @SerialName("source_device_key") val sourceDeviceKey: String,
    @SerialName("source_device_name") val sourceDeviceName: String,
    @SerialName("target_device_key") val targetDeviceKey: String = "all",
    val action: String,
    val payload: Map<String, String> = emptyMap(),
    @SerialName("issued_at_ms") val issuedAtMs: Long,
    @SerialName("ttl_ms") val ttlMs: Long = 15_000L
)

@Serializable
data class WearOrbitAck(
    @SerialName("cmd_id") val cmdId: String,
    @SerialName("device_key") val deviceKey: String,
    @SerialName("device_name") val deviceName: String,
    val ok: Boolean,
    val message: String
)

@Immutable
@Serializable
data class WearLastControlledDevice(
    val deviceKey: String,
    val displayName: String,
    val platform: String
)

@Immutable
data class WearOrbitDeviceUi(
    val deviceKey: String,
    val displayName: String,
    val platform: String,
    val subtitle: String,
    val batteryLabel: String?,
    val isLowBattery: Boolean,
    val loreenVeil: Boolean,
    val nowPlaying: WearOrbitNowPlaying? = null,
    val volumePct: Int? = null,
    val isMuted: Boolean? = null,
    val canLoreenVeil: Boolean = true,
    val canScreenDirector: Boolean = false,
    val canVolume: Boolean = false,
    val canMedia: Boolean = false,
    val canSlides: Boolean = false,
    val canLock: Boolean = false,
    val canFindRing: Boolean = true,
    val canCameraShutter: Boolean = false,
    val canTorch: Boolean = false,
    val torchOn: Boolean? = null,
    val canNudge: Boolean = true,
    val canShortcuts: Boolean = false,
    val isLocal: Boolean,
    val isOnline: Boolean
)

/**
 * Strictly on-demand Constellation repository for Wear OS.
 * Connects ONLY while ConstellationScreen is active & resumed; auto-disconnects on leave / 30s idle.
 */
class WatchConstellationRepository private constructor(private val context: Context) {

    companion object {
        @Volatile
        private var instance: WatchConstellationRepository? = null

        fun mapWatchModuleToPage(module: String): Int? = when (module.lowercase()) {
            "dashboard", "home" -> 0
            "bubbles" -> 1
            "smokes" -> 2
            "tagdos", "notes" -> 3
            "pulse", "health" -> 4
            "orbit", "hub" -> 5
            "constellation", "mesh" -> 6
            "positron", "code", "coding" -> 7
            "about" -> 8
            else -> null
        }

        fun getInstance(context: Context): WatchConstellationRepository {
            return instance ?: synchronized(this) {
                instance ?: WatchConstellationRepository(context.applicationContext).also { instance = it }
            }
        }
    }

    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.IO)
    private val json = Json {
        ignoreUnknownKeys = true
        encodeDefaults = true
        isLenient = true
    }

    private val prefs by lazy {
        context.getSharedPreferences(WatchSessionManager.PREFS_NAME, Context.MODE_PRIVATE)
    }

    val localDeviceKey: String by lazy {
        val saved = prefs.getString("wear_orbit_device_key_v1", null)
        if (!saved.isNullOrBlank()) saved
        else {
            val fresh = "orbit-wearos-${UUID.randomUUID().toString().lowercase()}"
            prefs.edit().putString("wear_orbit_device_key_v1", fresh).apply()
            fresh
        }
    }

    private val localDisplayName: String = Build.MODEL?.takeIf { it.isNotBlank() } ?: "Wear OS Watch"

    private val _devices = MutableStateFlow<List<WearOrbitDeviceUi>>(emptyList())
    val devices: StateFlow<List<WearOrbitDeviceUi>> = _devices.asStateFlow()

    private val _incomingDrops = MutableStateFlow<List<WearOrbitDropUi>>(emptyList())
    val incomingDrops: StateFlow<List<WearOrbitDropUi>> = _incomingDrops.asStateFlow()

    private val _isConnected = MutableStateFlow(false)
    val isConnected: StateFlow<Boolean> = _isConnected.asStateFlow()

    private val _statusBanner = MutableStateFlow<String?>(null)
    val statusBanner: StateFlow<String?> = _statusBanner.asStateFlow()

    private val _globalLoreenVeilOn = MutableStateFlow(prefs.getBoolean("loreen_veil_enabled", false))
    val globalLoreenVeilOn: StateFlow<Boolean> = _globalLoreenVeilOn.asStateFlow()

    private val _hapticAckPulse = MutableStateFlow(0)
    val hapticAckPulse: StateFlow<Int> = _hapticAckPulse.asStateFlow()

    private val _mutedDevices = MutableStateFlow<Set<String>>(emptySet())
    val mutedDevices: StateFlow<Set<String>> = _mutedDevices.asStateFlow()

    private val _activeBreathingPhase = MutableStateFlow<String?>(null)
    val activeBreathingPhase: StateFlow<String?> = _activeBreathingPhase.asStateFlow()

    private val _lastControlledDevice = MutableStateFlow<WearLastControlledDevice?>(loadLastControlledDevice())
    val lastControlledDevice: StateFlow<WearLastControlledDevice?> = _lastControlledDevice.asStateFlow()

    private val _pendingAutoOpenDevice = MutableStateFlow<WearOrbitDeviceUi?>(null)
    val pendingAutoOpenDevice: StateFlow<WearOrbitDeviceUi?> = _pendingAutoOpenDevice.asStateFlow()

    private val _pendingNavigatePage = MutableStateFlow<Int?>(null)
    val pendingNavigatePage: StateFlow<Int?> = _pendingNavigatePage.asStateFlow()

    fun consumePendingNavigatePage(): Int? {
        val page = _pendingNavigatePage.value
        _pendingNavigatePage.value = null
        return page
    }

    private fun loadLastControlledDevice(): WearLastControlledDevice? {
        val raw = prefs.getString("wear_orbit_last_controlled_device_v1", null) ?: return null
        val decoded = runCatching { json.decodeFromString<WearLastControlledDevice>(raw) }.getOrNull() ?: return null
        return decoded.takeIf { it.deviceKey.isNotBlank() && it.deviceKey != localDeviceKey }
    }

    fun recordLastControlledDevice(device: WearOrbitDeviceUi) {
        if (device.isLocal || device.deviceKey.isBlank() || device.deviceKey == localDeviceKey) return
        val next = WearLastControlledDevice(
            deviceKey = device.deviceKey,
            displayName = device.displayName,
            platform = device.platform
        )
        if (_lastControlledDevice.value != next) {
            _lastControlledDevice.value = next
            runCatching { json.encodeToString(next) }.getOrNull()?.let { encoded ->
                prefs.edit().putString("wear_orbit_last_controlled_device_v1", encoded).apply()
            }
        }
    }

    fun setPendingAutoOpenDevice(device: WearOrbitDeviceUi) {
        _pendingAutoOpenDevice.value = device
    }

    fun consumePendingAutoOpenDevice(): WearOrbitDeviceUi? {
        val pending = _pendingAutoOpenDevice.value
        _pendingAutoOpenDevice.value = null
        return pending
    }

    private var channel: RealtimeChannel? = null
    private val channelJobs = mutableListOf<Job>()
    private var idleJob: Job? = null
    private var breathingJob: Job? = null
    @Volatile
    private var isConnecting: Boolean = false
    private val livePresences = mutableMapOf<String, WearOrbitPresencePayload>()
    private var dbRecords: List<WearOrbitDeviceRecord> = emptyList()
    private val processedCmdOrder = ArrayDeque<String>()
    private val processedCmdSet = mutableSetOf<String>()
    private val lastMuteTapMs = mutableMapOf<String, Long>()
    private val volumeOverrides = mutableMapOf<String, Pair<Int, Long>>()
    private var localPushProvider: String = prefs.getString("wear_orbit_push_provider_v1", "none") ?: "none"
    private var localPushToken: String? = prefs.getString("wear_orbit_push_token_v1", null)
    @Volatile
    private var hasSyncedPushTokenThisSession: Boolean = false

    fun ensurePushTokenSynced() {
        runCatching {
            FirebaseMessaging.getInstance().token.addOnSuccessListener { token ->
                val cleaned = token?.trim().orEmpty()
                if (cleaned.isNotEmpty() && (!hasSyncedPushTokenThisSession || cleaned != localPushToken)) {
                    scope.launch { registerPushToken(cleaned) }
                }
            }
        }
    }

    suspend fun registerPushToken(token: String) {
        val cleaned = token.trim()
        if (cleaned.isEmpty()) return
        localPushProvider = "fcm"
        localPushToken = cleaned
        prefs.edit()
            .putString("wear_orbit_push_provider_v1", "fcm")
            .putString("wear_orbit_push_token_v1", cleaned)
            .apply()
        val userId = WatchSessionManager.getInstance(context).currentUserId.value?.lowercase() ?: return
        upsertWatchRecord(userId)
        hasSyncedPushTokenThisSession = true
    }

    fun onAppResumed() {
        resetIdleDisconnectTimer()
        scope.launch { connectOnDemand() }
    }

    fun onAppPaused() {
        idleJob?.cancel()
        idleJob = null
        scope.launch { disconnect() }
    }

    fun keepAlive() {
        resetIdleDisconnectTimer()
        if (!_isConnected.value && !isConnecting) {
            scope.launch { connectOnDemand() }
        }
    }

    fun onScreenActive() {
        onAppResumed()
    }

    fun onScreenInactive() {
        // KeepRealtime connected across watch pages while app is in foreground;
        // lifecycle disconnect happens on ON_PAUSE or 120s foreground idle timeout.
    }

    fun refreshNow() {
        resetIdleDisconnectTimer()
        scope.launch {
            if (!_isConnected.value) connectOnDemand()
            else {
                fetchDurableFleet()
                fetchDurableDrops()
            }
        }
    }

    private fun resetIdleDisconnectTimer() {
        idleJob?.cancel()
        idleJob = scope.launch {
            delay(120_000L)
            disconnect()
        }
    }

    private suspend fun connectOnDemand() {
        if (isConnecting) return
        val sessionMgr = WatchSessionManager.getInstance(context)
        val userId = sessionMgr.currentUserId.value?.lowercase() ?: return
        val client = sessionMgr.supabaseClient

        if (channel != null && _isConnected.value) {
            publishPresence(channel!!)
            return
        }

        isConnecting = true
        try {
            disconnect()
            fetchDurableFleet()
            fetchDurableDrops()

            runCatching {
                val ch = client.channel("orbit_remote:$userId") {
                    presence { key = localDeviceKey }
                }
                val presenceFlow = ch.presenceChangeFlow()
                val cmdFlow = ch.broadcastFlow<JsonObject>(event = "cmd")
                val ackFlow = ch.broadcastFlow<JsonObject>(event = "ack")

                channelJobs += scope.launch {
                    presenceFlow.collect { action ->
                        val joins = action.joins.values.mapNotNull { p ->
                            runCatching { json.decodeFromJsonElement<WearOrbitPresencePayload>(p.state) }.getOrNull()
                        }.filter { it.deviceKey.isNotBlank() }
                        val leaves = action.leaves.values.mapNotNull { p ->
                            runCatching { json.decodeFromJsonElement<WearOrbitPresencePayload>(p.state) }.getOrNull()
                        }.filter { it.deviceKey.isNotBlank() }
                        val joinedKeys = joins.map { it.deviceKey }.toSet()
                        leaves.forEach { leave ->
                            if (leave.deviceKey != localDeviceKey && !joinedKeys.contains(leave.deviceKey)) {
                                livePresences.remove(leave.deviceKey)
                            }
                        }
                        joins.forEach { join ->
                            livePresences[join.deviceKey] = join
                        }
                        rebuildDevices()
                    }
                }

                channelJobs += scope.launch {
                    cmdFlow.collect { handleIncomingCommand(it) }
                }
                channelJobs += scope.launch {
                    ackFlow.collect { handleIncomingAck(it) }
                }

                ch.subscribe(blockUntilSubscribed = true)
                channel = ch
                _isConnected.value = true
                if (_statusBanner.value?.startsWith("Offline:") == true) {
                    _statusBanner.value = null
                }
                publishPresence(ch)
                ensurePushTokenSynced()
                upsertWatchRecord(userId)
                fetchDurableFleet()
                fetchDurableDrops()
            }.onFailure { err ->
                _isConnected.value = false
                _statusBanner.value = "Offline: ${err.message?.take(32) ?: "retry"}"
            }
        } finally {
            isConnecting = false
        }
    }

    suspend fun disconnect() {
        channelJobs.forEach { it.cancel() }
        channelJobs.clear()
        val ch = channel
        channel = null
        if (ch != null) {
            val client = WatchSessionManager.getInstance(context).supabaseClient
            runCatching { ch.untrack() }
            runCatching { client.realtime.removeChannel(ch) }
        }
        _isConnected.value = false
    }

    suspend fun broadcastLoreenVeilAll(enabled: Boolean) {
        resetIdleDisconnectTimer()
        _globalLoreenVeilOn.value = enabled
        prefs.edit().putBoolean("loreen_veil_enabled", enabled).apply()
        if (!_isConnected.value) connectOnDemand()

        val cmd = WearOrbitCommand(
            cmdId = UUID.randomUUID().toString().lowercase(),
            sourceDeviceKey = localDeviceKey,
            sourceDeviceName = localDisplayName,
            targetDeviceKey = "all",
            action = "loreen_veil_set",
            payload = mapOf("enabled" to enabled.toString()),
            issuedAtMs = System.currentTimeMillis(),
            ttlMs = 30_000L
        )
        sendBroadcast(cmd)
        _statusBanner.value = if (enabled) "Veil sent to fleet" else "Unveiled fleet"
    }

    suspend fun toggleLoreenVeilOnDevice(targetKey: String, enabled: Boolean) {
        resetIdleDisconnectTimer()
        if (!_isConnected.value) connectOnDemand()
        val cmd = WearOrbitCommand(
            cmdId = UUID.randomUUID().toString().lowercase(),
            sourceDeviceKey = localDeviceKey,
            sourceDeviceName = localDisplayName,
            targetDeviceKey = targetKey,
            action = "loreen_veil_set",
            payload = mapOf("enabled" to enabled.toString()),
            issuedAtMs = System.currentTimeMillis(),
            ttlMs = 30_000L
        )
        sendBroadcast(cmd)
    }

    suspend fun sendScreenDirector(module: String, targetKey: String) {
        resetIdleDisconnectTimer()
        if (!_isConnected.value) connectOnDemand()
        val cmdId = UUID.randomUUID().toString().lowercase()
        val cmd = WearOrbitCommand(
            cmdId = cmdId,
            sourceDeviceKey = localDeviceKey,
            sourceDeviceName = localDisplayName,
            targetDeviceKey = targetKey,
            action = "screen_director",
            payload = mapOf("module" to module),
            issuedAtMs = System.currentTimeMillis(),
            ttlMs = 15_000L
        )
        val targetDev = _devices.value.firstOrNull { it.deviceKey == targetKey }
        val isWatchTarget = targetDev?.platform == "watchos" || targetDev?.platform == "wearos"
        if (isWatchTarget) {
            coroutineScope {
                val b = async { sendBroadcast(cmd) }
                val p = async {
                    invokeRemoteDispatch(
                        action = "screen_director",
                        targetKey = targetKey,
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
            sendBroadcast(cmd)
        }
        _statusBanner.value = "→ ${module.replaceFirstChar { it.uppercase() }} ✓"
    }

    suspend fun sendFindPing(targetKey: String) {
        resetIdleDisconnectTimer()
        if (!_isConnected.value) connectOnDemand()
        val cmdId = UUID.randomUUID().toString().lowercase()
        val cmd = WearOrbitCommand(
            cmdId = cmdId,
            sourceDeviceKey = localDeviceKey,
            sourceDeviceName = localDisplayName,
            targetDeviceKey = targetKey,
            action = "find_ping",
            payload = mapOf("title" to "Find My Device"),
            issuedAtMs = System.currentTimeMillis(),
            ttlMs = 30_000L
        )
        _statusBanner.value = "Ringing device..."
        _hapticAckPulse.value += 1
        coroutineScope {
            val b = async { sendBroadcast(cmd) }
            val p = async {
                invokeRemoteDispatch(
                    action = "find_ping",
                    targetKey = targetKey,
                    title = "Find My Device",
                    body = "$localDisplayName is ringing this device",
                    cmdId = cmdId
                )
            }
            b.await()
            val sent = p.await()
            _statusBanner.value = if (sent > 0) "Ring sent (Push ✓)" else "Ring sent (Live)"
        }
    }

    suspend fun toggleMute(targetKey: String) {
        val nextMuted = !_mutedDevices.value.contains(targetKey)
        lastMuteTapMs[targetKey] = System.currentTimeMillis()
        _mutedDevices.value = if (nextMuted) {
            _mutedDevices.value + targetKey
        } else {
            _mutedDevices.value - targetKey
        }
        sendVolume(muted = if (nextMuted) "true" else "false", targetKey = targetKey)
    }

    suspend fun sendVolume(level: Int? = null, delta: Int? = null, muted: String? = null, targetKey: String) {
        resetIdleDisconnectTimer()
        if (!_isConnected.value) connectOnDemand()
        val nowMs = System.currentTimeMillis()
        val mutedLower = muted?.lowercase()
        when {
            mutedLower == "true" -> {
                lastMuteTapMs[targetKey] = nowMs
                _mutedDevices.value = _mutedDevices.value + targetKey
            }
            mutedLower == "false" -> {
                lastMuteTapMs[targetKey] = nowMs
                _mutedDevices.value = _mutedDevices.value - targetKey
            }
            (delta ?: 0) > 0 || (level ?: 0) > 0 -> {
                lastMuteTapMs[targetKey] = nowMs
                _mutedDevices.value = _mutedDevices.value - targetKey
            }
        }
        if (level != null) {
            volumeOverrides[targetKey] = level.coerceIn(0, 100) to nowMs
        }
        val payload = buildMap {
            if (level != null) put("level", level.coerceIn(0, 100).toString())
            if (delta != null) put("delta", delta.toString())
            if (!muted.isNullOrBlank()) put("muted", muted)
        }
        val cmd = WearOrbitCommand(
            cmdId = UUID.randomUUID().toString().lowercase(),
            sourceDeviceKey = localDeviceKey,
            sourceDeviceName = localDisplayName,
            targetDeviceKey = targetKey,
            action = "volume_set",
            payload = payload,
            issuedAtMs = System.currentTimeMillis(),
            ttlMs = 10_000L
        )
        sendBroadcast(cmd)
        _statusBanner.value = when {
            mutedLower == "true" -> "Muted"
            mutedLower == "false" -> "Unmuted"
            muted != null -> "Mute toggled"
            delta != null -> "Vol ${if (delta >= 0) "+" else ""}$delta%"
            else -> "Vol ${level ?: 0}%"
        }
    }

    suspend fun sendMedia(op: String, targetKey: String) {
        resetIdleDisconnectTimer()
        if (!_isConnected.value) connectOnDemand()
        val cmd = WearOrbitCommand(
            cmdId = UUID.randomUUID().toString().lowercase(),
            sourceDeviceKey = localDeviceKey,
            sourceDeviceName = localDisplayName,
            targetDeviceKey = targetKey,
            action = "media_toggle",
            payload = mapOf("op" to op),
            issuedAtMs = System.currentTimeMillis(),
            ttlMs = 10_000L
        )
        sendBroadcast(cmd)
        _statusBanner.value = "Media $op"
    }

    suspend fun sendSlide(direction: String, targetKey: String) {
        resetIdleDisconnectTimer()
        if (!_isConnected.value) connectOnDemand()
        val cmd = WearOrbitCommand(
            cmdId = UUID.randomUUID().toString().lowercase(),
            sourceDeviceKey = localDeviceKey,
            sourceDeviceName = localDisplayName,
            targetDeviceKey = targetKey,
            action = "slide_step",
            payload = mapOf("direction" to direction),
            issuedAtMs = System.currentTimeMillis(),
            ttlMs = 10_000L
        )
        sendBroadcast(cmd)
        _statusBanner.value = "Slide $direction"
    }

    suspend fun sendLockDevice(targetKey: String) {
        resetIdleDisconnectTimer()
        if (!_isConnected.value) connectOnDemand()
        val cmd = WearOrbitCommand(
            cmdId = UUID.randomUUID().toString().lowercase(),
            sourceDeviceKey = localDeviceKey,
            sourceDeviceName = localDisplayName,
            targetDeviceKey = targetKey,
            action = "lock_device",
            payload = emptyMap(),
            issuedAtMs = System.currentTimeMillis(),
            ttlMs = 10_000L
        )
        sendBroadcast(cmd)
        _statusBanner.value = "Lock sent"
    }

    suspend fun sendSyncedBreathing(active: Boolean, durationSec: Int = 64) {
        resetIdleDisconnectTimer()
        if (active) startLocalBreathingCadence(durationSec) else stopLocalBreathing()
        if (!_isConnected.value) connectOnDemand()
        val cmd = WearOrbitCommand(
            cmdId = UUID.randomUUID().toString().lowercase(),
            sourceDeviceKey = localDeviceKey,
            sourceDeviceName = localDisplayName,
            targetDeviceKey = "all",
            action = "synced_breathing",
            payload = mapOf(
                "active" to active.toString(),
                "duration_sec" to durationSec.toString(),
                "label" to "Orbit Focus Breath"
            ),
            issuedAtMs = System.currentTimeMillis(),
            ttlMs = 15_000L
        )
        sendBroadcast(cmd)
        _statusBanner.value = if (active) "Focus Breath (${durationSec}s)" else "Breath stopped"
    }

    fun stopLocalBreathing() {
        breathingJob?.cancel()
        breathingJob = null
        _activeBreathingPhase.value = null
    }

    private fun startLocalBreathingCadence(durationSec: Int) {
        stopLocalBreathing()
        val cycles = (durationSec.coerceAtLeast(16)) / 16
        breathingJob = scope.launch {
            val vibrator = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) {
                (context.getSystemService(Context.VIBRATOR_MANAGER_SERVICE) as? VibratorManager)?.defaultVibrator
            } else {
                @Suppress("DEPRECATION")
                context.getSystemService(Context.VIBRATOR_SERVICE) as? Vibrator
            }
            val phases = listOf(
                "Inhale · 4s" to 180L,
                "Hold · 4s" to 60L,
                "Exhale · 4s" to 260L,
                "Hold · 4s" to 60L
            )
            repeat(cycles.coerceAtLeast(1)) {
                for ((label, ms) in phases) {
                    if (!isActive) return@launch
                    _activeBreathingPhase.value = label
                    runCatching {
                        val eff = VibrationEffect.createOneShot(ms, VibrationEffect.DEFAULT_AMPLITUDE)
                        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
                            vibrator?.vibrate(
                                eff,
                                VibrationAttributes.Builder().setUsage(VibrationAttributes.USAGE_ALARM).build()
                            )
                        } else {
                            vibrator?.vibrate(eff)
                        }
                    }
                    delay(4000L)
                }
            }
            _activeBreathingPhase.value = null
        }
    }

    suspend fun sendCameraShutter(op: String, delaySec: Int, targetKey: String) {
        resetIdleDisconnectTimer()
        if (!_isConnected.value) connectOnDemand()
        val cmd = WearOrbitCommand(
            cmdId = UUID.randomUUID().toString().lowercase(),
            sourceDeviceKey = localDeviceKey,
            sourceDeviceName = localDisplayName,
            targetDeviceKey = targetKey,
            action = "camera_shutter",
            payload = mapOf("op" to op, "delay_sec" to delaySec.coerceIn(0, 10).toString()),
            issuedAtMs = System.currentTimeMillis(),
            ttlMs = 15_000L
        )
        sendBroadcast(cmd)
        _statusBanner.value = "Shutter ($op) sent"
    }

    suspend fun sendTorchToggle(mode: String = "toggle", targetKey: String) {
        resetIdleDisconnectTimer()
        if (!_isConnected.value) connectOnDemand()
        val cmd = WearOrbitCommand(
            cmdId = UUID.randomUUID().toString().lowercase(),
            sourceDeviceKey = localDeviceKey,
            sourceDeviceName = localDisplayName,
            targetDeviceKey = targetKey,
            action = "torch_toggle",
            payload = mapOf("mode" to mode),
            issuedAtMs = System.currentTimeMillis(),
            ttlMs = 10_000L
        )
        sendBroadcast(cmd)
        _statusBanner.value = "Torch sent ✓"
    }

    suspend fun sendHapticNudge(label: String = "Ping", targetKey: String) {
        resetIdleDisconnectTimer()
        if (!_isConnected.value) connectOnDemand()
        val cmdId = UUID.randomUUID().toString().lowercase()
        val cmd = WearOrbitCommand(
            cmdId = cmdId,
            sourceDeviceKey = localDeviceKey,
            sourceDeviceName = localDisplayName,
            targetDeviceKey = targetKey,
            action = "haptic_nudge",
            payload = mapOf("label" to label),
            issuedAtMs = System.currentTimeMillis(),
            ttlMs = 15_000L
        )
        coroutineScope {
            val b = async { sendBroadcast(cmd) }
            val p = async {
                invokeRemoteDispatch(
                    action = "haptic_nudge",
                    targetKey = targetKey,
                    title = "Nudge · $localDisplayName",
                    body = label,
                    cmdId = cmdId
                )
            }
            b.await()
            val sent = p.await()
            _statusBanner.value = if (sent > 0) "Nudge sent (Push ✓)" else "Nudge sent ✓"
        }
    }

    fun handleIncomingNudge(sourceName: String, cmdId: String) {
        if (processedCmdSet.contains(cmdId)) return
        processedCmdSet.add(cmdId)
        processedCmdOrder.addLast(cmdId)
        if (processedCmdOrder.size > 50) processedCmdSet.remove(processedCmdOrder.removeFirst())
        _statusBanner.value = "Nudge: $sourceName"
        val vibrator = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) {
            (context.getSystemService(Context.VIBRATOR_MANAGER_SERVICE) as? VibratorManager)?.defaultVibrator
        } else {
            @Suppress("DEPRECATION")
            context.getSystemService(Context.VIBRATOR_SERVICE) as? Vibrator
        }
        vibrator?.vibrate(
            VibrationEffect.createWaveform(longArrayOf(0L, 65L, 90L, 90L), intArrayOf(0, 180, 0, 240), -1)
        )
    }

    fun applyRemoteScreenDirector(module: String, sourceName: String, cmdId: String): Boolean {
        val mapped = mapWatchModuleToPage(module) ?: return false
        if (!processedCmdSet.contains(cmdId)) {
            processedCmdSet.add(cmdId)
            processedCmdOrder.addLast(cmdId)
            if (processedCmdOrder.size > 50) processedCmdSet.remove(processedCmdOrder.removeFirst())
        }
        _pendingNavigatePage.value = mapped
        _statusBanner.value = "$sourceName → $module"
        return true
    }

    suspend fun sendShortcutRun(name: String, targetKey: String) {
        val trimmed = name.trim()
        if (trimmed.isEmpty()) return
        resetIdleDisconnectTimer()
        if (!_isConnected.value) connectOnDemand()
        val cmd = WearOrbitCommand(
            cmdId = UUID.randomUUID().toString().lowercase(),
            sourceDeviceKey = localDeviceKey,
            sourceDeviceName = localDisplayName,
            targetDeviceKey = targetKey,
            action = "shortcut_run",
            payload = mapOf("name" to trimmed),
            issuedAtMs = System.currentTimeMillis(),
            ttlMs = 15_000L
        )
        sendBroadcast(cmd)
        _statusBanner.value = "$trimmed ✓"
    }

    private fun buildPresencePayload(): WearOrbitPresencePayload {
        val (pct, batState) = readBattery()
        return WearOrbitPresencePayload(
            deviceKey = localDeviceKey,
            displayName = localDisplayName,
            platform = "wearos",
            formFactor = "watch",
            state = "active",
            batteryPct = pct,
            batteryState = batState,
            activeModule = "constellation",
            handoff = null,
            loreenVeil = _globalLoreenVeilOn.value,
            lastInteractionMs = System.currentTimeMillis(),
            capabilities = WearOrbitCapabilities(
                canBeam = false,
                canClipboard = false,
                canScreenDirector = false,
                canLoreenVeil = false,
                canVolume = false,
                canLock = false,
                canFindRing = true,
                canMedia = false,
                canSlides = false,
                canCameraShutter = false,
                loreenVeilActive = _globalLoreenVeilOn.value,
                canTorch = false,
                canNudge = true,
                canShortcuts = false,
                canWatchDirector = true
            )
        )
    }

    private suspend fun publishPresence(ch: RealtimeChannel) {
        val payload = buildPresencePayload()
        livePresences[localDeviceKey] = payload
        rebuildDevices()
        runCatching { ch.track(json.encodeToJsonElement(payload).jsonObject) }
    }

    private suspend fun handleIncomingCommand(raw: JsonObject) {
        val inner = if (raw.containsKey("cmd_id") || raw.containsKey("action")) raw else (raw["payload"]?.jsonObject ?: raw)
        val cmd = runCatching { json.decodeFromJsonElement<WearOrbitCommand>(inner) }.getOrNull() ?: return
        val now = System.currentTimeMillis()
        if (cmd.sourceDeviceKey == localDeviceKey) return
        if (cmd.targetDeviceKey != "all" && cmd.targetDeviceKey != localDeviceKey) return
        if (processedCmdSet.contains(cmd.cmdId) || (now - cmd.issuedAtMs) > cmd.ttlMs) return

        processedCmdSet.add(cmd.cmdId)
        processedCmdOrder.addLast(cmd.cmdId)
        if (processedCmdOrder.size > 50) processedCmdSet.remove(processedCmdOrder.removeFirst())

        if (cmd.action == "loreen_veil_set") {
            val enabled = cmd.payload["enabled"]?.equals("true", ignoreCase = true) == true
            _globalLoreenVeilOn.value = enabled
            prefs.edit().putBoolean("loreen_veil_enabled", enabled).apply()
            val ch = channel ?: return
            val ack = WearOrbitAck(cmd.cmdId, localDeviceKey, localDisplayName, true, if (enabled) "Veiled" else "Unveiled")
            runCatching { ch.broadcast("ack", json.encodeToJsonElement(ack).jsonObject) }
        } else if (cmd.action == "find_ping") {
            _statusBanner.value = "Ringing from ${cmd.sourceDeviceName}"
            _hapticAckPulse.value += 1
            WearFindRinger.startRinging(context, cmd.sourceDeviceName)
            val ch = channel ?: return
            val ack = WearOrbitAck(cmd.cmdId, localDeviceKey, localDisplayName, true, "Ringing Watch")
            runCatching { ch.broadcast("ack", json.encodeToJsonElement(ack).jsonObject) }
        } else if (cmd.action == "synced_breathing") {
            val active = cmd.payload["active"]?.equals("true", ignoreCase = true) == true
            if (active) {
                val dur = cmd.payload["duration_sec"]?.toIntOrNull() ?: 64
                startLocalBreathingCadence(dur)
                _statusBanner.value = "Breath: ${cmd.sourceDeviceName}"
            } else {
                stopLocalBreathing()
            }
            val ch = channel ?: return
            val ack = WearOrbitAck(cmd.cmdId, localDeviceKey, localDisplayName, true, if (active) "Breathing synced" else "Breathing stopped")
            runCatching { ch.broadcast("ack", json.encodeToJsonElement(ack).jsonObject) }
        } else if (cmd.action == "screen_director") {
            val mod = cmd.payload["module"]?.lowercase().orEmpty()
            val switched = applyRemoteScreenDirector(mod, cmd.sourceDeviceName, cmd.cmdId)
            val ch = channel ?: return
            val ack = WearOrbitAck(cmd.cmdId, localDeviceKey, localDisplayName, switched, if (switched) "Switched to $mod" else "Unsupported on watch")
            runCatching { ch.broadcast("ack", json.encodeToJsonElement(ack).jsonObject) }
        } else if (cmd.action == "haptic_nudge") {
            handleIncomingNudge(cmd.sourceDeviceName, cmd.cmdId)
            val ch = channel ?: return
            val ack = WearOrbitAck(cmd.cmdId, localDeviceKey, localDisplayName, true, "Nudged")
            runCatching { ch.broadcast("ack", json.encodeToJsonElement(ack).jsonObject) }
        } else if (cmd.action == "orbit_drop") {
            val dropType = cmd.payload["drop_type"] ?: "quick_note"
            if (dropType == "file") return
            val dropId = cmd.payload["drop_id"] ?: UUID.randomUUID().toString().lowercase()
            val row = WearOrbitDropRow(
                id = dropId,
                sourceDeviceKey = cmd.sourceDeviceKey,
                sourceDeviceName = cmd.sourceDeviceName,
                targetDeviceKey = if (cmd.targetDeviceKey == "all") null else cmd.targetDeviceKey,
                dropType = dropType,
                title = cmd.payload["title"],
                url = cmd.payload["url"],
                contentText = cmd.payload["text"]
            )
            val ui = row.toUiOrNull()
            if (ui != null && _incomingDrops.value.none { it.id == ui.id }) {
                _incomingDrops.value = (listOf(ui) + _incomingDrops.value).take(12)
                _statusBanner.value = "${ui.sourceDeviceName}: ${ui.displayPreview.take(36)}"
                _hapticAckPulse.value += 1
            }
            val ch = channel ?: return
            val ack = WearOrbitAck(cmd.cmdId, localDeviceKey, localDisplayName, true, "Drop received")
            runCatching { ch.broadcast("ack", json.encodeToJsonElement(ack).jsonObject) }
        }
    }

    private fun handleIncomingAck(raw: JsonObject) {
        val inner = if (raw.containsKey("cmd_id") && raw.containsKey("device_key")) raw else (raw["payload"]?.jsonObject ?: raw)
        val ack = runCatching { json.decodeFromJsonElement<WearOrbitAck>(inner) }.getOrNull() ?: return
        if (ack.deviceKey != localDeviceKey) {
            if (ack.ok) {
                val msg = ack.message.lowercase()
                if (msg.contains("unmuted")) {
                    _mutedDevices.value = _mutedDevices.value - ack.deviceKey
                } else if (msg.contains("muted")) {
                    _mutedDevices.value = _mutedDevices.value + ack.deviceKey
                }
                if (msg.startsWith("volume ")) {
                    val parsedVol = msg.removePrefix("volume ").substringBefore("%").trim().toIntOrNull()
                    if (parsedVol != null) {
                        volumeOverrides[ack.deviceKey] = parsedVol.coerceIn(0, 100) to System.currentTimeMillis()
                        rebuildDevices()
                    }
                }
            }
            _statusBanner.value = "${ack.deviceName}: ${ack.message}"
            _hapticAckPulse.value += 1
        }
    }

    private suspend fun sendBroadcast(cmd: WearOrbitCommand) {
        if (cmd.targetDeviceKey != "all" && cmd.targetDeviceKey != localDeviceKey) {
            _devices.value.firstOrNull { it.deviceKey == cmd.targetDeviceKey }?.let {
                recordLastControlledDevice(it)
            }
        }
        val ch = channel ?: return
        runCatching { ch.broadcast("cmd", json.encodeToJsonElement(cmd).jsonObject) }
    }

    @Serializable
    private data class UpsertDeviceRow(
        @SerialName("user_id") val userId: String,
        @SerialName("device_key") val deviceKey: String,
        @SerialName("display_name") val displayName: String,
        val platform: String,
        @SerialName("form_factor") val formFactor: String,
        @SerialName("push_provider") val pushProvider: String = "none",
        @SerialName("push_token") val pushToken: String? = null,
        @SerialName("push_env") val pushEnv: String = "production",
        val capabilities: WearOrbitCapabilities,
        @SerialName("last_battery_pct") val lastBatteryPct: Int?,
        @SerialName("last_battery_state") val lastBatteryState: String,
        @SerialName("last_state") val lastState: String,
        @SerialName("last_active_module") val lastActiveModule: String,
        @SerialName("last_seen_at") val lastSeenAt: String,
        @SerialName("is_active") val isActive: Boolean = true
    )

    private suspend fun upsertWatchRecord(userId: String) {
        val p = buildPresencePayload()
        val row = UpsertDeviceRow(
            userId = userId,
            deviceKey = localDeviceKey,
            displayName = localDisplayName,
            platform = "wearos",
            formFactor = "watch",
            pushProvider = localPushProvider,
            pushToken = localPushToken,
            pushEnv = "production",
            capabilities = p.capabilities,
            lastBatteryPct = p.batteryPct,
            lastBatteryState = p.batteryState,
            lastState = "active",
            lastActiveModule = "constellation",
            lastSeenAt = Instant.now().toString()
        )
        runCatching {
            WatchSessionManager.getInstance(context).supabaseClient.postgrest["orbit_devices"]
                .upsert(row) { onConflict = "user_id,device_key" }
        }
    }

    @Serializable
    private data class WearDispatchPayload(
        val action: String,
        @SerialName("source_device_key") val sourceDeviceKey: String,
        @SerialName("source_device_name") val sourceDeviceName: String,
        @SerialName("target_device_key") val targetDeviceKey: String,
        val title: String,
        val body: String,
        @SerialName("cmd_id") val cmdId: String,
        val extra: Map<String, String> = emptyMap()
    )

    private suspend fun invokeRemoteDispatch(
        action: String,
        targetKey: String,
        title: String,
        body: String,
        cmdId: String,
        extra: Map<String, String> = emptyMap()
    ): Int = withContext(Dispatchers.IO) {
        val mgr = WatchSessionManager.getInstance(context)
        val token = mgr.supabaseClient.auth.currentAccessTokenOrNull() ?: return@withContext -1
        val bodyStr = json.encodeToString(
            WearDispatchPayload(
                action = action,
                sourceDeviceKey = localDeviceKey,
                sourceDeviceName = localDisplayName,
                targetDeviceKey = targetKey,
                title = title,
                body = body,
                cmdId = cmdId,
                extra = extra
            )
        )
        runCatching {
            val conn = (URL("https://akkfouifxztnfwwiclwg.supabase.co/functions/v1/orbit-remote-dispatch").openConnection() as HttpURLConnection).apply {
                requestMethod = "POST"
                connectTimeout = 8000
                readTimeout = 8000
                doOutput = true
                setRequestProperty("Content-Type", "application/json")
                setRequestProperty("Authorization", "Bearer $token")
                setRequestProperty("apikey", "sb_publishable_6FzrRSdmsH4arDhZS09PSQ_QK_I31DG")
            }
            conn.outputStream.use { it.write(bodyStr.toByteArray(Charsets.UTF_8)) }
            val code = conn.responseCode
            val sent = if (code in 200..299) {
                val respText = conn.inputStream.bufferedReader().use { it.readText() }
                runCatching {
                    json.parseToJsonElement(respText).jsonObject["sent"]?.jsonPrimitive?.intOrNull ?: 0
                }.getOrDefault(0)
            } else {
                -1
            }
            conn.disconnect()
            sent
        }.getOrDefault(-1)
    }

    @Serializable
    private data class InsertWearDropRow(
        val id: String,
        @SerialName("user_id") val userId: String,
        @SerialName("source_device_key") val sourceDeviceKey: String,
        @SerialName("source_device_name") val sourceDeviceName: String,
        @SerialName("target_device_key") val targetDeviceKey: String?,
        @SerialName("drop_type") val dropType: String,
        val title: String?,
        val url: String?,
        @SerialName("content_text") val contentText: String?
    )

    suspend fun sendQuickDrop(text: String, targetKey: String?) {
        val trimmed = text.trim()
        if (trimmed.isEmpty()) return
        resetIdleDisconnectTimer()
        if (!_isConnected.value) connectOnDemand()

        val target = targetKey ?: "all"
        val dropId = UUID.randomUUID().toString().lowercase()
        val isUrl = trimmed.startsWith("http://", true) || trimmed.startsWith("https://", true)
        val dropType = if (isUrl) "link" else "quick_note"
        val payload = buildMap {
            put("drop_type", dropType)
            put("drop_id", dropId)
            if (isUrl) put("url", trimmed) else put("text", trimmed)
        }
        val cmd = WearOrbitCommand(
            cmdId = UUID.randomUUID().toString().lowercase(),
            sourceDeviceKey = localDeviceKey,
            sourceDeviceName = localDisplayName,
            targetDeviceKey = target,
            action = "orbit_drop",
            payload = payload,
            issuedAtMs = System.currentTimeMillis(),
            ttlMs = 30_000L
        )
        val notifTitle = "${if (isUrl) "Link Drop" else "Quick Note"} · $localDisplayName"
        val notifBody = if (trimmed.length > 240) trimmed.take(239) + "…" else trimmed
        val pushExtra = buildMap {
            put("drop_id", dropId)
            put("drop_type", dropType)
            if (isUrl) put("url", trimmed) else put("text", trimmed.take(400))
        }
        coroutineScope {
            val b = async { sendBroadcast(cmd) }
            val d = async {
                val mgr = WatchSessionManager.getInstance(context)
                val uid = mgr.currentUserId.value?.lowercase()
                if (!uid.isNullOrBlank()) {
                    runCatching {
                        mgr.supabaseClient.postgrest["orbit_drops"].insert(
                            InsertWearDropRow(
                                id = dropId,
                                userId = uid,
                                sourceDeviceKey = localDeviceKey,
                                sourceDeviceName = localDisplayName,
                                targetDeviceKey = if (target == "all") null else target,
                                dropType = dropType,
                                title = null,
                                url = if (isUrl) trimmed else null,
                                contentText = if (isUrl) null else trimmed
                            )
                        )
                    }
                }
            }
            val p = async {
                invokeRemoteDispatch(
                    action = "wake_drop",
                    targetKey = target,
                    title = notifTitle,
                    body = notifBody,
                    cmdId = dropId,
                    extra = pushExtra
                )
            }
            b.await()
            d.await()
            val sent = p.await()
            _statusBanner.value = if (sent > 0) "Drop sent (Push ✓)" else "Drop sent ✓"
        }
    }

    suspend fun consumeDrop(dropId: String) {
        _incomingDrops.value = _incomingDrops.value.filterNot { it.id == dropId }
        val mgr = WatchSessionManager.getInstance(context)
        val uid = mgr.currentUserId.value?.lowercase() ?: return
        runCatching {
            mgr.supabaseClient.postgrest["orbit_drops"].update({ set("is_consumed", true) }) {
                filter {
                    eq("id", dropId)
                    eq("user_id", uid)
                }
            }
        }
    }

    fun handleIncomingPushDrop(
        dropId: String,
        sourceDeviceKey: String,
        sourceDeviceName: String,
        dropType: String,
        title: String?,
        body: String?,
        url: String?
    ) {
        if (sourceDeviceKey == localDeviceKey || dropType == "file") return
        val row = WearOrbitDropRow(
            id = dropId,
            sourceDeviceKey = sourceDeviceKey,
            sourceDeviceName = sourceDeviceName,
            dropType = dropType,
            title = title,
            url = url,
            contentText = body
        )
        val ui = row.toUiOrNull()
        if (ui != null && _incomingDrops.value.none { it.id == ui.id }) {
            _incomingDrops.value = (listOf(ui) + _incomingDrops.value).take(12)
            _statusBanner.value = "${ui.sourceDeviceName}: ${ui.displayPreview.take(36)}"
        }
        scope.launch { fetchDurableDrops() }
    }

    private suspend fun fetchDurableDrops() {
        val sessionMgr = WatchSessionManager.getInstance(context)
        val userId = sessionMgr.currentUserId.value?.lowercase() ?: return
        runCatching {
            val rows = sessionMgr.supabaseClient.postgrest["orbit_drops"].select {
                filter {
                    eq("user_id", userId)
                    eq("is_consumed", false)
                    neq("drop_type", "file")
                }
                order("created_at", Order.DESCENDING)
                limit(10)
            }.decodeList<WearOrbitDropRow>()

            val filtered = rows.filter { drop ->
                drop.sourceDeviceKey != localDeviceKey
                    && (drop.targetDeviceKey == null || drop.targetDeviceKey == "all" || drop.targetDeviceKey == localDeviceKey)
            }.mapNotNull { it.toUiOrNull() }

            val merged = (_incomingDrops.value + filtered)
                .distinctBy { it.id }
                .take(12)
            _incomingDrops.value = merged
        }
    }

    private suspend fun fetchDurableFleet() {
        val sessionMgr = WatchSessionManager.getInstance(context)
        val userId = sessionMgr.currentUserId.value?.lowercase() ?: return
        runCatching {
            dbRecords = sessionMgr.supabaseClient.postgrest["orbit_devices"].select {
                filter {
                    eq("user_id", userId)
                    eq("is_active", true)
                }
                order("last_seen_at", Order.DESCENDING)
            }.decodeList<WearOrbitDeviceRecord>()
            rebuildDevices()
        }
    }

    private fun rebuildDevices() {
        val nowMs = System.currentTimeMillis()
        val updatedMuted = _mutedDevices.value.toMutableSet()
        val map = linkedMapOf<String, WearOrbitDeviceUi>()
        for (r in dbRecords) {
            if (!r.isActive) continue
            val isLocal = r.deviceKey == localDeviceKey
            val bat = r.lastBatteryPct
            val dbVol = r.capabilities.volumePct
            val overrideEntry = volumeOverrides[r.deviceKey]
            val resolvedVol = if (overrideEntry != null && (nowMs - overrideEntry.second) < 10_000L) overrideEntry.first else dbVol
            val resolvedMuted = r.capabilities.isMuted
            if (!isLocal && resolvedMuted != null && (nowMs - (lastMuteTapMs[r.deviceKey] ?: 0L)) >= 2_500L) {
                if (resolvedMuted) updatedMuted.add(r.deviceKey) else updatedMuted.remove(r.deviceKey)
            }
            map[r.deviceKey] = WearOrbitDeviceUi(
                deviceKey = r.deviceKey,
                displayName = if (isLocal) "$localDisplayName (This)" else r.displayName,
                platform = r.platform,
                subtitle = if (isLocal) "Active" else "Offline",
                batteryLabel = bat?.let { if (r.lastBatteryState == "charging") "⚡$it%" else "$it%" },
                isLowBattery = bat != null && bat <= 15,
                loreenVeil = isLocal && _globalLoreenVeilOn.value,
                volumePct = resolvedVol,
                isMuted = resolvedMuted,
                canLoreenVeil = r.capabilities.canLoreenVeil,
                canScreenDirector = r.capabilities.canScreenDirector,
                canVolume = r.capabilities.canVolume,
                canMedia = r.capabilities.canMedia,
                canSlides = r.capabilities.canSlides,
                canLock = r.capabilities.canLock,
                canFindRing = r.capabilities.canFindRing,
                canCameraShutter = r.capabilities.canCameraShutter,
                canTorch = r.capabilities.canTorch,
                torchOn = r.capabilities.torchOn,
                canNudge = r.capabilities.canNudge,
                canShortcuts = r.capabilities.canShortcuts,
                isLocal = isLocal,
                isOnline = false
            )
        }
        for ((key, p) in livePresences) {
            val dk = p.deviceKey.ifBlank { key }
            val isLocal = dk == localDeviceKey
            val existing = map[dk]
            val online = isLocal || p.state != "offline"
            val modPart = if (online && !p.activeModule.isNullOrBlank()) " · ${p.activeModule}" else ""
            val stateLabel = p.state.replaceFirstChar { it.uppercase() }
            val bat = p.batteryPct
            val liveVol = p.capabilities.volumePct ?: existing?.volumePct
            val overrideEntry = volumeOverrides[dk]
            val resolvedVol = if (overrideEntry != null && (nowMs - overrideEntry.second) < 10_000L) overrideEntry.first else liveVol
            val resolvedMuted = p.capabilities.isMuted ?: existing?.isMuted
            if (!isLocal && resolvedMuted != null && (nowMs - (lastMuteTapMs[dk] ?: 0L)) >= 2_500L) {
                if (resolvedMuted) updatedMuted.add(dk) else updatedMuted.remove(dk)
            }
            map[dk] = WearOrbitDeviceUi(
                deviceKey = dk,
                displayName = if (isLocal) "${p.displayName} (This)" else p.displayName,
                platform = p.platform,
                subtitle = "$stateLabel$modPart",
                batteryLabel = bat?.let { if (p.batteryState == "charging") "⚡$it%" else "$it%" },
                isLowBattery = bat != null && bat <= 15,
                loreenVeil = p.loreenVeil,
                nowPlaying = p.nowPlaying,
                volumePct = resolvedVol,
                isMuted = resolvedMuted,
                canLoreenVeil = p.capabilities.canLoreenVeil,
                canScreenDirector = p.capabilities.canScreenDirector,
                canVolume = p.capabilities.canVolume,
                canMedia = p.capabilities.canMedia,
                canSlides = p.capabilities.canSlides,
                canLock = p.capabilities.canLock,
                canFindRing = p.capabilities.canFindRing,
                canCameraShutter = p.capabilities.canCameraShutter,
                canTorch = p.capabilities.canTorch,
                torchOn = p.capabilities.torchOn ?: existing?.torchOn,
                canNudge = p.capabilities.canNudge,
                canShortcuts = p.capabilities.canShortcuts,
                isLocal = isLocal,
                isOnline = online
            )
        }
        if (updatedMuted != _mutedDevices.value) {
            _mutedDevices.value = updatedMuted
        }
        val sorted = map.values.sortedWith { lhs, rhs ->
            when {
                lhs.isLocal != rhs.isLocal -> if (lhs.isLocal) -1 else 1
                lhs.isOnline != rhs.isOnline -> if (lhs.isOnline) -1 else 1
                else -> lhs.displayName.compareTo(rhs.displayName)
            }
        }
        _devices.value = sorted
        prefs.edit().putInt("constellation_online_count", sorted.count { it.isOnline }).apply()
    }

    private fun readBattery(): Pair<Int?, String> {
        val intent = context.registerReceiver(null, IntentFilter(Intent.ACTION_BATTERY_CHANGED))
            ?: return Pair(null, "unknown")
        val level = intent.getIntExtra(BatteryManager.EXTRA_LEVEL, -1)
        val scale = intent.getIntExtra(BatteryManager.EXTRA_SCALE, -1)
        val pct = if (level >= 0 && scale > 0) ((level * 100f) / scale).toInt() else null
        val status = intent.getIntExtra(BatteryManager.EXTRA_STATUS, -1)
        val batState = when (status) {
            BatteryManager.BATTERY_STATUS_CHARGING -> "charging"
            BatteryManager.BATTERY_STATUS_FULL -> "full"
            BatteryManager.BATTERY_STATUS_DISCHARGING,
            BatteryManager.BATTERY_STATUS_NOT_CHARGING -> "unplugged"
            else -> "unknown"
        }
        return Pair(pct, batState)
    }
}
