using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Daily.Linux.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Daily.Linux.Views;

/// <summary>
/// Polished macOS-parity Aurora Welcome &amp; Login screen with PKCE OAuth,
/// Email auth, manual callback fallback, and Liquid Glass / LCARS theming.
/// </summary>
public partial class LoginView : UserControl
{
    private CancellationTokenSource? _oauthCts;
    public event Action? Authenticated;
    public event Action? ContinueOfflineRequested;

    public LoginView()
    {
        InitializeComponent();
        ApplySkin(App.Services.GetRequiredService<LinuxSkinManager>().CurrentSkin);
    }

    public void ApplySkin(AppUiSkin skin)
    {
        try
        {
            using var s = AssetLoader.Open(new Uri(LinuxSkinManager.GetOrbitIconUri(skin)));
            OrbitLogo.Source = new Bitmap(s);
        }
        catch { }

        if (skin.IsLcars())
        {
            var palette = LcarsPalette.ForSkin(skin);
            LcarsHeaderRule.IsVisible = true;
            LcarsBadge.Background = new SolidColorBrush(palette.Primary);
            LcarsBar.Background = new SolidColorBrush(palette.Accent);
            LcarsRuleText.Text = $"DAYONE // ACCESS · STARDATE {LcarsStardate.NowString()}";
            AuroraHalo.IsVisible = false;

            LoginCard.Classes.Remove("glassCard");
            if (!LoginCard.Classes.Contains("lcarsCard")) LoginCard.Classes.Add("lcarsCard");
            LoginCard.BorderBrush = new SolidColorBrush(palette.Primary);
            GoogleBtn.Background = new SolidColorBrush(palette.Primary);
            GoogleBtn.Foreground = new SolidColorBrush(palette.TextOnBar);
            if (Application.Current?.Resources["LcarsFont"] is FontFamily font)
                TitleText.FontFamily = font;
            TitleText.Text = "DAYONE";
            TitleText.Foreground = new SolidColorBrush(palette.Primary);
            SubtitleText.Text = "LCARS ACCESS TERMINAL";
        }
        else
        {
            LcarsHeaderRule.IsVisible = false;
            AuroraHalo.IsVisible = true;

            LoginCard.Classes.Remove("lcarsCard");
            if (!LoginCard.Classes.Contains("glassCard")) LoginCard.Classes.Add("glassCard");
            LoginCard.BorderBrush = new SolidColorBrush(Color.Parse("#2EFFFFFF"));
            GoogleBtn.Background = new SolidColorBrush(Color.Parse("#F8FAFC"));
            GoogleBtn.Foreground = new SolidColorBrush(Color.Parse("#0F172A"));
            TitleText.FontFamily = FontFamily.Default;
            TitleText.Text = "DayOne";
            TitleText.Foreground = Brushes.White;
            SubtitleText.Text = "Your personal Linux operating studio";
        }
    }

    private async void OnGoogleSignInClick(object? sender, RoutedEventArgs e)
    {
        LinuxLcarsSoundEngine.Play(LcarsSoundEffect.Engage);
        _oauthCts?.Cancel();
        _oauthCts?.Dispose();
        _oauthCts = new CancellationTokenSource();
        var ct = _oauthCts.Token;

        SetBusy(true, "Opening system browser for Google PKCE sign-in...", showCancel: true);
        try
        {
            var auth = App.Services.GetRequiredService<LinuxAuthService>();
            var (ok, msg) = await auth.SignInWithGoogleAsync(ct);
            SetBusy(false, msg, isError: !ok);
            if (ok) Authenticated?.Invoke();
        }
        catch (Exception ex)
        {
            SetBusy(false, $"Google login error: {ex.Message}", isError: true);
        }
        finally
        {
            _oauthCts?.Dispose();
            _oauthCts = null;
        }
    }

    private void OnCancelAuthClick(object? sender, RoutedEventArgs e)
    {
        _oauthCts?.Cancel();
        SetBusy(false, "Sign-in cancelled.");
    }

    private async void OnEmailSignInClick(object? sender, RoutedEventArgs e)
    {
        LinuxLcarsSoundEngine.Play(LcarsSoundEffect.Confirm);
        SetBusy(true, "Signing in with email...");
        try
        {
            var auth = App.Services.GetRequiredService<LinuxAuthService>();
            var pwd = PasswordBox.Text ?? string.Empty;
            var (ok, msg) = await auth.SignInWithEmailPasswordAsync(EmailBox.Text ?? string.Empty, pwd);
            if (ok) PasswordBox.Text = string.Empty;
            SetBusy(false, msg, isError: !ok);
            if (ok) Authenticated?.Invoke();
        }
        catch (Exception ex)
        {
            SetBusy(false, $"Sign-in error: {ex.Message}", isError: true);
        }
    }

    private void OnPasswordKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) OnEmailSignInClick(sender, e);
    }

    private void OnCompleteCallbackClick(object? sender, RoutedEventArgs e)
    {
        var completed = LinuxAuthService.TryCompleteOAuthFromCallbackUrl(CallbackUrlBox.Text ?? string.Empty);
        StatusText.Foreground = new SolidColorBrush(Color.Parse(completed ? "#34D399" : "#F87171"));
        StatusText.Text = completed
            ? "OAuth callback accepted — completing sign-in..."
            : "No active Google sign-in or invalid ?code=... callback URL.";
    }

    private void OnContinueOfflineClick(object? sender, RoutedEventArgs e)
    {
        _oauthCts?.Cancel();
        LinuxLcarsSoundEngine.Play(LcarsSoundEffect.Tab);
        ContinueOfflineRequested?.Invoke();
    }

    private void SetBusy(bool busy, string message, bool isError = false, bool showCancel = false)
    {
        GoogleBtn.IsEnabled = !busy;
        EmailSignInBtn.IsEnabled = !busy;
        AuthBusyBar.IsVisible = busy;
        CancelAuthBtn.IsVisible = busy && showCancel;
        StatusText.Foreground = new SolidColorBrush(Color.Parse(isError ? "#F87171" : "#7DD3FC"));
        StatusText.Text = message;
    }
}
