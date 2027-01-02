import XCTest
@testable import DailyCore

final class OrbitConstellationTests: XCTestCase {

    func testCommandValidationGuardsTTLReplayAndSelfLoop() {
        let nowMs: Int64 = 1_765_660_000_000
        let localKey = "macos-local"

        let validCmd = OrbitRemoteCommand(
            cmdId: "cmd-1",
            sourceDeviceKey: "watchos-ultra2",
            sourceDeviceName: "Apple Watch Ultra 2",
            targetDeviceKey: "all",
            action: .loreenVeilSet,
            payload: ["enabled": "true"],
            issuedAtMs: nowMs - 1_000,
            ttlMs: 15_000
        )

        XCTAssertTrue(
            OrbitConstellationEngine.shouldProcessCommand(
                validCmd,
                localDeviceKey: localKey,
                nowMs: nowMs,
                processedCmdIds: []
            )
        )

        // Duplicate cmdId rejected
        XCTAssertFalse(
            OrbitConstellationEngine.shouldProcessCommand(
                validCmd,
                localDeviceKey: localKey,
                nowMs: nowMs,
                processedCmdIds: ["cmd-1"]
            )
        )

        // Expired TTL rejected
        let staleCmd = OrbitRemoteCommand(
            cmdId: "cmd-2",
            sourceDeviceKey: "watchos-ultra2",
            sourceDeviceName: "Apple Watch Ultra 2",
            targetDeviceKey: localKey,
            action: .lockDevice,
            issuedAtMs: nowMs - 6_500,
            ttlMs: 5_000
        )
        XCTAssertFalse(
            OrbitConstellationEngine.shouldProcessCommand(
                staleCmd,
                localDeviceKey: localKey,
                nowMs: nowMs,
                processedCmdIds: []
            )
        )

        // Self-originated echo rejected
        let selfCmd = OrbitRemoteCommand(
            cmdId: "cmd-3",
            sourceDeviceKey: localKey,
            sourceDeviceName: "MacBook",
            targetDeviceKey: "all",
            action: .loreenVeilSet,
            issuedAtMs: nowMs,
            ttlMs: 15_000
        )
        XCTAssertFalse(
            OrbitConstellationEngine.shouldProcessCommand(
                selfCmd,
                localDeviceKey: localKey,
                nowMs: nowMs,
                processedCmdIds: []
            )
        )

        // Command targeted to another device rejected
        let otherTargetCmd = OrbitRemoteCommand(
            cmdId: "cmd-4",
            sourceDeviceKey: "watchos-ultra2",
            sourceDeviceName: "Ultra 2",
            targetDeviceKey: "windows-pc",
            action: .prismBeam,
            issuedAtMs: nowMs,
            ttlMs: 15_000
        )
        XCTAssertFalse(
            OrbitConstellationEngine.shouldProcessCommand(
                otherTargetCmd,
                localDeviceKey: localKey,
                nowMs: nowMs,
                processedCmdIds: []
            )
        )
    }

    func testFleetMergeAndHandoffCandidateElection() {
        let localKey = "ios-schmitz"
        let now = Date()
        let dbRecords = [
            OrbitDeviceRecord(
                userId: "user-1",
                deviceKey: localKey,
                displayName: "Schmitz",
                platform: .ios,
                formFactor: .phone,
                lastBatteryPct: 90,
                lastBatteryState: .unplugged,
                lastState: .active,
                lastSeenAt: now
            ),
            OrbitDeviceRecord(
                userId: "user-1",
                deviceKey: "windows-desktop",
                displayName: "Windows 11",
                platform: .windows,
                formFactor: .desktop,
                lastBatteryPct: 100,
                lastBatteryState: .full,
                lastState: .offline,
                lastSeenAt: now.addingTimeInterval(-3600)
            )
        ]

        let livePresences: [String: OrbitPresencePayload] = [
            localKey: OrbitPresencePayload(
                deviceKey: localKey,
                displayName: "Schmitz",
                platform: .ios,
                formFactor: .phone,
                state: .active,
                batteryPct: 91,
                batteryState: .unplugged,
                activeModule: "dashboard",
                lastInteractionMs: 1_765_660_010_000
            ),
            "macos-mbp": OrbitPresencePayload(
                deviceKey: "macos-mbp",
                displayName: "MacBook Pro",
                platform: .macos,
                formFactor: .desktop,
                state: .active,
                batteryPct: 82,
                batteryState: .charging,
                activeModule: "prism",
                handoff: OrbitHandoffContext(
                    type: "prism_tab",
                    title: "Swift 6 Concurrency",
                    url: "https://swift.org"
                ),
                loreenVeil: false,
                lastInteractionMs: 1_765_660_020_000
            )
        ]

        let fleet = OrbitConstellationEngine.mergeFleet(
            dbRecords: dbRecords,
            livePresences: livePresences,
            localDeviceKey: localKey
        )

        XCTAssertEqual(fleet.count, 3)
        XCTAssertEqual(fleet.first?.deviceKey, localKey)
        XCTAssertEqual(fleet.first?.batteryPct, 91)
        XCTAssertEqual(fleet.last?.deviceKey, "windows-desktop")
        XCTAssertFalse(fleet.last?.isOnline ?? true)

        let candidate = OrbitConstellationEngine.selectHandoffCandidate(
            from: fleet,
            localDeviceKey: localKey
        )
        XCTAssertEqual(candidate?.deviceKey, "macos-mbp")
        XCTAssertEqual(candidate?.handoff?.url, "https://swift.org")
    }

