using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

namespace Daily_WinUI.DesktopWidgets;

/// <summary>
/// Single source of truth for physical storage paths, MSIX package identity,
/// and CLI directory overrides shared between Daily.WinUI and Daily.WidgetsHost.
/// </summary>
public static class DailyStoragePaths
{
    private const int APPMODEL_ERROR_NO_PACKAGE = 15700;
    private const int ERROR_INSUFFICIENT_BUFFER = 122;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetCurrentPackageFullName(ref uint packageFullNameLength, StringBuilder? packageFullName);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetCurrentPackageFamilyName(ref uint packageFamilyNameLength, StringBuilder? packageFamilyName);

    private static readonly object _initLock = new();
    private static bool _identityInitialized;
    private static bool _isPackaged;
    private static string? _packageFamilyName;
    private static string? _packageFullName;
    private static string? _baseLocalAppDataDir;
    private static string? _appVersion;

    private static string? _dataDirOverride;
    private static string? _settingsDirOverride;
    private static string? _cosmosCacheDirOverride;

    private static void EnsureIdentityInitialized()
    {
        if (_identityInitialized) return;
        lock (_initLock)
        {
            if (_identityInitialized) return;

            try
            {
                uint fullLen = 0;
                int rcFull = GetCurrentPackageFullName(ref fullLen, null);
                if (rcFull == ERROR_INSUFFICIENT_BUFFER && fullLen > 0)
                {
                    var sbFull = new StringBuilder((int)fullLen);
                    if (GetCurrentPackageFullName(ref fullLen, sbFull) == 0)
                    {
                        _packageFullName = sbFull.ToString();
                        _isPackaged = !string.IsNullOrWhiteSpace(_packageFullName);
                    }
                }
                else if (rcFull == 0)
                {
                    _isPackaged = true;
                }
                else if (rcFull == APPMODEL_ERROR_NO_PACKAGE)
                {
                    _isPackaged = false;
                }

                if (_isPackaged)
                {
                    uint famLen = 0;
                    int rcFam = GetCurrentPackageFamilyName(ref famLen, null);
                    if (rcFam == ERROR_INSUFFICIENT_BUFFER && famLen > 0)
                    {
                        var sbFam = new StringBuilder((int)famLen);
                        if (GetCurrentPackageFamilyName(ref famLen, sbFam) == 0)
                        {
                            _packageFamilyName = sbFam.ToString();
                        }
                    }
                }
            }
            catch
            {
                _isPackaged = false;
            }

            if (_isPackaged)
            {
                try
                {
                    var localCache = Windows.Storage.ApplicationData.Current.LocalCacheFolder.Path;
                    if (!string.IsNullOrWhiteSpace(localCache))
                    {
                        _baseLocalAppDataDir = Path.Combine(localCache, "Local");
                    }
                }
                catch { }

                if (string.IsNullOrWhiteSpace(_baseLocalAppDataDir) && !string.IsNullOrWhiteSpace(_packageFamilyName))
                {
                    var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                    _baseLocalAppDataDir = Path.Combine(userProfile, "AppData", "Local", "Packages", _packageFamilyName, "LocalCache", "Local");
                }
            }

            if (string.IsNullOrWhiteSpace(_baseLocalAppDataDir))
            {
                _baseLocalAppDataDir = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            }

            _appVersion = ResolveAppVersion();
            _identityInitialized = true;
        }
    }

    private static string ResolveAppVersion()
    {
        if (_isPackaged)
        {
            try
            {
                var v = Windows.ApplicationModel.Package.Current.Id.Version;
                return $"{v.Major}.{v.Minor}.{v.Build}.{v.Revision}";
            }
            catch { }
        }

        try
        {
            var asm = Assembly.GetEntryAssembly() ?? typeof(DailyStoragePaths).Assembly;
            var fileVersion = asm.GetCustomAttribute<AssemblyFileVersionAttribute>()?.Version;
            if (!string.IsNullOrWhiteSpace(fileVersion)) return fileVersion;
            var infoVersion = asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
            if (!string.IsNullOrWhiteSpace(infoVersion))
            {
                int plusIdx = infoVersion.IndexOf('+');
                return plusIdx > 0 ? infoVersion[..plusIdx] : infoVersion;
            }
            return asm.GetName().Version?.ToString() ?? "1.0.0.0";
        }
        catch
        {
            return "1.0.0.0";
        }
    }

