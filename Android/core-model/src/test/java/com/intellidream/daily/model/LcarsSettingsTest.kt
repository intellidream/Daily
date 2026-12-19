package com.intellidream.daily.model

import kotlinx.serialization.encodeToString
import kotlinx.serialization.json.Json
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class LcarsSettingsTest {
    private val json = Json { ignoreUnknownKeys = true; encodeDefaults = true }

    @Test
    fun legacyAppSettingsDefaultsToLiquidGlassAndSoundOff() {
        val legacy = """{"theme":"Dark","glassIntensity":"Prominent","hapticsEnabled":true}"""
        val decoded = json.decodeFromString<AppSettings>(legacy)
        assertEquals(AppUiSkin.LiquidGlass, decoded.uiSkin)
        assertFalse(decoded.lcarsSoundEffectsEnabled)
        assertEquals(GlassIntensity.Prominent, decoded.glassIntensity)
    }

    @Test
    fun allUiSkinsRoundTripCleanly() {
        for (skin in AppUiSkin.entries) {
            val original = AppSettings(uiSkin = skin, lcarsSoundEffectsEnabled = skin.isLcars)
            val encoded = json.encodeToString(original)
            val decoded = json.decodeFromString<AppSettings>(encoded)
            assertEquals(skin, decoded.uiSkin)
            assertEquals(skin.isLcars, decoded.lcarsSoundEffectsEnabled)
        }
        assertFalse(AppUiSkin.LiquidGlass.isLcars)
        assertTrue(AppUiSkin.LcarsClassic.isLcars)
        assertTrue(AppUiSkin.LcarsPicard.isLcars)
    }
}
