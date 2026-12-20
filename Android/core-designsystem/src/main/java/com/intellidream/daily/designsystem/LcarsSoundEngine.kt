package com.intellidream.daily.designsystem

import android.content.Context
import android.media.AudioAttributes
import android.media.AudioFormat
import android.media.AudioTrack
import android.media.SoundPool
import com.intellidream.daily.model.ActiveUiSkinCache
import java.io.ByteArrayOutputStream
import java.io.File
import java.nio.ByteBuffer
import java.nio.ByteOrder
import java.util.concurrent.ConcurrentHashMap
import java.util.concurrent.Executors
import java.util.concurrent.atomic.AtomicLong
import kotlin.math.PI
import kotlin.math.cos
import kotlin.math.sin

/**
 * Pure-Kotlin synthesized LCARS 7-cue tactile console sound engine for Android.
 * Generates click-free 16-bit mono 44.1 kHz PCM cues in memory with zero external assets,
 * zero copyright risk, zero audio-focus stealing, and zero network calls.
 * Uses a 4-stream SoundPool preloaded in cacheDir/lcars_sfx/ for <5ms polyphonic playback
 * with 70ms debounce and automatic AudioTrack fallback if SoundPool isn't ready yet.
 */
object LcarsSoundEngine {
    enum class SoundCategory {
        NAVIGATION,
        ACTIONS,
        ALERTS
    }

    enum class TimbreProfile(val prefix: String, val pitchMultiplier: Double) {
        CLASSIC("classic", 1.0),
        PICARD("picard", 1.08);

        companion object {
            fun forSkin(skin: com.intellidream.daily.model.AppUiSkin): TimbreProfile = when (skin) {
                com.intellidream.daily.model.AppUiSkin.LcarsPicard -> PICARD
                com.intellidream.daily.model.AppUiSkin.LcarsClassic,
                com.intellidream.daily.model.AppUiSkin.LiquidGlass -> CLASSIC
            }
        }
    }

    enum class SoundEffect(val fileName: String, val category: SoundCategory) {
        TAP("lcars_tap.wav", SoundCategory.NAVIGATION),
        TAB("lcars_tab.wav", SoundCategory.NAVIGATION),
        CONFIRM("lcars_confirm.wav", SoundCategory.ACTIONS),
        BACK("lcars_back.wav", SoundCategory.NAVIGATION),
        ENGAGE("lcars_engage.wav", SoundCategory.ACTIONS),
        SCAN("lcars_scan.wav", SoundCategory.ACTIONS),
        ALERT("lcars_alert.wav", SoundCategory.ALERTS)
    }

    private data class CacheKey(val effect: SoundEffect, val timbre: TimbreProfile) {
        val fileName: String get() = "${timbre.prefix}_${effect.fileName}"
    }

    private const val SAMPLE_RATE = 44_100
    private const val DEBOUNCE_MS = 70L

    private val pcmCache = ConcurrentHashMap<CacheKey, ShortArray>()
    private val soundIds = ConcurrentHashMap<CacheKey, Int>()
    private val loadedIds = ConcurrentHashMap.newKeySet<Int>()
    private val lastPlayedMs = AtomicLong(0L)

    @Volatile
    private var soundPool: SoundPool? = null

    @Volatile
    private var didInitialize = false

    private val executor = Executors.newSingleThreadExecutor { r ->
        Thread(r, "LcarsSoundEngine").apply { isDaemon = true }
    }

    private data class Segment(
        val startHz: Double,
        val endHz: Double,
        val durationMs: Double,
        val amplitude: Double
    )

    fun synthesizePcm(
        effect: SoundEffect,
        timbre: TimbreProfile = TimbreProfile.forSkin(ActiveUiSkinCache.current)
    ): ShortArray {
        val segments = when (effect) {
            SoundEffect.TAP -> listOf(
                Segment(1396.0, 1568.0, 55.0, 0.54)
            )
            SoundEffect.TAB -> listOf(
                Segment(1046.0, 1046.0, 38.0, 0.56),
                Segment(0.0, 0.0, 10.0, 0.0),
                Segment(1568.0, 1568.0, 48.0, 0.56)
            )
            SoundEffect.CONFIRM -> listOf(
                Segment(987.0, 987.0, 48.0, 0.60),
                Segment(0.0, 0.0, 12.0, 0.0),
                Segment(1480.0, 1480.0, 64.0, 0.60)
            )
            SoundEffect.BACK -> listOf(
                Segment(1318.0, 1318.0, 36.0, 0.52),
                Segment(0.0, 0.0, 10.0, 0.0),
                Segment(880.0, 880.0, 56.0, 0.52)
            )
            SoundEffect.ENGAGE -> listOf(
                Segment(784.0, 784.0, 55.0, 0.62),
                Segment(0.0, 0.0, 12.0, 0.0),
                Segment(1175.0, 1175.0, 55.0, 0.62),
                Segment(0.0, 0.0, 12.0, 0.0),
                Segment(1568.0, 1568.0, 76.0, 0.62)
            )
            SoundEffect.SCAN -> listOf(
                Segment(1244.0, 1244.0, 36.0, 0.52),
                Segment(0.0, 0.0, 14.0, 0.0),
                Segment(1661.0, 1661.0, 46.0, 0.52)
            )
            SoundEffect.ALERT -> listOf(
                Segment(587.0, 587.0, 65.0, 0.62),
                Segment(0.0, 0.0, 30.0, 0.0),
                Segment(440.0, 440.0, 85.0, 0.62)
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
                val freq = (seg.startHz + (seg.endHz - seg.startHz) * t) * timbre.pitchMultiplier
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
                val sample = if (timbre == TimbreProfile.PICARD) {
                    (sin(phase) * 0.76 + sin(phase * 2.0) * 0.18 + sin(phase * 3.0) * 0.06) * seg.amplitude * env
                } else {
                    (sin(phase) * 0.86 + sin(phase * 2.0) * 0.14) * seg.amplitude * env
                }
                out[idx++] = (sample.coerceIn(-1.0, 1.0) * Short.MAX_VALUE).toInt().toShort()
                phase += (2.0 * PI * freq) / SAMPLE_RATE
                if (phase >= 2.0 * PI) phase -= 2.0 * PI
            }
        }
        return out
    }

