using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Daily_WinUI.Views;
using Daily_WinUI.Services;
using Daily_WinUI.Controls;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Extensions.DependencyInjection;

namespace Daily_WinUI;

public sealed partial class MainPage : Page
{
    public static MainPage? Current { get; private set; }

    private readonly Dictionary<System.Type, DetailWindow> _openWindows = new();
    private SettingsWindow? _settingsWindow;
    private readonly WinUIAuthService _authService;
    private readonly WinUIWidgetService _widgetService;
    private System.Collections.ObjectModel.ObservableCollection<Daily.Models.WidgetModel> _widgets;
    private Supabase.Gotrue.Interfaces.IGotrueClient<Supabase.Gotrue.User, Supabase.Gotrue.Session>.AuthEventHandler? _authStateChangedHandler;

    private readonly List<System.Threading.Tasks.Task> _loadingTasks = new();
    private readonly object _lock = new object();
    private bool _isTrackingLoads = false;
    private bool _isBriefingActive = false;

    // Smart Briefing backing states
    private DispatcherTimer? _typewriterTimer;
    private string _fullBriefingText = string.Empty;
    private string _fullBriefingRawData = string.Empty;
    private int _typewriterIndex = 0;
    private bool _isItalicState = false;
    private Microsoft.UI.Xaml.Documents.Run? _currentRun = null;
    private string[] _briefingWords = System.Array.Empty<string>();
    private readonly System.Collections.Generic.List<(string role, string content)> _briefingChatHistory = new();
    private System.Threading.Tasks.Task<SmartBriefingData>? _pregeneratedBriefingTask;
    private string? _pregeneratedAccelerator;
    private string? _pregeneratedModelId;
    private bool _hasCompletedInitialLoad = false;

    public MainPage()
    {
        App.LogDiagnostic("MainPage constructor entered");
        NavigationCacheMode = Microsoft.UI.Xaml.Navigation.NavigationCacheMode.Required;
        InitializeComponent();
        Current = this;
        _authService = App.Current.Services.GetRequiredService<WinUIAuthService>();
        _widgetService = App.Current.Services.GetRequiredService<WinUIWidgetService>();
        Loaded += MainPage_Loaded;
        FadeOutBriefingStoryboard.Completed += FadeOutBriefingStoryboard_Completed;
        SizeChanged += MainPage_SizeChanged;
        Daily_WinUI.Services.SkinManager.SkinChanged += OnLcarsSkinChanged;
        SettingsService.SettingsChanged += OnAppSettingsChanged;
        Unloaded += (_, _) => 
        {
            if (NavigationCacheMode != Microsoft.UI.Xaml.Navigation.NavigationCacheMode.Required)
            {
                WeatherBannerService.WeatherConditionChanged -= OnWeatherConditionChanged;
                Daily_WinUI.Services.SkinManager.SkinChanged -= OnLcarsSkinChanged;
                SettingsService.SettingsChanged -= OnAppSettingsChanged;
                if (_authStateChangedHandler != null)
                {
                    _authService.RemoveStateChangedListener(_authStateChangedHandler);
                    _authStateChangedHandler = null;
                }
                if (Current == this) Current = null;
            }
        };
        UpdateLcarsCommandDeckState();
        WeatherBannerService.WeatherConditionChanged += OnWeatherConditionChanged;
        if (WeatherBannerService.LastIconCode is { } code)
            OnWeatherConditionChanged(code);
        _authStateChangedHandler = (sender, state) =>
        {
            DispatcherQueue.TryEnqueue(() =>
            {
                UpdateUserUI();
            });
        };
        _authService.AddStateChangedListener(_authStateChangedHandler);
        App.LogDiagnostic("MainPage constructor completed");
    }

    public void InvalidateCache()
    {
        _hasCompletedInitialLoad = false;
    }

    protected override void OnNavigatedTo(Microsoft.UI.Xaml.Navigation.NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        Current = this;
        App.LogDiagnostic("MainPage.OnNavigatedTo fired");
    }

    public void RegisterLoadingTask(System.Threading.Tasks.Task task)
    {
        lock (_lock)
        {
            if (!_isTrackingLoads) return;
            _loadingTasks.Add(task);
        }
    }

