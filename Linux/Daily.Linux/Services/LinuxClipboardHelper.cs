using System.Diagnostics;
using System.Text;
using Avalonia.Controls;
using Avalonia.Input.Platform;

namespace Daily.Linux.Services;

/// <summary>
/// UTF-8 safe clipboard helper for Linux Wayland & XWayland.
/// Prefers wl-copy / xclip / xsel when available so Unicode chars (e.g. '·', 'ăâîșț')
/// preserve UTF-8 encoding on XWayland, and cleanly falls back to Avalonia's persistent
/// TopLevel.Clipboard ownership (no short-lived subprocesses that lose X11 selection).
/// </summary>
public static class LinuxClipboardHelper
{
    public static async Task<bool> SetTextUtf8Async(TopLevel? topLevel, string text)
    {
        if (string.IsNullOrEmpty(text)) return false;

        if (OperatingSystem.IsLinux())
        {
            var waylandDisplay = Environment.GetEnvironmentVariable("WAYLAND_DISPLAY");
            if (!string.IsNullOrWhiteSpace(waylandDisplay) && await TryPipeToCommandAsync("wl-copy", [], text).ConfigureAwait(false))
                return true;

            if (await TryPipeToCommandAsync("xclip", ["-selection", "clipboard", "-target", "UTF8_STRING"], text).ConfigureAwait(false))
                return true;

            if (await TryPipeToCommandAsync("xsel", ["--clipboard", "--input"], text).ConfigureAwait(false))
                return true;
        }

        if (topLevel?.Clipboard != null)
        {
            await topLevel.Clipboard.SetTextAsync(text).ConfigureAwait(false);
            return true;
        }

        return false;
    }

    private static async Task<bool> TryPipeToCommandAsync(string fileName, string[] args, string text)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = fileName,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardInputEncoding = new UTF8Encoding(false)
            };
            foreach (var arg in args) psi.ArgumentList.Add(arg);

            using var process = Process.Start(psi);
            if (process == null) return false;

            await process.StandardInput.WriteAsync(text).ConfigureAwait(false);
            process.StandardInput.Close();

            using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(1500));
            await process.WaitForExitAsync(cts.Token).ConfigureAwait(false);
            return process.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }
}
