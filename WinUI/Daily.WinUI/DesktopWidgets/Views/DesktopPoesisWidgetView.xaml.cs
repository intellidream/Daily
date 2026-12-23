using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Daily.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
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
        await RefreshFromSqliteAsync();
    }

    public async Task RefreshFromSqliteAsync()
    {
        try
        {
            var dbPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DailyApp", "Daily.db3");
            if (!File.Exists(dbPath)) return;
            var conn = new SQLiteAsyncConnection(dbPath, SQLiteOpenFlags.ReadOnly | SQLiteOpenFlags.SharedCache);
            var rows = await conn.Table<LocalPoesisEntry>()
                .Where(e => !e.IsDeleted)
                .OrderByDescending(e => e.IsPinned)
                .ThenByDescending(e => e.WrittenAtIso)
                .ToListAsync();

            var latest = rows.FirstOrDefault();
            DispatcherQueue.TryEnqueue(() =>
            {
                FooterCountText.Text = $"{rows.Count} entries";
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
