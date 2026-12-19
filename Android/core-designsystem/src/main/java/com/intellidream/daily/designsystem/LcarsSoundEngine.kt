package com.intellidream.daily.designsystem

import android.media.AudioAttributes
import android.media.AudioFormat
import android.media.AudioTrack
import com.intellidream.daily.model.ActiveUiSkinCache
import java.util.concurrent.ConcurrentHashMap
import java.util.concurrent.Executors
import kotlin.math.PI
import kotlin.math.cos
import kotlin.math.sin

/**
 * Pure-Kotlin synthesized LCARS tactile chirp engine for Android.
 * Generates click-free 16-bit mono 44.1 kHz PCM cues in memory with zero external assets,
 * zero copyright risk, zero audio-focus stealing, and zero network calls.
 */
object LcarsSoundEngine {
    enum class SoundEffect {
        TAP,
        CONFIRM,
        BACK,
        ENGAGE,
        ALERT
    }

    private const val SAMPLE_RATE = 44_100
    private val pcmCache = ConcurrentHashMap<SoundEffect, ShortArray>()
    private val executor = Executors.newSingleThreadExecutor { r ->
        Thread(r, "LcarsSoundEngine").apply { isDaemon = true }
    }

    private data class Segment(
        val startHz: Double,
        val endHz: Double,
        val durationMs: Double,
        val amplitude: Double
    )

    fun synthesizePcm(effect: SoundEffect): ShortArray {
        val segments = when (effect) {
            SoundEffect.TAP -> listOf(
                Segment(1318.0, 1568.0, 65.0, 0.55)
            )
            SoundEffect.CONFIRM -> listOf(
                Segment(987.0, 987.0, 50.0, 0.58),
                Segment(0.0, 0.0, 12.0, 0.0),
                Segment(1480.0, 1480.0, 58.0, 0.58)
            )
            SoundEffect.BACK -> listOf(
                Segment(1318.0, 880.0, 75.0, 0.52)
            )
            SoundEffect.ENGAGE -> listOf(
                Segment(784.0, 784.0, 55.0, 0.62),
                Segment(0.0, 0.0, 12.0, 0.0),
                Segment(1175.0, 1175.0, 55.0, 0.62),
                Segment(0.0, 0.0, 12.0, 0.0),
                Segment(1568.0, 1568.0, 76.0, 0.62)
            )
            SoundEffect.ALERT -> listOf(
                Segment(1046.0, 1046.0, 60.0, 0.62),
                Segment(0.0, 0.0, 25.0, 0.0),
                Segment(1046.0, 1046.0, 60.0, 0.62)
            )
        }

        val leadInSamples = (0.015 * SAMPLE_RATE).toInt()
        val fadeSamples = (0.006 * SAMPLE_RATE).toInt()
        val bodyCount = segments.sumOf { ((it.durationMs / 1000.0) * SAMPLE_RATE).toInt().coerceAtLeast(1) }
        val out = ShortArray(leadInSamples + bodyCount)

        var idx = leadInSamples
        var phase = 0.0
        for (seg in segments) {
            val count = ((seg.durationMs / 1000.0) * SAMPLE_RATE).toInt().coerceAtLeast(1)
            if (seg.amplitude <= 0.0 || (seg.startHz <= 0.0 && seg.endHz <= 0.0)) {
                idx += count
                phase = 0.0
                continue
            }
            val denom = (count - 1).coerceAtLeast(1).toDouble()
            for (i in 0 until count) {
                val t = i / denom
                val freq = seg.startHz + (seg.endHz - seg.startHz) * t
                val env = when {
                    i < fadeSamples -> {
                        val x = i / fadeSamples.coerceAtLeast(1).toDouble()
                        0.5 * (1.0 - cos(PI * x))
                    }
                    i >= count - fadeSamples -> {
                        val rem = (count - 1 - i).coerceAtLeast(0)
                        val x = rem / fadeSamples.coerceAtLeast(1).toDouble()
                        0.5 * (1.0 - cos(PI * x))
                    }
                    else -> 1.0
                }
                val sample = (sin(phase) * 0.86 + sin(phase * 2.0) * 0.14) * seg.amplitude * env
                out[idx++] = (sample.coerceIn(-1.0, 1.0) * Short.MAX_VALUE).toInt().toShort()
                phase += (2.0 * PI * freq) / SAMPLE_RATE
                if (phase >= 2.0 * PI) phase -= 2.0 * PI
            }
        }
        return out
    }

    fun play(effect: SoundEffect, forcePreview: Boolean = false) {
        if (!forcePreview) {
            if (!ActiveUiSkinCache.current.isLcars || !ActiveUiSkinCache.soundEffectsEnabled) return
        }
        executor.execute {
            try {
                val samples = pcmCache.getOrPut(effect) { synthesizePcm(effect) }
                val bufferBytes = samples.size * 2
                val attrs = AudioAttributes.Builder()
                    .setUsage(AudioAttributes.USAGE_MEDIA)
                    .setContentType(AudioAttributes.CONTENT_TYPE_SONIFICATION)
                    .build()
                val format = AudioFormat.Builder()
                    .setEncoding(AudioFormat.ENCODING_PCM_16BIT)
                    .setSampleRate(SAMPLE_RATE)
                    .setChannelMask(AudioFormat.CHANNEL_OUT_MONO)
                    .build()
                val track = AudioTrack.Builder()
                    .setAudioAttributes(attrs)
                    .setAudioFormat(format)
                    .setTransferMode(AudioTrack.MODE_STATIC)
                    .setBufferSizeInBytes(bufferBytes)
                    .build()
                track.write(samples, 0, samples.size)
                track.setVolume(0.85f)
                track.play()
                val durationMs = ((samples.size.toDouble() / SAMPLE_RATE) * 1000.0).toLong() + 80L
                Thread.sleep(durationMs)
                track.stop()
                track.release()
            } catch (_: Throwable) {
                // Never disrupt UX on headless/muted audio environments
            }
        }
    }
}
