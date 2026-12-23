package com.intellidream.daily.model

import kotlinx.serialization.SerialName
import kotlinx.serialization.Serializable
import java.time.Instant
import java.time.ZoneOffset
import java.time.ZonedDateTime
import java.util.Locale
import java.util.UUID

@Serializable
enum class PoesisEntryKind(
    val wireValue: String,
    val displayName: String,
    val lcarsLabel: String
) {
    @SerialName("poem") POEM("poem", "Poem", "VERSE"),
    @SerialName("prose") PROSE("prose", "Prose", "PROSE"),
    @SerialName("journal") JOURNAL("journal", "Journal", "LOG");

    companion object {
        fun fromWire(value: String?): PoesisEntryKind =
            entries.firstOrNull { it.wireValue.equals(value, ignoreCase = true) } ?: POEM
    }
}

@Serializable
enum class PoesisLanguage(
    val wireValue: String,
    val shortLabel: String,
    val localeTag: String
) {
    @SerialName("ro") RO("ro", "RO", "ro-RO"),
    @SerialName("en") EN("en", "EN", "en-US"),
    @SerialName("mixed") MIXED("mixed", "RO/EN", "ro-RO");

    companion object {
        fun fromWire(value: String?): PoesisLanguage =
            entries.firstOrNull { it.wireValue.equals(value, ignoreCase = true) } ?: RO
    }
}

@Serializable
enum class PoesisMood(
    val wireValue: String,
    val displayName: String,
    val accentHex: String
) {
    @SerialName("serene") SERENE("serene", "Serene", "#34D399"),
    @SerialName("melancholic") MELANCHOLIC("melancholic", "Melancholic", "#60A5FA"),
    @SerialName("inspired") INSPIRED("inspired", "Inspired", "#FBBF24"),
    @SerialName("reflective") REFLECTIVE("reflective", "Reflective", "#A78BFA"),
    @SerialName("joyful") JOYFUL("joyful", "Joyful", "#F59E0B"),
    @SerialName("nocturnal") NOCTURNAL("nocturnal", "Nocturnal", "#818CF8"),
    @SerialName("stormy") STORMY("stormy", "Stormy", "#94A3B8"),
    @SerialName("grateful") GRATEFUL("grateful", "Grateful", "#FB7185");

    companion object {
        fun fromWire(value: String?): PoesisMood? =
            entries.firstOrNull { it.wireValue.equals(value, ignoreCase = true) }
    }
}

@Serializable
enum class PoesisFontFamily(val wireValue: String, val displayName: String) {
    @SerialName("serif") SERIF("serif", "Serif"),
    @SerialName("sans") SANS("sans", "Sans"),
    @SerialName("mono") MONO("mono", "Type"),
    @SerialName("italic") ITALIC("italic", "Italic")
}

@Serializable
enum class PoesisAlignment(val wireValue: String) {
    @SerialName("leading") LEADING("leading"),
    @SerialName("center") CENTER("center"),
    @SerialName("trailing") TRAILING("trailing")
}

@Serializable
enum class PoesisPaperTheme(
    val wireValue: String,
    val displayName: String,
    val bgHex: String,
    val bgSecondaryHex: String,
    val inkHex: String,
    val mutedInkHex: String,
    val accentHex: String,
    val isLightPaper: Boolean = false
) {
    @SerialName("midnight_ink") MIDNIGHT_INK("midnight_ink", "Midnight", "#0B1020", "#131C33", "#E8EDF7", "#92A3C4", "#7DD3FC"),
    @SerialName("warm_parchment") WARM_PARCHMENT("warm_parchment", "Parchment", "#F5EFE1", "#EAE0CB", "#2C2318", "#73634E", "#92400E", true),
    @SerialName("obsidian_gold") OBSIDIAN_GOLD("obsidian_gold", "Obsidian", "#0D0B09", "#191510", "#F4EFE6", "#B7A684", "#D4AF37"),
    @SerialName("aurora_glass") AURORA_GLASS("aurora_glass", "Aurora", "#0F172A", "#18243D", "#EEF6FF", "#8FB2D9", "#38BDF8"),
    @SerialName("rose_velvet") ROSE_VELVET("rose_velvet", "Velvet", "#1E1218", "#2D1924", "#F7E9EF", "#C29BAE", "#E5A0B8")
}

@Serializable
enum class PoesisFontSize(val wireValue: String, val label: String, val bodySp: Float, val lineHeightSp: Float) {
    @SerialName("small") SMALL("small", "S", 15.5f, 23f),
    @SerialName("medium") MEDIUM("medium", "M", 18f, 27.5f),
    @SerialName("large") LARGE("large", "L", 21f, 32f)
}

