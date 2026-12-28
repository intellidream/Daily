using Daily.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Threading;
using Supabase.Realtime;

namespace Daily.Services
{
    public class HabitsService : IHabitsService
    {
        private readonly Supabase.Client _supabase;
        private readonly ISettingsService _settingsService;
        private readonly IRefreshService _refreshService;
        private readonly IHabitsRepository _repository;
        private readonly ISyncService _syncService;
        
        public event Action OnHabitsUpdated;
        public event Action OnViewTypeChanged;

        private Supabase.Realtime.RealtimeChannel? _habitsLogsChannel;
        private Supabase.Realtime.RealtimeChannel? _habitsGoalsChannel;
        private readonly System.Threading.SemaphoreSlim _realtimeSemaphore = new(1, 1);
        private CancellationTokenSource? _reconnectCts;
        private Supabase.Gotrue.Interfaces.IGotrueClient<Supabase.Gotrue.User, Supabase.Gotrue.Session>.AuthEventHandler? _authStateChangedHandler;
        private Supabase.Realtime.Interfaces.IRealtimeClient<Supabase.Realtime.RealtimeSocket, Supabase.Realtime.RealtimeChannel>.SocketStateEventHandler? _realtimeStateChangedHandler;

        private string _currentViewType = "water"; // Default to "water"
        public string CurrentViewType
        {
            get => _currentViewType;
            set
            {
                if (_currentViewType != value)
                {
                    _currentViewType = value;
                    OnViewTypeChanged?.Invoke();
                }
            }
        }

        private readonly ISeederService _seederService;
        private readonly IRssFeedService _rssFeedService;
        private readonly Daily.Services.Auth.ISupabaseSessionGuardian? _sessionGuardian;

        public HabitsService(
            Supabase.Client supabase,
            ISettingsService settingsService,
            IRefreshService refreshService,
            IHabitsRepository repository,
            ISyncService syncService,
            ISeederService seederService,
            IRssFeedService rssFeedService,
            Daily.Services.Auth.ISupabaseSessionGuardian? sessionGuardian = null)
        {
            try
            {
                _supabase = supabase;
                _settingsService = settingsService;
                _refreshService = refreshService;
                _repository = repository;
                _syncService = syncService;
                _seederService = seederService;
                _rssFeedService = rssFeedService;
                _sessionGuardian = sessionGuardian;

                // Setup Auth Listener ONCE in Constructor
                _authStateChangedHandler = (sender, state) =>
                {
                    Console.WriteLine($"[HabitsService] Auth State Changed: {state}");
                    if (state == Supabase.Gotrue.Constants.AuthState.SignedIn)
                    {
                        Task.Run(async () =>
                        {
                            try
                            {
                                await InitializeAsync(forceRecreateRealtime: true);
                            }
                            catch (Exception ex)
                            {
                                Console.WriteLine($"[HabitsService] Post-Auth Init Failed: {ex}");
                            }
                        });
                    }
                    else if (state == Supabase.Gotrue.Constants.AuthState.TokenRefreshed)
                    {
                        Task.Run(async () =>
                        {
                            try
                            {
                                await SetupRealtimeAsync(forceRecreate: false);
                            }
                            catch (Exception ex)
                            {
                                Console.WriteLine($"[HabitsService] TokenRefreshed Realtime check warning: {ex.Message}");
                            }
                        });
                    }
                    else if (state == Supabase.Gotrue.Constants.AuthState.SignedOut)
                    {
#if WINUI_NATIVE
                        if (!Daily_WinUI.Services.WinUISessionPersistence.AllowDestroySession)
                            return;
#elif LINUX_NATIVE
                        if (!Daily.Linux.Services.LinuxSessionPersistence.AllowDestroySession)
                            return;
#endif
                        Task.Run(async () =>
                        {
                            try
                            {
                                await InitializeAsync(forceRecreateRealtime: false);
                            }
                            catch { }
                        });
                    }
                };
                _supabase.Auth.AddStateChangedListener(_authStateChangedHandler);

                if (_supabase.Auth.CurrentSession != null)
                {
                    RunStartupMigration();
                }

                // Listen for background sync pulls completing with fresh habit data
                _syncService.OnHabitsPulled += () =>
                {
                    InvalidateRpcCache();
                    OnHabitsUpdated?.Invoke();
                };

                // Listen for global refresh (triggered by Auth/Settings changes)
                _refreshService.RefreshRequested += async () =>
                {
                    // Trigger Full Sync on refresh/login if online
                    if (IsAuthenticated)
                    {
                        _ = _syncService.SyncAsync();
                    }
                    InvalidateRpcCache();
                    OnHabitsUpdated?.Invoke();
                };

                _realtimeStateChangedHandler = (sender, state) =>
                {
                    Console.WriteLine($"[HabitsService] Realtime Socket State Changed: {state}");
                    if (state == Supabase.Realtime.Constants.SocketState.Open)
                    {
                        Console.WriteLine("[HabitsService] Realtime Socket opened/reconnected. Triggering debounced SetupRealtimeAsync...");
                        _reconnectCts?.Cancel();
                        _reconnectCts = new CancellationTokenSource();
                        var token = _reconnectCts.Token;
                        Task.Run(async () =>
                        {
                            try
                            {
                                await Task.Delay(1000, token);
                                if (!token.IsCancellationRequested)
                                {
                                    await SetupRealtimeAsync();
                                    Console.WriteLine("[HabitsService] Reconnected. Triggering background habits catch-up pull...");
                                    var pulled = await _syncService.PullAsync(SyncScope.Habits);
                                    if (pulled > 0)
                                    {
                                        InvalidateRpcCache();
                                        OnHabitsUpdated?.Invoke();
                                    }
                                }
                            }
                            catch (TaskCanceledException) { }
                            catch (Exception ex) { Console.WriteLine($"[HabitsService] Debounced reconnect error: {ex.Message}"); }
                        });
                    }
                };
                _supabase.Realtime.AddStateChangedHandler(_realtimeStateChangedHandler);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[HabitsService] Constructor FAULT: {ex}");
            }
        }

