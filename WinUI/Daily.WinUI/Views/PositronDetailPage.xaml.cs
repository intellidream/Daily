using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Daily.Models;
using Daily_WinUI.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.System;
using Windows.UI;

namespace Daily_WinUI.Views;

public sealed partial class PositronDetailPage : Page
{
    private IPositronService? _service;
    private bool _syncingUi;
    private readonly StringBuilder _streamBuffer = new();
    private bool _diffOpen;
    private bool _isCreatingNew = true;
    private bool _isVeilPeeking;
    private int _missionFilter; // 0 = All, 1 = Active, 2 = Approval
    private int _drawerTab;     // 0 = Diff & Git, 1 = Engines

    private static readonly string[] DefaultModels =
    {
        "gemini-4-neon-high", "gemini-4-carbon-high", "gemini-4-hydrogen-low", "gemini-3-pro", "claude-sonnet-4.5"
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
        {
            PromptTextBox.Text = staged;
            _isCreatingNew = true;
        }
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

        var accentBrush = isLcars
            ? new SolidColorBrush(p.Primary)
            : new SolidColorBrush(Color.FromArgb(0xFF, 0x81, 0x8C, 0xF8));
        var accentFg = isLcars
            ? new SolidColorBrush(p.TextOnBar)
            : new SolidColorBrush(Colors.White);

        if (SendButton != null)
        {
            SendButton.Background = accentBrush;
            SendButton.Foreground = accentFg;
            SendButton.Content = isLcars ? (_isCreatingNew ? "LAUNCH" : "SEND") : (_isCreatingNew ? "Launch" : "Send");
            if (isLcars && Daily_WinUI.Services.LcarsHubChromeHelper.TryGetLcarsFont() is { } lf)
                SendButton.FontFamily = lf;
        }
        if (NewMissionButton != null)
        {
            NewMissionButton.Background = accentBrush;
            NewMissionButton.Foreground = accentFg;
        }
        if (ApproveButton != null)
        {
            ApproveButton.Background = new SolidColorBrush(isLcars ? p.Info : Color.FromArgb(0xFF, 0x34, 0xD3, 0x99));
            ApproveButton.Foreground = new SolidColorBrush(isLcars ? p.TextOnBar : Colors.Black);
            ApproveButton.Content = isLcars ? "APPROVE" : "Approve";
        }
        if (AllowSessionButton != null)
        {
            AllowSessionButton.Background = new SolidColorBrush(isLcars ? p.Secondary : Color.FromArgb(0x28, 0xFF, 0xFF, 0xFF));
            AllowSessionButton.Foreground = new SolidColorBrush(isLcars ? p.TextOnBar : Colors.White);
            AllowSessionButton.Content = isLcars ? "ALLOW SESSION" : "Allow Session";
        }
        if (DenyButton != null)
        {
            DenyButton.Background = new SolidColorBrush(isLcars ? p.Alert : Color.FromArgb(0x33, 0xF8, 0x71, 0x71));
            DenyButton.Foreground = new SolidColorBrush(isLcars ? p.TextOnBar : Color.FromArgb(0xFF, 0xF8, 0x71, 0x71));
            DenyButton.Content = isLcars ? "DENY" : "Deny";
        }
        if (PositronIconGlyph != null)
        {
            PositronIconGlyph.Foreground = accentBrush;
        }
        UpdateFilterButtonStyles(isLcars, p);
        UpdateDrawerTabStyles(isLcars, p);
    }

