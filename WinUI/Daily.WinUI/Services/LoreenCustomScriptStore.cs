using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Daily_WinUI.Controls;
using Daily_WinUI.Helpers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml.Media;

namespace Daily_WinUI.Services;

/// <summary>
/// Offline-first manager for the user's custom Loreen Glyph Studio alphabet on Windows (WinUI 3).
/// Compiles deterministic `.ttf` binaries locally in `%LOCALAPPDATA%\Daily.WinUI\LoreenFonts\`
/// and syncs only compact JSONB polyline deltas with `public.user_loreen_scripts`.
/// </summary>
public sealed class LoreenCustomScriptStore
{
    public static LoreenCustomScriptStore Shared { get; } = new();

    private static readonly string BaseDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Daily.WinUI");
    private static readonly string ConfigPath = Path.Combine(BaseDir, "loreen_custom_script.json");
    private static readonly string FontsDir = Path.Combine(BaseDir, "LoreenFonts");
    private static readonly TimeSpan MinSyncInterval = TimeSpan.FromMinutes(15);

    private readonly SemaphoreSlim _compileLock = new(1, 1);
    private DateTime _lastSyncCheckUtc = DateTime.MinValue;

    public LoreenCustomScriptConfig Config { get; private set; } = new();
    public FontFamily ActiveFontFamily { get; private set; } = LoreenVeilHelper.DefaultLoreenFont;
    public string ActiveFontName { get; private set; } = "Loreen-Regular";
    public bool IsCompiling { get; private set; }
    public bool IsSyncing { get; private set; }
    public string? LastSyncError { get; private set; }

    public event Action? ScriptChanged;

    private sealed class StoredPayload
    {
        public bool IsActive { get; set; }
        public string ScriptName { get; set; } = "My Script";
        public int Version { get; set; } = 1;
        public int StrokeWidth { get; set; } = (int)LoreenStrokeWeight.Regular;
        public Dictionary<string, List<List<List<int>>>> Overrides { get; set; } = new();
        public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
    }

    [Supabase.Postgrest.Attributes.Table("user_loreen_scripts")]
    private sealed class RemoteScriptMeta : Supabase.Postgrest.Models.BaseModel
    {
        [Supabase.Postgrest.Attributes.PrimaryKey("user_id", false)]
        [Supabase.Postgrest.Attributes.Column("user_id")]
        public string UserId { get; set; } = string.Empty;

        [Supabase.Postgrest.Attributes.Column("version")]
        public int Version { get; set; }

        [Supabase.Postgrest.Attributes.Column("is_active")]
        public bool IsActive { get; set; }

        [Supabase.Postgrest.Attributes.Column("updated_at")]
        public string? UpdatedAt { get; set; }
    }

    [Supabase.Postgrest.Attributes.Table("user_loreen_scripts")]
    private sealed class RemoteScriptRow : Supabase.Postgrest.Models.BaseModel
    {
        [Supabase.Postgrest.Attributes.PrimaryKey("user_id", true)]
        [Supabase.Postgrest.Attributes.Column("user_id")]
        public string UserId { get; set; } = string.Empty;

        [Supabase.Postgrest.Attributes.Column("is_active")]
        public bool IsActive { get; set; }

        [Supabase.Postgrest.Attributes.Column("script_name")]
        public string ScriptName { get; set; } = "My Script";

        [Supabase.Postgrest.Attributes.Column("version")]
        public int Version { get; set; } = 1;

        [Supabase.Postgrest.Attributes.Column("stroke_width")]
        public int StrokeWidth { get; set; } = (int)LoreenStrokeWeight.Regular;

        [Supabase.Postgrest.Attributes.Column("overrides_json")]
        public Dictionary<string, List<List<List<int>>>> OverridesJson { get; set; } = new();

        [Supabase.Postgrest.Attributes.Column("updated_at")]
        public string UpdatedAt { get; set; } = string.Empty;
    }

    private LoreenCustomScriptStore() { }

