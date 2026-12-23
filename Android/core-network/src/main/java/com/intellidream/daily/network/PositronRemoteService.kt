package com.intellidream.daily.network

import com.intellidream.daily.model.PositronAddProjectRequest
import com.intellidream.daily.model.PositronApprovalDecision
import com.intellidream.daily.model.PositronCloudMissionInsert
import com.intellidream.daily.model.PositronCloudMissionRow
import com.intellidream.daily.model.PositronCloudNodeRow
import com.intellidream.daily.model.PositronCreateMissionRequest
import com.intellidream.daily.model.PositronCreateProjectRequest
import com.intellidream.daily.model.PositronDiffResponse
import com.intellidream.daily.model.PositronExecutionMode
import com.intellidream.daily.model.PositronHandoffRequest
import com.intellidream.daily.model.PositronHealthResponse
import com.intellidream.daily.model.PositronMission
import com.intellidream.daily.model.PositronProjectInfo
import com.intellidream.daily.model.PositronProviderInfo
import com.intellidream.daily.model.PositronQuotaSnapshot
import com.intellidream.daily.model.PositronRouteRecommendation
import com.intellidream.daily.model.PositronRouteRequest
import io.github.jan.supabase.auth.auth
import io.github.jan.supabase.postgrest.postgrest
import io.github.jan.supabase.postgrest.query.Columns
import io.github.jan.supabase.postgrest.query.Order
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import kotlinx.serialization.Serializable
import kotlinx.serialization.encodeToString
import kotlinx.serialization.json.Json
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.buildJsonObject
import kotlinx.serialization.json.put
import okhttp3.MediaType.Companion.toMediaType
import okhttp3.Request
import okhttp3.RequestBody.Companion.toRequestBody
import okhttp3.Response
import okhttp3.WebSocket
import okhttp3.WebSocketListener
import java.net.URLEncoder
import java.util.UUID

/**
 * Dual-transport client speaking:
 * 1. Local / LAN Orbit Agent Protocol v1 (`OAP/1`) directly to `positron-daemon` (0 Supabase egress).
 * 2. Lean Supabase Control Plane (`positron_nodes`, `positron_missions`, `orbit-remote-dispatch`).
 */
class PositronRemoteService {
    private val json = Json {
        ignoreUnknownKeys = true
        encodeDefaults = true
        isLenient = true
        explicitNulls = false
    }
    private val jsonMedia = "application/json; charset=utf-8".toMediaType()
    private val httpClient get() = SupabaseClientManager.okHttpClient

    @Serializable
    private data class ProjectsWrapper(val projects: List<PositronProjectInfo> = emptyList())

    @Serializable
    private data class ProvidersWrapper(val providers: List<PositronProviderInfo> = emptyList())

    @Serializable
    private data class MissionsWrapper(val missions: List<PositronMission> = emptyList())

    // MARK: - Local / LAN OAP/1

    suspend fun fetchHealth(baseUrl: String, token: String?): PositronHealthResponse =
        withContext(Dispatchers.IO) {
            val req = buildRequest(baseUrl, "/v1/health", "GET", token)
            executeJson(req)
        }

    suspend fun fetchProviders(baseUrl: String, token: String): List<PositronProviderInfo> =
        withContext(Dispatchers.IO) {
            val req = buildRequest(baseUrl, "/v1/providers", "GET", token)
            executeJson<ProvidersWrapper>(req).providers
        }

    suspend fun fetchQuotas(baseUrl: String, token: String, refresh: Boolean = false): PositronQuotaSnapshot =
        withContext(Dispatchers.IO) {
            val path = if (refresh) "/v1/quotas?refresh=true" else "/v1/quotas"
            val req = buildRequest(baseUrl, path, "GET", token)
            executeJson(req)
        }

    suspend fun fetchProjects(baseUrl: String, token: String): List<PositronProjectInfo> =
        withContext(Dispatchers.IO) {
            val req = buildRequest(baseUrl, "/v1/projects", "GET", token)
            executeJson<ProjectsWrapper>(req).projects
        }