        private void RunStartupMigration()
        {
            Task.Run(async () => 
            {
                try
                {
                    Console.WriteLine($"[HabitsService] User Signed In: {CurrentUserId}. Check for migration...");
                    await _repository.MigrateGuestDataAsync(CurrentUserId.ToString());
                    await _seederService.SeedRssFeedsAsync(CurrentUserId.ToString());
                    await _rssFeedService.InitializeCustomFeedsAsync();
                    await _syncService.SyncAsync();
                    OnHabitsUpdated?.Invoke();
                }
                catch(Exception ex)
                {
                    Console.WriteLine($"[HabitsService] Migration Error: {ex}");
                }
            });
        }

        private bool IsAuthenticated => _supabase.Auth.CurrentSession != null && _supabase.Auth.CurrentUser != null;
        private Guid CurrentUserId => IsAuthenticated ? Guid.Parse(_supabase.Auth.CurrentUser.Id) : Guid.Empty; 
        
        // Fix: Use Guid.Empty string for guest to match Write logic
        private string CurrentUserIdString => IsAuthenticated ? _supabase.Auth.CurrentUser.Id : Guid.Empty.ToString();

        public async Task<HabitGoal> GetGoalAsync(string habitType)
        {
            var goal = await _repository.GetGoalAsync(habitType, CurrentUserIdString);
            if (goal == null)
            {
                bool isSmokes = habitType.Equals("smokes", StringComparison.OrdinalIgnoreCase);
                int defaultTarget = isSmokes 
                    ? (_settingsService?.Settings?.SmokesBaselineDaily > 0 ? _settingsService.Settings.SmokesBaselineDaily : 20)
                    : 2000;
                return new HabitGoal 
                { 
                    HabitType = habitType, 
                    TargetValue = defaultTarget, 
                    Unit = isSmokes ? "unit" : "ml",
                    UserId = CurrentUserId // Even if empty
                };
            }
            return goal;
        }

        public async Task UpdateGoalAsync(string habitType, double target, string unit)
        {
             var goal = await _repository.GetGoalAsync(habitType, CurrentUserIdString);
             if (goal == null)
             {
                 goal = new HabitGoal 
                 { 
                     HabitType = habitType,
                     Id = Guid.NewGuid(),
                     UserId = CurrentUserId, 
                     CreatedAt = DateTime.UtcNow 
                 };
             }
             
             // Update fields
             goal.UserId = CurrentUserId; 
             goal.TargetValue = target;
             goal.Unit = unit;
             goal.UpdatedAt = DateTime.UtcNow;
             goal.SyncedAt = null; // Mark dirty

             await _repository.SaveGoalAsync(goal);
             _ = _syncService.PushAsync(SyncScope.Habits); // Background
             OnHabitsUpdated?.Invoke();
        }

