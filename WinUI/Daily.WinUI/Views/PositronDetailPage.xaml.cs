using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Daily.Models;
using Daily_WinUI.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;

namespace Daily_WinUI.Views;

public sealed partial class PositronDetailPage : Page
{
    private IPositronService? _service;
    private bool _syncingUi;
    private readonly StringBuilder _streamBuffer = new();
    private bool _diffOpen;

    private static readonly string[] DefaultModels =
    {
        "gemini-3-pro", "gemini-2.5-pro", "gemini-2.5-flash", "claude-sonnet-4.5", "gpt-5-codex"
    };

    private static readonly (string Wire, string Label)[] DefaultProviders =
    {
        ("auto", "Auto · Smart"),
        ("antigravity", "Antigravity"),
        ("ollama", "Ollama (Local)"),
        ("claude", "Claude Code"),
        ("codex", "Codex"),
        ("copilot", "Copilot")
    };

    private static readonly (string Wire, string Label)[] DefaultModes =
    {
        ("plan", "Plan Only"),
        ("safe-worktree", "Safe Worktree"),
        ("auto-sandbox", "Auto Sandbox")
    };

    public PositronDetailPage()
    {
        InitializeComponent();
        ProviderComboBox.ItemsSource = DefaultProviders.Select(p => p.Label).ToList();
        ModelComboBox.ItemsSource = DefaultModels;
        ModeComboBox.ItemsSource = DefaultModes.Select(m => m.Label).ToList();
        Loaded += PositronDetailPage_Loaded;
        Unloaded += PositronDetailPage_Unloaded;
    }

    private async void PositronDetailPage_Loaded(object sender, RoutedEventArgs e)
    {
        Daily_WinUI.Services.SkinManager.SkinChanged -= OnSkinChanged;
        Daily_WinUI.Services.SkinManager.SkinChanged += OnSkinChanged;
        ApplyLcarsChrome();

        _service = App.Current?.Services?.GetService<IPositronService>();
        if (_service == null) return;

        _service.StateChanged += OnServiceStateChanged;
        _service.StreamLineReceived += OnStreamLineReceived;

        await _service.EnsureLoadedAsync();
        var staged = _service.ConsumeStagedDraft();
        if (!string.IsNullOrWhiteSpace(staged))
            PromptTextBox.Text = staged;
        ApplyState();
        await _service.RefreshAsync(force: false);
    }

    private void PositronDetailPage_Unloaded(object sender, RoutedEventArgs e)
    {
        Daily_WinUI.Services.SkinManager.SkinChanged -= OnSkinChanged;
        if (_service != null)
        {
            _service.StateChanged -= OnServiceStateChanged;
            _service.StreamLineReceived -= OnStreamLineReceived;
            _service.StopStream();
        }
    }

    private void OnSkinChanged(Daily_WinUI.Services.AppUiSkin _)
    {
        DispatcherQueue?.TryEnqueue(ApplyLcarsChrome);
    }

