package com.intellidream.daily.wearos.data

import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.media.AudioAttributes
import android.media.AudioManager
import android.media.Ringtone
import android.media.RingtoneManager
import android.media.ToneGenerator
import android.os.Build
import android.os.VibrationAttributes
import android.os.VibrationEffect
import android.os.Vibrator
import android.os.VibratorManager
import androidx.core.app.NotificationCompat
import com.google.firebase.messaging.FirebaseMessagingService
import com.google.firebase.messaging.RemoteMessage
import com.intellidream.daily.wearos.presentation.MainActivity
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.delay
import kotlinx.coroutines.isActive
import kotlinx.coroutines.launch

object WearFindRinger {
    const val CHANNEL_FIND = "orbit_wear_find_v2"
    const val CHANNEL_ALERTS = "orbit_wear_alerts"
    const val ACTION_STOP_RING = "com.intellidream.daily.wearos.ACTION_STOP_FIND_RING"
    private const val FIND_NOTIF_ID = 7749

    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.Main.immediate)
    private var ringtone: Ringtone? = null
    private var toneGenerator: ToneGenerator? = null
    private var ringJob: Job? = null

    fun startRinging(context: Context, sourceDeviceName: String) {
        val appCtx = context.applicationContext
        stop(appCtx)

        var startedRingtone = false
        runCatching {
            val uri = RingtoneManager.getDefaultUri(RingtoneManager.TYPE_ALARM)
                ?: RingtoneManager.getDefaultUri(RingtoneManager.TYPE_RINGTONE)
                ?: RingtoneManager.getDefaultUri(RingtoneManager.TYPE_NOTIFICATION)
            val rt = RingtoneManager.getRingtone(appCtx, uri)
            if (rt != null) {
                rt.audioAttributes = AudioAttributes.Builder()
                    .setUsage(AudioAttributes.USAGE_ALARM)
                    .setContentType(AudioAttributes.CONTENT_TYPE_SONIFICATION)
                    .build()
                if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.P) {
                    rt.isLooping = true
                }
                rt.play()
                ringtone = rt
                startedRingtone = true
            }
        }

        vibrateWristPattern(appCtx)
        postFindNotification(appCtx, sourceDeviceName)

        ringJob = scope.launch {
            if (!startedRingtone) {
                val tg = runCatching { ToneGenerator(AudioManager.STREAM_ALARM, 90) }.getOrNull()
                toneGenerator = tg
                var elapsed = 0L
                while (isActive && elapsed < 15_000L) {
                    runCatching { tg?.startTone(ToneGenerator.TONE_PROP_BEEP2, 350) }
                    delay(800L)
                    elapsed += 800L
                }
            } else {
                delay(15_000L)
            }
            stop(appCtx)
        }
    }

    fun stop(context: Context) {
        ringJob?.cancel()
        ringJob = null
        runCatching { ringtone?.stop() }
        ringtone = null
        runCatching {
            toneGenerator?.stopTone()
            toneGenerator?.release()
        }
        toneGenerator = null

        val appCtx = context.applicationContext
        runCatching {
            val vibrator = getVibrator(appCtx)
            vibrator?.cancel()
        }
        runCatching {
            val nm = appCtx.getSystemService(Context.NOTIFICATION_SERVICE) as? NotificationManager
            nm?.cancel(FIND_NOTIF_ID)
        }
    }

    private fun getVibrator(ctx: Context): Vibrator? =
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) {
            (ctx.getSystemService(Context.VIBRATOR_MANAGER_SERVICE) as? VibratorManager)?.defaultVibrator
        } else {
            @Suppress("DEPRECATION")
            ctx.getSystemService(Context.VIBRATOR_SERVICE) as? Vibrator
        }

    private fun vibrateWristPattern(ctx: Context) {
        runCatching {
            val vibrator = getVibrator(ctx) ?: return
            val pattern = longArrayOf(0, 450, 200, 450, 200, 450, 500)
            val effect = VibrationEffect.createWaveform(pattern, 0)
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
                val attrs = VibrationAttributes.Builder()
                    .setUsage(VibrationAttributes.USAGE_ALARM)
                    .build()
                vibrator.vibrate(effect, attrs)
            } else {
                vibrator.vibrate(effect)
            }
        }
    }

    private fun postFindNotification(appCtx: Context, sourceDeviceName: String) {
        val nm = appCtx.getSystemService(Context.NOTIFICATION_SERVICE) as? NotificationManager ?: return
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O && nm.getNotificationChannel(CHANNEL_FIND) == null) {
            nm.createNotificationChannel(
                NotificationChannel(
                    CHANNEL_FIND,
                    "Find My Watch",
                    NotificationManager.IMPORTANCE_HIGH
                ).apply {
                    description = "High-priority Find My Watch alerts from Orbit devices"
                    enableVibration(true)
                }
            )
        }

        val stopIntent = Intent(appCtx, WearStopRingReceiver::class.java).apply {
            action = ACTION_STOP_RING
        }
        val stopPi = PendingIntent.getBroadcast(
            appCtx,
            7750,
            stopIntent,
            PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE
        )
        val openIntent = Intent(appCtx, MainActivity::class.java).apply {
            flags = Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_SINGLE_TOP
        }
        val openPi = PendingIntent.getActivity(
            appCtx,
            FIND_NOTIF_ID,
            openIntent,
            PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE
        )

        val notif = NotificationCompat.Builder(appCtx, CHANNEL_FIND)
            .setSmallIcon(android.R.drawable.ic_lock_idle_alarm)
            .setContentTitle("Find My Watch")
            .setContentText("$sourceDeviceName is ringing your watch")
            .setPriority(NotificationCompat.PRIORITY_MAX)
            .setCategory(NotificationCompat.CATEGORY_ALARM)
            .setAutoCancel(true)
            .setContentIntent(openPi)
            .addAction(android.R.drawable.ic_menu_close_clear_cancel, "Stop", stopPi)
            .build()
        nm.notify(FIND_NOTIF_ID, notif)
    }

    fun postAlertNotification(
        appCtx: Context,
        id: Int,
        title: String,
        body: String,
        targetPage: Int = -1
    ) {
        val nm = appCtx.getSystemService(Context.NOTIFICATION_SERVICE) as? NotificationManager ?: return
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O && nm.getNotificationChannel(CHANNEL_ALERTS) == null) {
            nm.createNotificationChannel(
                NotificationChannel(
                    CHANNEL_ALERTS,
                    "Orbit Alerts",
                    NotificationManager.IMPORTANCE_HIGH
                )
            )
        }
        val intent = Intent(appCtx, MainActivity::class.java).apply {
            flags = Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_SINGLE_TOP
            if (targetPage in 0..8) {
                putExtra("page", targetPage)
            }
        }
        val pi = PendingIntent.getActivity(
            appCtx,
            id,
            intent,
            PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE
        )
        val notif = NotificationCompat.Builder(appCtx, CHANNEL_ALERTS)
            .setSmallIcon(android.R.drawable.ic_lock_idle_alarm)
            .setContentTitle(title)
            .setContentText(body)
            .setPriority(NotificationCompat.PRIORITY_DEFAULT)
            .setAutoCancel(true)
            .setContentIntent(pi)
            .build()
        nm.notify(id, notif)
    }
}