        public async Task<List<HabitLog>> GetLogsAsync(string habitType, DateTime date)
        {
            return await _repository.GetLogsAsync(habitType, date, CurrentUserIdString);
        }

        public async Task AddLogAsync(string habitType, double value, string unit, DateTime loggedAt, string? metadata = null)
        {
             var log = new HabitLog
             {
                 Id = Guid.NewGuid(),
                 UserId = CurrentUserId,
                 HabitType = habitType,
                 Value = value,
                 Unit = unit,
                 LoggedAt = loggedAt.ToUniversalTime(),
                 Metadata = metadata,
                 CreatedAt = DateTime.UtcNow,
                 SyncedAt = null // Mark dirty
             };

             await _repository.SaveLogAsync(log);
             InvalidateRpcCache();
             _ = _syncService.PushAsync(SyncScope.Habits); // Background
             OnHabitsUpdated?.Invoke();
        }

        public async Task DeleteLogAsync(Guid logId)
        {
            await _repository.DeleteLogAsync(logId);
            InvalidateRpcCache();
            _ = _syncService.PushAsync(SyncScope.Habits); // Background
            OnHabitsUpdated?.Invoke();
        }

        public void NotifyExternalUpdate()
        {
            InvalidateRpcCache();
            OnHabitsUpdated?.Invoke();
        }

        // Helper methods (kept compatible with interface)
        public async Task<double> GetDailyProgressAsync(string habitType, DateTime date)
        {
            var logs = await GetLogsAsync(habitType, date);
            return logs.Sum(l => l.Value);
        }

        public async Task<Dictionary<string, double>> GetDailyBreakdownAsync(string habitType, DateTime date)
        {
            var logs = await GetLogsAsync(habitType, date);
            var breakdown = new Dictionary<string, double>();

            foreach (var log in logs)
            {
                string keyName = habitType == "smokes" ? "cigarette" : "water";
                if (!string.IsNullOrEmpty(log.Metadata))
                {
                    try
                    {
                        using var doc = JsonDocument.Parse(log.Metadata);
                        if (doc.RootElement.TryGetProperty("drink", out var d))
                        {
                            keyName = d.GetString() ?? keyName;
                        }
                        else if (doc.RootElement.TryGetProperty("type", out var t))
                        {
                            keyName = t.GetString() ?? keyName;
                        }
                    }
                    catch { }
                }

                keyName = keyName.ToLowerInvariant();
                if (!breakdown.ContainsKey(keyName)) breakdown[keyName] = 0;
                breakdown[keyName] += log.Value;
            }

            return breakdown;
        }

        public async Task<List<DailySummary>> GetHistoryAsync(string habitType, DateTime startDate, DateTime endDate)
        {
            return await _repository.GetDailyTotalsAsync(habitType, startDate, endDate, CurrentUserIdString);
        }

        public async Task InitializeAsync(bool forceRecreateRealtime = false)
        {
             // Force check auth state and sync if needed
             if (IsAuthenticated)
             {
                 Console.WriteLine($"[HabitsService] Initialize: User {CurrentUserId} detected. Triggering Sync & Realtime...");
                 
                 // Ensure data migrations and seeds are run on startup if auto-hydrated
                 try 
                 {
                     await _repository.MigrateGuestDataAsync(CurrentUserId.ToString());
                     await _seederService.SeedRssFeedsAsync(CurrentUserId.ToString());
                 } 
                 catch(Exception ex) { Console.WriteLine($"[HabitsService] Init Migration Error: {ex}"); }

                 await _rssFeedService.InitializeCustomFeedsAsync();
                 
                 await _syncService.SyncAsync();
                 await SetupRealtimeAsync(forceRecreateRealtime);
             }
             else
             {
                 Console.WriteLine("[HabitsService] Initialize: Guest mode.");
                 await SetupRealtimeAsync(forceRecreateRealtime);
             }
        }



