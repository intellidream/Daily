using System.Diagnostics;
using System.Net;
using System.Text;
using Avalonia.Threading;
using Supabase.Gotrue;
using Supabase.Gotrue.Interfaces;
using static Supabase.Gotrue.Constants;

namespace Daily.Linux.Services;

/// <summary>
/// Supabase PKCE Google OAuth (RFC 8252 Loopback HTTP primary + custom-scheme fallback)
/// and Email/Password authentication service for Daily.Linux.
/// </summary>
public sealed class LinuxAuthService
{
    public const string LoopbackPrefix = "http://127.0.0.1:19855/";
    public const string LoopbackRedirectUri = "http://127.0.0.1:19855/login-callback";
    public const string CustomSchemeRedirectUri = "com.intellidream.daily.desktop://login-callback";

    private readonly Supabase.Client _supabase;
    private readonly LinuxDesktopIntegrationService _desktopIntegration;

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

    public LinuxAuthService(Supabase.Client supabase, LinuxDesktopIntegrationService desktopIntegration)
    {
        _supabase = supabase;
        _desktopIntegration = desktopIntegration;
    }

    public void AddStateChangedListener(IGotrueClient<User, Session>.AuthEventHandler handler)
        => _supabase.Auth.AddStateChangedListener(handler);

    public void RemoveStateChangedListener(IGotrueClient<User, Session>.AuthEventHandler handler)
        => _supabase.Auth.RemoveStateChangedListener(handler);

    /// <summary>
    /// Extracts the PKCE code (or OAuth error) from either query (?...) or fragment (#...) of a callback URI.
    /// </summary>
    public static bool TryCompleteOAuthFromCallbackUrl(string rawUrl)
    {
        if (string.IsNullOrWhiteSpace(rawUrl)) return false;
        if (!Uri.TryCreate(rawUrl.Trim(), UriKind.Absolute, out var uri)) return false;

        var parsed = ParseKeyValues(uri.Query);
        foreach (var kv in ParseKeyValues(uri.Fragment))
            parsed.TryAdd(kv.Key, kv.Value);

        var tcs = OAuthCallbackTcs;
        if (tcs == null || tcs.Task.IsCompleted) return false;

        if (parsed.TryGetValue("code", out var code) && !string.IsNullOrWhiteSpace(code))
            return tcs.TrySetResult(code);

        if (parsed.TryGetValue("error", out var err) && !string.IsNullOrWhiteSpace(err))
        {
            var desc = parsed.TryGetValue("error_description", out var d) && !string.IsNullOrWhiteSpace(d)
                ? d
                : err;
            return tcs.TrySetException(new InvalidOperationException($"OAuth provider returned error: {desc}"));
        }

        return false;
    }

