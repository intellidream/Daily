using System;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Daily_WinUI.DesktopWidgets;
using Daily_WinUI.Services;
using Windows.UI;

namespace Daily_WinUI.Views;

public sealed partial class AppearanceSettingsPage : Page
{
    private AppSettings _settings;
    private bool _isSyncing = true;

    public AppearanceSettingsPage()
    {
        InitializeComponent();
        _settings = SettingsService.Load();
        Loaded += AppearanceSettingsPage_Loaded;
        Unloaded += AppearanceSettingsPage_Unloaded;
    }

    private void AppearanceSettingsPage_Loaded(object sender, RoutedEventArgs e)
    {
        DesktopWidgetManager.Instance.StateChanged -= OnDesktopWidgetsStateChanged;
        DesktopWidgetManager.Instance.StateChanged += OnDesktopWidgetsStateChanged;
        SyncControlsFromState();
        _ = RefreshWidgetsHostDiagnosticsAsync();
    }

    private void AppearanceSettingsPage_Unloaded(object sender, RoutedEventArgs e)
    {
        DesktopWidgetManager.Instance.StateChanged -= OnDesktopWidgetsStateChanged;
    }

    private void OnDesktopWidgetsStateChanged(object? sender, EventArgs e)
    {
        DispatcherQueue?.TryEnqueue(SyncControlsFromState);
    }

    private void SyncControlsFromState()
    {
        if (CloseToTraySwitch == null || DesktopWidgetsEnabledSwitch == null || DesktopWidgetsLockedSwitch == null ||
            LcarsSoundSwitch == null || LcarsVolumeSlider == null || LcarsPanelCodesSwitch == null ||
            LcarsCommandDeckSwitch == null || SkinLiquidGlassBtn == null)
        {
            return;
        }

        _isSyncing = true;
        try
        {
            _settings = SettingsService.Load();

            CloseToTraySwitch.Toggled -= CloseToTraySwitch_Toggled;
            CloseToTraySwitch.IsOn = _settings.CloseToTray;
            CloseToTraySwitch.Toggled += CloseToTraySwitch_Toggled;

            bool widgetsOn = DesktopWidgetManager.Instance.AreWidgetsVisible || (_settings.DesktopWidgetsEnabled && DesktopWidgetManager.Instance.ActiveWidgets.Count > 0);
            DesktopWidgetsEnabledSwitch.Toggled -= DesktopWidgetsEnabledSwitch_Toggled;
            DesktopWidgetsEnabledSwitch.IsOn = widgetsOn;
            DesktopWidgetsEnabledSwitch.Toggled += DesktopWidgetsEnabledSwitch_Toggled;

            DesktopWidgetsLockedSwitch.Toggled -= DesktopWidgetsLockedSwitch_Toggled;
            DesktopWidgetsLockedSwitch.IsOn = _settings.DesktopWidgetsLocked;
            DesktopWidgetsLockedSwitch.Toggled += DesktopWidgetsLockedSwitch_Toggled;

            int count = DesktopWidgetManager.Instance.ActiveWidgets.Count;
            ActiveWidgetsCountText.Text = widgetsOn && count > 0
                ? $"{count} active desktop widget{(count == 1 ? "" : "s")} pinned on screen."
                : "Display floating telemetry widgets on the desktop layer.";

            LcarsSoundSwitch.Toggled -= LcarsSoundSwitch_Toggled;
            LcarsSoundSwitch.IsOn = _settings.LcarsSoundEffectsEnabled;
            LcarsSoundSwitch.Toggled += LcarsSoundSwitch_Toggled;

            LcarsVolumeSlider.ValueChanged -= LcarsVolumeSlider_ValueChanged;
            double volPct = Math.Round(Math.Clamp(_settings.LcarsSoundVolume, 0.15, 1.0) * 100.0);
            LcarsVolumeSlider.Value = volPct;
            LcarsVolumeValueText.Text = $"{volPct:0}%";
            LcarsVolumeSlider.ValueChanged += LcarsVolumeSlider_ValueChanged;

            LcarsNavToggle.IsChecked = _settings.LcarsSoundNavEnabled;
            LcarsActionsToggle.IsChecked = _settings.LcarsSoundActionsEnabled;
            LcarsAlertsToggle.IsChecked = _settings.LcarsSoundAlertsEnabled;

            LcarsPanelCodesSwitch.Toggled -= LcarsPanelCodesSwitch_Toggled;
            LcarsPanelCodesSwitch.IsOn = _settings.LcarsPanelCodesEnabled;
            LcarsPanelCodesSwitch.Toggled += LcarsPanelCodesSwitch_Toggled;

            LcarsCommandDeckSwitch.Toggled -= LcarsCommandDeckSwitch_Toggled;
            LcarsCommandDeckSwitch.IsOn = _settings.LcarsCommandDeckEnabled;
            LcarsCommandDeckSwitch.Toggled += LcarsCommandDeckSwitch_Toggled;

            if (SyncAppIconSwitch != null)
            {
                SyncAppIconSwitch.Toggled -= SyncAppIconSwitch_Toggled;
                SyncAppIconSwitch.IsOn = _settings.SyncAppIconWithSkin;
                SyncAppIconSwitch.Toggled += SyncAppIconSwitch_Toggled;
            }

            var activeSkin = AppUiSkinExtensions.Parse(_settings.UiSkin);
            HighlightSkinButton(SkinLiquidGlassBtn, activeSkin == AppUiSkin.LiquidGlass, Color.FromArgb(0xFF, 0x00, 0xE5, 0xFF));
            HighlightSkinButton(SkinLcarsClassicBtn, activeSkin == AppUiSkin.LcarsClassic, LcarsPalette.Classic.Primary);
            HighlightSkinButton(SkinLcarsPicardBtn, activeSkin == AppUiSkin.LcarsPicard, LcarsPalette.Picard.Primary);

            if (WidgetsHostLifecycleCombo != null)
            {
                var desiredMode = WidgetsHostLifecycleMode.Normalize(_settings.DesktopWidgetsLifecycleMode);
                WidgetsHostLifecycleCombo.SelectionChanged -= WidgetsHostLifecycleCombo_SelectionChanged;
                WidgetsHostLifecycleCombo.SelectedIndex = desiredMode == WidgetsHostLifecycleMode.LinkedToMainApp ? 1 : 0;
                WidgetsHostLifecycleCombo.SelectionChanged += WidgetsHostLifecycleCombo_SelectionChanged;
            }

            if (WidgetsHostRefreshCombo != null)
            {
                int mins = Math.Clamp(_settings.DesktopWidgetsRefreshMinutes, 5, 120);
                WidgetsHostRefreshCombo.SelectionChanged -= WidgetsHostRefreshCombo_SelectionChanged;
                WidgetsHostRefreshCombo.SelectedIndex = mins switch
                {
                    <= 5 => 0,
                    <= 15 => 1,
                    <= 30 => 2,
                    _ => 3
                };
                WidgetsHostRefreshCombo.SelectionChanged += WidgetsHostRefreshCombo_SelectionChanged;
            }
        }
        finally
        {
            _isSyncing = false;
        }
    }

