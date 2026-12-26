using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using Daily_WinUI.Services;
using Microsoft.Win32;

namespace Daily_WinUI.DesktopWidgets;

public sealed class WidgetsHostAutoStartStatus
{
    public bool IsEnabled { get; set; }
    public bool IsDisabledByUser { get; set; }
    public bool IsDisabledByPolicy { get; set; }
    public string Mechanism { get; set; } = string.Empty;
    public string DetailText { get; set; } = string.Empty;
}

/// <summary>
/// Manages Windows login auto-start for Daily.WidgetsHost.
/// Uses native MSIX StartupTask when packaged (preserving package identity and auto-updating across upgrades),
/// and falls back to HKCU\...\Run with explicit storage directory arguments when unpackaged.
/// </summary>
public static class WidgetsHostAutoStartManager
{
    public const string StartupTaskId = "DayOneWidgetsHostStartupTask";
    private const string RunRegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunValueName = "DailyWidgetsHost";

    public static async Task<WidgetsHostAutoStartStatus> GetStatusAsync()
    {
        if (DailyStoragePaths.IsPackaged)
        {
            try
            {
                var task = await Windows.ApplicationModel.StartupTask.GetAsync(StartupTaskId);
                return task.State switch
                {
                    Windows.ApplicationModel.StartupTaskState.Enabled or
                    Windows.ApplicationModel.StartupTaskState.EnabledByPolicy => new WidgetsHostAutoStartStatus
                    {
                        IsEnabled = true,
                        Mechanism = "MSIX StartupTask",
                        DetailText = task.State == Windows.ApplicationModel.StartupTaskState.EnabledByPolicy
                            ? "Enabled by system policy (MSIX StartupTask)"
                            : "Enabled via MSIX StartupTask (auto-updates on upgrade)"
                    },
                    Windows.ApplicationModel.StartupTaskState.DisabledByUser => new WidgetsHostAutoStartStatus
                    {
                        IsEnabled = false,
                        IsDisabledByUser = true,
                        Mechanism = "MSIX StartupTask",
                        DetailText = "Disabled in Windows Startup Apps / Task Manager"
                    },
                    Windows.ApplicationModel.StartupTaskState.DisabledByPolicy => new WidgetsHostAutoStartStatus
                    {
                        IsEnabled = false,
                        IsDisabledByPolicy = true,
                        Mechanism = "MSIX StartupTask",
                        DetailText = "Disabled by system policy"
                    },
                    _ => new WidgetsHostAutoStartStatus
                    {
                        IsEnabled = false,
                        Mechanism = "MSIX StartupTask",
                        DetailText = "MSIX StartupTask (currently off)"
                    }
                };
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[WidgetsHostAutoStartManager] StartupTask query failed: {ex.Message}");
                return new WidgetsHostAutoStartStatus
                {
                    IsEnabled = false,
                    Mechanism = "MSIX StartupTask",
                    DetailText = $"StartupTask unavailable: {ex.Message}"
                };
            }
        }

        // Unpackaged fallback: HKCU Run key
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunRegistryPath, writable: false);
            var rawValue = key?.GetValue(RunValueName) as string;
            bool exists = !string.IsNullOrWhiteSpace(rawValue);
            string expectedCmd = BuildUnpackagedRunCommand();
            bool upToDate = exists && string.Equals(rawValue?.Trim(), expectedCmd.Trim(), StringComparison.OrdinalIgnoreCase);