@Serializable
data class PoesisStyle(
    val font: PoesisFontFamily = PoesisFontFamily.SERIF,
    val align: PoesisAlignment = PoesisAlignment.LEADING,
    val paper: PoesisPaperTheme = PoesisPaperTheme.MIDNIGHT_INK,
    val fontSize: PoesisFontSize = PoesisFontSize.MEDIUM,
    val dropCap: Boolean = false,
    val stanzaDivider: Boolean = true
) {
    companion object {
        fun defaultFor(kind: PoesisEntryKind): PoesisStyle = when (kind) {
            PoesisEntryKind.POEM -> PoesisStyle(
                font = PoesisFontFamily.SERIF,
                align = PoesisAlignment.CENTER,
                paper = PoesisPaperTheme.MIDNIGHT_INK,
                stanzaDivider = true
            )
            PoesisEntryKind.PROSE -> PoesisStyle(
                font = PoesisFontFamily.SERIF,
                align = PoesisAlignment.LEADING,
                paper = PoesisPaperTheme.WARM_PARCHMENT,
                dropCap = true,
                stanzaDivider = false
            )
            PoesisEntryKind.JOURNAL -> PoesisStyle(
                font = PoesisFontFamily.SERIF,
                align = PoesisAlignment.LEADING,
                paper = PoesisPaperTheme.OBSIDIAN_GOLD,
                stanzaDivider = false
            )
        }
    }
}

@Serializable
data class PoesisContextMeta(
    val location: String? = null,
    val weather: String? = null,
    val temperatureC: Double? = null,
    val moonPhase: String? = null,
    val stressLabel: String? = null,
    val stardate: String? = null
) {
    fun summaryParts(): List<String> = buildList {
        location?.takeIf { it.isNotBlank() }?.let { add(it) }
        when {
            temperatureC != null -> add("${Math.round(temperatureC)}°C")
            !weather.isNullOrBlank() -> add(weather)
        }
        moonPhase?.takeIf { it.isNotBlank() }?.let { add(it) }
        stressLabel?.takeIf { it.isNotBlank() }?.let { add(it) }
    }
}

@Serializable
data class PoesisCollection(
    val id: String = UUID.randomUUID().toString(),
    @SerialName("user_id") val userId: String? = null,
    val title: String,
    val description: String = "",
    val icon: String = "book.closed",
    @SerialName("color_hex") val colorHex: String = "#A78BFA",
    @SerialName("sort_order") val sortOrder: Int = 0,
    @SerialName("is_deleted") val isDeleted: Boolean = false,
    @SerialName("created_at") val createdAt: String = Instant.now().toString(),
    @SerialName("updated_at") val updatedAt: String = Instant.now().toString()
)

@Serializable
data class PoesisEntry(
    val id: String = UUID.randomUUID().toString(),
    @SerialName("user_id") val userId: String? = null,
    @SerialName("collection_id") val collectionId: String? = null,
    @SerialName("entry_kind") val entryKind: PoesisEntryKind = PoesisEntryKind.POEM,
    val title: String = "",
    val subtitle: String = "",
    val body: String = "",
    val excerpt: String = "",
    val language: PoesisLanguage = PoesisLanguage.RO,
    val mood: PoesisMood? = null,
    val tags: List<String> = emptyList(),
    @SerialName("style_json") val style: PoesisStyle = PoesisStyle.defaultFor(entryKind),
    @SerialName("context_meta") val contextMeta: PoesisContextMeta? = null,
    @SerialName("source_tagdos_note_id") val sourceTagdosNoteId: String? = null,
    @SerialName("source_prism_clip_id") val sourcePrismClipId: String? = null,
    @SerialName("word_count") val wordCount: Int = 0,
    @SerialName("stanza_count") val stanzaCount: Int = 0,
    @SerialName("is_pinned") val isPinned: Boolean = false,
    @SerialName("is_favorite") val isFavorite: Boolean = false,
    @SerialName("is_veiled") val isVeiled: Boolean = false,
    @SerialName("is_draft") val isDraft: Boolean = false,
    @SerialName("is_deleted") val isDeleted: Boolean = false,
    @SerialName("sort_order") val sortOrder: Double? = null,
    @SerialName("written_at") val writtenAt: String = Instant.now().toString(),
    @SerialName("created_at") val createdAt: String = Instant.now().toString(),
    @SerialName("updated_at") val updatedAt: String = Instant.now().toString()
) {
    val displayTitle: String
        get() {
            val trimmed = title.trim()
            if (trimmed.isNotEmpty()) return trimmed
            val firstLine = body.lineSequence().map { it.trim() }.firstOrNull { it.isNotEmpty() }
            return when {
                firstLine == null -> "Untitled ${entryKind.displayName}"
                firstLine.length > 44 -> firstLine.take(44) + "…"
                else -> firstLine
            }
        }

    val writtenAtEpochMs: Long
        get() = runCatching { Instant.parse(writtenAt).toEpochMilli() }.getOrElse { System.currentTimeMillis() }

    val stardate: String
        get() = PoesisStardate.format(writtenAtEpochMs)
}