    func testWireJsonRoundTrip() throws {
        let payload = OrbitPresencePayload(
            deviceKey: "wearos-pw5",
            displayName: "Pixel Watch 5",
            platform: .wearos,
            formFactor: .watch,
            state: .active,
            batteryPct: 76,
            batteryState: .unplugged,
            activeModule: "constellation",
            loreenVeil: true,
            lastInteractionMs: 1_765_660_000_000,
            capabilities: OrbitDeviceCapabilities(canBeam: false, canLock: false, canFindRing: true)
        )

        let encoded = try JSONEncoder().encode(payload)
        let json = try XCTUnwrap(String(data: encoded, encoding: .utf8))
        XCTAssertTrue(json.contains("\"device_key\":\"wearos-pw5\""))
        XCTAssertTrue(json.contains("\"loreen_veil\":true"))

        let decoded = try JSONDecoder().decode(OrbitPresencePayload.self, from: encoded)
        XCTAssertEqual(decoded, payload)
    }

    func testPresenceDiffSimultaneousJoinAndLeaveRetainsDevice() {
        let localKey = "ios-schmitz"
        let macOld = OrbitPresencePayload(
            deviceKey: "macos-mbp",
            displayName: "MacBook Pro",
            platform: .macos,
            formFactor: .desktop,
            state: .active,
            batteryPct: 80,
            activeModule: "dashboard",
            lastInteractionMs: 1_000
        )
        let macNew = OrbitPresencePayload(
            deviceKey: "macos-mbp",
            displayName: "MacBook Pro",
            platform: .macos,
            formFactor: .desktop,
            state: .active,
            batteryPct: 79,
            activeModule: "prism",
            lastInteractionMs: 2_000
        )
        let androidOld = OrbitPresencePayload(
            deviceKey: "android-fold8",
            displayName: "Galaxy Z Fold 8",
            platform: .android,
            formFactor: .foldable,
            state: .active,
            lastInteractionMs: 1_000
        )
        let localPayload = OrbitPresencePayload(
            deviceKey: localKey,
            displayName: "Schmitz",
            platform: .ios,
            formFactor: .phone,
            state: .active,
            lastInteractionMs: 1_500
        )

        let current: [String: OrbitPresencePayload] = [
            localKey: localPayload,
            "macos-mbp": macOld,
            "android-fold8": androidOld
        ]

        // macos-mbp emits a simultaneous leave (old ref) + join (new ref) while android-fold8 genuinely leaves
        let updated = OrbitConstellationEngine.applyPresenceDiff(
            current: current,
            joins: [macNew],
            leaves: [macOld, androidOld, localPayload],
            localDeviceKey: localKey
        )

        XCTAssertEqual(updated["macos-mbp"]?.activeModule, "prism")
        XCTAssertEqual(updated["macos-mbp"]?.batteryPct, 79)
        XCTAssertNil(updated["android-fold8"])
        XCTAssertNotNil(updated[localKey])
    }

