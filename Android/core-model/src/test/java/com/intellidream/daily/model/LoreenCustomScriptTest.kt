package com.intellidream.daily.model

import java.io.File
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test

class LoreenCustomScriptTest {
    @Test
    fun strokeSmootherCompactsAndPreservesDots() {
        val dotStroke = listOf(LoreenPoint(0.5, 0.5))
        val denseLine = (0..100).map { i ->
            val t = i / 100.0
            LoreenPoint(0.2 + 0.6 * t, 0.2 + 0.6 * t + if (i % 2 == 0) 0.001 else -0.001)
        }
        val cleaned = LoreenStrokeSmoother.clean(listOf(emptyList(), dotStroke, denseLine))
        assertEquals(2, cleaned.size)
        assertEquals(1, cleaned[0].size)
        assertTrue(cleaned[1].size in 2..40)
    }

    @Test
    fun compactOverridesRoundTrip() {
        val config = LoreenCustomScriptConfig(
            isActive = true,
            scriptName = "Cipher Alpha",
            version = 3,
            strokeWidth = LoreenStrokeWeight.BOLD.halfStroke,
            overrides = mapOf(
                "A" to listOf(listOf(LoreenPoint(0.2, 0.8), LoreenPoint(0.5, 0.2), LoreenPoint(0.8, 0.8))),
                "Z" to listOf(listOf(LoreenPoint(0.5, 0.5)))
            )
        )

        val compact = config.compactOverridesPayload()
        assertEquals(listOf(200, 800), compact["A"]?.first()?.first())
        assertEquals(listOf(500, 500), compact["Z"]?.first()?.first())

        val expanded = LoreenCustomScriptConfig.expandCompactOverrides(compact)
        assertEquals(3, expanded["A"]?.first()?.size)
        assertEquals(0.5, expanded["A"]?.first()?.get(1)?.x ?: 0.0, 0.001)
        assertEquals(0.5, expanded["Z"]?.first()?.first()?.y ?: 0.0, 0.001)
    }

    @Test
    fun ttfPatcherProducesValidBinaryWithChecksumsAndNameTable() {
        val fontCandidates = listOf(
            File("../app/src/main/res/font/loreen_regular.ttf"),
            File("app/src/main/res/font/loreen_regular.ttf"),
            File("Android/app/src/main/res/font/loreen_regular.ttf")
        )
        val baseFile = fontCandidates.firstOrNull { it.exists() }
        assertTrue("loreen_regular.ttf should exist in Android res/font", baseFile != null)
        val baseBytes = baseFile!!.readBytes()

        val triangleA = listOf(
            listOf(
                LoreenPoint(0.2, 0.82),
                LoreenPoint(0.5, 0.18),
                LoreenPoint(0.8, 0.82),
                LoreenPoint(0.2, 0.82)
            )
        )
        val crossH = listOf(
            listOf(LoreenPoint(0.25, 0.2), LoreenPoint(0.25, 0.8)),
            listOf(LoreenPoint(0.75, 0.2), LoreenPoint(0.75, 0.8)),
            listOf(LoreenPoint(0.25, 0.5), LoreenPoint(0.75, 0.5))
        )
        val dotSquareZ = listOf(
            listOf(
                LoreenPoint(0.22, 0.22),
                LoreenPoint(0.78, 0.22),
                LoreenPoint(0.78, 0.78),
                LoreenPoint(0.22, 0.78),
                LoreenPoint(0.22, 0.22)
            ),
            listOf(LoreenPoint(0.5, 0.5))
        )

        val compiled = LoreenTtfPatcher.buildCustomFont(
            baseFontBytes = baseBytes,
            overrides = mapOf("A" to triangleA, "H" to crossH, "Z" to dotSquareZ),
            halfStroke = 33.0,
            familyAndPostScriptName = "LoreenCustom-TestV7",
            versionNumber = 7
        )

        assertTrue(compiled.size > 10_000)
        // SFNT version 0x00010000
        assertEquals(0x00.toByte(), compiled[0])
        assertEquals(0x01.toByte(), compiled[1])
        assertEquals(0x00.toByte(), compiled[2])
        assertEquals(0x00.toByte(), compiled[3])
        // numTables == 10
        assertEquals(10, ((compiled[4].toInt() and 0xFF) shl 8) or (compiled[5].toInt() and 0xFF))

        // Verify entire file checksum sums to OpenType magic 0xB1B0AFBA
        var sum = 0L
        var i = 0
        while (i + 3 < compiled.size) {
            val word = ((compiled[i].toLong() and 0xFF) shl 24) or
                ((compiled[i + 1].toLong() and 0xFF) shl 16) or
                ((compiled[i + 2].toLong() and 0xFF) shl 8) or
                (compiled[i + 3].toLong() and 0xFF)
            sum = (sum + word) and 0xFFFFFFFFL
            i += 4
        }
        assertEquals(0xB1B0AFBAL, sum)

        // Verify custom PostScript name appears in compiled font name table
        val asciiView = String(compiled, Charsets.ISO_8859_1)
        assertTrue(asciiView.contains("LoreenCustom-TestV7"))
    }

    @Test
    fun strokeRecognizerUsesCustomOverridesAndResetsCleanly() {
        try {
            val crossPlus = listOf(
                listOf(LoreenPoint(0.5, 0.2), LoreenPoint(0.5, 0.8)),
                listOf(LoreenPoint(0.2, 0.5), LoreenPoint(0.8, 0.5))
            )
            LoreenStrokeRecognizer.setCustomOverrides(mapOf('A' to crossPlus))
            assertTrue(LoreenStrokeRecognizer.matches(crossPlus, 'A'))

            LoreenStrokeRecognizer.setCustomOverrides(emptyMap())
            val officialCircleA = LoreenGlyphCatalog.definition('A')!!.strokes
            assertTrue(LoreenStrokeRecognizer.matches(officialCircleA, 'A'))
        } finally {
            LoreenStrokeRecognizer.setCustomOverrides(emptyMap())
        }
    }
}