    public void Initialize()
    {
        Config = LoadLocalConfig();
        ApplyRecognizerOverrides(Config);

        if (Config.IsActive && Config.HasCustomGlyphs)
        {
            string filePath = FontFilePath(Config.Version);
            if (File.Exists(filePath) && new FileInfo(filePath).Length > 1024)
            {
                ActivateFontFile(filePath, Config.Version);
            }
            else
            {
                _ = RecompileAndActivateAsync(Config);
            }
        }
        else
        {
            ActivateDefaultFont();
        }
    }

    public async Task SaveGlyphAsync(char letter, IReadOnlyList<IReadOnlyList<LoreenPoint>> rawStrokes)
    {
        char upper = char.ToUpperInvariant(letter);
        if (upper is < 'A' or > 'Z') return;

        var cleaned = LoreenStrokeSmoother.Clean(rawStrokes);
        if (cleaned.Count == 0)
        {
            await ResetGlyphAsync(upper);
            return;
        }

        var next = Config.Clone();
        next.Overrides[upper.ToString()] = cleaned;
        next.IsActive = true;
        next.Version += 1;
        next.UpdatedAtUtc = DateTime.UtcNow;

        await CommitConfigAndCompileAsync(next, pushRemote: true);
    }

    public async Task ResetGlyphAsync(char letter)
    {
        string key = char.ToUpperInvariant(letter).ToString();
        if (!Config.Overrides.ContainsKey(key)) return;

        var next = Config.Clone();
        next.Overrides.Remove(key);
        if (!next.HasCustomGlyphs) next.IsActive = false;
        next.Version += 1;
        next.UpdatedAtUtc = DateTime.UtcNow;

        await CommitConfigAndCompileAsync(next, pushRemote: true);
    }

    public async Task SetCustomActiveAsync(bool active)
    {
        bool targetActive = active && Config.HasCustomGlyphs;
        if (Config.IsActive == targetActive) return;

        var next = Config.Clone();
        next.IsActive = targetActive;
        next.UpdatedAtUtc = DateTime.UtcNow;

        await CommitConfigAndCompileAsync(next, pushRemote: true);
    }

    public async Task SetStrokeWeightAsync(LoreenStrokeWeight weight)
    {
        if (Config.StrokeWidth == (int)weight) return;

        var next = Config.Clone();
        next.StrokeWidth = (int)weight;
        next.Version += 1;
        next.UpdatedAtUtc = DateTime.UtcNow;

        await CommitConfigAndCompileAsync(next, pushRemote: true);
    }

    public async Task ResetAllToDefaultsAsync()
    {
        if (!Config.HasCustomGlyphs && !Config.IsActive) return;

        var next = Config.Clone();
        next.Overrides.Clear();
        next.IsActive = false;
        next.Version += 1;
        next.UpdatedAtUtc = DateTime.UtcNow;

        await CommitConfigAndCompileAsync(next, pushRemote: true);
    }

