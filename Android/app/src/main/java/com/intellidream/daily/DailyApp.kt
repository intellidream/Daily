package com.intellidream.daily

import android.app.Application
import com.intellidream.daily.database.SettingsRepository
import com.intellidream.daily.database.WeatherCacheRepository
import com.intellidream.daily.network.AuthRepository
import com.intellidream.daily.network.WeatherRepository
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.flow.firstOrNull
import kotlinx.coroutines.launch

class DailyApp : Application() {
    lateinit var settingsRepository: SettingsRepository
        private set
    lateinit var authRepository: AuthRepository
        private set
    lateinit var weatherCacheRepository: WeatherCacheRepository
        private set
    lateinit var weatherRepository: WeatherRepository
        private set
    lateinit var dailyDatabase: com.intellidream.daily.database.DailyDatabase
        private set
    lateinit var habitsRepository: com.intellidream.daily.database.HabitsRepository
        private set
    lateinit var habitRemoteService: com.intellidream.daily.network.HabitRemoteService
        private set
    lateinit var healthRepository: com.intellidream.daily.health.HealthDataRepository
        private set
    lateinit var smartLedgerRepository: com.intellidream.daily.database.SmartLedgerRepository
        private set
    lateinit var financeDataRepository: com.intellidream.daily.database.FinanceDataRepository
        private set
    lateinit var financeRemoteService: com.intellidream.daily.network.FinanceRemoteService
        private set
    lateinit var tagdosRemoteService: com.intellidream.daily.network.TagdosRemoteService
        private set
    lateinit var tagdosRepository: com.intellidream.daily.database.TagdosRepository
        private set
    lateinit var newsRemoteService: com.intellidream.daily.network.NewsRemoteService
        private set
    lateinit var newsRepository: com.intellidream.daily.database.NewsRepository
        private set
    lateinit var smartBriefingRepository: com.intellidream.daily.briefing.SmartBriefingRepository
        private set
    lateinit var cosmosLiveRepository: com.intellidream.daily.cosmos.CosmosLiveRepository
        private set
    lateinit var cosmosCatalogRepository: com.intellidream.daily.cosmos.CosmosCatalogRepository
        private set
    lateinit var prismRemoteService: com.intellidream.daily.network.PrismRemoteService
        private set
    lateinit var prismRepository: com.intellidream.daily.database.PrismRepository
        private set
    lateinit var positronRemoteService: com.intellidream.daily.network.PositronRemoteService
        private set
    lateinit var positronRepository: com.intellidream.daily.database.PositronRepository
        private set
    lateinit var orbitConstellationService: com.intellidream.daily.network.OrbitConstellationService
        private set
    lateinit var androidPresenceMonitor: com.intellidream.daily.presentation.constellation.AndroidPresenceMonitor
        private set

    private val appScope = CoroutineScope(Dispatchers.IO)