    private void UpdateFilterButtonStyles(bool isLcars, LcarsPalette p)
    {
        var activeBg = new SolidColorBrush(isLcars ? p.Primary : Color.FromArgb(0xFF, 0x81, 0x8C, 0xF8));
        var activeFg = new SolidColorBrush(isLcars ? p.TextOnBar : Colors.White);
        var idleBg = new SolidColorBrush(Color.FromArgb(0x16, 0xFF, 0xFF, 0xFF));
        var idleFg = new SolidColorBrush(Color.FromArgb(0xC0, 0xFF, 0xFF, 0xFF));

        var buttons = new[] { FilterAllButton, FilterActiveButton, FilterApprovalButton };
        for (int i = 0; i < buttons.Length; i++)
        {
            if (buttons[i] == null) continue;
            bool sel = _missionFilter == i;
            buttons[i].Background = sel ? activeBg : idleBg;
            buttons[i].Foreground = sel ? activeFg : idleFg;
        }
    }

    private void UpdateDrawerTabStyles(bool isLcars, LcarsPalette p)
    {
        var activeBg = new SolidColorBrush(isLcars ? p.Primary : Color.FromArgb(0xFF, 0x81, 0x8C, 0xF8));
        var activeFg = new SolidColorBrush(isLcars ? p.TextOnBar : Colors.White);
        var idleBg = new SolidColorBrush(Color.FromArgb(0x16, 0xFF, 0xFF, 0xFF));
        var idleFg = new SolidColorBrush(Color.FromArgb(0xC0, 0xFF, 0xFF, 0xFF));

        if (DrawerDiffTabButton != null)
        {
            DrawerDiffTabButton.Background = _drawerTab == 0 ? activeBg : idleBg;
            DrawerDiffTabButton.Foreground = _drawerTab == 0 ? activeFg : idleFg;
        }
        if (DrawerEnginesTabButton != null)
        {
            DrawerEnginesTabButton.Background = _drawerTab == 1 ? activeBg : idleBg;
            DrawerEnginesTabButton.Foreground = _drawerTab == 1 ? activeFg : idleFg;
        }
        if (DiffTabScroll != null) DiffTabScroll.Visibility = _drawerTab == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (DiffActionsRow != null) DiffActionsRow.Visibility = _drawerTab == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (EnginesTabScroll != null) EnginesTabScroll.Visibility = _drawerTab == 1 ? Visibility.Visible : Visibility.Collapsed;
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
            bool isLcars = SkinManager.IsLcars;
            var p = SkinManager.CurrentPalette;
            var settings = SettingsService.Load();
            bool veilSetting = settings.IsLoreenVeilActiveForNotes;
            bool veiled = veilSetting && !_isVeilPeeking;
            VeilPeekButton.Visibility = veilSetting ? Visibility.Visible : Visibility.Collapsed;
            VeilPeekIcon.Glyph = _isVeilPeeking ? "\uE7B3" : "\uED1A";

            // Nodes
            var nodes = _service.Nodes;
            NodeComboBox.ItemsSource = nodes.Select(n => $"{n.DisplayName} ({(n.IsOnline ? "online" : "offline")})").ToList();
            var nodeIdx = nodes.ToList().FindIndex(n => n.DeviceKey == _service.SelectedNodeKey);
            if (nodeIdx >= 0) NodeComboBox.SelectedIndex = nodeIdx;

            // Projects
            var projects = _service.Projects;
            ProjectComboBox.ItemsSource = projects.Select(pr => pr.Label).ToList();
            var projIdx = projects.ToList().FindIndex(pr => pr.Slug == _service.SelectedProjectSlug);
            if (projIdx >= 0) ProjectComboBox.SelectedIndex = projIdx;

            // Provider / Model / Mode / Worktree
            var pIdx = Array.FindIndex(DefaultProviders, pr => pr.Wire == _service.SelectedProvider);
            ProviderComboBox.SelectedIndex = pIdx >= 0 ? pIdx : 1;
            var dynModels = _service.GetModelsForSelectedProvider().ToList();
            ModelComboBox.ItemsSource = dynModels.Select(m => string.IsNullOrEmpty(m) ? "Smart Router (Auto)" : m).ToList();
            var mIdx = dynModels.IndexOf(_service.SelectedModel);
            ModelComboBox.SelectedIndex = mIdx >= 0 ? mIdx : 0;
            var modeIdx = Array.FindIndex(DefaultModes, m => m.Wire == _service.SelectedMode);
            ModeComboBox.SelectedIndex = modeIdx >= 0 ? modeIdx : 1;
            WorktreeCheckBox.IsChecked = _service.UseWorktree;
            WorktreeCheckBox.Visibility = _service.SelectedMode == "plan" ? Visibility.Collapsed : Visibility.Visible;

            // Missions + Filter
            var allMissions = _service.Missions;
            var approvalCount = allMissions.Count(m => m.IsWaitingApproval);
            var activeCount = allMissions.Count(m => m.IsActive);
            FilterAllButton.Content = $"All ({allMissions.Count})";
            FilterActiveButton.Content = activeCount > 0 ? $"Active ({activeCount})" : "Active";
            FilterApprovalButton.Content = approvalCount > 0 ? $"Approval ({approvalCount})" : "Approval";
            UpdateFilterButtonStyles(isLcars, p);

            var filtered = _missionFilter switch
            {
                1 => allMissions.Where(m => m.IsActive).ToList(),
                2 => allMissions.Where(m => m.IsWaitingApproval).ToList(),
                _ => allMissions.ToList()
            };
            MissionsListView.ItemsSource = filtered;

            var active = !_isCreatingNew
                ? (allMissions.FirstOrDefault(m => m.Id == _service.SelectedMissionId) ?? null)
                : null;
            if (active != null && MissionsListView.SelectedItem != active && filtered.Contains(active))
                MissionsListView.SelectedItem = active;
            else if (_isCreatingNew)
                MissionsListView.SelectedItem = null;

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
            var pending = allMissions.FirstOrDefault(m => m.IsWaitingApproval);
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

            // Active Mission vs Empty Canvas
            bool canFollowUp = _service.LanConnected && active != null;
            if (active != null)
            {
                EmptyCanvasPanel.Visibility = Visibility.Collapsed;
                ActiveTitleText.Text = veiled ? "Hidden Mission" : active.DisplayTitle;
                ActiveMetaText.Text = $"{(veiled ? "repo" : active.ProjectSlug)} · {active.Provider} · {active.Model ?? "default"} · {active.Mode} · {active.Status}";
                HandoffButton.Visibility = _service.LanConnected ? Visibility.Visible : Visibility.Collapsed;
                CancelMissionButton.Visibility = active.IsActive ? Visibility.Visible : Visibility.Collapsed;

                if (active.Turns != null && active.Turns.Count > 0)
                {
                    TurnsPanel.Visibility = Visibility.Visible;
                    ActiveSummaryText.Visibility = Visibility.Collapsed;
                    TurnsPanel.Children.Clear();
                    foreach (var turn in active.Turns)
                    {
                        var userBorder = new Border
                        {
                            Background = new SolidColorBrush(Color.FromArgb(0x2E, 0x81, 0x8C, 0xF8)),
                            CornerRadius = new CornerRadius(10),
                            Padding = new Thickness(10, 7, 10, 7),
                            Child = new TextBlock
                            {
                                Text = turn.Prompt,
                                TextWrapping = TextWrapping.Wrap,
                                FontSize = 12.5,
                                IsTextSelectionEnabled = true
                            }
                        };
                        TurnsPanel.Children.Add(userBorder);
                        if (!string.IsNullOrWhiteSpace(turn.Response))
                        {
                            TurnsPanel.Children.Add(new Border
                            {
                                Background = new SolidColorBrush(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF)),
                                CornerRadius = new CornerRadius(10),
                                Padding = new Thickness(10, 8, 10, 8),
                                Child = new TextBlock
                                {
                                    Text = turn.Response,
                                    TextWrapping = TextWrapping.Wrap,
                                    FontSize = 12.5,
                                    LineHeight = 19,
                                    IsTextSelectionEnabled = true
                                }
                            });
                        }
                        if (!string.IsNullOrWhiteSpace(turn.Error))
                        {
                            TurnsPanel.Children.Add(new TextBlock
                            {
                                Text = $"Error: {turn.Error}",
                                Foreground = new SolidColorBrush(Color.FromArgb(0xFF, 0xF8, 0x71, 0x71)),
                                FontSize = 11.5,
                                TextWrapping = TextWrapping.Wrap
                            });
                        }
                    }
                }
                else
                {
                    TurnsPanel.Visibility = Visibility.Collapsed;
                    ActiveSummaryText.Visibility = Visibility.Visible;
                    ActiveSummaryText.Text = !string.IsNullOrWhiteSpace(active.SummaryMarkdown)
                        ? active.SummaryMarkdown
                        : active.ErrorMessage ?? active.PromptText;
                }

                ComposerModeLabel.Text = canFollowUp ? $"Follow-Up on {(veiled ? "Mission" : active.ProjectSlug)}" : "New Mission";
                SwitchToNewButton.Visibility = canFollowUp ? Visibility.Visible : Visibility.Collapsed;
                PromptTextBox.PlaceholderText = canFollowUp ? "Send a follow-up prompt…" : "Describe a new coding task…";
                SendButton.Content = isLcars ? (canFollowUp ? "SEND" : "LAUNCH") : (canFollowUp ? "Send" : "Launch");
            }
            else
            {
                EmptyCanvasPanel.Visibility = Visibility.Visible;
                TurnsPanel.Visibility = Visibility.Collapsed;
                ActiveSummaryText.Visibility = Visibility.Collapsed;
                ActiveTitleText.Text = "Positron Mission Control";
                ActiveMetaText.Text = "Isolated Git worktrees · Live streaming · Zero Supabase egress";
                HandoffButton.Visibility = Visibility.Collapsed;
                CancelMissionButton.Visibility = Visibility.Collapsed;
                ComposerModeLabel.Text = "New Mission";
                SwitchToNewButton.Visibility = Visibility.Collapsed;
                PromptTextBox.PlaceholderText = "Describe your coding task…";
                SendButton.Content = isLcars ? "LAUNCH" : "Launch";
            }

