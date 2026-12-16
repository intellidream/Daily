package com.intellidream.daily.presentation.constellation

import android.content.ComponentName
import android.content.Context
import android.media.AudioManager
import android.media.session.MediaSessionManager
import android.os.Build
import android.os.SystemClock
import android.service.notification.NotificationListenerService
import android.view.KeyEvent
import com.intellidream.daily.model.OrbitConstellationEngine

object OrbitSystemRemoteController {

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
