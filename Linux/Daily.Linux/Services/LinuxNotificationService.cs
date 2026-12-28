using System.Diagnostics;
using Tmds.DBus.Protocol;

namespace Daily.Linux.Services;

public static class LinuxNotificationService
{
    public static async Task<(bool Ok, string Detail)> SendTestNotificationAsync(
        string title,
        string body,
        byte urgency = 1,
        CancellationToken ct = default)
    {
        if (!OperatingSystem.IsLinux())
            return (false, "Desktop D-Bus notifications are only active on Linux.");

        var bannersTask = ReadGnomeShowBannersAsync(ct);
        string? dbusError = null;

        try
        {
            var address = DBusAddress.Session;
            if (!string.IsNullOrEmpty(address))
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                cts.CancelAfter(TimeSpan.FromSeconds(2));

                using var connection = new DBusConnection(address);
                await connection.ConnectAsync().AsTask().WaitAsync(cts.Token).ConfigureAwait(false);

                MessageBuffer BuildNotifyMessage()
                {
                    using var writer = connection.GetMessageWriter();
                    writer.WriteMethodCallHeader(
                        destination: "org.freedesktop.Notifications",
                        path: "/org/freedesktop/Notifications",
                        @interface: "org.freedesktop.Notifications",
                        member: "Notify",
                        signature: "susssasa{sv}i");

                    writer.WriteString("DayOne Daily Spike");
                    writer.WriteUInt32(0);
                    writer.WriteString("dialog-information");
                    writer.WriteString(title);
                    writer.WriteString(body);
                    writer.WriteArray(Array.Empty<string>());

                    writer.WriteDictionary(new Dictionary<string, VariantValue>
                    {
                        ["urgency"] = VariantValue.Byte(urgency),
                        ["transient"] = VariantValue.Bool(false)
                    });

                    writer.WriteInt32(5000);
                    return writer.CreateMessage();
                }

                var id = await connection.CallMethodAsync(
                    BuildNotifyMessage(),
                    static (Message msg, object? _) =>
                    {
                        var reader = msg.GetBodyReader();
                        return reader.ReadUInt32();
                    },
                    null).WaitAsync(cts.Token).ConfigureAwait(false);

                var banners = await bannersTask.ConfigureAwait(false);
                var suffix = FormatBannersNote(banners);
                return (true, $"Sent via D-Bus org.freedesktop.Notifications (id={id}, urgency={urgency}){suffix}");
            }

            dbusError = "DBusAddress.Session is empty";
        }
        catch (Exception ex)
        {
            dbusError = $"{ex.GetType().Name}: {ex.Message}";
        }

        // Fallback to notify-send while explicitly preserving the D-Bus error
        try
        {
            var urgencyArg = urgency switch
            {
                0 => "low",
                2 => "critical",
                _ => "normal"
            };

            using var p = Process.Start(new ProcessStartInfo
            {
                FileName = "notify-send",
                ArgumentList = { "-u", urgencyArg, "-t", "5000", title, body },
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            });
            if (p != null)
            {
                await p.WaitForExitAsync(ct).ConfigureAwait(false);
                var stderr = (await p.StandardError.ReadToEndAsync(ct).ConfigureAwait(false)).Trim();
                var banners = await bannersTask.ConfigureAwait(false);
                var suffix = FormatBannersNote(banners);
                if (p.ExitCode == 0)
                    return (true, $"Sent via notify-send fallback (D-Bus failed: {dbusError}){suffix}");
                return (false, $"D-Bus failed ({dbusError}); notify-send exit={p.ExitCode}: {stderr}{suffix}");
            }
        }
        catch (Exception ex)
        {
            return (false, $"D-Bus failed ({dbusError}); notify-send failed ({ex.GetType().Name}: {ex.Message})");
        }

        return (false, $"D-Bus failed ({dbusError}); no notification daemon available");
    }

    public static async Task<string> ReadGnomeShowBannersAsync(CancellationToken ct = default)
    {
        if (!OperatingSystem.IsLinux())
            return "N/A (non-Linux host)";

        try
        {
            using var p = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = "gsettings",
                    Arguments = "get org.gnome.desktop.notifications show-banners",
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                }
            };
            if (!p.Start()) return "N/A";

            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(1));
            var stdout = (await p.StandardOutput.ReadToEndAsync(cts.Token).ConfigureAwait(false)).Trim();
            await p.WaitForExitAsync(cts.Token).ConfigureAwait(false);
            return p.ExitCode == 0 && !string.IsNullOrWhiteSpace(stdout) ? stdout : "N/A";
        }
        catch
        {
            return "N/A";
        }
    }

    private static string FormatBannersNote(string banners)
    {
        if (string.Equals(banners, "false", StringComparison.OrdinalIgnoreCase))
            return " — GNOME show-banners=false (Do Not Disturb is ON!)";
        if (string.Equals(banners, "true", StringComparison.OrdinalIgnoreCase))
            return " (GNOME show-banners=true)";
        return string.Empty;
    }
}
