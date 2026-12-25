using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.Extensions.DependencyInjection;
using Daily_WinUI.Services;
using Windows.UI;

namespace Daily_WinUI.Views;

public sealed partial class LoginPage : Page
{
    private readonly WinUIAuthService _authService;

    public LoginPage()
    {
        App.LogDiagnostic("LoginPage constructor entered");
        InitializeComponent();
        _authService = App.Current.Services.GetRequiredService<WinUIAuthService>();
        Loaded += LoginPage_Loaded;
        Unloaded += LoginPage_Unloaded;
        App.LogDiagnostic("LoginPage constructor completed");
    }

    private void LoginPage_Loaded(object sender, RoutedEventArgs e)
    {
        Daily_WinUI.Services.SkinManager.SkinChanged -= OnSkinChanged;
        Daily_WinUI.Services.SkinManager.SkinChanged += OnSkinChanged;
        ApplySkinStyling();
    }

    private void LoginPage_Unloaded(object sender, RoutedEventArgs e)
    {
        Daily_WinUI.Services.SkinManager.SkinChanged -= OnSkinChanged;
    }

    private void OnSkinChanged(AppUiSkin skin)
    {
        DispatcherQueue?.TryEnqueue(ApplySkinStyling);
    }

    private void ApplySkinStyling()
    {
        bool isLcars = Daily_WinUI.Services.SkinManager.IsLcars;
        if (isLcars)
        {
            var p = Daily_WinUI.Services.SkinManager.CurrentPalette;
            LcarsLoginHeader.Visibility = Visibility.Visible;
            LcarsHeaderLeft.Background = new SolidColorBrush(p.Primary);
            LcarsHeaderMid.Background = new SolidColorBrush(p.Accent);
            LcarsHeaderRight.Background = new SolidColorBrush(p.Secondary);
            LcarsLoginStardateText.Text = $"SD {LcarsStardate.NowString()}";

            LoginGlowEllipse.Visibility = Visibility.Collapsed;
            AppGemIcon.Visibility = Visibility.Visible;
            AppGemIcon.Source = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(new System.Uri(SkinManager.GetOrbitLogo256Uri()))
            {
                DecodePixelWidth = 256,
                DecodePixelHeight = 256
            };

            AppTitleText.Text = "DAYONE";
            AppTitleText.CharacterSpacing = 120;
            AppSubtitleText.Text = "LCARS ACCESS TERMINAL";
            AppSubtitleText.Foreground = new SolidColorBrush(p.Primary);
            WelcomeTitleText.Text = "AUTHORIZATION REQUIRED";

            GoogleSignInButton.Background = new SolidColorBrush(p.Primary);
            GoogleSignInButton.Foreground = new SolidColorBrush(Colors.Black);
            GoogleSignInButton.CornerRadius = new CornerRadius(24);
            GoogleIcon.Foreground = new SolidColorBrush(Colors.Black);
            GoogleBtnText.Text = "CONTINUE WITH GOOGLE";
        }
        else
        {
            LcarsLoginHeader.Visibility = Visibility.Collapsed;
            LoginGlowEllipse.Visibility = Visibility.Visible;
            AppGemIcon.Visibility = Visibility.Visible;
            AppGemIcon.Source = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(new System.Uri(SkinManager.GetOrbitLogo256Uri()))
            {
                DecodePixelWidth = 256,
                DecodePixelHeight = 256
            };

            AppTitleText.Text = "DayOne";
            AppTitleText.CharacterSpacing = 0;
            AppSubtitleText.Text = "Your personal dashboard";
            if (Application.Current.Resources.TryGetValue("AppFgMutedColorBrush", out var mutedBrush) && mutedBrush is Brush b)
                AppSubtitleText.Foreground = b;
            WelcomeTitleText.Text = "Welcome";

            GoogleSignInButton.Background = new SolidColorBrush(Colors.White);
            GoogleSignInButton.Foreground = new SolidColorBrush(Color.FromArgb(0xFF, 0x1F, 0x1F, 0x1F));
            GoogleSignInButton.CornerRadius = new CornerRadius(8);
            GoogleIcon.Foreground = new SolidColorBrush(Color.FromArgb(0xFF, 0x42, 0x85, 0xF4));
            GoogleBtnText.Text = "Sign in with Google";
        }
    }

    protected override void OnNavigatedTo(Microsoft.UI.Xaml.Navigation.NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        App.LogDiagnostic("LoginPage.OnNavigatedTo fired");
    }

    private async void GoogleSignInButton_Click(object sender, RoutedEventArgs e)
    {
        LcarsSoundEngine.Play(LcarsSoundEffect.Engage);
        GoogleSignInButton.IsEnabled = false;
        SkipButton.IsEnabled = false;
        LoadingPanel.Visibility = Visibility.Visible;
        ErrorText.Visibility = Visibility.Collapsed;
        StatusText.Text = "Opening browser...";

        try
        {
            StatusText.Text = "Waiting for Google sign-in...";
            var success = await _authService.SignInWithGoogleAsync();

            if (success)
            {
                StatusText.Text = "Success! Loading dashboard...";
                await Task.Delay(300); // Brief pause so user sees success

                // Navigate to the main dashboard
                (App.Current.MainWindow as MainWindow)?.DismissLoadingOverlay();
                if (Frame != null)
                {
                    Frame.Navigate(typeof(MainPage));
                }
                else if (App.Current.MainWindow is MainWindow mw)
                {
                    mw.Navigate(typeof(MainPage));
                }
            }
            else
            {
                ErrorText.Text = "Sign-in was cancelled or failed. Please try again.";
                ErrorText.Visibility = Visibility.Visible;
                LoadingPanel.Visibility = Visibility.Collapsed;
                GoogleSignInButton.IsEnabled = true;
                SkipButton.IsEnabled = true;
            }
        }
        catch (Exception ex)
        {
            ErrorText.Text = $"Error: {ex.Message}";
            ErrorText.Visibility = Visibility.Visible;
            LoadingPanel.Visibility = Visibility.Collapsed;
            GoogleSignInButton.IsEnabled = true;
            SkipButton.IsEnabled = true;
        }
    }

    private void SkipButton_Click(object sender, RoutedEventArgs e)
    {
        LcarsSoundEngine.Play(LcarsSoundEffect.Tap);
        try
        {
            // Navigate directly and instantaneously to the dashboard without waiting
            (App.Current.MainWindow as MainWindow)?.DismissLoadingOverlay();
            if (Frame != null)
            {
                Frame.Navigate(typeof(MainPage));
            }
            else if (App.Current.MainWindow is MainWindow mw)
            {
                mw.Navigate(typeof(MainPage));
            }
        }
        catch (System.Exception ex)
        {
            ErrorText.Text = $"Initialization failed: {ex.Message}";
            ErrorText.Visibility = Visibility.Visible;
        }
    }
}
