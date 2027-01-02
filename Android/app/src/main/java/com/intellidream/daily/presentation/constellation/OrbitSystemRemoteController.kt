package com.intellidream.daily.presentation.constellation

import android.content.ComponentName
import android.content.Context
import android.hardware.camera2.CameraCharacteristics
import android.hardware.camera2.CameraManager
import android.media.AudioManager
import android.media.MediaMetadata
import android.media.session.MediaSessionManager
import android.media.session.PlaybackState
import android.os.Build
import android.os.SystemClock
import android.os.VibrationEffect
import android.os.Vibrator
import android.os.VibratorManager
import android.service.notification.NotificationListenerService
import android.view.KeyEvent
import com.intellidream.daily.model.OrbitConstellationEngine
import com.intellidream.daily.model.OrbitNowPlaying

object OrbitSystemRemoteController {
    @Volatile
    private var torchEnabled: Boolean = false

    fun readTorchOn(): Boolean = torchEnabled

    fun handleTorch(context: Context, mode: String): Triple<Boolean, Boolean, String> {
        val cm = context.getSystemService(Context.CAMERA_SERVICE) as? CameraManager
            ?: return Triple(false, torchEnabled, "CameraManager unavailable")
        return runCatching {
            val cameraId = cm.cameraIdList.firstOrNull { id ->
                val chars = cm.getCameraCharacteristics(id)
                val hasFlash = chars.get(CameraCharacteristics.FLASH_INFO_AVAILABLE) == true
                val facing = chars.get(CameraCharacteristics.LENS_FACING)
                hasFlash && facing == CameraCharacteristics.LENS_FACING_BACK
            } ?: cm.cameraIdList.firstOrNull { id ->
                cm.getCameraCharacteristics(id).get(CameraCharacteristics.FLASH_INFO_AVAILABLE) == true
            }
            if (cameraId == null) {
                return@runCatching Triple(false, false, "Flashlight unavailable")
            }
            val next = when (mode.lowercase()) {
                "on", "true" -> true
                "off", "false" -> false
                else -> !torchEnabled
            }
            cm.setTorchMode(cameraId, next)
            torchEnabled = next
            Triple(true, next, if (next) "Torch ON" else "Torch OFF")
        }.getOrElse {
            Triple(false, torchEnabled, "Torch error")
        }
    }