            return new WidgetsHostAutoStartStatus
            {
                IsEnabled = exists,
                Mechanism = "Registry Run",
                DetailText = !exists
                    ? "Registry Run (unpackaged dev mode, off)"
                    : (upToDate
                        ? "Enabled via HKCU Run (paths synced)"
                        : "Enabled via HKCU Run (needs path refresh — click Repair)")
            };
        }
        catch (Exception ex)
        {
            return new WidgetsHostAutoStartStatus
            {
                IsEnabled = false,
                Mechanism = "Registry Run",
                DetailText = $"Registry check failed: {ex.Message}"
            };
        }
    }

    public static async Task<WidgetsHostAutoStartStatus> SetEnabledAsync(bool enabled)
    {
        if (DailyStoragePaths.IsPackaged)
        {
            RemoveLegacyRunKey();
            try
            {
                var task = await Windows.ApplicationModel.StartupTask.GetAsync(StartupTaskId);
                if (enabled)
                {
                    await task.RequestEnableAsync();
                }
                else
                {
                    task.Disable();
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[WidgetsHostAutoStartManager] SetEnabledAsync (MSIX) error: {ex.Message}");
            }

            var status = await GetStatusAsync();
            SettingsService.Update(s => s.DesktopWidgetsAutoStartEnabled = status.IsEnabled);
            return status;
        }

        // Unpackaged fallback: HKCU Run key with explicit storage directory arguments
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunRegistryPath, writable: true)
                ?? Registry.CurrentUser.CreateSubKey(RunRegistryPath);

            if (enabled)
            {
                key?.SetValue(RunValueName, BuildUnpackagedRunCommand(), RegistryValueKind.String);
            }
            else
            {
                key?.DeleteValue(RunValueName, throwOnMissingValue: false);
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[WidgetsHostAutoStartManager] SetEnabledAsync (Run key) error: {ex.Message}");
        }

        var result = await GetStatusAsync();
        SettingsService.Update(s => s.DesktopWidgetsAutoStartEnabled = result.IsEnabled);
        return result;
    }

    public static async Task ReconcileOnStartupAsync()
    {
        try
        {
            if (DailyStoragePaths.IsPackaged)
            {
                // Ensure no stale unpackaged HKCU Run entry competes with MSIX StartupTask
                RemoveLegacyRunKey();
                var status = await GetStatusAsync();
                var current = SettingsService.Load();
                if (current.DesktopWidgetsAutoStartEnabled != status.IsEnabled)
                {
                    SettingsService.Update(s => s.DesktopWidgetsAutoStartEnabled = status.IsEnabled);
                }
                return;
            }

            // Unpackaged mode: keep Run entry synchronized with latest exe path and storage directories
            var settings = SettingsService.Load();
            using var key = Registry.CurrentUser.OpenSubKey(RunRegistryPath, writable: true);
            var existing = key?.GetValue(RunValueName) as string;

            if (settings.DesktopWidgetsAutoStartEnabled || !string.IsNullOrWhiteSpace(existing))
            {
                var expected = BuildUnpackagedRunCommand();
                var exePath = WidgetsHostIpc.GetHostExecutablePath();
                if (File.Exists(exePath) && !string.Equals(existing?.Trim(), expected.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    key?.SetValue(RunValueName, expected, RegistryValueKind.String);
                }
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[WidgetsHostAutoStartManager] ReconcileOnStartupAsync warning: {ex.Message}");
        }
    }

    public static Task<WidgetsHostAutoStartStatus> RepairAutoStartAsync()
    {
        return ReconcileAndFetchAsync();
    }

    private static async Task<WidgetsHostAutoStartStatus> ReconcileAndFetchAsync()
    {
        await ReconcileOnStartupAsync();
        return await GetStatusAsync();
    }

    private static string BuildUnpackagedRunCommand()
    {
        var exePath = WidgetsHostIpc.GetHostExecutablePath();
        return $"\"{exePath}\" --widgets-host --data-dir \"{DailyStoragePaths.DataDir}\" --settings-dir \"{DailyStoragePaths.SettingsDir}\" --cosmos-cache-dir \"{DailyStoragePaths.CosmosCacheDir}\" --lifecycle=independent";
    }

    private static void RemoveLegacyRunKey()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunRegistryPath, writable: true);
            key?.DeleteValue(RunValueName, throwOnMissingValue: false);
        }
        catch { }
    }
}