    override fun onCreate() {
        super.onCreate()
        instance = this
        com.intellidream.daily.presentation.LauncherIconManager.registerLifecycleObserver(this)
        com.intellidream.daily.network.SupabaseClientManager.initialize(this)
        com.intellidream.daily.network.TagdosExternalTasksService.initialize(this)
        com.intellidream.daily.presentation.loreen.LoreenCustomScriptStore.initialize(this)
        settingsRepository = SettingsRepository(this)
        appScope.launch {
            com.intellidream.daily.designsystem.LcarsSoundEngine.initialize(this@DailyApp)
            com.intellidream.daily.presentation.loreen.LoreenCustomScriptStore.syncIfNeeded()
        }
        authRepository = AuthRepository(context = this)
        weatherCacheRepository = WeatherCacheRepository(this)
        weatherRepository = WeatherRepository()
        dailyDatabase = com.intellidream.daily.database.DailyDatabase.getDatabase(this)
        habitsRepository = com.intellidream.daily.database.HabitsRepository(dailyDatabase.habitLogDao(), context = this)
        habitRemoteService = com.intellidream.daily.network.HabitRemoteService()
        healthRepository = com.intellidream.daily.health.HealthDataRepository(
            context = this,
            telemetryDao = dailyDatabase.healthTelemetryDao(),
            vitalsDao = dailyDatabase.vitalMetricDao()
        )
        smartLedgerRepository = com.intellidream.daily.database.SmartLedgerRepository(dailyDatabase.smartLedgerDao())
        financeDataRepository = com.intellidream.daily.database.FinanceDataRepository()
        financeRemoteService = com.intellidream.daily.network.FinanceRemoteService()
        smartLedgerRepository.syncHandler = object : com.intellidream.daily.database.SmartLedgerSyncHandler {
            override suspend fun fetchRemoteLedger(userId: String): Pair<String, Long>? {
                val record = financeRemoteService.fetchLedger(userId) ?: return null
                val epoch = try {
                    val isoFormat = java.text.SimpleDateFormat("yyyy-MM-dd'T'HH:mm:ss", java.util.Locale.US).apply {
                        timeZone = java.util.TimeZone.getTimeZone("UTC")
                    }
                    val cleanIso = (record.updated_at ?: "").replace("Z", "").substringBefore("+")
                    isoFormat.parse(cleanIso)?.time ?: 0L
                } catch (_: Exception) {
                    0L
                }
                return Pair(record.ledger_text, epoch)
            }

            override suspend fun pushLedger(userId: String, text: String): Boolean {
                return financeRemoteService.pushLedger(text, userId)
            }
        }
        smartLedgerRepository.onLedgerChanged = {
            appScope.launch {
                com.intellidream.daily.glance.WidgetUpdateHelper.updateFinanceWidgets(this@DailyApp)
            }
        }
        habitsRepository.onHabitsChanged = { habitType ->
            appScope.launch {
                com.intellidream.daily.glance.WidgetUpdateHelper.updateHabitsWidgets(this@DailyApp, habitType)
            }
        }
        healthRepository.onHealthSummaryUpdated = {
            appScope.launch {
                com.intellidream.daily.glance.WidgetUpdateHelper.updateHealthWidgets(this@DailyApp)
            }
        }
        tagdosRemoteService = com.intellidream.daily.network.TagdosRemoteService()
        tagdosRepository = com.intellidream.daily.database.TagdosRepository(dailyDatabase.tagdosDao()).also { repo ->
            repo.syncHandler = object : com.intellidream.daily.database.TagdosSyncHandler {
                override suspend fun pullStreams(userId: String) =
                    tagdosRemoteService.pullStreams(userId)

                override suspend fun upsertStream(
                    userId: String,
                    streamNumber: Int,
                    title: String,
                    rawSyntax: String,
                    reminderTime: String?,
                    activeMemos: String,
                    attachmentsJson: String,
                    updatedAtIso: String
                ) = tagdosRemoteService.upsertStream(
                    userId = userId,
                    streamNumber = streamNumber,
                    title = title,
                    rawSyntax = rawSyntax,
                    reminderTime = reminderTime,
                    activeMemos = activeMemos,
                    attachmentsJson = attachmentsJson,
                    updatedAtIso = updatedAtIso
                )

                override suspend fun deleteStreamsOverflow(userId: String, maxStreamNumber: Int) =
                    tagdosRemoteService.deleteStreamsOverflow(userId, maxStreamNumber)

                override suspend fun pullQuickNotes(userId: String) =
                    tagdosRemoteService.pullQuickNotes(userId)

                override suspend fun upsertQuickNote(record: com.intellidream.daily.model.RemoteTagdoQuickNoteRecord) =
                    tagdosRemoteService.upsertQuickNote(record)

                override suspend fun deleteQuickNote(userId: String, noteId: String) =
                    tagdosRemoteService.deleteQuickNote(userId, noteId)
            }
            repo.onStreamsChanged = {
                com.intellidream.daily.tagdos.TagdosNotificationScheduler.rescheduleAll(this@DailyApp, repo.streams.value)
            }
            repo.onTagdosWidgetsChanged = {
                appScope.launch {
                    com.intellidream.daily.glance.WidgetUpdateHelper.updateTagdosWidgets(this@DailyApp)
                }
            }
        }
        newsRemoteService = com.intellidream.daily.network.NewsRemoteService()
        val mediumBridge = com.intellidream.daily.news.MediumWebViewBridge(this)
        val substackBridge = com.intellidream.daily.news.SubstackWebViewBridge(this)
        val newsHandler = object : com.intellidream.daily.database.NewsSyncHandler {
            override suspend fun fetchUrl(url: String): String? = newsRemoteService.fetchUrl(url)
            override suspend fun searchFeedly(query: String): List<com.intellidream.daily.model.FeedSearchResult> = newsRemoteService.searchFeedly(query)
            override suspend fun pullSubscriptions(userId: String): List<com.intellidream.daily.model.RssSubscription> = newsRemoteService.pullSubscriptions(userId)
            override suspend fun pushSubscription(subscription: com.intellidream.daily.model.RssSubscription): Boolean = newsRemoteService.pushSubscription(subscription)
            override suspend fun pullSavedArticles(userId: String): List<com.intellidream.daily.model.SavedArticle> = newsRemoteService.pullSavedArticles(userId)
            override suspend fun pushSavedArticle(article: com.intellidream.daily.model.SavedArticle): Boolean = newsRemoteService.pushSavedArticle(article)
            override suspend fun scrapeMediumReadingList(readingListUrl: String): List<com.intellidream.daily.model.NewsArticle>? = mediumBridge.scrapeReadingList(readingListUrl)
            override suspend fun extractMediumArticle(url: String, baseArticle: com.intellidream.daily.model.NewsArticle?): com.intellidream.daily.model.NewsArticle? = mediumBridge.extractArticle(url, baseArticle)
            override suspend fun scrapeSubstackInbox(): List<com.intellidream.daily.model.NewsArticle>? = substackBridge.scrapeInbox()
            override suspend fun extractSubstackArticle(url: String, baseArticle: com.intellidream.daily.model.NewsArticle?): com.intellidream.daily.model.NewsArticle? = substackBridge.extractArticle(url, baseArticle)
            override suspend fun fetchSubstackSubscriptions(handle: String?): List<com.intellidream.daily.model.FeedSearchResult> {
                val combined = mutableListOf<com.intellidream.daily.model.FeedSearchResult>()
                val seen = mutableSetOf<String>()
                fun norm(u: String) = com.intellidream.daily.database.NewsRepository.normalizeFeedUrl(u)
                for (item in substackBridge.fetchAuthenticatedSubscriptions()) {
                    if (seen.add(norm(item.url))) combined.add(item)
                }
                for (item in newsRemoteService.fetchSubstackPublicSubscriptions(handle)) {
                    if (seen.add(norm(item.url))) combined.add(item)
                }
                return combined
            }
            override fun hasAuthenticatedSubstackSession(): Boolean = substackBridge.hasAuthenticatedSession()
            override suspend fun pullOutletDeltas(watermarkIso: String) = newsRemoteService.pullOutletDeltas(watermarkIso)
            override suspend fun fetchPerspectiveCache(clusterHash: String) = newsRemoteService.fetchPerspectiveCache(clusterHash)
            override suspend fun savePerspectiveCache(comparison: com.intellidream.daily.model.PerspectiveComparison) = newsRemoteService.savePerspectiveCache(comparison)
            override suspend fun pullReadingStats(userId: String, yearMonth: String) = newsRemoteService.pullReadingStats(userId, yearMonth)
            override suspend fun pushReadingStats(row: com.intellidream.daily.model.RemoteNewsReadingStatsRow) = newsRemoteService.pushReadingStats(row)
            override suspend fun generateGeminiPerspectiveComparison(
                cluster: com.intellidream.daily.model.StoryCluster,
                languageCode: String,
                apiKey: String
            ) = newsRemoteService.generateGeminiPerspectiveComparison(cluster, languageCode, apiKey)
        }
        newsRepository = com.intellidream.daily.database.NewsRepository(dailyDatabase.newsDao(), syncHandler = newsHandler, appContext = this)
        smartBriefingRepository = com.intellidream.daily.briefing.SmartBriefingRepository(this)
        cosmosCatalogRepository = com.intellidream.daily.cosmos.CosmosCatalogRepository.getInstance(this)
        cosmosLiveRepository = com.intellidream.daily.cosmos.CosmosLiveRepository.getInstance(this)
        cosmosLiveRepository.onConditionsUpdated = {
            appScope.launch {
                com.intellidream.daily.glance.WidgetUpdateHelper.updateCosmosWidgets(this@DailyApp)
            }
        }
        prismRemoteService = com.intellidream.daily.network.PrismRemoteService()
        prismRepository = com.intellidream.daily.database.PrismRepository(this, dailyDatabase.prismDao())
        positronRemoteService = com.intellidream.daily.network.PositronRemoteService()
        positronRepository = com.intellidream.daily.database.PositronRepository(
            context = this,
            remoteService = positronRemoteService,
            settingsRepository = settingsRepository
        )
        orbitConstellationService = com.intellidream.daily.network.OrbitConstellationService(this)
        androidPresenceMonitor = com.intellidream.daily.presentation.constellation.AndroidPresenceMonitor(
            context = this,
            constellationService = orbitConstellationService,
            settingsRepository = settingsRepository,
            prismRepository = prismRepository
        )
        androidPresenceMonitor.configureIfNeeded()
        prismRepository.syncHandler = object : com.intellidream.daily.database.PrismSyncHandler {
            override suspend fun fetchClipsDelta(userId: String, watermarkIso: String?) =
                prismRemoteService.fetchClipsDelta(userId, watermarkIso)
            override suspend fun upsertClip(clip: com.intellidream.daily.model.PrismClip) =
                prismRemoteService.upsertClip(clip)
            override suspend fun fetchFoldersDelta(userId: String, watermarkIso: String?) =
                prismRemoteService.fetchFoldersDelta(userId, watermarkIso)
            override suspend fun upsertFolder(folder: com.intellidream.daily.model.PrismFolder) =
                prismRemoteService.upsertFolder(folder)
            override suspend fun fetchPinnedSitesDelta(userId: String, watermarkIso: String?) =
                prismRemoteService.fetchPinnedSitesDelta(userId, watermarkIso)
            override suspend fun upsertPinnedSite(pin: com.intellidream.daily.model.PrismPinnedSite) =
                prismRemoteService.upsertPinnedSite(pin)
            override suspend fun uploadClipImage(userId: String, clipId: String, jpegBytes: ByteArray) =
                prismRemoteService.uploadClipImage(userId, clipId, jpegBytes)
            override suspend fun downloadClipImage(storagePath: String?, fallbackUrl: String?) =
                prismRemoteService.downloadClipImage(storagePath, fallbackUrl)
            override suspend fun deleteRemoteClipImage(storagePath: String?) =
                prismRemoteService.deleteRemoteClipImage(storagePath)
            override suspend fun fetchTrashedClips(userId: String) =
                prismRemoteService.fetchTrashedClips(userId)
            override suspend fun fetchTrashedFolders(userId: String) =
                prismRemoteService.fetchTrashedFolders(userId)
            override suspend fun fetchTrashedPinnedSites(userId: String) =
                prismRemoteService.fetchTrashedPinnedSites(userId)
            override suspend fun purgeTrashRemote(
                clipIds: List<String>,
                folderIds: List<String>,
                pinIds: List<String>,
                purgeAll: Boolean
            ) = prismRemoteService.purgeTrashRemote(clipIds, folderIds, pinIds, purgeAll)
        }

        habitsRepository.syncHandler = object : com.intellidream.daily.database.HabitSyncHandler {
            override suspend fun pushLog(log: com.intellidream.daily.model.HabitLogRecord): Boolean {
                return habitRemoteService.pushLog(log)
            }
            override suspend fun pullLogsForDate(userId: String, startIso: String, endIso: String): List<com.intellidream.daily.model.HabitLogRecord> {
                return habitRemoteService.pullLogsForDate(userId, startIso, endIso)
            }
            override suspend fun pullUserPreferences(userId: String): com.intellidream.daily.model.UserPreferencesRecord? {
                return habitRemoteService.pullUserPreferences(userId)
            }
            override suspend fun pullGoals(userId: String): List<com.intellidream.daily.model.HabitGoalRecord> {
                return habitRemoteService.pullGoals(userId)
            }
            override suspend fun deleteLog(logId: String): Boolean {
                return habitRemoteService.deleteLog(logId)
            }
            override suspend fun fetchHabitsConsistency(
                userId: String,
                startDateStr: String,
                endDateStr: String,
                startIso112: String
            ): com.intellidream.daily.model.HabitsConsistencyResult {
                return habitRemoteService.fetchHabitsConsistency(userId, startDateStr, endDateStr, startIso112)
            }
            override suspend fun fetchSmokesFinancials(sinceIso: String): com.intellidream.daily.model.SmokesFinancialsRpcResult? {
                return habitRemoteService.fetchSmokesFinancials(sinceIso)
            }
        }

        // Bootstrap cached weather & refresh
        appScope.launch {
            val cached = weatherCacheRepository.cachedWeather.firstOrNull()
            if (cached != null) {
                weatherRepository.initializeWithCache(
                    cachedWeather = cached.weather,
                    cachedForecast = cached.forecast,
                    cityName = cached.cityName,
                    timestamp = cached.timestamp,
                    lat = cached.lat,
                    lon = cached.lon
                )
                val cLat = cached.lat
                val cLon = cached.lon
                if (cLat != null && cLon != null) {
                    cosmosLiveRepository.refreshCosmosData(cLat, cLon, force = false)
                }
            }

            val currentSettings = settingsRepository.settings.firstOrNull()
            if (currentSettings != null) {
                habitsRepository.setWaterGoal(currentSettings.habitsWaterTargetLiters * 1000.0)
            }
            appScope.launch {
                authRepository.sessionState.collect { state ->
                    val uid = (state as? com.intellidream.daily.model.AuthSessionState.Authenticated)?.profile?.id
                    if (!uid.isNullOrEmpty() && uid != "guest") {
                        habitsRepository.currentUserId = uid
                        habitsRepository.syncLogs(uid)
                        newsRepository.currentUserId = uid
                        newsRepository.syncWithSupabase(uid)
                        prismRepository.currentUserId = uid
                        prismRepository.syncWithSupabase(uid)
                        healthRepository.currentUserId = uid
                        healthRepository.syncUnsyncedTelemetry()
                        healthRepository.syncUnsyncedVitals()
                        smartLedgerRepository.setUserId(uid)
                        tagdosRepository.currentUserId = uid
                        tagdosRepository.syncWithSupabase(uid)
                        orbitConstellationService.start()
                        androidPresenceMonitor.refreshTelemetry(interaction = false)
                    }
                }
            }
            com.intellidream.daily.health.HealthSyncWorker.enqueuePeriodicSync(this@DailyApp)
            // Render widgets immediately from local caches/Room without stalling on weather network I/O
            com.intellidream.daily.glance.WidgetUpdateHelper.updateAllWidgets(this@DailyApp)
            weatherRepository.refreshWeather(
                force = false,
                unitSystem = currentSettings?.weatherUnitSystem ?: com.intellidream.daily.model.WeatherUnitSystem.Metric,
                onSuccess = { w, f, city, lat, lon ->
                    appScope.launch {
                        weatherCacheRepository.saveCache(w, f, city, lat, lon)
                        cosmosLiveRepository.refreshCosmosData(lat, lon, force = true)
                    }
                }
            )
        }
    }

    companion object {
        lateinit var instance: DailyApp
            private set
    }
}
