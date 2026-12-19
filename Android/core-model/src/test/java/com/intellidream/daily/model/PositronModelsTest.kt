package com.intellidream.daily.model

import kotlinx.serialization.json.Json
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertTrue
import org.junit.Test

class PositronModelsTest {
    private val json = Json {
        ignoreUnknownKeys = true
        isLenient = true
    }

    @Test
    fun decodesCloudNodeWithQuotasAndProjects() {
        val raw = """
            {
              "device_key": "hawkeye-mac",
              "display_name": "HAWKEYE",
              "platform": "darwin",
              "daemon_version": "0.1.0",
              "status": "online",
              "lan_host": "192.168.1.42",
              "lan_port": 19850,
              "projects_json": [
                {"slug": "daily", "display_name": "Daily", "current_branch": "main", "is_dirty": false}
              ],
              "quota_snapshot_json": {
                "collected_at": "2026-12-19T10:00:00Z",
                "providers": [
                  {
                    "provider": "antigravity",
                    "source": "agy usage --json",
                    "groups": [
                      {
                        "name": "Gemini",
                        "buckets": [
                          {"id": "gemini-5h", "name": "5h", "window": "5h", "remaining_fraction": 0.74, "reset_time": "2026-12-19T14:00:00Z"},
                          {"id": "gemini-weekly", "name": "Weekly", "window": "7d", "remaining_fraction": 0.89}
                        ]
                      }
                    ]
                  }
                ]
              }
            }
        """.trimIndent()

        val node = json.decodeFromString<PositronCloudNodeRow>(raw)
        assertEquals("hawkeye-mac", node.deviceKey)
        assertTrue(node.isOnline)
        assertEquals("daily", node.projectsJson?.firstOrNull()?.slug)
        assertEquals(74, node.quotaSnapshotJson?.geminiFiveHourPct)
        assertEquals(89, node.quotaSnapshotJson?.geminiWeeklyPct)
    }

    @Test
    fun decodesCloudMissionAwaitingApproval() {
        val raw = """
            {
              "id": "11111111-2222-3333-4444-555555555555",
              "target_node_key": "hawkeye-mac",
              "source_device_key": "trapper",
              "source_device_name": "Pixel 9 Pro",
              "project_slug": "daily",
              "provider": "antigravity",
              "model": "gemini-3-pro",
              "execution_mode": "safe-worktree",
              "title": "Run tests",
              "prompt_text": "Run unit tests and report failures",
              "status": "awaiting_approval",
              "pending_approval_json": {
                "request_id": "req-42",
                "kind": "command",
                "title": "Execute Gradle tests",
                "command_preview": "./gradlew :core-model:testDebugUnitTest",
                "risk_level": "medium"
              }
            }
        """.trimIndent()

        val row = json.decodeFromString<PositronCloudMissionRow>(raw)
        val mission = row.toMission()
        assertEquals(PositronMissionStatus.AWAITING_APPROVAL, mission.status)
        assertTrue(mission.isWaitingApproval)
        assertNotNull(mission.pendingApproval)
        assertEquals("req-42", mission.pendingApproval?.requestId)
        assertEquals("./gradlew :core-model:testDebugUnitTest", mission.pendingApproval?.commandPreview)
    }

    @Test
    fun quotaBucketClampsPercentage() {
        val over = PositronQuotaBucket(id = "x", remainingFraction = 1.4)
        val under = PositronQuotaBucket(id = "y", remainingFraction = -0.2)
        assertEquals(100, over.remainingPercent)
        assertEquals(0, under.remainingPercent)
    }

    @Test
    fun decodesRouteRecommendation() {
        val raw = """
            {
              "provider": "ollama",
              "model": "gemma4:31b",
              "tier": "impulse",
              "reason": "Local inference ($0)",
              "fallback_providers": ["antigravity"]
            }
        """.trimIndent()
        val rec = json.decodeFromString<PositronRouteRecommendation>(raw)
        assertEquals("ollama", rec.provider)
        assertEquals("gemma4:31b", rec.model)
        assertEquals("impulse", rec.tier)
        assertEquals(listOf("antigravity"), rec.fallbackProviders)
    }
}
