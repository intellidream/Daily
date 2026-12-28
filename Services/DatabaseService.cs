using SQLite;
using Daily.Models;

namespace Daily.Services
{
    public class DatabaseService : IDatabaseService
    {
        private SQLiteAsyncConnection _connection;
        private readonly string _appDataPath;
        private readonly string _dbPath;
        private readonly SQLiteOpenFlags _openFlags;
        private bool _initialized = false;
        private readonly SemaphoreSlim _initLock = new SemaphoreSlim(1, 1);
        private const string DbName = "Daily.db3";

        private static readonly string[] SyncWatermarkKeys =
        {
            "SyncService_LastPullTime_Habits",
            "SyncService_LastPullTime_Preferences",
            "SyncService_LastPullTime_SavedArticles",
            "SyncService_LastPullTime_RssSubscriptions",
            "SyncService_LastPullTime_CalendarAccounts",
            "SyncService_LastPullTime_Finances",
            "SyncService_LastPullTime_Tagdos"
        };

        public SQLiteAsyncConnection Connection => _connection;

        public DatabaseService() : this(null) { }

        public DatabaseService(string? appDataPathOverride)
        {
#if WINUI_NATIVE || LINUX_NATIVE
            _appDataPath = !string.IsNullOrWhiteSpace(appDataPathOverride)
                ? appDataPathOverride
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DailyApp");
            System.IO.Directory.CreateDirectory(_appDataPath);
            _dbPath = Path.Combine(_appDataPath, DbName);
#else
            _appDataPath = !string.IsNullOrWhiteSpace(appDataPathOverride)
                ? appDataPathOverride
                : Microsoft.Maui.Storage.FileSystem.AppDataDirectory;
            _dbPath = Path.Combine(_appDataPath, DbName);
#endif
            _openFlags = SQLiteOpenFlags.ReadWrite | SQLiteOpenFlags.Create | SQLiteOpenFlags.SharedCache;
            // Reverting back to default (Ticks) because historical data was already saved as Ticks.
            SQLitePCL.Batteries_V2.Init();
            _connection = new SQLiteAsyncConnection(_dbPath, _openFlags);
        }

        public async Task InitializeAsync()
        {
            if (_initialized) return;

            await _initLock.WaitAsync().ConfigureAwait(false);
            try 
            {
                if (_initialized) return;

                Console.WriteLine($"[DatabaseService] Initializing DB at: {_connection.DatabasePath}");

                try
                {
                    await InitializeSchemaAsync().ConfigureAwait(false);
                }
                catch (Exception ex) when (IsCorruptionException(ex))
                {
                    Console.WriteLine($"[DatabaseService] Detected SQLite corruption ({ex.Message}). Starting automatic quarantine & rebuild...");
                    await RecoverCorruptedDatabaseAsync(ex).ConfigureAwait(false);
                    await InitializeSchemaAsync().ConfigureAwait(false);
                }

                _initialized = true;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[DatabaseService] Init Critical Error: {ex}");
                throw;
            }
            finally
            {
                 _initLock.Release();
            }
        }

