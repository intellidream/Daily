package com.intellidream.daily.wearos.data

import android.content.Context
import android.os.Build
import androidx.compose.runtime.Immutable
import io.github.jan.supabase.auth.auth
import io.github.jan.supabase.postgrest.postgrest
import io.github.jan.supabase.postgrest.query.Columns
import io.github.jan.supabase.postgrest.query.Order
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.withContext
import kotlinx.serialization.SerialName
import kotlinx.serialization.Serializable
import kotlinx.serialization.encodeToString
import kotlinx.serialization.json.Json
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.buildJsonObject
import kotlinx.serialization.json.put
import java.net.HttpURLConnection
import java.net.URL
import java.util.UUID

private const val SUPABASE_URL = "https://akkfouifxztnfwwiclwg.supabase.co"
private const val SUPABASE_ANON_KEY = "sb_publishable_6FzrRSdmsH4arDhZS09PSQ_QK_I31DG"

@Serializable
data class WearPositronQuotaBucket(
    val id: String,
    @SerialName("remaining_fraction") val remainingFraction: Double = 0.0
)

@Serializable
data class WearPositronQuotaGroup(
    val name: String = "",
    val buckets: List<WearPositronQuotaBucket> = emptyList()
)

@Serializable
data class WearPositronProviderQuota(
    val provider: String = "",
    val groups: List<WearPositronQuotaGroup>? = null
)

@Serializable
data class WearPositronQuotaSnapshot(
    val providers: List<WearPositronProviderQuota> = emptyList()
) {
    fun percentOf(bucketId: String): Int? {
        for (p in providers) {
            for (g in p.groups.orEmpty()) {
                val b = g.buckets.firstOrNull { it.id == bucketId }
                if (b != null) return (b.remainingFraction.coerceIn(0.0, 1.0) * 100.0).toInt()
            }
        }
        return null
    }
}

@Serializable
data class WearPositronProject(
    val slug: String,
    @SerialName("display_name") val displayName: String = ""
)

@Serializable
data class WearPositronNodeRow(
    @SerialName("device_key") val deviceKey: String,
    @SerialName("display_name") val displayName: String = "Host",
    val status: String = "offline",
    @SerialName("projects_json") val projectsJson: List<WearPositronProject>? = null,
    @SerialName("quota_snapshot_json") val quotaSnapshotJson: WearPositronQuotaSnapshot? = null
)

@Serializable
data class WearPositronPendingApproval(
    @SerialName("request_id") val requestId: String,
    val title: String = "Approval needed",
    @SerialName("command_preview") val commandPreview: String? = null
)

@Serializable
data class WearPositronMissionRow(
    val id: String,
    @SerialName("target_node_key") val targetNodeKey: String = "",
    @SerialName("project_slug") val projectSlug: String = "",
    val title: String? = null,
    @SerialName("prompt_text") val promptText: String = "",
    val status: String = "queued",
    @SerialName("pending_approval_json") val pendingApprovalJson: WearPositronPendingApproval? = null
)

@Serializable
private data class WearPositronMissionInsert(
    val id: String,
    @SerialName("user_id") val userId: String,
    @SerialName("target_node_key") val targetNodeKey: String,
    @SerialName("source_device_key") val sourceDeviceKey: String,
    @SerialName("source_device_name") val sourceDeviceName: String,
    @SerialName("project_slug") val projectSlug: String,
    val provider: String = "antigravity",
    val model: String = "gemini-3-pro",
    @SerialName("execution_mode") val executionMode: String = "safe-worktree",
    val title: String,
    @SerialName("prompt_text") val promptText: String,
    val status: String = "queued"
)

@Serializable
private data class WearPositronCache(
    val nodeKey: String? = null,
    val nodeName: String = "No Node",
    val isOnline: Boolean = false,
    val gemini5hPct: Int? = null,
    val geminiWeeklyPct: Int? = null,
    val projects: List<WearPositronProject> = emptyList(),
    val missions: List<WearPositronMissionRow> = emptyList(),
    val updatedAtMs: Long = 0L
)

@Immutable
data class WearPositronMissionUi(
    val id: String,
    val title: String,
    val projectSlug: String,
    val status: String,
    val pendingRequestId: String? = null,
    val pendingCommand: String? = null
)

@Immutable
data class WearPositronUiState(
    val nodeKey: String? = null,
    val nodeName: String = "No Node",
    val isOnline: Boolean = false,
    val gemini5hPct: Int? = null,
    val geminiWeeklyPct: Int? = null,
    val projectSlugs: List<String> = emptyList(),
    val missions: List<WearPositronMissionUi> = emptyList(),
    val pendingApproval: WearPositronMissionUi? = null,
    val isRefreshing: Boolean = false,
    val isSending: Boolean = false,
    val statusBanner: String? = null
)

/**
 * Strictly on-demand, zero-background-WebSocket Positron repository for Wear OS.
 * - Hydrates instantaneously (< 1 ms) from SharedPreferences cache.
 * - Enforces a 30s TTL on passive refreshes (explicit Refresh bypasses TTL).
 */