            // Diff Drawer
            var diff = _service.ActiveDiff;
            DiffBranchText.Text = !string.IsNullOrWhiteSpace(diff?.Branch)
                ? diff.Branch!
                : (!string.IsNullOrWhiteSpace(active?.WorktreeBranch) ? active.WorktreeBranch! : "Worktree Diff");
            FilesChangedPanel.Children.Clear();
            var files = diff?.FilesChanged ?? active?.FilesChanged ?? new List<PositronFileChange>();
            foreach (var fc in files)
            {
                var row = new Grid { ColumnSpacing = 6 };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var pathTxt = new TextBlock
                {
                    Text = fc.Path,
                    FontFamily = new FontFamily("Consolas"),
                    FontSize = 10.5,
                    TextTrimming = TextTrimming.CharacterEllipsis
                };
                var statTxt = new TextBlock
                {
                    Text = $"+{fc.Additions} -{fc.Deletions}",
                    FontFamily = new FontFamily("Consolas"),
                    FontSize = 10,
                    Foreground = new SolidColorBrush(Color.FromArgb(0xFF, 0x34, 0xD3, 0x99))
                };
                Grid.SetColumn(statTxt, 1);
                row.Children.Add(pathTxt);
                row.Children.Add(statTxt);
                FilesChangedPanel.Children.Add(row);
            }
            DiffTextBlock.Text = !string.IsNullOrWhiteSpace(diff?.UnifiedDiff)
                ? diff.UnifiedDiff
                : "No changes in worktree.";

