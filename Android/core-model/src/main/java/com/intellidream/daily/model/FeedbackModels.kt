package com.intellidream.daily.model

import kotlinx.serialization.SerialName
import kotlinx.serialization.Serializable
import kotlinx.serialization.json.JsonElement
import kotlinx.serialization.json.JsonObject

enum class FeedbackKind(val wireValue: String, val displayName: String) {
    BUG("bug", "Bug"),
    IDEA("idea", "Idea"),
    UX("ux", "UX / Polish"),
    PERFORMANCE("performance", "Performance"),
    QUESTION("question", "Question"),
    OTHER("other", "Other");

    companion object {
        fun fromWire(value: String?): FeedbackKind =
            entries.firstOrNull { it.wireValue.equals(value, ignoreCase = true) } ?: OTHER
    }
}

enum class FeedbackModule(val wireValue: String, val displayName: String) {
    DASHBOARD("dashboard", "Dashboard"),
    HEALTH("health", "Health & Sleep"),
    HABITS("habits", "Habits"),
    FINANCES("finances", "Finances"),
    TAGDOS("tagdos", "TagDoS"),
    PRISM("prism", "Prism"),
    COSMOS("cosmos", "Cosmos"),
    NEWS("news", "News"),
    WEATHER("weather", "Weather"),
    CONSTELLATION("constellation", "Constellation"),
    SETTINGS("settings", "Settings"),
    WATCH("watch", "Watch"),
    OTHER("other", "General");

    companion object {
        fun fromWire(value: String?): FeedbackModule =
            entries.firstOrNull { it.wireValue.equals(value, ignoreCase = true) } ?: OTHER
    }
}

enum class FeedbackStatus(val wireValue: String, val displayName: String) {
    NEW("new", "New"),
    TRIAGED("triaged", "Triaged"),
    PLANNED("planned", "Planned"),
    IN_PROGRESS("in_progress", "In Progress"),
    RESOLVED("resolved", "Resolved"),
    WONT_FIX("wont_fix", "Won't Fix"),
    DUPLICATE("duplicate", "Duplicate");

    companion object {
        fun fromWire(value: String?): FeedbackStatus =
            entries.firstOrNull { it.wireValue.equals(value, ignoreCase = true) } ?: NEW
    }
}

enum class FeedbackSeverity(val wireValue: String, val displayName: String) {
    LOW("low", "Low"),
    MEDIUM("medium", "Medium"),
    HIGH("high", "High"),
    CRITICAL("critical", "Critical");

    companion object {
        fun fromWire(value: String?): FeedbackSeverity =
            entries.firstOrNull { it.wireValue.equals(value, ignoreCase = true) } ?: MEDIUM
    }
}

enum class ProposalStatus(val wireValue: String, val displayName: String) {
    UNDER_REVIEW("under_review", "Under Review"),
    PLANNED("planned", "Planned"),
    IN_PROGRESS("in_progress", "In Progress"),
    SHIPPED("shipped", "Shipped"),
    DECLINED("declined", "Declined");

    companion object {
        fun fromWire(value: String?): ProposalStatus =
            entries.firstOrNull { it.wireValue.equals(value, ignoreCase = true) } ?: UNDER_REVIEW
    }
}

data class FeedbackAttachmentDraft(
    val id: String,
    val kind: String, // "screenshot", "image", "audio"
    val bytes: ByteArray,
    val thumbnailBytes: ByteArray? = null,
    val mimeType: String,
    val width: Int? = null,
    val height: Int? = null,
    val durationSec: Double? = null,
    val isRedacted: Boolean = false
)

data class FeedbackSubmissionDraft(
    val kind: FeedbackKind = FeedbackKind.BUG,
    val module: FeedbackModule = FeedbackModule.DASHBOARD,
    val title: String = "",
    val body: String = "",
    val inputMethod: String = "text", // "text", "voice_stt", "voice_hybrid"
    val isAnonymous: Boolean = false,
    val allowFollowup: Boolean = true,
    val allowPublicPromotion: Boolean = false,
    val aiConsent: Boolean = true,
    val includeBasicContext: Boolean = true,
    val includeDiagnostics: Boolean = false,
    val appVersion: String = "",
    val osVersion: String = "",
    val deviceClass: String = "phone",
    val attachments: List<FeedbackAttachmentDraft> = emptyList()
)