class WatchPositronRepository private constructor(private val context: Context) {

    private val json = Json {
        ignoreUnknownKeys = true
        encodeDefaults = true
        isLenient = true
    }
    private val prefs by lazy {
        context.getSharedPreferences(WatchSessionManager.PREFS_NAME, Context.MODE_PRIVATE)
    }
    private val sessionManager by lazy { WatchSessionManager.getInstance(context) }

    val localDeviceKey: String by lazy {
        val existing = prefs.getString("wear_positron_device_key", null)
        if (!existing.isNullOrBlank()) existing
        else {
            val fresh = "orbit-wearos-${UUID.randomUUID().toString().lowercase()}"
            prefs.edit().putString("wear_positron_device_key", fresh).apply()
            fresh
        }
    }

    private val localDisplayName: String = Build.MODEL?.takeIf { it.isNotBlank() } ?: "Wear OS Watch"
    private var lastFetchMs: Long = 0L

    private val _state = MutableStateFlow(WearPositronUiState())
    val state: StateFlow<WearPositronUiState> = _state.asStateFlow()

    init {
        hydrateFromCache()
    }

    private fun hydrateFromCache() {
        val raw = prefs.getString(KEY_CACHE, null) ?: return
        runCatching {
            val c = json.decodeFromString<WearPositronCache>(raw)
            val uiMissions = c.missions.map { it.toUi() }
            _state.value = WearPositronUiState(
                nodeKey = c.nodeKey,
                nodeName = c.nodeName,
                isOnline = c.isOnline,
                gemini5hPct = c.gemini5hPct,
                geminiWeeklyPct = c.geminiWeeklyPct,
                projectSlugs = c.projects.map { it.slug },
                missions = uiMissions,
                pendingApproval = uiMissions.firstOrNull { it.pendingRequestId != null }
            )
            lastFetchMs = c.updatedAtMs
        }
    }

    suspend fun refresh(force: Boolean = false) = withContext(Dispatchers.IO) {
        val now = System.currentTimeMillis()
        if (!force && now - lastFetchMs < TTL_MS && _state.value.nodeKey != null) return@withContext
        if (_state.value.isRefreshing) return@withContext
        _state.value = _state.value.copy(isRefreshing = true, statusBanner = null)
        runCatching {
            val client = sessionManager.supabaseClient
            val nodes: List<WearPositronNodeRow> = client.postgrest["positron_nodes"]
                .select(Columns.raw("device_key,display_name,status,projects_json,quota_snapshot_json")) {
                    order("last_seen_at", Order.DESCENDING)
                    limit(5)
                }
                .decodeList()

            val missions: List<WearPositronMissionRow> = client.postgrest["positron_missions"]
                .select(Columns.raw("id,target_node_key,project_slug,title,prompt_text,status,pending_approval_json")) {
                    order("updated_at", Order.DESCENDING)
                    limit(5)
                }
                .decodeList()

            val primary = nodes.firstOrNull { it.status.equals("online", ignoreCase = true) }
                ?: nodes.firstOrNull()
            val g5 = primary?.quotaSnapshotJson?.percentOf("gemini-5h")
            val gw = primary?.quotaSnapshotJson?.percentOf("gemini-weekly")
            val projs = primary?.projectsJson.orEmpty()
            val uiMissions = missions.map { it.toUi() }

            _state.value = WearPositronUiState(
                nodeKey = primary?.deviceKey,
                nodeName = primary?.displayName ?: "No Node",
                isOnline = primary?.status?.equals("online", ignoreCase = true) == true,
                gemini5hPct = g5,
                geminiWeeklyPct = gw,
                projectSlugs = projs.map { it.slug },
                missions = uiMissions,
                pendingApproval = uiMissions.firstOrNull { it.pendingRequestId != null },
                isRefreshing = false
            )
            lastFetchMs = System.currentTimeMillis()

            val cache = WearPositronCache(
                nodeKey = primary?.deviceKey,
                nodeName = primary?.displayName ?: "No Node",
                isOnline = primary?.status?.equals("online", ignoreCase = true) == true,
                gemini5hPct = g5,
                geminiWeeklyPct = gw,
                projects = projs,
                missions = missions,
                updatedAtMs = lastFetchMs
            )
            prefs.edit().putString(KEY_CACHE, json.encodeToString(cache)).apply()
        }.onFailure {
            _state.value = _state.value.copy(
                isRefreshing = false,
                statusBanner = "Cached · Offline"
            )
        }
    }

