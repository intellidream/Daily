using System.Diagnostics;
using Tmds.DBus.Protocol;

namespace Daily.Linux.Services;

public static class LinuxNotificationService
{
    public static async Task<(bool Ok, string Detail)> SendTestNotificationAsync(string title, string body, CancellationToken ct = default)
    {
        if (!OperatingSystem.IsLinux())
            return (false, "Desktop D-Bus notifications are only active on Linux.");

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

                    var dictStart = writer.WriteDictionaryStart();
                    writer.WriteDictionaryEnd(dictStart);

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

                return (true, $"Sent via D-Bus org.freedesktop.Notifications (id={id})");
            }
        }
        catch
        {
            // Fallback to notify-send below.
        }

        try
        {
            using var p = Process.Start(new ProcessStartInfo
            {
                FileName = "notify-send",
                ArgumentList = { title, body },
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            });
            if (p != null)
            {
                await p.WaitForExitAsync(ct).ConfigureAwait(false);
                if (p.ExitCode == 0)
                    return (true, "Sent via notify-send fallback");
            }
        }
        catch (Exception ex)
        {
            return (false, $"Failed: {ex.Message}");
        }

        return (false, "No notification daemon available");
    }
}
