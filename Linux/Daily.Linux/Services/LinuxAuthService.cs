using System.Diagnostics;
using System.Web;
using Supabase.Gotrue;
using Supabase.Gotrue.Interfaces;
using static Supabase.Gotrue.Constants;

namespace Daily.Linux.Services;

/// <summary>
/// Supabase PKCE Google OAuth + Email/Password authentication service for Daily.Linux.
/// </summary>
public sealed class LinuxAuthService
{
    public const string OAuthRedirectUri = "com.intellidream.daily.desktop://login-callback";

    private readonly Supabase.Client _supabase;
    public static volatile TaskCompletionSource<string>? OAuthCallbackTcs;

    public bool IsAuthenticated => _supabase.Auth.CurrentSession != null && !string.IsNullOrEmpty(_supabase.Auth.CurrentSession.AccessToken);
    public string? CurrentUserEmail => _supabase.Auth.CurrentSession?.User?.Email;
    public string? CurrentUserId => _supabase.Auth.CurrentSession?.User?.Id;

    public string? CurrentUserAvatarUrl
    {
        get
        {
            var metadata = _supabase.Auth.CurrentSession?.User?.UserMetadata;
            if (metadata == null) return null;
            if (metadata.TryGetValue("avatar_url", out var avatar) && avatar != null) return avatar.ToString();
            if (metadata.TryGetValue("picture", out var picture) && picture != null) return picture.ToString();
            return null;
        }
    }

    public string? CurrentUserDisplayName
    {
        get
        {
            var metadata = _supabase.Auth.CurrentSession?.User?.UserMetadata;
            if (metadata != null)
            {
                if (metadata.TryGetValue("full_name", out var fullName) && fullName != null) return fullName.ToString();
                if (metadata.TryGetValue("name", out var name) && name != null) return name.ToString();
            }
            return CurrentUserEmail?.Split('@').FirstOrDefault();
        }
    }

    public string? CurrentUserFirstName
    {
        get
        {
            var metadata = _supabase.Auth.CurrentSession?.User?.UserMetadata;
            if (metadata != null)
            {
                if (metadata.TryGetValue("given_name", out var gn) && !string.IsNullOrWhiteSpace(gn?.ToString()))
                    return gn.ToString();
                if (metadata.TryGetValue("first_name", out var fn) && !string.IsNullOrWhiteSpace(fn?.ToString()))
                    return fn.ToString();
                if (metadata.TryGetValue("full_name", out var full) && !string.IsNullOrWhiteSpace(full?.ToString()))
                {
                    var parts = full.ToString()!.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length > 0) return parts[0];
                }
            }
            var local = CurrentUserEmail?.Split('@').FirstOrDefault();
            if (string.IsNullOrEmpty(local)) return null;
            var nameParts = local.Split(['.', '_', '-'], StringSplitOptions.RemoveEmptyEntries);
            return nameParts.Length > 0 ? nameParts[0] : local;
        }
    }

    public LinuxAuthService(Supabase.Client supabase)
    {
        _supabase = supabase;
    }

    public void AddStateChangedListener(IGotrueClient<User, Session>.AuthEventHandler handler)
        => _supabase.Auth.AddStateChangedListener(handler);

    public void RemoveStateChangedListener(IGotrueClient<User, Session>.AuthEventHandler handler)
        => _supabase.Auth.RemoveStateChangedListener(handler);

    /// <summary>
    /// Extracts the PKCE ?code= parameter from a callback URI (via IPC or manual paste) and completes pending login.
    /// </summary>
    public static bool TryCompleteOAuthFromCallbackUrl(string rawUrl)
    {
        if (string.IsNullOrWhiteSpace(rawUrl)) return false;
        if (!Uri.TryCreate(rawUrl.Trim(), UriKind.Absolute, out var uri)) return false;

        var query = HttpUtility.ParseQueryString(uri.Query);
        var code = query["code"];
        if (string.IsNullOrWhiteSpace(code)) return false;

        var tcs = OAuthCallbackTcs;
        return tcs != null && tcs.TrySetResult(code);
    }

    public async Task<(bool Ok, string Message)> SignInWithGoogleAsync()
    {
        try
        {
            var state = await _supabase.Auth.SignIn(Provider.Google, new SignInOptions
            {
                RedirectTo = OAuthRedirectUri,
                FlowType = OAuthFlowType.PKCE,
                Scopes = "https://www.googleapis.com/auth/youtube.readonly",
                QueryParams = new Dictionary<string, string> { { "access_type", "offline" } }
            }).ConfigureAwait(false);

            OAuthCallbackTcs = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);

            OpenSystemBrowser(state.Uri);

            string? code;
            try
            {
                var finished = await Task.WhenAny(OAuthCallbackTcs.Task, Task.Delay(TimeSpan.FromMinutes(3))).ConfigureAwait(false);
                if (finished != OAuthCallbackTcs.Task)
                {
                    OAuthCallbackTcs.TrySetCanceled();
                    return (false, "Google sign-in timed out after 3 minutes.");
                }
                code = await OAuthCallbackTcs.Task.ConfigureAwait(false);
            }
            finally
            {
                OAuthCallbackTcs = null;
            }

            if (string.IsNullOrWhiteSpace(code))
                return (false, "No authorization code received.");

            await _supabase.Auth.ExchangeCodeForSession(state.PKCEVerifier ?? string.Empty, code).ConfigureAwait(false);
            if (_supabase.Auth.CurrentSession != null)
            {
                new LinuxSessionPersistence().SaveSession(_supabase.Auth.CurrentSession);
                return (true, $"Signed in as {CurrentUserEmail}");
            }

            return (false, "Session exchange returned empty session.");
        }
        catch (Exception ex)
        {
            return (false, $"Google login error: {ex.Message}");
        }
    }

    public async Task<(bool Ok, string Message)> SignInWithEmailPasswordAsync(string email, string password)
    {
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
            return (false, "Please enter both email and password.");

        try
        {
            var session = await _supabase.Auth.SignIn(email.Trim(), password).ConfigureAwait(false);
            if (session != null && !string.IsNullOrEmpty(session.AccessToken))
            {
                new LinuxSessionPersistence().SaveSession(session);
                return (true, $"Signed in as {session.User?.Email ?? email.Trim()}");
            }
            return (false, "Sign-in returned no active session.");
        }
        catch (Exception ex)
        {
            return (false, $"Email login error: {ex.Message}");
        }
    }

    public async Task SignOutAsync()
    {
        LinuxSessionPersistence.AllowDestroySession = true;
        try
        {
            try { await _supabase.Auth.SignOut().ConfigureAwait(false); } catch { }
            new LinuxSessionPersistence().DestroySession();
        }
        finally
        {
            LinuxSessionPersistence.AllowDestroySession = false;
        }
    }

    private static void OpenSystemBrowser(Uri uri)
    {
        var psi = OperatingSystem.IsLinux()
            ? new ProcessStartInfo { FileName = "xdg-open", ArgumentList = { uri.ToString() }, UseShellExecute = false, CreateNoWindow = true }
            : new ProcessStartInfo { FileName = uri.ToString(), UseShellExecute = true };

        Process.Start(psi);
    }
}