    suspend fun addProject(
        baseUrl: String,
        token: String,
        path: String,
        displayName: String? = null,
        slug: String? = null
    ): PositronProjectInfo = withContext(Dispatchers.IO) {
        val body = json.encodeToString(PositronAddProjectRequest(path, displayName, slug))
        val req = buildRequest(baseUrl, "/v1/projects", "POST", token, body)
        executeJson(req)
    }

    suspend fun createProject(
        baseUrl: String,
        token: String,
        name: String,
        slug: String? = null
    ): PositronProjectInfo = withContext(Dispatchers.IO) {
        val body = json.encodeToString(PositronCreateProjectRequest(name, slug))
        val req = buildRequest(baseUrl, "/v1/projects/create", "POST", token, body)
        executeJson(req)
    }

    suspend fun deleteProject(baseUrl: String, token: String, slug: String) =
        withContext(Dispatchers.IO) {
            val req = buildRequest(baseUrl, "/v1/projects/$slug", "DELETE", token)
            executeVoid(req)
        }

    suspend fun listDaemonMissions(baseUrl: String, token: String, limit: Int = 50): List<PositronMission> =
        withContext(Dispatchers.IO) {
            val req = buildRequest(baseUrl, "/v1/missions?limit=$limit", "GET", token)
            executeJson<MissionsWrapper>(req).missions
        }

    suspend fun createDaemonMission(
        baseUrl: String,
        token: String,
        payload: PositronCreateMissionRequest
    ): PositronMission = withContext(Dispatchers.IO) {
        val body = json.encodeToString(payload)
        val req = buildRequest(baseUrl, "/v1/missions", "POST", token, body)
        executeJson(req)
    }

    suspend fun sendFollowUp(
        baseUrl: String,
        token: String,
        missionId: String,
        prompt: String
    ): PositronMission = withContext(Dispatchers.IO) {
        val escaped = json.encodeToString(mapOf("prompt" to prompt))
        val req = buildRequest(baseUrl, "/v1/missions/$missionId/follow-up", "POST", token, escaped)
        executeJson(req)
    }

    suspend fun fetchDiff(baseUrl: String, token: String, missionId: String): PositronDiffResponse =
        withContext(Dispatchers.IO) {
            val req = buildRequest(baseUrl, "/v1/missions/$missionId/diff", "GET", token)
            executeJson(req)
        }

    suspend fun submitDaemonApproval(
        baseUrl: String,
        token: String,
        missionId: String,
        decision: PositronApprovalDecision
    ) = withContext(Dispatchers.IO) {
        val body = json.encodeToString(decision)
        val req = buildRequest(baseUrl, "/v1/missions/$missionId/approve", "POST", token, body)
        executeVoid(req)
    }

    suspend fun cancelDaemonMission(baseUrl: String, token: String, missionId: String) =
        withContext(Dispatchers.IO) {
            val req = buildRequest(baseUrl, "/v1/missions/$missionId/cancel", "POST", token)
            executeVoid(req)
        }

    suspend fun mergeWorktree(baseUrl: String, token: String, missionId: String) =
        withContext(Dispatchers.IO) {
            val req = buildRequest(baseUrl, "/v1/missions/$missionId/worktree/merge", "POST", token)
            executeVoid(req)
        }

    suspend fun discardWorktree(baseUrl: String, token: String, missionId: String) =
        withContext(Dispatchers.IO) {
            val req = buildRequest(baseUrl, "/v1/missions/$missionId/worktree/discard", "POST", token)
            executeVoid(req)
        }

    suspend fun recommendRoute(
        baseUrl: String,
        token: String,
        prompt: String,
        mode: PositronExecutionMode
    ): PositronRouteRecommendation = withContext(Dispatchers.IO) {
        val body = json.encodeToString(PositronRouteRequest(prompt, mode))
        val req = buildRequest(baseUrl, "/v1/router/recommend", "POST", token, body)
        executeJson(req)
    }

    suspend fun handoffMission(
        baseUrl: String,
        token: String,
        missionId: String,
        request: PositronHandoffRequest
    ): PositronMission = withContext(Dispatchers.IO) {
        val body = json.encodeToString(request)
        val req = buildRequest(baseUrl, "/v1/missions/$missionId/handoff", "POST", token, body)
        executeJson(req)
    }