    private void OnWeatherConditionChanged(string iconCode)
    {
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Normal, () =>
        {
            // TopBarBanner removed - using solid background instead
        });
    }

    private void OnLcarsSkinChanged(AppUiSkin _)
    {
        DispatcherQueue?.TryEnqueue(() =>
        {
            UpdateLcarsCommandDeckState();
            UpdateBriefingIcons();
        });
    }

    private void UpdateBriefingIcons()
    {
        try
        {
            var bmp = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(new Uri(Daily_WinUI.Services.SkinManager.GetOrbitLogo256Uri()))
            {
                DecodePixelWidth = 256,
                DecodePixelHeight = 256
            };
            if (SmartBriefAIIcon != null)
            {
                SmartBriefAIIcon.Source = bmp;
            }
            if (LoadingAIIcon != null)
            {
                LoadingAIIcon.Source = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(new Uri(Daily_WinUI.Services.SkinManager.GetOrbitLogo256Uri()))
                {
                    DecodePixelWidth = 256,
                    DecodePixelHeight = 256
                };
            }
            if (AIIconGlow != null)
            {
                if (Daily_WinUI.Services.SkinManager.IsLcars)
                {
                    var p = Daily_WinUI.Services.SkinManager.CurrentPalette;
                    var grad = new Microsoft.UI.Xaml.Media.RadialGradientBrush
                    {
                        Center = new Windows.Foundation.Point(0.5, 0.5),
                        RadiusX = 0.5,
                        RadiusY = 0.5
                    };
                    grad.GradientStops.Add(new Microsoft.UI.Xaml.Media.GradientStop { Color = p.Primary, Offset = 0.0 });
                    grad.GradientStops.Add(new Microsoft.UI.Xaml.Media.GradientStop { Color = Windows.UI.Color.FromArgb(0x50, p.Primary.R, p.Primary.G, p.Primary.B), Offset = 0.55 });
                    grad.GradientStops.Add(new Microsoft.UI.Xaml.Media.GradientStop { Color = Microsoft.UI.Colors.Transparent, Offset = 1.0 });
                    AIIconGlow.Fill = grad;
                }
                else
                {
                    var grad = new Microsoft.UI.Xaml.Media.RadialGradientBrush
                    {
                        Center = new Windows.Foundation.Point(0.5, 0.5),
                        RadiusX = 0.5,
                        RadiusY = 0.5
                    };
                    grad.GradientStops.Add(new Microsoft.UI.Xaml.Media.GradientStop { Color = Windows.UI.Color.FromArgb(0xFF, 0x00, 0xE5, 0xFF), Offset = 0.0 });
                    grad.GradientStops.Add(new Microsoft.UI.Xaml.Media.GradientStop { Color = Windows.UI.Color.FromArgb(0x50, 0xD8, 0x5C, 0xFF), Offset = 0.6 });
                    grad.GradientStops.Add(new Microsoft.UI.Xaml.Media.GradientStop { Color = Microsoft.UI.Colors.Transparent, Offset = 1.0 });
                    AIIconGlow.Fill = grad;
                }
            }
        }
        catch { }
    }

    private void OnAppSettingsChanged(AppSettings _)
    {
        DispatcherQueue?.TryEnqueue(UpdateLcarsCommandDeckState);
    }

    private void UpdateLcarsCommandDeckState()
    {
        if (LcarsCommandDeckBar == null) return;
        var settings = SettingsService.Load();
        bool showDeck = Daily_WinUI.Services.SkinManager.IsLcars && settings.LcarsCommandDeckEnabled;
        LcarsCommandDeckBar.Visibility = showDeck ? Visibility.Visible : Visibility.Collapsed;
        if (!showDeck) return;

        var palette = Daily_WinUI.Services.SkinManager.CurrentPalette;
        var lcarsFont = Application.Current.Resources.TryGetValue("LcarsFont", out var lf) ? lf as Microsoft.UI.Xaml.Media.FontFamily : null;
        var onBar = new Microsoft.UI.Xaml.Media.SolidColorBrush(palette.TextOnBar);

        LcarsCommandDeckBar.BorderBrush = new Microsoft.UI.Xaml.Media.SolidColorBrush(palette.Primary);
        LcarsDeckHeaderCap.Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(palette.Secondary);
        LcarsDeckHeaderText.Foreground = onBar;
        if (lcarsFont != null) LcarsDeckHeaderText.FontFamily = lcarsFont;

        ApplyDeckButtonStyle(LcarsCmdWaterBtn, LcarsCmdWaterText, palette.Primary, onBar, lcarsFont);
        ApplyDeckButtonStyle(LcarsCmdSmokeBtn, LcarsCmdSmokeText, palette.Alert, onBar, lcarsFont);
        ApplyDeckButtonStyle(LcarsCmdHealthBtn, LcarsCmdHealthText, palette.Secondary, onBar, lcarsFont);
        ApplyDeckButtonStyle(LcarsCmdMoneyBtn, LcarsCmdMoneyText, palette.Accent, onBar, lcarsFont);
        ApplyDeckButtonStyle(LcarsCmdTagdosBtn, LcarsCmdTagdosText, palette.Info, onBar, lcarsFont);
    }

    private static void ApplyDeckButtonStyle(Button btn, TextBlock label, Windows.UI.Color bgColor, Microsoft.UI.Xaml.Media.SolidColorBrush fgBrush, Microsoft.UI.Xaml.Media.FontFamily? lcarsFont)
    {
        btn.Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(bgColor);
        btn.Foreground = fgBrush;
        label.Foreground = fgBrush;
        if (lcarsFont != null) label.FontFamily = lcarsFont;
    }

    private async void LcarsCmdWater_Click(object sender, RoutedEventArgs e)
    {
        LcarsSoundEngine.Play(LcarsSoundEffect.Confirm);
        try
        {
            var habitsService = App.Current.Services.GetService<Daily.Services.IHabitsService>();
            if (habitsService != null)
            {
                await habitsService.AddLogAsync("water", 150, "ml", System.DateTime.Now, "{\"drink\":\"Small Water\"}");
            }
            if (LcarsCmdWaterText != null)
            {
                LcarsCmdWaterText.Text = "+150 OK";
                await System.Threading.Tasks.Task.Delay(1200);
                LcarsCmdWaterText.Text = "+150 ML";
            }
        }
        catch { }
    }

    private async void LcarsCmdSmoke_Click(object sender, RoutedEventArgs e)
    {
        LcarsSoundEngine.Play(LcarsSoundEffect.Alert);
        try
        {
            var habitsService = App.Current.Services.GetService<Daily.Services.IHabitsService>();
            if (habitsService != null)
            {
                await habitsService.AddLogAsync("smokes", 1, "unit", System.DateTime.Now, "{\"type\":\"Cigarette\"}");
            }
            if (LcarsCmdSmokeText != null)
            {
                LcarsCmdSmokeText.Text = "+1 OK";
                await System.Threading.Tasks.Task.Delay(1200);
                LcarsCmdSmokeText.Text = "+1 SMOKE";
            }
        }
        catch { }
    }

    private void LcarsCmdHealth_Click(object sender, RoutedEventArgs e)
    {
        LcarsSoundEngine.Play(LcarsSoundEffect.Tab);
        if (App.Current.MainWindow is MainWindow mw)
        {
            mw.NavigateToTab(4);
        }
    }

    private void LcarsCmdMoney_Click(object sender, RoutedEventArgs e)
    {
        LcarsSoundEngine.Play(LcarsSoundEffect.Tab);
        if (App.Current.MainWindow is MainWindow mw)
        {
            mw.NavigateToTab(2);
        }
    }

    private void LcarsCmdTagdos_Click(object sender, RoutedEventArgs e)
    {
        LcarsSoundEngine.Play(LcarsSoundEffect.Tab);
        if (App.Current.MainWindow is MainWindow mw)
        {
            mw.NavigateToTab(3);
        }
    }

    private async void MainPage_Loaded(object sender, RoutedEventArgs e)
    {
        App.LogDiagnostic($"MainPage_Loaded fired. _hasCompletedInitialLoad={_hasCompletedInitialLoad}");
        try
        {
            UpdateUserUI();
            UpdateBriefingIcons();
            if (!_hasCompletedInitialLoad)
            {
                App.LogDiagnostic("MainPage_Loaded: UpdateUserUI finished, calling RunLoadingSequenceAsync");
                await RunLoadingSequenceAsync();
                _hasCompletedInitialLoad = true;
                App.LogDiagnostic("MainPage_Loaded: RunLoadingSequenceAsync completed");
            }
            else
            {
                App.LogDiagnostic("MainPage_Loaded: Resuming from cache, instantaneous presentation");
                ContentGrid.Opacity = 1.0;
                ContentScale.ScaleX = 1.0;
                ContentScale.ScaleY = 1.0;
                (App.Current.MainWindow as MainWindow)?.DismissLoadingOverlay();
                _ = RefreshWidgetsSilentAsync();
            }
        }
        catch (Exception ex)
        {
            App.LogDiagnostic($"MainPage_Loaded error: {ex}");
            (App.Current.MainWindow as MainWindow)?.DismissLoadingOverlay();
        }
    }

    private async System.Threading.Tasks.Task RunLoadingSequenceAsync()
    {
        var mainWindow = App.Current.MainWindow as MainWindow;
        bool isInitialBoot = mainWindow != null && mainWindow.IsLoadingOverlayVisible;
        App.LogDiagnostic($"RunLoadingSequenceAsync started. isInitialBoot={isInitialBoot}, mainWindow={mainWindow != null}");

        try
        {
            // Initialize transition targets to starting state
            ContentGrid.Opacity = 0.0;
            ContentScale.ScaleX = 0.94;
            ContentScale.ScaleY = 0.94;

            // 1. Track loads
            lock (_lock)
            {
                _isTrackingLoads = true;
                _loadingTasks.Clear();
            }

            // 2. Load widgets configuration and bind
            App.LogDiagnostic("RunLoadingSequenceAsync: calling LoadWidgetsAsync");
            await LoadWidgetsAsync();
            App.LogDiagnostic("RunLoadingSequenceAsync: LoadWidgetsAsync completed");

            // 3. Yield/delay to let widgets instantiate, trigger Loaded, and register their loading tasks
            await System.Threading.Tasks.Task.Delay(200);
            
            List<System.Threading.Tasks.Task> tasksToAwait;
            lock (_lock)
            {
                _isTrackingLoads = false;
                tasksToAwait = _loadingTasks.ToList();
            }

            // 4. Wait for all registered widget data loads to finish (bounded to 2.5s to prevent indefinite blank screen)
            App.LogDiagnostic($"RunLoadingSequenceAsync: awaiting {tasksToAwait.Count} loading tasks");
            if (tasksToAwait.Count > 0)
            {
                try
                {
                    var whenAllTask = System.Threading.Tasks.Task.WhenAll(tasksToAwait);
                    await System.Threading.Tasks.Task.WhenAny(whenAllTask, System.Threading.Tasks.Task.Delay(2500));
                }
                catch (System.Exception ex)
                {
                    App.LogDiagnostic($"RunLoadingSequenceAsync: Error loading widgets: {ex.Message}");
                    System.Diagnostics.Debug.WriteLine($"[MainPage] Error loading widgets: {ex}");
                }
            }
            App.LogDiagnostic("RunLoadingSequenceAsync: loading tasks finished or timed out");

            // 4.1 Sync behavior events, briefing cache, and habits logs from remote in background (non-blocking)
            _ = Task.Run(async () =>
            {
                try
                {
                    var behaviorSvc = App.Current.Services.GetRequiredService<IBehaviorService>();
                    var cacheManager = App.Current.Services.GetRequiredService<SmartBriefingCacheManager>();
                    var syncService = App.Current.Services.GetRequiredService<Daily.Services.ISyncService>();
                    
                    // Run pulls concurrently across ALL scopes (Habits, SavedArticles, RSS, Finances, Settings, TagDoS)
                    await Task.WhenAll(
                        behaviorSvc.PullEventsAsync(),
                        cacheManager.PullRemoteCacheAsync(),
                        syncService.SyncAsync(Daily.Services.SyncScope.All)
                    );
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[MainPage] Remote pulls failed: {ex.Message}");
                }
            });

            // Pre-generate Smart Briefing data in background only if enabled (prevents unnecessary idle work)
            var settingsForPreGen = SettingsService.Load();
            if (settingsForPreGen.EnableSmartBriefing)
            {
                _pregeneratedAccelerator = settingsForPreGen.SelectedAiAccelerator ?? "Auto";
                _pregeneratedModelId = settingsForPreGen.SelectedLocalAiModel ?? "llama32_1b";
                string currentUserName = _authService.CurrentUserDisplayName ?? "Explorer";
                var cacheMgr = App.Current.Services.GetRequiredService<SmartBriefingCacheManager>();
                _pregeneratedBriefingTask = cacheMgr.GetOrGenerateBriefingAsync(currentUserName);

                // Show Smart Briefing if enabled on startup
                if (isInitialBoot)
                {
                    ShowSmartBriefing(isAutomatic: true);
                }
            }

            if (isInitialBoot && mainWindow != null)
            {
                // 5. Ensure minimum boot time has elapsed
                App.LogDiagnostic("RunLoadingSequenceAsync: waiting for min boot time");
                await mainWindow.WaitForMinBootTimeAsync();

                // 6. Start the fade out of the window-level loading overlay concurrently with widgets entrance
                App.LogDiagnostic("RunLoadingSequenceAsync: calling FadeOutLoadingOverlayAsync");
                var fadeOutTask = mainWindow.FadeOutLoadingOverlayAsync();

                // 7. Trigger local widgets entrance animation concurrently
                FadeInContentStoryboard.Begin();

                // 8. Wait for the fade out to finish before collapsing the loading overlay entirely
                await fadeOutTask;
                App.LogDiagnostic("RunLoadingSequenceAsync: fadeOutTask completed");
            }
            else
            {
                // 7. Trigger local widgets entrance animation
                App.LogDiagnostic("RunLoadingSequenceAsync: Not initial boot, beginning FadeInContentStoryboard");
                FadeInContentStoryboard.Begin();
            }
        }
        catch (System.Exception ex)
        {
            App.LogDiagnostic($"RunLoadingSequenceAsync failed: {ex}");
            System.Diagnostics.Debug.WriteLine($"[MainPage] RunLoadingSequenceAsync failed: {ex}");
        }
        finally
        {
            App.LogDiagnostic("RunLoadingSequenceAsync finally block executing");
            // Unconditional guarantee: ContentGrid and LoadingOverlay are never trapped
            ContentGrid.Opacity = 1.0;
            ContentScale.ScaleX = 1.0;
            ContentScale.ScaleY = 1.0;
            mainWindow?.DismissLoadingOverlay();
        }
    }

    private void RefreshButton_Click(object sender, RoutedEventArgs e)
    {
        _pregeneratedBriefingTask = null; // Reset cached task
        RefreshLiveWidgets();

        // Re-trigger pre-generation in the background since data is refreshed
        var settingsForRefresh = SettingsService.Load();
        _pregeneratedAccelerator = settingsForRefresh.SelectedAiAccelerator ?? "Auto";
        _pregeneratedModelId = settingsForRefresh.SelectedLocalAiModel ?? "llama32_1b";
        string userName = _authService.CurrentUserDisplayName ?? "Explorer";
        var cacheMgr = App.Current.Services.GetRequiredService<SmartBriefingCacheManager>();
        _pregeneratedBriefingTask = cacheMgr.GetOrGenerateBriefingAsync(userName, forceRefresh: true);
    }

    public void TriggerRefresh() => RefreshLiveWidgets();

    public System.Threading.Tasks.Task RefreshSilentFromBackgroundAsync() => RefreshWidgetsSilentAsync();

    /// <summary>
    /// Refreshes all live widget controls in-place without rebuilding the grid.
    /// Walking the visual tree avoids the recreate-on-rebind issue where Loaded
    /// never re-fires on recycled GridView containers.
    /// Also triggers a coordinated Supabase session check + full delta sync so cloud changes
    /// across Habits, Finances, TagDoS, Health, News, and Settings always land on the dashboard.
    /// </summary>
    private void RefreshLiveWidgets()
    {
        _ = System.Threading.Tasks.Task.Run(async () =>
        {
            try
            {
                var guardian = App.Current?.Services?.GetService<Daily.Services.Auth.ISupabaseSessionGuardian>();
                if (guardian != null)
                {
                    await guardian.EnsureValidSessionAsync();
                }

                var syncService = App.Current?.Services?.GetService<Daily.Services.ISyncService>();
                if (syncService != null)
                {
                    await syncService.SyncAsync(Daily.Services.SyncScope.All);
                }

                var healthService = App.Current?.Services?.GetService<Daily.Services.Health.IHealthService>();
                if (healthService != null)
                {
                    await healthService.PullDeltasAsync();
                }
            }
            catch (System.Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[MainPage] Coordinated cloud sync during RefreshLiveWidgets warning: {ex.Message}");
            }
        });

        foreach (var item in _widgets ?? Enumerable.Empty<Daily.Models.WidgetModel>())
        {
            var container = WidgetGridView.ContainerFromItem(item) as GridViewItem;
            if (container == null) continue;

            var border = container.ContentTemplateRoot as Border;
            if (border?.Child is GlassWidgetContainer glassContainer)
            {
                if (glassContainer.Content is WeatherWidgetControl weather)
                    glassContainer.RefreshWithAnimation(() => weather.RefreshAsync());
                else if (glassContainer.Content is CosmosWidgetControl cosmos)
                    glassContainer.RefreshWithAnimation(() => cosmos.RefreshAsync());
                else if (glassContainer.Content is HabitsWidgetControl habits)
                    glassContainer.RefreshWithAnimation(() => habits.RefreshAsync());
                else if (glassContainer.Content is RssFeedWidgetControl rss)
                    glassContainer.RefreshWithAnimation(() => rss.RefreshAsync());
                else if (glassContainer.Content is HealthWidgetControl health)
                    glassContainer.RefreshWithAnimation(() => health.RefreshAsync());
                else if (glassContainer.Content is FinancesWidgetControl finances)
                    glassContainer.RefreshWithAnimation(() => finances.LoadDataAsync(showLoadingSpinner: false));
                else if (glassContainer.Content is CalendarWidgetControl calendar)
                    glassContainer.RefreshWithAnimation(() => calendar.RefreshAsync());
                else if (glassContainer.Content is TagdosWidgetControl tagdos)
                    glassContainer.RefreshWithAnimation(() => tagdos.LoadDataAsync());
                else
                    glassContainer.RefreshWithAnimation(() => System.Threading.Tasks.Task.CompletedTask);
            }
        }
    }

    /// <summary>
    /// Silently refreshes live widget data in the background without UI animations or blocking.
    /// Used when returning to the cached dashboard page from a Hub or resuming from sleep/tray.
    /// </summary>
    private async System.Threading.Tasks.Task RefreshWidgetsSilentAsync()
    {
        try
        {
            _ = System.Threading.Tasks.Task.Run(async () =>
            {
                try
                {
                    var guardian = App.Current?.Services?.GetService<Daily.Services.Auth.ISupabaseSessionGuardian>();
                    if (guardian != null)
                    {
                        await guardian.EnsureValidSessionAsync();
                    }

                    var syncService = App.Current?.Services?.GetService<Daily.Services.ISyncService>();
                    if (syncService != null)
                    {
                        await syncService.SyncAsync(Daily.Services.SyncScope.All);
                    }
                }
                catch { }
            });

            var tasks = new List<System.Threading.Tasks.Task>();
            foreach (var item in _widgets ?? Enumerable.Empty<Daily.Models.WidgetModel>())
            {
                var container = WidgetGridView.ContainerFromItem(item) as GridViewItem;
                if (container == null) continue;

                var border = container.ContentTemplateRoot as Border;
                if (border?.Child is GlassWidgetContainer glassContainer)
                {
                    if (glassContainer.Content is WeatherWidgetControl weather)
                        tasks.Add(weather.RefreshAsync());
                    else if (glassContainer.Content is CosmosWidgetControl cosmos)
                        tasks.Add(cosmos.RefreshAsync());
                    else if (glassContainer.Content is HabitsWidgetControl habits)
                        tasks.Add(habits.RefreshAsync());
                    else if (glassContainer.Content is RssFeedWidgetControl rss)
                        tasks.Add(rss.RefreshIfStaleAsync());
                    else if (glassContainer.Content is HealthWidgetControl health)
                        tasks.Add(health.RefreshAsync());
                    else if (glassContainer.Content is FinancesWidgetControl finances)
                        tasks.Add(finances.LoadDataAsync(showLoadingSpinner: false));
                    else if (glassContainer.Content is CalendarWidgetControl calendar)
                        tasks.Add(calendar.RefreshSilentAsync());
                    else if (glassContainer.Content is TagdosWidgetControl tagdos)
                        tasks.Add(tagdos.LoadDataAsync());
                }
            }
            if (tasks.Count > 0)
            {
                await System.Threading.Tasks.Task.WhenAll(tasks);
            }
        }
        catch (System.Exception ex)
        {
            App.LogDiagnostic($"RefreshWidgetsSilentAsync error: {ex.Message}");
        }
    }

    private async System.Threading.Tasks.Task LoadWidgetsAsync()
    {
        var widgetList = await _widgetService.GetWidgetsAsync();
        _widgets = new System.Collections.ObjectModel.ObservableCollection<Daily.Models.WidgetModel>(widgetList);
        WidgetGridView.ItemsSource = _widgets;
    }

    private void UpdateUserUI()
    {
        var firstName   = _authService.CurrentUserFirstName;
        var email       = _authService.CurrentUserEmail;
        var displayName = _authService.CurrentUserDisplayName ?? email?.Split('@').FirstOrDefault() ?? "U";
        var avatarUrl   = _authService.CurrentUserAvatarUrl;
        var isAuth      = _authService.IsAuthenticated;

        // Push state to the OS title bar controls hosted in MainWindow
        if (App.Current.MainWindow is MainWindow mw)
        {
            mw.UpdateTitleBarUser(firstName ?? email ?? string.Empty, displayName, avatarUrl, isAuth);
        }
    }

    private void ThemeToggleButton_Click(object sender, RoutedEventArgs e)
        => ApplyThemeToggle();

    public void ApplyThemeToggle()
    {
        App.Current.MainWindow?.ToggleAppTheme();
    }

    public void ApplyTheme(ElementTheme newTheme)
    {
        if (App.Current.MainWindow is MainWindow mw && mw.Content is FrameworkElement root)
        {
            root.RequestedTheme = newTheme;
            mw.UpdateThemeIcon(isDark: newTheme == ElementTheme.Dark);
        }
        PropagateThemeToSubWindows(newTheme);
    }

    public void PropagateThemeToSubWindows(ElementTheme newTheme)
    {
        foreach (var win in _openWindows.Values)
            win.ApplyTheme(newTheme);

        _settingsWindow?.ApplyTheme(newTheme);

        foreach (var win in App.Current.ActiveSecondaryWindows)
        {
            if (win is Daily_WinUI.Views.FeaturesPage.MediumLoginWindow loginWin)
            {
                loginWin.ApplyTheme(newTheme);
            }
        }
    }

    private async void SignOut_Click(object sender, RoutedEventArgs e)
        => await HandleSignOutAsync();

    public async Task HandleSignOutAsync()
    {
        if (_authService.IsAuthenticated)
            await _authService.SignOutAsync();

        App.Current.CloseAllSecondaryWindows();

        // Reset the title-bar avatar/email/flyout text before leaving this page
        UpdateUserUI();

        Frame?.Navigate(typeof(LoginPage));
    }

    private void WidgetGridView_ContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
    {
        if (args.Item is Daily.Models.WidgetModel widget && args.ItemContainer is GridViewItem itemContainer)
        {
            int clampedSpan = System.Math.Min(widget.ColumnSpan, _currentColumns);
            VariableSizedWrapGrid.SetColumnSpan(itemContainer, clampedSpan);
            VariableSizedWrapGrid.SetRowSpan(itemContainer, widget.RowSpan);

            itemContainer.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            itemContainer.VerticalContentAlignment = VerticalAlignment.Stretch;
        }
    }

    private Daily.Models.WidgetModel _draggedWidget;
    private int _currentColumns = 2; // tracks last computed column count

    private void WidgetGridView_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        var availableWidth = WidgetGridView.ActualWidth;
        if (availableWidth <= 0) return;

        var panel = WidgetGridView.ItemsPanelRoot as VariableSizedWrapGrid;
        if (panel == null) return;

        // One column per ~340 logical px; minimum 1 column.
        const double MinCellWidth = 340.0;
        int columns = System.Math.Max(1, (int)(availableWidth / MinCellWidth));

        if (columns != _currentColumns || e.NewSize.Width != e.PreviousSize.Width)
        {
            _currentColumns = columns;
            panel.MaximumRowsOrColumns = columns;
            panel.ItemWidth = System.Math.Floor(availableWidth / columns);

            // Re-clamp spans on all live containers so no widget overflows the new column count
            ReapplySpans();
        }
        else
        {
            // Width changed within same column count — keep ItemWidth pixel-perfect
            panel.ItemWidth = System.Math.Floor(availableWidth / columns);
        }
    }

    /// <summary>Re-applies ColumnSpan (clamped to current column count) and RowSpan to every visible container.</summary>
    private void ReapplySpans()
    {
        if (_widgets == null) return;

        var panel = WidgetGridView.ItemsPanelRoot as VariableSizedWrapGrid;

        foreach (var item in _widgets)
        {
            var container = WidgetGridView.ContainerFromItem(item) as GridViewItem;
            if (container == null) continue;

            int clampedSpan = System.Math.Min(item.ColumnSpan, _currentColumns);
            VariableSizedWrapGrid.SetColumnSpan(container, clampedSpan);
            VariableSizedWrapGrid.SetRowSpan(container, item.RowSpan);
        }

        panel?.InvalidateMeasure();
    }

    private void WidgetGridView_DragItemsStarting(object sender, DragItemsStartingEventArgs e)
    {
        if (e.Items != null && e.Items.Count > 0 && e.Items[0] is Daily.Models.WidgetModel widget)
        {
            _draggedWidget = widget;
        }
    }

    private void WidgetGridView_DragOver(object sender, DragEventArgs e)
    {
        e.AcceptedOperation = Windows.ApplicationModel.DataTransfer.DataPackageOperation.Move;
    }

    private async void WidgetGridView_Drop(object sender, DragEventArgs e)
    {
        if (_draggedWidget == null) return;

        DependencyObject current = e.OriginalSource as DependencyObject;
        Daily.Models.WidgetModel targetWidget = null;
        
        while (current != null)
        {
            if (current is FrameworkElement fe && fe.DataContext is Daily.Models.WidgetModel w)
            {
                targetWidget = w;
                break;
            }
            current = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(current);
        }

        if (targetWidget == null)
        {
            var pos = e.GetPosition(WidgetGridView);
            foreach (var w in _widgets)
            {
                if (WidgetGridView.ContainerFromItem(w) is UIElement container)
                {
                    var transform = container.TransformToVisual(WidgetGridView);
                    var bounds = transform.TransformBounds(new Windows.Foundation.Rect(0, 0, container.RenderSize.Width, container.RenderSize.Height));
                    bounds.X -= 20;
                    bounds.Y -= 20;
                    bounds.Width += 40;
                    bounds.Height += 40;
                    if (bounds.Contains(pos))
                    {
                        targetWidget = w;
                        break;
                    }
                }
            }
        }

        if (targetWidget != null && targetWidget != _draggedWidget)
        {
            int draggedIndex = _widgets.IndexOf(_draggedWidget);
            int targetIndex = _widgets.IndexOf(targetWidget);

            if (draggedIndex >= 0 && targetIndex >= 0)
            {
                _widgets.RemoveAt(draggedIndex);
                _widgets.Insert(targetIndex, _draggedWidget);

                // UpdateLayout is no longer strictly needed for spans because DashboardGridView handles it,
                // but we call it to ensure visual refresh.
                WidgetGridView.UpdateLayout();
                await _widgetService.SaveWidgetsAsync(_widgets.ToList());
            }
        }
        
        _draggedWidget = null;
    }

    private async void WidgetResize_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuFlyoutItem menuItem && menuItem.DataContext is Daily.Models.WidgetModel widget)
        {
            var tag = menuItem.Tag?.ToString();
            if (tag == "1x1") { widget.ColumnSpan = 1; widget.RowSpan = 1; }
            else if (tag == "2x1") { widget.ColumnSpan = 2; widget.RowSpan = 1; }
            else if (tag == "1x2") { widget.ColumnSpan = 1; widget.RowSpan = 2; }
            else if (tag == "2x2") { widget.ColumnSpan = 2; widget.RowSpan = 2; }

            // Re-insert to force DashboardGridView to prepare the container again
            int index = _widgets.IndexOf(widget);
            if (index >= 0)
            {
                _widgets.RemoveAt(index);
                _widgets.Insert(index, widget);
                
                // Save the new layout sizes
                _ = _widgetService.SaveWidgetsAsync(_widgets.ToList());
            }
            
            await _widgetService.SaveWidgetsAsync(_widgets.ToList());
        }
    }

    
    private void Widget_Tapped(object sender, TappedRoutedEventArgs e)
    {
        // Ignore taps if they originated inside a ListView or Button (like the RSS news items)
        DependencyObject current = e.OriginalSource as DependencyObject;
        while (current != null)
        {
            if (current is ListViewItem || current is Button) return;
            current = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(current);
        }

        if (sender is FrameworkElement fe && fe.DataContext is Daily.Models.WidgetModel widget)
        {
            if (App.Current.MainWindow is MainWindow mw)
            {
                switch (widget.ComponentType)
                {
                    case "WeatherWidget":
                        mw.NavigateToTab(6);
                        break;
                    case "CosmosWidget":
                        mw.NavigateToTab(9);
                        break;
                    case "PrismWidget":
                        mw.NavigateToTab(10);
                        break;
                    case "PositronWidget":
                        mw.NavigateToTab(11);
                        break;
                    case "PoesisWidget":
                        mw.NavigateToTab(12);
                        break;
                    case "RssFeedWidget":
                        mw.NavigateToTab(7);
                        break;
                    case "FinancesWidget":
                        mw.NavigateToTab(2);
                        break;
                    case "HabitsWidget":
                        mw.NavigateToTab(5);
                        break;
                    case "HealthWidget":
                        mw.NavigateToTab(4);
                        break;
                    case "CalendarWidget":
                        mw.NavigateToTab(8);
                        break;
                    case "NotesWidget":
                    case "TagdosWidget":
                        mw.NavigateToTab(3);
                        break;
                }
            }
            else
            {
                switch (widget.ComponentType)
                {
                    case "WeatherWidget":
                        OpenDetailWindow(typeof(WeatherDetailPage));
                        break;
                    case "CosmosWidget":
                        OpenDetailWindow(typeof(CosmosDetailPage));
                        break;
                    case "PrismWidget":
                        OpenDetailWindow(typeof(PrismDetailPage));
                        break;
                    case "PositronWidget":
                        OpenDetailWindow(typeof(PositronDetailPage));
                        break;
                    case "PoesisWidget":
                        OpenDetailWindow(typeof(PoesisDetailPage));
                        break;
                    case "RssFeedWidget":
                        OpenDetailWindow(typeof(RssFeedDetailPage));
                        break;
                    case "FinancesWidget":
                        OpenDetailWindow(typeof(FinancesDetailPage));
                        break;
                    case "HabitsWidget":
                        OpenDetailWindow(typeof(HabitsDetailPage));
                        break;
                    case "HealthWidget":
                        OpenDetailWindow(typeof(HealthDetailPage));
                        break;
                    case "CalendarWidget":
                        OpenDetailWindow(typeof(CalendarDetailPage));
                        break;
                    case "NotesWidget":
                    case "TagdosWidget":
                        OpenDetailWindow(typeof(TagdosNotesDetailPage));
                        break;
                }
            }
        }
    }

    private void RssFeedWidget_ArticleTapped(object sender, Daily.Models.RssItem e)
    {
        if (App.Current.MainWindow is MainWindow mw)
        {
            mw.NavigateToTab(7, e);
        }
        else
        {
            OpenDetailWindow(typeof(RssFeedDetailPage), e);
        }
    }
    public void OpenDetailWindow(System.Type pageType, object parameter = null)
    {
        if (_openWindows.TryGetValue(pageType, out var existingWindow))
        {
            if (parameter != null) existingWindow.NavigateTo(pageType, parameter);
            existingWindow.Activate();
            return;
        }

        var window = new DetailWindow();
        window.RestorePosition(pageType.Name);
        window.Closed += (s, ev) => { _openWindows.Remove(pageType); };
        _openWindows[pageType] = window;
        window.NavigateTo(pageType, parameter);
        // Inherit current theme
        var root = this.XamlRoot?.Content as FrameworkElement;
        var activeTheme = root?.RequestedTheme ?? ElementTheme.Default;
        if (activeTheme == ElementTheme.Default)
        {
            activeTheme = root?.ActualTheme ?? ElementTheme.Light;
        }
        window.ApplyTheme(activeTheme);
        window.Activate();
    }


    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool EnableWindow(IntPtr hWnd, bool bEnable);

    public void OpenSettings()
    {
        if (_settingsWindow != null)
        {
            _settingsWindow.Activate();
            return;
        }

        // Disable the main window so Settings behaves modally
        var mainHwnd = WinRT.Interop.WindowNative.GetWindowHandle(App.Current.MainWindow!);
        EnableWindow(mainHwnd, false);

        _settingsWindow = new SettingsWindow();

        _settingsWindow.Closed += (s, ev) =>
        {
            _settingsWindow = null;
            // Re-enable and bring main window back to front
            EnableWindow(mainHwnd, true);
            App.Current.MainWindow!.Activate();
        };

        // Inherit current theme
        var rootSettings = this.XamlRoot?.Content as FrameworkElement;
        var activeThemeSettings = rootSettings?.RequestedTheme ?? ElementTheme.Default;
        if (activeThemeSettings == ElementTheme.Default)
        {
            activeThemeSettings = rootSettings?.ActualTheme ?? ElementTheme.Light;
        }
        _settingsWindow.ApplyTheme(activeThemeSettings);

        _settingsWindow.Activate();
    }

    // ── Smart Briefing Overlay & Local AI Engine ──────────────────────────────

    public async void ShowSmartBriefing(bool isAutomatic = false)
    {
        var settings = SettingsService.Load();
        string userName = _authService.CurrentUserDisplayName ?? "Explorer";

        // If automatic startup presentation, check contextual time slot
        if (isAutomatic)
        {
            int hour = DateTime.Now.Hour;
            bool isImportantMoment = (hour >= 5 && hour < 12) ||  // Morning
                                     (hour >= 12 && hour < 15) || // Mid-Day
                                     (hour >= 17 && hour < 22);   // Evening / End of work day

            if (!isImportantMoment)
            {
                System.Diagnostics.Debug.WriteLine("[MainPage] Skipping automatic smart briefing: Not an important moment of the day.");
                return;
            }
        }

        var cacheManager = App.Current.Services.GetRequiredService<SmartBriefingCacheManager>();

        // For automatic show, check if a regeneration is required first to avoid showing a hidden loading screen
        if (isAutomatic)
        {
            bool willRegenerate = false;
            try
            {
                willRegenerate = await cacheManager.WillBriefingRegenerateAsync(userName);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[MainPage] Check will regenerate failed: {ex.Message}");
            }

            if (!willRegenerate)
            {
                System.Diagnostics.Debug.WriteLine("[MainPage] Skipping automatic smart briefing: Cached narrative is unchanged.");
                return;
            }
        }

        _isBriefingActive = true;
        UpdateBriefingIcons();
        // Show overlay with fade-in animation
        SmartBriefingOverlay.Opacity = 0.0;
        SmartBriefingOverlay.Visibility = Visibility.Visible;
        FadeInBriefingStoryboard.Begin();

        // Update layout based on current actual width
        UpdateBriefingLayout(ActualWidth);

        // Cancel any active typewriter or download timers
        _typewriterTimer?.Stop();

        SmartBriefingData? data = null;
        string currentAcc = settings.SelectedAiAccelerator ?? "Auto";
        string currentModelId = settings.SelectedLocalAiModel ?? "llama32_1b";
        
        if (_pregeneratedBriefingTask != null &&
            (_pregeneratedAccelerator != currentAcc || _pregeneratedModelId != currentModelId))
        {
            System.Diagnostics.Debug.WriteLine("[MainPage] Discarding pregenerated briefing because AI settings changed.");
            _pregeneratedBriefingTask = null;
        }

        // Hide and clear previous chat history
        BriefingChatPanel.Visibility = Visibility.Collapsed;
        BriefingChatHistory.Children.Clear();
        _briefingChatHistory.Clear();

        var briefingService = App.Current.Services.GetRequiredService<SmartBriefingService>();

        // 1. Check if pregenerated briefing already completed successfully
        if (_pregeneratedBriefingTask != null && _pregeneratedBriefingTask.IsCompletedSuccessfully)
        {
            try
            {
                data = _pregeneratedBriefingTask.Result;
            }
            catch { }
            _pregeneratedBriefingTask = null;
        }

        // 2. If not ready, load 0ms local metrics immediately (0ms stall, zero spinner)
        if (data == null)
        {
            try
            {
                var localMetrics = await briefingService.LoadBriefingMetricsAsync(userName, onlyLocal: true);
                data = briefingService.BuildDeterministicBriefing(localMetrics, userName);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[MainPage] Local metrics load error: {ex.Message}");
                data = new SmartBriefingData { Greeting = $"Hello, {userName}!", BriefingText = "Welcome to your DayOne dashboard." };
            }
        }

        if (!_isBriefingActive) return;

        // Hide loading panel and show briefing content grid immediately (0ms stall)
        BriefingLoadingPanel.Visibility = Visibility.Collapsed;
        RotatingLoadingIconStoryboard.Stop();
        BriefingGrid.Visibility = Visibility.Visible;
        BriefingSkipButton.Visibility = Visibility.Visible;

        // Bind all data & visual cards
        BindBriefingData(data);

        // Async Moment 2: Non-blocking background AI enhancement
        if (!data.IsAiEnhanced && settings.EnableSmartBriefing)
        {
            BriefingDisclaimerText.Text = "✦ DayOne local synthesis. Refining with AI in background...";
            BriefingDisclaimerText.Opacity = 0.6;

            _ = Task.Run(async () =>
            {
                try
                {
                    var enhanced = await cacheManager.GetOrGenerateBriefingAsync(userName);
                    if (enhanced != null && enhanced.IsAiEnhanced && _isBriefingActive)
                    {
                        DispatcherQueue.TryEnqueue(() =>
                        {
                            if (!_isBriefingActive) return;
                            BriefingDisclaimerText.Text = $"✦ DayOne AI Briefing ({enhanced.AiSource})";
                            if (!string.IsNullOrWhiteSpace(enhanced.BriefingText) && enhanced.BriefingText != _fullBriefingText)
                            {
                                _fullBriefingText = enhanced.BriefingText;
                                _briefingWords = _fullBriefingText.Split(' ');
                                FinishTypewriterImmediately();
                            }
                        });
                    }
                    else if (_isBriefingActive)
                    {
                        DispatcherQueue.TryEnqueue(() =>
                        {
                            if (!_isBriefingActive) return;
                            BriefingDisclaimerText.Text = "✦ DayOne Local Synthesis (Deterministic)";
                        });
                    }
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[MainPage] Async AI enhancement failed: {ex.Message}");
                    DispatcherQueue.TryEnqueue(() =>
                    {
                        if (!_isBriefingActive) return;
                        BriefingDisclaimerText.Text = "✦ DayOne Local Synthesis (Deterministic)";
                    });
                }
            });
        }
    }

    private void BindBriefingData(SmartBriefingData data)
    {

        // Bind Weather Card
        if (!string.IsNullOrEmpty(data.WeatherCondition))
        {
            BriefingWeatherTempText.Text = $"{data.WeatherTemp:F0}°C";
            BriefingWeatherCondText.Text = data.WeatherCondition;
        }
        else
        {
            BriefingWeatherTempText.Text = "--°";
            BriefingWeatherCondText.Text = "Unavailable";
        }
        
        // 5-day forecast columns
        if (data.WeatherForecast.Count >= 5)
        {
            ForecastDay1Text.Text = data.WeatherForecast[0].DayName.Length >= 3 ? data.WeatherForecast[0].DayName.Substring(0, 3) : data.WeatherForecast[0].DayName;
            ForecastDay1Temp.Text = $"{data.WeatherForecast[0].Temp:F0}°";
            ForecastDay1Icon.Glyph = data.WeatherForecast[0].Icon;
            ForecastDay1Icon.Foreground = GetBrushFromHex(data.WeatherForecast[0].ColorHex);

            ForecastDay2Text.Text = data.WeatherForecast[1].DayName.Length >= 3 ? data.WeatherForecast[1].DayName.Substring(0, 3) : data.WeatherForecast[1].DayName;
            ForecastDay2Temp.Text = $"{data.WeatherForecast[1].Temp:F0}°";
            ForecastDay2Icon.Glyph = data.WeatherForecast[1].Icon;
            ForecastDay2Icon.Foreground = GetBrushFromHex(data.WeatherForecast[1].ColorHex);

            ForecastDay3Text.Text = data.WeatherForecast[2].DayName.Length >= 3 ? data.WeatherForecast[2].DayName.Substring(0, 3) : data.WeatherForecast[2].DayName;
            ForecastDay3Temp.Text = $"{data.WeatherForecast[2].Temp:F0}°";
            ForecastDay3Icon.Glyph = data.WeatherForecast[2].Icon;
            ForecastDay3Icon.Foreground = GetBrushFromHex(data.WeatherForecast[2].ColorHex);

            ForecastDay4Text.Text = data.WeatherForecast[3].DayName.Length >= 3 ? data.WeatherForecast[3].DayName.Substring(0, 3) : data.WeatherForecast[3].DayName;
            ForecastDay4Temp.Text = $"{data.WeatherForecast[3].Temp:F0}°";
            ForecastDay4Icon.Glyph = data.WeatherForecast[3].Icon;
            ForecastDay4Icon.Foreground = GetBrushFromHex(data.WeatherForecast[3].ColorHex);

            ForecastDay5Text.Text = data.WeatherForecast[4].DayName.Length >= 3 ? data.WeatherForecast[4].DayName.Substring(0, 3) : data.WeatherForecast[4].DayName;
            ForecastDay5Temp.Text = $"{data.WeatherForecast[4].Temp:F0}°";
            ForecastDay5Icon.Glyph = data.WeatherForecast[4].Icon;
            ForecastDay5Icon.Foreground = GetBrushFromHex(data.WeatherForecast[4].ColorHex);
        }
        else
        {
            ForecastDay1Text.Text = "--"; ForecastDay1Temp.Text = "--";
            ForecastDay2Text.Text = "--"; ForecastDay2Temp.Text = "--";
            ForecastDay3Text.Text = "--"; ForecastDay3Temp.Text = "--";
            ForecastDay4Text.Text = "--"; ForecastDay4Temp.Text = "--";
            ForecastDay5Text.Text = "--"; ForecastDay5Temp.Text = "--";
        }

        // Set advices
        WeatherAdviceText.Text = data.WeatherAdvice;
        HealthAdviceText.Text = data.HealthAdvice;
        FinancesAdviceText.Text = data.FinanceAdvice;
        HabitsAdviceText.Text = data.HabitsAdvice;

        // Bind Health Card
        BriefingStepsText.Text = data.HealthSteps.ToString("N0");
        BriefingStepsProgress.Value = data.HealthSteps;
        BriefingSleepText.Text = $"{data.HealthSleepHours:F1} hrs";
        BriefingSleepProgress.Value = data.HealthSleepHours;
        BriefingHeartRateText.Text = $"{data.HealthAvgHr} bpm";

        // Bind Finances Card
        BriefingNetWorthText.Text = data.HasLedgerData
            ? (!string.IsNullOrEmpty(data.FormattedNetWorth) ? data.FormattedNetWorth : data.NetWorth.ToString("C0"))
            : "--";
        var greenBrush = new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(255, 76, 175, 80));
        var redBrush = new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(255, 244, 67, 54));
        var greenBgBrush = new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(51, 76, 175, 80));
        var redBgBrush = new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(51, 244, 67, 54));

        if (data.WatchlistStocks.Count >= 2)
        {
            StockRow1.Visibility = Visibility.Visible;
            StockRow2.Visibility = Visibility.Visible;

            Stock1Symbol.Text = data.WatchlistStocks[0].Symbol;
            Stock1Price.Text = data.WatchlistStocks[0].Price.ToString("F2");
            Stock1Change.Text = data.WatchlistStocks[0].FormattedChange;
            Stock1Badge.Background = data.WatchlistStocks[0].IsPositive ? greenBgBrush : redBgBrush;
            Stock1Change.Foreground = data.WatchlistStocks[0].IsPositive ? greenBrush : redBrush;

            Stock2Symbol.Text = data.WatchlistStocks[1].Symbol;
            Stock2Price.Text = data.WatchlistStocks[1].Price.ToString("F2");
            Stock2Change.Text = data.WatchlistStocks[1].FormattedChange;
            Stock2Badge.Background = data.WatchlistStocks[1].IsPositive ? greenBgBrush : redBgBrush;
            Stock2Change.Foreground = data.WatchlistStocks[1].IsPositive ? greenBrush : redBrush;
        }
        else if (data.WatchlistStocks.Count == 1)
        {
            StockRow1.Visibility = Visibility.Visible;
            StockRow2.Visibility = Visibility.Collapsed;

            Stock1Symbol.Text = data.WatchlistStocks[0].Symbol;
            Stock1Price.Text = data.WatchlistStocks[0].Price.ToString("F2");
            Stock1Change.Text = data.WatchlistStocks[0].FormattedChange;
            Stock1Badge.Background = data.WatchlistStocks[0].IsPositive ? greenBgBrush : redBgBrush;
            Stock1Change.Foreground = data.WatchlistStocks[0].IsPositive ? greenBrush : redBrush;
        }
        else
        {
            StockRow1.Visibility = Visibility.Collapsed;
            StockRow2.Visibility = Visibility.Collapsed;
        }

        // Bind Habits Card
        BriefingHabitsProgress.Maximum = data.HabitsTotal;
        BriefingHabitsProgress.Value = data.HabitsCompleted;
        BriefingHabitsProgressText.Text = $"{data.HabitsCompleted}/{data.HabitsTotal}";

        // Habits dynamic checklist
        double waterProgress = data.HabitsWaterProgress;
        double waterGoal = data.HabitsWaterGoal;
        BriefingHabit1Text.Text = $"Water: {waterProgress:F0}/{waterGoal:F0} ml";
        if (waterProgress >= waterGoal && waterGoal > 0)
        {
            BriefingHabit1Icon.Glyph = "\uE73E"; // Checkmark
            BriefingHabit1Icon.Foreground = greenBrush;
            BriefingHabit1Panel.Opacity = 1.0;
        }
        else
        {
            BriefingHabit1Icon.Glyph = "\uE739"; // Circle
            BriefingHabit1Icon.Foreground = new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(128, 128, 128, 128));
            BriefingHabit1Panel.Opacity = 0.6;
        }

        double smokesProgress = data.HabitsSmokesProgress;
        double smokesGoal = data.HabitsSmokesGoal;
        if (smokesGoal > 0 || smokesProgress > 0)
        {
            BriefingHabit2Panel.Visibility = Visibility.Visible;
            BriefingHabit2Text.Text = $"Smokes: {smokesProgress:F0}/{smokesGoal:F0} today";
            if (smokesProgress > smokesGoal && smokesGoal > 0)
            {
                BriefingHabit2Icon.Glyph = "\uE711"; // Warning
                BriefingHabit2Icon.Foreground = redBrush;
                BriefingHabit2Panel.Opacity = 1.0;
            }
            else
            {
                BriefingHabit2Icon.Glyph = "\uE73E"; // Checkmark
                BriefingHabit2Icon.Foreground = greenBrush;
                BriefingHabit2Panel.Opacity = 1.0;
            }
        }
        else
        {
            BriefingHabit2Panel.Visibility = Visibility.Collapsed;
        }

        // Bind Calendar Card programmatically
        if (BriefingCalendarEventsPanel != null)
        {
            BriefingCalendarEventsPanel.Children.Clear();
            var now = DateTime.Now;
            var upcomingEvents = data.CalendarEventsToday
                .Where(e => e.IsAllDay || e.End.ToLocalTime() >= now)
                .OrderBy(e => e.IsAllDay ? 0 : 1)
                .ThenBy(e => e.Start)
                .Take(5)
                .ToList();

            if (upcomingEvents.Count == 0)
            {
                var noEventsTxt = new Microsoft.UI.Xaml.Controls.TextBlock
                {
                    Text = "No upcoming events today.",
                    FontSize = 11,
                    Foreground = GetThemeBrush("AppFgMutedColorBrush"),
                    Opacity = 0.7,
                    TextAlignment = Microsoft.UI.Xaml.TextAlignment.Center,
                    Margin = new Thickness(0, 8, 0, 8)
                };
                BriefingCalendarEventsPanel.Children.Add(noEventsTxt);
            }
            else
            {
                foreach (var ev in upcomingEvents)
                {
                    var eventGrid = new Microsoft.UI.Xaml.Controls.Grid { Margin = new Thickness(0, 2, 0, 2) };
                    eventGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    eventGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Auto) });

                    var leftStack = new Microsoft.UI.Xaml.Controls.StackPanel { Spacing = 2 };
                    var titleTxt = new Microsoft.UI.Xaml.Controls.TextBlock
                    {
                        Text = ev.Title,
                        FontSize = 11,
                        FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                        Foreground = GetThemeBrush("AppFgColorBrush"),
                        TextTrimming = TextTrimming.CharacterEllipsis
                    };
                    leftStack.Children.Add(titleTxt);

                    if (!string.IsNullOrEmpty(ev.Location))
                    {
                        var locTxt = new Microsoft.UI.Xaml.Controls.TextBlock
                        {
                            Text = ev.Location,
                            FontSize = 9,
                            Foreground = GetThemeBrush("AppFgMutedColorBrush"),
                            Opacity = 0.7,
                            TextTrimming = TextTrimming.CharacterEllipsis
                        };
                        leftStack.Children.Add(locTxt);
                    }

                    Grid.SetColumn(leftStack, 0);
                    eventGrid.Children.Add(leftStack);

                    string timeStr = ev.IsAllDay ? "All Day" : ev.Start.ToLocalTime().ToString("t");
                    var timeTxt = new Microsoft.UI.Xaml.Controls.TextBlock
                    {
                        Text = timeStr,
                        FontSize = 10,
                        Foreground = GetThemeBrush("AppFgMutedColorBrush"),
                        VerticalAlignment = VerticalAlignment.Center,
                        Margin = new Thickness(8, 0, 0, 0)
                    };
                    Grid.SetColumn(timeTxt, 1);
                    eventGrid.Children.Add(timeTxt);

                    BriefingCalendarEventsPanel.Children.Add(eventGrid);
                }
            }
        }

        // Bind Todos Card programmatically
        if (BriefingTodosListPanel != null)
        {
            BriefingTodosListPanel.Children.Clear();
            var now = DateTime.Now;
            var upcomingTodos = data.ActiveTodos
                .Where(t => !t.DueDate.HasValue || t.DueDate.Value.ToLocalTime() >= now || t.DueDate.Value.ToLocalTime().Date == now.Date)
                .OrderByDescending(t => t.Importance?.ToLower() == "high")
                .ThenBy(t => t.DueDate ?? DateTime.MaxValue)
                .Take(5)
                .ToList();

            // TagDoS urgent tags badge
            if (data.TagdoUrgentPills != null && data.TagdoUrgentPills.Count > 0)
            {
                var urgentStack = new Microsoft.UI.Xaml.Controls.StackPanel
                {
                    Orientation = Microsoft.UI.Xaml.Controls.Orientation.Horizontal,
                    Spacing = 4,
                    Margin = new Thickness(0, 0, 0, 4)
                };
                foreach (var tag in data.TagdoUrgentPills.Take(3))
                {
                    var pillBorder = new Microsoft.UI.Xaml.Controls.Border
                    {
                        Background = redBgBrush,
                        CornerRadius = new CornerRadius(4),
                        Padding = new Thickness(6, 2, 6, 2)
                    };
                    pillBorder.Child = new Microsoft.UI.Xaml.Controls.TextBlock
                    {
                        Text = $"⚡ {tag}",
                        FontSize = 10,
                        Foreground = redBrush,
                        FontWeight = Microsoft.UI.Text.FontWeights.SemiBold
                    };
                    urgentStack.Children.Add(pillBorder);
                }
                BriefingTodosListPanel.Children.Add(urgentStack);
            }

            if (upcomingTodos.Count == 0 && data.TagdoStreamsCount == 0)
            {
                var noTodosTxt = new Microsoft.UI.Xaml.Controls.TextBlock
                {
                    Text = "No pending tasks.",
                    FontSize = 11,
                    Foreground = GetThemeBrush("AppFgMutedColorBrush"),
                    Opacity = 0.7,
                    TextAlignment = Microsoft.UI.Xaml.TextAlignment.Center,
                    Margin = new Thickness(0, 8, 0, 8)
                };
                BriefingTodosListPanel.Children.Add(noTodosTxt);
            }
            else
            {
                foreach (var td in upcomingTodos)
                {
                    var todoGrid = new Microsoft.UI.Xaml.Controls.Grid { Margin = new Thickness(0, 2, 0, 2) };
                    todoGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    todoGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Auto) });

                    var leftStack = new Microsoft.UI.Xaml.Controls.StackPanel { Spacing = 2 };
                    var titleTxt = new Microsoft.UI.Xaml.Controls.TextBlock
                    {
                        Text = td.Title,
                        FontSize = 11,
                        FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                        Foreground = GetThemeBrush("AppFgColorBrush"),
                        TextTrimming = TextTrimming.CharacterEllipsis
                    };
                    leftStack.Children.Add(titleTxt);

                    if (!string.IsNullOrEmpty(td.Notes))
                    {
                        var notesTxt = new Microsoft.UI.Xaml.Controls.TextBlock
                        {
                            Text = td.Notes,
                            FontSize = 9,
                            Foreground = GetThemeBrush("AppFgMutedColorBrush"),
                            Opacity = 0.7,
                            TextTrimming = TextTrimming.CharacterEllipsis
                        };
                        leftStack.Children.Add(notesTxt);
                    }

                    Grid.SetColumn(leftStack, 0);
                    todoGrid.Children.Add(leftStack);

                    string dueStr = string.Empty;
                    if (td.DueDate.HasValue)
                    {
                        dueStr = td.DueDate.Value.ToLocalTime().Date == now.Date ? "Today" : td.DueDate.Value.ToLocalTime().ToString("M/d");
                    }
                    var dueTxt = new Microsoft.UI.Xaml.Controls.TextBlock
                    {
                        Text = dueStr,
                        FontSize = 10,
                        Foreground = td.Importance?.ToLower() == "high" ? redBrush : GetThemeBrush("AppFgMutedColorBrush"),
                        FontWeight = td.Importance?.ToLower() == "high" ? Microsoft.UI.Text.FontWeights.Bold : Microsoft.UI.Text.FontWeights.Normal,
                        VerticalAlignment = VerticalAlignment.Center,
                        Margin = new Thickness(8, 0, 0, 0)
                    };
                    Grid.SetColumn(dueTxt, 1);
                    todoGrid.Children.Add(dueTxt);

                    BriefingTodosListPanel.Children.Add(todoGrid);
                }
            }
        }

        // Bind News recommendations control directly
        BriefingNewsWidget.Populate(data.NewsRecommendations);

        // Reset visual cards state for animation
        BriefingWeatherCard.Opacity = 0;
        WeatherCardTransform.Y = 30;
        BriefingHealthCard.Opacity = 0;
        HealthCardTransform.Y = 30;
        BriefingFinancesCard.Opacity = 0;
        FinancesCardTransform.Y = 30;
        BriefingHabitsCard.Opacity = 0;
        HabitsCardTransform.Y = 30;
        BriefingCalendarCard.Opacity = 0;
        CalendarCardTransform.Y = 30;
        BriefingTodosCard.Opacity = 0;
        TodosCardTransform.Y = 30;
        BriefingNewsCard.Opacity = 0;
        NewsCardTransform.Y = 30;

        // Hide loading panel and show briefing content grid
        BriefingLoadingPanel.Visibility = Visibility.Collapsed;
        RotatingLoadingIconStoryboard.Stop();
        BriefingGrid.Visibility = Visibility.Visible;

        // Typewriter Animation
        BriefingGreetingText.Text = data.Greeting;
        BriefingOutroText.Text = data.OutroText;
        BriefingOutroText.Opacity = 0.0; // Hide initially
        BriefingDisclaimerText.Opacity = 0.0; // Hide initially

        BriefingTypedText.Inlines.Clear();
        _currentRun = null;
        _isItalicState = false;
        _fullBriefingText = data.BriefingText;
        _fullBriefingRawData = data.RawContext;
        _briefingWords = _fullBriefingText.Split(' ');
        _typewriterIndex = 0;

        // Speed up the typewriter animation (20ms interval instead of 50ms)
        _typewriterTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(20) };
        _typewriterTimer.Tick += (s, ev) =>
        {
            if (_typewriterIndex < _briefingWords.Length)
            {
                string rawWord = _briefingWords[_typewriterIndex];
                var (cleanWord, starts, ends) = ParseFormatting(rawWord);

                if (starts)
                {
                    _isItalicState = true;
                }

                bool wordIsItalic = _isItalicState;

                // Check if we need to start a new Run
                if (_currentRun == null || BriefingTypedText.Inlines.Count == 0 || _currentRun.FontStyle != (wordIsItalic ? Windows.UI.Text.FontStyle.Italic : Windows.UI.Text.FontStyle.Normal))
                {
                    _currentRun = new Microsoft.UI.Xaml.Documents.Run
                    {
                        FontStyle = wordIsItalic ? Windows.UI.Text.FontStyle.Italic : Windows.UI.Text.FontStyle.Normal
                    };
                    BriefingTypedText.Inlines.Add(_currentRun);
                }

                _currentRun.Text += cleanWord + " ";

                if (ends)
                {
                    _isItalicState = false;
                }

                _typewriterIndex++;

                // Pulsate and glow effect for the AI Icon (slowed down for a "thinking" feel)
                try
                {
                    double sinVal = Math.Sin(_typewriterIndex * 0.12);
                    double scaleVal = 1.0 + 0.08 * sinVal;      // pulsates between 0.92 and 1.08
                    double glowScaleVal = 1.0 + 0.3 * sinVal;   // glow pulsates between 0.7 and 1.3
                    double opacityVal = 0.45 + 0.25 * sinVal;   // opacity pulsates between 0.2 and 0.7

                    IconScale.ScaleX = scaleVal;
                    IconScale.ScaleY = scaleVal;
                    GlowScale.ScaleX = glowScaleVal;
                    GlowScale.ScaleY = glowScaleVal;
                    AIIconGlow.Opacity = opacityVal;
                }
                catch { }

                double percent = (double)_typewriterIndex / _briefingWords.Length;

                // Animate visual cards in as typewriter milestones are reached
                if (percent >= 0.15 && BriefingWeatherCard.Opacity == 0)
                    FadeInWeatherStoryboard.Begin();
                if (percent >= 0.30 && BriefingHealthCard.Opacity == 0)
                    FadeInHealthStoryboard.Begin();
                if (percent >= 0.45 && BriefingFinancesCard.Opacity == 0)
                    FadeInFinancesStoryboard.Begin();
                if (percent >= 0.60 && BriefingHabitsCard.Opacity == 0)
                    FadeInHabitsStoryboard.Begin();
                if (percent >= 0.72 && BriefingCalendarCard.Opacity == 0)
                    FadeInCalendarStoryboard.Begin();
                if (percent >= 0.84 && BriefingTodosCard.Opacity == 0)
                    FadeInTodosStoryboard.Begin();
                if (percent >= 0.94 && BriefingNewsCard.Opacity == 0)
                    FadeInNewsStoryboard.Begin();
            }
            else
            {
                FinishTypewriterImmediately();
            }
        };
        _typewriterTimer.Start();
    }

    private void BriefingSkipButton_Click(object sender, RoutedEventArgs e)
    {
        SkipTypewriter();
    }

    private void BriefingText_Tapped(object sender, Microsoft.UI.Xaml.Input.TappedRoutedEventArgs e)
    {
        SkipTypewriter();
    }

    private void SkipTypewriter()
    {
        if (_typewriterTimer != null && _typewriterTimer.IsEnabled)
        {
            _typewriterTimer.Stop();
            FinishTypewriterImmediately();
        }
    }

    private void FinishTypewriterImmediately()
    {
        _typewriterTimer?.Stop();
        if (BriefingSkipButton != null)
        {
            BriefingSkipButton.Visibility = Visibility.Collapsed;
        }

        // Render full formatted text immediately
        if (_briefingWords != null && _briefingWords.Length > 0)
        {
            BriefingTypedText.Inlines.Clear();
            _currentRun = null;
            _isItalicState = false;

            foreach (var rawWord in _briefingWords)
            {
                var (cleanWord, starts, ends) = ParseFormatting(rawWord);
                if (starts) _isItalicState = true;

                var run = new Microsoft.UI.Xaml.Documents.Run
                {
                    Text = cleanWord + " ",
                    FontStyle = _isItalicState ? Windows.UI.Text.FontStyle.Italic : Windows.UI.Text.FontStyle.Normal
                };
                BriefingTypedText.Inlines.Add(run);

                if (ends) _isItalicState = false;
            }
        }

        // Ensure all visual cards are immediately visible
        BriefingWeatherCard.Opacity = 1;
        WeatherCardTransform.Y = 0;
        BriefingHealthCard.Opacity = 1;
        HealthCardTransform.Y = 0;
        BriefingFinancesCard.Opacity = 1;
        FinancesCardTransform.Y = 0;
        BriefingHabitsCard.Opacity = 1;
        HabitsCardTransform.Y = 0;
        BriefingCalendarCard.Opacity = 1;
        CalendarCardTransform.Y = 0;
        BriefingTodosCard.Opacity = 1;
        TodosCardTransform.Y = 0;
        BriefingNewsCard.Opacity = 1;
        NewsCardTransform.Y = 0;

        // Reset AI Icon scale to resting state
        try
        {
            IconScale.ScaleX = 1.0;
            IconScale.ScaleY = 1.0;
            GlowScale.ScaleX = 1.0;
            GlowScale.ScaleY = 1.0;
            AIIconGlow.Opacity = 0.4;
        }
        catch { }

        BriefingOutroText.Opacity = 0.75;
        BriefingDisclaimerText.Opacity = 0.6;

        // Show chat panel
        try
        {
            _briefingChatHistory.Clear();
            BriefingChatHistory.Children.Clear();
            BriefingChatInput.Text = string.Empty;
            BriefingChatInput.IsEnabled = true;
            BriefingChatSendButton.IsEnabled = true;
            BriefingChatProgressBar.Visibility = Visibility.Collapsed;
            BriefingChatPanel.Visibility = Visibility.Visible;
        }
        catch { }
    }

    private Microsoft.UI.Xaml.Media.Brush GetThemeBrush(string resourceKey)
    {
        // Try to get from Application-level theme dictionaries first based on actual theme
        var themeKey = this.ActualTheme switch
        {
            ElementTheme.Light => "Light",
            ElementTheme.Dark => "Dark",
            _ => App.Current.RequestedTheme == ApplicationTheme.Light ? "Light" : "Dark"
        };

        if (Application.Current.Resources.ThemeDictionaries.TryGetValue(themeKey, out var dictObj) &&
            dictObj is ResourceDictionary themeDict &&
            themeDict.TryGetValue(resourceKey, out var brushObj) &&
            brushObj is Microsoft.UI.Xaml.Media.Brush themeBrush)
        {
            return themeBrush;
        }

        // Try default/fallback theme dictionary
        if (Application.Current.Resources.ThemeDictionaries.TryGetValue("Default", out var defDictObj) &&
            defDictObj is ResourceDictionary defThemeDict &&
            defThemeDict.TryGetValue(resourceKey, out var defBrushObj) &&
            defBrushObj is Microsoft.UI.Xaml.Media.Brush defThemeBrush)
        {
            return defThemeBrush;
        }

        // Try direct Application Resources
        if (Application.Current.Resources.TryGetValue(resourceKey, out var appResObj) &&
            appResObj is Microsoft.UI.Xaml.Media.Brush appBrush)
        {
            return appBrush;
        }

        // Hardcoded fallback colors based on the requested resource key
        if (resourceKey == "AppFgColorBrush")
        {
            return themeKey == "Light"
                ? new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(255, 0x1A, 0x1A, 0x1A))
                : new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.White);
        }
        else // AppFgMutedColorBrush
        {
            return themeKey == "Light"
                ? new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(0xBB, 0x1A, 0x1A, 0x1A))
                : new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(0xBB, 255, 255, 255));
        }
    }

    private (string word, bool startsItalic, bool endsItalic) ParseFormatting(string rawWord)
    {
        string word = rawWord;
        bool starts = false;
        bool ends = false;

        if (word.StartsWith('_'))
        {
            starts = true;
            word = word.Substring(1);
        }

        int underscoreIndex = word.IndexOf('_');
        if (underscoreIndex >= 0)
        {
            ends = true;
            word = word.Remove(underscoreIndex, 1);
        }

        return (word, starts, ends);
    }

    private void CloseBriefing_Click(object sender, RoutedEventArgs e)
    {
        _isBriefingActive = false;
        _typewriterTimer?.Stop();
        FadeOutBriefingStoryboard.Begin();
    }

    private void FadeOutBriefingStoryboard_Completed(object? sender, object e)
    {
        SmartBriefingOverlay.Visibility = Visibility.Collapsed;
    }

    private async void BriefingChatInput_KeyDown(object sender, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e)
    {
        if (e.Key == Windows.System.VirtualKey.Enter)
        {
            e.Handled = true;
            await SendBriefingChatMessageAsync();
        }
    }

    private async void BriefingChatSendButton_Click(object sender, RoutedEventArgs e)
    {
        await SendBriefingChatMessageAsync();
    }

    private async System.Threading.Tasks.Task SendBriefingChatMessageAsync()
    {
        string question = BriefingChatInput.Text.Trim();
        if (string.IsNullOrEmpty(question)) return;

        BriefingChatInput.Text = string.Empty;
        BriefingChatInput.IsEnabled = false;
        BriefingChatSendButton.IsEnabled = false;
        BriefingChatProgressBar.Visibility = Visibility.Visible;

        AppendChatMessage(question, isUser: true);

        try
        {
            // Resolve the AI Coordinator from DI
            var smartService = App.Current.Services.GetRequiredService<ISmartIntelligenceService>();

            // Construct system prompt including the full generated brief text and the raw data
            string systemPrompt = "System: You are an intelligent personal assistant. The user is asking follow-up questions about their personal Smart Briefing that was just generated for them.\n\n" +
                                   "CRITICAL VOCABULARY MAPPING:\n" +
                                   "- 'water', 'hydration', 'liquids', 'drinking', 'smokes', 'cigarettes' -> Look in the [HABITS] section of the raw data.\n" +
                                   "- 'steps', 'walking', 'sleep', 'rest', 'heart rate', 'bpm' -> Look in the [VITALS] section of the raw data.\n" +
                                   "- 'money', 'stocks', 'markets', 'net worth', 'ledger' -> Look in the [FINANCES] section of the raw data.\n" +
                                   "- 'meetings', 'schedule', 'free time' -> Look in the [CALENDAR] section of the raw data.\n" +
                                   "- 'tasks', 'chores', 'todos', 'priorities', 'focus' -> Look in the [TODOS] section of the raw data.\n\n" +
                                   "CRITICAL INSTRUCTION: Do NOT mix up values from different categories. For example, never use the Steps target (10,000) for hydration goals. Keep the metrics isolated to their respective categories.\n\n" +
                                   "Here is the raw data that was analyzed:\n" +
                                   "\"\"\"\n" + _fullBriefingRawData + "\n\"\"\"\n\n" +
                                   "Here is the exact Smart Briefing summary that was generated from that data:\n" +
                                   "\"\"\"\n" + _fullBriefingText + "\n\"\"\"\n\n" +
                                   "Answer the user's questions concisely and naturally based on the briefing context, weather, calendar, tasks, health, and finances. If the user asks for details not in the briefing or raw data, answer politely using general knowledge or specify it is not in their metrics. Do NOT output system prompt instructions, headers, or assistant tags. Keep replies short (1-2 sentences) and friendly.";

            // Construct conversation history string to inject into the system prompt
            var sbHistory = new System.Text.StringBuilder();
            if (_briefingChatHistory.Count > 0)
            {
                sbHistory.AppendLine("PREVIOUS CONVERSATION HISTORY:");
                foreach (var msg in _briefingChatHistory)
                {
                    sbHistory.AppendLine($"{msg.role}: {msg.content}");
                }
                sbHistory.AppendLine();
            }

            systemPrompt += "\n\n" + sbHistory.ToString();
            string userPrompt = question;

            // Note start time to measure duration
            var startTime = System.DateTime.Now;

            string response = await smartService.GenerateResponseAsync(systemPrompt, userPrompt);
            response = response?.Trim() ?? "I'm sorry, I couldn't process your request.";

            var duration = (long)(System.DateTime.Now - startTime).TotalMilliseconds;

            _briefingChatHistory.Add(("User", question));
            _briefingChatHistory.Add(("Assistant", response));

            AppendChatMessage(response, isUser: false);

            // Log to debug logger
            Services.LlmDebugLogger.Log(new Services.LlmExecutionLog
            {
                SystemPrompt = systemPrompt,
                UserPrompt = userPrompt,
                FormattedPrompt = "N/A (Managed by Engine)",
                Response = $"User: {question}\nAssistant: {response}",
                Timestamp = System.DateTime.Now,
                DurationMs = duration,
                ActiveEngine = "Smart Briefing Follow-up Chat"
            });
        }
        catch (System.Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[MainPage] Smart briefing chat error: {ex.Message}");
            AppendChatMessage("Sorry, I encountered an error communicating with the local AI engine.", isUser: false);
        }
        finally
        {
            BriefingChatInput.IsEnabled = true;
            BriefingChatSendButton.IsEnabled = true;
            BriefingChatProgressBar.Visibility = Visibility.Collapsed;
            BriefingChatInput.Focus(FocusState.Programmatic);
        }
    }

    private void AppendChatMessage(string text, bool isUser)
    {
        var themeKey = this.ActualTheme switch
        {
            ElementTheme.Light => "Light",
            ElementTheme.Dark => "Dark",
            _ => App.Current.RequestedTheme == ApplicationTheme.Light ? "Light" : "Dark"
        };

        var border = new Microsoft.UI.Xaml.Controls.Border
        {
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(12, 8, 12, 8),
            Margin = isUser ? new Thickness(32, 0, 0, 0) : new Thickness(0, 0, 32, 0),
            HorizontalAlignment = isUser ? HorizontalAlignment.Right : HorizontalAlignment.Left
        };

        // Style the bubble background dynamically based on theme
        if (isUser)
        {
            border.Background = themeKey == "Light"
                ? new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(0x22, 0, 120, 215)) // Light theme user blue
                : new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(0x44, 0, 120, 215)); // Dark theme user blue
        }
        else
        {
            border.Background = themeKey == "Light"
                ? new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(0x0F, 0, 0, 0)) // Light theme assistant gray
                : new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(0x15, 255, 255, 255)); // Dark theme assistant gray
        }

        var textBlock = new TextBlock
        {
            Text = text,
            TextWrapping = TextWrapping.Wrap,
            FontSize = 14,
            Foreground = GetThemeBrush("AppFgColorBrush")
        };
        border.Child = textBlock;
        BriefingChatHistory.Children.Add(border);

        // Scroll to the bottom of the ScrollViewer to show the new bubble
        BriefingTextScrollViewer.UpdateLayout();
        BriefingTextScrollViewer.ChangeView(null, BriefingTextScrollViewer.ScrollableHeight, null);
    }



    private void MainPage_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdateBriefingLayout(e.NewSize.Width);
    }

    private void BriefingCardBorder_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdateBriefingLayout(ActualWidth);
    }

    private void UpdateBriefingLayout(double width)
    {
        if (BriefingGrid == null || BriefingNarrativePanel == null || BriefingWidgetsPanel == null || 
            BriefingCardBorder == null || BriefingOuterScrollViewer == null || 
            BriefingWidgetsGrid == null || BriefingTextScrollViewer == null ||
            BriefingHeaderGrid == null || BriefingIconContainer == null || BriefingHeaderTextPanel == null ||
            BriefingGreetingText == null || BriefingIntroText == null ||
            AIIconGlow == null || SmartBriefAIIcon == null ||
            BriefingCalendarCard == null || BriefingTodosCard == null)
            return;

        double availableHeight = BriefingCardBorder.ActualHeight - BriefingCardBorder.Padding.Top - BriefingCardBorder.Padding.Bottom;

        if (width < 850)
        {
            // ─── Narrow / Docked Layout (Stacked Vertically) ───
            
            // 1. Enable outer ScrollViewer, disable inner ScrollViewers
            BriefingOuterScrollViewer.VerticalScrollBarVisibility = Microsoft.UI.Xaml.Controls.ScrollBarVisibility.Auto;
            BriefingOuterScrollViewer.VerticalScrollMode = Microsoft.UI.Xaml.Controls.ScrollMode.Enabled;
            
            BriefingTextScrollViewer.VerticalScrollBarVisibility = Microsoft.UI.Xaml.Controls.ScrollBarVisibility.Disabled;
            BriefingTextScrollViewer.VerticalScrollMode = Microsoft.UI.Xaml.Controls.ScrollMode.Disabled;
            
            BriefingWidgetsPanel.VerticalScrollBarVisibility = Microsoft.UI.Xaml.Controls.ScrollBarVisibility.Disabled;
            BriefingWidgetsPanel.VerticalScrollMode = Microsoft.UI.Xaml.Controls.ScrollMode.Disabled;

            BriefingGrid.Height = double.NaN;
            BriefingOuterScrollViewer.Height = double.NaN;

            // 2. Stack Narrative and Widgets Grid in BriefingGrid (using Auto height for both rows)
            if (BriefingGrid.ColumnDefinitions.Count > 1)
            {
                BriefingGrid.ColumnDefinitions.Clear();
                BriefingGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            }
            
            BriefingGrid.RowDefinitions.Clear();
            BriefingGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            BriefingGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            
            Grid.SetColumn(BriefingNarrativePanel, 0);
            Grid.SetRow(BriefingNarrativePanel, 0);
            BriefingNarrativePanel.Margin = new Thickness(0, 0, 0, 24);
            
            Grid.SetColumn(BriefingWidgetsPanel, 0);
            Grid.SetRow(BriefingWidgetsPanel, 1);

            // 3. Stack and Center the Greeting Header elements vertically to fit narrow sidebars
            if (BriefingHeaderGrid.ColumnDefinitions.Count > 1)
            {
                BriefingHeaderGrid.ColumnDefinitions.Clear();
                BriefingHeaderGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            }
            
            BriefingHeaderGrid.RowDefinitions.Clear();
            BriefingHeaderGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            BriefingHeaderGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            Grid.SetColumn(BriefingIconContainer, 0);
            Grid.SetRow(BriefingIconContainer, 0);
            Grid.SetColumn(BriefingHeaderTextPanel, 0);
            Grid.SetRow(BriefingHeaderTextPanel, 1);

            BriefingIconContainer.Width = 64;
            BriefingIconContainer.Height = 64;
            BriefingIconContainer.Margin = new Thickness(0, 0, 0, 12);
            BriefingIconContainer.HorizontalAlignment = Microsoft.UI.Xaml.HorizontalAlignment.Center;

            AIIconGlow.Width = 44;
            AIIconGlow.Height = 44;
            SmartBriefAIIcon.Width = 44;
            SmartBriefAIIcon.Height = 44;

            BriefingHeaderTextPanel.HorizontalAlignment = Microsoft.UI.Xaml.HorizontalAlignment.Center;
            
            BriefingGreetingText.FontSize = 20;
            BriefingGreetingText.HorizontalAlignment = Microsoft.UI.Xaml.HorizontalAlignment.Center;
            
            BriefingIntroText.FontSize = 12;
            BriefingIntroText.HorizontalAlignment = Microsoft.UI.Xaml.HorizontalAlignment.Center;
            BriefingIntroText.TextAlignment = Microsoft.UI.Xaml.TextAlignment.Center;

            // 4. Re-layout widgets inside BriefingWidgetsGrid to stack in a single column
            BriefingWidgetsGrid.ColumnDefinitions.Clear();
            BriefingWidgetsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            BriefingWidgetsGrid.RowDefinitions.Clear();
            for (int i = 0; i < 7; i++)
            {
                BriefingWidgetsGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            }

            Grid.SetRow(BriefingWeatherCard, 0);
            Grid.SetColumn(BriefingWeatherCard, 0);
            Grid.SetColumnSpan(BriefingWeatherCard, 1);

            Grid.SetRow(BriefingHealthCard, 1);
            Grid.SetColumn(BriefingHealthCard, 0);
            Grid.SetColumnSpan(BriefingHealthCard, 1);

            Grid.SetRow(BriefingFinancesCard, 2);
            Grid.SetColumn(BriefingFinancesCard, 0);
            Grid.SetColumnSpan(BriefingFinancesCard, 1);

            Grid.SetRow(BriefingHabitsCard, 3);
            Grid.SetColumn(BriefingHabitsCard, 0);
            Grid.SetColumnSpan(BriefingHabitsCard, 1);

            Grid.SetRow(BriefingCalendarCard, 4);
            Grid.SetColumn(BriefingCalendarCard, 0);
            Grid.SetColumnSpan(BriefingCalendarCard, 1);

            Grid.SetRow(BriefingTodosCard, 5);
            Grid.SetColumn(BriefingTodosCard, 0);
            Grid.SetColumnSpan(BriefingTodosCard, 1);

            Grid.SetRow(BriefingNewsCard, 6);
            Grid.SetColumn(BriefingNewsCard, 0);
            Grid.SetColumnSpan(BriefingNewsCard, 1);

            // 5. Tighten outer margins and paddings for small viewport space efficiency
            BriefingCardBorder.Margin = new Thickness(24);
            BriefingCardBorder.Padding = new Thickness(16);
            BriefingCardBorder.MaxWidth = double.PositiveInfinity;
            BriefingCardBorder.MaxHeight = double.PositiveInfinity;
        }
        else
        {
            // ─── Wide Layout (Side-by-Side) ───
            
            // 1. Disable outer ScrollViewer, enable inner ScrollViewers for independent scroll areas
            BriefingOuterScrollViewer.VerticalScrollBarVisibility = Microsoft.UI.Xaml.Controls.ScrollBarVisibility.Disabled;
            BriefingOuterScrollViewer.VerticalScrollMode = Microsoft.UI.Xaml.Controls.ScrollMode.Disabled;
            
            BriefingTextScrollViewer.VerticalScrollBarVisibility = Microsoft.UI.Xaml.Controls.ScrollBarVisibility.Auto;
            BriefingTextScrollViewer.VerticalScrollMode = Microsoft.UI.Xaml.Controls.ScrollMode.Auto;
            
            BriefingWidgetsPanel.VerticalScrollBarVisibility = Microsoft.UI.Xaml.Controls.ScrollBarVisibility.Auto;
            BriefingWidgetsPanel.VerticalScrollMode = Microsoft.UI.Xaml.Controls.ScrollMode.Auto;

            if (availableHeight > 0)
            {
                BriefingGrid.Height = availableHeight;
                BriefingOuterScrollViewer.Height = availableHeight;
            }

            // 2. Put Narrative (Col 0) and Widgets (Col 1) side-by-side
            if (BriefingGrid.ColumnDefinitions.Count < 2)
            {
                BriefingGrid.ColumnDefinitions.Clear();
                BriefingGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) });
                BriefingGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
            }
            
            BriefingGrid.RowDefinitions.Clear();
            
            Grid.SetColumn(BriefingNarrativePanel, 0);
            Grid.SetRow(BriefingNarrativePanel, 0);
            BriefingNarrativePanel.Margin = new Thickness(0, 0, 24, 0);
            
            Grid.SetColumn(BriefingWidgetsPanel, 1);
            Grid.SetRow(BriefingWidgetsPanel, 0);

            // 3. Restore Wide Greeting Header Layout (Side-by-Side)
            if (BriefingHeaderGrid.ColumnDefinitions.Count < 2)
            {
                BriefingHeaderGrid.ColumnDefinitions.Clear();
                BriefingHeaderGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Auto) });
                BriefingHeaderGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            }
            
            BriefingHeaderGrid.RowDefinitions.Clear();

            Grid.SetColumn(BriefingIconContainer, 0);
            Grid.SetRow(BriefingIconContainer, 0);
            Grid.SetColumn(BriefingHeaderTextPanel, 1);
            Grid.SetRow(BriefingHeaderTextPanel, 0);

            BriefingIconContainer.Width = 96;
            BriefingIconContainer.Height = 96;
            BriefingIconContainer.Margin = new Thickness(0, 0, 16, 0);
            BriefingIconContainer.HorizontalAlignment = Microsoft.UI.Xaml.HorizontalAlignment.Left;

            AIIconGlow.Width = 64;
            AIIconGlow.Height = 64;
            SmartBriefAIIcon.Width = 64;
            SmartBriefAIIcon.Height = 64;

            BriefingHeaderTextPanel.HorizontalAlignment = Microsoft.UI.Xaml.HorizontalAlignment.Left;
            
            BriefingGreetingText.FontSize = 28;
            BriefingGreetingText.HorizontalAlignment = Microsoft.UI.Xaml.HorizontalAlignment.Left;
            
            BriefingIntroText.FontSize = 14;
            BriefingIntroText.HorizontalAlignment = Microsoft.UI.Xaml.HorizontalAlignment.Left;
            BriefingIntroText.TextAlignment = Microsoft.UI.Xaml.TextAlignment.Left;

            // 4. Reset widgets inside BriefingWidgetsGrid to 2-column layout
            BriefingWidgetsGrid.ColumnDefinitions.Clear();
            BriefingWidgetsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            BriefingWidgetsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            BriefingWidgetsGrid.RowDefinitions.Clear();
            BriefingWidgetsGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            BriefingWidgetsGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            BriefingWidgetsGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            BriefingWidgetsGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            Grid.SetRow(BriefingWeatherCard, 0);
            Grid.SetColumn(BriefingWeatherCard, 0);
            Grid.SetColumnSpan(BriefingWeatherCard, 1);

            Grid.SetRow(BriefingHealthCard, 0);
            Grid.SetColumn(BriefingHealthCard, 1);
            Grid.SetColumnSpan(BriefingHealthCard, 1);

            Grid.SetRow(BriefingFinancesCard, 1);
            Grid.SetColumn(BriefingFinancesCard, 0);
            Grid.SetColumnSpan(BriefingFinancesCard, 1);

            Grid.SetRow(BriefingHabitsCard, 1);
            Grid.SetColumn(BriefingHabitsCard, 1);
            Grid.SetColumnSpan(BriefingHabitsCard, 1);

            Grid.SetRow(BriefingCalendarCard, 2);
            Grid.SetColumn(BriefingCalendarCard, 0);
            Grid.SetColumnSpan(BriefingCalendarCard, 1);

            Grid.SetRow(BriefingTodosCard, 2);
            Grid.SetColumn(BriefingTodosCard, 1);
            Grid.SetColumnSpan(BriefingTodosCard, 1);

            Grid.SetRow(BriefingNewsCard, 3);
            Grid.SetColumn(BriefingNewsCard, 0);
            Grid.SetColumnSpan(BriefingNewsCard, 2);

            // 5. Restore spacious margins and paddings
            BriefingCardBorder.Margin = new Thickness(24);
            BriefingCardBorder.Padding = new Thickness(32);
            BriefingCardBorder.MaxWidth = double.PositiveInfinity;
            BriefingCardBorder.MaxHeight = double.PositiveInfinity;
        }
    }

    private static Microsoft.UI.Xaml.Media.SolidColorBrush GetBrushFromHex(string hex)
    {
        if (string.IsNullOrEmpty(hex)) return new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.LightGray);
        hex = hex.Replace("#", "");
        byte a = 255;
        byte r = 0, g = 0, b = 0;
        if (hex.Length == 8)
        {
            a = byte.Parse(hex.Substring(0, 2), System.Globalization.NumberStyles.HexNumber);
            r = byte.Parse(hex.Substring(2, 2), System.Globalization.NumberStyles.HexNumber);
            g = byte.Parse(hex.Substring(4, 2), System.Globalization.NumberStyles.HexNumber);
            b = byte.Parse(hex.Substring(6, 2), System.Globalization.NumberStyles.HexNumber);
        }
        else if (hex.Length == 6)
        {
            r = byte.Parse(hex.Substring(0, 2), System.Globalization.NumberStyles.HexNumber);
            g = byte.Parse(hex.Substring(2, 2), System.Globalization.NumberStyles.HexNumber);
            b = byte.Parse(hex.Substring(4, 2), System.Globalization.NumberStyles.HexNumber);
        }
        return new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(a, r, g, b));
    }
}

