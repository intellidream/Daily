package com.intellidream.daily.wearos.util

import android.content.Context
import android.media.AudioManager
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

    /**
     * Optional LCARS console chirp + subtle haptic tick (strictly local preference, default off).
     */
    fun playLcarsChirp(context: Context, view: View? = null, force: Boolean = false) {
        val prefs = context.getSharedPreferences(
            com.intellidream.daily.wearos.data.WatchSessionManager.PREFS_NAME,
            Context.MODE_PRIVATE
        )
        val enabled = prefs.getBoolean(
            com.intellidream.daily.wearos.data.WatchSessionManager.KEY_LCARS_SOUND,
            false
        )
        if (!force && !enabled) return
        playClick(context, view)
        playTone(context, ToneGenerator.TONE_PROP_BEEP, durationMs = 45)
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
