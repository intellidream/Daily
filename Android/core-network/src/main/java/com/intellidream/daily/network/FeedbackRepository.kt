package com.intellidream.daily.network

import android.content.Context
import android.content.SharedPreferences
import android.os.Build
import com.intellidream.daily.model.AdminFeedbackDetailItem
import com.intellidream.daily.model.AdminFeedbackDetailResponse
import com.intellidream.daily.model.AdminFeedbackDigest
import com.intellidream.daily.model.AdminFeedbackInboxPage
import com.intellidream.daily.model.AdminFeedbackSummary
import com.intellidream.daily.model.AdminSignedMediaItem
import com.intellidream.daily.model.AdminSignedMediaResponse
import com.intellidream.daily.model.FeatureProposal
import com.intellidream.daily.model.FeatureProposalVoteRow
import com.intellidream.daily.model.FeedbackDiagnosticsBuffer
import com.intellidream.daily.model.FeedbackIngestResponse
import com.intellidream.daily.model.FeedbackModule
import com.intellidream.daily.model.FeedbackSeverity
import com.intellidream.daily.model.FeedbackStatus
import com.intellidream.daily.model.FeedbackSubmissionDraft
import com.intellidream.daily.model.MyFeedbackItem
import com.intellidream.daily.model.ProposalStatus
import com.intellidream.daily.model.VoteToggleResponse
import io.github.jan.supabase.auth.auth
import io.github.jan.supabase.postgrest.postgrest
import io.github.jan.supabase.postgrest.query.Columns
import io.github.jan.supabase.postgrest.query.Order
import io.ktor.client.HttpClient
import io.ktor.client.engine.cio.CIO
import io.ktor.client.plugins.HttpTimeout
import io.ktor.client.request.header
import io.ktor.client.request.post
import io.ktor.client.request.put
import io.ktor.client.request.setBody
import io.ktor.client.statement.bodyAsText
import io.ktor.http.ContentType
import io.ktor.http.contentType
import io.ktor.http.isSuccess
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.withContext
import kotlinx.serialization.Serializable
import kotlinx.serialization.json.Json
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.addJsonObject
import kotlinx.serialization.json.buildJsonArray
import kotlinx.serialization.json.buildJsonObject
import kotlinx.serialization.json.jsonObject
import kotlinx.serialization.json.jsonPrimitive
import kotlinx.serialization.json.put

class FeedbackRepository private constructor() {
    companion object {
        val shared = FeedbackRepository()

        private const val PREFS_NAME = "feedback_hub_prefs_v1"
        private const val KEY_REQUIRE_BIOMETRICS = "feedback_admin_require_biometrics_v1"
        private const val KEY_SHOW_QUICK_BUTTON = "feedback_show_quick_button_v1"
        private const val PROPOSALS_CACHE_TTL_MS = 10 * 60 * 1000L
        private const val MY_FEEDBACK_CACHE_TTL_MS = 5 * 60 * 1000L
    }

    private val json = Json {
        ignoreUnknownKeys = true
        isLenient = true
        encodeDefaults = true
    }

    private val httpClient = HttpClient(CIO) {
        install(HttpTimeout) {
            requestTimeoutMillis = 25_000
            connectTimeoutMillis = 12_000
        }
    }

    private var prefs: SharedPreferences? = null
    private var lastAdminCheckUserId: String? = null
    private var lastMyFeedbackFetchMs: Long = 0L
    private var lastProposalsFetchMs: Long = 0L

    private val _isAdmin = MutableStateFlow(false)
    val isAdmin: StateFlow<Boolean> = _isAdmin.asStateFlow()

    private val _requireAdminBiometrics = MutableStateFlow(false)
    val requireAdminBiometrics: StateFlow<Boolean> = _requireAdminBiometrics.asStateFlow()

    private val _isAdminUnlockedInMemory = MutableStateFlow(true)
    val isAdminUnlockedInMemory: StateFlow<Boolean> = _isAdminUnlockedInMemory.asStateFlow()

