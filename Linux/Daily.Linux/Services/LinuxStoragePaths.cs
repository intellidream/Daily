namespace Daily.Linux.Services;

/// <summary>
/// Canonical XDG Base Directory paths for Daily.Linux (zero split-brain across main app, CLI, and widgets).
/// </summary>
public static class LinuxStoragePaths
{
    private static string? _dataDirOverride;
    private static string? _configDirOverride;

    public static void ConfigureOverrides(string? dataDir, string? configDir)
    {
        if (!string.IsNullOrWhiteSpace(dataDir))
            _dataDirOverride = Path.GetFullPath(dataDir);
        if (!string.IsNullOrWhiteSpace(configDir))
            _configDirOverride = Path.GetFullPath(configDir);
    }

    public static string DataDir
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(_dataDirOverride))
                return _dataDirOverride;

            var xdg = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
            var root = !string.IsNullOrWhiteSpace(xdg)
                ? xdg
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share");
            return Path.Combine(root, "Daily");
        }
    }

    public static string ConfigDir
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(_configDirOverride))
                return _configDirOverride;

            var xdg = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
            var root = !string.IsNullOrWhiteSpace(xdg)
                ? xdg
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config");
            return Path.Combine(root, "Daily");
        }
    }

    public static string CacheDir
    {
        get
        {
            var xdg = Environment.GetEnvironmentVariable("XDG_CACHE_HOME");
            var root = !string.IsNullOrWhiteSpace(xdg)
                ? xdg
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache");
            return Path.Combine(root, "Daily");
        }
    }

    public static string RuntimeDir
    {
        get
        {
            var xdg = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR");
            return !string.IsNullOrWhiteSpace(xdg) && Directory.Exists(xdg) ? xdg : Path.GetTempPath();
        }
    }

    public static string DatabasePath => Path.Combine(DataDir, "Daily.db3");
    public static string SettingsFilePath => Path.Combine(ConfigDir, "settings.json");
    public static string WidgetSnapshotPath => Path.Combine(DataDir, "widget_snapshot.json");
    public static string LcarsSfxCacheDir => Path.Combine(CacheDir, "lcars_sfx");
    public static string IpcSocketPath
    {
        get
        {
            var baseName = $"daily-linux-{Sanitize(Environment.UserName)}";
            if (!string.IsNullOrWhiteSpace(_dataDirOverride) || !string.IsNullOrWhiteSpace(_configDirOverride))
            {
                var raw = $"{_dataDirOverride}|{_configDirOverride}";
                var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(raw)))[..8].ToLowerInvariant();
                baseName += $"-{hash}";
            }
            return Path.Combine(RuntimeDir, $"{baseName}-ipc.sock");
        }
    }

    public static string LocalApplicationsDir
    {
        get
        {
            var xdg = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
            var root = !string.IsNullOrWhiteSpace(xdg)
                ? xdg
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share");
            return Path.Combine(root, "applications");
        }
    }

    public static string LocalIconsDir
    {
        get
        {
            var xdg = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
            var root = !string.IsNullOrWhiteSpace(xdg)
                ? xdg
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share");
            return Path.Combine(root, "icons", "hicolor", "256x256", "apps");
        }
    }

    public static void EnsureDirectories()
    {
        CreatePrivateDir(DataDir);
        CreatePrivateDir(ConfigDir);
        CreatePrivateDir(CacheDir);
        CreatePrivateDir(LcarsSfxCacheDir);
    }

    public static void SetPrivateFilePermissions(string path)
    {
        if (!OperatingSystem.IsLinux()) return;
        try
        {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
        catch { }
    }

    private static void CreatePrivateDir(string path)
    {
        Directory.CreateDirectory(path);
        if (!OperatingSystem.IsLinux()) return;
        try
        {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
        catch { }
    }

    private static string Sanitize(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "user";
        var chars = value.Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' ? c : '_').ToArray();
        return new string(chars);
    }
}