@Serializable
data class FeedbackSignedUpload(
    @SerialName("attachment_id") val attachmentId: String,
    @SerialName("client_id") val clientId: String,
    val kind: String,
    @SerialName("storage_path") val storagePath: String,
    @SerialName("signed_upload_url") val signedUploadUrl: String,
    val token: String? = null,
    @SerialName("thumb_path") val thumbPath: String? = null,
    @SerialName("thumb_signed_upload_url") val thumbSignedUploadUrl: String? = null,
    @SerialName("thumb_token") val thumbToken: String? = null
)

@Serializable
data class FeedbackIngestResponse(
    val ok: Boolean = true,
    @SerialName("feedback_id") val feedbackId: String,
    val status: String = "new",
    val title: String = "",
    @SerialName("ai_engine") val aiEngine: String = "deterministic",
    @SerialName("gemini_configured") val geminiConfigured: Boolean = false,
    @SerialName("ai_summary") val aiSummary: String? = null,
    @SerialName("ai_tags") val aiTags: List<String> = emptyList(),
    @SerialName("ai_sentiment") val aiSentiment: String? = null,
    @SerialName("ai_suggested_severity") val aiSuggestedSeverity: String? = null,
    @SerialName("upload_urls") val uploadUrls: List<FeedbackSignedUpload> = emptyList()
)

@Serializable
data class MyFeedbackItem(
    val id: String,
    @SerialName("created_at") val createdAt: String = "",
    @SerialName("updated_at") val updatedAt: String = "",
    val kind: String = "bug",
    val module: String = "other",
    val platform: String = "android",
    val title: String = "",
    val body: String = "",
    @SerialName("input_method") val inputMethod: String = "text",
    val status: String = "new",
    val severity: String = "medium",
    @SerialName("public_reply") val publicReply: String? = null,
    @SerialName("public_reply_at") val publicReplyAt: String? = null,
    @SerialName("ai_summary") val aiSummary: String? = null,
    @SerialName("ai_tags") val aiTags: List<String>? = null,
    @SerialName("linked_proposal_id") val linkedProposalId: String? = null
)

@Serializable
data class FeatureProposal(
    val id: String,
    val title: String,
    val description: String,
    val module: String = "other",
    val status: String = "under_review",
    @SerialName("vote_count") val voteCount: Int = 0,
    @SerialName("source_feedback_count") val sourceFeedbackCount: Int? = null,
    @SerialName("created_at") val createdAt: String = "",
    @SerialName("updated_at") val updatedAt: String = "",
    @SerialName("shipped_at") val shippedAt: String? = null,
    val hasUserVoted: Boolean = false
)

@Serializable
data class FeatureProposalVoteRow(
    @SerialName("proposal_id") val proposalId: String
)

@Serializable
data class VoteToggleResponse(
    @SerialName("proposal_id") val proposalId: String,
    val voted: Boolean,
    @SerialName("vote_count") val voteCount: Int
)

@Serializable
data class AdminFeedbackSummary(
    val id: String,
    @SerialName("created_at") val createdAt: String = "",
    @SerialName("updated_at") val updatedAt: String = "",
    @SerialName("user_id") val userId: String? = null,
    @SerialName("is_anonymous") val isAnonymous: Boolean = false,
    @SerialName("allow_followup") val allowFollowup: Boolean = true,
    @SerialName("allow_public_promotion") val allowPublicPromotion: Boolean = false,
    val kind: String = "bug",
    val module: String = "other",
    val platform: String = "android",
    @SerialName("app_version") val appVersion: String = "",
    @SerialName("os_version") val osVersion: String = "",
    @SerialName("device_class") val deviceClass: String = "",
    val title: String = "",
    val body: String = "",
    @SerialName("input_method") val inputMethod: String = "text",
    val status: String = "new",
    val severity: String = "medium",
    @SerialName("linked_proposal_id") val linkedProposalId: String? = null,
    @SerialName("public_reply") val publicReply: String? = null,
    @SerialName("public_reply_at") val publicReplyAt: String? = null,
    @SerialName("ai_summary") val aiSummary: String? = null,
    @SerialName("ai_tags") val aiTags: List<String>? = null,
    @SerialName("ai_sentiment") val aiSentiment: String? = null,
    @SerialName("ai_cluster_key") val aiClusterKey: String? = null,
    @SerialName("attachment_count") val attachmentCount: Int? = null,
    @SerialName("has_audio") val hasAudio: Boolean? = null
)

