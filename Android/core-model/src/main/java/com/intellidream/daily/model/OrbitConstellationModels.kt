package com.intellidream.daily.model

import kotlinx.serialization.KSerializer
import kotlinx.serialization.SerialName
import kotlinx.serialization.Serializable
import kotlinx.serialization.descriptors.PrimitiveKind
import kotlinx.serialization.descriptors.PrimitiveSerialDescriptor
import kotlinx.serialization.descriptors.SerialDescriptor
import kotlinx.serialization.encoding.Decoder
import kotlinx.serialization.encoding.Encoder
import java.security.MessageDigest

@Serializable(with = OrbitDevicePlatformSerializer::class)
enum class OrbitDevicePlatform(val wireValue: String, val displayLabel: String) {
    @SerialName("ios") IOS("ios", "iOS"),
    @SerialName("android") ANDROID("android", "Android"),
    @SerialName("macos") MACOS("macos", "macOS"),
    @SerialName("windows") WINDOWS("windows", "Windows 11"),
    @SerialName("watchos") WATCHOS("watchos", "watchOS"),
    @SerialName("wearos") WEAROS("wearos", "Wear OS"),
    @SerialName("linux") LINUX("linux", "Linux")
}

object OrbitDevicePlatformSerializer : KSerializer<OrbitDevicePlatform> {
    override val descriptor: SerialDescriptor =
        PrimitiveSerialDescriptor("OrbitDevicePlatform", PrimitiveKind.STRING)

    override fun serialize(encoder: Encoder, value: OrbitDevicePlatform) {
        encoder.encodeString(value.wireValue)
    }

    override fun deserialize(decoder: Decoder): OrbitDevicePlatform {
        val raw = runCatching { decoder.decodeString() }.getOrDefault("").trim()
        return OrbitDevicePlatform.entries.firstOrNull {
            it.wireValue.equals(raw, ignoreCase = true)
        } ?: OrbitDevicePlatform.WINDOWS
    }
}

@Serializable
enum class OrbitDeviceFormFactor(val wireValue: String) {
    @SerialName("phone") PHONE("phone"),
    @SerialName("foldable") FOLDABLE("foldable"),
    @SerialName("desktop") DESKTOP("desktop"),
    @SerialName("watch") WATCH("watch")
}

@Serializable
enum class OrbitActivityState(val wireValue: String, val displayLabel: String) {
    @SerialName("active") ACTIVE("active", "Active"),
    @SerialName("idle") IDLE("idle", "Idle"),
    @SerialName("locked") LOCKED("locked", "Locked"),
    @SerialName("background") BACKGROUND("background", "Standby"),
    @SerialName("offline") OFFLINE("offline", "Offline");

    val isOnlineInConstellation: Boolean
        get() = this != OFFLINE
}

@Serializable
enum class OrbitBatteryState(val wireValue: String) {
    @SerialName("charging") CHARGING("charging"),
    @SerialName("full") FULL("full"),
    @SerialName("unplugged") UNPLUGGED("unplugged"),
    @SerialName("unknown") UNKNOWN("unknown")
}