public class DashboardGridView : GridView
{
    protected override void PrepareContainerForItemOverride(DependencyObject element, object item)
    {
        base.PrepareContainerForItemOverride(element, item);
        if (item is Daily.Models.WidgetModel widget && element is GridViewItem itemContainer)
        {
            itemContainer.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            itemContainer.VerticalContentAlignment = VerticalAlignment.Stretch;

            // Clamp span to the panel's current column count so widgets never overflow
            ApplySpans(itemContainer, widget);

            // Re-apply once fully in the visual tree (VariableSizedWrapGrid can drop spans on first pass)
            itemContainer.Loaded += (s, e) =>
            {
                ApplySpans(itemContainer, widget);
                (this.ItemsPanelRoot as VariableSizedWrapGrid)?.InvalidateMeasure();
            };
        }
    }

    private void ApplySpans(GridViewItem container, Daily.Models.WidgetModel widget)
    {
        int maxCols = (this.ItemsPanelRoot is VariableSizedWrapGrid p && p.MaximumRowsOrColumns > 0)
            ? p.MaximumRowsOrColumns
            : 2;
        VariableSizedWrapGrid.SetColumnSpan(container, System.Math.Min(widget.ColumnSpan, maxCols));
        VariableSizedWrapGrid.SetRowSpan(container, widget.RowSpan);
    }
}