    private val _showQuickFeedbackButton = MutableStateFlow(true)
    val showQuickFeedbackButton: StateFlow<Boolean> = _showQuickFeedbackButton.asStateFlow()

    private val _myFeedback = MutableStateFlow<List<MyFeedbackItem>>(emptyList())
    val myFeedback: StateFlow<List<MyFeedbackItem>> = _myFeedback.asStateFlow()

    private val _isLoadingMyFeedback = MutableStateFlow(false)
    val isLoadingMyFeedback: StateFlow<Boolean> = _isLoadingMyFeedback.asStateFlow()

    private val _proposals = MutableStateFlow<List<FeatureProposal>>(emptyList())
    val proposals: StateFlow<List<FeatureProposal>> = _proposals.asStateFlow()

    private val _isLoadingProposals = MutableStateFlow(false)
    val isLoadingProposals: StateFlow<Boolean> = _isLoadingProposals.asStateFlow()

    private val _adminInbox = MutableStateFlow<List<AdminFeedbackSummary>>(emptyList())
    val adminInbox: StateFlow<List<AdminFeedbackSummary>> = _adminInbox.asStateFlow()

    private val _adminTotalCount = MutableStateFlow(0)
    val adminTotalCount: StateFlow<Int> = _adminTotalCount.asStateFlow()

    private val _adminNewCount = MutableStateFlow(0)
    val adminNewCount: StateFlow<Int> = _adminNewCount.asStateFlow()

    private val _adminCriticalCount = MutableStateFlow(0)
    val adminCriticalCount: StateFlow<Int> = _adminCriticalCount.asStateFlow()

    private val _isGeminiConfigured = MutableStateFlow(false)
    val isGeminiConfigured: StateFlow<Boolean> = _isGeminiConfigured.asStateFlow()

    private val _isLoadingAdminInbox = MutableStateFlow(false)
    val isLoadingAdminInbox: StateFlow<Boolean> = _isLoadingAdminInbox.asStateFlow()

    private val _adminDigest = MutableStateFlow<AdminFeedbackDigest?>(null)
    val adminDigest: StateFlow<AdminFeedbackDigest?> = _adminDigest.asStateFlow()

    private val _isGeneratingDigest = MutableStateFlow(false)
    val isGeneratingDigest: StateFlow<Boolean> = _isGeneratingDigest.asStateFlow()

    private val _lastErrorMessage = MutableStateFlow<String?>(null)
    val lastErrorMessage: StateFlow<String?> = _lastErrorMessage.asStateFlow()

    fun initializeIfNeeded(context: Context) {
        if (prefs != null) return
        val p = context.applicationContext.getSharedPreferences(PREFS_NAME, Context.MODE_PRIVATE)
        prefs = p
        val bio = p.getBoolean(KEY_REQUIRE_BIOMETRICS, false)
        _requireAdminBiometrics.value = bio
        _isAdminUnlockedInMemory.value = !bio
        _showQuickFeedbackButton.value = if (p.contains(KEY_SHOW_QUICK_BUTTON)) {
            p.getBoolean(KEY_SHOW_QUICK_BUTTON, true)
        } else {
            true
        }
    }

    fun setShowQuickFeedbackButton(enabled: Boolean) {
        _showQuickFeedbackButton.value = enabled
        prefs?.edit()?.putBoolean(KEY_SHOW_QUICK_BUTTON, enabled)?.apply()
    }

    fun setRequireBiometrics(enabled: Boolean) {
        _requireAdminBiometrics.value = enabled
        _isAdminUnlockedInMemory.value = true
        prefs?.edit()?.putBoolean(KEY_REQUIRE_BIOMETRICS, enabled)?.apply()
    }

    fun unlockAdminDirectly() {
        _isAdminUnlockedInMemory.value = true
    }

    fun lockAdmin() {
        if (_requireAdminBiometrics.value) {
            _isAdminUnlockedInMemory.value = false
        }
    }

