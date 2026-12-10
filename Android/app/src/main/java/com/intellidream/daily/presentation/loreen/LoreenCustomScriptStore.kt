package com.intellidream.daily.presentation.loreen

import android.content.Context
import android.util.Log
import androidx.compose.ui.text.font.Font
import androidx.compose.ui.text.font.FontFamily
import androidx.glance.appwidget.updateAll
import com.intellidream.daily.R
import com.intellidream.daily.glance.DailyTagdosGlanceWidget
import com.intellidream.daily.model.LoreenCustomScriptConfig
import com.intellidream.daily.model.LoreenPoint
import com.intellidream.daily.model.LoreenStrokeRecognizer
import com.intellidream.daily.model.LoreenStrokeSmoother
import com.intellidream.daily.model.LoreenStrokeWeight
import com.intellidream.daily.model.LoreenTtfPatcher
import com.intellidream.daily.network.SupabaseClientManager
import io.github.jan.supabase.auth.auth
import io.github.jan.supabase.postgrest.postgrest
import io.github.jan.supabase.postgrest.query.Columns
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.sync.withLock
import kotlinx.coroutines.withContext
import kotlinx.serialization.SerialName
import kotlinx.serialization.Serializable
import kotlinx.serialization.json.Json
import java.io.File
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale
import java.util.TimeZone

/**
 * Offline-first manager for the user's custom Loreen Glyph Studio alphabet on Android.
 * - Compiles deterministic patched `.ttf` fonts locally on `Dispatchers.Default` in ~2–5ms.
 * - Keeps active `.ttf` inside `filesDir/loreen_fonts/` for instant main-app & Glance widget rendering.
 * - Syncs compact JSONB polyline deltas (~2–4 KB) with Supabase (`public.user_loreen_scripts`)
 *   via a 45-byte `version` check throttled to 15-minute intervals (~0 Egress).
 */
object LoreenCustomScriptStore {
    private const val TAG = "LoreenCustomScript"
    private const val PREFS_NAME = "loreen_custom_script_prefs"
    private const val KEY_CONFIG_JSON = "config_json_v1"
    private const val KEY_LAST_SYNC_MS = "last_sync_check_ms_v1"
    private const val KEY_ACTIVE_FILENAME = "active_font_filename_v1"
    private const val FONTS_DIR = "loreen_fonts"
    private const val MIN_SYNC_INTERVAL_MS = 15L * 60L * 1000L

    @Serializable
    private data class StoredScriptPayload(
        val isActive: Boolean = false,
        val scriptName: String = "My Script",
        val version: Int = 1,
        val strokeWidth: Int = LoreenStrokeWeight.REGULAR.halfStroke,
        val overrides: Map<String, List<List<List<Int>>>> = emptyMap(),
        val updatedAtEpochMs: Long = System.currentTimeMillis()
    )

    @Serializable
    private data class RemoteScriptMeta(
        val version: Int,
        @SerialName("is_active") val isActive: Boolean,
        @SerialName("updated_at") val updatedAt: String? = null
    )

    @Serializable
    private data class RemoteScriptRow(
        @SerialName("user_id") val userId: String,
        @SerialName("is_active") val isActive: Boolean,
        @SerialName("script_name") val scriptName: String,
        val version: Int,
        @SerialName("stroke_width") val strokeWidth: Int,
        @SerialName("overrides_json") val overridesJson: Map<String, List<List<List<Int>>>> = emptyMap(),
        @SerialName("updated_at") val updatedAt: String
    )

    private val json = Json {
        ignoreUnknownKeys = true
        encodeDefaults = true
    }

    private val compileMutex = Mutex()

    @Volatile
    private var appContext: Context? = null

    private val _config = MutableStateFlow(LoreenCustomScriptConfig())
    val config: StateFlow<LoreenCustomScriptConfig> = _config.asStateFlow()

    private val _activeFontFamily = MutableStateFlow(LoreenFontFamily)
    val activeFontFamily: StateFlow<FontFamily> = _activeFontFamily.asStateFlow()

