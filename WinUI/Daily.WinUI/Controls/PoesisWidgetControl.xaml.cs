using System;
using System.Linq;
using System.Threading.Tasks;
using Daily.Models;
using Daily.Services;
using Daily_WinUI.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Daily_WinUI.Controls;

public sealed partial class PoesisWidgetControl : UserControl
{
    private readonly IPoesisService? _poesis;

    public PoesisWidgetControl()
    {
        InitializeComponent();
        _poesis = App.Current?.Services?.GetService<IPoesisService>();
    }

    private async void PoesisWidgetControl_Loaded(object sender, RoutedEventArgs e)
    {
        SkinManager.SkinChanged += OnSkinChanged;
        if (_poesis != null)
        {
            _poesis.DataChanged += OnDataChanged;
        }
        await RefreshAsync();
    }

    private void PoesisWidgetControl_Unloaded(object sender, RoutedEventArgs e)
    {
        SkinManager.SkinChanged -= OnSkinChanged;
        if (_poesis != null)
        {
            _poesis.DataChanged -= OnDataChanged;
        }
    }

    private void OnSkinChanged(AppUiSkin _) => DispatcherQueue.TryEnqueue(async () => await RefreshAsync());
    private void OnDataChanged(object? sender, EventArgs e) => DispatcherQueue.TryEnqueue(async () => await RefreshAsync());

    public async Task RefreshAsync()
    {
        var isLcars = SkinManager.IsLcars;
        CardTitleText.Text = isLcars ? "PERSONAL LOG // FOLIO" : "Poesis • Journal";
        var veiled = Daily_WinUI.Services.SettingsService.Load().IsLoreenVeilActiveForPoesis;

        if (_poesis == null) return;
        try
        {
            var rows = await _poesis.GetActiveEntriesAsync();
            var latest = rows.FirstOrDefault();
            var bodyFont = (veiled || latest?.IsVeiled == true)
                ? new FontFamily("ms-appx:///Assets/Fonts/Loreen-Regular.ttf#Loreen")
                : new FontFamily("Georgia");

            LatestTitleText.FontFamily = bodyFont;
            LatestExcerptText.FontFamily = bodyFont;

            if (latest != null)
            {
                StardateBadgeText.Text = isLcars ? $"SD {latest.Stardate}" : $"{rows.Count} entries";
                LatestTitleText.Text = latest.DisplayTitle;
                LatestExcerptText.Text = string.IsNullOrWhiteSpace(latest.Excerpt)
                    ? "Tap Open Studio to continue writing."
                    : latest.Excerpt;
                FooterHintText.Text = isLcars
                    ? $"{rows.Count} LOGS · CTRL+SHIFT+O"
                    : "Ctrl+Shift+O · RO/EN Dictation";
            }
            else
            {
                StardateBadgeText.Text = isLcars
                    ? $"SD {PoesisStardate.Format(DateTime.UtcNow)}"
                    : "0 entries";
                LatestTitleText.Text = isLcars ? "NO LOGS RECORDED" : "Begin Your Folio";
                LatestExcerptText.Text = "Write or dictate poetry, prose, and reflections in RO/EN.";
            }
        }
        catch { }
    }

    private void OpenPoesisButton_Click(object sender, RoutedEventArgs e)
    {
        if (App.Current?.MainWindow is MainWindow mw)
        {
            mw.NavigateToTab(12);
        }
    }
}
