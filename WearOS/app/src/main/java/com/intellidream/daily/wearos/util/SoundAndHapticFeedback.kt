package com.intellidream.daily.wearos.util

import android.content.Context
import android.media.AudioAttributes
import android.media.AudioFormat
import android.media.AudioManager
import android.media.AudioTrack
import android.media.ToneGenerator
import android.os.Build
import android.os.VibrationEffect
import android.os.Vibrator
import android.os.VibratorManager
import android.view.HapticFeedbackConstants
import android.view.View
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import java.util.concurrent.ConcurrentHashMap
import java.util.concurrent.atomic.AtomicLong
import kotlin.math.PI
import kotlin.math.cos
import kotlin.math.sin

/**
 * Provides gentle, subtle sound and tactile haptic feedback on WearOS,
 * matching watchOS haptic & sound behavior (.success and .click).
 */
object SoundAndHapticFeedback {

    @Volatile
    private var toneGenerator: ToneGenerator? = null

    private fun getToneGenerator(): ToneGenerator? {
        if (toneGenerator == null) {
            synchronized(this) {
                if (toneGenerator == null) {
                    try {
                        toneGenerator = ToneGenerator(AudioManager.STREAM_NOTIFICATION, 35)
                    } catch (_: Exception) {
                        try {
                            toneGenerator = ToneGenerator(AudioManager.STREAM_MUSIC, 35)
                        } catch (_: Exception) {}
                    }
                }
            }
        }
        return toneGenerator
    }

    /**
     * Plays a pleasant success feedback:
     * - A subtle ascending double-pulse vibration (watchOS-like)
     * - A soft, crisp chime (if device is not in silent / do-not-disturb mode)
     */
    fun playSuccess(context: Context, view: View? = null) {
        // 1. Tactile feedback
        vibrateSuccess(context, view)

        // 2. Subtle audio chime
        playTone(context, ToneGenerator.TONE_PROP_BEEP2, durationMs = 45)
    }

    /**
     * Feedback when a new habit log is added:
     * Plays a crisp, satisfying success feedback.
     */
    fun playLogAdded(context: Context, view: View? = null) {
        playSuccess(context, view)
    }

    enum class LcarsCue {
        TAP, TAB, CONFIRM, BACK, ENGAGE, ALERT
    }

    private const val SAMPLE_RATE = 44_100
    private const val DEBOUNCE_MS = 70L
    private val pcmCache = ConcurrentHashMap<Pair<LcarsCue, Boolean>, ShortArray>()
    private val lastChirpMs = AtomicLong(0L)

    /**
     * Optional synthesized LCARS console chirp + subtle haptic tick (strictly local preference, default off).
     * Differentiates Classic (TNG) and Modern (Picard) timbres via KEY_UI_SKIN.
     * Pure-Kotlin 16-bit 44.1 kHz PCM played off-main-thread via AudioTrack MODE_STATIC (zero external assets).
     */
    fun playLcarsChirp(
        context: Context,
        view: View? = null,
        force: Boolean = false,
        cue: LcarsCue = LcarsCue.ENGAGE
    ) {
        val prefs = context.getSharedPreferences(
            com.intellidream.daily.wearos.data.WatchSessionManager.PREFS_NAME,
            Context.MODE_PRIVATE
        )
        val enabled = prefs.getBoolean(
            com.intellidream.daily.wearos.data.WatchSessionManager.KEY_LCARS_SOUND,
            false
        )
        if (!force && !enabled) return
        if (!force) {
            val now = System.currentTimeMillis()
            if (now - lastChirpMs.get() < DEBOUNCE_MS) return
            lastChirpMs.set(now)
        }
        val isPicard = prefs.getString(
            com.intellidream.daily.wearos.data.WatchSessionManager.KEY_UI_SKIN,
            null
        ) == "lcars_picard"
        playClick(context, view)
        CoroutineScope(Dispatchers.Default).launch {
            try {
                val samples = pcmCache.getOrPut(cue to isPicard) { synthesizePcm(cue, isPicard) }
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
                    .setBufferSizeInBytes(samples.size * 2)
                    .build()
                track.write(samples, 0, samples.size)
                track.setVolume(0.85f)
                track.play()
                val durationMs = ((samples.size.toDouble() / SAMPLE_RATE) * 1000.0).toLong() + 80L
                Thread.sleep(durationMs)
                track.stop()
                track.release()
            } catch (_: Throwable) {}
        }
    }