    fun openMissionStream(
        baseUrl: String,
        token: String,
        missionId: String,
        onMessage: (String) -> Unit,
        onFailure: (String?) -> Unit = {}
    ): () -> Unit {
        val trimmed = baseUrl.trim().trimEnd('/')
        val wsBase = when {
            trimmed.startsWith("https://", ignoreCase = true) -> "wss://" + trimmed.drop(8)
            trimmed.startsWith("http://", ignoreCase = true) -> "ws://" + trimmed.drop(7)
            else -> "ws://$trimmed"
        }
        val encodedToken = URLEncoder.encode(token, "UTF-8")
        val req = Request.Builder()
            .url("$wsBase/v1/missions/$missionId/stream?token=$encodedToken")
            .build()
        val ws = httpClient.newWebSocket(req, object : WebSocketListener() {
            override fun onMessage(webSocket: WebSocket, text: String) {
                onMessage(text)
            }

            override fun onFailure(webSocket: WebSocket, t: Throwable, response: Response?) {
                onFailure(t.message)
            }
        })
        return { runCatching { ws.close(1000, "UI left") } }
    }

    // MARK: - Lean Supabase Control Plane

    suspend fun fetchCloudNodes(): List<PositronCloudNodeRow> = withContext(Dispatchers.IO) {
        if (!SupabaseClientManager.ensureSessionReady()) return@withContext emptyList()
        val columns = Columns.raw(
            "device_key,display_name,platform,daemon_version,status,lan_host,lan_port," +
                "projects_json,providers_json,quota_snapshot_json,quota_updated_at,last_seen_at"
        )
        SupabaseClientManager.client.postgrest["positron_nodes"]
            .select(columns) {
                order("last_seen_at", Order.DESCENDING)
            }
            .decodeList()
    }

    suspend fun fetchCloudMissions(limit: Long = 25L): List<PositronCloudMissionRow> =
        withContext(Dispatchers.IO) {
            if (!SupabaseClientManager.ensureSessionReady()) return@withContext emptyList()
            val columns = Columns.raw(
                "id,target_node_key,source_device_key,source_device_name,project_slug,provider," +
                    "model,effort,execution_mode,worktree_branch,title,prompt_text,status," +
                    "pending_approval_json,approval_decision_json,summary_markdown," +
                    "files_changed_json,pr_url,usage_json,is_pinned,created_at,updated_at"
            )
            SupabaseClientManager.client.postgrest["positron_missions"]
                .select(columns) {
                    order("updated_at", Order.DESCENDING)
                    limit(limit)
                }
                .decodeList()
        }

    suspend fun dispatchCloudMission(
        targetNodeKey: String,
        sourceDeviceKey: String,
        sourceDeviceName: String,
        projectSlug: String,
        provider: String = "antigravity",
        model: String? = null,
        mode: PositronExecutionMode = PositronExecutionMode.SAFE_WORKTREE,
        prompt: String
    ): String = withContext(Dispatchers.IO) {
        check(SupabaseClientManager.ensureSessionReady()) { "Sign in to Orbit Cloud to dispatch Positron missions." }
        val userId = SupabaseClientManager.client.auth.currentUserOrNull()?.id?.lowercase()
            ?: error("Sign in to Orbit Cloud to dispatch Positron missions.")

        val missionId = UUID.randomUUID().toString().lowercase()
        val cleanedTitle = prompt.replace("\n", " ").trim()
        val shortTitle = if (cleanedTitle.length > 64) cleanedTitle.take(64) + "…" else cleanedTitle

        val row = PositronCloudMissionInsert(
            id = missionId,
            userId = userId,
            targetNodeKey = targetNodeKey,
            sourceDeviceKey = sourceDeviceKey,
            sourceDeviceName = sourceDeviceName,
            projectSlug = projectSlug,
            provider = provider,
            model = model,
            executionMode = mode.wireValue,
            title = shortTitle,
            promptText = prompt,
            status = "queued"
        )
        SupabaseClientManager.client.postgrest["positron_missions"].insert(row)

        // Best-effort push wake for target node.
        runCatching {
            triggerRemoteDispatch(
                action = "positron_wake_node",
                sourceDeviceKey = sourceDeviceKey,
                sourceDeviceName = sourceDeviceName,
                targetDeviceKey = targetNodeKey,
                title = "Positron · $projectSlug",
                body = shortTitle,
                extra = mapOf("mission_id" to missionId, "project_slug" to projectSlug)
            )
        }
        missionId
    }

