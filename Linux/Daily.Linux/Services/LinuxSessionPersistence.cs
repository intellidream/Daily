using System.Diagnostics;
using Newtonsoft.Json;
using Supabase.Gotrue;
using Supabase.Gotrue.Interfaces;

namespace Daily.Linux.Services;

/// <summary>
/// Zero-prompt Linux session persistence mirroring WinUISessionPersistence.
/// Persists full JSON Session atomically in 0600-permission XDG files and mirrors to GNOME Keyring via secret-tool when available.
/// </summary>
public sealed class LinuxSessionPersistence : IGotrueSessionPersistence<Session>
{
    private const string SessionKey = "SupabaseSession_JSON";
    private const string BackupSessionKey = "SupabaseSession_Backup_JSON";

    /// <summary>
    /// Guards against implicit Supabase.Gotrue DestroySession() calls during SetSession()
    /// or transient offline refresh failures. Only explicit SignOut or permanent revocation sets true.
    /// </summary>
    public static volatile bool AllowDestroySession = false;

    private static string GetFilePath(string key)
    {
        LinuxStoragePaths.EnsureDirectories();
        return Path.Combine(LinuxStoragePaths.DataDir, key + ".txt");
    }

    public void SaveSession(Session session)
    {
        try
        {
            if (session == null || string.IsNullOrEmpty(session.AccessToken))
                return;

            var json = JsonConvert.SerializeObject(session);
            SaveFileAtomic(SessionKey, json);
            if (!string.IsNullOrEmpty(session.RefreshToken))
                SaveFileAtomic(BackupSessionKey, json);

            // Best-effort mirror into GNOME Keyring (libsecret / secret-tool) without blocking UI
            if (OperatingSystem.IsLinux())
                _ = Task.Run(() => TryStoreSecretTool(json));
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[LinuxSessionPersistence] SaveSession warning: {ex.Message}");
        }
    }

    public Session? LoadSession()
    {
        try
        {
            var json = LoadFile(SessionKey);
            if (TryDeserialize(json, out var primary))
                return primary;

            var backup = LoadFile(BackupSessionKey);
            if (TryDeserialize(backup, out var backupSession))
                return backupSession;

            if (OperatingSystem.IsLinux())
            {
                var keyringJson = TryLookupSecretTool();
                if (TryDeserialize(keyringJson, out var keyringSession))
                    return keyringSession;
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[LinuxSessionPersistence] LoadSession warning: {ex.Message}");
        }

        return null;
    }

    public void DestroySession()
    {
        if (!AllowDestroySession)
            return;

        DeleteFile(SessionKey);
        DeleteFile(BackupSessionKey);

        if (OperatingSystem.IsLinux())
            _ = Task.Run(TryClearSecretTool);
    }

    private static bool TryDeserialize(string? json, out Session? session)
    {
        session = null;
        if (string.IsNullOrWhiteSpace(json)) return false;
        try
        {
            var parsed = JsonConvert.DeserializeObject<Session>(json);
            if (parsed != null && !string.IsNullOrEmpty(parsed.AccessToken))
            {
                session = parsed;
                return true;
            }
        }
        catch { }
        return false;
    }

    private static void SaveFileAtomic(string key, string value)
    {
        var target = GetFilePath(key);
        var temp = target + $".{Environment.ProcessId}.tmp";
        File.WriteAllText(temp, value);
        LinuxStoragePaths.SetPrivateFilePermissions(temp);
        File.Move(temp, target, overwrite: true);
        LinuxStoragePaths.SetPrivateFilePermissions(target);
    }

    private static string? LoadFile(string key)
    {
        var file = GetFilePath(key);
        if (!File.Exists(file)) return null;
        try
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
        catch
        {
            return null;
        }
    }

    private static void DeleteFile(string key)
    {
        try
        {
            var file = GetFilePath(key);
            if (File.Exists(file)) File.Delete(file);
        }
        catch { }
    }

    private static void TryStoreSecretTool(string json)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "secret-tool",
                ArgumentList =
                {
                    "store",
                    "--label=DayOne Daily Supabase Session",
                    "application", "daily-linux",
                    "key", "supabase-session"
                },
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var p = Process.Start(psi);
            if (p == null) return;
            p.StandardInput.Write(json);
            p.StandardInput.Close();
            p.WaitForExit(1500);
        }
        catch { }
    }

    private static string? TryLookupSecretTool()
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "secret-tool",
                ArgumentList = { "lookup", "application", "daily-linux", "key", "supabase-session" },
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var p = Process.Start(psi);
            if (p == null) return null;
            var output = p.StandardOutput.ReadToEnd();
            if (!p.WaitForExit(1500) || p.ExitCode != 0) return null;
            return string.IsNullOrWhiteSpace(output) ? null : output.Trim();
        }
        catch
        {
            return null;
        }
    }

    private static void TryClearSecretTool()
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "secret-tool",
                ArgumentList = { "clear", "application", "daily-linux", "key", "supabase-session" },
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var p = Process.Start(psi);
            p?.WaitForExit(1500);
        }
        catch { }
    }
}
