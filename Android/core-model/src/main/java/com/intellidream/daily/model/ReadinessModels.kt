package com.intellidream.daily.model

import kotlinx.serialization.SerialName
import kotlinx.serialization.Serializable

/**
 * Clinical Readiness Domain Models (Oura 2026 + Google Health 3-Pillar / 10-Contributor)
 * 1:1 mathematical and JSON contract parity with Swift DailyCore & Supabase health-engine.
 */

enum class ReadinessStatus(val rawValue: String, val colorHex: String) {
    OPTIMAL("Optimal", "#00D09C"),
    GOOD("Good", "#3897F0"),
    FAIR("Fair", "#FF9500"),
    PAY_ATTENTION("Pay Attention", "#FF5E57"),
    UNAVAILABLE("Unavailable", "#8E8E93");

    companion object {
        fun fromScore(score: Int): ReadinessStatus = when {
            score >= 85 -> OPTIMAL
            score >= 70 -> GOOD
            score >= 55 -> FAIR
            else -> PAY_ATTENTION
        }

        fun fromRaw(raw: String?): ReadinessStatus =
            entries.firstOrNull { it.rawValue.equals(raw, ignoreCase = true) } ?: UNAVAILABLE
    }
}

@Serializable
data class ReadinessContributor(
    val id: String,
    val title: String,
    @SerialName("pillar_id") val pillarId: String,
    val score: Int? = null,
    val status: String = "Unavailable",
    @SerialName("formatted_value") val formattedValue: String = "--",
    @SerialName("delta_text") val deltaText: String? = null,
    @SerialName("baseline_text") val baselineText: String? = null,
    @SerialName("base_weight") val baseWeight: Double,
    @SerialName("effective_weight") val effectiveWeight: Double = 0.0,
    @SerialName("is_available") val isAvailable: Boolean = false,
    @SerialName("source_device") val sourceDevice: String? = null
) {
    val statusEnum: ReadinessStatus
        get() = ReadinessStatus.fromRaw(status).takeIf { it != ReadinessStatus.UNAVAILABLE }
            ?: score?.let { ReadinessStatus.fromScore(it) }
            ?: ReadinessStatus.UNAVAILABLE
}

@Serializable
data class ReadinessPillarScore(
    val id: String,
    val title: String,
    val score: Int = 0,
    val status: String = "Unavailable",
    @SerialName("base_weight") val baseWeight: Double,
    @SerialName("effective_weight") val effectiveWeight: Double = 0.0,
    @SerialName("has_data") val hasData: Boolean = false,
    val contributors: List<ReadinessContributor> = emptyList()
) {
    val statusEnum: ReadinessStatus
        get() = if (!hasData) ReadinessStatus.UNAVAILABLE else ReadinessStatus.fromScore(score)
}

@Serializable
data class ReadinessPillarsContainer(
    val recovery: ReadinessPillarScore,
    val sleep: ReadinessPillarScore,
    @SerialName("body_balance") val bodyBalance: ReadinessPillarScore
) {
    val allPillars: List<ReadinessPillarScore>
        get() = listOf(recovery, sleep, bodyBalance)
}

@Serializable
data class ReadinessSummary(
    val score: Int = 0,
    @SerialName("has_data") val hasData: Boolean = false,
    val status: String = "Unavailable",
    val headline: String = "Wear Your Device Tonight",
    val narrative: String = "Collecting baseline recovery, sleep, and body balance telemetry.",
    @SerialName("active_signals_count") val activeSignalsCount: Int = 0,
    @SerialName("total_signals_count") val totalSignalsCount: Int = 10,
    val confidence: String = "Unavailable",
    @SerialName("primary_source_device") val primarySourceDevice: String? = null,
    val pillars: ReadinessPillarsContainer
) {
    val statusEnum: ReadinessStatus
        get() = if (!hasData) ReadinessStatus.UNAVAILABLE else ReadinessStatus.fromScore(score)
}