    public async Task SyncIfNeededAsync(bool force = false)
    {
        if (!force && _lastSyncCheckUtc != DateTime.MinValue && (DateTime.UtcNow - _lastSyncCheckUtc) < MinSyncInterval)
        {
            return;
        }

        var client = GetSupabaseClient();
        string? userId = client?.Auth?.CurrentUser?.Id?.ToLowerInvariant();
        if (client == null || string.IsNullOrWhiteSpace(userId) || userId == "guest") return;

        IsSyncing = true;
        LastSyncError = null;
        _lastSyncCheckUtc = DateTime.UtcNow;

        try
        {
            var metaResp = await client.From<RemoteScriptMeta>()
                .Select("user_id,version,is_active,updated_at")
                .Filter("user_id", Supabase.Postgrest.Constants.Operator.Equals, userId)
                .Limit(1)
                .Get();

            var meta = metaResp.Models.Count > 0 ? metaResp.Models[0] : null;
            if (meta != null)
            {
                if (meta.Version > Config.Version)
                {
                    var fullResp = await client.From<RemoteScriptRow>()
                        .Select("user_id,is_active,script_name,version,stroke_width,overrides_json,updated_at")
                        .Filter("user_id", Supabase.Postgrest.Constants.Operator.Equals, userId)
                        .Limit(1)
                        .Get();

                    if (fullResp.Models.Count > 0)
                    {
                        var remote = fullResp.Models[0];
                        var expanded = LoreenCustomScriptConfig.ExpandCompactOverrides(remote.OverridesJson);
                        var pulled = new LoreenCustomScriptConfig
                        {
                            IsActive = remote.IsActive && expanded.Count > 0,
                            ScriptName = string.IsNullOrWhiteSpace(remote.ScriptName) ? "My Script" : remote.ScriptName,
                            Version = remote.Version,
                            StrokeWidth = remote.StrokeWidth,
                            Overrides = expanded,
                            UpdatedAtUtc = DateTime.TryParse(remote.UpdatedAt, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out var dt)
                                ? dt
                                : DateTime.UtcNow
                        };
                        await CommitConfigAndCompileAsync(pulled, pushRemote: false);
                    }
                }
                else if (meta.Version == Config.Version && meta.IsActive != Config.IsActive)
                {
                    var toggled = Config.Clone();
                    toggled.IsActive = meta.IsActive && Config.HasCustomGlyphs;
                    await CommitConfigAndCompileAsync(toggled, pushRemote: false);
                }
                else if (Config.Version > meta.Version)
                {
                    await PushConfigToSupabaseAsync(Config);
                }
            }
            else if (Config.HasCustomGlyphs)
            {
                await PushConfigToSupabaseAsync(Config);
            }
        }
        catch (Exception ex)
        {
            LastSyncError = ex.Message;
        }
        finally
        {
            IsSyncing = false;
        }
    }

    private async Task CommitConfigAndCompileAsync(LoreenCustomScriptConfig next, bool pushRemote)
    {
        Config = next;
        PersistLocalConfig(next);
        ApplyRecognizerOverrides(next);

        if (next.IsActive && next.HasCustomGlyphs)
        {
            await RecompileAndActivateAsync(next);
        }
        else
        {
            ActivateDefaultFont();
        }

        ScriptChanged?.Invoke();
        SettingsService.Save(SettingsService.Load());

        if (pushRemote)
        {
            await PushConfigToSupabaseAsync(next);
        }
    }

    private async Task RecompileAndActivateAsync(LoreenCustomScriptConfig target)
    {
        await _compileLock.WaitAsync();
        IsCompiling = true;
        try
        {
            int version = target.Version;
            string outPath = FontFilePath(version);
            string psName = PostScriptName(version);
            string baseFontPath = Path.Combine(AppContext.BaseDirectory, "Assets", "Fonts", "Loreen-Regular.ttf");

            bool ok = await Task.Run(() =>
            {
                try
                {
                    if (!File.Exists(baseFontPath)) return false;
                    byte[] baseBytes = File.ReadAllBytes(baseFontPath);
                    byte[] compiled = LoreenTtfPatcher.BuildCustomFont(
                        baseBytes,
                        target.Overrides,
                        (double)target.EffectiveWeight,
                        psName,
                        version);

                    Directory.CreateDirectory(FontsDir);
                    string tmpPath = outPath + ".tmp";
                    File.WriteAllBytes(tmpPath, compiled);
                    File.Move(tmpPath, outPath, overwrite: true);
                    PruneOldFonts(version);
                    return true;
                }
                catch
                {
                    return false;
                }
            });

            if (ok && Config.Version == version && Config.IsActive)
            {
                ActivateFontFile(outPath, version);
                ScriptChanged?.Invoke();
            }
        }
        finally
        {
            IsCompiling = false;
            _compileLock.Release();
        }
    }

    private void ActivateFontFile(string path, int version)
    {
        string psName = PostScriptName(version);
        ActiveFontFamily = new FontFamily($"{path}#{psName}");
        ActiveFontName = psName;
        LoreenVeilHelper.SetActiveLoreenFont(ActiveFontFamily);
    }

    private void ActivateDefaultFont()
    {
        ActiveFontFamily = LoreenVeilHelper.DefaultLoreenFont;
        ActiveFontName = "Loreen-Regular";
        LoreenVeilHelper.SetActiveLoreenFont(null);
    }