    func testBatteryGuardianHysteresisAndCooldown() {
        let t0 = Date(timeIntervalSince1970: 1_765_700_000)
        var state = OrbitBatteryGuardianState()

        // Drop to 14% unplugged triggers low_battery once
        let r1 = OrbitConstellationEngine.evaluateBatteryGuardian(pct: 14, batteryState: .unplugged, state: state, now: t0)
        XCTAssertEqual(r1.event, .lowBattery)
        state = r1.nextState

        // Still at 13% -> suppressed even later
        let r2 = OrbitConstellationEngine.evaluateBatteryGuardian(pct: 13, batteryState: .unplugged, state: state, now: t0.addingTimeInterval(3600))
        XCTAssertNil(r2.event)
        state = r2.nextState

        // Charging resets lowAlertSent; hitting 99% within cooldown is suppressed, after 46m emits chargedFull
        let r3 = OrbitConstellationEngine.evaluateBatteryGuardian(pct: 25, batteryState: .charging, state: state, now: t0.addingTimeInterval(600))
        XCTAssertNil(r3.event)
        XCTAssertFalse(r3.nextState.lowAlertSent)
        state = r3.nextState

        let r4 = OrbitConstellationEngine.evaluateBatteryGuardian(pct: 99, batteryState: .charging, state: state, now: t0.addingTimeInterval(2800))
        XCTAssertEqual(r4.event, .chargedFull)
        state = r4.nextState

        // Unplugging at 90% resets fullAlertSent
        let r5 = OrbitConstellationEngine.evaluateBatteryGuardian(pct: 90, batteryState: .unplugged, state: state, now: t0.addingTimeInterval(3200))
        XCTAssertNil(r5.event)
        XCTAssertFalse(r5.nextState.fullAlertSent)
    }

    func testVolumeClampAndMilestone3WireRoundTrip() throws {
        XCTAssertEqual(OrbitConstellationEngine.clampVolumePercent(level: 140, delta: nil, current: 50), 100)
        XCTAssertEqual(OrbitConstellationEngine.clampVolumePercent(level: -12, delta: nil, current: 50), 0)
        XCTAssertEqual(OrbitConstellationEngine.clampVolumePercent(level: nil, delta: 15, current: 90), 100)
        XCTAssertEqual(OrbitConstellationEngine.clampVolumePercent(level: nil, delta: -20, current: 10), 0)
        XCTAssertEqual(OrbitConstellationEngine.clampVolumePercent(level: nil, delta: 10, current: 45), 55)

        let caps = OrbitDeviceCapabilities(
            canBeam: true,
            canClipboard: true,
            canScreenDirector: true,
            canLoreenVeil: true,
            canVolume: true,
            canLock: true,
            canFindRing: true,
            canMedia: true,
            canSlides: true
        )
        let data = try JSONEncoder().encode(caps)
        let decoded = try JSONDecoder().decode(OrbitDeviceCapabilities.self, from: data)
        XCTAssertEqual(decoded, caps)
        XCTAssertEqual(OrbitRemoteAction.slideStep.rawValue, "slide_step")
        XCTAssertEqual(OrbitRemoteAction.shortcutRun.rawValue, "shortcut_run")
    }

