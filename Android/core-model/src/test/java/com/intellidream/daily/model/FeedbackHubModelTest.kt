package com.intellidream.daily.model

import kotlinx.serialization.json.Json
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertTrue
import org.junit.Test

class FeedbackHubModelTest {

    @Test
    fun `diagnostics sanitizer strips secrets and PII`() {
        val jwt = "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJzdWIiOiIxMjM0NTY3ODkwIn0.dozjgNryP4J3jVmNHl0w5N_XgL0n3I9PlFUP0THsR8U"
        val pat = listOf("sbp", "0123456789abcdef0123456789abcdef").joinToString("_")
        val raw = "Failed for user@example.com from 10.0.0.42 phone +40 722 123 456 Bearer $jwt and $pat"
        val clean = FeedbackDiagnosticsBuffer.sanitize(raw)

        assertFalse(clean.contains("user@example.com"))
        assertFalse(clean.contains("10.0.0.42"))
        assertFalse(clean.contains("722 123 456"))
        assertFalse(clean.contains("eyJhbGci"))
        assertFalse(clean.contains(pat))
        assertTrue(clean.contains("[EMAIL_REDACTED]"))
        assertTrue(clean.contains("[IP_REDACTED]"))
        assertTrue(clean.contains("[PHONE_REDACTED]"))
        assertTrue(clean.contains("Bearer [REDACTED]"))
        assertTrue(clean.contains("[PAT_REDACTED]"))
    }

    @Test
    fun `diagnostics buffer caps 80 items and stays under 16 KB`() {
        val buffer = FeedbackDiagnosticsBuffer(maxCapacity = 80)
        repeat(120) { i ->
            buffer.record("sync", "warn", "Event $i " + "x".repeat(200))
        }

        val events = buffer.recentEvents()
        assertEquals(80, events.size)
        assertTrue(events.first().message.contains("Event 40"))

        val jsonObj = buffer.buildDiagnosticsPayload(
            module = FeedbackModule.HEALTH,
            appVersion = "1.0",
            osVersion = "16",
            deviceClass = "phone",
            includeBasicContext = true,
            includeLogs = true
        )
        assertNotNull(jsonObj)
        assertTrue(jsonObj.toString().toByteArray(Charsets.UTF_8).size <= 16_384)
    }

    @Test
    fun `feedback ingest response decodes cleanly`() {
        val raw = """
            {
              "ok": true,
              "feedback_id": "11111111-1111-1111-1111-111111111111",
              "status": "new",
              "title": "Sleep chart clipping",
              "ai_engine": "deterministic",
              "gemini_configured": false,
              "ai_summary": "Hypnogram clips",
              "ai_tags": ["health", "ui-polish"],
              "upload_urls": []
            }
        """.trimIndent()
        val parsed = Json { ignoreUnknownKeys = true }.decodeFromString<FeedbackIngestResponse>(raw)
        assertTrue(parsed.ok)
        assertEquals("deterministic", parsed.aiEngine)
        assertEquals(2, parsed.aiTags.size)
    }
}