class WearStopRingReceiver : BroadcastReceiver() {
    override fun onReceive(context: Context, intent: Intent?) {
        WearFindRinger.stop(context)
    }
}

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

        val cmdId = data["cmd_id"] ?: System.currentTimeMillis().toString()

        when (action) {
            "find_ping" -> {
                WearFindRinger.startRinging(applicationContext, sourceName)
            }
            "haptic_nudge" -> {
                WatchConstellationRepository.getInstance(applicationContext).handleIncomingNudge(sourceName, cmdId)
                val title = data["title"] ?: "Nudge · $sourceName"
                val body = data["body"] ?: "Ping"
                WearFindRinger.postAlertNotification(
                    appCtx = applicationContext,
                    id = (System.currentTimeMillis() % 100_000).toInt(),
                    title = title,
                    body = body
                )
            }
            "screen_director" -> {
                val mod = data["module"].orEmpty()
                if (mod.isNotEmpty()) {
                    WatchConstellationRepository.getInstance(applicationContext).applyRemoteScreenDirector(mod, sourceName, cmdId)
                    val page = WatchConstellationRepository.mapWatchModuleToPage(mod) ?: -1
                    WearFindRinger.postAlertNotification(
                        appCtx = applicationContext,
                        id = 8800 + (page.coerceAtLeast(0)),
                        title = "Open ${mod.replaceFirstChar { it.uppercase() }}",
                        body = "$sourceName → ${mod.replaceFirstChar { it.uppercase() }}",
                        targetPage = page
                    )
                }
            }
            "wake_drop" -> {
                val sourceKey = data["source_device_key"] ?: "remote"
                val dropId = data["drop_id"] ?: cmdId
                val dropType = data["drop_type"] ?: "quick_note"
                val title = data["title"] ?: "Orbit Constellation"
                val body = data["text"] ?: data["body"] ?: "Activity from $sourceName"
                WatchConstellationRepository.getInstance(applicationContext).handleIncomingPushDrop(
                    dropId = dropId,
                    sourceDeviceKey = sourceKey,
                    sourceDeviceName = sourceName,
                    dropType = dropType,
                    title = data["title"],
                    body = body,
                    url = data["url"]
                )
                WearFindRinger.postAlertNotification(
                    appCtx = applicationContext,
                    id = (System.currentTimeMillis() % 100_000).toInt(),
                    title = title,
                    body = body
                )
            }
            "battery_guardian" -> {
                val title = data["title"] ?: "Orbit Constellation"
                val body = data["body"] ?: "Activity from $sourceName"
                WearFindRinger.postAlertNotification(
                    appCtx = applicationContext,
                    id = (System.currentTimeMillis() % 100_000).toInt(),
                    title = title,
                    body = body
                )
            }
            "positron_approval_needed" -> {
                val missionId = data["mission_id"].orEmpty()
                val requestId = data["request_id"].orEmpty()
                val project = data["project_slug"] ?: "Positron"
                val title = data["title"] ?: "Approve · $project"
                val body = data["command_preview"]?.takeIf { it.isNotBlank() }
                    ?: data["body"] ?: "Tap to review action"
                postPositronApprovalNotification(applicationContext, missionId, requestId, title, body)
            }
            "positron_mission_done" -> {
                val title = data["title"] ?: "Positron Done"
                val body = data["body"] ?: "Mission finished"
                WearFindRinger.postAlertNotification(
                    appCtx = applicationContext,
                    id = (System.currentTimeMillis() % 100_000).toInt(),
                    title = title,
                    body = body,
                    targetPage = 7
                )
            }
        }
    }

    private fun postPositronApprovalNotification(
        appCtx: Context,
        missionId: String,
        requestId: String,
        title: String,
        body: String
    ) {
        val nm = appCtx.getSystemService(Context.NOTIFICATION_SERVICE) as? NotificationManager ?: return
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O && nm.getNotificationChannel(CHANNEL_POSITRON) == null) {
            nm.createNotificationChannel(
                NotificationChannel(CHANNEL_POSITRON, "Positron Approvals", NotificationManager.IMPORTANCE_HIGH)
            )
        }
        val notifId = (missionId.hashCode() and 0x7FFF) + 9300
        val openIntent = Intent(appCtx, MainActivity::class.java).apply {
            flags = Intent.FLAG_ACTIVITY_NEW_TASK or Intent.FLAG_ACTIVITY_SINGLE_TOP
            putExtra("page", 7)
        }
        val openPi = PendingIntent.getActivity(
            appCtx, notifId, openIntent, PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE
        )
        val approvePi = PendingIntent.getBroadcast(
            appCtx,
            notifId + 1,
            Intent(appCtx, WearPositronApprovalReceiver::class.java).apply {
                action = ACTION_WEAR_POSITRON_APPROVE
                putExtra("mission_id", missionId)
                putExtra("request_id", requestId)
                putExtra("notif_id", notifId)
                putExtra("approved", true)
            },
            PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE
        )
        val denyPi = PendingIntent.getBroadcast(
            appCtx,
            notifId + 2,
            Intent(appCtx, WearPositronApprovalReceiver::class.java).apply {
                action = ACTION_WEAR_POSITRON_DENY
                putExtra("mission_id", missionId)
                putExtra("request_id", requestId)
                putExtra("notif_id", notifId)
                putExtra("approved", false)
            },
            PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE
        )
        val notif = NotificationCompat.Builder(appCtx, CHANNEL_POSITRON)
            .setSmallIcon(android.R.drawable.ic_dialog_alert)
            .setContentTitle(title)
            .setContentText(body)
            .setPriority(NotificationCompat.PRIORITY_HIGH)
            .setAutoCancel(true)
            .setContentIntent(openPi)
            .addAction(android.R.drawable.checkbox_on_background, "Approve", approvePi)
            .addAction(android.R.drawable.ic_menu_close_clear_cancel, "Deny", denyPi)
            .build()
        nm.notify(notifId, notif)
    }

    companion object {
        const val CHANNEL_POSITRON = "wear_positron_alerts"
        const val ACTION_WEAR_POSITRON_APPROVE = "com.intellidream.daily.wearos.ACTION_POSITRON_APPROVE"
        const val ACTION_WEAR_POSITRON_DENY = "com.intellidream.daily.wearos.ACTION_POSITRON_DENY"
    }
}

class WearPositronApprovalReceiver : BroadcastReceiver() {
    override fun onReceive(context: Context, intent: Intent?) {
        val missionId = intent?.getStringExtra("mission_id").orEmpty()
        val requestId = intent?.getStringExtra("request_id").orEmpty()
        val approved = intent?.getBooleanExtra("approved", false) ?: false
        val notifId = intent?.getIntExtra("notif_id", -1) ?: -1
        if (missionId.isBlank() || requestId.isBlank()) return

        val pending = goAsync()
        CoroutineScope(SupervisorJob() + Dispatchers.IO).launch {
            try {
                WatchPositronRepository.getInstance(context).respondToApproval(missionId, requestId, approved)
                if (notifId >= 0) {
                    val nm = context.getSystemService(Context.NOTIFICATION_SERVICE) as? NotificationManager
                    nm?.cancel(notifId)
                }
            } catch (_: Exception) {
            } finally {
                pending.finish()
            }
        }
    }
}