object PoesisStardate {
    fun compute(epochMs: Long): Double {
        val zdt = Instant.ofEpochMilli(epochMs).atZone(ZoneOffset.UTC)
        val year = zdt.year
        val start = ZonedDateTime.of(year, 1, 1, 0, 0, 0, 0, ZoneOffset.UTC).toInstant().toEpochMilli()
        val next = ZonedDateTime.of(year + 1, 1, 1, 0, 0, 0, 0, ZoneOffset.UTC).toInstant().toEpochMilli()
        val span = (next - start).coerceAtLeast(1L).toDouble()
        val fraction = ((epochMs - start).toDouble() / span).coerceIn(0.0, 1.0)
        return (year - 1978) * 1000.0 + fraction * 1000.0
    }

    fun format(epochMs: Long): String =
        String.format(Locale.US, "%.1f", compute(epochMs))

    fun displayString(epochMs: Long): String = "STARDATE ${format(epochMs)}"
}

object PoesisFormattingEngine {
    private val stanzaRegexes: List<Regex> = listOf(
        "strofa noua",
        "paragraf nou",
        "new stanza",
        "new paragraph"
    ).map { buildCommandRegex(it) }

    private val lineRegexes: List<Regex> = listOf(
        "vers nou",
        "linie noua",
        "rand nou",
        "new line",
        "next line"
    ).map { buildCommandRegex(it) }

    private fun buildCommandRegex(ascii: String): Regex {
        val body = buildString {
            for (ch in ascii) {
                when (ch) {
                    ' ' -> append("\\s+")
                    'a' -> append("[aăâ]")
                    'i' -> append("[iî]")
                    's' -> append("[sșş]")
                    't' -> append("[tțţ]")
                    else -> append(ch)
                }
            }
        }
        return Regex("(?i)[,;:.]?[ \\t]*(?<![\\p{L}\\p{N}])$body(?![\\p{L}\\p{N}])[,;:.]?[ \\t]*")
    }

    fun computeExcerpt(body: String, kind: PoesisEntryKind, maxChars: Int = 180): String {
        val trimmed = body.trim()
        if (trimmed.isEmpty()) return ""
        val raw = if (kind == PoesisEntryKind.POEM) {
            trimmed.lineSequence()
                .map { it.trim() }
                .filter { it.isNotEmpty() }
                .take(3)
                .joinToString("\n")
        } else {
            trimmed.replace(Regex("\\s+"), " ")
        }
        return if (raw.length <= maxChars) raw else raw.take(maxChars - 1).trimEnd() + "…"
    }

    fun computeWordCount(body: String): Int {
        val trimmed = body.trim()
        if (trimmed.isEmpty()) return 0
        return trimmed.split(Regex("\\s+")).count { it.isNotBlank() }
    }

    fun computeStanzaCount(body: String): Int {
        val trimmed = body.trim()
        if (trimmed.isEmpty()) return 0
        return trimmed.replace("\r\n", "\n")
            .split("\n\n")
            .count { it.isNotBlank() }
            .coerceAtLeast(1)
    }

    fun countVerses(body: String): Int =
        body.lineSequence().count { it.isNotBlank() }

    fun splitStanzas(body: String): List<List<String>> {
        val normalized = body.replace("\r\n", "\n").replace("\r", "\n")
        val stanzas = mutableListOf<List<String>>()
        val current = mutableListOf<String>()
        for (line in normalized.split('\n')) {
            if (line.isBlank()) {
                if (current.isNotEmpty()) {
                    stanzas.add(current.toList())
                    current.clear()
                }
            } else {
                current.add(line)
            }
        }
        if (current.isNotEmpty()) {
            stanzas.add(current.toList())
        }
        return stanzas
    }

    fun processVoiceTranscript(text: String, commandsEnabled: Boolean = true): String {
        if (!commandsEnabled || text.isEmpty()) return text
        var output = text
        for (rx in stanzaRegexes) {
            output = rx.replace(output, "\n\n")
        }
        for (rx in lineRegexes) {
            output = rx.replace(output, "\n")
        }
        output = output.replace(Regex("[ \\t]+\\n"), "\n")
        output = output.replace(Regex("\\n[ \\t]+"), "\n")
        output = output.replace(Regex("\\n{3,}"), "\n\n")
        return output.trim(' ', '\t')
    }
}