    fun resetOnSignOut() {
        _isAdmin.value = false
        lastAdminCheckUserId = null
        _myFeedback.value = emptyList()
        _adminInbox.value = emptyList()
        _adminDigest.value = null
        lastMyFeedbackFetchMs = 0L
        lockAdmin()
    }

    suspend fun refreshAdminStatus(force: Boolean = false) = withContext(Dispatchers.IO) {
        val ready = SupabaseClientManager.ensureSessionReady()
        val uid = runCatching { SupabaseClientManager.client.auth.currentSessionOrNull()?.user?.id?.lowercase() }.getOrNull()
        if (!ready || uid.isNullOrBlank()) {
            _isAdmin.value = false
            lastAdminCheckUserId = null
            return@withContext
        }
        if (!force && lastAdminCheckUserId == uid) return@withContext
        lastAdminCheckUserId = uid

        try {
            val res = SupabaseClientManager.client.postgrest
                .rpc("check_is_feedback_admin")
                .decodeAs<Boolean>()
            _isAdmin.value = res
        } catch (_: Exception) {
            _isAdmin.value = false
        }
    }

    // MARK: - User Submission

    suspend fun submitFeedback(draft: FeedbackSubmissionDraft): FeedbackIngestResponse = withContext(Dispatchers.IO) {
        _lastErrorMessage.value = null
        val trimmedBody = draft.body.trim()
        require(trimmedBody.isNotEmpty()) { "Please describe your feedback before sending." }

        val diagnostics = FeedbackDiagnosticsBuffer.shared.buildDiagnosticsPayload(
            module = draft.module,
            appVersion = draft.appVersion,
            osVersion = draft.osVersion,
            deviceClass = draft.deviceClass,
            includeBasicContext = draft.includeBasicContext,
            includeLogs = draft.includeDiagnostics
        )

        val payload = buildJsonObject {
            put("kind", draft.kind.wireValue)
            put("module", draft.module.wireValue)
            put("platform", "android")
            put("app_version", if (draft.includeBasicContext) draft.appVersion else "")
            put("os_version", if (draft.includeBasicContext) draft.osVersion else "Android ${Build.VERSION.RELEASE}")
            put("device_class", draft.deviceClass)
            put("title", draft.title.trim())
            put("body", trimmedBody)
            put("input_method", draft.inputMethod)
            put("is_anonymous", draft.isAnonymous)
            put("allow_followup", if (draft.isAnonymous) false else draft.allowFollowup)
            put("allow_public_promotion", draft.allowPublicPromotion)
            put("ai_consent", draft.aiConsent)
            if (diagnostics != null) {
                put("diagnostics_json", diagnostics)
            }
            put("attachments", buildJsonArray {
                for (att in draft.attachments) {
                    addJsonObject {
                        put("client_id", att.id)
                        put("kind", att.kind)
                        put("mime_type", att.mimeType)
                        put("size_bytes", att.bytes.size)
                        put("is_redacted", att.isRedacted)
                        put("has_thumbnail", att.thumbnailBytes != null)
                        att.width?.let { put("width", it) }
                        att.height?.let { put("height", it) }
                        att.durationSec?.let { put("duration_sec", it) }
                    }
                }
            })
        }

        val rawResponse = invokeEdgeFunction("feedback-ingest", payload)
        val ingest = json.decodeFromString<FeedbackIngestResponse>(rawResponse)

        for (upload in ingest.uploadUrls) {
            val draftAtt = draft.attachments.firstOrNull { it.id == upload.clientId } ?: continue
            uploadToSignedUrl(upload.signedUploadUrl, draftAtt.bytes, draftAtt.mimeType)
            val thumbUrl = upload.thumbSignedUploadUrl
            val thumbBytes = draftAtt.thumbnailBytes
            if (!thumbUrl.isNullOrBlank() && thumbBytes != null) {
                runCatching { uploadToSignedUrl(thumbUrl, thumbBytes, "image/jpeg") }
            }
        }

        if (!draft.isAnonymous) {
            lastMyFeedbackFetchMs = 0L
            runCatching { fetchMyFeedback(forceRefresh = true) }
        }
        ingest
    }

