using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using Daily_WinUI.Services;
using Windows.Graphics;
using System.Runtime.InteropServices;
using System.IO;
using System.Diagnostics;
using System.Runtime.InteropServices.WindowsRuntime;
using H.NotifyIcon;
using Microsoft.Extensions.DependencyInjection;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace Daily_WinUI;

public sealed partial class MainWindow : Window
{
    public static IntPtr ActiveHwnd { get; private set; }
    private readonly AppSettings _settings;
    private DispatcherTimer? _dateTimer;
    private Windows.UI.ViewManagement.UISettings? _uiSettings;
    private bool _isExiting = false;
    private readonly System.Threading.Tasks.Task _minBootTimeTask;
    private string? _loadedAvatarUrl;
    private DateOnly _lastMorningNewsAutoRefreshDate = DateOnly.MinValue;

    public MainWindow()
    {
        InitializeComponent();
        _settings = SettingsService.Load();

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);

        SkinManager.InitializeFromSettings();
        SkinManager.ApplyToWindow(this, isCompanionAcrylic: false);
        SkinManager.ApplyWindowIcon(AppWindow);
        AppWindow.Title = "DayOne";
        ConfigureStartupWindow();

        StartDateClock();

        RootFrame.CacheSize = 11;
        RootFrame.Navigated += RootFrame_Navigated;

        LoadingOverlay.Visibility = Visibility.Visible;
        ApplyLcarsChromeVisuals();
        _minBootTimeTask = System.Threading.Tasks.Task.CompletedTask;
        LoadingStoryboard.Begin();
        App.LogDiagnostic("MainWindow ctor: calling NavigateAfterHydrationAsync");
        _ = NavigateAfterHydrationAsync();

        AppWindow.Changed += AppWindow_Changed;
        Activated += MainWindow_Activated;
        Closed += MainWindow_Closed;
        Closed += (_, _) => SkinManager.SkinChanged -= OnAppSkinChanged;
        AppWindow.Closing += AppWindow_Closing;

        InitializeTaskbarIcon();
        SetupThemeWatcher();
        SkinManager.SkinChanged += OnAppSkinChanged;
        ApplyLcarsChromeVisuals();
        WireOrbitConstellation();
        FeedbackService.Shared.StateChanged += () => DispatcherQueue.TryEnqueue(UpdateQuickFeedbackOrbVisibility);
        UpdateQuickFeedbackOrbVisibility();

        if (this.Content is UIElement rootContent)
        {
            rootContent.AddHandler(UIElement.PointerPressedEvent, new Microsoft.UI.Xaml.Input.PointerEventHandler(OnPointerPressed), true);
        }

