package com.intellidream.daily.presentation

import android.app.Activity
import android.app.Application
import android.content.ComponentName
import android.content.Context
import android.content.pm.PackageManager
import android.os.Bundle
import com.intellidream.daily.model.AppUiSkin

/**
 * Safely switches the Android launcher icon across three `<activity-alias>` components
 * (`LauncherOrbit`, `LauncherLcarsClassic`, `LauncherLcarsPicard`) when the user opts in
 * to **Dynamic Launcher Icon (Beta)** (default OFF).
 *
 * Switches are queued and applied strictly when the app moves to background
 * (`startedActivityCount == 0` and not rotating) with `DONT_KILL_APP`.
 * Target alias is always enabled BEFORE other aliases are disabled so the app
 * never disappears from the launcher.
 */
object LauncherIconManager {
    private const val ALIAS_ORBIT = "com.intellidream.daily.LauncherOrbit"
    private const val ALIAS_CLASSIC = "com.intellidream.daily.LauncherLcarsClassic"
    private const val ALIAS_PICARD = "com.intellidream.daily.LauncherLcarsPicard"

    private val ALL_ALIASES = listOf(ALIAS_ORBIT, ALIAS_CLASSIC, ALIAS_PICARD)

    @Volatile
    private var pendingTargetAlias: String? = null

    @Volatile
    private var startedActivityCount = 0

    @Volatile
    private var registered = false

    fun targetAliasFor(skin: AppUiSkin, dynamicEnabled: Boolean): String {
        if (!dynamicEnabled) return ALIAS_ORBIT
        return when (skin) {
            AppUiSkin.LiquidGlass -> ALIAS_ORBIT
            AppUiSkin.LcarsClassic -> ALIAS_CLASSIC
            AppUiSkin.LcarsPicard -> ALIAS_PICARD
        }
    }

    fun registerLifecycleObserver(application: Application) {
        if (registered) return
        registered = true
        application.registerActivityLifecycleCallbacks(object : Application.ActivityLifecycleCallbacks {
            override fun onActivityCreated(activity: Activity, savedInstanceState: Bundle?) {}

            override fun onActivityStarted(activity: Activity) {
                startedActivityCount += 1
            }

            override fun onActivityResumed(activity: Activity) {}
            override fun onActivityPaused(activity: Activity) {}

            override fun onActivityStopped(activity: Activity) {
                startedActivityCount = (startedActivityCount - 1).coerceAtLeast(0)
                if (startedActivityCount == 0 && !activity.isChangingConfigurations) {
                    applyPendingIfNeeded(activity.applicationContext)
                }
            }

            override fun onActivitySaveInstanceState(activity: Activity, outState: Bundle) {}
            override fun onActivityDestroyed(activity: Activity) {}
        })
    }

    fun scheduleSync(context: Context, skin: AppUiSkin, dynamicEnabled: Boolean) {
        val target = targetAliasFor(skin, dynamicEnabled)
        pendingTargetAlias = target
        if (startedActivityCount == 0) {
            applyPendingIfNeeded(context.applicationContext)
        }
    }

    private fun applyPendingIfNeeded(context: Context) {
        val target = pendingTargetAlias ?: return
        pendingTargetAlias = null

        val pm = context.packageManager
        val pkg = context.packageName
        val targetComponent = ComponentName(pkg, target)

        val alreadyMatches = ALL_ALIASES.all { alias ->
            val state = pm.getComponentEnabledSetting(ComponentName(pkg, alias))
            if (alias == target) {
                state == PackageManager.COMPONENT_ENABLED_STATE_ENABLED ||
                    (state == PackageManager.COMPONENT_ENABLED_STATE_DEFAULT && alias == ALIAS_ORBIT)
            } else {
                state == PackageManager.COMPONENT_ENABLED_STATE_DISABLED ||
                    (state == PackageManager.COMPONENT_ENABLED_STATE_DEFAULT && alias != ALIAS_ORBIT)
            }
        }
        if (alreadyMatches) return

        try {
            // 1. Enable target first so the launcher always has a valid entry point
            pm.setComponentEnabledSetting(
                targetComponent,
                PackageManager.COMPONENT_ENABLED_STATE_ENABLED,
                PackageManager.DONT_KILL_APP
            )
            // 2. Disable all other aliases
            for (alias in ALL_ALIASES) {
                if (alias != target) {
                    pm.setComponentEnabledSetting(
                        ComponentName(pkg, alias),
                        PackageManager.COMPONENT_ENABLED_STATE_DISABLED,
                        PackageManager.DONT_KILL_APP
                    )
                }
            }
        } catch (_: Exception) {
            // Defensive: OEM launchers may restrict rapid component toggling.
        }
    }
}