    private void ApplyLcarsChrome()
    {
        bool isLcars = Daily_WinUI.Services.SkinManager.IsLcars;
        var p = Daily_WinUI.Services.SkinManager.CurrentPalette;
        Daily_WinUI.Services.LcarsHubChromeHelper.StyleRootGrid(RootGrid, isLcars, p);
        Daily_WinUI.Services.LcarsHubChromeHelper.StyleSurfaceBorder(LeftRailBorder, p.Primary, isLcars, p, 16);
        Daily_WinUI.Services.LcarsHubChromeHelper.StyleSurfaceBorder(QuotaStripBorder, p.Secondary, isLcars, p, 16);
        Daily_WinUI.Services.LcarsHubChromeHelper.StyleSurfaceBorder(TranscriptBorder, p.Info, isLcars, p, 16);
        Daily_WinUI.Services.LcarsHubChromeHelper.StyleSurfaceBorder(ComposerBorder, p.Primary, isLcars, p, 16);
        Daily_WinUI.Services.LcarsHubChromeHelper.StyleSurfaceBorder(DiffDrawer, p.Accent, isLcars, p, 16);
        Daily_WinUI.Services.LcarsHubChromeHelper.StyleSurfaceBorder(ApprovalBanner, p.Alert, isLcars, p, 14);
        Daily_WinUI.Services.LcarsHubChromeHelper.StyleHeaderTitle(PositronTitleText, "ENG // POSITRON", "Positron", isLcars, p);
        if (SendButton != null)
        {
            SendButton.Background = isLcars
                ? new Microsoft.UI.Xaml.Media.SolidColorBrush(p.Primary)
                : new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(0xFF, 0x81, 0x8C, 0xF8));
            SendButton.Foreground = isLcars
                ? new Microsoft.UI.Xaml.Media.SolidColorBrush(p.TextOnBar)
                : new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.White);
            SendButton.Content = isLcars ? "DISPATCH" : "Send";
            if (isLcars && Daily_WinUI.Services.LcarsHubChromeHelper.TryGetLcarsFont() is { } lf)
                SendButton.FontFamily = lf;
        }
        if (ApproveButton != null)
        {
            ApproveButton.Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(isLcars ? p.Info : Windows.UI.Color.FromArgb(0xFF, 0x34, 0xD3, 0x99));
            ApproveButton.Foreground = new Microsoft.UI.Xaml.Media.SolidColorBrush(isLcars ? p.TextOnBar : Microsoft.UI.Colors.Black);
            ApproveButton.Content = isLcars ? "APPROVE" : "Approve";
        }
        if (DenyButton != null)
        {
            DenyButton.Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(isLcars ? p.Alert : Windows.UI.Color.FromArgb(0x33, 0xF8, 0x71, 0x71));
            DenyButton.Foreground = new Microsoft.UI.Xaml.Media.SolidColorBrush(isLcars ? p.TextOnBar : Windows.UI.Color.FromArgb(0xFF, 0xF8, 0x71, 0x71));
            DenyButton.Content = isLcars ? "DENY" : "Deny";
        }
        if (PositronIconGlyph != null)
        {
            PositronIconGlyph.Foreground = isLcars
                ? new Microsoft.UI.Xaml.Media.SolidColorBrush(p.Primary)
                : new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(0xFF, 0x81, 0x8C, 0xF8));
        }
    }

    private void OnServiceStateChanged(object? sender, EventArgs e)
    {
        DispatcherQueue?.TryEnqueue(ApplyState);
    }

    private void OnStreamLineReceived(object? sender, string line)
    {
        DispatcherQueue?.TryEnqueue(() =>
        {
            _streamBuffer.AppendLine(line);
            if (_streamBuffer.Length > 8000)
                _streamBuffer.Remove(0, _streamBuffer.Length - 6000);
            StreamLogBorder.Visibility = Visibility.Visible;
            StreamLogText.Text = _streamBuffer.ToString();
        });
    }

    private void ApplyState()
    {
        if (_service == null) return;
        _syncingUi = true;
        try
        {
            // Nodes
            var nodes = _service.Nodes;
            NodeComboBox.ItemsSource = nodes.Select(n => $"{n.DisplayName} ({(n.IsOnline ? "online" : "offline")})").ToList();
            var nodeIdx = nodes.ToList().FindIndex(n => n.DeviceKey == _service.SelectedNodeKey);
            if (nodeIdx >= 0) NodeComboBox.SelectedIndex = nodeIdx;

            // Projects
            var projects = _service.Projects;
            ProjectComboBox.ItemsSource = projects.Select(p => p.Label).ToList();
            var projIdx = projects.ToList().FindIndex(p => p.Slug == _service.SelectedProjectSlug);
            if (projIdx >= 0) ProjectComboBox.SelectedIndex = projIdx;

            // Provider / Model / Mode
            var pIdx = Array.FindIndex(DefaultProviders, p => p.Wire == _service.SelectedProvider);
            ProviderComboBox.SelectedIndex = pIdx >= 0 ? pIdx : 1;
            var dynModels = _service.GetModelsForSelectedProvider().ToList();
            ModelComboBox.ItemsSource = dynModels.Select(m => string.IsNullOrEmpty(m) ? "Smart Router (Auto)" : m).ToList();
            var mIdx = dynModels.IndexOf(_service.SelectedModel);
            ModelComboBox.SelectedIndex = mIdx >= 0 ? mIdx : 0;
            var modeIdx = Array.FindIndex(DefaultModes, m => m.Wire == _service.SelectedMode);
            ModeComboBox.SelectedIndex = modeIdx >= 0 ? modeIdx : 1;

            // Missions
            var missions = _service.Missions;
            MissionsListView.ItemsSource = missions;
            var active = missions.FirstOrDefault(m => m.Id == _service.SelectedMissionId) ?? missions.FirstOrDefault();
            if (active != null && MissionsListView.SelectedItem != active)
                MissionsListView.SelectedItem = active;

            // Quotas
            var q = _service.Quotas;
            QuotaG5Text.Text = q?.GeminiFiveHourPct != null ? $"{q.GeminiFiveHourPct}%" : "—";
            QuotaG5Bar.Value = q?.GeminiFiveHourPct ?? 0;
            QuotaGwText.Text = q?.GeminiWeeklyPct != null ? $"{q.GeminiWeeklyPct}%" : "—";
            QuotaGwBar.Value = q?.GeminiWeeklyPct ?? 0;
            Quota3pText.Text = q?.ThirdPartyFiveHourPct != null ? $"{q.ThirdPartyFiveHourPct}%" : "—";
            Quota3pBar.Value = q?.ThirdPartyFiveHourPct ?? 0;
            TransportBadgeText.Text = _service.LanConnected ? "LAN Fast Lane" : "Orbit Cloud";
            StartLocalDaemonButton.Visibility = (!_service.LanConnected && _service.CanStartLocalDaemon)
                ? Visibility.Visible : Visibility.Collapsed;

            // Banners
            if (!string.IsNullOrWhiteSpace(_service.LastError))
            {
                BannerInfoBar.Severity = InfoBarSeverity.Error;
                BannerInfoBar.Message = _service.LastError;
                BannerInfoBar.IsOpen = true;
            }
            else if (!string.IsNullOrWhiteSpace(_service.LastNotice))
            {
                BannerInfoBar.Severity = InfoBarSeverity.Success;
                BannerInfoBar.Message = _service.LastNotice;
                BannerInfoBar.IsOpen = true;
            }
            else
            {
                BannerInfoBar.IsOpen = false;
            }

            // Approval card
            var pending = missions.FirstOrDefault(m => m.IsWaitingApproval);
            if (pending?.PendingApproval != null)
            {
                ApprovalBanner.Visibility = Visibility.Visible;
                ApprovalTitleText.Text = pending.PendingApproval.Title;
                ApprovalCommandText.Text = pending.PendingApproval.CommandPreview ?? pending.DisplayTitle;
                ApprovalBanner.Tag = pending;
            }
            else
            {
                ApprovalBanner.Visibility = Visibility.Collapsed;
                ApprovalBanner.Tag = null;
            }

            // Active Mission
            var veiled = SettingsService.Load().IsLoreenVeilActiveForNotes;
            if (active != null)
            {
                ActiveTitleText.Text = veiled ? "Hidden Mission" : active.DisplayTitle;
                ActiveMetaText.Text = $"{(veiled ? "repo" : active.ProjectSlug)} · {active.Provider} · {active.Model ?? "default"} · {active.Mode} · {active.Status}";
                ActiveSummaryText.Text = !string.IsNullOrWhiteSpace(active.SummaryMarkdown)
                    ? active.SummaryMarkdown
                    : active.ErrorMessage ?? active.PromptText;
                HandoffButton.Visibility = _service.LanConnected ? Visibility.Visible : Visibility.Collapsed;
                CancelMissionButton.Visibility = active.IsActive ? Visibility.Visible : Visibility.Collapsed;
            }
            else
            {
                ActiveTitleText.Text = "Select or start a mission";
                ActiveMetaText.Text = "Minimalist Agentic Coding Studio";
                ActiveSummaryText.Text = string.Empty;
                HandoffButton.Visibility = Visibility.Collapsed;
                CancelMissionButton.Visibility = Visibility.Collapsed;
            }

            // Diff drawer
            if (_service.ActiveDiff != null)
            {
                DiffTextBlock.Text = string.IsNullOrWhiteSpace(_service.ActiveDiff.UnifiedDiff)
                    ? "No changes in worktree."
                    : _service.ActiveDiff.UnifiedDiff;
            }
            SendButton.IsEnabled = !_service.IsDispatching;
        }
        finally
        {
            _syncingUi = false;
        }
    }

    private void NodeComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncingUi || _service == null || NodeComboBox.SelectedIndex < 0) return;
        var nodes = _service.Nodes;
        if (NodeComboBox.SelectedIndex < nodes.Count)
            _service.SelectedNodeKey = nodes[NodeComboBox.SelectedIndex].DeviceKey;
    }

    private void ProjectComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncingUi || _service == null || ProjectComboBox.SelectedIndex < 0) return;
        var projects = _service.Projects;
        if (ProjectComboBox.SelectedIndex < projects.Count)
            _service.SelectedProjectSlug = projects[ProjectComboBox.SelectedIndex].Slug;
    }

    private void ProviderComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncingUi || _service == null || ProviderComboBox.SelectedIndex < 0) return;
        _service.SelectedProvider = DefaultProviders[ProviderComboBox.SelectedIndex].Wire;
    }

    private void ModelComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncingUi || _service == null || ModelComboBox.SelectedIndex < 0) return;
        var dynModels = _service.GetModelsForSelectedProvider();
        if (ModelComboBox.SelectedIndex < dynModels.Count)
            _service.SelectedModel = dynModels[ModelComboBox.SelectedIndex];
    }

    private async void HandoffMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (_service?.SelectedMissionId == null) return;
        if (sender is MenuFlyoutItem item && item.Tag is string target && !string.IsNullOrWhiteSpace(target))
            await _service.HandoffMissionAsync(_service.SelectedMissionId, target);
    }

    private void ModeComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncingUi || _service == null || ModeComboBox.SelectedIndex < 0) return;
        _service.SelectedMode = DefaultModes[ModeComboBox.SelectedIndex].Wire;
    }

    private void MissionsListView_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncingUi || _service == null) return;
        if (MissionsListView.SelectedItem is PositronMissionRecord m)
        {
            _streamBuffer.Clear();
            StreamLogText.Text = string.Empty;
            StreamLogBorder.Visibility = Visibility.Collapsed;
            _service.SelectedMissionId = m.Id;
        }
    }

    private async void SendButton_Click(object sender, RoutedEventArgs e)
    {
        if (_service == null) return;
        var text = PromptTextBox.Text.Trim();
        if (string.IsNullOrEmpty(text)) return;
        if (await _service.DispatchMissionAsync(text))
            PromptTextBox.Text = string.Empty;
    }

    private void PromptTextBox_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter &&
            Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control)
                .HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down))
        {
            e.Handled = true;
            SendButton_Click(sender, e);
        }
    }

    private async void RefreshButton_Click(object sender, RoutedEventArgs e)
    {
        if (_service != null) await _service.RefreshAsync(force: true);
    }

    private async void RefreshQuotaButton_Click(object sender, RoutedEventArgs e)
    {
        if (_service != null) await _service.RefreshQuotasAsync(force: true);
    }

    private void BannerInfoBar_Closed(InfoBar sender, InfoBarClosedEventArgs args)
    {
        _service?.ClearBanner();
    }

    private async void ApproveButton_Click(object sender, RoutedEventArgs e)
    {
        if (_service != null && ApprovalBanner.Tag is PositronMissionRecord m)
            await _service.SubmitApprovalAsync(m, approved: true);
    }

    private async void DenyButton_Click(object sender, RoutedEventArgs e)
    {
        if (_service != null && ApprovalBanner.Tag is PositronMissionRecord m)
            await _service.SubmitApprovalAsync(m, approved: false);
    }

    private async void CancelMissionButton_Click(object sender, RoutedEventArgs e)
    {
        if (_service != null && MissionsListView.SelectedItem is PositronMissionRecord m)
            await _service.CancelMissionAsync(m);
    }

    private async void ToggleDiffButton_Click(object sender, RoutedEventArgs e)
    {
        _diffOpen = !_diffOpen;
        DiffColumn.Width = _diffOpen ? new GridLength(360) : new GridLength(0);
        DiffDrawer.Visibility = _diffOpen ? Visibility.Visible : Visibility.Collapsed;
        if (_diffOpen && _service?.SelectedMissionId != null)
            await _service.LoadDiffAsync(_service.SelectedMissionId);
    }

    private void CloseDiffButton_Click(object sender, RoutedEventArgs e)
    {
        _diffOpen = false;
        DiffColumn.Width = new GridLength(0);
        DiffDrawer.Visibility = Visibility.Collapsed;
    }

    private async void MergeButton_Click(object sender, RoutedEventArgs e)
    {
        if (_service?.SelectedMissionId != null)
            await _service.MergeWorktreeAsync(_service.SelectedMissionId);
    }

    private async void DiscardButton_Click(object sender, RoutedEventArgs e)
    {
        if (_service?.SelectedMissionId != null)
            await _service.DiscardWorktreeAsync(_service.SelectedMissionId);
    }

    private async void StartLocalDaemonButton_Click(object sender, RoutedEventArgs e)
    {
        if (_service != null) await _service.TryStartLocalDaemonAsync();
    }

    private async void PairButton_Click(object sender, RoutedEventArgs e)
    {
        if (_service == null) return;
        var s = SettingsService.Load();
        var urlBox = new TextBox { Header = "Daemon URL", Text = s.PositronDaemonUrl ?? "http://127.0.0.1:19850" };
        var tokenBox = new TextBox { Header = "Bearer Token", Text = s.PositronDaemonToken ?? string.Empty };
        var stack = new StackPanel { Spacing = 10, Children = { urlBox, tokenBox } };

        var dialog = new ContentDialog
        {
            Title = "Pair Positron Daemon",
            Content = stack,
            PrimaryButtonText = "Save & Test",
            CloseButtonText = "Cancel",
            XamlRoot = XamlRoot
        };
        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
        {
            await _service.TestAndSaveDaemonAsync(urlBox.Text, tokenBox.Text);
        }
    }

    private async void AddProjectButton_Click(object sender, RoutedEventArgs e)
    {
        if (_service == null) return;
        var nameBox = new TextBox { Header = "New project name (creates git repo)" };
        var pathBox = new TextBox { Header = "Or existing folder path on host" };
        var stack = new StackPanel { Spacing = 10, Children = { nameBox, pathBox } };
        var dialog = new ContentDialog
        {
            Title = "Add / Create Project",
            Content = stack,
            PrimaryButtonText = "Add",
            CloseButtonText = "Cancel",
            XamlRoot = XamlRoot
        };
        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
        {
            if (!string.IsNullOrWhiteSpace(nameBox.Text))
                await _service.CreateProjectAsync(nameBox.Text);
            else if (!string.IsNullOrWhiteSpace(pathBox.Text))
                await _service.AddProjectAsync(pathBox.Text);
        }
    }
}
