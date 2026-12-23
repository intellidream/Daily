using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Daily.Models;
using Daily_WinUI.Controls;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using SQLite;

namespace Daily_WinUI.DesktopWidgets.Views;

public sealed partial class DesktopPoesisWidgetView : UserControl
{
    private readonly DesktopWidgetModel _model;
    private readonly DesktopWidgetWindow _hostWindow;

    public DesktopPoesisWidgetView(DesktopWidgetModel model, DesktopWidgetWindow hostWindow)
    {
        _model = model;
        _hostWindow = hostWindow;
        InitializeComponent();
    }

    private async void UserControl_Loaded(object sender, RoutedEventArgs e)
    {
        Daily_WinUI.Services.SettingsService.SettingsChanged -= OnSettingsChanged;
        Daily_WinUI.Services.SettingsService.SettingsChanged += OnSettingsChanged;
        Unloaded += (_, _) => Daily_WinUI.Services.SettingsService.SettingsChanged -= OnSettingsChanged;
        await RefreshFromSqliteAsync();
    }

    private void OnSettingsChanged(Daily_WinUI.Services.AppSettings _) =>
        DispatcherQueue.TryEnqueue(async () => await RefreshFromSqliteAsync());

    public async Task RefreshFromSqliteAsync()
    {
        try
        {
            var settings = Daily_WinUI.Services.SettingsService.Load();
            var globalVeil = settings.IsLoreenVeilActiveForWidgets || settings.IsLoreenVeilActiveForPoesis;

            var dbPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DailyApp", "Daily.db3");
            if (!File.Exists(dbPath)) return;
            var conn = new SQLiteAsyncConnection(dbPath, SQLiteOpenFlags.ReadOnly | SQLiteOpenFlags.SharedCache);
            var rows = await conn.Table<LocalPoesisEntry>()
                .Where(e => !e.IsDeleted)
                .OrderByDescending(e => e.IsPinned)
                .ThenByDescending(e => e.WrittenAtIso)
                .ToListAsync();

            var latest = rows.FirstOrDefault();
            var veiled = globalVeil || (latest?.IsVeiled == true);
            DispatcherQueue.TryEnqueue(() =>
            {
                FooterCountText.Text = $"{rows.Count} entries";
                var fallback = new FontFamily("Georgia");
                LoreenVeilHelper.ApplyVeil(EntryTitleText, veiled, fallback);
                LoreenVeilHelper.ApplyVeil(EntryExcerptText, veiled, fallback);
                if (latest != null)
                {
                    WidgetStardateText.Text = $"SD {latest.Stardate}";
                    EntryTitleText.Text = latest.DisplayTitle;
                    EntryExcerptText.Text = string.IsNullOrWhiteSpace(latest.Excerpt) ? "Tap to read or edit" : latest.Excerpt;
                }
            });
            await conn.CloseAsync();
        }
        catch { }
    }
}