    private suspend fun uploadToSignedUrl(signedUrl: String, bytes: ByteArray, mimeType: String) {
        val resp = httpClient.put(signedUrl) {
            header("x-upsert", "true")
            contentType(ContentType.parse(mimeType))
            setBody(bytes)
        }
        if (!resp.status.isSuccess()) {
            throw IllegalStateException("Attachment upload failed (HTTP ${resp.status.value})")
        }
    }

    // MARK: - User "My Feedback" & GDPR Delete

    suspend fun fetchMyFeedback(forceRefresh: Boolean = false) = withContext(Dispatchers.IO) {
        val ready = SupabaseClientManager.ensureSessionReady()
        val uid = runCatching { SupabaseClientManager.client.auth.currentSessionOrNull()?.user?.id?.lowercase() }.getOrNull()
        if (!ready || uid.isNullOrBlank()) {
            _myFeedback.value = emptyList()
            return@withContext
        }
        val now = System.currentTimeMillis()
        if (!forceRefresh && (now - lastMyFeedbackFetchMs) < MY_FEEDBACK_CACHE_TTL_MS && _myFeedback.value.isNotEmpty()) {
            return@withContext
        }

        _isLoadingMyFeedback.value = true
        try {
            val rows = SupabaseClientManager.client.postgrest["feedback_items"]
                .select(
                    Columns.list(
                        "id", "created_at", "updated_at", "kind", "module", "platform",
                        "title", "body", "input_method", "status", "severity",
                        "public_reply", "public_reply_at", "ai_summary", "ai_tags", "linked_proposal_id"
                    )
                ) {
                    filter { eq("user_id", uid) }
                    order("created_at", Order.DESCENDING)
                    limit(50)
                }
                .decodeList<MyFeedbackItem>()
            _myFeedback.value = rows
            lastMyFeedbackFetchMs = System.currentTimeMillis()
        } catch (e: Exception) {
            _lastErrorMessage.value = e.message
        } finally {
            _isLoadingMyFeedback.value = false
        }
    }

    suspend fun deleteMyFeedback(id: String) = withContext(Dispatchers.IO) {
        val payload = buildJsonObject { put("feedback_id", id) }
        invokeEdgeFunction("feedback-gdpr-delete", payload)
        _myFeedback.value = _myFeedback.value.filterNot { it.id == id }
        _adminInbox.value = _adminInbox.value.filterNot { it.id == id }
    }

    // MARK: - Public Curated Feature Board & Voting

    suspend fun fetchProposals(forceRefresh: Boolean = false) = withContext(Dispatchers.IO) {
        val ready = SupabaseClientManager.ensureSessionReady()
        val uid = runCatching { SupabaseClientManager.client.auth.currentSessionOrNull()?.user?.id?.lowercase() }.getOrNull()
        if (!ready || uid.isNullOrBlank()) {
            _proposals.value = emptyList()
            return@withContext
        }
        val now = System.currentTimeMillis()
        if (!forceRefresh && (now - lastProposalsFetchMs) < PROPOSALS_CACHE_TTL_MS && _proposals.value.isNotEmpty()) {
            return@withContext
        }

        _isLoadingProposals.value = true
        try {
            val fetched = SupabaseClientManager.client.postgrest["feedback_proposals"]
                .select(
                    Columns.list(
                        "id", "title", "description", "module", "status",
                        "vote_count", "source_feedback_count", "created_at", "updated_at", "shipped_at"
                    )
                ) {
                    order("vote_count", Order.DESCENDING)
                    order("created_at", Order.DESCENDING)
                    limit(100)
                }
                .decodeList<FeatureProposal>()

            val votes = SupabaseClientManager.client.postgrest["feedback_proposal_votes"]
                .select(Columns.list("proposal_id")) {
                    filter { eq("user_id", uid) }
                }
                .decodeList<FeatureProposalVoteRow>()
            val votedSet = votes.map { it.proposalId }.toSet()

            _proposals.value = fetched.map { it.copy(hasUserVoted = votedSet.contains(it.id)) }
            lastProposalsFetchMs = System.currentTimeMillis()
        } catch (e: Exception) {
            _lastErrorMessage.value = e.message
        } finally {
            _isLoadingProposals.value = false
        }
    }