    private val _activeFontName = MutableStateFlow("Loreen-Regular")
    val activeFontName: StateFlow<String> = _activeFontName.asStateFlow()

    private val _isCompiling = MutableStateFlow(false)
    val isCompiling: StateFlow<Boolean> = _isCompiling.asStateFlow()

    private val _isSyncing = MutableStateFlow(false)
    val isSyncing: StateFlow<Boolean> = _isSyncing.asStateFlow()

    private val _lastSyncError = MutableStateFlow<String?>(null)
    val lastSyncError: StateFlow<String?> = _lastSyncError.asStateFlow()

    fun initialize(context: Context) {
        val ctx = context.applicationContext
        appContext = ctx
        val loaded = loadLocalConfig(ctx)
        _config.value = loaded
        applyRecognizerOverrides(loaded)

        if (loaded.isActive && loaded.hasCustomGlyphs) {
            val cached = fontFile(ctx, loaded.version)
            if (cached.exists() && cached.length() > 1024L) {
                activateFontFile(ctx, cached, loaded.version)
            } else {
                // Fallback safely until async compilation completes
                activateDefaultFont(ctx)
            }
        } else {
            activateDefaultFont(ctx)
        }
    }

    /** Fast local-disk lookup for `DailyTagdosGlanceWidget` (zero network latency). */
    fun getActiveCustomFontFile(context: Context): File? {
        val ctx = context.applicationContext
        val prefs = ctx.getSharedPreferences(PREFS_NAME, Context.MODE_PRIVATE)
        val filename = prefs.getString(KEY_ACTIVE_FILENAME, null) ?: return null
        if (filename.isBlank()) return null
        val file = File(File(ctx.filesDir, FONTS_DIR), filename)
        return if (file.exists() && file.length() > 1024L) file else null
    }

    suspend fun ensureInitializedAndCompiled() {
        val ctx = appContext ?: return
        val current = _config.value
        if (current.isActive && current.hasCustomGlyphs) {
            val cached = fontFile(ctx, current.version)
            if (!cached.exists() || cached.length() <= 1024L) {
                recompileAndActivate(ctx, current)
            }
        }
    }

    suspend fun saveGlyph(letter: Char, rawStrokes: List<List<LoreenPoint>>) {
        val upper = letter.uppercaseChar()
        if (upper !in 'A'..'Z') return

        val cleaned = LoreenStrokeSmoother.clean(rawStrokes)
        if (cleaned.isEmpty()) {
            resetGlyph(upper)
            return
        }

        val current = _config.value
        val nextOverrides = LinkedHashMap(current.overrides)
        nextOverrides[upper.toString()] = cleaned
        val next = current.copy(
            isActive = true,
            version = current.version + 1,
            overrides = nextOverrides,
            updatedAtEpochMs = System.currentTimeMillis()
        )
        commitConfigAndCompile(next, pushRemote = true)
    }

    suspend fun resetGlyph(letter: Char) {
        val key = letter.uppercaseChar().toString()
        val current = _config.value
        if (!current.overrides.containsKey(key)) return

        val nextOverrides = LinkedHashMap(current.overrides)
        nextOverrides.remove(key)
        val next = current.copy(
            isActive = if (nextOverrides.isEmpty()) false else current.isActive,
            version = current.version + 1,
            overrides = nextOverrides,
            updatedAtEpochMs = System.currentTimeMillis()
        )
        commitConfigAndCompile(next, pushRemote = true)
    }

    suspend fun setCustomActive(active: Boolean) {
        val current = _config.value
        val targetActive = active && current.hasCustomGlyphs
        if (current.isActive == targetActive) return

        val next = current.copy(
            isActive = targetActive,
            updatedAtEpochMs = System.currentTimeMillis()
        )
        commitConfigAndCompile(next, pushRemote = true)
    }

