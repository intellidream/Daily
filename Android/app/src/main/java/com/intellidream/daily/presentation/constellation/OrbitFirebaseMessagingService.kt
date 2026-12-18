package com.intellidream.daily.presentation.constellation

import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.media.AudioAttributes
import android.media.Ringtone
import android.media.RingtoneManager
import android.os.Build
import android.os.VibrationEffect
import android.os.Vibrator
import android.os.VibratorManager
import androidx.core.app.NotificationCompat
import com.google.firebase.messaging.FirebaseMessagingService
import com.google.firebase.messaging.RemoteMessage
import com.intellidream.daily.DailyApp
import com.intellidream.daily.MainActivity
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch

object OrbitFindRinger {
    const val CHANNEL_FIND = "orbit_find_ring"
    const val CHANNEL_ALERTS = "orbit_constellation_alerts"
    const val ACTION_STOP_RING = "com.intellidream.daily.ACTION_STOP_FIND_RING"
    private const val FIND_NOTIF_ID = 7741

    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.Main.immediate)
    private var ringtone: Ringtone? = null
    private var stopJob: Job? = null

    fun startRinging(context: Context, sourceDeviceName: String) {
        val appCtx = context.applicationContext
        stop(appCtx)
        ensureChannels(appCtx)

        runCatching {
            val uri = RingtoneManager.getDefaultUri(RingtoneManager.TYPE_RINGTONE)
                ?: RingtoneManager.getDefaultUri(RingtoneManager.TYPE_ALARM)
            val rt = RingtoneManager.getRingtone(appCtx, uri)
            rt?.audioAttributes = AudioAttributes.Builder()
                .setUsage(AudioAttributes.USAGE_ALARM)
                .setContentType(AudioAttributes.CONTENT_TYPE_SONIFICATION)
                .build()
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.P) {
                rt?.isLooping = true
            }
            rt?.play()
            ringtone = rt
        }

        runCatching {
            val vibrator = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) {
                (appCtx.getSystemService(Context.VIBRATOR_MANAGER_SERVICE) as? VibratorManager)?.defaultVibrator
            } else {
                @Suppress("DEPRECATION")
                appCtx.getSystemService(Context.VIBRATOR_SERVICE) as? Vibrator
            }
            val timings = longArrayOf(0, 500, 300, 500, 300, 500, 700)
            vibrator?.vibrate(VibrationEffect.createWaveform(timings, 0))
        }

        postFindNotification(appCtx, sourceDeviceName)

        stopJob = scope.launch {
            delay(25_000L)
            stop(appCtx)
        }
    }

    fun stop(context: Context) {
        stopJob?.cancel()
        stopJob = null
        runCatching { ringtone?.stop() }
        ringtone = null

        val appCtx = context.applicationContext
        runCatching {
            val vibrator = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) {
                (appCtx.getSystemService(Context.VIBRATOR_MANAGER_SERVICE) as? VibratorManager)?.defaultVibrator
            } else {
                @Suppress("DEPRECATION")
                appCtx.getSystemService(Context.VIBRATOR_SERVICE) as? Vibrator
            }
            vibrator?.cancel()
        }
        runCatching {
            val nm = appCtx.getSystemService(Context.NOTIFICATION_SERVICE) as? NotificationManager
            nm?.cancel(FIND_NOTIF_ID)
        }
    }

    fun postGuardianAlert(context: Context, title: String, body: String) {
        val appCtx = context.applicationContext
        ensureChannels(appCtx)
        val openIntent = Intent(appCtx, MainActivity::class.java).apply {
            flags = Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_SINGLE_TOP
        }
        val pi = PendingIntent.getActivity(
            appCtx,
            8802,
            openIntent,
            PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE
        )
        val notif = NotificationCompat.Builder(appCtx, CHANNEL_ALERTS)
            .setSmallIcon(android.R.drawable.ic_lock_idle_charging)
            .setContentTitle(title)
            .setContentText(body)
            .setAutoCancel(true)
            .setContentIntent(pi)
            .build()
        val nm = appCtx.getSystemService(Context.NOTIFICATION_SERVICE) as? NotificationManager
        nm?.notify((System.currentTimeMillis() % 100_000).toInt(), notif)
    }

    private fun postFindNotification(appCtx: Context, sourceDeviceName: String) {
        val stopIntent = Intent(appCtx, OrbitStopRingReceiver::class.java).apply {
            action = ACTION_STOP_RING
        }
        val stopPi = PendingIntent.getBroadcast(
            appCtx,
            7742,
            stopIntent,
            PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE
        )
        val openIntent = Intent(appCtx, MainActivity::class.java).apply {
            flags = Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_SINGLE_TOP
        }
        val openPi = PendingIntent.getActivity(
            appCtx,
            7743,
            openIntent,
            PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE
        )

        val notif = NotificationCompat.Builder(appCtx, CHANNEL_FIND)
            .setSmallIcon(android.R.drawable.ic_lock_idle_alarm)
            .setContentTitle("Find My Device")
            .setContentText("$sourceDeviceName is ringing this device")
            .setPriority(NotificationCompat.PRIORITY_MAX)
            .setCategory(NotificationCompat.CATEGORY_ALARM)
            .setAutoCancel(true)
            .setContentIntent(openPi)
            .addAction(android.R.drawable.ic_menu_close_clear_cancel, "Stop Ringing", stopPi)
            .build()

        val nm = appCtx.getSystemService(Context.NOTIFICATION_SERVICE) as? NotificationManager
        nm?.notify(FIND_NOTIF_ID, notif)
    }

    private fun ensureChannels(appCtx: Context) {
        if (Build.VERSION.SDK_INT < Build.VERSION_CODES.O) return
        val nm = appCtx.getSystemService(Context.NOTIFICATION_SERVICE) as? NotificationManager ?: return
        if (nm.getNotificationChannel(CHANNEL_FIND) == null) {
            nm.createNotificationChannel(
                NotificationChannel(CHANNEL_FIND, "Orbit Find My Device", NotificationManager.IMPORTANCE_HIGH).apply {
                    description = "High-priority ring alerts from your Orbit devices"
                }
            )
        }
        if (nm.getNotificationChannel(CHANNEL_ALERTS) == null) {
            nm.createNotificationChannel(
                NotificationChannel(CHANNEL_ALERTS, "Orbit Constellation Alerts", NotificationManager.IMPORTANCE_DEFAULT).apply {
                    description = "Battery Guardian & Wake Drop notifications"
                }
            )
        }
    }
}

