using System;
using System.Linq;
using System.Threading.Tasks;
using Daily_WinUI.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace Daily_WinUI.Controls;

public sealed partial class PositronWidgetControl : UserControl
{
    private IPositronService? _service;
    private bool _subscribed;

    public PositronWidgetControl()
    {
        InitializeComponent();
        Loaded += PositronWidgetControl_Loaded;
        Unloaded += PositronWidgetControl_Unloaded;
    }

    private async void PositronWidgetControl_Loaded(object sender, RoutedEventArgs e)
    {
        _service = App.Current?.Services?.GetService<IPositronService>();
        if (_service != null && !_subscribed)
        {
            _service.StateChanged += OnStateChanged;
            _subscribed = true;
        }
        await RefreshAsync();
    }

    private void PositronWidgetControl_Unloaded(object sender, RoutedEventArgs e)
    {
        if (_service != null && _subscribed)
        {
            _service.StateChanged -= OnStateChanged;
            _subscribed = false;
        }
    }

    private void OnStateChanged(object? sender, EventArgs e)
    {
        DispatcherQueue?.TryEnqueue(ApplyState);
    }

    public async Task RefreshAsync()
    {
        try
        {
            _service ??= App.Current?.Services?.GetService<IPositronService>();
            if (_service == null) return;
            await _service.EnsureLoadedAsync();
            ApplyState();
            _ = _service.RefreshAsync(force: false);
        }
        catch { }
    }

    private void ApplyState()
    {
        if (_service == null) return;
        var primary = _service.Nodes.FirstOrDefault(n => n.IsOnline) ?? _service.Nodes.FirstOrDefault();
        var pending = _service.Missions.Count(m => m.IsWaitingApproval);
        var q = _service.Quotas;

        if (pending > 0)
        {
            StatusBadgeText.Text = $"{pending} Approve";
            StatusBadgeText.Foreground = new SolidColorBrush(Color.FromArgb(0xFF, 0xFB, 0xBF, 0x24));
            StatusBadgeBorder.Background = new SolidColorBrush(Color.FromArgb(0x28, 0xFB, 0xBF, 0x24));
            StatusBadgeBorder.BorderBrush = new SolidColorBrush(Color.FromArgb(0x66, 0xFB, 0xBF, 0x24));
        }
        else if (_service.LanConnected)
        {
            StatusBadgeText.Text = "LAN";
            StatusBadgeText.Foreground = new SolidColorBrush(Color.FromArgb(0xFF, 0x34, 0xD3, 0x99));
            StatusBadgeBorder.Background = new SolidColorBrush(Color.FromArgb(0x24, 0x34, 0xD3, 0x99));
            StatusBadgeBorder.BorderBrush = new SolidColorBrush(Color.FromArgb(0x55, 0x34, 0xD3, 0x99));
        }
        else
        {
            StatusBadgeText.Text = primary?.DisplayName ?? "Cloud";
            StatusBadgeText.Foreground = new SolidColorBrush(Color.FromArgb(0xFF, 0x81, 0x8C, 0xF8));
            StatusBadgeBorder.Background = new SolidColorBrush(Color.FromArgb(0x24, 0x81, 0x8C, 0xF8));
            StatusBadgeBorder.BorderBrush = new SolidColorBrush(Color.FromArgb(0x55, 0x81, 0x8C, 0xF8));
        }

        Gemini5hText.Text = q?.GeminiFiveHourPct != null ? $"{q.GeminiFiveHourPct}%" : "—";
        Gemini5hBar.Value = q?.GeminiFiveHourPct ?? 0;
        GeminiWeeklyText.Text = q?.GeminiWeeklyPct != null ? $"{q.GeminiWeeklyPct}%" : "—";
        GeminiWeeklyBar.Value = q?.GeminiWeeklyPct ?? 0;

        var readyEngines = _service.Providers.Count(p => p.Available);
        if (readyEngines > 1)
        {
            EnginesBadgeText.Text = $"{readyEngines} Engines";
            EnginesBadgeBorder.Visibility = Visibility.Visible;
        }
        else
        {
            EnginesBadgeBorder.Visibility = Visibility.Collapsed;
        }

        var veiled = SettingsService.Load().IsLoreenVeilActiveForNotes;
        var latest = _service.Missions.FirstOrDefault();
        if (latest != null)
        {
            LatestMissionText.Text = veiled ? "Mission ••••" : latest.DisplayTitle;
            LatestProjectText.Text = veiled ? "repo" : latest.ProjectSlug;
        }
        else
        {
            LatestMissionText.Text = "Dispatch Antigravity missions over LAN or Orbit Cloud.";
            LatestProjectText.Text = string.Empty;
        }

        NodeFooterText.Text = primary != null
            ? $"{primary.DisplayName} · Ctrl+Shift+P"
            : "Ctrl+Shift+P · Win+H Voice Ready";
    }

    private void OpenStudioButton_Click(object sender, RoutedEventArgs e)
    {
        App.Current?.MainWindow?.NavigateToTab(11);
    }
}
