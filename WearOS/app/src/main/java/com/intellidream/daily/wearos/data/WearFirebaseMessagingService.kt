package com.intellidream.daily.wearos.data

import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.content.Context
import android.content.Intent
import android.os.Build
import android.os.VibrationEffect
import android.os.Vibrator
import android.os.VibratorManager
import androidx.core.app.NotificationCompat
import com.google.firebase.messaging.FirebaseMessagingService
import com.google.firebase.messaging.RemoteMessage
import com.intellidream.daily.wearos.presentation.MainActivity
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.launch

class WearFirebaseMessagingService : FirebaseMessagingService() {
    private val serviceScope = CoroutineScope(SupervisorJob() + Dispatchers.IO)

    override fun onNewToken(token: String) {
        serviceScope.launch {
            runCatching {
                WatchConstellationRepository.getInstance(applicationContext).registerPushToken(token)
            }
        }
    }

    override fun onMessageReceived(message: RemoteMessage) {
        val data = message.data
        val action = data["orbit_action"] ?: return
        val sourceName = data["source_device_name"] ?: "Orbit Device"

        when (action) {
            "find_ping" -> {
                vibrateWristPattern(applicationContext)
                postWearNotification(
                    id = 7749,
                    channelId = CHANNEL_FIND,
                    channelName = "Find My Watch",
                    title = "Find My Watch",
                    body = "$sourceName is ringing your watch",
                    highPriority = true
                )
            }
            "battery_guardian", "wake_drop" -> {
                val title = data["title"] ?: "Orbit Constellation"
                val body = data["body"] ?: "Activity from $sourceName"
                postWearNotification(
                    id = (System.currentTimeMillis() % 100_000).toInt(),
                    channelId = CHANNEL_ALERTS,
                    channelName = "Orbit Alerts",
                    title = title,
                    body = body,
                    highPriority = false
                )
            }
        }
    }

    private fun vibrateWristPattern(ctx: Context) {
        runCatching {
            val vibrator = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) {
                (ctx.getSystemService(Context.VIBRATOR_MANAGER_SERVICE) as? VibratorManager)?.defaultVibrator
            } else {
                @Suppress("DEPRECATION")
                ctx.getSystemService(Context.VIBRATOR_SERVICE) as? Vibrator
            }
            val pattern = longArrayOf(0, 450, 200, 450, 200, 450, 200, 450, 200, 600)
            vibrator?.vibrate(VibrationEffect.createWaveform(pattern, -1))
        }
    }

    private fun postWearNotification(
        id: Int,
        channelId: String,
        channelName: String,
        title: String,
        body: String,
        highPriority: Boolean
    ) {
        val nm = getSystemService(Context.NOTIFICATION_SERVICE) as? NotificationManager ?: return
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O && nm.getNotificationChannel(channelId) == null) {
            nm.createNotificationChannel(
                NotificationChannel(
                    channelId,
                    channelName,
                    if (highPriority) NotificationManager.IMPORTANCE_HIGH else NotificationManager.IMPORTANCE_DEFAULT
                )
            )
        }
        val intent = Intent(this, MainActivity::class.java).apply {
            flags = Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_SINGLE_TOP
        }
        val pi = PendingIntent.getActivity(
            this,
            id,
            intent,
            PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE
        )
        val notif = NotificationCompat.Builder(this, channelId)
            .setSmallIcon(android.R.drawable.ic_lock_idle_alarm)
            .setContentTitle(title)
            .setContentText(body)
            .setPriority(if (highPriority) NotificationCompat.PRIORITY_HIGH else NotificationCompat.PRIORITY_DEFAULT)
            .setAutoCancel(true)
            .setContentIntent(pi)
            .build()
        nm.notify(id, notif)
    }

    companion object {
        private const val CHANNEL_FIND = "orbit_wear_find"
        private const val CHANNEL_ALERTS = "orbit_wear_alerts"
    }
}