class OrbitStopRingReceiver : BroadcastReceiver() {
    override fun onReceive(context: Context, intent: Intent?) {
        OrbitFindRinger.stop(context)
        runCatching {
            DailyApp.instance.orbitConstellationService.stopFindRing()
        }
    }
}

class OrbitFirebaseMessagingService : FirebaseMessagingService() {
    private val serviceScope = CoroutineScope(SupervisorJob() + Dispatchers.IO)

    override fun onNewToken(token: String) {
        serviceScope.launch {
            runCatching {
                DailyApp.instance.orbitConstellationService.registerPushToken(token)
            }
        }
    }

    override fun onMessageReceived(message: RemoteMessage) {
        val data = message.data
        val action = data["orbit_action"] ?: return
        val sourceKey = data["source_device_key"] ?: "remote"
        val sourceName = data["source_device_name"] ?: "Orbit Device"
        val cmdId = data["cmd_id"] ?: System.currentTimeMillis().toString()

        when (action) {
            "find_ping" -> {
                runCatching {
                    DailyApp.instance.orbitConstellationService.handleIncomingFindPing(sourceKey, sourceName, cmdId)
                }
                OrbitFindRinger.startRinging(applicationContext, sourceName)
            }
            "haptic_nudge" -> {
                runCatching {
                    OrbitSystemRemoteController.handleHapticNudge(applicationContext)
                    DailyApp.instance.orbitConstellationService.handleIncomingPushNudge(sourceKey, sourceName, cmdId)
                }
                val title = data["title"] ?: "Orbit Nudge · $sourceName"
                val body = data["body"] ?: "Ping"
                OrbitFindRinger.postGuardianAlert(applicationContext, title, body)
            }
            "wake_drop" -> {
                val dropId = data["drop_id"] ?: cmdId
                val dropType = data["drop_type"] ?: "quick_note"
                val title = data["title"] ?: "Orbit Constellation"
                val body = data["text"] ?: data["body"] ?: "Activity from $sourceName"
                runCatching {
                    DailyApp.instance.orbitConstellationService.handleIncomingPushDrop(
                        dropId = dropId,
                        sourceDeviceKey = sourceKey,
                        sourceDeviceName = sourceName,
                        dropTypeRaw = dropType,
                        title = data["title"],
                        body = body,
                        url = data["url"],
                        fileName = data["file_name"],
                        fileSize = data["file_size"]?.toLongOrNull(),
                        transport = data["transport"]
                    )
                }
                OrbitFindRinger.postGuardianAlert(applicationContext, title, body)
            }
            "camera_share" -> {
                val sid = data["session_id"] ?: cmdId
                val token = data["camera_token"] ?: ""
                val facing = data["facing"] ?: "back"
                val plat = data["platform"]
                val title = data["title"] ?: "Camera Share · $sourceName"
                val body = data["body"] ?: "$sourceName wants to share camera"
                runCatching {
                    DailyApp.instance.orbitConstellationService.handleIncomingPushCameraInvite(
                        sessionId = sid,
                        cameraToken = token,
                        sourceDeviceKey = sourceKey,
                        sourceDeviceName = sourceName,
                        facing = facing,
                        platformRaw = plat
                    )
                }
                OrbitFindRinger.postGuardianAlert(applicationContext, title, body)
            }
            "battery_guardian" -> {
                val title = data["title"] ?: "Orbit Constellation"
                val body = data["body"] ?: "Activity from $sourceName"
                OrbitFindRinger.postGuardianAlert(applicationContext, title, body)
            }
        }
    }
}