        UpdateTitleBarElementsVisibility();
    }

    private void OnPointerPressed(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs e)
    {
        if (this.Content is UIElement root)
        {
            Daily_WinUI.Helpers.NavigationHelper.HandleMouseNavigation(root, e);
        }
    }

    // ── Title bar user state ──────────────────────────────────────────────────

    /// <summary>Called by MainPage after auth state changes to update title bar profile.</summary>
    public void UpdateTitleBarUser(string userFirstName, string displayName, string? avatarUrl, bool isAuthenticated)
    {
        DispatcherQueue.TryEnqueue(async () =>
        {
            TitleBarUserAvatar.DisplayName = isAuthenticated ? (displayName ?? "U") : "?";
            TitleBarAuthItem.Text = isAuthenticated ? "Sign Out" : "Sign In";
            TitleBarAuthIcon.Glyph = isAuthenticated ? "\uF3B1" : "\uE77B"; // sign-out : person
            TitleBarUserEmailText.Text = isAuthenticated ? $"Hi, {userFirstName}!" : "Not signed in";

            if (!isAuthenticated || string.IsNullOrEmpty(avatarUrl))
            {
                TitleBarUserAvatar.ProfilePicture = null;
                _loadedAvatarUrl = null;
                return;
            }

            if (_loadedAvatarUrl == avatarUrl)
            {
                // Already loading or loaded this avatar URL, do not reload
                return;
            }

            _loadedAvatarUrl = avatarUrl;

            // Set to null first to clear previous picture while we load the new one
            TitleBarUserAvatar.ProfilePicture = null;

            try
            {
                // 1. Check if we have a locally cached file of this avatar URL
                var cacheFolder = Path.Combine(Windows.Storage.ApplicationData.Current.LocalFolder.Path, "AvatarCache");
                if (!Directory.Exists(cacheFolder))
                {
                    Directory.CreateDirectory(cacheFolder);
                }

                // Create a deterministic filename based on the hash of the URL
                var safeFileName = GetMd5Hash(avatarUrl) + ".png";
                var localFilePath = Path.Combine(cacheFolder, safeFileName);

                if (File.Exists(localFilePath))
                {
                    // Load from local file
                    await SetAvatarFromFileAsync(localFilePath);
                    return;
                }

                // 2. Download from web and save to local file
                var downloadedPath = await DownloadAvatarAsync(avatarUrl, localFilePath);
                if (downloadedPath != null)
                {
                    await SetAvatarFromFileAsync(downloadedPath);
                }
                else
                {
                    // Fallback to web URI if download failed but we can still try to let WinUI load it
                    TitleBarUserAvatar.ProfilePicture = new BitmapImage(new System.Uri(avatarUrl));
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[MainWindow] Error loading/caching avatar: {ex.Message}");
                // Fallback
                try
                {
                    TitleBarUserAvatar.ProfilePicture = new BitmapImage(new System.Uri(avatarUrl));
                }
                catch
                {
                    // Ignore
                }
            }
        });
    }

    private async System.Threading.Tasks.Task<string?> DownloadAvatarAsync(string url, string destinationPath)
    {
        try
        {
            using (var httpClient = new System.Net.Http.HttpClient())
            {
                // Add user agent so Google doesn't block the request
                httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64)");
                
                var bytes = await httpClient.GetByteArrayAsync(url);
                await File.WriteAllBytesAsync(destinationPath, bytes);
                return destinationPath;
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[MainWindow] Failed to download avatar from {url}: {ex.Message}");
            return null;
        }
    }

    private async System.Threading.Tasks.Task SetAvatarFromFileAsync(string localPath)
    {
        try
        {
            var storageFile = await Windows.Storage.StorageFile.GetFileFromPathAsync(localPath);
            using (var randomAccessStream = await storageFile.OpenAsync(Windows.Storage.FileAccessMode.Read))
            {
                var bitmapImage = new BitmapImage();
                await bitmapImage.SetSourceAsync(randomAccessStream);
                TitleBarUserAvatar.ProfilePicture = bitmapImage;
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[MainWindow] Failed to set avatar from file: {ex.Message}");
            // Delete corrupt file if any
            try { File.Delete(localPath); } catch {}
            throw;
        }
    }

    private string GetMd5Hash(string input)
    {
        using (var md5 = System.Security.Cryptography.MD5.Create())
        {
            var inputBytes = System.Text.Encoding.ASCII.GetBytes(input);
            var hashBytes = md5.ComputeHash(inputBytes);
            return Convert.ToHexString(hashBytes);
        }
    }

    /// <summary>Called by MainPage after a theme toggle to sync the title bar button icon/text.</summary>
    public void UpdateThemeIcon(bool isDark)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            TitleBarThemeIcon.Glyph = isDark ? "\uE708" : "\uE706"; // moon : sun
        });
    }

    // ── Date clock ────────────────────────────────────────────────────────────

    private void StartDateClock()
    {
        UpdateDateText();
        _dateTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
        _dateTimer.Tick += (_, _) => UpdateDateText();
        _dateTimer.Start();
    }

    private void UpdateDateText()
    {
        var now = DateTime.Now;
        TitleBarDateText.Text = now.ToString("dddd, MMMM d");

        var today = DateOnly.FromDateTime(now);
        if (now.Hour >= 6 && today != _lastMorningNewsAutoRefreshDate)
        {
            _lastMorningNewsAutoRefreshDate = today;
            var rssService = App.Current?.Services?.GetService<Daily.Services.IRssFeedService>();
            if (rssService != null && rssService.IsFeedStale())
            {
                _ = System.Threading.Tasks.Task.Run(() => rssService.RefreshCurrentFeedIfStaleAsync());
            }
        }
    }

    // ── Theme toggle handler ──────────────────────────────────────────────────

    private async void TitleBarRefresh_Click(object sender, RoutedEventArgs e)
    {
        LcarsSoundEngine.Play(LcarsSoundEffect.Scan);
        await TriggerCurrentViewRefreshAsync();
    }

    private void TitleBarBriefing_Click(object sender, RoutedEventArgs e)
    {
        LcarsSoundEngine.Play(LcarsSoundEffect.Engage);
        if (RootFrame.Content is MainPage mainPage)
            mainPage.ShowSmartBriefing();
    }

    internal void TitleBarTheme_Click(object sender, RoutedEventArgs e)
    {
        ToggleAppTheme();
    }

    // ── Auth flyout handler (Sign In / Sign Out) ─────────────────────────────

    private async void TitleBarAuth_Click(object sender, RoutedEventArgs e)
    {
        if (RootFrame.Content is MainPage mainPage)
        {
            LcarsSoundEngine.Play(LcarsSoundEffect.Alert);
            // Authenticated → sign out
            await mainPage.HandleSignOutAsync();
        }
        else
        {
            LcarsSoundEngine.Play(LcarsSoundEffect.Tap);
            // Not authenticated → navigate to login
            RootFrame.Navigate(typeof(Views.LoginPage));
        }
    }

    // ── Settings button handler ───────────────────────────────────────────────

    internal void TitleBarSettings_Click(object sender, RoutedEventArgs e)
    {
        LcarsSoundEngine.Play(LcarsSoundEffect.Tap);
        if (RootFrame.Content is MainPage mainPage)
            mainPage.OpenSettings();
    }

    // ── Navigation after auth hydration ──────────────────────────────────────

    public void Navigate(Type pageType)
    {
        RootFrame.Navigate(pageType);
    }

    public bool IsLoadingOverlayVisible => LoadingOverlay.Visibility == Visibility.Visible;

    public async System.Threading.Tasks.Task WaitForMinBootTimeAsync()
    {
        await _minBootTimeTask;
    }

    public void DismissLoadingOverlay()
    {
        App.LogDiagnostic($"DismissLoadingOverlay called. Currently visible={LoadingOverlay.Visibility}");
        try
        {
            LoadingStoryboard.Stop();
            FadeOutStoryboard.Stop();
        }
        catch { }

        LoadingOverlay.Visibility = Visibility.Collapsed;
        LoadingOverlay.Opacity = 0.0;

        bool isLoginPage = (RootFrame.Content is Views.LoginPage);

        if (!isLoginPage)
        {
            AppTitleBar.Opacity = 1.0;
            AppTitleBar.IsHitTestVisible = true;
            NavCapsule.Visibility = (AppSidebar.Visibility == Visibility.Visible || _currentTabIndex == 9 || _currentTabIndex == 10) ? Visibility.Collapsed : Visibility.Visible;
        }
        else
        {
            AppTitleBar.Opacity = 0.0;
            AppTitleBar.IsHitTestVisible = false;
            NavCapsule.Visibility = Visibility.Collapsed;
            AppSidebar.Visibility = Visibility.Collapsed;
        }
        App.LogDiagnostic($"DismissLoadingOverlay completed. Visibility now={LoadingOverlay.Visibility}");
    }

    public async System.Threading.Tasks.Task FadeOutLoadingOverlayAsync()
    {
        App.LogDiagnostic("FadeOutLoadingOverlayAsync entered");
        bool shouldShowTitleBar = !(RootFrame.Content is Views.LoginPage);

        try
        {
            // Stop the bouncing loading storyboard first so it doesn't contend composition
            LoadingStoryboard.Stop();

            if (shouldShowTitleBar)
            {
                var titleBarAnimation = new Microsoft.UI.Xaml.Media.Animation.DoubleAnimation
                {
                    From = 0.0,
                    To = 1.0,
                    Duration = new Duration(TimeSpan.FromSeconds(0.7)),
                    EasingFunction = new Microsoft.UI.Xaml.Media.Animation.CubicEase { EasingMode = Microsoft.UI.Xaml.Media.Animation.EasingMode.EaseOut }
                };
                Microsoft.UI.Xaml.Media.Animation.Storyboard.SetTarget(titleBarAnimation, AppTitleBar);
                Microsoft.UI.Xaml.Media.Animation.Storyboard.SetTargetProperty(titleBarAnimation, "Opacity");

                var tempStoryboard = new Microsoft.UI.Xaml.Media.Animation.Storyboard();
                tempStoryboard.Children.Add(titleBarAnimation);
                tempStoryboard.Begin();
            }

            FadeOutStoryboard.Begin();

            // Bounded wait matching the 0.7s storyboard duration
            await System.Threading.Tasks.Task.Delay(750);
        }
        catch (Exception ex)
        {
            App.LogDiagnostic($"FadeOutLoadingOverlayAsync error: {ex}");
            System.Diagnostics.Debug.WriteLine($"[MainWindow] FadeOutLoadingOverlayAsync error: {ex.Message}");
        }
        finally
        {
            DismissLoadingOverlay();
        }
    }

    private async Task NavigateAfterHydrationAsync()
    {
        App.LogDiagnostic("NavigateAfterHydrationAsync started");
        try
        {
            // Wait for session and user preferences hydration to finish (bounded to 6 seconds) so saved session and dashboard layout are respected
            await Task.WhenAny(
                Task.WhenAll(App.Current.SessionRestoredTask, App.Current.PreferencesHydratedTask),
                Task.Delay(6000));
            App.LogDiagnostic("NavigateAfterHydrationAsync: task wait complete");
        }
        catch (Exception ex)
        {
            App.LogDiagnostic($"NavigateAfterHydrationAsync wait error: {ex}");
        }

        try
        {
            var authService = Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions
                .GetRequiredService<WinUIAuthService>(App.Current.Services);
            bool isAuth = authService.IsAuthenticated;
            App.LogDiagnostic($"NavigateAfterHydrationAsync: authService.IsAuthenticated={isAuth}");

            bool enqueued = DispatcherQueue.TryEnqueue(async () =>
            {
                App.LogDiagnostic($"NavigateAfterHydrationAsync dispatcher callback running. isAuth={isAuth}");
                try
                {
                    UpdateAppThemeFromSystem();

                    if (isAuth)
                    {
                        App.LogDiagnostic("NavigateAfterHydrationAsync: Navigating to MainPage");
                        RootFrame.Navigate(typeof(MainPage));
                        _ = FeedbackService.Shared.RefreshAdminStatusAsync();
                    }
                    else
                    {
                        App.LogDiagnostic("NavigateAfterHydrationAsync: Not authenticated, navigating to LoginPage");
                        RootFrame.Opacity = 1.0;
                        RootFrame.Navigate(typeof(Views.LoginPage));
                        await FadeOutLoadingOverlayAsync();
                    }
                }
                catch (Exception ex)
                {
                    App.LogDiagnostic($"NavigateAfterHydrationAsync dispatcher callback error: {ex}");
                    DismissLoadingOverlay();
                }
            });
            App.LogDiagnostic($"NavigateAfterHydrationAsync: DispatcherQueue.TryEnqueue returned {enqueued}");
        }
        catch (Exception ex)
        {
            App.LogDiagnostic($"NavigateAfterHydrationAsync outer error: {ex}");
            DismissLoadingOverlay();
        }
    }

    private int _currentTabIndex = 1;
    private readonly Dictionary<Type, DetailWindow> _openWindows = new();

    public int CurrentTabIndex => _currentTabIndex;

    private void RootFrame_Navigated(object sender, Microsoft.UI.Xaml.Navigation.NavigationEventArgs e)
    {
        RootFrame.Opacity = 1.0;
        bool isLoginPage = (e.SourcePageType == typeof(Views.LoginPage));
        
        if (isLoginPage)
        {
            AppTitleBar.Opacity = 0.0;
            AppTitleBar.IsHitTestVisible = false;
            BottomDockPanel.Visibility = Visibility.Collapsed;
            NavCapsule.Visibility = Visibility.Collapsed;
            QuickFeedbackOrbButton.Visibility = Visibility.Collapsed;
            AppSidebar.Visibility = Visibility.Collapsed;
            if (App.SupabaseClient?.Auth?.CurrentSession == null)
            {
                FeedbackService.Shared.ResetOnSignOut();
            }
        }
        else
        {
            if (LoadingOverlay.Visibility != Visibility.Visible)
            {
                AppTitleBar.Opacity = 1.0;
                AppTitleBar.IsHitTestVisible = true;
            }
            BottomDockPanel.Visibility = Visibility.Visible;

            int tab = e.SourcePageType switch
            {
                var t when t == typeof(MainPage) => 1,
                var t when t == typeof(Views.FinancesDetailPage) => 2,
                var t when t == typeof(Views.TagdosNotesDetailPage) => 3,
                var t when t == typeof(Views.HealthDetailPage) => 4,
                var t when t == typeof(Views.HabitsDetailPage) => 5,
                var t when t == typeof(Views.WeatherDetailPage) => 6,
                var t when t == typeof(Views.RssFeedDetailPage) => 7,
                var t when t == typeof(Views.CalendarDetailPage) => 8,
                var t when t == typeof(Views.CosmosDetailPage) => 9,
                var t when t == typeof(Views.PrismDetailPage) => 10,
                var t when t == typeof(Views.PositronDetailPage) => 11,
                var t when t == typeof(Views.PoesisDetailPage) => 12,
                _ => 1
            };

            _currentTabIndex = tab;
            NavCapsule.SetSelectedTab(tab);
            AppSidebar.SetSelectedTab(tab);

            // Capsule is visible when sidebar is collapsed (except on Cosmos & Prism pages where full screen HUD/WebView owns the viewport)
            NavCapsule.Visibility = (AppSidebar.Visibility == Visibility.Visible || tab == 9 || tab == 10) ? Visibility.Collapsed : Visibility.Visible;
            UpdateQuickFeedbackOrbVisibility();
            _ = FeedbackService.Shared.RefreshAdminStatusAsync();
        }
    }

    // ── Navigation & In-Place Windowing ──────────────────────────────────────────

    public void NavigateToTab(int tabIndex, object? parameter = null)
    {
        if (tabIndex < 1 || tabIndex > 12) return;
        _currentTabIndex = tabIndex;
        NavCapsule.SetSelectedTab(tabIndex);
        AppSidebar.SetSelectedTab(tabIndex);

        string moduleKey = tabIndex switch
        {
            2 => "finances",
            3 => "tagdos",
            4 => "health",
            5 => "habits",
            6 => "weather",
            7 => "news",
            8 => "calendar",
            9 => "cosmos",
            10 => "prism",
            11 => "positron",
            12 => "poesis",
            _ => "dashboard"
        };
        App.Current?.Services?.GetService<Services.IOrbitConstellationService>()?.UpdateLocalContext(activeModule: moduleKey, interactionOccurred: true);

        Type targetPageType = tabIndex switch
        {
            1 => typeof(MainPage),
            2 => typeof(Views.FinancesDetailPage),
            3 => typeof(Views.TagdosNotesDetailPage),
            4 => typeof(Views.HealthDetailPage),
            5 => typeof(Views.HabitsDetailPage),
            6 => typeof(Views.WeatherDetailPage),
            7 => typeof(Views.RssFeedDetailPage),
            8 => typeof(Views.CalendarDetailPage),
            9 => typeof(Views.CosmosDetailPage),
            10 => typeof(Views.PrismDetailPage),
            11 => typeof(Views.PositronDetailPage),
            12 => typeof(Views.PoesisDetailPage),
            _ => typeof(MainPage)
        };

        if (RootFrame.Content?.GetType() == targetPageType && parameter == null)
        {
            return;
        }

        RootFrame.Navigate(targetPageType, parameter);
        if (tabIndex == 1 && RootFrame.BackStack.Count > 0)
        {
            RootFrame.BackStack.Clear();
        }
    }

    public void ToggleSidebar()
    {
        if (AppSidebar.Visibility == Visibility.Visible)
        {
            AppSidebar.Visibility = Visibility.Collapsed;
            NavCapsule.Visibility = (_currentTabIndex == 9 || _currentTabIndex == 10) ? Visibility.Collapsed : Visibility.Visible;
        }
        else
        {
            AppSidebar.Visibility = Visibility.Visible;
            NavCapsule.Visibility = Visibility.Collapsed;
        }
        UpdateQuickFeedbackOrbVisibility();
    }

    public async Task TriggerCurrentViewRefreshAsync()
    {
        try
        {
            if (RootFrame.Content is MainPage mainPage)
            {
                mainPage.TriggerRefresh();
            }
            else if (RootFrame.Content is Views.HabitsDetailPage habitsPage)
            {
                await habitsPage.RefreshFromTitleBarAsync();
            }
            else if (RootFrame.Content is Views.WeatherDetailPage weatherPage)
            {
                await weatherPage.RefreshFromTitleBarAsync();
            }
            else if (RootFrame.Content is Views.HealthDetailPage healthPage)
            {
                await healthPage.RefreshFromTitleBarAsync();
            }
            else if (RootFrame.Content is Views.FinancesDetailPage financesPage)
            {
                await financesPage.RefreshFromTitleBarAsync();
            }
            else if (RootFrame.Content is Views.RssFeedDetailPage newsPage)
            {
                await newsPage.RefreshFromTitleBarAsync();
            }
            else if (RootFrame.Content is Views.CalendarDetailPage calendarPage)
            {
                await calendarPage.RefreshFromTitleBarAsync();
            }
            else if (RootFrame.Content is Views.TagdosNotesDetailPage tagdosPage)
            {
                await tagdosPage.RefreshFromTitleBarAsync();
            }
            else if (RootFrame.Content is Views.CosmosDetailPage cosmosPage)
            {
                await cosmosPage.RefreshFromTitleBarAsync();
            }
            else if (RootFrame.Content is Views.PrismDetailPage prismPage)
            {
                await prismPage.RefreshFromTitleBarAsync();
            }
            else
            {
                var sync = App.Current?.Services?.GetService<Daily.Services.ISyncService>();
                if (sync != null) await sync.SyncAsync();
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[MainWindow] TriggerCurrentViewRefreshAsync failed: {ex}");
        }
    }

    public void TriggerGlobalSync()
    {
        _ = TriggerCurrentViewRefreshAsync();
    }

    public void OpenSettings()
    {
        if (RootFrame.Content is MainPage mp)
        {
            mp.OpenSettings();
        }
        else
        {
            var settingsWindow = new SettingsWindow();
            settingsWindow.Activate();
        }
    }

    public void OpenDetailWindow(Type pageType, object? parameter = null)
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

        var root = this.Content as FrameworkElement;
        var activeTheme = root?.RequestedTheme ?? ElementTheme.Default;
        if (activeTheme == ElementTheme.Default)
        {
            activeTheme = root?.ActualTheme ?? ElementTheme.Light;
        }
        window.ApplyTheme(activeTheme);
        window.Activate();
    }

    private void TitleBarSidebarToggle_Click(object sender, RoutedEventArgs e) => ToggleSidebar();
    private void OnSidebarTabSelected(object sender, int tabIndex) => NavigateToTab(tabIndex);
    private void OnSidebarCollapseRequested(object sender, EventArgs e) => ToggleSidebar();
    private void OnSidebarSettingsRequested(object sender, EventArgs e) => OpenSettings();
    private void OnSidebarFeedbackRequested(object sender, EventArgs e) => OpenQuickFeedbackCapture();
    private void QuickFeedbackOrbButton_Click(object sender, RoutedEventArgs e) => OpenQuickFeedbackCapture();
    private void OrbSendFeedbackMenuItem_Click(object sender, RoutedEventArgs e) => OpenQuickFeedbackCapture();
    private void OrbFeedbackHubMenuItem_Click(object sender, RoutedEventArgs e)
    {
        var win = new SettingsWindow("Feedback");
        win.Activate();
    }

    private async void OrbAdminMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (await FeedbackService.Shared.UnlockAdminIfNeededAsync())
        {
            OpenDetailWindow(typeof(Views.FeedbackAdminPage));
        }
    }

    private void OnAcceleratorCtrlShiftF(Microsoft.UI.Xaml.Input.KeyboardAccelerator sender, Microsoft.UI.Xaml.Input.KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        OpenQuickFeedbackCapture();
    }

    private void UpdateQuickFeedbackOrbVisibility()
    {
        bool isLogin = RootFrame.Content is Views.LoginPage;
        bool showOrb = !isLogin
            && FeedbackService.Shared.ShowQuickFeedbackButton
            && AppSidebar.Visibility != Visibility.Visible;
        QuickFeedbackOrbButton.Visibility = showOrb ? Visibility.Visible : Visibility.Collapsed;
        OrbAdminMenuItem.Visibility = FeedbackService.Shared.IsAdmin ? Visibility.Visible : Visibility.Collapsed;
    }

    private async Task<byte[]?> CaptureRootFrameJpegAsync()
    {
        try
        {
            var rtb = new RenderTargetBitmap();
            await rtb.RenderAsync(RootFrame);
            if (rtb.PixelWidth <= 0 || rtb.PixelHeight <= 0) return null;

            var pixelBuffer = await rtb.GetPixelsAsync();
            var rawPixels = pixelBuffer.ToArray();

            using var stream = new InMemoryRandomAccessStream();
            var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.JpegEncoderId, stream);
            encoder.SetPixelData(
                BitmapPixelFormat.Bgra8,
                BitmapAlphaMode.Premultiplied,
                (uint)rtb.PixelWidth,
                (uint)rtb.PixelHeight,
                96,
                96,
                rawPixels);
            await encoder.FlushAsync();

            stream.Seek(0);
            var bytes = new byte[stream.Size];
            using var reader = new DataReader(stream.GetInputStreamAt(0));
            await reader.LoadAsync((uint)stream.Size);
            reader.ReadBytes(bytes);
            return bytes.Length > 0 ? bytes : null;
        }
        catch
        {
            return null;
        }
    }

    public async void OpenQuickFeedbackCapture()
    {
        if (RootFrame.Content is Views.LoginPage) return;

        string module = _currentTabIndex switch
        {
            2 => "finances",
            3 => "tagdos",
            4 => "health",
            5 => "habits",
            6 => "weather",
            7 => "news",
            8 => "other",
            9 => "cosmos",
            10 => "prism",
            11 => "other",
            12 => "other",
            _ => "dashboard"
        };

        var snapBytes = await CaptureRootFrameJpegAsync();
        var root = this.Content as FrameworkElement;
        var activeTheme = root?.RequestedTheme ?? ElementTheme.Default;
        if (activeTheme == ElementTheme.Default)
        {
            activeTheme = root?.ActualTheme ?? ElementTheme.Dark;
        }

        var win = new Views.FeedbackCaptureWindow(module, snapBytes, CaptureRootFrameJpegAsync, activeTheme);
        win.Activate();
    }
    private void OnCapsuleTabSelected(object sender, int tabIndex) => NavigateToTab(tabIndex);
    private void TaskbarGlanceControl_RequestCloseFlyout(object sender, EventArgs e) { }
    public Frame MainFrame => RootFrame;

    // ── Keyboard Accelerators ──────────────────────────────────────────────────
    private void OnAcceleratorCtrl1(Microsoft.UI.Xaml.Input.KeyboardAccelerator sender, Microsoft.UI.Xaml.Input.KeyboardAcceleratorInvokedEventArgs args) { args.Handled = true; NavigateToTab(1); }
    private void OnAcceleratorCtrl2(Microsoft.UI.Xaml.Input.KeyboardAccelerator sender, Microsoft.UI.Xaml.Input.KeyboardAcceleratorInvokedEventArgs args) { args.Handled = true; NavigateToTab(2); }
    private void OnAcceleratorCtrl3(Microsoft.UI.Xaml.Input.KeyboardAccelerator sender, Microsoft.UI.Xaml.Input.KeyboardAcceleratorInvokedEventArgs args) { args.Handled = true; NavigateToTab(3); }
    private void OnAcceleratorCtrl4(Microsoft.UI.Xaml.Input.KeyboardAccelerator sender, Microsoft.UI.Xaml.Input.KeyboardAcceleratorInvokedEventArgs args) { args.Handled = true; NavigateToTab(4); }
    private void OnAcceleratorCtrl5(Microsoft.UI.Xaml.Input.KeyboardAccelerator sender, Microsoft.UI.Xaml.Input.KeyboardAcceleratorInvokedEventArgs args) { args.Handled = true; NavigateToTab(5); }
    private void OnAcceleratorCtrl6(Microsoft.UI.Xaml.Input.KeyboardAccelerator sender, Microsoft.UI.Xaml.Input.KeyboardAcceleratorInvokedEventArgs args) { args.Handled = true; NavigateToTab(6); }
    private void OnAcceleratorCtrl7(Microsoft.UI.Xaml.Input.KeyboardAccelerator sender, Microsoft.UI.Xaml.Input.KeyboardAcceleratorInvokedEventArgs args) { args.Handled = true; NavigateToTab(7); }
    private void OnAcceleratorCtrl8(Microsoft.UI.Xaml.Input.KeyboardAccelerator sender, Microsoft.UI.Xaml.Input.KeyboardAcceleratorInvokedEventArgs args) { args.Handled = true; NavigateToTab(8); }
    private void OnAcceleratorCtrl9(Microsoft.UI.Xaml.Input.KeyboardAccelerator sender, Microsoft.UI.Xaml.Input.KeyboardAcceleratorInvokedEventArgs args) { args.Handled = true; NavigateToTab(9); }
    private void OnAcceleratorCtrl0(Microsoft.UI.Xaml.Input.KeyboardAccelerator sender, Microsoft.UI.Xaml.Input.KeyboardAcceleratorInvokedEventArgs args) { args.Handled = true; NavigateToTab(10); }
    private void OnAcceleratorCtrlShiftP(Microsoft.UI.Xaml.Input.KeyboardAccelerator sender, Microsoft.UI.Xaml.Input.KeyboardAcceleratorInvokedEventArgs args) { args.Handled = true; NavigateToTab(11); }
    private void OnAcceleratorCtrlShiftO(Microsoft.UI.Xaml.Input.KeyboardAccelerator sender, Microsoft.UI.Xaml.Input.KeyboardAcceleratorInvokedEventArgs args) { args.Handled = true; NavigateToTab(12); }
    private void OnAcceleratorCtrlS(Microsoft.UI.Xaml.Input.KeyboardAccelerator sender, Microsoft.UI.Xaml.Input.KeyboardAcceleratorInvokedEventArgs args) { args.Handled = true; ToggleSidebar(); }
    private void OnAcceleratorCtrlR(Microsoft.UI.Xaml.Input.KeyboardAccelerator sender, Microsoft.UI.Xaml.Input.KeyboardAcceleratorInvokedEventArgs args) { args.Handled = true; TriggerGlobalSync(); }
    private void OnAcceleratorCtrlN(Microsoft.UI.Xaml.Input.KeyboardAccelerator sender, Microsoft.UI.Xaml.Input.KeyboardAcceleratorInvokedEventArgs args) { args.Handled = true; NavigateToTab(3); }
    private void OnAcceleratorCtrlShiftL(Microsoft.UI.Xaml.Input.KeyboardAccelerator sender, Microsoft.UI.Xaml.Input.KeyboardAcceleratorInvokedEventArgs args)
    {
        args.Handled = true;
        var s = Services.SettingsService.Load();
        if (!s.LoreenVeilUnlocked) return;
        s.LoreenVeilEnabled = !s.LoreenVeilEnabled;
        Services.SettingsService.Save(s);
        App.Current?.Services?.GetService<Services.IOrbitConstellationService>()?.UpdateLocalContext(interactionOccurred: true);
    }

    // ── Orbit Constellation Wiring ────────────────────────────────────────────

    private string? _pendingHandoffUrl;
    private string? _activeHandoffKey;
    private string? _dismissedHandoffKey;

    private void WireOrbitConstellation()
    {
        try { ActiveHwnd = WinRT.Interop.WindowNative.GetWindowHandle(this); } catch { }
        var constellation = App.Current?.Services?.GetService<Services.IOrbitConstellationService>();
        if (constellation == null) return;

        constellation.StateChanged += () => DispatcherQueue.TryEnqueue(UpdateConstellationBannerAndBadge);
        constellation.DropReceived += drop =>
        {
            try
            {
                var builder = new Microsoft.Windows.AppNotifications.Builder.AppNotificationBuilder()
                    .AddText(drop.NotificationTitle)
                    .AddText(drop.NotificationBody);
                Microsoft.Windows.AppNotifications.AppNotificationManager.Default.Show(builder.BuildNotification());
            }
            catch { }
        };
        constellation.CameraInviteReceived += invite =>
        {
            try
            {
                var builder = new Microsoft.Windows.AppNotifications.Builder.AppNotificationBuilder()
                    .AddText($"Camera Share · {invite.SourceDeviceName}")
                    .AddText($"{invite.SourceDeviceName} wants to share camera — open Daily to Accept");
                Microsoft.Windows.AppNotifications.AppNotificationManager.Default.Show(builder.BuildNotification());
            }
            catch { }
        };
        constellation.ScreenDirectorRequested += module =>
        {
            DispatcherQueue.TryEnqueue(() =>
            {
                int tab = module.ToLowerInvariant() switch
                {
                    "finances" or "money" => 2,
                    "tagdos" or "notes" => 3,
                    "poesis" or "personal-log" or "journal" => 12,
                    "health" => 4,
                    "habits" => 5,
                    "weather" => 6,
                    "news" => 7,
                    "calendar" => 8,
                    "cosmos" => 9,
                    "prism" => 10,
                    _ => 1
                };
                ShowAndActivate();
                NavigateToTab(tab);
            });
        };
        constellation.PrismBeamRequested += (url, _) =>
        {
            DispatcherQueue.TryEnqueue(() =>
            {
                ShowAndActivate();
                NavigateToTab(10);
            });
        };
        UpdateConstellationBannerAndBadge();
    }

    private void UpdateConstellationBannerAndBadge()
    {
        var constellation = App.Current?.Services?.GetService<Services.IOrbitConstellationService>();
        if (constellation == null) return;

        int onlineCount = System.Linq.Enumerable.Count(constellation.Devices, d => d.IsOnline);
        if (TitleBarConstellationCount != null)
        {
            TitleBarConstellationCount.Text = onlineCount > 0 ? onlineCount.ToString() : string.Empty;
            TitleBarConstellationCount.Visibility = onlineCount > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        if (ConstellationHandoffPill == null || ConstellationHandoffText == null) return;

        if (constellation.IsMultiCamDirectorPresented && constellation.ActiveIncomingCameras.Count > 0)
        {
            OrbitMultiCamWindow.OpenOrFocus();
        }

        if (constellation.PendingCameraInvite is Daily.Models.OrbitCameraShareInvite camInvite)
        {
            _pendingHandoffUrl = null;
            _activeHandoffKey = null;
            ConstellationHandoffText.Text = $"{camInvite.SourceDeviceName} wants to share camera";
            if (ConstellationCamAcceptBtn != null) ConstellationCamAcceptBtn.Visibility = Visibility.Visible;
            ConstellationHandoffPill.Visibility = Visibility.Visible;
            return;
        }
        if (ConstellationCamAcceptBtn != null) ConstellationCamAcceptBtn.Visibility = Visibility.Collapsed;

        if (!string.IsNullOrWhiteSpace(constellation.LastAckToast))
        {
            _pendingHandoffUrl = null;
            _activeHandoffKey = null;
            ConstellationHandoffText.Text = constellation.LastAckToast;
            ConstellationHandoffPill.Visibility = Visibility.Visible;
            return;
        }

        var candidate = constellation.ActiveHandoffCandidate;
        var prismService = App.Current?.Services?.GetService<Services.IPrismService>();
        if (candidate?.Handoff?.Url is string url &&
            !string.IsNullOrWhiteSpace(url) &&
            prismService?.GetActiveTab()?.Url != url)
        {
            string hKey = $"{candidate.DeviceKey}|{url}";
            if (string.Equals(_dismissedHandoffKey, hKey, StringComparison.OrdinalIgnoreCase))
            {
                _pendingHandoffUrl = null;
                _activeHandoffKey = null;
                ConstellationHandoffPill.Visibility = Visibility.Collapsed;
                return;
            }
            _pendingHandoffUrl = url;
            _activeHandoffKey = hKey;
            ConstellationHandoffText.Text = $"Continue from {candidate.DisplayName}: {candidate.Handoff.Title}";
            ConstellationHandoffPill.Visibility = Visibility.Visible;
        }
        else
        {
            _pendingHandoffUrl = null;
            _activeHandoffKey = null;
            ConstellationHandoffPill.Visibility = Visibility.Collapsed;
        }
    }

    private void ConstellationHandoffPill_Click(object sender, RoutedEventArgs e)
    {
        var constellation = App.Current?.Services?.GetService<Services.IOrbitConstellationService>();
        if (!string.IsNullOrWhiteSpace(_pendingHandoffUrl))
        {
            App.Current?.Services?.GetService<Services.IPrismService>()?.RequestOpenUrlInPrism(_pendingHandoffUrl, openInNewTab: true);
            NavigateToTab(10);
        }
        else
        {
            constellation?.ClearAckToast();
        }
        ConstellationHandoffPill.Visibility = Visibility.Collapsed;
    }

    private void ConstellationCamAcceptBtn_Click(object sender, RoutedEventArgs e)
    {
        var constellation = App.Current?.Services?.GetService<Services.IOrbitConstellationService>();
        if (constellation?.PendingCameraInvite is Daily.Models.OrbitCameraShareInvite invite)
        {
            OrbitMultiCamWindow.OpenOrFocus();
            _ = constellation.AcceptCameraShareAsync(invite);
        }
        ConstellationHandoffPill.Visibility = Visibility.Collapsed;
    }

    private void ConstellationHandoffCloseBtn_Click(object sender, RoutedEventArgs e)
    {
        var constellation = App.Current?.Services?.GetService<Services.IOrbitConstellationService>();
        if (constellation?.PendingCameraInvite is Daily.Models.OrbitCameraShareInvite invite)
        {
            _ = constellation.DeclineCameraShareAsync(invite);
            ConstellationHandoffPill.Visibility = Visibility.Collapsed;
            return;
        }
        DismissCurrentHandoffBanner();
    }

    private void ConstellationHandoffPill_ManipulationDelta(object sender, Microsoft.UI.Xaml.Input.ManipulationDeltaRoutedEventArgs e)
    {
        if (ConstellationHandoffTransform != null)
        {
            ConstellationHandoffTransform.Y = Math.Min(0, ConstellationHandoffTransform.Y + e.Delta.Translation.Y);
        }
    }

    private void ConstellationHandoffPill_ManipulationCompleted(object sender, Microsoft.UI.Xaml.Input.ManipulationCompletedRoutedEventArgs e)
    {
        if (ConstellationHandoffTransform != null)
        {
            ConstellationHandoffTransform.Y = 0;
        }
        if (e.Cumulative.Translation.Y < -18)
        {
            DismissCurrentHandoffBanner();
        }
    }

    private void DismissCurrentHandoffBanner()
    {
        var constellation = App.Current?.Services?.GetService<Services.IOrbitConstellationService>();
        if (!string.IsNullOrWhiteSpace(constellation?.LastAckToast))
        {
            constellation.ClearAckToast();
        }
        else if (!string.IsNullOrWhiteSpace(_activeHandoffKey))
        {
            _dismissedHandoffKey = _activeHandoffKey;
        }
        ConstellationHandoffPill.Visibility = Visibility.Collapsed;
    }

    private void ConstellationPanel_OpenPrismUrlRequested(string url, string? _)
    {
        App.Current?.Services?.GetService<Services.IPrismService>()?.RequestOpenUrlInPrism(url, openInNewTab: true);
        NavigateToTab(10);
    }

    // ── Window management ─────────────────────────────────────────────────────

    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr hwnd);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out RECT pvAttribute, int cbAttribute);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    private const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;

    private (int left, int top, int right, int bottom) GetWindowMargins()
    {
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        if (GetWindowRect(hwnd, out RECT windowRect) &&
            DwmGetWindowAttribute(hwnd, DWMWA_EXTENDED_FRAME_BOUNDS, out RECT frameRect, Marshal.SizeOf(typeof(RECT))) == 0)
        {
            int left = frameRect.Left - windowRect.Left;
            int top = frameRect.Top - windowRect.Top;
            int right = windowRect.Right - frameRect.Right;
            int bottom = windowRect.Bottom - frameRect.Bottom;
            return (left, top, right, bottom);
        }
        return (7, 0, 7, 7); // Default fallback margins for Windows 10/11 standard borders
    }

    private double GetDpiScale()
    {
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        uint dpi = GetDpiForWindow(hwnd);
        return dpi > 0 ? (double)dpi / 96.0 : 1.0;
    }

    private void UpdateTitleBarElementsVisibility()
    {
        double scale = GetDpiScale();
        double logicalWidth = AppWindow.Size.Width / scale;

        if (logicalWidth < 640)
        {
            if (TitleBarDateText != null)
                TitleBarDateText.Visibility = Visibility.Collapsed;
            if (TitleBarUserEmailText != null)
                TitleBarUserEmailText.Visibility = Visibility.Collapsed;
        }
        else
        {
            if (TitleBarDateText != null)
                TitleBarDateText.Visibility = Visibility.Visible;
            if (TitleBarUserEmailText != null)
                TitleBarUserEmailText.Visibility = Visibility.Visible;
        }
    }

    private void ConfigureStartupWindow()
    {
        if (AppWindow.Presenter is OverlappedPresenter overlappedPresenter)
        {
            overlappedPresenter.IsResizable = true;
            overlappedPresenter.IsMaximizable = true;
            overlappedPresenter.IsMinimizable = true;
        }

        // Restore saved position/size if available
        if (_settings.HasWindowPosition && _settings.WindowWidth > 0 && _settings.WindowHeight > 0)
        {
            AppWindow.MoveAndResize(new RectInt32(_settings.WindowX, _settings.WindowY, _settings.WindowWidth, _settings.WindowHeight));
            return;
        }

        // Default: Copilot-style — wide, lower-centre, floating above the taskbar.
        // Measured on this machine: 1380×790 logical px, centred horizontally, bottom-aligned to work area.
        var displayArea = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary);
        var workArea = displayArea.WorkArea;

        var hwnd2 = WinRT.Interop.WindowNative.GetWindowHandle(this);
        double scale2 = GetDpiForWindow(hwnd2) / 96.0;

        int width  = Math.Min((int)(1380 * scale2), workArea.Width);
        int height = Math.Min((int)(790  * scale2), workArea.Height);

        // Horizontally centred, vertically bottom-aligned (leaves taskbar gap via workArea)
        int x = workArea.X + (workArea.Width  - width)  / 2;
        int y = workArea.Y +  workArea.Height - height;

        AppWindow.MoveAndResize(new RectInt32(x, y, width, height));
    }

    private void AppWindow_Changed(AppWindow sender, AppWindowChangedEventArgs args)
    {
        if (sender.Presenter is OverlappedPresenter op)
        {
            if (op.State == OverlappedPresenterState.Minimized)
            {
                Daily_WinUI.Controls.GlassWidgetContainer.PauseAll();
            }
            else if (sender.IsVisible)
            {
                Daily_WinUI.Controls.GlassWidgetContainer.ResumeAll();
            }
        }

        if (args.DidVisibilityChange && sender.IsVisible)
        {
            ScheduleTaskbarOverlayRefresh();
        }

        if (!args.DidPositionChange && !args.DidSizeChange) return;

        // Enforce minimum window size (400×400 logical px, converted to physical)
        double scale = GetDpiScale();
        int minWidthPx = (int)(400 * scale);
        int minHeightPx = (int)(400 * scale);
        var size = sender.Size;
        if (size.Width < minWidthPx || size.Height < minHeightPx)
        {
            sender.ResizeClient(new SizeInt32(
                Math.Max(size.Width,  minWidthPx),
                Math.Max(size.Height, minHeightPx)));
            return; // ResizeClient fires another Changed — skip saving on the clamped event
        }

        var bounds = sender.Position;
        _settings.WindowX = bounds.X;
        _settings.WindowY = bounds.Y;
        _settings.WindowWidth = size.Width;
        _settings.WindowHeight = size.Height;
        _settings.HasWindowPosition = true;

        UpdateTitleBarElementsVisibility();
    }

    private void AppTitleBar_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        double scale = GetDpiScale();
        if (scale > 0 && AppWindow.TitleBar != null)
        {
            // Snap our grid height to exactly match the OS caption-button height
            double captionHeight = AppWindow.TitleBar.Height / scale;
            AppTitleBar.Height = captionHeight;

            // Keep the spacer column wide enough to clear the system buttons
            if (RightPaddingColumn != null)
                RightPaddingColumn.Width = new GridLength(AppWindow.TitleBar.RightInset / scale);
        }

        UpdateTitleBarElementsVisibility();
    }

    private void DockNormal_Click(object sender, RoutedEventArgs e)
    {
        var displayArea = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary);
        var workArea = displayArea.WorkArea;

        double scale = GetDpiScale();

        int targetWidth = Math.Min((int)(1380 * scale), workArea.Width);
        int targetHeight = Math.Min((int)(790 * scale), workArea.Height);

        var margins = GetWindowMargins();

        int x = workArea.X + (workArea.Width - targetWidth) / 2 - margins.left;
        int y = workArea.Y + workArea.Height - targetHeight - margins.top;
        int width = targetWidth + margins.left + margins.right;
        int height = targetHeight + margins.top + margins.bottom;

        AppWindow.MoveAndResize(new RectInt32(x, y, width, height));
    }

    private void DockLeft_Click(object sender, RoutedEventArgs e)
    {
        var displayArea = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary);
        var workArea = displayArea.WorkArea;

        double scale = GetDpiScale();

        int targetWidth = Math.Min((int)(480 * scale), workArea.Width);
        int targetHeight = workArea.Height;

        var margins = GetWindowMargins();

        int x = workArea.X - margins.left;
        int y = workArea.Y - margins.top;
        int width = targetWidth + margins.left + margins.right;
        int height = targetHeight + margins.top + margins.bottom;

        AppWindow.MoveAndResize(new RectInt32(x, y, width, height));
    }

    private void DockRight_Click(object sender, RoutedEventArgs e)
    {
        var displayArea = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary);
        var workArea = displayArea.WorkArea;

        double scale = GetDpiScale();

        int targetWidth = Math.Min((int)(480 * scale), workArea.Width);
        int targetHeight = workArea.Height;

        var margins = GetWindowMargins();

        int x = workArea.X + workArea.Width - targetWidth - margins.left;
        int y = workArea.Y - margins.top;
        int width = targetWidth + margins.left + margins.right;
        int height = targetHeight + margins.top + margins.bottom;

        AppWindow.MoveAndResize(new RectInt32(x, y, width, height));
    }

    private void AppWindow_Closing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        if (_isExiting)
        {
            return;
        }

        var settings = SettingsService.Load();
        if (settings.CloseToTray)
        {
            args.Cancel = true;
            _hasAppliedInitialTaskbarOverlay = false;
            sender.Hide();
            Daily_WinUI.Controls.GlassWidgetContainer.PauseAll();
        }
    }

    private void MainWindow_Closed(object sender, WindowEventArgs args)
    {
        _dateTimer?.Stop();
        SettingsService.Save(_settings);
        TrayIcon?.Dispose();

        _companionWindow?.Close();
        App.Current.CloseAllSecondaryWindows();
    }

    private TaskbarCompanionWindow? _companionWindow;

    public void ToggleTaskbarCompanion()
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            if (_companionWindow == null)
            {
                _companionWindow = new TaskbarCompanionWindow();
            }

            if (_companionWindow.IsVisible)
            {
                _companionWindow.Hide();
            }
            else
            {
                _companionWindow.ShowNearTray();
            }
        });
    }

    private void LogTray(string message)
    {
        string logLine = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] {message}{Environment.NewLine}";
        System.Diagnostics.Debug.WriteLine(message);
        try
        {
            string path = System.IO.Path.Combine(System.AppContext.BaseDirectory, "tray_icon_debug.log");
            System.IO.File.AppendAllText(path, logLine);
        }
        catch { }
    }

    public static H.NotifyIcon.TaskbarIcon? RootedTrayIcon { get; private set; }

    private void InitializeTaskbarIcon()
    {
        LogTray("[TrayIcon] Initializing TaskbarIcon...");
        try
        {
            if (TrayIcon != null)
            {
                RootedTrayIcon = TrayIcon;
                TrayIcon.ToolTipText = "DayOne";
                TrayIcon.NoLeftClickDelay = true;
                TrayIcon.MenuActivation = H.NotifyIcon.Core.PopupActivationMode.RightClick;

                // H.NotifyIcon.WinUI PopupMenu mode uses native Win32 HMENU and ONLY executes MenuFlyoutItem.Command
                // (XAML Click handlers are ignored). Bind all ICommands first, then assign TrayIcon.ContextFlyout
                // once (never null, as H.NotifyIcon throws ArgumentNullException if ContextFlyout is set to null).
                TrayShowItem.Command = new RelayCommand(() =>
                {
                    LogTray("[TrayIcon] Command: Show DayOne.");
                    DispatcherQueue.TryEnqueue(ShowAndActivate);
                });
                TrayToggleWidgetsItem.Command = new RelayCommand(() =>
                {
                    LogTray("[TrayIcon] Command: Toggle Desktop Widgets.");
                    DispatcherQueue.TryEnqueue(() => DesktopWidgets.DesktopWidgetManager.Instance.ToggleVisibility());
                });
                TrayLockWidgetsItem.Command = new RelayCommand(() =>
                {
                    LogTray("[TrayIcon] Command: Lock/Unlock Desktop Widgets.");
                    DispatcherQueue.TryEnqueue(() =>
                    {
                        var s = Daily_WinUI.Services.SettingsService.Load();
                        DesktopWidgets.DesktopWidgetManager.Instance.SetAllLocked(!s.DesktopWidgetsLocked);
                    });
                });
                TrayRefreshWidgetsItem.Command = new RelayCommand(() =>
                {
                    LogTray("[TrayIcon] Command: Refresh Desktop Widgets.");
                    DispatcherQueue.TryEnqueue(() => DesktopWidgets.DesktopWidgetManager.Instance.RefreshAllWidgets());
                });
                TrayResetWidgetsItem.Command = new RelayCommand(() =>
                {
                    LogTray("[TrayIcon] Command: Reset Desktop Widgets.");
                    DispatcherQueue.TryEnqueue(() => DesktopWidgets.DesktopWidgetManager.Instance.ResetToDefaults());
                });

                TrayAddCombinedItem.Command = new RelayCommand(() =>
                {
                    LogTray("[TrayIcon] Command: Add Combined Widget.");
                    DispatcherQueue.TryEnqueue(() => DesktopWidgets.DesktopWidgetManager.Instance.AddWidget(DesktopWidgets.DesktopWidgetType.Combined, DesktopWidgets.DesktopWidgetSize.Medium, 100, 100));
                });
                TrayAddBubblesItem.Command = new RelayCommand(() =>
                {
                    LogTray("[TrayIcon] Command: Add Bubbles Widget.");
                    DispatcherQueue.TryEnqueue(() => DesktopWidgets.DesktopWidgetManager.Instance.AddWidget(DesktopWidgets.DesktopWidgetType.Bubbles, DesktopWidgets.DesktopWidgetSize.Small, 100, 100));
                });
                TrayAddSmokesItem.Command = new RelayCommand(() =>
                {
                    LogTray("[TrayIcon] Command: Add Smokes Widget.");
                    DispatcherQueue.TryEnqueue(() => DesktopWidgets.DesktopWidgetManager.Instance.AddWidget(DesktopWidgets.DesktopWidgetType.Smokes, DesktopWidgets.DesktopWidgetSize.Small, 100, 100));
                });
                TrayAddMoneyItem.Command = new RelayCommand(() =>
                {
                    LogTray("[TrayIcon] Command: Add Money Widget.");
                    DispatcherQueue.TryEnqueue(() => DesktopWidgets.DesktopWidgetManager.Instance.AddWidget(DesktopWidgets.DesktopWidgetType.Money, DesktopWidgets.DesktopWidgetSize.Medium, 100, 100));
                });
                TrayAddSleepItem.Command = new RelayCommand(() =>
                {
                    LogTray("[TrayIcon] Command: Add Sleep Widget.");
                    DispatcherQueue.TryEnqueue(() => DesktopWidgets.DesktopWidgetManager.Instance.AddWidget(DesktopWidgets.DesktopWidgetType.Sleep, DesktopWidgets.DesktopWidgetSize.Medium, 100, 100));
                });
                TrayAddStressItem.Command = new RelayCommand(() =>
                {
                    LogTray("[TrayIcon] Command: Add Stress Widget.");
                    DispatcherQueue.TryEnqueue(() => DesktopWidgets.DesktopWidgetManager.Instance.AddWidget(DesktopWidgets.DesktopWidgetType.Stress, DesktopWidgets.DesktopWidgetSize.Small, 100, 100));
                });
                TrayAddReadinessItem.Command = new RelayCommand(() =>
                {
                    LogTray("[TrayIcon] Command: Add Readiness Widget.");
                    DispatcherQueue.TryEnqueue(() => DesktopWidgets.DesktopWidgetManager.Instance.AddWidget(DesktopWidgets.DesktopWidgetType.Readiness, DesktopWidgets.DesktopWidgetSize.Medium, 100, 100));
                });
                TrayAddCosmosItem.Command = new RelayCommand(() =>
                {
                    LogTray("[TrayIcon] Command: Add Cosmos Widget.");
                    DispatcherQueue.TryEnqueue(() => DesktopWidgets.DesktopWidgetManager.Instance.AddWidget(DesktopWidgets.DesktopWidgetType.Cosmos, DesktopWidgets.DesktopWidgetSize.Small, 100, 100));
                });
                TrayAddTagdosItem.Command = new RelayCommand(() =>
                {
                    LogTray("[TrayIcon] Command: Add TagDoS Widget.");
                    DispatcherQueue.TryEnqueue(() => DesktopWidgets.DesktopWidgetManager.Instance.AddWidget(DesktopWidgets.DesktopWidgetType.TagDos, DesktopWidgets.DesktopWidgetSize.Medium, 100, 100));
                });
                TrayAddPoesisItem.Command = new RelayCommand(() =>
                {
                    LogTray("[TrayIcon] Command: Add Poesis Widget.");
                    DispatcherQueue.TryEnqueue(() => DesktopWidgets.DesktopWidgetManager.Instance.AddWidget(DesktopWidgets.DesktopWidgetType.Poesis, DesktopWidgets.DesktopWidgetSize.Medium, 100, 100));
                });
                TrayAddWeatherItem.Command = new RelayCommand(() =>
                {
                    LogTray("[TrayIcon] Command: Add Weather Widget.");
                    DispatcherQueue.TryEnqueue(() => DesktopWidgets.DesktopWidgetManager.Instance.AddWidget(DesktopWidgets.DesktopWidgetType.Weather, DesktopWidgets.DesktopWidgetSize.Medium, 100, 100));
                });

                TrayExitItem.Command = new RelayCommand(() =>
                {
                    LogTray("[TrayIcon] Command: Exit DayOne.");
                    DispatcherQueue.TryEnqueue(ExitApp);
                });

                TrayIcon.ContextFlyout = TrayContextMenu;
                TrayContextMenu.Opened += (s, e) => LogTray("[TrayIcon] ContextFlyout opened successfully.");
                TrayContextMenu.Closed += (s, e) => LogTray("[TrayIcon] ContextFlyout closed.");
                TrayIcon.LeftClickCommand = new RelayCommand(() =>
                {
                    LogTray("[TrayIcon] LeftClickCommand invoked: toggling taskbar companion.");
                    ToggleTaskbarCompanion();
                });
                TrayIcon.DoubleClickCommand = new RelayCommand(() =>
                {
                    LogTray("[TrayIcon] DoubleClickCommand invoked: restoring main window.");
                    ShowAndActivate();
                });
                UpdateTrayIcon();
                LogTray("[TrayIcon] TaskbarIcon properties set and initialized successfully.");
            }
            else
            {
                LogTray("[TrayIcon] ERROR: TrayIcon is null in InitializeTaskbarIcon.");
            }
        }
        catch (Exception ex)
        {
            LogTray($"[TrayIcon] ERROR initializing TaskbarIcon: {ex}");
        }
    }

    private void TrayShow_Click(object sender, RoutedEventArgs e)
    {
        LogTray("[TrayIcon] TrayShow_Click invoked.");
        ShowAndActivate();
    }

    private void TrayExit_Click(object sender, RoutedEventArgs e)
    {
        LogTray("[TrayIcon] TrayExit_Click invoked.");
        ExitApp();
    }

    private void TrayToggleDesktopWidgets_Click(object sender, RoutedEventArgs e)
    {
        LogTray("[TrayIcon] TrayToggleDesktopWidgets_Click invoked.");
        DesktopWidgets.DesktopWidgetManager.Instance.ToggleVisibility();
    }

    private void TrayToggleLockWidgets_Click(object sender, RoutedEventArgs e)
    {
        LogTray("[TrayIcon] TrayToggleLockWidgets_Click invoked.");
        _settings.DesktopWidgetsLocked = !_settings.DesktopWidgetsLocked;
        DesktopWidgets.DesktopWidgetManager.Instance.SetAllLocked(_settings.DesktopWidgetsLocked);
    }

    private void TrayRefreshWidgets_Click(object sender, RoutedEventArgs e)
    {
        LogTray("[TrayIcon] TrayRefreshWidgets_Click invoked.");
        DesktopWidgets.DesktopWidgetManager.Instance.RefreshAllWidgets();
    }

    private void TrayResetWidgets_Click(object sender, RoutedEventArgs e)
    {
        LogTray("[TrayIcon] TrayResetWidgets_Click invoked.");
        DesktopWidgets.DesktopWidgetManager.Instance.ResetToDefaults();
    }

    private void TrayAddCombinedWidget_Click(object sender, RoutedEventArgs e)
    {
        LogTray("[TrayIcon] TrayAddCombinedWidget_Click invoked.");
        DispatcherQueue.TryEnqueue(() =>
            DesktopWidgets.DesktopWidgetManager.Instance.AddWidget(DesktopWidgets.DesktopWidgetType.Combined, DesktopWidgets.DesktopWidgetSize.Medium, 200, 200));
    }

    private void TrayAddBubblesWidget_Click(object sender, RoutedEventArgs e)
    {
        LogTray("[TrayIcon] TrayAddBubblesWidget_Click invoked.");
        DispatcherQueue.TryEnqueue(() =>
            DesktopWidgets.DesktopWidgetManager.Instance.AddWidget(DesktopWidgets.DesktopWidgetType.Bubbles, DesktopWidgets.DesktopWidgetSize.Small, 200, 200));
    }

    private void TrayAddSmokesWidget_Click(object sender, RoutedEventArgs e)
    {
        LogTray("[TrayIcon] TrayAddSmokesWidget_Click invoked.");
        DispatcherQueue.TryEnqueue(() =>
            DesktopWidgets.DesktopWidgetManager.Instance.AddWidget(DesktopWidgets.DesktopWidgetType.Smokes, DesktopWidgets.DesktopWidgetSize.Small, 200, 200));
    }

    private void TrayAddMoneyWidget_Click(object sender, RoutedEventArgs e)
    {
        LogTray("[TrayIcon] TrayAddMoneyWidget_Click invoked.");
        DispatcherQueue.TryEnqueue(() =>
            DesktopWidgets.DesktopWidgetManager.Instance.AddWidget(DesktopWidgets.DesktopWidgetType.Money, DesktopWidgets.DesktopWidgetSize.Medium, 200, 200));
    }

    private void TrayAddSleepWidget_Click(object sender, RoutedEventArgs e)
    {
        LogTray("[TrayIcon] TrayAddSleepWidget_Click invoked.");
        DispatcherQueue.TryEnqueue(() =>
            DesktopWidgets.DesktopWidgetManager.Instance.AddWidget(DesktopWidgets.DesktopWidgetType.Sleep, DesktopWidgets.DesktopWidgetSize.Medium, 200, 200));
    }

    private void TrayAddStressWidget_Click(object sender, RoutedEventArgs e)
    {
        LogTray("[TrayIcon] TrayAddStressWidget_Click invoked.");
        DispatcherQueue.TryEnqueue(() =>
            DesktopWidgets.DesktopWidgetManager.Instance.AddWidget(DesktopWidgets.DesktopWidgetType.Stress, DesktopWidgets.DesktopWidgetSize.Medium, 200, 200));
    }

    private void TrayAddReadinessWidget_Click(object sender, RoutedEventArgs e)
    {
        LogTray("[TrayIcon] TrayAddReadinessWidget_Click invoked.");
        DispatcherQueue.TryEnqueue(() =>
            DesktopWidgets.DesktopWidgetManager.Instance.AddWidget(DesktopWidgets.DesktopWidgetType.Readiness, DesktopWidgets.DesktopWidgetSize.Medium, 200, 200));
    }

    private void TrayAddCosmosWidget_Click(object sender, RoutedEventArgs e)
    {
        LogTray("[TrayIcon] TrayAddCosmosWidget_Click invoked.");
        DispatcherQueue.TryEnqueue(() =>
            DesktopWidgets.DesktopWidgetManager.Instance.AddWidget(DesktopWidgets.DesktopWidgetType.Cosmos, DesktopWidgets.DesktopWidgetSize.Medium, 200, 200));
    }

    private void TrayAddTagdosWidget_Click(object sender, RoutedEventArgs e)
    {
        LogTray("[TrayIcon] TrayAddTagdosWidget_Click invoked.");
        DispatcherQueue.TryEnqueue(() =>
            DesktopWidgets.DesktopWidgetManager.Instance.AddWidget(DesktopWidgets.DesktopWidgetType.TagDos, DesktopWidgets.DesktopWidgetSize.Medium, 200, 200));
    }

    private void TrayAddWeatherWidget_Click(object sender, RoutedEventArgs e)
    {
        LogTray("[TrayIcon] TrayAddWeatherWidget_Click invoked.");
        DispatcherQueue.TryEnqueue(() =>
            DesktopWidgets.DesktopWidgetManager.Instance.AddWidget(DesktopWidgets.DesktopWidgetType.Weather, DesktopWidgets.DesktopWidgetSize.Medium, 200, 200));
    }

    private void SetupThemeWatcher()
    {
        try
        {
            _uiSettings = new Windows.UI.ViewManagement.UISettings();
            _uiSettings.ColorValuesChanged += (sender, args) =>
            {
                LogTray("[TrayIcon] System theme color values changed.");
                DispatcherQueue.TryEnqueue(() =>
                {
                    UpdateTrayIcon();
                    UpdateAppThemeFromSystem();
                });
            };
        }
        catch (Exception ex)
        {
            LogTray($"[TrayIcon] ERROR setting up theme watcher: {ex}");
        }
    }

    public void UpdateAppThemeFromSystem()
    {
        try
        {
            if (SkinManager.IsLcars)
            {
                ApplyLcarsChromeVisuals();
                return;
            }
            bool isLightTheme = IsAppsUseLightTheme();
            var targetTheme = isLightTheme ? ElementTheme.Light : ElementTheme.Dark;
            LogTray($"[TrayIcon] Updating App Theme from System: {targetTheme}");
            
            if (this.Content is FrameworkElement root)
            {
                root.RequestedTheme = targetTheme;
            }

            UpdateThemeIcon(isDark: !isLightTheme);

            if (RootFrame.Content is MainPage mainPage)
            {
                mainPage.PropagateThemeToSubWindows(targetTheme);
            }
        }
        catch (Exception ex)
        {
            LogTray($"[TrayIcon] ERROR updating App theme from system: {ex}");
        }
    }

    public void ToggleAppTheme()
    {
        try
        {
            if (SkinManager.IsLcars)
            {
                // LCARS mode is locked to true OLED black; switch back to Liquid Glass to toggle Light/Dark.
                LcarsSoundEngine.Play(LcarsSoundEffect.Alert);
                return;
            }
            if (this.Content is FrameworkElement root)
            {
                var currentTheme = root.RequestedTheme;
                if (currentTheme == ElementTheme.Default)
                {
                    currentTheme = root.ActualTheme;
                }

                var newTheme = currentTheme == ElementTheme.Dark ? ElementTheme.Light : ElementTheme.Dark;
                LogTray($"[TrayIcon] Toggling App Theme manually to: {newTheme}");
                root.RequestedTheme = newTheme;

                UpdateThemeIcon(isDark: newTheme == ElementTheme.Dark);

                if (RootFrame.Content is MainPage mainPage)
                {
                    mainPage.PropagateThemeToSubWindows(newTheme);
                }
            }
        }
        catch (Exception ex)
        {
            LogTray($"[TrayIcon] ERROR toggling App theme: {ex}");
        }
    }

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int nIndex);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetricsForDpi(int nIndex, uint dpi);

    private static System.Drawing.Size GetTrayIconPixelSize()
    {
        try
        {
            uint dpi = ActiveHwnd != IntPtr.Zero ? GetDpiForWindow(ActiveHwnd) : 96u;
            int cx = dpi > 0 ? GetSystemMetricsForDpi(49 /* SM_CXSMICON */, dpi) : GetSystemMetrics(49);
            int cy = dpi > 0 ? GetSystemMetricsForDpi(50 /* SM_CYSMICON */, dpi) : GetSystemMetrics(50);
            if (cx <= 0 || cy <= 0) return new System.Drawing.Size(32, 32);
            return new System.Drawing.Size(cx, cy);
        }
        catch
        {
            return new System.Drawing.Size(32, 32);
        }
    }

    private void UpdateTrayIcon()
    {
        if (TrayIcon == null)
        {
            LogTray("[TrayIcon] UpdateTrayIcon called but TrayIcon is null.");
            return;
        }

        bool isLightTheme = IsSystemUsesLightTheme();
        string relativePath = SkinManager.GetTrayIconPath(isLightTheme);
        var desiredSize = GetTrayIconPixelSize();
        
        try
        {
            string absolutePath = System.IO.Path.Combine(System.AppContext.BaseDirectory, relativePath);
            LogTray($"[TrayIcon] Setting Icon ({desiredSize.Width}x{desiredSize.Height}) using path: {absolutePath}");
            if (System.IO.File.Exists(absolutePath))
            {
                var oldIcon = TrayIcon.Icon;
                TrayIcon.Icon = new System.Drawing.Icon(absolutePath, desiredSize);
                oldIcon?.Dispose();
                LogTray("[TrayIcon] Successfully loaded and set system tray Icon using DPI-aware System.Drawing.Icon.");
                return;
            }
            
            // Fallback 1: active window AppIcon
            string appIconPath = System.IO.Path.Combine(System.AppContext.BaseDirectory, SkinManager.GetWindowIconPath().Replace('/', System.IO.Path.DirectorySeparatorChar));
            if (System.IO.File.Exists(appIconPath))
            {
                var oldIcon = TrayIcon.Icon;
                TrayIcon.Icon = new System.Drawing.Icon(appIconPath, desiredSize);
                oldIcon?.Dispose();
                LogTray("[TrayIcon] Loaded fallback AppIcon.");
                return;
            }

            // Fallback 2: Extract from executable process
            var exePath = System.Environment.ProcessPath;
            if (!string.IsNullOrEmpty(exePath))
            {
                var exeIcon = System.Drawing.Icon.ExtractAssociatedIcon(exePath);
                if (exeIcon != null)
                {
                    var oldIcon = TrayIcon.Icon;
                    TrayIcon.Icon = exeIcon;
                    oldIcon?.Dispose();
                    LogTray("[TrayIcon] Loaded fallback from process executable.");
                }
            }
        }
        catch (Exception ex)
        {
            LogTray($"[TrayIcon] Exception setting Icon: {ex}");
        }
    }

    private bool IsSystemUsesLightTheme()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            var value = key?.GetValue("SystemUsesLightTheme");
            return value is int i && i == 1;
        }
        catch
        {
            return false;
        }
    }

    private bool IsAppsUseLightTheme()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            var value = key?.GetValue("AppsUseLightTheme");
            return value is int i && i == 1;
        }
        catch
        {
            return true;
        }
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    private DateTime _lastForegroundSyncUtc = DateTime.UtcNow;
    private DateTime _lastHealthForegroundSyncUtc = DateTime.UtcNow;
    private bool _hasAppliedInitialTaskbarOverlay = false;

    private void ScheduleTaskbarOverlayRefresh()
    {
        SkinManager.ApplyTaskbarOverlay(AppWindow);
        _ = System.Threading.Tasks.Task.Run(async () =>
        {
            await System.Threading.Tasks.Task.Delay(450);
            DispatcherQueue?.TryEnqueue(() => SkinManager.ApplyTaskbarOverlay(AppWindow));
        });
    }

    private void MainWindow_Activated(object sender, WindowActivatedEventArgs args)
    {
        if (args.WindowActivationState == WindowActivationState.Deactivated)
            return;

        if (!_hasAppliedInitialTaskbarOverlay)
        {
            _hasAppliedInitialTaskbarOverlay = true;
            ScheduleTaskbarOverlayRefresh();
        }

        var nowUtc = DateTime.UtcNow;
        var rssServiceForResume = App.Current?.Services?.GetService<Daily.Services.IRssFeedService>();
        if (rssServiceForResume != null && rssServiceForResume.IsFeedStale())
        {
            _ = System.Threading.Tasks.Task.Run(() => rssServiceForResume.RefreshCurrentFeedIfStaleAsync());
        }

        bool runFullSync = (nowUtc - _lastForegroundSyncUtc) >= TimeSpan.FromMinutes(3);
        bool runHealthDeltaPull = (nowUtc - _lastHealthForegroundSyncUtc) >= TimeSpan.FromSeconds(60);
        if (!runFullSync && !runHealthDeltaPull)
            return;

        if (runFullSync)
        {
            _lastForegroundSyncUtc = nowUtc;
        }
        _lastHealthForegroundSyncUtc = nowUtc;
        System.Threading.Tasks.Task.Run(async () =>
        {
            try
            {
                var guardian = App.Current?.Services?.GetService<Daily.Services.Auth.ISupabaseSessionGuardian>();
                if (guardian != null)
                {
                    await guardian.EnsureValidSessionAsync();
                }

                if (runFullSync)
                {
                    var syncService = App.Current?.Services?.GetService<Daily.Services.ISyncService>();
                    if (syncService != null)
                    {
                        await syncService.SyncAsync(Daily.Services.SyncScope.All);
                    }
                }

                var healthService = App.Current?.Services?.GetService<Daily.Services.Health.IHealthService>();
                if (healthService != null)
                {
                    await healthService.PullDeltasAsync();
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[MainWindow] Foreground activation sync warning: {ex.Message}");
            }
        });
    }

    public void ShowAndActivate()
    {
        AppWindow.Show();
        this.Activate();
        Daily_WinUI.Controls.GlassWidgetContainer.ResumeAll();
        ScheduleTaskbarOverlayRefresh();

        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        if (hwnd != IntPtr.Zero)
        {
            ShowWindow(hwnd, 9); // SW_RESTORE
            SetForegroundWindow(hwnd);
        }

        _lastForegroundSyncUtc = DateTime.UtcNow;
        _lastHealthForegroundSyncUtc = DateTime.UtcNow;

        // Run background session validation and catch-up sync on restoration
        System.Threading.Tasks.Task.Run(async () =>
        {
            try
            {
                var guardian = App.Current.Services.GetService<Daily.Services.Auth.ISupabaseSessionGuardian>();
                if (guardian != null)
                {
                    await guardian.EnsureValidSessionAsync();
                }

                var syncService = App.Current.Services.GetService<Daily.Services.ISyncService>();
                if (syncService != null)
                {
                    await syncService.SyncAsync(Daily.Services.SyncScope.All);
                }

                var healthService = App.Current.Services.GetService<Daily.Services.Health.IHealthService>();
                if (healthService != null)
                {
                    await healthService.PullDeltasAsync();
                }

                DispatcherQueue.TryEnqueue(() =>
                {
                    if (RootFrame.Content is MainPage mainPage)
                    {
                        _ = mainPage.RefreshSilentFromBackgroundAsync();
                    }
                });
            }
            catch (System.Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[MainWindow] Restore background sync failed: {ex.Message}");
            }
        });
    }

    private void OnAppSkinChanged(AppUiSkin _)
    {
        DispatcherQueue?.TryEnqueue(ApplyLcarsChromeVisuals);
    }

    private void ApplyLcarsChromeVisuals()
    {
        bool isLcars = SkinManager.IsLcars;
        if (LcarsTelemetryStrip != null)
        {
            LcarsTelemetryStrip.Visibility = isLcars ? Visibility.Visible : Visibility.Collapsed;
            if (isLcars)
            {
                var p = SkinManager.CurrentPalette;
                LcarsStripElbowCap.Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(p.Primary);
                LcarsStripAccentBlock.Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(p.Accent);
                LcarsStripRule.Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(p.Highlight);
                LcarsStripRightCap.Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(p.Info);
                LcarsStripSkinLabel.Text = SkinManager.CurrentSkin.ShortLabel();
                LcarsStardateText.Text = $"STARDATE {LcarsStardate.NowString()}";
                LcarsStardateText.Foreground = new Microsoft.UI.Xaml.Media.SolidColorBrush(p.Secondary);
                UpdateThemeIcon(isDark: true);
            }
        }
        if (AppTitleBar != null)
        {
            AppTitleBar.Background = isLcars
                ? new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Black)
                : new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent);
        }
        try
        {
            if (TitleBarOrbitIcon != null)
            {
                TitleBarOrbitIcon.Source = new BitmapImage(new Uri(SkinManager.GetOrbitLogoUnplated32Uri()))
                {
                    DecodePixelWidth = 64,
                    DecodePixelHeight = 64
                };
            }
            if (LoadingGemIcon != null)
            {
                LoadingGemIcon.Source = new BitmapImage(new Uri(SkinManager.GetOrbitLogo256Uri()))
                {
                    DecodePixelWidth = 256,
                    DecodePixelHeight = 256
                };
            }
            UpdateTrayIcon();
        }
        catch { }
    }

    public void ExitApp()
    {
        _isExiting = true;
        DesktopWidgets.WidgetsHostIpc.ShutdownHostIfLinked();
        _companionWindow?.Close();
        this.Close();
    }

    private class RelayCommand : System.Windows.Input.ICommand
    {
        private readonly Action _execute;

        public RelayCommand(Action execute)
        {
            _execute = execute ?? throw new ArgumentNullException(nameof(execute));
        }

        public bool CanExecute(object? parameter) => true;

        public void Execute(object? parameter) => _execute();

        public event EventHandler? CanExecuteChanged;
    }
}