    func testMilestone4WireContractsAiPromptAndLanAuth() throws {
        // Default decoding preserves M4 capability flags as false for older payloads
        let legacyJson = #"{"can_beam":true,"can_clipboard":true,"can_screen_director":true,"can_loreen_veil":true}"#
        let legacyCaps = try JSONDecoder().decode(OrbitDeviceCapabilities.self, from: Data(legacyJson.utf8))
        XCTAssertFalse(legacyCaps.canAiOffload)
        XCTAssertFalse(legacyCaps.canCameraShutter)
        XCTAssertFalse(legacyCaps.loreenVeilActive)
        XCTAssertNil(legacyCaps.volumePct)
        XCTAssertNil(legacyCaps.isMuted)
        XCTAssertFalse(legacyCaps.canTorch)
        XCTAssertNil(legacyCaps.torchOn)
        XCTAssertTrue(legacyCaps.canNudge)
        XCTAssertFalse(legacyCaps.canShortcuts)
        XCTAssertFalse(legacyCaps.canWatchDirector)

        let m4Caps = OrbitDeviceCapabilities(
            canVolume: true,
            canMedia: true,
            canSlides: true,
            canAiOffload: true,
            canCameraShutter: true,
            loreenVeilActive: true,
            volumePct: 73,
            isMuted: true,
            canTorch: true,
            torchOn: true,
            canNudge: true,
            canShortcuts: true,
            canWatchDirector: true
        )
        let m4Encoded = try JSONEncoder().encode(m4Caps)
        let m4Decoded = try JSONDecoder().decode(OrbitDeviceCapabilities.self, from: m4Encoded)
        XCTAssertTrue(m4Decoded.canAiOffload)
        XCTAssertTrue(m4Decoded.canCameraShutter)
        XCTAssertTrue(m4Decoded.loreenVeilActive)
        XCTAssertEqual(m4Decoded.volumePct, 73)
        XCTAssertEqual(m4Decoded.isMuted, true)
        XCTAssertTrue(m4Decoded.canTorch)
        XCTAssertEqual(m4Decoded.torchOn, true)
        XCTAssertTrue(m4Decoded.canNudge)
        XCTAssertTrue(m4Decoded.canShortcuts)
        XCTAssertTrue(m4Decoded.canWatchDirector)

        XCTAssertEqual(OrbitRemoteAction.aiOffloadRequest.rawValue, "ai_offload_request")
        XCTAssertEqual(OrbitRemoteAction.aiOffloadResult.rawValue, "ai_offload_result")
        XCTAssertEqual(OrbitRemoteAction.cameraShutter.rawValue, "camera_shutter")
        XCTAssertEqual(OrbitRemoteAction.torchToggle.rawValue, "torch_toggle")
        XCTAssertEqual(OrbitRemoteAction.hapticNudge.rawValue, "haptic_nudge")

        // Deterministic LAN token across platforms (32 lowercase hex chars, case-insensitive userId)
        let tokA = OrbitConstellationEngine.computeLanAuthToken(userId: "ABC-123-USER")
        let tokB = OrbitConstellationEngine.computeLanAuthToken(userId: "  abc-123-user ")
        XCTAssertEqual(tokA, tokB)
        XCTAssertEqual(tokA.count, 32)

        // Prompt sanitization caps cleanly at 600 chars
        let longPrompt = "  " + String(repeating: "x", count: 720) + "  "
        XCTAssertEqual(OrbitConstellationEngine.sanitizeAiPrompt(longPrompt).count, 600)
    }