        private async Task SetupRealtimeAsync(bool forceRecreate = false)
        {
            if (!IsAuthenticated)
            {
                if (_habitsLogsChannel != null)
                {
                    try { _habitsLogsChannel.Unsubscribe(); } catch { }
                    _habitsLogsChannel = null;
                }
                if (_habitsGoalsChannel != null)
                {
                    try { _habitsGoalsChannel.Unsubscribe(); } catch { }
                    _habitsGoalsChannel = null;
                }
                return;
            }
            
            await _realtimeSemaphore.WaitAsync();
            try 
            {
                if (_sessionGuardian != null)
                {
                    var connected = await _sessionGuardian.EnsureRealtimeConnectedAsync();
                    if (!connected)
                    {
                        Console.WriteLine("[HabitsService] Realtime socket not connected; deferring channel subscription.");
                        return;
                    }
                }
                else
                {
                    var token = _supabase.Auth.CurrentSession?.AccessToken;
                    if (!string.IsNullOrEmpty(token))
                    {
                        Console.WriteLine("[HabitsService] Propagating current session token to Realtime.");
                        _supabase.Realtime.SetAuth(token);
                    }
                }
                
                if (forceRecreate)
                {
                    if (_habitsLogsChannel != null)
                    {
                        Console.WriteLine("[HabitsService] Force recreating realtime habits_logs channel due to token refresh.");
                        try { _habitsLogsChannel.Unsubscribe(); } catch { }
                        try { _supabase.Realtime.Remove(_habitsLogsChannel); } catch { }
                        _habitsLogsChannel = null;
                    }
                    if (_habitsGoalsChannel != null)
                    {
                        Console.WriteLine("[HabitsService] Force recreating realtime habits_goals channel due to token refresh.");
                        try { _habitsGoalsChannel.Unsubscribe(); } catch { }
                        try { _supabase.Realtime.Remove(_habitsGoalsChannel); } catch { }
                        _habitsGoalsChannel = null;
                    }
                }

                if (_habitsLogsChannel != null && !_habitsLogsChannel.IsJoined)
                {
                    Console.WriteLine("[HabitsService] Realtime habits_logs channel exists but is not joined. Removing to recreate...");
                    try
                    {
                        _supabase.Realtime.Remove(_habitsLogsChannel);
                    }
                    catch (Exception removeEx)
                    {
                        Console.WriteLine($"[HabitsService] Error removing habits_logs channel: {removeEx.Message}");
                    }
                    _habitsLogsChannel = null;
                }

                if (_habitsGoalsChannel != null && !_habitsGoalsChannel.IsJoined)
                {
                    Console.WriteLine("[HabitsService] Realtime habits_goals channel exists but is not joined. Removing to recreate...");
                    try
                    {
                        _supabase.Realtime.Remove(_habitsGoalsChannel);
                    }
                    catch (Exception removeEx)
                    {
                        Console.WriteLine($"[HabitsService] Error removing habits_goals channel: {removeEx.Message}");
                    }
                    _habitsGoalsChannel = null;
                }

                if (_habitsLogsChannel == null)
                {
                    _habitsLogsChannel = _supabase.Realtime.Channel("realtime", "public", "habits_logs", null, null, new Dictionary<string, string>());
                    _habitsLogsChannel.AddPostgresChangeHandler(Supabase.Realtime.PostgresChanges.PostgresChangesOptions.ListenType.All, OnHabitLogReceived);
                    var subLogs = _habitsLogsChannel.Subscribe();
                    if (await Task.WhenAny(subLogs, Task.Delay(5000)) == subLogs)
                    {
                        await subLogs;
                        Console.WriteLine("[HabitsService] Realtime subscribed to habits_logs");
                    }
                    else
                    {
                        Console.WriteLine("[HabitsService] Realtime subscribe to habits_logs timed out after 5s.");
                    }
                }

                if (_habitsGoalsChannel == null)
                {
                    _habitsGoalsChannel = _supabase.Realtime.Channel("realtime", "public", "habits_goals", null, null, new Dictionary<string, string>());
                    _habitsGoalsChannel.AddPostgresChangeHandler(Supabase.Realtime.PostgresChanges.PostgresChangesOptions.ListenType.All, OnHabitGoalReceived);
                    var subGoals = _habitsGoalsChannel.Subscribe();
                    if (await Task.WhenAny(subGoals, Task.Delay(5000)) == subGoals)
                    {
                        await subGoals;
                        Console.WriteLine("[HabitsService] Realtime subscribed to habits_goals");
                    }
                    else
                    {
                        Console.WriteLine("[HabitsService] Realtime subscribe to habits_goals timed out after 5s.");
                    }
                }
            } 
            catch (Exception ex) 
            {
                Console.WriteLine($"[HabitsService] Realtime setup failed: {ex.Message}");
            }
            finally
            {
                _realtimeSemaphore.Release();
            }
        }

