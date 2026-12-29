using Avalonia.Media.Imaging;
using Avalonia.Threading;

namespace Daily.Linux.Services;

/// <summary>
/// Local-disk cached user avatar loader for Daily.Linux (0 startup network latency).
/// Mirrors macOS AccountSettingsSection / Hero header avatar loading.
/// </summary>
public sealed class LinuxUserAvatarService
{
    private readonly LinuxAuthService _auth;
    private readonly HttpClient _http;
    private readonly object _lock = new();
    private Bitmap? _currentAvatar;

    public Bitmap? CurrentAvatar
    {
        get { lock (_lock) return _currentAvatar; }
    }

    public event Action<Bitmap?>? AvatarChanged;

    private static string AvatarFilePath => Path.Combine(LinuxStoragePaths.CacheDir, "user_avatar.img");
    private static string AvatarUrlMetaPath => Path.Combine(LinuxStoragePaths.CacheDir, "user_avatar.url");

    public LinuxUserAvatarService(LinuxAuthService auth, HttpClient http)
    {
        _auth = auth;
        _http = http;
        TryLoadFromDiskCache();
    }

    private void TryLoadFromDiskCache()
    {
        try
        {
            if (!File.Exists(AvatarFilePath)) return;
            var bytes = File.ReadAllBytes(AvatarFilePath);
            if (bytes.Length < 120) return;
            using var ms = new MemoryStream(bytes);
            var bmp = new Bitmap(ms);
            if (bmp.PixelSize.Width <= 4 || bmp.PixelSize.Height <= 4) { bmp.Dispose(); return; }
            lock (_lock) _currentAvatar = bmp;
        }
        catch { }
    }

    public async Task RefreshAvatarAsync(bool force = false, CancellationToken ct = default)
    {
        var url = _auth.CurrentUserAvatarUrl?.Trim();
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
            return;

        try
        {
            if (!force && File.Exists(AvatarFilePath) && File.Exists(AvatarUrlMetaPath))
            {
                var cachedUrl = (await File.ReadAllTextAsync(AvatarUrlMetaPath, ct).ConfigureAwait(false)).Trim();
                if (string.Equals(cachedUrl, url, StringComparison.Ordinal) && CurrentAvatar != null)
                    return;
            }

            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(6));
            using var req = new HttpRequestMessage(HttpMethod.Get, uri);
            req.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (X11; Linux x86_64) DailyLinux/1.0");
            using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseContentRead, cts.Token).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) return;

            var ctHeader = resp.Content.Headers.ContentType?.MediaType ?? "";
            if (ctHeader.Contains("svg", StringComparison.OrdinalIgnoreCase) || ctHeader.Contains("html", StringComparison.OrdinalIgnoreCase))
                return;

            var bytes = await resp.Content.ReadAsByteArrayAsync(cts.Token).ConfigureAwait(false);
            if (bytes.Length < 120 || bytes.Length > 3_000_000) return;

            using var ms = new MemoryStream(bytes);
            var bmp = new Bitmap(ms);
            if (bmp.PixelSize.Width <= 4 || bmp.PixelSize.Height <= 4) { bmp.Dispose(); return; }

            LinuxStoragePaths.EnsureDirectories();
            await File.WriteAllBytesAsync(AvatarFilePath, bytes, cts.Token).ConfigureAwait(false);
            await File.WriteAllTextAsync(AvatarUrlMetaPath, url, cts.Token).ConfigureAwait(false);

            lock (_lock) _currentAvatar = bmp;
            Dispatcher.UIThread.Post(() => AvatarChanged?.Invoke(bmp));
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[LinuxUserAvatar] Fetch warning: {ex.Message}");
        }
    }

    public void ClearAvatar()
    {
        lock (_lock) _currentAvatar = null;
        try { if (File.Exists(AvatarFilePath)) File.Delete(AvatarFilePath); } catch { }
        try { if (File.Exists(AvatarUrlMetaPath)) File.Delete(AvatarUrlMetaPath); } catch { }
        Dispatcher.UIThread.Post(() => AvatarChanged?.Invoke(null));
    }
}