            // Engines Tab
            EnginesListPanel.Children.Clear();
            foreach (var prov in _service.Providers)
            {
                var dot = new Border
                {
                    Width = 8,
                    Height = 8,
                    CornerRadius = new CornerRadius(4),
                    Background = new SolidColorBrush(prov.Available
                        ? Color.FromArgb(0xFF, 0x34, 0xD3, 0x99)
                        : Color.FromArgb(0x60, 0xFF, 0xFF, 0xFF)),
                    VerticalAlignment = VerticalAlignment.Center
                };
                var row = new Grid { ColumnSpacing = 8 };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var nameTxt = new TextBlock { Text = prov.Name, FontSize = 12, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold };
                var verTxt = new TextBlock
                {
                    Text = prov.Available ? (prov.Version ?? "Ready") : "Not installed",
                    FontSize = 10.5,
                    Opacity = 0.6
                };
                Grid.SetColumn(nameTxt, 1);
                Grid.SetColumn(verTxt, 2);
                row.Children.Add(dot);
                row.Children.Add(nameTxt);
                row.Children.Add(verTxt);
                EnginesListPanel.Children.Add(new Border
                {
                    Background = new SolidColorBrush(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF)),
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(10, 7, 10, 7),
                    Child = row
                });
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

    private void WorktreeCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        if (_syncingUi || _service == null) return;
        _service.UseWorktree = WorktreeCheckBox.IsChecked == true;
    }

    private void NewMissionButton_Click(object sender, RoutedEventArgs e)
    {
        _isCreatingNew = true;
        _streamBuffer.Clear();
        StreamLogText.Text = string.Empty;
        StreamLogBorder.Visibility = Visibility.Collapsed;
        _service?.StopStream();
        ApplyState();
        PromptTextBox.Focus(FocusState.Programmatic);
    }

    private void MissionFilterButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string tag && int.TryParse(tag, out var parsed))
        {
            _missionFilter = parsed;
            ApplyState();
        }
    }

    private void VeilPeekButton_Click(object sender, RoutedEventArgs e)
    {
        _isVeilPeeking = !_isVeilPeeking;
        ApplyState();
    }

    private void QuickSuggestion_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string prompt)
        {
            PromptTextBox.Text = prompt;
            if (btn.Content?.ToString()?.Contains("Plan") == true && _service != null)
                _service.SelectedMode = "plan";
            PromptTextBox.Focus(FocusState.Programmatic);
        }
    }

    private void DrawerDiffTabButton_Click(object sender, RoutedEventArgs e)
    {
        _drawerTab = 0;
        UpdateDrawerTabStyles(SkinManager.IsLcars, SkinManager.CurrentPalette);
    }

    private void DrawerEnginesTabButton_Click(object sender, RoutedEventArgs e)
    {
        _drawerTab = 1;
        UpdateDrawerTabStyles(SkinManager.IsLcars, SkinManager.CurrentPalette);
    }

    private async void RefreshDiffButton_Click(object sender, RoutedEventArgs e)
    {
        if (_service?.SelectedMissionId != null)
            await _service.LoadDiffAsync(_service.SelectedMissionId);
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
            _isCreatingNew = false;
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

        bool ok;
        if (!_isCreatingNew && _service.LanConnected && !string.IsNullOrEmpty(_service.SelectedMissionId))
        {
            ok = await _service.SendFollowUpAsync(_service.SelectedMissionId, text);
        }
        else
        {
            ok = await _service.DispatchMissionAsync(text);
            if (ok) _isCreatingNew = false;
        }
        if (ok) PromptTextBox.Text = string.Empty;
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
            await _service.SubmitApprovalAsync(m, "allow");
    }

    private async void AllowSessionButton_Click(object sender, RoutedEventArgs e)
    {
        if (_service != null && ApprovalBanner.Tag is PositronMissionRecord m)
            await _service.SubmitApprovalAsync(m, "allow_session");
    }

    private async void DenyButton_Click(object sender, RoutedEventArgs e)
    {
        if (_service != null && ApprovalBanner.Tag is PositronMissionRecord m)
            await _service.SubmitApprovalAsync(m, "deny");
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
        if (_diffOpen && _drawerTab == 0 && _service?.SelectedMissionId != null)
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