    public static bool IsPackaged
    {
        get
        {
            EnsureIdentityInitialized();
            return _isPackaged;
        }
    }

    public static string? PackageFamilyName
    {
        get
        {
            EnsureIdentityInitialized();
            return _packageFamilyName;
        }
    }

    public static string? PackageFullName
    {
        get
        {
            EnsureIdentityInitialized();
            return _packageFullName;
        }
    }

    public static string AppVersion
    {
        get
        {
            EnsureIdentityInitialized();
            return _appVersion ?? "1.0.0.0";
        }
    }

    public static string BaseLocalAppDataDir
    {
        get
        {
            EnsureIdentityInitialized();
            return _baseLocalAppDataDir!;
        }
    }

    public static string DataDir =>
        !string.IsNullOrWhiteSpace(_dataDirOverride)
            ? _dataDirOverride!
            : Path.Combine(BaseLocalAppDataDir, "DailyApp");

    public static string DatabasePath => Path.Combine(DataDir, "Daily.db3");

    public static string SettingsDir =>
        !string.IsNullOrWhiteSpace(_settingsDirOverride)
            ? _settingsDirOverride!
            : Path.Combine(BaseLocalAppDataDir, "Daily.WinUI");

    public static string SettingsFilePath => Path.Combine(SettingsDir, "settings.json");

    public static string WidgetsHostPidFilePath => Path.Combine(SettingsDir, "widgetshost.pid");

    public static string CosmosCacheDir =>
        !string.IsNullOrWhiteSpace(_cosmosCacheDirOverride)
            ? _cosmosCacheDirOverride!
            : Path.Combine(BaseLocalAppDataDir, "Daily", "CosmosCache");

    /// <summary>
    /// Parses explicit --data-dir, --settings-dir, and --cosmos-cache-dir CLI arguments.
    /// Call before SettingsService or DatabaseService are accessed.
    /// </summary>
    public static void ConfigureFromArgs(string[]? args)
    {
        if (args == null || args.Length == 0) return;

        for (int i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            if (string.IsNullOrWhiteSpace(arg)) continue;

            if (TryExtractFlagValue(args, ref i, "--data-dir", out var dataDir))
            {
                var norm = NormalizePath(dataDir);
                if (!string.IsNullOrWhiteSpace(norm)) _dataDirOverride = norm;
            }
            else if (TryExtractFlagValue(args, ref i, "--settings-dir", out var settingsDir))
            {
                var norm = NormalizePath(settingsDir);
                if (!string.IsNullOrWhiteSpace(norm)) _settingsDirOverride = norm;
            }
            else if (TryExtractFlagValue(args, ref i, "--cosmos-cache-dir", out var cosmosDir))
            {
                var norm = NormalizePath(cosmosDir);
                if (!string.IsNullOrWhiteSpace(norm)) _cosmosCacheDirOverride = norm;
            }
        }
    }

    private static bool TryExtractFlagValue(string[] args, ref int index, string flag, out string value)
    {
        var current = args[index];
        var prefix = flag + "=";
        if (current.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            value = current[prefix.Length..].Trim('"');
            return true;
        }
        if (current.Equals(flag, StringComparison.OrdinalIgnoreCase) && index + 1 < args.Length)
        {
            value = args[++index].Trim('"');
            return true;
        }
        value = string.Empty;
        return false;
    }

    public static string NormalizePath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return string.Empty;
        try
        {
            return Path.GetFullPath(path.Trim().Trim('"')).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }
        catch
        {
            return path.Trim().Trim('"').TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }
    }

    public static bool PathsEqual(string? a, string? b)
    {
        var na = NormalizePath(a);
        var nb = NormalizePath(b);
        if (string.IsNullOrEmpty(na) || string.IsNullOrEmpty(nb)) return false;
        return string.Equals(na, nb, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Returns the unvirtualized physical path (%USERPROFILE%\AppData\Local\DailyApp\Daily.db3)
    /// for read-only legacy split-brain diagnostics. Never copies or overwrites it.
    /// </summary>
    public static string GetLegacyUnpackagedDatabasePath()
    {
        try
        {
            var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (!string.IsNullOrWhiteSpace(userProfile))
            {
                return Path.Combine(userProfile, "AppData", "Local", "DailyApp", "Daily.db3");
            }
        }
        catch { }

        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DailyApp", "Daily.db3");
    }
}