    func testDropDisplayPreviewAndFileDropDecoding() throws {
        // Generic title ("Quick Drop") must NEVER mask actual contentText
        let quickDrop = OrbitDropItem(
            userId: "user-1",
            sourceDeviceKey: "win-1",
            sourceDeviceName: "Windows 11",
            dropType: .quickNote,
            title: "Quick Drop",
            contentText: "Meeting code is 4829"
        )
        XCTAssertEqual(quickDrop.displayPreview, "Meeting code is 4829")
        XCTAssertEqual(quickDrop.notificationTitle, "Quick Note · Windows 11")
        XCTAssertEqual(quickDrop.notificationBody, "Meeting code is 4829")

        // File Drop decodes cleanly from JSON and formats size + transport
        let fileJson = #"""
        {
          "id": "11111111-1111-1111-1111-111111111111",
          "user_id": "user-1",
          "source_device_key": "mac-1",
          "source_device_name": "HAWKEYE",
          "drop_type": "file",
          "title": "Contract_2026.pdf",
          "file_name": "Contract_2026.pdf",
          "file_size": 2400000,
          "mime_type": "application/pdf",
          "lan_token": "abc123",
          "transport": "lan",
          "is_consumed": false,
          "created_at": "2026-12-18T11:00:00Z",
          "expires_at": "2026-12-19T11:00:00Z"
        }
        """#
        let decoder = JSONDecoder()
        decoder.dateDecodingStrategy = .iso8601
        let decodedFile = try decoder.decode(OrbitDropItem.self, from: Data(fileJson.utf8))
        XCTAssertEqual(decodedFile.dropType, .file)
        XCTAssertEqual(decodedFile.fileName, "Contract_2026.pdf")
        XCTAssertEqual(decodedFile.transport, "lan")
        XCTAssertTrue(decodedFile.displayPreview.contains("Contract_2026.pdf"))
        XCTAssertTrue(decodedFile.displayPreview.contains("LAN"))
        XCTAssertEqual(decodedFile.notificationTitle, "File · HAWKEYE")

        // Diacritics/Unicode filenames must become strictly ASCII storage keys for Supabase S3
        let tricky = "Explicat\u{0326}ie_s\u{0326}i_pas\u{0326}i_de_verificare_-_Calorifer_rece_i\u{0302}n_baie.pdf"
        XCTAssertEqual(OrbitConstellationService.asciiStorageFileName(for: tricky), "blob.pdf")
        XCTAssertEqual(OrbitConstellationService.asciiStorageFileName(for: "noext"), "blob.bin")
    }

    func testCameraShareWireContractsAndSlug() throws {
        XCTAssertEqual(OrbitRemoteAction.cameraShare.rawValue, "camera_share")

        let cmd = OrbitRemoteCommand(
            cmdId: "cam-cmd-1",
            sourceDeviceKey: "ios-schmitz",
            sourceDeviceName: "Schmitz",
            targetDeviceKey: "macos-hawkeye",
            action: .cameraShare,
            payload: [
                "op": "invite",
                "session_id": "sess-1",
                "camera_token": "tok123",
                "facing": "back",
                "platform": "ios"
            ],
            issuedAtMs: 1_765_700_000_000,
            ttlMs: 45_000
        )
        let data = try JSONEncoder().encode(cmd)
        let json = try XCTUnwrap(String(data: data, encoding: .utf8))
        XCTAssertTrue(json.contains("\"action\":\"camera_share\""))
        let decoded = try JSONDecoder().decode(OrbitRemoteCommand.self, from: data)
        XCTAssertEqual(decoded.action, .cameraShare)
        XCTAssertEqual(decoded.payload["session_id"], "sess-1")
        XCTAssertEqual(decoded.payload["camera_token"], "tok123")

        XCTAssertEqual(OrbitConstellationEngine.cameraFeedSlug(for: "Schmitz"), "schmitz")
        XCTAssertEqual(OrbitConstellationEngine.cameraFeedSlug(for: "Galaxy Z Fold 8!"), "galaxy-z-fold-8")
        XCTAssertEqual(OrbitConstellationEngine.cameraFeedSlug(for: "   ---  "), "cam")
        XCTAssertLessThanOrEqual(OrbitConstellationEngine.cameraFeedSlug(for: "Very Long Device Name Exceeding Limit").count, 24)

        XCTAssertEqual(OrbitConstellationEngine.parseZoomOptions("0.50, 1.00, 2.00, 5.00"), [0.5, 1.0, 2.0, 5.0])
        XCTAssertEqual(OrbitConstellationEngine.parseZoomOptions("1.0"), [1.0])
        XCTAssertEqual(OrbitConstellationEngine.parseZoomOptions(nil), [1.0, 2.0])
        XCTAssertEqual(OrbitConstellationEngine.formatZoomLabel(0.5), "0.5x")
        XCTAssertEqual(OrbitConstellationEngine.formatZoomLabel(1.0), "1x")
        XCTAssertEqual(OrbitConstellationEngine.formatZoomLabel(2.0), "2x")
        XCTAssertEqual(OrbitConstellationEngine.formatZoomLabel(5.0), "5x")
    }

    func testLinuxAndUnknownPlatformDefensiveDecoding() throws {
        let linuxPresenceJson = #"{"device_key":"linux-hunnicut-abc123","display_name":"HUNNICUT","platform":"linux","form_factor":"desktop","state":"active"}"#
        let decodedPresence = try JSONDecoder().decode(OrbitPresencePayload.self, from: Data(linuxPresenceJson.utf8))
        XCTAssertEqual(decodedPresence.platform, .linux)
        XCTAssertEqual(decodedPresence.platform.displayLabel, "Linux")
        XCTAssertEqual(decodedPresence.platform.sfSymbolName, "desktopcomputer")

        let linuxRaw = try JSONEncoder().encode(decodedPresence.platform)
        XCTAssertEqual(String(data: linuxRaw, encoding: .utf8), "\"linux\"")

        let futureRecordJson = #"{"id":"11111111-1111-1111-1111-111111111111","user_id":"user-1","device_key":"future-1","display_name":"Future","platform":"future_os","form_factor":"desktop","push_provider":"none","push_env":"production","capabilities":{},"last_state":"active","last_seen_at":"2027-01-01T12:00:00Z","is_active":true}"#
        let decoder = JSONDecoder()
        decoder.dateDecodingStrategy = .iso8601
        let decodedFuture = try decoder.decode(OrbitDeviceRecord.self, from: Data(futureRecordJson.utf8))
        XCTAssertEqual(decodedFuture.platform, .windows)
    }

    func testNowPlayingWireRoundTripAndActiveDeviceSelection() throws {
        // Legacy payload without now_playing decodes cleanly as nil
        let legacyJson = #"{"device_key":"linux-mubuntu","display_name":"MUBUNTU","platform":"linux","form_factor":"desktop","state":"active"}"#
        let legacy = try JSONDecoder().decode(OrbitPresencePayload.self, from: Data(legacyJson.utf8))
        XCTAssertNil(legacy.nowPlaying)

        // Full now_playing round-trip
        let np = OrbitNowPlaying(title: "Bohemian Rhapsody", artist: "Queen", app: "Spotify", status: "playing", updatedAtMs: 1_767_326_400_000)
        XCTAssertTrue(np.isPlaying)
        XCTAssertTrue(np.hasContent)
        XCTAssertEqual(np.displayLine, "Bohemian Rhapsody — Queen")

        let payload = OrbitPresencePayload(
            deviceKey: "linux-mubuntu",
            displayName: "MUBUNTU",
            platform: .linux,
            formFactor: .desktop,
            state: .active,
            nowPlaying: np
        )
        let encoded = try JSONEncoder().encode(payload)
        let jsonStr = try XCTUnwrap(String(data: encoded, encoding: .utf8))
        XCTAssertTrue(jsonStr.contains("\"now_playing\""))
        XCTAssertTrue(jsonStr.contains("\"updated_at_ms\":1767326400000"))

        let decoded = try JSONDecoder().decode(OrbitPresencePayload.self, from: encoded)
        XCTAssertEqual(decoded.nowPlaying, np)

        // Priority selection: playing > paused > offline, preferred overrides
        let now = Date()
        let pausedLive = OrbitConstellationDevice(
            deviceKey: "win-1", displayName: "WIN", platform: .windows, formFactor: .desktop,
            state: .active, batteryState: .unknown, nowPlaying: OrbitNowPlaying(title: "Paused Track", status: "paused", updatedAtMs: 2_000),
            loreenVeil: false, lastInteractionMs: 2_000, lastSeenAt: now, capabilities: OrbitDeviceCapabilities(canMedia: true),
            isLocalDevice: false, isLiveConnected: true
        )
        let playingLive = OrbitConstellationDevice(
            deviceKey: "lin-1", displayName: "MUBUNTU", platform: .linux, formFactor: .desktop,
            state: .active, batteryState: .unknown, nowPlaying: OrbitNowPlaying(title: "Live Track", artist: "Artist", app: "Spotify", status: "playing", updatedAtMs: 1_000),
            loreenVeil: false, lastInteractionMs: 1_000, lastSeenAt: now, capabilities: OrbitDeviceCapabilities(canMedia: true),
            isLocalDevice: false, isLiveConnected: true
        )
        let offlineMedia = OrbitConstellationDevice(
            deviceKey: "off-1", displayName: "OFF", platform: .windows, formFactor: .desktop,
            state: .offline, batteryState: .unknown, nowPlaying: OrbitNowPlaying(title: "Stale", status: "playing", updatedAtMs: 9_000),
            loreenVeil: false, lastInteractionMs: 9_000, lastSeenAt: now, capabilities: OrbitDeviceCapabilities(canMedia: true),
            isLocalDevice: false, isLiveConnected: false
        )

        let fleet = [offlineMedia, pausedLive, playingLive]
        XCTAssertEqual(OrbitConstellationEngine.selectActiveMediaDevice(from: fleet)?.deviceKey, "lin-1")
        XCTAssertEqual(OrbitConstellationEngine.selectActiveMediaDevice(from: fleet, preferredDeviceKey: "win-1")?.deviceKey, "win-1")
        XCTAssertEqual(OrbitConstellationEngine.selectActiveMediaDevice(from: fleet, preferredDeviceKey: "off-1")?.deviceKey, "lin-1")
        XCTAssertNil(OrbitConstellationEngine.selectActiveMediaDevice(from: [offlineMedia]))
    }
}