    suspend fun setStrokeWeight(weight: LoreenStrokeWeight) {
        val current = _config.value
        if (current.strokeWidth == weight.halfStroke) return

        val next = current.copy(
            strokeWidth = weight.halfStroke,
            version = current.version + 1,
            updatedAtEpochMs = System.currentTimeMillis()
        )
        commitConfigAndCompile(next, pushRemote = true)
    }

    suspend fun resetAllToDefaults() {
        val current = _config.value
        if (!current.hasCustomGlyphs && !current.isActive) return

        val next = current.copy(
            isActive = false,
            version = current.version + 1,
            overrides = emptyMap(),
            updatedAtEpochMs = System.currentTimeMillis()
        )
        commitConfigAndCompile(next, pushRemote = true)
    }

    suspend fun syncIfNeeded(force: Boolean = false) {
        val ctx = appContext ?: return
        ensureInitializedAndCompiled()

        val prefs = ctx.getSharedPreferences(PREFS_NAME, Context.MODE_PRIVATE)
        if (!force) {
            val lastCheck = prefs.getLong(KEY_LAST_SYNC_MS, 0L)
            if (lastCheck > 0L && (System.currentTimeMillis() - lastCheck) < MIN_SYNC_INTERVAL_MS) {
                return
            }
        }

        val userId = effectiveUserId(ctx) ?: return
        _isSyncing.value = true
        _lastSyncError.value = null
        prefs.edit().putLong(KEY_LAST_SYNC_MS, System.currentTimeMillis()).apply()

        try {
            val metaRows = withContext(Dispatchers.IO) {
                SupabaseClientManager.client.postgrest["user_loreen_scripts"]
                    .select(Columns.list("version", "is_active", "updated_at")) {
                        filter { eq("user_id", userId) }
                        limit(1)
                    }
                    .decodeList<RemoteScriptMeta>()
            }

            val meta = metaRows.firstOrNull()
            val local = _config.value
            if (meta != null) {
                if (meta.version > local.version) {
                    val fullRows = withContext(Dispatchers.IO) {
                        SupabaseClientManager.client.postgrest["user_loreen_scripts"]
                            .select(
                                Columns.list(
                                    "user_id",
                                    "is_active",
                                    "script_name",
                                    "version",
                                    "stroke_width",
                                    "overrides_json",
                                    "updated_at"
                                )
                            ) {
                                filter { eq("user_id", userId) }
                                limit(1)
                            }
                            .decodeList<RemoteScriptRow>()
                    }
                    fullRows.firstOrNull()?.let { remote ->
                        val expanded = LoreenCustomScriptConfig.expandCompactOverrides(remote.overridesJson)
                        val pulled = LoreenCustomScriptConfig(
                            isActive = remote.isActive && expanded.isNotEmpty(),
                            scriptName = remote.scriptName.ifBlank { "My Script" },
                            version = remote.version,
                            strokeWidth = remote.strokeWidth,
                            overrides = expanded,
                            updatedAtEpochMs = parseIso8601(remote.updatedAt) ?: System.currentTimeMillis()
                        )
                        commitConfigAndCompile(pulled, pushRemote = false)
                    }
                } else if (meta.version == local.version && meta.isActive != local.isActive) {
                    val toggled = local.copy(
                        isActive = meta.isActive && local.hasCustomGlyphs,
                        updatedAtEpochMs = parseIso8601(meta.updatedAt) ?: System.currentTimeMillis()
                    )
                    commitConfigAndCompile(toggled, pushRemote = false)
                } else if (local.version > meta.version) {
                    pushConfigToSupabase(ctx, local)
                }
            } else if (local.hasCustomGlyphs) {
                pushConfigToSupabase(ctx, local)
            }
        } catch (e: Exception) {
            Log.d(TAG, "syncIfNeeded skipped/offline: ${e.message}")
            _lastSyncError.value = e.message
        } finally {
            _isSyncing.value = false
        }
    }