    private static void ApplyRecognizerOverrides(LoreenCustomScriptConfig target)
    {
        if (target.IsActive && target.HasCustomGlyphs)
        {
            LoreenStrokeRecognizer.SetCustomOverrides(target.StrokesForCharacterOverrides());
        }
        else
        {
            LoreenStrokeRecognizer.SetCustomOverrides(new Dictionary<char, List<List<LoreenPoint>>>());
        }
    }

    private static LoreenCustomScriptConfig LoadLocalConfig()
    {
        try
        {
            if (!File.Exists(ConfigPath)) return new LoreenCustomScriptConfig();
            string raw = File.ReadAllText(ConfigPath);
            var payload = JsonSerializer.Deserialize<StoredPayload>(raw);
            if (payload == null) return new LoreenCustomScriptConfig();
            return new LoreenCustomScriptConfig
            {
                IsActive = payload.IsActive,
                ScriptName = string.IsNullOrWhiteSpace(payload.ScriptName) ? "My Script" : payload.ScriptName,
                Version = payload.Version,
                StrokeWidth = payload.StrokeWidth,
                Overrides = LoreenCustomScriptConfig.ExpandCompactOverrides(payload.Overrides),
                UpdatedAtUtc = payload.UpdatedAtUtc
            };
        }
        catch
        {
            return new LoreenCustomScriptConfig();
        }
    }

    private static void PersistLocalConfig(LoreenCustomScriptConfig target)
    {
        try
        {
            Directory.CreateDirectory(BaseDir);
            var payload = new StoredPayload
            {
                IsActive = target.IsActive,
                ScriptName = target.ScriptName,
                Version = target.Version,
                StrokeWidth = target.StrokeWidth,
                Overrides = target.CompactOverridesPayload(),
                UpdatedAtUtc = target.UpdatedAtUtc
            };
            File.WriteAllText(ConfigPath, JsonSerializer.Serialize(payload));
        }
        catch
        {
        }
    }

    private async Task PushConfigToSupabaseAsync(LoreenCustomScriptConfig target)
    {
        var client = GetSupabaseClient();
        string? userId = client?.Auth?.CurrentUser?.Id?.ToLowerInvariant();
        if (client == null || string.IsNullOrWhiteSpace(userId) || userId == "guest") return;

        var row = new RemoteScriptRow
        {
            UserId = userId,
            IsActive = target.IsActive,
            ScriptName = target.ScriptName,
            Version = target.Version,
            StrokeWidth = target.StrokeWidth,
            OverridesJson = target.CompactOverridesPayload(),
            UpdatedAt = target.UpdatedAtUtc.ToString("O", CultureInfo.InvariantCulture)
        };

        try
        {
            await client.From<RemoteScriptRow>().Upsert(row);
            _lastSyncCheckUtc = DateTime.UtcNow;
        }
        catch (Exception ex)
        {
            LastSyncError = ex.Message;
        }
    }

    private static Supabase.Client? GetSupabaseClient() =>
        App.Current?.Services?.GetService<Supabase.Client>();

    private static string PostScriptName(int version) => $"LoreenCustom-v{version}";
    private static string FontFilePath(int version) => Path.Combine(FontsDir, $"LoreenCustom-v{version}.ttf");

    private static void PruneOldFonts(int keepVersion)
    {
        try
        {
            if (!Directory.Exists(FontsDir)) return;
            string keepCurrent = $"LoreenCustom-v{keepVersion}.ttf";
            string keepPrev = $"LoreenCustom-v{Math.Max(0, keepVersion - 1)}.ttf";
            foreach (var file in Directory.GetFiles(FontsDir, "LoreenCustom-v*.ttf"))
            {
                string name = Path.GetFileName(file);
                if (!string.Equals(name, keepCurrent, StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(name, keepPrev, StringComparison.OrdinalIgnoreCase))
                {
                    try { File.Delete(file); } catch { }
                }
            }
        }
        catch { }
    }
}
