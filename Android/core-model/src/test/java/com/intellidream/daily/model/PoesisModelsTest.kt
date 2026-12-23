package com.intellidream.daily.model

import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test
import java.time.ZonedDateTime
import java.time.ZoneOffset

class PoesisModelsTest {
    @Test
    fun stardateFormulaMatchesContract() {
        val jan1 = ZonedDateTime.of(2026, 1, 1, 0, 0, 0, 0, ZoneOffset.UTC).toInstant().toEpochMilli()
        assertEquals("48000.0", PoesisStardate.format(jan1))
    }

    @Test
    fun voiceCommandsHandleRomanianDiacriticsAndEnglish() {
        val ro = "Sub cerul adânc vers nou Stelele tac strofă nouă Un gând rămâne linie noua Până dimineață"
        assertEquals(
            "Sub cerul adânc\nStelele tac\n\nUn gând rămâne\nPână dimineață",
            PoesisFormattingEngine.processVoiceTranscript(ro, true)
        )

        val en = "Silent harbour new line silver tide new stanza We drift away"
        assertEquals(
            "Silent harbour\nsilver tide\n\nWe drift away",
            PoesisFormattingEngine.processVoiceTranscript(en, true)
        )
    }

    @Test
    fun excerptAndMetricsWork() {
        val poem = "Line one\nLine two\nLine three\nLine four\n\nStanza two"
        assertEquals("Line one\nLine two\nLine three", PoesisFormattingEngine.computeExcerpt(poem, PoesisEntryKind.POEM))
        assertEquals(2, PoesisFormattingEngine.computeStanzaCount(poem))
        assertEquals(5, PoesisFormattingEngine.countVerses(poem))
        assertTrue(PoesisFormattingEngine.computeWordCount(poem) == 10)
    }
}