    private static Dictionary<string, string> ParseKeyValues(string raw)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(raw)) return result;

        var trimmed = raw.TrimStart('?', '#');
        foreach (var part in trimmed.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var eq = part.IndexOf('=');
            if (eq <= 0) continue;
            var key = WebUtility.UrlDecode(part[..eq]);
            var val = WebUtility.UrlDecode(part[(eq + 1)..]);
            result[key] = val;
        }
        return result;
    }

    public async Task<(bool Ok, string Message)> SignInWithGoogleAsync(CancellationToken ct = default)
    {
        HttpListener? loopback = null;
        CancellationTokenSource? listenerCts = null;
        Task? listenerTask = null;

        try
        {
            // Prefer RFC 8252 loopback HTTP listener (100% immune to browser/Flatpak/Snap scheme quirks).
            var redirectUri = CustomSchemeRedirectUri;
            try
            {
                loopback = new HttpListener();
                loopback.Prefixes.Add(LoopbackPrefix);
                loopback.Start();
                redirectUri = LoopbackRedirectUri;
            }
            catch (Exception bindEx)
            {
                Console.Error.WriteLine($"[LinuxAuth] Loopback listener unavailable ({bindEx.Message}); falling back to custom scheme.");
                try { loopback?.Close(); } catch { }
                loopback = null;
                await _desktopIntegration.EnsureDesktopIntegrationTask.ConfigureAwait(false);
            }

            var state = await _supabase.Auth.SignIn(Provider.Google, new SignInOptions
            {
                RedirectTo = redirectUri,
                FlowType = OAuthFlowType.PKCE,
                Scopes = "https://www.googleapis.com/auth/youtube.readonly",
                QueryParams = new Dictionary<string, string> { { "access_type", "offline" } }
            }).ConfigureAwait(false);

            OAuthCallbackTcs = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);

            if (loopback != null)
            {
                listenerCts = new CancellationTokenSource();
                var listenerCt = listenerCts.Token;
                listenerTask = Task.Run(() => ServeLoopbackCallbackAsync(loopback, listenerCt), listenerCt);
            }

            OpenSystemBrowser(state.Uri);

            string? code;
            try
            {
                using var reg = ct.Register(() => OAuthCallbackTcs?.TrySetCanceled(ct));
                var finished = await Task.WhenAny(OAuthCallbackTcs.Task, Task.Delay(TimeSpan.FromMinutes(3), ct)).ConfigureAwait(false);
                if (ct.IsCancellationRequested)
                {
                    OAuthCallbackTcs.TrySetCanceled(ct);
                    return (false, "Google sign-in cancelled.");
                }
                if (finished != OAuthCallbackTcs.Task)
                {
                    OAuthCallbackTcs.TrySetCanceled();
                    return (false, "Google sign-in timed out after 3 minutes.");
                }
                code = await OAuthCallbackTcs.Task.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return (false, "Google sign-in cancelled.");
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
                Dispatcher.UIThread.Post(() => (Avalonia.Application.Current as App)?.ShowMainWindow());
                return (true, $"Signed in as {CurrentUserEmail}");
            }

            return (false, "Session exchange returned empty session.");
        }
        catch (Exception ex)
        {
            return (false, $"Google login error: {ex.Message}");
        }
        finally
        {
            if (listenerCts != null)
            {
                try { listenerCts.Cancel(); } catch { }
                listenerCts.Dispose();
            }
            if (loopback != null)
            {
                try { loopback.Stop(); } catch { }
                try { loopback.Close(); } catch { }
            }
            if (listenerTask != null)
            {
                try { await Task.WhenAny(listenerTask, Task.Delay(250)).ConfigureAwait(false); } catch { }
            }
        }
    }

    private static async Task ServeLoopbackCallbackAsync(HttpListener listener, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested && listener.IsListening)
        {
            HttpListenerContext ctx;
            try
            {
                ctx = await listener.GetContextAsync().WaitAsync(ct).ConfigureAwait(false);
            }
            catch
            {
                break;
            }

            try
            {
                var url = ctx.Request.Url;
                var path = url?.AbsolutePath ?? "/";

                if (!path.StartsWith("/login-callback", StringComparison.OrdinalIgnoreCase))
                {
                    ctx.Response.StatusCode = 404;
                    ctx.Response.Close();
                    continue;
                }

                var rawUrl = url?.ToString() ?? string.Empty;
                var parsed = ParseKeyValues(url?.Query ?? string.Empty);
                var hasError = parsed.TryGetValue("error", out var err) && !string.IsNullOrWhiteSpace(err);
                var hasCode = parsed.TryGetValue("code", out var code) && !string.IsNullOrWhiteSpace(code);

                string html;
                int statusCode;
                if (hasCode)
                {
                    statusCode = 200;
                    html = BuildCallbackHtml(
                        success: true,
                        heading: "Signed in to DayOne Daily",
                        detail: "Authentication complete. You can close this browser tab and return to DayOne Daily.");
                }
                else if (hasError)
                {
                    var desc = parsed.TryGetValue("error_description", out var d) && !string.IsNullOrWhiteSpace(d) ? d : err!;
                    statusCode = 400;
                    html = BuildCallbackHtml(
                        success: false,
                        heading: "Sign-in was not completed",
                        detail: WebUtility.HtmlEncode(desc));
                }
                else
                {
                    statusCode = 400;
                    html = BuildCallbackHtml(
                        success: false,
                        heading: "Missing authorization code",
                        detail: "No PKCE code was returned to the local callback. Please try again.");
                }

                var bytes = Encoding.UTF8.GetBytes(html);
                ctx.Response.StatusCode = statusCode;
                ctx.Response.ContentType = "text/html; charset=utf-8";
                ctx.Response.ContentLength64 = bytes.Length;
                await ctx.Response.OutputStream.WriteAsync(bytes, ct).ConfigureAwait(false);
                ctx.Response.Close();

                if (hasCode || hasError)
                {
                    _ = TryCompleteOAuthFromCallbackUrl(rawUrl);
                    break;
                }
            }
            catch
            {
                try { ctx.Response.Close(); } catch { }
            }
        }
    }

    private static string BuildCallbackHtml(bool success, string heading, string detail)
    {
        var accent = success ? "#34D399" : "#F87171";
        var badge = success ? "✓" : "!";
        return $$"""
            <!DOCTYPE html>
            <html lang="en">
            <head>
              <meta charset="utf-8" />
              <title>DayOne Daily — Sign In</title>
              <style>
                body { margin: 0; font-family: system-ui, -apple-system, sans-serif; background: #0B1120; color: #F8FAFC;
                       display: flex; align-items: center; justify-content: center; min-height: 100vh; }
                .card { background: #131C31; border: 1px solid rgba(255,255,255,0.14); border-radius: 18px;
                        padding: 36px 40px; max-width: 440px; text-align: center; box-shadow: 0 24px 60px rgba(0,0,0,0.45); }
                .badge { width: 52px; height: 52px; border-radius: 50%; background: {{accent}}22; color: {{accent}};
                         font-size: 28px; font-weight: 700; display: inline-flex; align-items: center; justify-content: center; margin-bottom: 16px; }
                h1 { margin: 0 0 10px; font-size: 22px; }
                p { margin: 0; font-size: 14px; color: #9FB3C8; line-height: 1.5; }
              </style>
            </head>
            <body>
              <div class="card">
                <div class="badge">{{badge}}</div>
                <h1>{{heading}}</h1>
                <p>{{detail}}</p>
              </div>
            </body>
            </html>
            """;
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