@Serializable
data class AdminFeedbackInboxPage(
    val items: List<AdminFeedbackSummary> = emptyList(),
    @SerialName("total_count") val totalCount: Int = 0,
    @SerialName("new_count") val newCount: Int = 0,
    @SerialName("critical_count") val criticalCount: Int = 0,
    @SerialName("gemini_configured") val geminiConfigured: Boolean = false
)

@Serializable
data class AdminFeedbackAttachment(
    val id: String,
    @SerialName("feedback_id") val feedbackId: String,
    val kind: String,
    @SerialName("storage_path") val storagePath: String,
    @SerialName("thumb_path") val thumbPath: String? = null,
    @SerialName("mime_type") val mimeType: String,
    @SerialName("size_bytes") val sizeBytes: Int,
    val width: Int? = null,
    val height: Int? = null,
    @SerialName("duration_sec") val durationSec: Double? = null,
    @SerialName("is_redacted") val isRedacted: Boolean = false,
    @SerialName("expires_at") val expiresAt: String = "",
    @SerialName("purged_at") val purgedAt: String? = null
)

@Serializable
data class AdminSignedMediaItem(
    @SerialName("attachment_id") val attachmentId: String,
    val kind: String,
    @SerialName("mime_type") val mimeType: String,
    @SerialName("size_bytes") val sizeBytes: Int,
    @SerialName("duration_sec") val durationSec: Double? = null,
    @SerialName("signed_url") val signedUrl: String? = null,
    @SerialName("thumb_signed_url") val thumbSignedUrl: String? = null
)

@Serializable
data class AdminSignedMediaResponse(
    @SerialName("feedback_id") val feedbackId: String,
    val media: List<AdminSignedMediaItem> = emptyList()
)

@Serializable
data class AdminFeedbackDetailItem(
    val id: String,
    @SerialName("created_at") val createdAt: String = "",
    @SerialName("updated_at") val updatedAt: String = "",
    @SerialName("user_id") val userId: String? = null,
    @SerialName("is_anonymous") val isAnonymous: Boolean = false,
    @SerialName("allow_followup") val allowFollowup: Boolean = true,
    @SerialName("allow_public_promotion") val allowPublicPromotion: Boolean = false,
    @SerialName("ai_consent") val aiConsent: Boolean = true,
    val kind: String = "bug",
    val module: String = "other",
    val platform: String = "android",
    @SerialName("app_version") val appVersion: String = "",
    @SerialName("os_version") val osVersion: String = "",
    @SerialName("device_class") val deviceClass: String = "",
    val title: String = "",
    val body: String = "",
    @SerialName("input_method") val inputMethod: String = "text",
    @SerialName("diagnostics_json") val diagnosticsJson: JsonObject? = null,
    val status: String = "new",
    val severity: String = "medium",
    @SerialName("duplicate_of") val duplicateOf: String? = null,
    @SerialName("linked_proposal_id") val linkedProposalId: String? = null,
    @SerialName("admin_notes") val adminNotes: String? = null,
    @SerialName("public_reply") val publicReply: String? = null,
    @SerialName("public_reply_at") val publicReplyAt: String? = null,
    @SerialName("ai_summary") val aiSummary: String? = null,
    @SerialName("ai_tags") val aiTags: List<String>? = null,
    @SerialName("ai_sentiment") val aiSentiment: String? = null,
    @SerialName("ai_cluster_key") val aiClusterKey: String? = null
)

@Serializable
data class AdminFeedbackDetailResponse(
    val item: AdminFeedbackDetailItem,
    val attachments: List<AdminFeedbackAttachment> = emptyList(),
    @SerialName("gemini_configured") val geminiConfigured: Boolean = false
)

@Serializable
data class AdminDigestTheme(
    @SerialName("cluster_title") val clusterTitle: String,
    val count: Int,
    val severity: String,
    val module: String,
    @SerialName("feedback_ids") val feedbackIds: List<String> = emptyList(),
    val recommendation: String
)

@Serializable
data class AdminFeedbackDigest(
    @SerialName("ai_engine") val aiEngine: String = "deterministic",
    @SerialName("gemini_configured") val geminiConfigured: Boolean = false,
    @SerialName("generated_at") val generatedAt: String = "",
    @SerialName("executive_summary") val executiveSummary: String = "",
    val themes: List<AdminDigestTheme> = emptyList(),
    @SerialName("top_actions") val topActions: List<String> = emptyList(),
    @SerialName("markdown_report") val markdownReport: String = ""
)