    suspend fun toggleVote(proposalId: String) = withContext(Dispatchers.IO) {
        val current = _proposals.value
        val target = current.firstOrNull { it.id == proposalId } ?: return@withContext
        val prevVoted = target.hasUserVoted
        val prevCount = target.voteCount

        _proposals.value = current.map {
            if (it.id == proposalId) {
                it.copy(hasUserVoted = !prevVoted, voteCount = maxOf(0, prevCount + if (prevVoted) -1 else 1))
            } else it
        }

        try {
            val params = buildJsonObject { put("p_proposal_id", proposalId) }
            val res = SupabaseClientManager.client.postgrest
                .rpc("toggle_proposal_vote", params)
                .decodeAs<VoteToggleResponse>()
            _proposals.value = _proposals.value.map {
                if (it.id == proposalId) it.copy(hasUserVoted = res.voted, voteCount = res.voteCount) else it
            }
        } catch (e: Exception) {
            _proposals.value = _proposals.value.map {
                if (it.id == proposalId) it.copy(hasUserVoted = prevVoted, voteCount = prevCount) else it
            }
            _lastErrorMessage.value = e.message
        }
    }

    // MARK: - Admin Console Actions

    suspend fun fetchAdminInbox(
        status: String = "all",
        kind: String = "all",
        module: String = "all",
        platform: String = "all",
        severity: String = "all",
        search: String = "",
        offset: Int = 0,
        limit: Int = 25
    ) = withContext(Dispatchers.IO) {
        if (!_isAdmin.value) return@withContext
        _isLoadingAdminInbox.value = true
        try {
            val payload = buildJsonObject {
                put("action", "list")
                put("status", status)
                put("kind", kind)
                put("module", module)
                put("platform", platform)
                put("severity", severity)
                put("search", search)
                put("offset", offset)
                put("limit", limit)
            }
            val raw = invokeEdgeFunction("feedback-admin", payload)
            val page = json.decodeFromString<AdminFeedbackInboxPage>(raw)
            _adminInbox.value = page.items
            _adminTotalCount.value = page.totalCount
            _adminNewCount.value = page.newCount
            _adminCriticalCount.value = page.criticalCount
            _isGeminiConfigured.value = page.geminiConfigured
        } catch (e: Exception) {
            _lastErrorMessage.value = e.message
        } finally {
            _isLoadingAdminInbox.value = false
        }
    }

    suspend fun fetchAdminDetail(feedbackId: String): AdminFeedbackDetailResponse = withContext(Dispatchers.IO) {
        val raw = invokeEdgeFunction(
            "feedback-admin",
            buildJsonObject {
                put("action", "detail")
                put("feedback_id", feedbackId)
            }
        )
        json.decodeFromString(raw)
    }

    suspend fun fetchSignedMediaUrls(feedbackId: String): List<AdminSignedMediaItem> = withContext(Dispatchers.IO) {
        val raw = invokeEdgeFunction(
            "feedback-admin",
            buildJsonObject {
                put("action", "signed_media_urls")
                put("feedback_id", feedbackId)
            }
        )
        json.decodeFromString<AdminSignedMediaResponse>(raw).media
    }

    @Serializable
    private data class UpdateItemWrapper(val ok: Boolean = true, val item: AdminFeedbackDetailItem)

    suspend fun updateFeedback(
        feedbackId: String,
        status: FeedbackStatus? = null,
        severity: FeedbackSeverity? = null,
        adminNotes: String? = null,
        publicReply: String? = null
    ): AdminFeedbackDetailItem = withContext(Dispatchers.IO) {
        val payload = buildJsonObject {
            put("action", "update")
            put("feedback_id", feedbackId)
            status?.let { put("status", it.wireValue) }
            severity?.let { put("severity", it.wireValue) }
            adminNotes?.let { put("admin_notes", it) }
            publicReply?.let { put("public_reply", it) }
        }
        val raw = invokeEdgeFunction("feedback-admin", payload)
        json.decodeFromString<UpdateItemWrapper>(raw).item
    }