    private fun synthesizePcm(cue: LcarsCue, isPicard: Boolean): ShortArray {
        val segments: List<Triple<Double, Double, Double>> = when (cue) {
            LcarsCue.TAP -> listOf(Triple(1396.0, 1568.0, 55.0))
            LcarsCue.TAB -> listOf(Triple(1046.0, 1046.0, 38.0), Triple(0.0, 0.0, 10.0), Triple(1568.0, 1568.0, 48.0))
            LcarsCue.CONFIRM -> listOf(Triple(987.0, 987.0, 48.0), Triple(0.0, 0.0, 12.0), Triple(1480.0, 1480.0, 64.0))
            LcarsCue.BACK -> listOf(Triple(1318.0, 1318.0, 36.0), Triple(0.0, 0.0, 10.0), Triple(880.0, 880.0, 56.0))
            LcarsCue.ENGAGE -> listOf(
                Triple(784.0, 784.0, 55.0), Triple(0.0, 0.0, 12.0),
                Triple(1175.0, 1175.0, 55.0), Triple(0.0, 0.0, 12.0),
                Triple(1568.0, 1568.0, 76.0)
            )
            LcarsCue.ALERT -> listOf(Triple(587.0, 587.0, 65.0), Triple(0.0, 0.0, 30.0), Triple(440.0, 440.0, 85.0))
        }
        val pitchMultiplier = if (isPicard) 1.08 else 1.0
        val leadIn = (0.015 * SAMPLE_RATE).toInt()
        val fade = (0.006 * SAMPLE_RATE).toInt()
        val body = segments.sumOf { ((it.third / 1000.0) * SAMPLE_RATE).toInt().coerceAtLeast(1) }
        val out = ShortArray(leadIn + body)
        var idx = leadIn
        var phase = 0.0
        for ((sHz, eHz, ms) in segments) {
            val count = ((ms / 1000.0) * SAMPLE_RATE).toInt().coerceAtLeast(1)
            if (sHz <= 0.0 && eHz <= 0.0) { idx += count; phase = 0.0; continue }
            val denom = (count - 1).coerceAtLeast(1).toDouble()
            for (i in 0 until count) {
                val t = i / denom
                val freq = (sHz + (eHz - sHz) * t) * pitchMultiplier
                val env = when {
                    i < fade -> 0.5 * (1.0 - cos(PI * i / fade.coerceAtLeast(1)))
                    i >= count - fade -> 0.5 * (1.0 - cos(PI * (count - 1 - i).coerceAtLeast(0) / fade.coerceAtLeast(1)))
                    else -> 1.0
                }
                val wave = if (isPicard) {
                    sin(phase) * 0.76 + sin(phase * 2.0) * 0.18 + sin(phase * 3.0) * 0.06
                } else {
                    sin(phase) * 0.86 + sin(phase * 2.0) * 0.14
                }
                val s = wave * 0.58 * env
                out[idx++] = (s.coerceIn(-1.0, 1.0) * Short.MAX_VALUE).toInt().toShort()
                phase += (2.0 * PI * freq) / SAMPLE_RATE
                if (phase >= 2.0 * PI) phase -= 2.0 * PI
            }
        }
        return out
    }

    /**
     * Feedback for button taps, temporal navigation, and log clicks:
     * - Single subtle tick / click haptic
     */
    fun playClick(context: Context, view: View? = null) {
        if (view != null) {
            view.performHapticFeedback(HapticFeedbackConstants.KEYBOARD_TAP)
        } else {
            try {
                val vibrator = getVibrator(context)
                if (vibrator != null && vibrator.hasVibrator()) {
                    if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
                        vibrator.vibrate(VibrationEffect.createPredefined(VibrationEffect.EFFECT_CLICK))
                    } else {
                        vibrator.vibrate(VibrationEffect.createOneShot(25, VibrationEffect.DEFAULT_AMPLITUDE))
                    }
                }
            } catch (_: Exception) {}
        }
    }

    private fun vibrateSuccess(context: Context, view: View? = null) {
        val viewHandled = view?.performHapticFeedback(HapticFeedbackConstants.CONFIRM) == true
        if (viewHandled) return

        try {
            val vibrator = getVibrator(context)
            if (vibrator != null && vibrator.hasVibrator()) {
                if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
                    // Ascending delicate double-pulse: wait 0ms, buzz 25ms, pause 45ms, buzz 30ms
                    val timings = longArrayOf(0, 25, 45, 30)
                    val amplitudes = intArrayOf(0, 160, 0, 220)
                    val effect = VibrationEffect.createWaveform(timings, amplitudes, -1)
                    vibrator.vibrate(effect)
                } else {
                    vibrator.vibrate(VibrationEffect.createOneShot(40, VibrationEffect.DEFAULT_AMPLITUDE))
                }
            }
        } catch (_: Exception) {}
    }

    private fun playTone(context: Context, toneType: Int, durationMs: Int) {
        kotlinx.coroutines.CoroutineScope(kotlinx.coroutines.Dispatchers.Default).launch {
            try {
                val audioManager = context.getSystemService(Context.AUDIO_SERVICE) as? AudioManager
                // Respect silent / vibrate / DND mode
                if (audioManager?.ringerMode != AudioManager.RINGER_MODE_NORMAL) {
                    return@launch
                }
                getToneGenerator()?.startTone(toneType, durationMs)
            } catch (_: Exception) {}
        }
    }

    private fun getVibrator(context: Context): Vibrator? {
        return if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) {
            val vibratorManager = context.getSystemService(Context.VIBRATOR_MANAGER_SERVICE) as? VibratorManager
            vibratorManager?.defaultVibrator
        } else {
            @Suppress("DEPRECATION")
            context.getSystemService(Context.VIBRATOR_SERVICE) as? Vibrator
        }
    }
}
