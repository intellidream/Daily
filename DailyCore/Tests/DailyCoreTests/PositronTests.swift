import Foundation
import Testing
@testable import DailyCore

struct PositronTests {
    @Test func testQuotaSnapshotDecodingAndHelpers() throws {
        let json = """
        {
          "collected_at": "2026-12-19T01:30:00Z",
          "providers": [
            {
              "provider": "antigravity",
              "source": "official_cli",
              "groups": [
                {
                  "name": "Gemini Models",
                  "buckets": [
                    {"id": "gemini-weekly", "name": "Weekly Limit Remaining", "window": "weekly", "remaining_fraction": 0.7654, "reset_time": "2026-12-21T14:35:48Z"},
                    {"id": "gemini-5h", "name": "Five Hour Limit Remaining", "window": "5h", "remaining_fraction": 0.9753, "reset_time": "2026-12-19T06:02:08Z"}
                  ]
                },
                {
                  "name": "Claude and GPT models",
                  "buckets": [
                    {"id": "3p-5h", "name": "Five Hour Limit Remaining", "window": "5h", "remaining_fraction": 1.0}
                  ]
                }
              ]
            }
          ]
        }
        """.data(using: .utf8)!

        let snap = try JSONDecoder().decode(PositronQuotaSnapshot.self, from: json)
        #expect(snap.geminiWeeklyPct == 77)
        #expect(snap.geminiFiveHourPct == 98)
        #expect(snap.thirdPartyFiveHourPct == 100)
    }

    @Test func testMissionAndApprovalRoundTrip() throws {
        let json = """
        {
          "id": "m-1",
          "project_slug": "daily",
          "provider": "antigravity",
          "model": "gemini-4-hydrogen-low",
          "mode": "safe-worktree",
          "use_worktree": true,
          "worktree_branch": "positron/fix-badge-1234",
          "prompt_text": "Fix badge padding",
          "status": "awaiting_approval",
          "pending_approval": {
            "request_id": "perm-99",
            "kind": "execute",
            "title": "Run swift test",
            "command_preview": "swift test --filter PositronTests",
            "risk_level": "medium",
            "options": [
              {"option_id": "allow_once", "name": "Allow once", "kind": "allow_once"},
              {"option_id": "deny", "name": "Deny", "kind": "reject_once"}
            ]
          },
          "usage": {"input_tokens": 1200, "output_tokens": 80, "total_tokens": 1280}
        }
        """.data(using: .utf8)!

        let ms = try JSONDecoder().decode(PositronMission.self, from: json)
        #expect(ms.status == .awaitingApproval)
        #expect(ms.mode == .safeWorktree)
        #expect(ms.pendingApproval?.requestId == "perm-99")
        #expect(ms.pendingApproval?.options?.count == 2)
        #expect(ms.usage?.totalTokens == 1280)

        let reencoded = try JSONEncoder().encode(ms)
        let decoded = try JSONDecoder().decode(PositronMission.self, from: reencoded)
        #expect(decoded == ms)
    }

    @Test func testCloudMissionRowConvertsToMission() throws {
        let json = """
        {
          "id": "11111111-1111-1111-1111-111111111111",
          "target_node_key": "darwin-hawkeye",
          "source_device_key": "watchos-ultra2",
          "source_device_name": "Apple Watch Ultra 2",
          "project_slug": "daily",
          "provider": "antigravity",
          "model": "gemini-4-neon-high",
          "execution_mode": "plan",
          "prompt_text": "Summarize recent commits",
          "status": "completed",
          "summary_markdown": "All clean."
        }
        """.data(using: .utf8)!

        let row = try JSONDecoder().decode(PositronCloudMissionRow.self, from: json)
        let ms = row.toMission()
        #expect(ms.id == row.id)
        #expect(ms.status == .completed)
        #expect(ms.mode == .plan)
        #expect(ms.summaryMarkdown == "All clean.")
    }

    @Test func testAppSettingsBackwardCompatibilityDefaults() throws {
        let legacyJSON = """
        {"theme":"dark","hapticsEnabled":true}
        """.data(using: .utf8)!

        let settings = try JSONDecoder().decode(AppSettings.self, from: legacyJSON)
        #expect(settings.positronEnabled == true)
        #expect(settings.positronDaemonURL == "http://127.0.0.1:19850")
        #expect(settings.positronDaemonToken == "")
        #expect(settings.positronDefaultProvider == "antigravity")
        #expect(settings.positronDefaultMode == "safe-worktree")
    }

    @Test func testRouteRecommendationDecoding() throws {
        let json = """
        {
          "provider": "ollama",
          "model": "gemma4:31b",
          "tier": "impulse",
          "reason": "Local inference ($0)",
          "fallback_providers": ["antigravity"]
        }
        """.data(using: .utf8)!
        let rec = try JSONDecoder().decode(PositronRouteRecommendation.self, from: json)
        #expect(rec.provider == "ollama")
        #expect(rec.tier == "impulse")
        #expect(rec.fallbackProviders == ["antigravity"])
    }

    @Test @MainActor func testStageDraftAndMultiProviderModels() {
        let store = PositronStore.shared
        store.stageDraft(prompt: "Fix #dev layout", contextLabel: "TagDoS", preferredProvider: "ollama")
        let consumed = store.consumeStagedDraft()
        #expect(consumed?.prompt == "Fix #dev layout")
        #expect(consumed?.contextLabel == "TagDoS")
        #expect(store.consumeStagedDraft() == nil)
        #expect(store.models(for: "auto").first?.id == "")
        #expect(!store.models(for: "claude").isEmpty)
        #expect(!store.models(for: "codex").isEmpty)
        store.selectedProviderId = "antigravity"
    }
}