    @Serializable
    private data class PromoteWrapper(val ok: Boolean = true, val proposal: FeatureProposal)

    suspend fun promoteToProposal(
        feedbackId: String,
        title: String,
        description: String,
        module: FeedbackModule,
        status: ProposalStatus = ProposalStatus.PLANNED,
        forceCleanManual: Boolean = false
    ): FeatureProposal = withContext(Dispatchers.IO) {
        val payload = buildJsonObject {
            put("action", "promote_to_proposal")
            put("feedback_id", feedbackId)
            put("title", title)
            put("description", description)
            put("module", module.wireValue)
            put("status", status.wireValue)
            put("force_clean_manual", forceCleanManual)
        }
        val raw = invokeEdgeFunction("feedback-admin", payload)
        val created = json.decodeFromString<PromoteWrapper>(raw).proposal
        lastProposalsFetchMs = 0L
        runCatching { fetchProposals(forceRefresh = true) }
        created
    }

    suspend fun updateProposalStatus(proposalId: String, status: ProposalStatus) = withContext(Dispatchers.IO) {
        val payload = buildJsonObject {
            put("action", "manage_proposal")
            put("proposal_op", "update")
            put("proposal_id", proposalId)
            put("status", status.wireValue)
        }
        invokeEdgeFunction("feedback-admin", payload)
        lastProposalsFetchMs = 0L
        runCatching { fetchProposals(forceRefresh = true) }
    }

    suspend fun generateAIDigest() = withContext(Dispatchers.IO) {
        if (!_isAdmin.value) return@withContext
        _isGeneratingDigest.value = true
        try {
            val raw = invokeEdgeFunction("feedback-admin", buildJsonObject { put("action", "ai_digest") })
            val digest = json.decodeFromString<AdminFeedbackDigest>(raw)
            _adminDigest.value = digest
            _isGeminiConfigured.value = digest.geminiConfigured
        } catch (e: Exception) {
            _lastErrorMessage.value = e.message
        } finally {
            _isGeneratingDigest.value = false
        }
    }

    @Serializable
    data class SweepResult(
        val ok: Boolean = true,
        @kotlinx.serialization.SerialName("purged_attachments") val purgedAttachments: Int = 0,
        @kotlinx.serialization.SerialName("removed_objects") val removedObjects: Int = 0
    )

    suspend fun sweepExpiredMedia(): SweepResult = withContext(Dispatchers.IO) {
        val raw = invokeEdgeFunction("feedback-admin", buildJsonObject { put("action", "sweep_expired_media") })
        json.decodeFromString(raw)
    }

    // MARK: - Authenticated Edge Function Transport

    private suspend fun invokeEdgeFunction(name: String, payload: JsonObject): String {
        SupabaseClientManager.ensureSessionReady()
        val token = SupabaseClientManager.client.auth.currentAccessTokenOrNull()
            ?: throw IllegalStateException("Sign in to DayOne to use Feedback Hub.")

        val url = "${SupabaseClientManager.SUPABASE_URL}/functions/v1/$name"
        val response = httpClient.post(url) {
            header("Authorization", "Bearer $token")
            header("apikey", SupabaseClientManager.SUPABASE_ANON_KEY)
            contentType(ContentType.Application.Json)
            setBody(payload.toString())
        }
        val bodyText = response.bodyAsText()
        if (!response.status.isSuccess()) {
            val errMsg = runCatching {
                json.parseToJsonElement(bodyText).jsonObject["error"]?.jsonPrimitive?.content
            }.getOrNull() ?: "HTTP ${response.status.value}: $bodyText"
            throw IllegalStateException(errMsg)
        }
        return bodyText
    }
}