        private void OnHabitLogReceived(object sender, Supabase.Realtime.PostgresChanges.PostgresChangesResponse e)
        {
            try 
            {
                var remoteLog = e.Model<HabitLog>();
                
                if (remoteLog != null && remoteLog.UserId == CurrentUserId)
                {
                    var localLog = remoteLog.ToLocal();
                    localLog.SyncedAt = DateTime.UtcNow; // Prevent sync push loop
                    InvalidateRpcCache();
                    _repository.SaveLocalLogAsync(localLog).ContinueWith(_ => OnHabitsUpdated?.Invoke());
                    Console.WriteLine($"[HabitsService] Realtime: Synced incoming habit log {localLog.Id}");
                }
            } 
            catch(Exception ex) { Console.WriteLine($"[HabitsService] Realtime Log Error: {ex}"); }
        }

        private void OnHabitGoalReceived(object sender, Supabase.Realtime.PostgresChanges.PostgresChangesResponse e)
        {
            try 
            {
                var remoteGoal = e.Model<HabitGoal>();
                
                if (remoteGoal != null && remoteGoal.UserId == CurrentUserId)
                {
                    var localGoal = remoteGoal.ToLocal();
                    localGoal.SyncedAt = DateTime.UtcNow; // Prevent sync push loop
                    _repository.SaveLocalGoalAsync(localGoal).ContinueWith(_ => OnHabitsUpdated?.Invoke());
                    Console.WriteLine($"[HabitsService] Realtime: Synced incoming habit goal {localGoal.Id}");
                }
            } 
            catch(Exception ex) { Console.WriteLine($"[HabitsService] Realtime Goal Error: {ex}"); }
        }
        public async Task<Dictionary<string, int>> GetSmokesBreakdownAsync(DateTime sinceDate)
        {
            return await _repository.GetGlobalTypeBreakdownAsync("smokes", sinceDate, CurrentUserIdString);
        }

        // =====================================================
        // Server-Side Aggregation via Supabase RPC
        // =====================================================

        // Simple in-memory cache for RPC results
        private static readonly Dictionary<string, (DateTime CachedAt, object Data)> _rpcCache = new();
        private static readonly TimeSpan _cacheTtl = TimeSpan.FromMinutes(5);