        private async Task InitializeSchemaAsync()
        {
#if WINUI_NATIVE || LINUX_NATIVE
            try
            {
                await _connection.ExecuteScalarAsync<string>("PRAGMA journal_mode=WAL;").ConfigureAwait(false);
                await _connection.ExecuteAsync("PRAGMA busy_timeout=5000;").ConfigureAwait(false);
            }
            catch (Exception walEx)
            {
                if (IsCorruptionException(walEx)) throw;
                Console.WriteLine($"[DatabaseService] WAL/busy_timeout setup warning: {walEx.Message}");
            }
#endif

            // Fast integrity probe (<1ms on healthy DBs) to catch malformed schemas or corrupt B-trees immediately.
            var integrity = await _connection.ExecuteScalarAsync<string>("PRAGMA quick_check(1);").ConfigureAwait(false);
            if (!string.Equals(integrity, "ok", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException($"database disk image is malformed (quick_check: {integrity ?? "null"})");
            }
                
                // MIGRATION: Rename legacy tables if they exist
                await RenameTableIfExists("local_habit_logs", "habits_logs").ConfigureAwait(false);
                await RenameTableIfExists("local_habit_goals", "habits_goals").ConfigureAwait(false);
                await RenameTableIfExists("local_user_preferences", "user_preferences").ConfigureAwait(false);
                
                var res1 = await _connection.CreateTableAsync<LocalHabitLog>().ConfigureAwait(false);
                var res2 = await _connection.CreateTableAsync<LocalHabitGoal>().ConfigureAwait(false);
                var res3 = await _connection.CreateTableAsync<LocalUserPreferences>().ConfigureAwait(false);
                var res4 = await _connection.CreateTableAsync<LocalDailySummary>().ConfigureAwait(false);
                
                // Finances
                var res5 = await _connection.CreateTableAsync<Daily.Models.Finances.LocalAccount>().ConfigureAwait(false);
                var res6 = await _connection.CreateTableAsync<Daily.Models.Finances.LocalTransaction>().ConfigureAwait(false);
                var res7 = await _connection.CreateTableAsync<Daily.Models.Finances.LocalSecurity>().ConfigureAwait(false);
                var res8 = await _connection.CreateTableAsync<Daily.Models.Finances.LocalHolding>().ConfigureAwait(false);
                var res9 = await _connection.CreateTableAsync<Daily.Models.Finances.LocalWatchlist>().ConfigureAwait(false);
                var res10 = await _connection.CreateTableAsync<Daily.Models.Finances.LocalMacroIndicator>().ConfigureAwait(false);
                var res11 = await _connection.CreateTableAsync<Daily.Models.Finances.LocalCountryEconomicData>().ConfigureAwait(false);
                var res11b = await _connection.CreateTableAsync<Daily.Models.Finances.LocalSmartLedger>().ConfigureAwait(false);
                var res11c = await _connection.CreateTableAsync<Daily.Models.Finances.LocalLedgerTransaction>().ConfigureAwait(false);
                var res11d = await _connection.CreateTableAsync<Daily.Models.Finances.LocalRecurringTransaction>().ConfigureAwait(false);
                
                // Smart Agent
                await _connection.CreateTableAsync<LocalBehaviorEvent>().ConfigureAwait(false);
                await _connection.CreateTableAsync<LocalNavigationTransition>().ConfigureAwait(false);

                // RSS Saved Articles
                await _connection.CreateTableAsync<LocalSavedArticle>().ConfigureAwait(false);
                await _connection.CreateTableAsync<LocalRssSubscription>().ConfigureAwait(false);
                
                // Health (Vitals)
                await _connection.CreateTableAsync<LocalVitalMetric>().ConfigureAwait(false);
                await _connection.CreateTableAsync<Daily.Models.Health.HealthDailySummaryEntity>().ConfigureAwait(false);

                // TagDoS Streams & Quick Notes
                await _connection.CreateTableAsync<Daily.Models.LocalTagdoStream>().ConfigureAwait(false);
                await _connection.CreateTableAsync<Daily.Models.LocalTagdoQuickNote>().ConfigureAwait(false);

                // Poesis Literary Studio (`PERSONAL LOG // FOLIO`)
                await _connection.CreateTableAsync<Daily.Models.LocalPoesisCollection>().ConfigureAwait(false);
                await _connection.CreateTableAsync<Daily.Models.LocalPoesisEntry>().ConfigureAwait(false);

                // Prism Assisted Web Studio Vault & Speed Dial
                await _connection.CreateTableAsync<Daily.Models.LocalPrismFolder>().ConfigureAwait(false);
                await _connection.CreateTableAsync<Daily.Models.LocalPrismClip>().ConfigureAwait(false);
                await AddColumnIfNotExists("prism_clips", "FolderId", "varchar").ConfigureAwait(false);
                await _connection.CreateTableAsync<Daily.Models.LocalPrismPinnedSite>().ConfigureAwait(false);
                await _connection.CreateTableAsync<Daily.Models.LocalPrismHistoryEntry>().ConfigureAwait(false);

                // Calendar Integration
                await _connection.CreateTableAsync<LocalCalendarAccount>().ConfigureAwait(false);
                await _connection.CreateTableAsync<LocalCalendarEvent>().ConfigureAwait(false);
                await _connection.CreateTableAsync<LocalCalendarTodo>().ConfigureAwait(false);

                // Smart Behavior
                await _connection.CreateTableAsync<SmartBehaviorEvent>().ConfigureAwait(false);

                // Smart Briefing Cache
                await _connection.CreateTableAsync<CachedSmartBriefing>().ConfigureAwait(false);
                
                // FORCE MIGRATION: Ensure UpdatedAt exists (sqlite-net-pcl upgrade glitch protection)
                await AddColumnIfNotExists("user_preferences", "UpdatedAt", "varchar").ConfigureAwait(false);
                
                // Habits & Smokes Migrations
                await AddColumnIfNotExists("user_preferences", "SmokesBaselineDaily", "integer").ConfigureAwait(false);
                await AddColumnIfNotExists("user_preferences", "SmokesPackSize", "integer").ConfigureAwait(false);
                await AddColumnIfNotExists("user_preferences", "SmokesPackCost", "real").ConfigureAwait(false);
                await AddColumnIfNotExists("user_preferences", "SmokesCurrency", "varchar").ConfigureAwait(false);
                await AddColumnIfNotExists("user_preferences", "SmokesQuitDate", "bigint").ConfigureAwait(false);
                
                // WinUI Widgets Migration
                await AddColumnIfNotExists("user_preferences", "WinUIDashboardWidgetsJson", "varchar").ConfigureAwait(false);
                
            Console.WriteLine($"[DatabaseService] Tables Created results: {res1}, {res2}, {res3}, {res4}");
        }

        private static bool IsCorruptionException(Exception? ex)
        {
            while (ex != null)
            {
                if (ex is SQLiteException sqlEx &&
                    (sqlEx.Result == SQLite3.Result.Corrupt ||
                     sqlEx.Result == SQLite3.Result.NonDBFile ||
                     sqlEx.Result == SQLite3.Result.Error))
                {
                    var msg = sqlEx.Message ?? string.Empty;
                    if (sqlEx.Result == SQLite3.Result.Corrupt ||
                        sqlEx.Result == SQLite3.Result.NonDBFile ||
                        msg.Contains("malformed", StringComparison.OrdinalIgnoreCase) ||
                        msg.Contains("corrupt", StringComparison.OrdinalIgnoreCase) ||
                        msg.Contains("not a database", StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }
                else
                {
                    var msg = ex.Message ?? string.Empty;
                    if (msg.Contains("malformed database schema", StringComparison.OrdinalIgnoreCase) ||
                        msg.Contains("database disk image is malformed", StringComparison.OrdinalIgnoreCase) ||
                        msg.Contains("file is not a database", StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }
                ex = ex.InnerException;
            }
            return false;
        }

        private async Task RecoverCorruptedDatabaseAsync(Exception triggerException)
        {
            try
            {
                await _connection.CloseAsync().ConfigureAwait(false);
            }
            catch (Exception closeEx)
            {
                Console.WriteLine($"[DatabaseService] Warning closing corrupt DB connection: {closeEx.Message}");
            }

            string? quarantinePath = null;
            try
            {
                if (File.Exists(_dbPath))
                {
                    string stamp = DateTime.UtcNow.ToString("yyyyMMddHHmmss");
                    quarantinePath = Path.Combine(_appDataPath, $"{DbName}.corrupt.{stamp}.bak");
                    File.Move(_dbPath, quarantinePath, overwrite: true);
                }

                // Clean up stale WAL/SHM sidecar files belonging to the quarantined DB
                string walPath = _dbPath + "-wal";
                string shmPath = _dbPath + "-shm";
                if (File.Exists(walPath)) File.Delete(walPath);
                if (File.Exists(shmPath)) File.Delete(shmPath);

                // Retain at most the 2 most recent corrupt backups so local disk never fills up
                var oldBackups = Directory.GetFiles(_appDataPath, $"{DbName}.corrupt.*.bak")
                    .OrderByDescending(f => f, StringComparer.Ordinal)
                    .Skip(2);
                foreach (var old in oldBackups)
                {
                    try { File.Delete(old); } catch { }
                }
            }
            catch (Exception moveEx)
            {
                Console.WriteLine($"[DatabaseService] Failed to quarantine corrupt DB at {_dbPath}: {moveEx.Message}");
                throw;
            }

            // Reset incremental sync watermarks ONLY during corruption recovery so SyncService
            // performs a clean full cloud re-hydration into the newly created local DB.
            ResetSyncWatermarksForRecovery();

            // Write diagnostic audit entry to sync_debug.log (best-effort)
            try
            {
                string logDir = Path.Combine(_appDataPath, "Cache");
                Directory.CreateDirectory(logDir);
                string logLine = $"{DateTimeOffset.Now:O}: [DatabaseService] AUTO-RECOVERY: Quarantined corrupt Daily.db3 -> '{quarantinePath ?? "none"}' (cause: {triggerException.Message}) and reset sync watermarks for full cloud re-hydration.{Environment.NewLine}";
                File.AppendAllText(Path.Combine(logDir, "sync_debug.log"), logLine);
            }
            catch { }

            _connection = new SQLiteAsyncConnection(_dbPath, _openFlags);
        }

        private void ResetSyncWatermarksForRecovery()
        {
            foreach (var key in SyncWatermarkKeys)
            {
                try
                {
#if WINUI_NATIVE || LINUX_NATIVE
                    string file = Path.Combine(_appDataPath, key + ".txt");
                    if (File.Exists(file)) File.Delete(file);
#else
                    Microsoft.Maui.Storage.Preferences.Default.Remove(key);
#endif
                }
                catch { }
            }
        }

        private class TableInfo
        {
            public string Name { get; set; } = string.Empty;
        }

        private async Task AddColumnIfNotExists(string tableName, string columnName, string columnType)
        {
            try
            {
                var columns = await _connection.QueryAsync<TableInfo>($"PRAGMA table_info({tableName})");
                if (!columns.Any(c => string.Equals(c.Name, columnName, StringComparison.OrdinalIgnoreCase)))
                {
                    await _connection.ExecuteAsync($"ALTER TABLE {tableName} ADD COLUMN {columnName} {columnType}");
                    Console.WriteLine($"[DatabaseService] Added column {columnName} to {tableName}");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[DatabaseService] Add Column Error ({tableName}.{columnName}): {ex.Message}");
            }
        }

        private async Task RenameTableIfExists(string oldName, string newName)
        {
            try
            {
                // Check if old table exists
                var tableExists = await _connection.ExecuteScalarAsync<int>(
                    "SELECT count(*) FROM sqlite_master WHERE type='table' AND name=?", oldName);

                if (tableExists > 0)
                {
                    // Check if new table already exists (don't overwrite)
                    var newTableExists = await _connection.ExecuteScalarAsync<int>(
                        "SELECT count(*) FROM sqlite_master WHERE type='table' AND name=?", newName);

                    if (newTableExists == 0)
                    {
                        Console.WriteLine($"[DatabaseService] Migrating table {oldName} -> {newName}");
                        await _connection.ExecuteAsync($"ALTER TABLE {oldName} RENAME TO {newName}");
                    }
                    else
                    {
                         Console.WriteLine($"[DatabaseService] Migration skipped: {newName} already exists. Old {oldName} remains.");
                    }
                }
            }
            catch (Exception ex)
            {
                 Console.WriteLine($"[DatabaseService] Table Rename Error ({oldName}->{newName}): {ex.Message}");
            }
        }
    }
}
