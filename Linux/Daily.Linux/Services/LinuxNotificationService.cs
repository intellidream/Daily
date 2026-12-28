namespace Daily.Linux.Services;

/// <summary>
/// Compatibility facade delegating notifications to the persistent singleton LinuxDBusService.
/// </summary>
public static class LinuxNotificationService
{
    public static Task<(bool Ok, string Detail)> SendTestNotificationAsync(
        string title,
        string body,
        byte urgency = 1,
        CancellationToken ct = default)
    {
        var svc = LinuxDBusService.Current ?? new LinuxDBusService();
        return svc.SendNotificationAsync(title, body, urgency, ct);
    }

    public static Task<string> ReadGnomeShowBannersAsync(CancellationToken ct = default)
        => LinuxDBusService.ReadGnomeShowBannersAsync(ct);
}