    fun handleHapticNudge(context: Context) {
        val vibrator = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) {
            (context.getSystemService(Context.VIBRATOR_MANAGER_SERVICE) as? VibratorManager)?.defaultVibrator
        } else {
            @Suppress("DEPRECATION")
            context.getSystemService(Context.VIBRATOR_SERVICE) as? Vibrator
        }
        vibrator?.vibrate(
            VibrationEffect.createWaveform(longArrayOf(0L, 55L, 90L, 75L), intArrayOf(0, 160, 0, 220), -1)
        )
    }

    fun readCurrentVolumeAndMute(context: Context): Pair<Int?, Boolean?> {
        val am = context.getSystemService(Context.AUDIO_SERVICE) as? AudioManager
            ?: return null to null
        val maxVol = am.getStreamMaxVolume(AudioManager.STREAM_MUSIC).coerceAtLeast(1)
        val curVol = am.getStreamVolume(AudioManager.STREAM_MUSIC)
        val pct = ((curVol * 100f) / maxVol).toInt().coerceIn(0, 100)
        val muted = am.isStreamMute(AudioManager.STREAM_MUSIC) || curVol == 0
        return pct to muted
    }

    fun handleVolume(context: Context, level: Int?, delta: Int?, muted: String?): Pair<Boolean, String> {
        val am = context.getSystemService(Context.AUDIO_SERVICE) as? AudioManager
            ?: return false to "AudioManager unavailable"

        if (!muted.isNullOrBlank()) {
            val dir = when (muted.lowercase()) {
                "true" -> AudioManager.ADJUST_MUTE
                "false" -> AudioManager.ADJUST_UNMUTE
                else -> AudioManager.ADJUST_TOGGLE_MUTE
            }
            am.adjustStreamVolume(AudioManager.STREAM_MUSIC, dir, AudioManager.FLAG_SHOW_UI)
            return true to if (am.isStreamMute(AudioManager.STREAM_MUSIC)) "Audio Muted" else "Audio Mute Toggled"
        }

        val maxVol = am.getStreamMaxVolume(AudioManager.STREAM_MUSIC).coerceAtLeast(1)
        val curVol = am.getStreamVolume(AudioManager.STREAM_MUSIC)
        val curPct = ((curVol * 100f) / maxVol).toInt()
        val targetPct = OrbitConstellationEngine.clampVolumePercent(level, delta, curPct)
        val targetIndex = ((targetPct / 100f) * maxVol).toInt().coerceIn(0, maxVol)
        am.setStreamVolume(AudioManager.STREAM_MUSIC, targetIndex, AudioManager.FLAG_SHOW_UI)
        return true to "Volume $targetPct%"
    }

    fun readCurrentNowPlaying(context: Context): OrbitNowPlaying? {
        return runCatching {
            val msm = context.getSystemService(Context.MEDIA_SESSION_SERVICE) as? MediaSessionManager ?: return@runCatching null
            val comp = ComponentName(context, OrbitMediaListenerService::class.java)
            val controllers = msm.getActiveSessions(comp).orEmpty()
            val picked = controllers.firstOrNull {
                it.playbackState?.state == PlaybackState.STATE_PLAYING
            } ?: controllers.firstOrNull {
                it.playbackState?.state == PlaybackState.STATE_PAUSED
            } ?: return@runCatching null

            val isPlaying = picked.playbackState?.state == PlaybackState.STATE_PLAYING
            val meta = picked.metadata
            val title = meta?.getString(MediaMetadata.METADATA_KEY_TITLE)?.trim()
                ?.takeIf { it.isNotEmpty() } ?: return@runCatching null
            val artist = meta.getString(MediaMetadata.METADATA_KEY_ARTIST)?.trim()
                ?.takeIf { it.isNotEmpty() }
                ?: meta.getString(MediaMetadata.METADATA_KEY_ALBUM_ARTIST)?.trim()?.takeIf { it.isNotEmpty() }

            OrbitNowPlaying(
                title = title,
                artist = artist,
                app = formatMediaApp(picked.packageName),
                status = if (isPlaying) "playing" else "paused",
                updatedAtMs = System.currentTimeMillis()
            )
        }.getOrNull()
    }

    private fun formatMediaApp(pkg: String?): String {
        val raw = pkg.orEmpty().lowercase()
        return when {
            raw.contains("spotify") -> "Spotify"
            raw.contains("youtube.music") -> "YouTube Music"
            raw.contains("youtube") -> "YouTube"
            raw.contains("brave") -> "Brave"
            raw.contains("chrome") -> "Chrome"
            raw.contains("firefox") -> "Firefox"
            raw.contains("vlc") -> "VLC"
            raw.contains("apple.android.music") -> "Apple Music"
            raw.isBlank() -> "Media"
            else -> raw.substringAfterLast('.').replaceFirstChar { it.uppercase() }
        }
    }

    fun handleMedia(context: Context, op: String): Pair<Boolean, String> {
        // 1. Prefer active MediaSessionManager controller if opt-in NotificationListenerService is enabled
        val sessionHandled = runCatching {
            val msm = context.getSystemService(Context.MEDIA_SESSION_SERVICE) as? MediaSessionManager
            val comp = ComponentName(context, OrbitMediaListenerService::class.java)
            val controllers = msm?.getActiveSessions(comp).orEmpty()
            val primary = controllers.firstOrNull() ?: return@runCatching false
            val tc = primary.transportControls
            when (op.lowercase()) {
                "next" -> tc.skipToNext()
                "previous" -> tc.skipToPrevious()
                "play" -> tc.play()
                "pause" -> tc.pause()
                else -> {
                    val isPlaying = primary.playbackState?.state == android.media.session.PlaybackState.STATE_PLAYING
                    if (isPlaying) tc.pause() else tc.play()
                }
            }
            true
        }.getOrDefault(false)

        if (sessionHandled) return true to "Media $op (Session)"

        // 2. Fallback: dispatch hardware media key event cleanly via AudioManager
        val am = context.getSystemService(Context.AUDIO_SERVICE) as? AudioManager
            ?: return false to "AudioManager unavailable"
        val keyCode = when (op.lowercase()) {
            "next" -> KeyEvent.KEYCODE_MEDIA_NEXT
            "previous" -> KeyEvent.KEYCODE_MEDIA_PREVIOUS
            "play" -> KeyEvent.KEYCODE_MEDIA_PLAY
            "pause" -> KeyEvent.KEYCODE_MEDIA_PAUSE
            else -> KeyEvent.KEYCODE_MEDIA_PLAY_PAUSE
        }
        val now = SystemClock.uptimeMillis()
        am.dispatchMediaKeyEvent(KeyEvent(now, now, KeyEvent.ACTION_DOWN, keyCode, 0))
        am.dispatchMediaKeyEvent(KeyEvent(now, now, KeyEvent.ACTION_UP, keyCode, 0))
        return true to "Media $op"
    }
}

class OrbitMediaListenerService : NotificationListenerService()