    suspend fun submitCloudApprovalDecision(
        missionId: String,
        requestId: String,
        approved: Boolean,
        decisionOverride: String? = null
    ) = withContext(Dispatchers.IO) {
        check(SupabaseClientManager.ensureSessionReady()) { "Not signed in to Orbit Cloud." }
        val decisionValue = decisionOverride ?: if (approved) "allow" else "deny"
        val payload: JsonObject = buildJsonObject {
            put(
                "approval_decision_json",
                buildJsonObject {
                    put("request_id", requestId)
                    put("decision", decisionValue)
                }
            )
        }
        SupabaseClientManager.client.postgrest["positron_missions"].update(payload) {
            filter { eq("id", missionId) }
        }
    }

    suspend fun cancelCloudMission(missionId: String) = withContext(Dispatchers.IO) {
        check(SupabaseClientManager.ensureSessionReady()) { "Not signed in to Orbit Cloud." }
        val payload: JsonObject = buildJsonObject {
            put("status", "cancelled")
        }
        SupabaseClientManager.client.postgrest["positron_missions"].update(payload) {
            filter { eq("id", missionId) }
        }
    }

    private fun triggerRemoteDispatch(
        action: String,
        sourceDeviceKey: String,
        sourceDeviceName: String,
        targetDeviceKey: String,
        title: String,
        body: String,
        extra: Map<String, String>
    ) {
        val accessToken = SupabaseClientManager.currentAccessTokenOrAnonKey()
        val payload = buildJsonObject {
            put("action", action)
            put("source_device_key", sourceDeviceKey)
            put("source_device_name", sourceDeviceName)
            put("target_device_key", targetDeviceKey)
            put("title", title)
            put("body", body)
            put("extra", buildJsonObject { extra.forEach { (k, v) -> put(k, v) } })
        }.toString()

        val req = Request.Builder()
            .url("${SupabaseClientManager.SUPABASE_URL}/functions/v1/orbit-remote-dispatch")
            .header("Authorization", "Bearer $accessToken")
            .header("apikey", SupabaseClientManager.SUPABASE_ANON_KEY)
            .post(payload.toRequestBody(jsonMedia))
            .build()
        httpClient.newCall(req).execute().use { /* fire and forget */ }
    }

    // MARK: - HTTP Helpers

    private fun buildRequest(
        baseUrl: String,
        path: String,
        method: String,
        token: String?,
        bodyJson: String? = null
    ): Request {
        val trimmed = baseUrl.trim().trimEnd('/')
        val builder = Request.Builder().url("$trimmed$path")
        if (!token.isNullOrBlank()) {
            builder.header("Authorization", "Bearer $token")
        }
        when (method.uppercase()) {
            "GET" -> builder.get()
            "DELETE" -> builder.delete()
            "POST" -> builder.post((bodyJson ?: "").toRequestBody(jsonMedia))
            else -> builder.method(method, bodyJson?.toRequestBody(jsonMedia))
        }
        return builder.build()
    }

    private inline fun <reified T> executeJson(req: Request): T {
        httpClient.newCall(req).execute().use { resp ->
            return decodeResponse(resp)
        }
    }

    private inline fun <reified T> decodeResponse(resp: Response): T {
        val text = resp.body?.string().orEmpty()
        if (!resp.isSuccessful) {
            error("Positron HTTP ${resp.code}: ${text.ifBlank { resp.message }}")
        }
        return json.decodeFromString(text)
    }

    private fun executeVoid(req: Request) {
        httpClient.newCall(req).execute().use { resp ->
            if (!resp.isSuccessful) {
                val text = resp.body?.string().orEmpty()
                error("Positron HTTP ${resp.code}: ${text.ifBlank { resp.message }}")
            }
        }
    }
}