@Serializable
data class OrbitDeviceCapabilities(
    @SerialName("can_beam") val canBeam: Boolean = true,
    @SerialName("can_clipboard") val canClipboard: Boolean = true,
    @SerialName("can_screen_director") val canScreenDirector: Boolean = true,
    @SerialName("can_loreen_veil") val canLoreenVeil: Boolean = true,
    @SerialName("can_volume") val canVolume: Boolean = false,
    @SerialName("can_lock") val canLock: Boolean = false,
    @SerialName("can_find_ring") val canFindRing: Boolean = true,
    @SerialName("can_media") val canMedia: Boolean = false,
    @SerialName("can_slides") val canSlides: Boolean = false,
    @SerialName("can_ai_offload") val canAiOffload: Boolean = false,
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
data class OrbitHandoffContext(
    val type: String = "prism_tab",
    val title: String,
    val url: String? = null
)

@Serializable
data class OrbitNowPlaying(
    val title: String = "",
    val artist: String? = null,
    val app: String? = null,
    val status: String = "playing",
    @SerialName("updated_at_ms") val updatedAtMs: Long = 0L
) {
    val isPlaying: Boolean
        get() = status.equals("playing", ignoreCase = true)

    val hasContent: Boolean
        get() = title.isNotBlank()

    val displayLine: String
        get() = if (!artist.isNullOrBlank()) "${title.trim()} — ${artist.trim()}" else title.trim()
}

@Serializable
data class OrbitPresencePayload(
    @SerialName("device_key") val deviceKey: String,
    @SerialName("display_name") val displayName: String = "Orbit Device",
    val platform: OrbitDevicePlatform = OrbitDevicePlatform.ANDROID,
    @SerialName("form_factor") val formFactor: OrbitDeviceFormFactor = OrbitDeviceFormFactor.PHONE,
    val state: OrbitActivityState = OrbitActivityState.ACTIVE,
    @SerialName("battery_pct") val batteryPct: Int? = null,
    @SerialName("battery_state") val batteryState: OrbitBatteryState = OrbitBatteryState.UNKNOWN,
    @SerialName("active_module") val activeModule: String? = null,
    val handoff: OrbitHandoffContext? = null,
    @SerialName("now_playing") val nowPlaying: OrbitNowPlaying? = null,
    @SerialName("loreen_veil") val loreenVeil: Boolean = false,
    @SerialName("last_interaction_ms") val lastInteractionMs: Long = 0L,
    val capabilities: OrbitDeviceCapabilities = OrbitDeviceCapabilities()
)

@Serializable
data class OrbitDeviceRecord(
    val id: String,
    @SerialName("user_id") val userId: String,
    @SerialName("device_key") val deviceKey: String,
    @SerialName("display_name") val displayName: String,
    val platform: OrbitDevicePlatform,
    @SerialName("form_factor") val formFactor: OrbitDeviceFormFactor,
    @SerialName("push_provider") val pushProvider: String = "none",
    @SerialName("push_token") val pushToken: String? = null,
    @SerialName("push_env") val pushEnv: String = "production",
    @SerialName("apns_topic") val apnsTopic: String? = null,
    @SerialName("live_activity_token") val liveActivityToken: String? = null,
    val capabilities: OrbitDeviceCapabilities = OrbitDeviceCapabilities(),
    @SerialName("last_battery_pct") val lastBatteryPct: Int? = null,
    @SerialName("last_battery_state") val lastBatteryState: OrbitBatteryState? = null,
    @SerialName("last_state") val lastState: OrbitActivityState = OrbitActivityState.OFFLINE,
    @SerialName("last_active_module") val lastActiveModule: String? = null,
    @SerialName("last_seen_at") val lastSeenAt: String = "",
    @SerialName("is_active") val isActive: Boolean = true
)

@Serializable
enum class OrbitDropType(val wireValue: String, val displayLabel: String) {
    @SerialName("prism_beam") PRISM_BEAM("prism_beam", "Prism Beam"),
    @SerialName("clipboard_text") CLIPBOARD_TEXT("clipboard_text", "Clipboard Drop"),
    @SerialName("link") LINK("link", "Link Drop"),
    @SerialName("quick_note") QUICK_NOTE("quick_note", "Quick Note"),
    @SerialName("file") FILE("file", "File Drop")
}

@Serializable
data class OrbitDropItem(
    val id: String,
    @SerialName("user_id") val userId: String = "",
    @SerialName("source_device_key") val sourceDeviceKey: String,
    @SerialName("source_device_name") val sourceDeviceName: String,
    @SerialName("target_device_key") val targetDeviceKey: String? = null,
    @SerialName("drop_type") val dropType: OrbitDropType = OrbitDropType.CLIPBOARD_TEXT,
    val title: String? = null,
    val url: String? = null,
    @SerialName("content_text") val contentText: String? = null,
    @SerialName("file_name") val fileName: String? = null,
    @SerialName("file_size") val fileSize: Long? = null,
    @SerialName("mime_type") val mimeType: String? = null,
    @SerialName("storage_path") val storagePath: String? = null,
    @SerialName("lan_token") val lanToken: String? = null,
    val transport: String? = null,
    @SerialName("is_consumed") val isConsumed: Boolean = false,
    @SerialName("created_at") val createdAt: String = "",
    @SerialName("expires_at") val expiresAt: String = ""
) {
    val formattedFileSize: String
        get() {
            val bytes = fileSize ?: return "0 B"
            return when {
                bytes >= 1024L * 1024L * 1024L -> String.format("%.1f GB", bytes / (1024.0 * 1024.0 * 1024.0))
                bytes >= 1024L * 1024L -> String.format("%.1f MB", bytes / (1024.0 * 1024.0))
                bytes >= 1024L -> "${bytes / 1024L} KB"
                else -> "$bytes B"
            }
        }

    val displayPreview: String
        get() {
            val generic = setOf("Quick Drop", "Shared Link", "Watch Link", "Watch Drop", "Clipboard Drop", "Clipboard", "Clipboard Link", "Clipboard Text")
            return when (dropType) {
                OrbitDropType.FILE -> {
                    val name = fileName?.trim()?.takeIf { it.isNotEmpty() } ?: title?.trim()?.takeIf { it.isNotEmpty() } ?: "File"
                    val sizePart = if ((fileSize ?: 0L) > 0L) " · $formattedFileSize" else ""
                    val viaPart = when (transport) {
                        "lan" -> " · LAN"
                        "cloud" -> " · Cloud"
                        else -> ""
                    }
                    "$name$sizePart$viaPart"
                }
                OrbitDropType.QUICK_NOTE, OrbitDropType.CLIPBOARD_TEXT -> {
                    contentText?.trim()?.takeIf { it.isNotEmpty() }
                        ?: url?.trim()?.takeIf { it.isNotEmpty() }
                        ?: title?.trim().orEmpty()
                }
                OrbitDropType.LINK, OrbitDropType.PRISM_BEAM -> {
                    val t = title?.trim()
                    val u = url?.trim()
                    if (!t.isNullOrEmpty() && !generic.contains(t) && !u.isNullOrEmpty() && t != u) {
                        "$t · $u"
                    } else {
                        u?.takeIf { it.isNotEmpty() }
                            ?: contentText?.trim()?.takeIf { it.isNotEmpty() }
                            ?: t.orEmpty()
                    }
                }
            }
        }

    val notificationTitle: String
        get() = "${if (dropType == OrbitDropType.FILE) "File" else dropType.displayLabel} · $sourceDeviceName"

    val notificationBody: String
        get() {
            val body = displayPreview.trim()
            if (body.isEmpty()) return "New item from $sourceDeviceName"
            return if (body.length > 240) body.take(239) + "…" else body
        }
}

data class OrbitConstellationDevice(
    val deviceKey: String,
    val displayName: String,
    val platform: OrbitDevicePlatform,
    val formFactor: OrbitDeviceFormFactor,
    val state: OrbitActivityState,
    val batteryPct: Int?,
    val batteryState: OrbitBatteryState,
    val activeModule: String?,
    val handoff: OrbitHandoffContext?,
    val nowPlaying: OrbitNowPlaying? = null,
    val loreenVeil: Boolean,
    val lastInteractionMs: Long,
    val capabilities: OrbitDeviceCapabilities,
    val isLocalDevice: Boolean,
    val isLiveConnected: Boolean
) {
    val isOnline: Boolean
        get() = isLiveConnected && state.isOnlineInConstellation

    val isActiveNow: Boolean
        get() = isLiveConnected && state == OrbitActivityState.ACTIVE
}

@Serializable
enum class OrbitRemoteAction(val wireValue: String) {
    @SerialName("loreen_veil_set") LOREEN_VEIL_SET("loreen_veil_set"),
    @SerialName("prism_beam") PRISM_BEAM("prism_beam"),
    @SerialName("orbit_drop") ORBIT_DROP("orbit_drop"),
    @SerialName("screen_director") SCREEN_DIRECTOR("screen_director"),
    @SerialName("synced_breathing") SYNCED_BREATHING("synced_breathing"),
    @SerialName("find_ping") FIND_PING("find_ping"),
    @SerialName("volume_set") VOLUME_SET("volume_set"),
    @SerialName("media_toggle") MEDIA_TOGGLE("media_toggle"),
    @SerialName("lock_device") LOCK_DEVICE("lock_device"),
    @SerialName("slide_step") SLIDE_STEP("slide_step"),
    @SerialName("shortcut_run") SHORTCUT_RUN("shortcut_run"),
    @SerialName("ai_offload_request") AI_OFFLOAD_REQUEST("ai_offload_request"),
    @SerialName("ai_offload_result") AI_OFFLOAD_RESULT("ai_offload_result"),
    @SerialName("camera_shutter") CAMERA_SHUTTER("camera_shutter"),
    @SerialName("torch_toggle") TORCH_TOGGLE("torch_toggle"),
    @SerialName("haptic_nudge") HAPTIC_NUDGE("haptic_nudge"),
    @SerialName("camera_share") CAMERA_SHARE("camera_share")
}

@Serializable
data class OrbitRemoteCommand(
    @SerialName("cmd_id") val cmdId: String,
    @SerialName("source_device_key") val sourceDeviceKey: String,
    @SerialName("source_device_name") val sourceDeviceName: String,
    @SerialName("target_device_key") val targetDeviceKey: String = "all",
    val action: OrbitRemoteAction,
    val payload: Map<String, String> = emptyMap(),
    @SerialName("issued_at_ms") val issuedAtMs: Long,
    @SerialName("ttl_ms") val ttlMs: Long = 15_000L
)

@Serializable
data class OrbitCommandAck(
    @SerialName("cmd_id") val cmdId: String,
    @SerialName("device_key") val deviceKey: String,
    @SerialName("device_name") val deviceName: String,
    val ok: Boolean,
    val message: String
)

data class OrbitFindRingAlert(
    val id: String,
    val sourceDeviceKey: String,
    val sourceDeviceName: String,
    val startedAtMs: Long = System.currentTimeMillis()
)

data class OrbitSyncedBreathingSession(
    val id: String,
    val sourceDeviceName: String,
    val label: String,
    val durationSec: Int,
    val startedAtMs: Long = System.currentTimeMillis()
)

data class OrbitAiOffloadResult(
    val id: String,
    val requestCmdId: String,
    val sourceDeviceName: String,
    val engine: String,
    val text: String,
    val latencyMs: Int = 0,
    val receivedAtMs: Long = System.currentTimeMillis()
)

data class OrbitCameraShutterRequest(
    val id: String,
    val sourceDeviceKey: String,
    val sourceDeviceName: String,
    val op: String = "snap",
    val delaySec: Int = 0,
    val receivedAtMs: Long = System.currentTimeMillis()
)

data class OrbitCameraShareInvite(
    val sessionId: String,
    val cameraToken: String,
    val sourceDeviceKey: String,
    val sourceDeviceName: String,
    val sourcePlatform: OrbitDevicePlatform = OrbitDevicePlatform.ANDROID,
    val facing: String = "back",
    val availableZooms: List<Double> = listOf(1.0, 2.0),
    val receivedAtMs: Long = System.currentTimeMillis()
) {
    val id: String get() = sessionId
}

data class OrbitCameraStreamSession(
    val sessionId: String,
    val cameraToken: String,
    val deviceKey: String,
    val deviceName: String,
    val platform: OrbitDevicePlatform,
    val facing: String = "back",
    val zoom: Double = 1.0,
    val availableZooms: List<Double> = listOf(1.0, 2.0),
    val torchOn: Boolean = false,
    val isRecording: Boolean = false,
    val recStartedAtMs: Long? = null,
    val fps: Int = 0,
    val isConnected: Boolean = false,
    val statusText: String = "Connecting LAN..."
) {
    val id: String get() = sessionId
}

data class OrbitCameraShareControlRequest(
    val id: String,
    val sessionId: String,
    val sourceDeviceKey: String,
    val sourceDeviceName: String,
    val cmd: String,
    val value: String? = null,
    val syncTsMs: Long? = null
)

data class OrbitCameraShareSenderEvent(
    val id: String,
    val sessionId: String,
    val op: String,
    val peerDeviceKey: String,
    val peerDeviceName: String
)

enum class OrbitBatteryGuardianEvent(val wireValue: String) {
    LOW_BATTERY("low_battery"),
    CHARGED_FULL("charged_full")
}

data class OrbitBatteryGuardianState(
    val lowAlertSent: Boolean = false,
    val fullAlertSent: Boolean = false,
    val lastSentAtMs: Long = 0L
)

object OrbitConstellationEngine {
    fun shouldProcessCommand(
        command: OrbitRemoteCommand,
        localDeviceKey: String,
        nowMs: Long,
        processedCmdIds: Set<String>
    ): Boolean {
        if (command.sourceDeviceKey == localDeviceKey) return false
        if (command.targetDeviceKey != "all" && command.targetDeviceKey != localDeviceKey) return false
        if (processedCmdIds.contains(command.cmdId)) return false
        val ageMs = nowMs - command.issuedAtMs
        if (ageMs > command.ttlMs || ageMs < -60_000L) return false
        return true
    }

    fun mergeFleet(
        dbRecords: List<OrbitDeviceRecord>,
        livePresences: Map<String, OrbitPresencePayload>,
        localDeviceKey: String
    ): List<OrbitConstellationDevice> {
        val merged = linkedMapOf<String, OrbitConstellationDevice>()

        for (record in dbRecords) {
            if (!record.isActive) continue
            merged[record.deviceKey] = OrbitConstellationDevice(
                deviceKey = record.deviceKey,
                displayName = record.displayName,
                platform = record.platform,
                formFactor = record.formFactor,
                state = if (record.deviceKey == localDeviceKey) OrbitActivityState.ACTIVE else OrbitActivityState.OFFLINE,
                batteryPct = record.lastBatteryPct,
                batteryState = record.lastBatteryState ?: OrbitBatteryState.UNKNOWN,
                activeModule = record.lastActiveModule,
                handoff = null,
                nowPlaying = null,
                loreenVeil = record.capabilities.loreenVeilActive,
                lastInteractionMs = 0L,
                capabilities = record.capabilities,
                isLocalDevice = record.deviceKey == localDeviceKey,
                isLiveConnected = false
            )
        }

        for ((key, presence) in livePresences) {
            val deviceKey = presence.deviceKey.ifBlank { key }
            merged[deviceKey] = OrbitConstellationDevice(
                deviceKey = deviceKey,
                displayName = presence.displayName,
                platform = presence.platform,
                formFactor = presence.formFactor,
                state = presence.state,
                batteryPct = presence.batteryPct,
                batteryState = presence.batteryState,
                activeModule = presence.activeModule,
                handoff = presence.handoff,
                nowPlaying = presence.nowPlaying,
                loreenVeil = presence.loreenVeil,
                lastInteractionMs = presence.lastInteractionMs,
                capabilities = presence.capabilities,
                isLocalDevice = deviceKey == localDeviceKey,
                isLiveConnected = true
            )
        }

        return merged.values.sortedWith { lhs, rhs ->
            when {
                lhs.isLocalDevice != rhs.isLocalDevice -> if (lhs.isLocalDevice) -1 else 1
                lhs.isOnline != rhs.isOnline -> if (lhs.isOnline) -1 else 1
                (lhs.state == OrbitActivityState.ACTIVE) != (rhs.state == OrbitActivityState.ACTIVE) ->
                    if (lhs.state == OrbitActivityState.ACTIVE) -1 else 1
                lhs.lastInteractionMs != rhs.lastInteractionMs -> rhs.lastInteractionMs.compareTo(lhs.lastInteractionMs)
                else -> lhs.deviceKey.compareTo(rhs.deviceKey)
            }
        }
    }

    fun selectActiveMediaDevice(
        devices: List<OrbitConstellationDevice>,
        preferredDeviceKey: String? = null
    ): OrbitConstellationDevice? {
        val active = devices.filter { it.isOnline && it.nowPlaying?.hasContent == true }
        if (active.isEmpty()) return null

        if (!preferredDeviceKey.isNullOrBlank()) {
            active.firstOrNull { it.deviceKey.equals(preferredDeviceKey, ignoreCase = true) }?.let { return it }
        }

        return active.sortedWith(
            compareByDescending<OrbitConstellationDevice> { it.nowPlaying?.isPlaying == true }
                .thenByDescending { it.nowPlaying?.updatedAtMs ?: 0L }
                .thenByDescending { it.isLocalDevice }
        ).firstOrNull()
    }

    fun applyPresenceDiff(
        current: Map<String, OrbitPresencePayload>,
        joins: List<OrbitPresencePayload>,
        leaves: List<OrbitPresencePayload>,
        localDeviceKey: String
    ): Map<String, OrbitPresencePayload> {
        val joinedKeys = joins.map { it.deviceKey }.filter { it.isNotBlank() }.toSet()
        val next = LinkedHashMap(current)
        for (leave in leaves) {
            if (leave.deviceKey.isNotBlank() &&
                leave.deviceKey != localDeviceKey &&
                !joinedKeys.contains(leave.deviceKey)
            ) {
                next.remove(leave.deviceKey)
            }
        }
        for (join in joins) {
            if (join.deviceKey.isNotBlank()) {
                next[join.deviceKey] = join
            }
        }
        return next
    }

    fun evaluateBatteryGuardian(
        pct: Int?,
        batteryState: OrbitBatteryState,
        state: OrbitBatteryGuardianState,
        nowMs: Long = System.currentTimeMillis(),
        cooldownMs: Long = 2_700_000L
    ): Pair<OrbitBatteryGuardianEvent?, OrbitBatteryGuardianState> {
        if (pct == null) return null to state
        var lowSent = state.lowAlertSent
        var fullSent = state.fullAlertSent
        var lastSent = state.lastSentAtMs

        if (pct >= 25 || batteryState == OrbitBatteryState.CHARGING || batteryState == OrbitBatteryState.FULL) {
            lowSent = false
        }
        if (batteryState == OrbitBatteryState.UNPLUGGED && pct <= 92) {
            fullSent = false
        }

        val cooldownElapsed = (nowMs - lastSent) >= cooldownMs
        if (batteryState == OrbitBatteryState.UNPLUGGED && pct <= 15 && !lowSent && cooldownElapsed) {
            return OrbitBatteryGuardianEvent.LOW_BATTERY to OrbitBatteryGuardianState(
                lowAlertSent = true,
                fullAlertSent = fullSent,
                lastSentAtMs = nowMs
            )
        }
        if ((batteryState == OrbitBatteryState.CHARGING || batteryState == OrbitBatteryState.FULL) && pct >= 99 && !fullSent && cooldownElapsed) {
            return OrbitBatteryGuardianEvent.CHARGED_FULL to OrbitBatteryGuardianState(
                lowAlertSent = lowSent,
                fullAlertSent = true,
                lastSentAtMs = nowMs
            )
        }
        return null to OrbitBatteryGuardianState(
            lowAlertSent = lowSent,
            fullAlertSent = fullSent,
            lastSentAtMs = lastSent
        )
    }

    fun clampVolumePercent(level: Int?, delta: Int?, current: Int): Int {
        return level?.coerceIn(0, 100) ?: (current + (delta ?: 0)).coerceIn(0, 100)
    }

    fun selectHandoffCandidate(
        devices: List<OrbitConstellationDevice>,
        localDeviceKey: String
    ): OrbitConstellationDevice? {
        return devices
            .filter {
                it.deviceKey != localDeviceKey &&
                    it.isOnline &&
                    it.handoff != null &&
                    it.handoff.title.isNotBlank()
            }
            .maxByOrNull { it.lastInteractionMs }
    }

    fun computeLanAuthToken(userId: String): String {
        val input = "${userId.trim().lowercase()}:orbit-lan-v1"
        val digest = MessageDigest.getInstance("SHA-256").digest(input.toByteArray(Charsets.UTF_8))
        return digest.joinToString("") { "%02x".format(it) }.take(32)
    }

    fun sanitizeAiPrompt(raw: String): String {
        val trimmed = raw.trim()
        return if (trimmed.length <= 600) trimmed else trimmed.take(600)
    }

    fun cameraFeedSlug(displayName: String): String {
        val normalized = java.text.Normalizer.normalize(displayName, java.text.Normalizer.Form.NFD)
            .replace("\\p{Mn}+".toRegex(), "")
            .lowercase()
        val sb = StringBuilder()
        var prevDash = false
        for (ch in normalized) {
            if (ch in 'a'..'z' || ch in '0'..'9') {
                sb.append(ch)
                prevDash = false
            } else if (sb.isNotEmpty() && !prevDash) {
                sb.append('-')
                prevDash = true
            }
            if (sb.length >= 24) break
        }
        val res = sb.toString().trimEnd('-')
        return res.ifEmpty { "cam" }
    }

    fun parseZoomOptions(raw: String?): List<Double> {
        if (raw.isNullOrBlank()) return listOf(1.0, 2.0)
        val parsed = raw.split(",").mapNotNull { it.trim().toDoubleOrNull() }.filter { it in 0.4..10.0 }
        return parsed.ifEmpty { listOf(1.0) }
    }

    fun formatZoomLabel(factor: Double): String {
        val rounded = kotlin.math.round(factor * 10.0) / 10.0
        return if (kotlin.math.abs(rounded - kotlin.math.round(rounded)) < 0.05) {
            "${kotlin.math.round(rounded).toInt()}x"
        } else {
            String.format(java.util.Locale.US, "%.1fx", rounded)
        }
    }
}