    private suspend fun commitConfigAndCompile(next: LoreenCustomScriptConfig, pushRemote: Boolean) {
        val ctx = appContext ?: return
        _config.value = next
        persistLocalConfig(ctx, next)
        applyRecognizerOverrides(next)

        if (next.isActive && next.hasCustomGlyphs) {
            recompileAndActivate(ctx, next)
        } else {
            activateDefaultFont(ctx)
        }

        runCatching { DailyTagdosGlanceWidget().updateAll(ctx) }

        if (pushRemote) {
            pushConfigToSupabase(ctx, next)
        }
    }

    private suspend fun recompileAndActivate(ctx: Context, targetConfig: LoreenCustomScriptConfig) {
        compileMutex.withLock {
            _isCompiling.value = true
            try {
                val version = targetConfig.version
                val outFile = fontFile(ctx, version)
                val compiledOk = withContext(Dispatchers.Default) {
                    runCatching {
                        val baseBytes = ctx.resources.openRawResource(R.font.loreen_regular).use { it.readBytes() }
                        val psName = postScriptName(version)
                        val bytes = LoreenTtfPatcher.buildCustomFont(
                            baseFontBytes = baseBytes,
                            overrides = targetConfig.overrides,
                            halfStroke = targetConfig.effectiveWeight.halfStroke.toDouble(),
                            familyAndPostScriptName = psName,
                            versionNumber = version
                        )
                        outFile.parentFile?.mkdirs()
                        val tmp = File(outFile.parentFile, "${outFile.name}.tmp")
                        tmp.writeBytes(bytes)
                        if (outFile.exists()) outFile.delete()
                        tmp.renameTo(outFile)
                        pruneOldFonts(outFile.parentFile, version)
                        true
                    }.getOrElse {
                        Log.w(TAG, "Failed to compile custom TTF: ${it.message}")
                        false
                    }
                }

                if (compiledOk && _config.value.version == version && _config.value.isActive) {
                    activateFontFile(ctx, outFile, version)
                }
            } finally {
                _isCompiling.value = false
            }
        }
    }

    private fun activateFontFile(ctx: Context, file: File, version: Int) {
        _activeFontFamily.value = FontFamily(Font(file))
        _activeFontName.value = postScriptName(version)
        ctx.getSharedPreferences(PREFS_NAME, Context.MODE_PRIVATE)
            .edit()
            .putString(KEY_ACTIVE_FILENAME, file.name)
            .apply()
    }

    private fun activateDefaultFont(ctx: Context) {
        _activeFontFamily.value = LoreenFontFamily
        _activeFontName.value = "Loreen-Regular"
        ctx.getSharedPreferences(PREFS_NAME, Context.MODE_PRIVATE)
            .edit()
            .remove(KEY_ACTIVE_FILENAME)
            .apply()
    }

    private fun applyRecognizerOverrides(target: LoreenCustomScriptConfig) {
        if (target.isActive && target.hasCustomGlyphs) {
            LoreenStrokeRecognizer.setCustomOverrides(target.strokesForCharacterOverrides())
        } else {
            LoreenStrokeRecognizer.setCustomOverrides(emptyMap())
        }
    }

    private fun loadLocalConfig(ctx: Context): LoreenCustomScriptConfig {
        val prefs = ctx.getSharedPreferences(PREFS_NAME, Context.MODE_PRIVATE)
        val raw = prefs.getString(KEY_CONFIG_JSON, null) ?: return LoreenCustomScriptConfig()
        return runCatching {
            val payload = json.decodeFromString<StoredScriptPayload>(raw)
            LoreenCustomScriptConfig(
                isActive = payload.isActive,
                scriptName = payload.scriptName,
                version = payload.version,
                strokeWidth = payload.strokeWidth,
                overrides = LoreenCustomScriptConfig.expandCompactOverrides(payload.overrides),
                updatedAtEpochMs = payload.updatedAtEpochMs
            )
        }.getOrElse { LoreenCustomScriptConfig() }
    }