    private fun buildWavBytes(samples: ShortArray): ByteArray {
        val dataSize = samples.size * 2
        val baos = ByteArrayOutputStream(44 + dataSize)
        val header = ByteBuffer.allocate(44).order(ByteOrder.LITTLE_ENDIAN)
        header.put("RIFF".toByteArray(Charsets.US_ASCII))
        header.putInt(36 + dataSize)
        header.put("WAVE".toByteArray(Charsets.US_ASCII))
        header.put("fmt ".toByteArray(Charsets.US_ASCII))
        header.putInt(16)
        header.putShort(1) // PCM
        header.putShort(1) // Mono
        header.putInt(SAMPLE_RATE)
        header.putInt(SAMPLE_RATE * 2)
        header.putShort(2) // Block align
        header.putShort(16) // Bits per sample
        header.put("data".toByteArray(Charsets.US_ASCII))
        header.putInt(dataSize)
        baos.write(header.array())
        val pcmBuf = ByteBuffer.allocate(dataSize).order(ByteOrder.LITTLE_ENDIAN)
        for (s in samples) pcmBuf.putShort(s)
        baos.write(pcmBuf.array())
        return baos.toByteArray()
    }

    fun initialize(context: Context) {
        if (didInitialize) return
        didInitialize = true
        val appCtx = context.applicationContext
        executor.execute {
            try {
                val attrs = AudioAttributes.Builder()
                    .setUsage(AudioAttributes.USAGE_MEDIA)
                    .setContentType(AudioAttributes.CONTENT_TYPE_SONIFICATION)
                    .build()
                val pool = SoundPool.Builder()
                    .setMaxStreams(4)
                    .setAudioAttributes(attrs)
                    .build()
                pool.setOnLoadCompleteListener { _, sampleId, status ->
                    if (status == 0) loadedIds.add(sampleId)
                }
                val dir = File(appCtx.cacheDir, "lcars_sfx").apply { mkdirs() }
                for (timbre in TimbreProfile.entries) {
                    for (effect in SoundEffect.entries) {
                        val key = CacheKey(effect, timbre)
                        val file = File(dir, key.fileName)
                        if (!file.exists() || file.length() <= 44L) {
                            val samples = pcmCache.getOrPut(key) { synthesizePcm(effect, timbre) }
                            file.writeBytes(buildWavBytes(samples))
                        }
                        val id = pool.load(file.absolutePath, 1)
                        soundIds[key] = id
                    }
                }
                soundPool = pool
            } catch (_: Throwable) {
                didInitialize = false
            }
        }
    }

    private fun isCategoryEnabled(category: SoundCategory): Boolean = when (category) {
        SoundCategory.NAVIGATION -> ActiveUiSkinCache.soundNavEnabled
        SoundCategory.ACTIONS -> ActiveUiSkinCache.soundActionsEnabled
        SoundCategory.ALERTS -> ActiveUiSkinCache.soundAlertsEnabled
    }

    fun play(effect: SoundEffect, forcePreview: Boolean = false) {
        if (!forcePreview) {
            if (!ActiveUiSkinCache.current.isLcars || !ActiveUiSkinCache.soundEffectsEnabled) return
            if (!isCategoryEnabled(effect.category)) return
            val now = System.currentTimeMillis()
            val prev = lastPlayedMs.get()
            if (now - prev < DEBOUNCE_MS) return
            lastPlayedMs.set(now)
        }

        val timbre = TimbreProfile.forSkin(ActiveUiSkinCache.current)
        val key = CacheKey(effect, timbre)
        val volume = ActiveUiSkinCache.soundVolume.coerceIn(0.15f, 1.0f)

        val pool = soundPool
        val sid = soundIds[key]
        if (pool != null && sid != null && loadedIds.contains(sid)) {
            try {
                pool.play(sid, volume, volume, 1, 0, 1.0f)
                return
            } catch (_: Throwable) {
                // Fall through to AudioTrack fallback
            }
        }

        executor.execute {
            try {
                val samples = pcmCache.getOrPut(key) { synthesizePcm(effect, timbre) }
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
                track.setVolume(volume)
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