    suspend fun dispatchVoiceMission(prompt: String, projectSlug: String): Boolean =
        withContext(Dispatchers.IO) {
            val cleaned = prompt.trim()
            val nodeKey = _state.value.nodeKey ?: return@withContext false
            val userId = sessionManager.currentUserId.value?.lowercase()
                ?: sessionManager.supabaseClient.auth.currentUserOrNull()?.id?.lowercase()
                ?: return@withContext false
            if (cleaned.isEmpty()) return@withContext false

            _state.value = _state.value.copy(isSending = true, statusBanner = null)
            val result = runCatching {
                val missionId = UUID.randomUUID().toString().lowercase()
                val shortTitle = cleaned.replace("\n", " ").let {
                    if (it.length > 52) it.take(52) + "…" else it
                }
                val insert = WearPositronMissionInsert(
                    id = missionId,
                    userId = userId,
                    targetNodeKey = nodeKey,
                    sourceDeviceKey = localDeviceKey,
                    sourceDeviceName = localDisplayName,
                    projectSlug = projectSlug,
                    title = shortTitle,
                    promptText = cleaned
                )
                sessionManager.supabaseClient.postgrest["positron_missions"].insert(insert)

                runCatching {
                    triggerRemoteWake(
                        targetNodeKey = nodeKey,
                        missionId = missionId,
                        projectSlug = projectSlug,
                        title = "Positron · $projectSlug",
                        body = shortTitle
                    )
                }
                val optimistic = WearPositronMissionUi(
                    id = missionId,
                    title = shortTitle,
                    projectSlug = projectSlug,
                    status = "queued"
                )
                _state.value = _state.value.copy(
                    missions = (listOf(optimistic) + _state.value.missions).take(5),
                    isSending = false,
                    statusBanner = "Sent → $projectSlug"
                )
                true
            }.getOrElse {
                _state.value = _state.value.copy(isSending = false, statusBanner = "Send failed")
                false
            }
            result
        }

    suspend fun respondToApproval(missionId: String, requestId: String, approved: Boolean) =
        withContext(Dispatchers.IO) {
            runCatching {
                val decision = if (approved) "allow" else "deny"
                val payload: JsonObject = buildJsonObject {
                    put(
                        "approval_decision_json",
                        buildJsonObject {
                            put("request_id", requestId)
                            put("decision", decision)
                        }
                    )
                }
                sessionManager.supabaseClient.postgrest["positron_missions"].update(payload) {
                    filter { eq("id", missionId) }
                }
                val nextMissions = _state.value.missions.map {
                    if (it.id == missionId) {
                        it.copy(
                            status = if (approved) "running" else "cancelled",
                            pendingRequestId = null,
                            pendingCommand = null
                        )
                    } else it
                }
                _state.value = _state.value.copy(
                    missions = nextMissions,
                    pendingApproval = nextMissions.firstOrNull { it.pendingRequestId != null },
                    statusBanner = if (approved) "Approved" else "Denied"
                )
            }.onFailure {
                _state.value = _state.value.copy(statusBanner = "Action failed")
            }
        }

    private fun triggerRemoteWake(
        targetNodeKey: String,
        missionId: String,
        projectSlug: String,
        title: String,
        body: String
    ) {
        val token = sessionManager.supabaseClient.auth.currentAccessTokenOrNull()
            ?: prefs.getString(WatchSessionManager.KEY_ACCESS_TOKEN, null)
            ?: SUPABASE_ANON_KEY
        val url = URL("$SUPABASE_URL/functions/v1/orbit-remote-dispatch")
        val conn = (url.openConnection() as HttpURLConnection).apply {
            requestMethod = "POST"
            connectTimeout = 5_000
            readTimeout = 5_000
            doOutput = true
            setRequestProperty("Authorization", "Bearer $token")
            setRequestProperty("apikey", SUPABASE_ANON_KEY)
            setRequestProperty("Content-Type", "application/json")
        }
        val payload = buildJsonObject {
            put("action", "positron_wake_node")
            put("source_device_key", localDeviceKey)
            put("source_device_name", localDisplayName)
            put("target_device_key", targetNodeKey)
            put("title", title)
            put("body", body)
            put("extra", buildJsonObject {
                put("mission_id", missionId)
                put("project_slug", projectSlug)
            })
        }.toString()
        conn.outputStream.use { it.write(payload.toByteArray(Charsets.UTF_8)) }
        runCatching { conn.responseCode }
        conn.disconnect()
    }

    private fun WearPositronMissionRow.toUi(): WearPositronMissionUi {
        val display = title?.takeIf { it.isNotBlank() }
            ?: promptText.replace("\n", " ").trim().let { if (it.length > 48) it.take(48) + "…" else it }
        val pending = if (status == "awaiting_approval") pendingApprovalJson else null
        return WearPositronMissionUi(
            id = id,
            title = display,
            projectSlug = projectSlug,
            status = status,
            pendingRequestId = pending?.requestId,
            pendingCommand = pending?.commandPreview?.takeIf { it.isNotBlank() } ?: pending?.title
        )
    }

    companion object {
        private const val KEY_CACHE = "wear_positron_cache_v1"
        private const val TTL_MS = 30_000L

        @Volatile
        private var instance: WatchPositronRepository? = null

        fun getInstance(context: Context): WatchPositronRepository {
            return instance ?: synchronized(this) {
                instance ?: WatchPositronRepository(context.applicationContext).also { instance = it }
            }
        }
    }
}