    private fun persistLocalConfig(ctx: Context, target: LoreenCustomScriptConfig) {
        val payload = StoredScriptPayload(
            isActive = target.isActive,
            scriptName = target.scriptName,
            version = target.version,
            strokeWidth = target.strokeWidth,
            overrides = target.compactOverridesPayload(),
            updatedAtEpochMs = target.updatedAtEpochMs
        )
        runCatching {
            val encoded = json.encodeToString(StoredScriptPayload.serializer(), payload)
            ctx.getSharedPreferences(PREFS_NAME, Context.MODE_PRIVATE)
                .edit()
                .putString(KEY_CONFIG_JSON, encoded)
                .apply()
        }
    }

    private suspend fun pushConfigToSupabase(ctx: Context, target: LoreenCustomScriptConfig) {
        val userId = effectiveUserId(ctx) ?: return
        val row = RemoteScriptRow(
            userId = userId,
            isActive = target.isActive,
            scriptName = target.scriptName,
            version = target.version,
            strokeWidth = target.strokeWidth,
            overridesJson = target.compactOverridesPayload(),
            updatedAt = iso8601(target.updatedAtEpochMs)
        )
        try {
            withContext(Dispatchers.IO) {
                SupabaseClientManager.client.postgrest["user_loreen_scripts"].upsert(row) {
                    onConflict = "user_id"
                }
            }
            ctx.getSharedPreferences(PREFS_NAME, Context.MODE_PRIVATE)
                .edit()
                .putLong(KEY_LAST_SYNC_MS, System.currentTimeMillis())
                .apply()
        } catch (e: Exception) {
            Log.d(TAG, "pushConfigToSupabase deferred/offline: ${e.message}")
            _lastSyncError.value = e.message
        }
    }

    private fun effectiveUserId(ctx: Context): String? {
        val authUid = runCatching { SupabaseClientManager.client.auth.currentUserOrNull()?.id }.getOrNull()
        if (!authUid.isNullOrBlank() && authUid != "guest") {
            return authUid.lowercase(Locale.US)
        }
        val stored = ctx.getSharedPreferences("dayone_prefs", Context.MODE_PRIVATE)
            .getString("supabase_user_id", null)
        return if (!stored.isNullOrBlank() && stored != "guest") stored.lowercase(Locale.US) else null
    }

    private fun postScriptName(version: Int): String = "LoreenCustom-v$version"

    private fun fontFile(ctx: Context, version: Int): File =
        File(File(ctx.filesDir, FONTS_DIR), "LoreenCustom-v$version.ttf")

    private fun pruneOldFonts(dir: File?, keepVersion: Int) {
        val files = dir?.listFiles() ?: return
        val keepCurrent = "LoreenCustom-v$keepVersion.ttf"
        val keepPrev = "LoreenCustom-v${maxOf(0, keepVersion - 1)}.ttf"
        for (f in files) {
            if (f.name.startsWith("LoreenCustom-v") && f.name != keepCurrent && f.name != keepPrev) {
                runCatching { f.delete() }
            }
        }
    }

    private fun iso8601(epochMs: Long): String {
        val fmt = SimpleDateFormat("yyyy-MM-dd'T'HH:mm:ss.SSS'Z'", Locale.US).apply {
            timeZone = TimeZone.getTimeZone("UTC")
        }
        return fmt.format(Date(epochMs))
    }

    private fun parseIso8601(raw: String?): Long? {
        if (raw.isNullOrBlank()) return null
        val normalized = raw.replace("Z", "").substringBefore("+")
        val patterns = listOf("yyyy-MM-dd'T'HH:mm:ss.SSS", "yyyy-MM-dd'T'HH:mm:ss")
        for (p in patterns) {
            try {
                val fmt = SimpleDateFormat(p, Locale.US).apply {
                    timeZone = TimeZone.getTimeZone("UTC")
                }
                return fmt.parse(normalized)?.time
            } catch (_: Exception) {
            }
        }
        return null
    }
}
