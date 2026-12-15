package com.intellidream.daily.model

import kotlinx.serialization.Serializable
import kotlinx.serialization.json.Json
import kotlinx.serialization.json.JsonArray
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import kotlinx.serialization.json.buildJsonArray
import kotlinx.serialization.json.buildJsonObject
import kotlinx.serialization.json.put
import java.time.Instant
import java.util.Locale
import java.util.TimeZone

@Serializable
data class FeedbackDiagnosticEvent(
    val timestamp: String,
    val category: String,
    val level: String,
    val message: String
)

/**
 * Thread-safe in-memory ring-buffer storing the last 80 sanitized technical events.
 * Strictly scrubs tokens, emails, IPs, and phone numbers before buffering or preview.
 */
class FeedbackDiagnosticsBuffer(val maxCapacity: Int = 80) {
    private val lock = Any()
    private val events = ArrayDeque<FeedbackDiagnosticEvent>(maxCapacity)

    fun record(category: String, level: String = "info", message: String) {
        val ev = FeedbackDiagnosticEvent(
            timestamp = Instant.now().toString(),
            category = sanitize(category).take(40),
            level = sanitize(level).take(16),
            message = sanitize(message).take(320)
        )
        synchronized(lock) {
            if (events.size >= maxCapacity) {
                events.removeFirst()
            }
            events.addLast(ev)
        }
    }

    fun recentEvents(): List<FeedbackDiagnosticEvent> = synchronized(lock) {
        events.toList()
    }

    fun clear() = synchronized(lock) {
        events.clear()
    }

    fun buildDiagnosticsPayload(
        module: FeedbackModule,
        appVersion: String,
        osVersion: String,
        deviceClass: String,
        includeBasicContext: Boolean,
        includeLogs: Boolean
    ): JsonObject? {
        if (!includeBasicContext && !includeLogs) return null

        val baseEntries = mutableMapOf<String, kotlinx.serialization.json.JsonElement>()
        if (includeBasicContext) {
            baseEntries["platform"] = JsonPrimitive("android")
            baseEntries["module"] = JsonPrimitive(module.wireValue)
            baseEntries["app_version"] = JsonPrimitive(appVersion)
            baseEntries["os_version"] = JsonPrimitive(osVersion)
            baseEntries["device_class"] = JsonPrimitive(deviceClass)
            baseEntries["locale"] = JsonPrimitive(Locale.getDefault().toLanguageTag())
            baseEntries["timezone"] = JsonPrimitive(TimeZone.getDefault().id)
        }

        if (includeLogs) {
            val current = recentEvents().toMutableList()
            while (current.isNotEmpty()) {
                val arr = buildJsonArray {
                    for (ev in current) {
                        add(buildJsonObject {
                            put("ts", ev.timestamp)
                            put("cat", ev.category)
                            put("lvl", ev.level)
                            put("msg", ev.message)
                        })
                    }
                }
                baseEntries["recent_events"] = arr
                val candidate = JsonObject(baseEntries)
                if (candidate.toString().toByteArray(Charsets.UTF_8).size <= 14_500) {
                    return candidate
                }
                val drop = maxOf(1, current.size / 4)
                repeat(drop) { if (current.isNotEmpty()) current.removeAt(0) }
            }
            baseEntries["recent_events"] = JsonArray(emptyList())
        }

        return JsonObject(baseEntries)
    }

    fun buildPrettyPreviewJson(
        module: FeedbackModule,
        appVersion: String,
        osVersion: String,
        deviceClass: String,
        includeBasicContext: Boolean,
        includeLogs: Boolean
    ): String {
        val payload = buildDiagnosticsPayload(
            module = module,
            appVersion = appVersion,
            osVersion = osVersion,
            deviceClass = deviceClass,
            includeBasicContext = includeBasicContext,
            includeLogs = includeLogs
        ) ?: return "{\n  \"telemetry\": \"disabled (0 diagnostics sent)\"\n}"
        return prettyJson.encodeToString(JsonObject.serializer(), payload)
    }

    companion object {
        val shared = FeedbackDiagnosticsBuffer()

        private val prettyJson = Json { prettyPrint = true }

        private val bearerRegex = Regex("""Bearer\s+[A-Za-z0-9\-._~+/]+=*""", RegexOption.IGNORE_CASE)
        private val jwtRegex = Regex("""\beyJ[A-Za-z0-9_-]{10,}\.[A-Za-z0-9_-]{10,}\.[A-Za-z0-9_-]{10,}\b""")
        private val patRegex = Regex("""\bsbp_[A-Za-z0-9]{12,}\b""")
        private val sbKeyRegex = Regex("""\bsb_(publishable|secret)_[A-Za-z0-9_-]{10,}\b""")
        private val googleKeyRegex = Regex("""\bAIza[0-9A-Za-z_-]{20,}\b""")
        private val emailRegex = Regex("""[A-Z0-9._%+-]+@[A-Z0-9.-]+\.[A-Z]{2,}""", RegexOption.IGNORE_CASE)
        private val ipv4Regex = Regex("""\b(?:\d{1,3}\.){3}\d{1,3}\b""")
        private val phoneRegex = Regex("""(?:\+?\d[\d\s().-]{7,}\d)""")

        fun sanitize(raw: String): String {
            var text = raw
            text = bearerRegex.replace(text, "Bearer [REDACTED]")
            text = jwtRegex.replace(text, "[JWT_REDACTED]")
            text = patRegex.replace(text, "[PAT_REDACTED]")
            text = sbKeyRegex.replace(text, "[SB_KEY_REDACTED]")
            text = googleKeyRegex.replace(text, "[API_KEY_REDACTED]")
            text = emailRegex.replace(text, "[EMAIL_REDACTED]")
            text = ipv4Regex.replace(text, "[IP_REDACTED]")
            text = phoneRegex.replace(text) { m ->
                if (m.value.count { it.isDigit() } >= 8) "[PHONE_REDACTED]" else m.value
            }
            return text
        }
    }
}
