package com.intellidream.daily.presentation.constellation

import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.os.BatteryManager
import android.os.Build
import android.os.VibrationEffect
import android.os.Vibrator
import android.os.VibratorManager
import com.google.firebase.messaging.FirebaseMessaging
import com.intellidream.daily.database.PrismRepository
import com.intellidream.daily.database.SettingsRepository
import com.intellidream.daily.model.OrbitActivityState
import com.intellidream.daily.model.OrbitBatteryState
import com.intellidream.daily.model.OrbitDeviceFormFactor
import com.intellidream.daily.model.OrbitHandoffContext
import com.intellidream.daily.network.OrbitConstellationService
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.delay
import kotlinx.coroutines.isActive
import kotlinx.coroutines.launch

class AndroidPresenceMonitor(
    private val context: Context,
    private val constellationService: OrbitConstellationService,
    private val settingsRepository: SettingsRepository,
    private val prismRepository: PrismRepository
) {
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.IO)
    private var isConfigured = false
    private var breathingJob: Job? = null

    fun configureIfNeeded(isFoldable: Boolean = false) {
        if (isConfigured) return
        isConfigured = true

        val modelName = Build.MODEL?.takeIf { it.isNotBlank() } ?: "Android"
        val brand = Build.MANUFACTURER?.takeIf { it.isNotBlank() }?.replaceFirstChar { it.uppercase() } ?: ""
        val displayName = if (brand.isNotEmpty() && !modelName.startsWith(brand, ignoreCase = true)) {
            "$brand $modelName"
        } else {
            modelName
        }

        constellationService.configure(
            displayName = displayName,
            formFactor = if (isFoldable) OrbitDeviceFormFactor.FOLDABLE else OrbitDeviceFormFactor.PHONE
        )

        constellationService.onLoreenVeilCommand = { enabled ->
            val current = settingsRepository.getLatest()
            if (current.loreenVeilUnlocked) {
                settingsRepository.updateSettings { it.copy(loreenVeilEnabled = enabled) }
                true
            } else {
                false
            }
        }

        constellationService.onFindPingReceived = { alert ->
            OrbitFindRinger.startRinging(context, alert.sourceDeviceName)
        }
        constellationService.onFindRingStopped = {
            OrbitFindRinger.stop(context)
        }
        constellationService.onVolumeCommand = { level, delta, muted ->
            OrbitSystemRemoteController.handleVolume(context, level, delta, muted)
        }
        constellationService.onReadVolumeState = {
            OrbitSystemRemoteController.readCurrentVolumeAndMute(context)
        }
        constellationService.onReadNowPlaying = {
            OrbitSystemRemoteController.readCurrentNowPlaying(context)
        }
        constellationService.onMediaCommand = { op ->
            OrbitSystemRemoteController.handleMedia(context, op)
        }
        constellationService.onTorchCommand = { mode ->
            OrbitSystemRemoteController.handleTorch(context, mode)
        }
        constellationService.onReadTorchState = {
            OrbitSystemRemoteController.readTorchOn()
        }
        constellationService.onHapticNudgeCommand = { _, _ ->
            OrbitSystemRemoteController.handleHapticNudge(context)
        }
        constellationService.onDropNotification = { drop ->
            OrbitFindRinger.postGuardianAlert(context, drop.notificationTitle, drop.notificationBody)
        }

        scope.launch {
            constellationService.activeBreathingSession.collect { session ->
                breathingJob?.cancel()
                breathingJob = null
                if (session != null) {
                    val cycles = (session.durationSec.coerceAtLeast(16)) / 16
                    breathingJob = scope.launch {
                        val vibrator = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) {
                            (context.getSystemService(Context.VIBRATOR_MANAGER_SERVICE) as? VibratorManager)?.defaultVibrator
                        } else {
                            @Suppress("DEPRECATION")
                            context.getSystemService(Context.VIBRATOR_SERVICE) as? Vibrator
                        }
                        repeat(cycles.coerceAtLeast(1)) {
                            if (!isActive) return@launch
                            vibrator?.vibrate(VibrationEffect.createOneShot(180, 140))
                            delay(4000L)
                            if (!isActive) return@launch
                            vibrator?.vibrate(VibrationEffect.createOneShot(60, 80))
                            delay(4000L)
                            if (!isActive) return@launch
                            vibrator?.vibrate(VibrationEffect.createOneShot(260, 190))
                            delay(4000L)
                            if (!isActive) return@launch
                            vibrator?.vibrate(VibrationEffect.createOneShot(60, 80))
                            delay(4000L)
                        }
                    }
                }
            }
        }

        runCatching {
            FirebaseMessaging.getInstance().token.addOnSuccessListener { token ->
                if (!token.isNullOrBlank()) {
                    scope.launch { constellationService.registerPushToken(token) }
                }
            }
        }
    }

    fun onForegroundStarted(isFoldable: Boolean = false) {
        configureIfNeeded(isFoldable)
        scope.launch {
            constellationService.start()
            refreshTelemetry(interaction = true)
        }
    }

    fun onBackgroundStopped() {
        constellationService.updateLocalState(
            state = OrbitActivityState.BACKGROUND,
            interactionOccurred = false
        )
        scope.launch {
            constellationService.stop()
        }
    }

    fun refreshTelemetry(interaction: Boolean = false, activeModule: String? = null) {
        val (pct, batState) = readBattery()
        val tab = prismRepository.activeTab()
        val handoff = if (tab != null && !tab.isPrivate && tab.url.isNotBlank() && tab.url != "about:blank") {
            OrbitHandoffContext(
                type = "prism_tab",
                title = tab.title.ifBlank { tab.domain },
                url = tab.url
            )
        } else {
            null
        }
        val veilActive = settingsRepository.settings.value.isLoreenVeilActiveForTagdos
        val (volPct, volMuted) = OrbitSystemRemoteController.readCurrentVolumeAndMute(context)

        constellationService.updateLocalState(
            state = OrbitActivityState.ACTIVE,
            batteryPct = pct,
            batteryState = batState,
            activeModule = activeModule,
            handoff = handoff,
            clearHandoff = handoff == null,
            nowPlaying = OrbitSystemRemoteController.readCurrentNowPlaying(context),
            updateNowPlaying = true,
            loreenVeil = veilActive,
            volumePct = volPct,
            isMuted = volMuted,
            torchOn = OrbitSystemRemoteController.readTorchOn(),
            interactionOccurred = interaction
        )
        scope.launch {
            constellationService.evaluateAndDispatchBatteryGuardian(pct, batState)
        }
    }

    private fun readBattery(): Pair<Int?, OrbitBatteryState> {
        val intent = context.registerReceiver(null, IntentFilter(Intent.ACTION_BATTERY_CHANGED))
            ?: return Pair(null, OrbitBatteryState.UNKNOWN)
        val level = intent.getIntExtra(BatteryManager.EXTRA_LEVEL, -1)
        val scale = intent.getIntExtra(BatteryManager.EXTRA_SCALE, -1)
        val pct = if (level >= 0 && scale > 0) ((level * 100f) / scale).toInt() else null
        val status = intent.getIntExtra(BatteryManager.EXTRA_STATUS, -1)
        val batState = when (status) {
            BatteryManager.BATTERY_STATUS_CHARGING -> OrbitBatteryState.CHARGING
            BatteryManager.BATTERY_STATUS_FULL -> OrbitBatteryState.FULL
            BatteryManager.BATTERY_STATUS_DISCHARGING,
            BatteryManager.BATTERY_STATUS_NOT_CHARGING -> OrbitBatteryState.UNPLUGGED
            else -> OrbitBatteryState.UNKNOWN
        }
        return Pair(pct, batState)
    }
}