    private static void HighlightSkinButton(Button button, bool selected, Windows.UI.Color accent)
    {
        if (button == null) return;
        button.BorderBrush = selected ? new SolidColorBrush(accent) : new SolidColorBrush(Colors.Transparent);
        button.BorderThickness = new Thickness(selected ? 2 : 1);
    }

    private void SelectSkin_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string tag)
        {
            var skin = AppUiSkinExtensions.Parse(tag);
            SkinManager.ApplySkin(skin, persist: true);
            LcarsSoundEngine.Play(LcarsSoundEffect.Confirm);
            SyncControlsFromState();
        }
    }

    private void LcarsSoundSwitch_Toggled(object sender, RoutedEventArgs e)
    {
        if (_isSyncing || !IsLoaded || _settings == null || LcarsSoundSwitch == null) return;
        _settings.LcarsSoundEffectsEnabled = LcarsSoundSwitch.IsOn;
        SettingsService.Save(_settings);
        if (LcarsSoundSwitch.IsOn)
        {
            LcarsSoundEngine.Play(LcarsSoundEffect.Confirm, forcePreview: true);
        }
    }

    private void LcarsVolumeSlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (_isSyncing || !IsLoaded || _settings == null || LcarsVolumeValueText == null) return;
        double pct = Math.Clamp(e.NewValue, 15.0, 100.0);
        _settings.LcarsSoundVolume = pct / 100.0;
        LcarsVolumeValueText.Text = $"{pct:0}%";
        SettingsService.Save(_settings);
    }

    private void LcarsCategory_Click(object sender, RoutedEventArgs e)
    {
        if (_isSyncing || !IsLoaded || _settings == null) return;
        _settings.LcarsSoundNavEnabled = LcarsNavToggle.IsChecked == true;
        _settings.LcarsSoundActionsEnabled = LcarsActionsToggle.IsChecked == true;
        _settings.LcarsSoundAlertsEnabled = LcarsAlertsToggle.IsChecked == true;
        SettingsService.Save(_settings);
        LcarsSoundEngine.Play(LcarsSoundEffect.Tap, forcePreview: true);
    }

    private void LcarsPanelCodesSwitch_Toggled(object sender, RoutedEventArgs e)
    {
        if (_isSyncing || !IsLoaded || _settings == null || LcarsPanelCodesSwitch == null) return;
        _settings.LcarsPanelCodesEnabled = LcarsPanelCodesSwitch.IsOn;
        SettingsService.Save(_settings);
        LcarsSoundEngine.Play(LcarsSoundEffect.Tap);
    }

    private void LcarsCommandDeckSwitch_Toggled(object sender, RoutedEventArgs e)
    {
        if (_isSyncing || !IsLoaded || _settings == null || LcarsCommandDeckSwitch == null) return;
        _settings.LcarsCommandDeckEnabled = LcarsCommandDeckSwitch.IsOn;
        SettingsService.Save(_settings);
        LcarsSoundEngine.Play(LcarsSoundEffect.Tap);
    }

    private void SyncAppIconSwitch_Toggled(object sender, RoutedEventArgs e)
    {
        if (_isSyncing || !IsLoaded || _settings == null || SyncAppIconSwitch == null) return;
        _settings.SyncAppIconWithSkin = SyncAppIconSwitch.IsOn;
        SettingsService.Save(_settings);
        SkinManager.RefreshAppIcons();
        LcarsSoundEngine.Play(LcarsSoundEffect.Tap);
    }

    private void TestChirpButton_Click(object sender, RoutedEventArgs e)
    {
        LcarsSoundEngine.Play(LcarsSoundEffect.Engage, forcePreview: true);
    }

    private void PreviewCue_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string tag &&
            Enum.TryParse<LcarsSoundEffect>(tag, ignoreCase: true, out var effect))
        {
            LcarsSoundEngine.Play(effect, forcePreview: true);
        }
    }

    private void CloseToTraySwitch_Toggled(object sender, RoutedEventArgs e)
    {
        if (_isSyncing || !IsLoaded || _settings == null || CloseToTraySwitch == null) return;
        _settings.CloseToTray = CloseToTraySwitch.IsOn;
        SettingsService.Save(_settings);
    }

    private void DesktopWidgetsEnabledSwitch_Toggled(object sender, RoutedEventArgs e)
    {
        if (_isSyncing || !IsLoaded || DesktopWidgetsEnabledSwitch == null) return;
        if (DesktopWidgetsEnabledSwitch.IsOn)
        {
            DesktopWidgetManager.Instance.ShowAll();
        }
        else
        {
            DesktopWidgetManager.Instance.HideAll();
        }
        SyncControlsFromState();
    }

    private void DesktopWidgetsLockedSwitch_Toggled(object sender, RoutedEventArgs e)
    {
        if (_isSyncing || !IsLoaded || DesktopWidgetsLockedSwitch == null) return;
        DesktopWidgetManager.Instance.SetAllLocked(DesktopWidgetsLockedSwitch.IsOn);
        SyncControlsFromState();
    }

    private void AddDesktopWidget_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuFlyoutItem item && item.Tag is string tagStr &&
            Enum.TryParse<DesktopWidgetType>(tagStr, ignoreCase: true, out var widgetType))
        {
            var defaultSize = (widgetType == DesktopWidgetType.Bubbles ||
                               widgetType == DesktopWidgetType.Smokes ||
                               widgetType == DesktopWidgetType.Stress ||
                               widgetType == DesktopWidgetType.Readiness ||
                               widgetType == DesktopWidgetType.Cosmos)
                ? DesktopWidgetSize.Small
                : DesktopWidgetSize.Medium;

            DesktopWidgetManager.Instance.AddWidget(widgetType, defaultSize, 100, 100);
            SyncControlsFromState();
        }
    }

    private void RefreshDesktopWidgetsButton_Click(object sender, RoutedEventArgs e)
    {
        DesktopWidgetManager.Instance.RefreshAllWidgets();
    }

    private void ResetDesktopWidgetsButton_Click(object sender, RoutedEventArgs e)
    {
        DesktopWidgetManager.Instance.ResetToDefaults();
        SyncControlsFromState();
        _ = RefreshWidgetsHostDiagnosticsAsync();
    }

    private void SetWidgetsHostButtonsEnabled(bool enabled)
    {
        if (RestartWidgetsHostBtn != null) RestartWidgetsHostBtn.IsEnabled = enabled;
        if (ResyncWidgetsHostBtn != null) ResyncWidgetsHostBtn.IsEnabled = enabled;
        if (RepairWidgetsHostBtn != null) RepairWidgetsHostBtn.IsEnabled = enabled;
    }

    private void ShowWidgetsHostActionStatus(string message)
    {
        if (WidgetsHostActionStatusText == null) return;
        WidgetsHostActionStatusText.Text = message;
        WidgetsHostActionStatusText.Visibility = string.IsNullOrWhiteSpace(message)
            ? Visibility.Collapsed
            : Visibility.Visible;
    }

    private async System.Threading.Tasks.Task RefreshWidgetsHostDiagnosticsAsync()
    {
        try
        {
            var diag = await WidgetsHostIpc.GetDiagnosticsAsync();
            var autoStart = await WidgetsHostAutoStartManager.GetStatusAsync();

            DispatcherQueue?.TryEnqueue(() =>
            {
                if (WidgetsHostStatusBadgeText == null || WidgetsHostMetaText == null || WidgetsHostDbStatusText == null)
                    return;

                if (!diag.IsHostAvailable)
                {
                    WidgetsHostStatusBadgeText.Text = "Unavailable";
                    SetBadgeColors(Color.FromArgb(0x33, 0xEF, 0x44, 0x44), Color.FromArgb(0x88, 0xEF, 0x44, 0x44), Color.FromArgb(0xFF, 0xEF, 0x44, 0x44));
                    WidgetsHostMetaText.Text = $"Host executable not found at {diag.ExpectedExePath}";
                    WidgetsHostDbStatusText.Text = $"Expected DB: {DailyStoragePaths.DatabasePath}";
                }
                else if (!diag.IsHostRunning)
                {
                    WidgetsHostStatusBadgeText.Text = "Stopped";
                    SetBadgeColors(Color.FromArgb(0x28, 0x94, 0xA3, 0xB8), Color.FromArgb(0x66, 0x94, 0xA3, 0xB8), Color.FromArgb(0xFF, 0xCB, 0xD5, 0xE1));
                    WidgetsHostMetaText.Text = $"{(DailyStoragePaths.IsPackaged ? "MSIX Packaged" : "Unpackaged")} · v{DailyStoragePaths.AppVersion} · Not running";
                    WidgetsHostDbStatusText.Text = $"Target DB: {DailyStoragePaths.DatabasePath}";
                }
                else if (diag.HasVersionOrPathMismatch || !diag.IsUnifiedDb)
                {
                    WidgetsHostStatusBadgeText.Text = "Mismatch";
                    SetBadgeColors(Color.FromArgb(0x33, 0xF5, 0x9E, 0x0B), Color.FromArgb(0x99, 0xF5, 0x9E, 0x0B), Color.FromArgb(0xFF, 0xF5, 0x9E, 0x0B));
                    var s = diag.Status;
                    WidgetsHostMetaText.Text = s != null
                        ? $"PID {s.Pid} · v{s.HostVersion} (IPC v{s.ProtocolVersion}) · {(s.IsPackaged ? "Packaged" : "Unpackaged")} · {s.LifecycleMode}"
                        : "Legacy host instance running (click Repair)";
                    WidgetsHostDbStatusText.Text = s != null
                        ? $"Host DB: {s.DbPath} (Expected: {DailyStoragePaths.DatabasePath})"
                        : $"Expected DB: {DailyStoragePaths.DatabasePath}";
                }
                else
                {
                    WidgetsHostStatusBadgeText.Text = "Running";
                    SetBadgeColors(Color.FromArgb(0x33, 0x10, 0xB9, 0x81), Color.FromArgb(0x99, 0x10, 0xB9, 0x81), Color.FromArgb(0xFF, 0x34, 0xD3, 0x99));
                    var s = diag.Status!;
                    WidgetsHostMetaText.Text = $"PID {s.Pid} · v{s.HostVersion} (IPC v{s.ProtocolVersion}) · {(s.IsPackaged ? "MSIX Packaged" : "Unpackaged")} · {s.LifecycleMode} · {s.WidgetCount} widget{(s.WidgetCount == 1 ? "" : "s")} · Refresh {s.RefreshMinutes}m";
                    WidgetsHostDbStatusText.Text = $"Unified DB ✓ · {s.DbPath}";
                }

                if (WidgetsHostWarningText != null)
                {
                    var warnings = new System.Collections.Generic.List<string>();
                    if (!string.IsNullOrWhiteSpace(diag.MismatchReason))
                    {
                        warnings.Add($"Mismatch: {diag.MismatchReason}");
                    }
                    if (diag.LegacySplitBrainFileDetected)
                    {
                        warnings.Add("Legacy unvirtualized %LOCALAPPDATA%\\DailyApp\\Daily.db3 detected (left untouched; DayOne uses the unified MSIX DB above).");
                    }

                    if (warnings.Count > 0)
                    {
                        WidgetsHostWarningText.Text = string.Join("\n", warnings);
                        WidgetsHostWarningText.Visibility = Visibility.Visible;
                    }
                    else
                    {
                        WidgetsHostWarningText.Visibility = Visibility.Collapsed;
                    }
                }

                if (WidgetsHostAutoStartSwitch != null && WidgetsHostAutoStartSubtitle != null)
                {
                    _isSyncing = true;
                    try
                    {
                        WidgetsHostAutoStartSwitch.Toggled -= WidgetsHostAutoStartSwitch_Toggled;
                        WidgetsHostAutoStartSwitch.IsOn = autoStart.IsEnabled;
                        WidgetsHostAutoStartSwitch.IsEnabled = !autoStart.IsDisabledByPolicy;
                        WidgetsHostAutoStartSwitch.Toggled += WidgetsHostAutoStartSwitch_Toggled;
                        WidgetsHostAutoStartSubtitle.Text = $"{autoStart.Mechanism} · {autoStart.DetailText}";
                    }
                    finally
                    {
                        _isSyncing = false;
                    }
                }
            });
        }
        catch { }
    }

    private void SetBadgeColors(Color bg, Color border, Color fg)
    {
        if (WidgetsHostStatusBadge != null)
        {
            WidgetsHostStatusBadge.Background = new SolidColorBrush(bg);
            WidgetsHostStatusBadge.BorderBrush = new SolidColorBrush(border);
        }
        if (WidgetsHostStatusBadgeText != null)
        {
            WidgetsHostStatusBadgeText.Foreground = new SolidColorBrush(fg);
        }
    }

    private async void WidgetsHostLifecycleCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isSyncing || !IsLoaded || WidgetsHostLifecycleCombo?.SelectedItem is not ComboBoxItem item || item.Tag is not string mode)
            return;

        var normalized = WidgetsHostLifecycleMode.Normalize(mode);
        SettingsService.Update(s => s.DesktopWidgetsLifecycleMode = normalized);

        if (WidgetsHostIpc.IsHostRunning())
        {
            SetWidgetsHostButtonsEnabled(false);
            ShowWidgetsHostActionStatus($"Switching lifecycle to {normalized} and restarting host...");
            var ok = await WidgetsHostIpc.RestartHostAsync();
            SetWidgetsHostButtonsEnabled(true);
            ShowWidgetsHostActionStatus(ok
                ? $"Lifecycle switched to {normalized}."
                : "Lifecycle saved, but host restart did not respond.");
        }
        else
        {
            ShowWidgetsHostActionStatus($"Lifecycle set to {normalized}.");
        }

        await RefreshWidgetsHostDiagnosticsAsync();
    }

    private async void WidgetsHostAutoStartSwitch_Toggled(object sender, RoutedEventArgs e)
    {
        if (_isSyncing || !IsLoaded || WidgetsHostAutoStartSwitch == null) return;
        bool desired = WidgetsHostAutoStartSwitch.IsOn;
        var status = await WidgetsHostAutoStartManager.SetEnabledAsync(desired);

        if (WidgetsHostAutoStartSubtitle != null)
        {
            WidgetsHostAutoStartSubtitle.Text = $"{status.Mechanism} · {status.DetailText}";
        }

        if (status.IsEnabled != desired)
        {
            _isSyncing = true;
            try
            {
                WidgetsHostAutoStartSwitch.Toggled -= WidgetsHostAutoStartSwitch_Toggled;
                WidgetsHostAutoStartSwitch.IsOn = status.IsEnabled;
                WidgetsHostAutoStartSwitch.Toggled += WidgetsHostAutoStartSwitch_Toggled;
            }
            finally
            {
                _isSyncing = false;
            }
        }

        ShowWidgetsHostActionStatus(status.DetailText);
    }

    private async void WidgetsHostRefreshCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isSyncing || !IsLoaded || WidgetsHostRefreshCombo?.SelectedItem is not ComboBoxItem item ||
            item.Tag is not string tag || !int.TryParse(tag, out int minutes))
            return;

        SettingsService.Update(s => s.DesktopWidgetsRefreshMinutes = minutes);
        if (WidgetsHostIpc.IsHostRunning())
        {
            await WidgetsHostIpc.SendCommandWithResponseAsync("reload_config", 1500);
        }
        ShowWidgetsHostActionStatus($"Background refresh interval set to {minutes} minutes.");
        await RefreshWidgetsHostDiagnosticsAsync();
    }

    private async void RestartWidgetsHostButton_Click(object sender, RoutedEventArgs e)
    {
        SetWidgetsHostButtonsEnabled(false);
        ShowWidgetsHostActionStatus("Restarting Daily.WidgetsHost...");
        try
        {
            bool ok = await WidgetsHostIpc.RestartHostAsync();
            var diag = await WidgetsHostIpc.GetDiagnosticsAsync();
            ShowWidgetsHostActionStatus(ok && diag.Status != null
                ? $"Host restarted · PID {diag.Status.Pid} · {(diag.IsUnifiedDb ? "Unified DB verified" : "Path mismatch detected")}"
                : "Host restart attempted — check diagnostics above.");
        }
        finally
        {
            SetWidgetsHostButtonsEnabled(true);
            await RefreshWidgetsHostDiagnosticsAsync();
        }
    }

    private async void ResyncWidgetsHostButton_Click(object sender, RoutedEventArgs e)
    {
        SetWidgetsHostButtonsEnabled(false);
        ShowWidgetsHostActionStatus("Resyncing widgets from unified SQLite & settings...");
        try
        {
            SettingsService.Reload();
            if (!WidgetsHostIpc.IsHostRunning() && SettingsService.Load().DesktopWidgetsEnabled)
            {
                await WidgetsHostIpc.EnsureHostRunningAsync();
            }
            var resp = await WidgetsHostIpc.SendCommandWithResponseAsync("reload_config", 2000);
            ShowWidgetsHostActionStatus(resp != null
                ? "Resync complete (skin, layout, and local SQLite data reloaded)."
                : "Host did not respond to resync.");
        }
        finally
        {
            SetWidgetsHostButtonsEnabled(true);
            await RefreshWidgetsHostDiagnosticsAsync();
        }
    }

    private async void RepairWidgetsHostButton_Click(object sender, RoutedEventArgs e)
    {
        SetWidgetsHostButtonsEnabled(false);
        ShowWidgetsHostActionStatus("Repairing host (cleaning orphans, reconciling auto-start, restarting)...");
        try
        {
            var diag = await WidgetsHostIpc.RepairHostAsync();
            ShowWidgetsHostActionStatus(diag.IsHostRunning && diag.IsUnifiedDb
                ? $"Repair complete · PID {diag.Status?.Pid} · Unified DB verified."
                : diag.IsHostRunning
                    ? $"Host running with notice: {diag.MismatchReason ?? "check path"}"
                    : "Repair completed (host is currently stopped).");
        }
        finally
        {
            SetWidgetsHostButtonsEnabled(true);
            await RefreshWidgetsHostDiagnosticsAsync();
        }
    }

    private void ToggleThemeButton_Click(object sender, RoutedEventArgs e)
    {
        if (App.Current.MainWindow is MainWindow mw)
        {
            mw.TitleBarTheme_Click(sender, e);
        }
    }
}