        public async Task<List<DailySummary>> GetConsistencyAsync(string habitType, DateTime startDate, DateTime endDate)
        {
            var cacheKey = $"consistency_{habitType}_{startDate:yyyyMMdd}_{endDate:yyyyMMdd}_{CurrentUserIdString}";

            // Check cache
            if (_rpcCache.TryGetValue(cacheKey, out var cached) && (DateTime.UtcNow - cached.CachedAt) < _cacheTtl)
            {
                return (List<DailySummary>)cached.Data;
            }

            // Try RPC
            if (IsAuthenticated)
            {
                try
                {
                    var response = _sessionGuardian != null
                        ? await _sessionGuardian.ExecuteWithAuthRetryAsync(
                            () => _supabase.Rpc("get_habits_consistency", new Dictionary<string, object>
                            {
                                { "p_habit_type", habitType },
                                { "p_start_date", startDate.ToString("yyyy-MM-dd") },
                                { "p_end_date", endDate.ToString("yyyy-MM-dd") }
                            }),
                            "HabitsService.get_habits_consistency")
                        : await _supabase.Rpc("get_habits_consistency", new Dictionary<string, object>
                        {
                            { "p_habit_type", habitType },
                            { "p_start_date", startDate.ToString("yyyy-MM-dd") },
                            { "p_end_date", endDate.ToString("yyyy-MM-dd") }
                        });

                    var json = response.Content;
                    if (!string.IsNullOrEmpty(json) && json != "null")
                    {
                        var items = JsonSerializer.Deserialize<List<ConsistencyRow>>(json, new JsonSerializerOptions 
                        { 
                            PropertyNameCaseInsensitive = true 
                        });

                        if (items != null)
                        {
                            var result = items.Select(r => new DailySummary
                            {
                                Id = Guid.Empty,
                                UserId = CurrentUserId,
                                HabitType = habitType,
                                Date = r.Day,
                                TotalValue = r.TotalValue,
                                LogCount = r.LogCount
                            }).ToList();

                            // Cache the result
                            _rpcCache[cacheKey] = (DateTime.UtcNow, result);
                            Console.WriteLine($"[HabitsService] RPC consistency: Got {result.Count} days for {habitType}");
                            return result;
                        }
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[HabitsService] RPC consistency fallback to local: {ex.Message}");
                }
            }

            // Fallback to local
            return await GetHistoryAsync(habitType, startDate, endDate);
        }

        public async Task<(double TotalSmoked, int DaysTracked)> GetSmokesFinancialsAsync(DateTime sinceDate)
        {
            var cacheKey = $"financials_smokes_{sinceDate:yyyyMMdd}_{CurrentUserIdString}";

            // Check cache
            if (_rpcCache.TryGetValue(cacheKey, out var cached) && (DateTime.UtcNow - cached.CachedAt) < _cacheTtl)
            {
                return ((double, int))cached.Data;
            }

            // Try RPC
            if (IsAuthenticated)
            {
                try
                {
                    var response = _sessionGuardian != null
                        ? await _sessionGuardian.ExecuteWithAuthRetryAsync(
                            () => _supabase.Rpc("get_smokes_financials", new Dictionary<string, object>
                            {
                                { "p_since_date", sinceDate.ToUniversalTime().ToString("o") }
                            }),
                            "HabitsService.get_smokes_financials")
                        : await _supabase.Rpc("get_smokes_financials", new Dictionary<string, object>
                        {
                            { "p_since_date", sinceDate.ToUniversalTime().ToString("o") }
                        });

                    var json = response.Content;
                    if (!string.IsNullOrEmpty(json) && json != "null")
                    {
                        var data = JsonSerializer.Deserialize<SmokesFinancialsRow>(json, new JsonSerializerOptions 
                        { 
                            PropertyNameCaseInsensitive = true 
                        });

                        if (data != null)
                        {
                            var result = (data.TotalSmoked, data.DaysTracked);
                            _rpcCache[cacheKey] = (DateTime.UtcNow, result);
                            Console.WriteLine($"[HabitsService] RPC financials: {data.TotalSmoked} smokes over {data.DaysTracked} days");
                            return result;
                        }
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[HabitsService] RPC financials fallback to local: {ex.Message}");
                }
            }

            // Fallback to local breakdown
            var breakdown = await GetSmokesBreakdownAsync(sinceDate);
            var totalSmoked = breakdown.Values.Sum();
            var daysTracked = (int)(DateTime.Today - sinceDate.Date).TotalDays + 1;
            return (totalSmoked, daysTracked);
        }

        /// <summary>Invalidate RPC cache (e.g., after logging a new entry)</summary>
        private void InvalidateRpcCache()
        {
            _rpcCache.Clear();
        }

        // JSON deserialization models for RPC responses
        private class ConsistencyRow
        {
            public DateTime Day { get; set; }
            public double TotalValue { get; set; }
            public int LogCount { get; set; }

            [System.Text.Json.Serialization.JsonPropertyName("total_value")]
            public double TotalValueJson { set => TotalValue = value; }
            [System.Text.Json.Serialization.JsonPropertyName("log_count")]
            public int LogCountJson { set => LogCount = value; }
        }

        private class SmokesFinancialsRow
        {
            public double TotalSmoked { get; set; }
            public int DaysTracked { get; set; }

            [System.Text.Json.Serialization.JsonPropertyName("total_smoked")]
            public double TotalSmokedJson { set => TotalSmoked = value; }
            [System.Text.Json.Serialization.JsonPropertyName("days_tracked")]
            public int DaysTrackedJson { set => DaysTracked = value; }
        }
    }
}
