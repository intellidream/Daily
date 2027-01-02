package com.intellidream.daily.model

import kotlinx.serialization.encodeToString
import kotlinx.serialization.json.Json
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class OrbitConstellationModelsTest {

    private val json = Json {
        ignoreUnknownKeys = true
        encodeDefaults = true
    }

    @Test
    fun commandValidationGuardsTtlReplayAndSelfLoop() {
        val nowMs = 1_765_660_000_000L
        val localKey = "android-fold8"

        val valid = OrbitRemoteCommand(
            cmdId = "cmd-1",
            sourceDeviceKey = "watchos-ultra2",
            sourceDeviceName = "Apple Watch Ultra 2",
            targetDeviceKey = "all",
            action = OrbitRemoteAction.LOREEN_VEIL_SET,
            payload = mapOf("enabled" to "true"),
            issuedAtMs = nowMs - 1_000L,
            ttlMs = 15_000L
        )
        assertTrue(OrbitConstellationEngine.shouldProcessCommand(valid, localKey, nowMs, emptySet()))
        assertFalse(OrbitConstellationEngine.shouldProcessCommand(valid, localKey, nowMs, setOf("cmd-1")))

        val stale = valid.copy(cmdId = "cmd-2", issuedAtMs = nowMs - 6_500L, ttlMs = 5_000L)
        assertFalse(OrbitConstellationEngine.shouldProcessCommand(stale, localKey, nowMs, emptySet()))

        val selfEcho = valid.copy(cmdId = "cmd-3", sourceDeviceKey = localKey)
        assertFalse(OrbitConstellationEngine.shouldProcessCommand(selfEcho, localKey, nowMs, emptySet()))

        val otherTarget = valid.copy(cmdId = "cmd-4", targetDeviceKey = "macos-mbp")
        assertFalse(OrbitConstellationEngine.shouldProcessCommand(otherTarget, localKey, nowMs, emptySet()))
    }

    @Test
    fun fleetMergeAndHandoffCandidateElection() {
        val localKey = "android-fold8"
        val dbRecords = listOf(
            OrbitDeviceRecord(
                id = "1",
                userId = "user-1",
                deviceKey = localKey,
                displayName = "Galaxy Z Fold 8",
                platform = OrbitDevicePlatform.ANDROID,
                formFactor = OrbitDeviceFormFactor.FOLDABLE,
                lastBatteryPct = 88,
                lastBatteryState = OrbitBatteryState.UNPLUGGED,
                lastState = OrbitActivityState.ACTIVE
            ),
            OrbitDeviceRecord(
                id = "2",
                userId = "user-1",
                deviceKey = "windows-pc",
                displayName = "Windows 11",
                platform = OrbitDevicePlatform.WINDOWS,
                formFactor = OrbitDeviceFormFactor.DESKTOP,
                lastBatteryPct = 100,
                lastBatteryState = OrbitBatteryState.FULL,
                lastState = OrbitActivityState.OFFLINE
            )
        )

        val livePresences = mapOf(
            localKey to OrbitPresencePayload(
                deviceKey = localKey,
                displayName = "Galaxy Z Fold 8",
                platform = OrbitDevicePlatform.ANDROID,
                formFactor = OrbitDeviceFormFactor.FOLDABLE,
                state = OrbitActivityState.ACTIVE,
                batteryPct = 87,
                lastInteractionMs = 1_765_660_010_000L
            ),
            "macos-mbp" to OrbitPresencePayload(
                deviceKey = "macos-mbp",
                displayName = "MacBook Pro",
                platform = OrbitDevicePlatform.MACOS,
                formFactor = OrbitDeviceFormFactor.DESKTOP,
                state = OrbitActivityState.ACTIVE,
                batteryPct = 80,
                batteryState = OrbitBatteryState.CHARGING,
                activeModule = "prism",
                handoff = OrbitHandoffContext(
                    type = "prism_tab",
                    title = "Kotlin Multiplatform",
                    url = "https://kotlinlang.org"
                ),
                lastInteractionMs = 1_765_660_020_000L
            )
        )

        val fleet = OrbitConstellationEngine.mergeFleet(dbRecords, livePresences, localKey)
        assertEquals(3, fleet.size)
        assertEquals(localKey, fleet.first().deviceKey)
        assertEquals(87, fleet.first().batteryPct)
        assertEquals("windows-pc", fleet.last().deviceKey)
        assertFalse(fleet.last().isOnline)

        val candidate = OrbitConstellationEngine.selectHandoffCandidate(fleet, localKey)
        assertEquals("macos-mbp", candidate?.deviceKey)
        assertEquals("https://kotlinlang.org", candidate?.handoff?.url)
    }

    @Test
    fun wireJsonRoundTrip() {
        val payload = OrbitPresencePayload(
            deviceKey = "wearos-pw5",
            displayName = "Pixel Watch 5",
            platform = OrbitDevicePlatform.WEAROS,
            formFactor = OrbitDeviceFormFactor.WATCH,
            state = OrbitActivityState.ACTIVE,
            batteryPct = 76,
            batteryState = OrbitBatteryState.UNPLUGGED,
            activeModule = "constellation",
            loreenVeil = true,
            lastInteractionMs = 1_765_660_000_000L
        )
        val raw = json.encodeToString(payload)
        assertTrue(raw.contains("\"device_key\":\"wearos-pw5\""))
        assertTrue(raw.contains("\"loreen_veil\":true"))
        val decoded = json.decodeFromString<OrbitPresencePayload>(raw)
        assertEquals(payload, decoded)
    }

    @Test
    fun presenceDiffSimultaneousJoinAndLeaveRetainsDevice() {
        val localKey = "android-fold8"
        val macOld = OrbitPresencePayload(
            deviceKey = "macos-mbp",
            displayName = "MacBook Pro",
            platform = OrbitDevicePlatform.MACOS,
            formFactor = OrbitDeviceFormFactor.DESKTOP,
            state = OrbitActivityState.ACTIVE,
            batteryPct = 80,
            activeModule = "dashboard",
            lastInteractionMs = 1_000L
        )
        val macNew = macOld.copy(batteryPct = 79, activeModule = "prism", lastInteractionMs = 2_000L)
        val iosOld = OrbitPresencePayload(
            deviceKey = "ios-schmitz",
            displayName = "Schmitz",
            platform = OrbitDevicePlatform.IOS,
            formFactor = OrbitDeviceFormFactor.PHONE,
            state = OrbitActivityState.ACTIVE,
            lastInteractionMs = 1_000L
        )
        val localPayload = OrbitPresencePayload(
            deviceKey = localKey,
            displayName = "Galaxy Z Fold 8",
            platform = OrbitDevicePlatform.ANDROID,
            formFactor = OrbitDeviceFormFactor.FOLDABLE,
            state = OrbitActivityState.ACTIVE,
            lastInteractionMs = 1_500L
        )

        val current = mapOf(
            localKey to localPayload,
            "macos-mbp" to macOld,
            "ios-schmitz" to iosOld
        )

        val updated = OrbitConstellationEngine.applyPresenceDiff(
            current = current,
            joins = listOf(macNew),
            leaves = listOf(macOld, iosOld, localPayload),
            localDeviceKey = localKey
        )

        assertEquals("prism", updated["macos-mbp"]?.activeModule)
        assertEquals(79, updated["macos-mbp"]?.batteryPct)
        assertEquals(null, updated["ios-schmitz"])
        assertEquals(localKey, updated[localKey]?.deviceKey)
    }

    @Test
    fun batteryGuardianHysteresisAndCooldown() {
        val t0 = 1_765_700_000_000L
        var state = OrbitBatteryGuardianState()

        val (ev1, s1) = OrbitConstellationEngine.evaluateBatteryGuardian(14, OrbitBatteryState.UNPLUGGED, state, nowMs = t0)
        assertEquals(OrbitBatteryGuardianEvent.LOW_BATTERY, ev1)
        state = s1

        val (ev2, s2) = OrbitConstellationEngine.evaluateBatteryGuardian(13, OrbitBatteryState.UNPLUGGED, state, nowMs = t0 + 3_600_000L)
        assertEquals(null, ev2)
        state = s2

        val (ev3, s3) = OrbitConstellationEngine.evaluateBatteryGuardian(25, OrbitBatteryState.CHARGING, state, nowMs = t0 + 600_000L)
        assertEquals(null, ev3)
        assertFalse(s3.lowAlertSent)
        state = s3

        val (ev4, s4) = OrbitConstellationEngine.evaluateBatteryGuardian(99, OrbitBatteryState.CHARGING, state, nowMs = t0 + 2_800_000L)
        assertEquals(OrbitBatteryGuardianEvent.CHARGED_FULL, ev4)
        state = s4

        val (ev5, s5) = OrbitConstellationEngine.evaluateBatteryGuardian(90, OrbitBatteryState.UNPLUGGED, state, nowMs = t0 + 3_200_000L)
        assertEquals(null, ev5)
        assertFalse(s5.fullAlertSent)
    }

    @Test
    fun volumeClampAndMilestone3WireRoundTrip() {
        assertEquals(100, OrbitConstellationEngine.clampVolumePercent(140, null, 50))
        assertEquals(0, OrbitConstellationEngine.clampVolumePercent(-10, null, 50))
        assertEquals(100, OrbitConstellationEngine.clampVolumePercent(null, 20, 90))
        assertEquals(0, OrbitConstellationEngine.clampVolumePercent(null, -20, 10))
        assertEquals(55, OrbitConstellationEngine.clampVolumePercent(null, 10, 45))

        val caps = OrbitDeviceCapabilities(
            canVolume = true,
            canLock = true,
            canMedia = true,
            canSlides = true
        )
        val raw = json.encodeToString(caps)
        assertEquals(caps, json.decodeFromString<OrbitDeviceCapabilities>(raw))
        assertEquals("slide_step", OrbitRemoteAction.SLIDE_STEP.wireValue)
        assertEquals("shortcut_run", OrbitRemoteAction.SHORTCUT_RUN.wireValue)
    }

    @Test
    fun milestone4WireContractsAiPromptAndLanAuth() {
        val legacy = json.decodeFromString<OrbitDeviceCapabilities>(
            """{"can_beam":true,"can_clipboard":true}"""
        )
        assertFalse(legacy.canAiOffload)
        assertFalse(legacy.canCameraShutter)
        assertFalse(legacy.canTorch)
        assertEquals(null, legacy.torchOn)
        assertTrue(legacy.canNudge)
        assertFalse(legacy.canShortcuts)
        assertFalse(legacy.canWatchDirector)

        val m4 = OrbitDeviceCapabilities(
            canAiOffload = true,
            canCameraShutter = true,
            canTorch = true,
            torchOn = true,
            canNudge = true,
            canShortcuts = true,
            canWatchDirector = true
        )
        val decoded = json.decodeFromString<OrbitDeviceCapabilities>(json.encodeToString(m4))
        assertTrue(decoded.canAiOffload)
        assertTrue(decoded.canCameraShutter)
        assertTrue(decoded.canTorch)
        assertEquals(true, decoded.torchOn)
        assertTrue(decoded.canNudge)
        assertTrue(decoded.canShortcuts)
        assertTrue(decoded.canWatchDirector)

        assertEquals("ai_offload_request", OrbitRemoteAction.AI_OFFLOAD_REQUEST.wireValue)
        assertEquals("ai_offload_result", OrbitRemoteAction.AI_OFFLOAD_RESULT.wireValue)
        assertEquals("camera_shutter", OrbitRemoteAction.CAMERA_SHUTTER.wireValue)
        assertEquals("torch_toggle", OrbitRemoteAction.TORCH_TOGGLE.wireValue)
        assertEquals("haptic_nudge", OrbitRemoteAction.HAPTIC_NUDGE.wireValue)

        val t1 = OrbitConstellationEngine.computeLanAuthToken("ABC-123-USER")
        val t2 = OrbitConstellationEngine.computeLanAuthToken("  abc-123-user ")
        assertEquals(t1, t2)
        assertEquals(32, t1.length)

        val sanitized = OrbitConstellationEngine.sanitizeAiPrompt("  " + "a".repeat(700) + "  ")
        assertEquals(600, sanitized.length)
    }

    @Test
    fun cameraShareWireContractsAndSlug() {
        assertEquals("camera_share", OrbitRemoteAction.CAMERA_SHARE.wireValue)

        val cmd = OrbitRemoteCommand(
            cmdId = "cam-cmd-1",
            sourceDeviceKey = "android-trapper",
            sourceDeviceName = "Trapper",
            targetDeviceKey = "macos-hawkeye",
            action = OrbitRemoteAction.CAMERA_SHARE,
            payload = mapOf(
                "op" to "invite",
                "session_id" to "sess-1",
                "camera_token" to "tok123",
                "facing" to "back"
            ),
            issuedAtMs = 1_765_700_000_000L,
            ttlMs = 45_000L
        )
        val raw = json.encodeToString(cmd)
        assertTrue(raw.contains("\"action\":\"camera_share\""))
        val decoded = json.decodeFromString<OrbitRemoteCommand>(raw)
        assertEquals(OrbitRemoteAction.CAMERA_SHARE, decoded.action)
        assertEquals("sess-1", decoded.payload["session_id"])

        assertEquals("schmitz", OrbitConstellationEngine.cameraFeedSlug("Schmitz"))
        assertEquals("galaxy-z-fold-8", OrbitConstellationEngine.cameraFeedSlug("Galaxy Z Fold 8!"))
        assertEquals("cam", OrbitConstellationEngine.cameraFeedSlug(" --- "))

        assertEquals(listOf(0.5, 1.0, 2.0, 5.0), OrbitConstellationEngine.parseZoomOptions("0.50, 1.00, 2.00, 5.00"))
        assertEquals(listOf(1.0), OrbitConstellationEngine.parseZoomOptions("1.0"))
        assertEquals(listOf(1.0, 2.0), OrbitConstellationEngine.parseZoomOptions(null))
        assertEquals("0.5x", OrbitConstellationEngine.formatZoomLabel(0.5))
        assertEquals("1x", OrbitConstellationEngine.formatZoomLabel(1.0))
        assertEquals("2x", OrbitConstellationEngine.formatZoomLabel(2.0))
        assertEquals("5x", OrbitConstellationEngine.formatZoomLabel(5.0))
    }

    @Test
    fun decodesLinuxAndUnknownPlatformsDefensively() {
        val linuxRecordJson = """
            {
              "id": "lin-1",
              "user_id": "user-1",
              "device_key": "linux-hunnicut-abc123",
              "display_name": "HUNNICUT",
              "platform": "linux",
              "form_factor": "desktop",
              "last_state": "active"
            }
        """.trimIndent()
        val linuxRecord = json.decodeFromString<OrbitDeviceRecord>(linuxRecordJson)
        assertEquals(OrbitDevicePlatform.LINUX, linuxRecord.platform)
        assertEquals("Linux", linuxRecord.platform.displayLabel)
        assertTrue(json.encodeToString(linuxRecord).contains("\"platform\":\"linux\""))

        val linuxPresence = json.decodeFromString<OrbitPresencePayload>(
            """{"device_key":"linux-hunnicut-abc123","display_name":"HUNNICUT","platform":"linux","form_factor":"desktop","state":"active"}"""
        )
        assertEquals(OrbitDevicePlatform.LINUX, linuxPresence.platform)

        val futureRecordJson = """
            {
              "id": "fut-1",
              "user_id": "user-1",
              "device_key": "future-1",
              "display_name": "Future Device",
              "platform": "future_os",
              "form_factor": "desktop",
              "last_state": "active"
            }
        """.trimIndent()
        val futureRecord = json.decodeFromString<OrbitDeviceRecord>(futureRecordJson)
        assertEquals(OrbitDevicePlatform.WINDOWS, futureRecord.platform)
    }

    @Test
    fun nowPlayingWireRoundTripAndActiveDeviceSelection() {
        val legacyPresence = json.decodeFromString<OrbitPresencePayload>(
            """{"device_key":"linux-mubuntu","display_name":"MUBUNTU","platform":"linux","form_factor":"desktop","state":"active"}"""
        )
        assertEquals(null, legacyPresence.nowPlaying)

        val np = OrbitNowPlaying(
            title = "Bohemian Rhapsody",
            artist = "Queen",
            app = "Spotify",
            status = "playing",
            updatedAtMs = 1_767_326_400_000L
        )
        assertTrue(np.isPlaying)
        assertTrue(np.hasContent)
        assertEquals("Bohemian Rhapsody — Queen", np.displayLine)

        val payload = OrbitPresencePayload(
            deviceKey = "linux-mubuntu",
            displayName = "MUBUNTU",
            platform = OrbitDevicePlatform.LINUX,
            formFactor = OrbitDeviceFormFactor.DESKTOP,
            state = OrbitActivityState.ACTIVE,
            nowPlaying = np
        )
        val encoded = json.encodeToString(payload)
        assertTrue(encoded.contains("\"now_playing\""))
        assertTrue(encoded.contains("\"updated_at_ms\":1767326400000"))
        assertEquals(np, json.decodeFromString<OrbitPresencePayload>(encoded).nowPlaying)

        val pausedLive = OrbitConstellationDevice(
            deviceKey = "win-1", displayName = "WIN", platform = OrbitDevicePlatform.WINDOWS,
            formFactor = OrbitDeviceFormFactor.DESKTOP, state = OrbitActivityState.ACTIVE,
            batteryPct = null, batteryState = OrbitBatteryState.UNKNOWN, activeModule = null,
            handoff = null, nowPlaying = OrbitNowPlaying("Paused Track", status = "paused", updatedAtMs = 2_000L),
            loreenVeil = false, lastInteractionMs = 2_000L, capabilities = OrbitDeviceCapabilities(canMedia = true),
            isLocalDevice = false, isLiveConnected = true
        )
        val playingLive = OrbitConstellationDevice(
            deviceKey = "lin-1", displayName = "MUBUNTU", platform = OrbitDevicePlatform.LINUX,
            formFactor = OrbitDeviceFormFactor.DESKTOP, state = OrbitActivityState.ACTIVE,
            batteryPct = null, batteryState = OrbitBatteryState.UNKNOWN, activeModule = null,
            handoff = null, nowPlaying = np.copy(updatedAtMs = 1_000L),
            loreenVeil = false, lastInteractionMs = 1_000L, capabilities = OrbitDeviceCapabilities(canMedia = true),
            isLocalDevice = false, isLiveConnected = true
        )
        val offlineMedia = OrbitConstellationDevice(
            deviceKey = "off-1", displayName = "OFF", platform = OrbitDevicePlatform.WINDOWS,
            formFactor = OrbitDeviceFormFactor.DESKTOP, state = OrbitActivityState.OFFLINE,
            batteryPct = null, batteryState = OrbitBatteryState.UNKNOWN, activeModule = null,
            handoff = null, nowPlaying = OrbitNowPlaying("Stale", status = "playing", updatedAtMs = 9_000L),
            loreenVeil = false, lastInteractionMs = 9_000L, capabilities = OrbitDeviceCapabilities(canMedia = true),
            isLocalDevice = false, isLiveConnected = false
        )

        val fleet = listOf(offlineMedia, pausedLive, playingLive)
        assertEquals("lin-1", OrbitConstellationEngine.selectActiveMediaDevice(fleet)?.deviceKey)
        assertEquals("win-1", OrbitConstellationEngine.selectActiveMediaDevice(fleet, "win-1")?.deviceKey)
        assertEquals("lin-1", OrbitConstellationEngine.selectActiveMediaDevice(fleet, "off-1")?.deviceKey)
        assertEquals(null, OrbitConstellationEngine.selectActiveMediaDevice(listOf(offlineMedia)))
    }
}
