using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Daily.Linux.Controls;
using Daily.Linux.Services;
using Daily.Models;
using Microsoft.Extensions.DependencyInjection;

namespace Daily.Linux.Views;

/// <summary>
/// Polished Positron Command Center (OAP/1) with visual Quota Bars, Mission filter pills,
/// Setup &amp; Daemon Modal, and syntax-colored unified git diff viewer.
/// </summary>
public partial class PositronView : UserControl
{
    private readonly LinuxPositronService _positron;
    private PositronMissionRecord? _selectedMission;
    private string _missionFilter = "all"; // "all" | "active" | "approval" | "done"
    private bool _showingDiff;
    private bool _loaded;
    private bool? _isCompact;
    private DispatcherTimer? _toastTimer;

    public event Action? NavigateBackRequested;

    public PositronView()
    {
        InitializeComponent();
        _positron = App.Services.GetRequiredService<LinuxPositronService>();
        _positron.StateChanged += () => Dispatcher.UIThread.Post(RenderState);
        _positron.StreamLineReceived += line => Dispatcher.UIThread.Post(() =>
        {
            OutputTextBox.Text = (OutputTextBox.Text ?? "") + "\n" + line;
            StreamScroll.ScrollToEnd();
        });
        _positron.StreamDeltaReceived += delta => Dispatcher.UIThread.Post(() =>
        {
            OutputTextBox.Text = (OutputTextBox.Text ?? "") + delta;
            StreamScroll.ScrollToEnd();
        });
        _positron.DiffUpdatedReceived += missionId => Dispatcher.UIThread.Post(async () =>
        {
            if (_showingDiff && _selectedMission?.Id == missionId)
            {
                var diff = await _positron.LoadDiffAsync(missionId);
                RenderSyntaxColoredDiff(diff?.UnifiedDiff ?? "");
            }
        });

        BackBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.ChevronLeft, 14, Brushes.White, 2.2);
        HeaderIconHost.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Positron, 20, new SolidColorBrush(Color.Parse("#38BDF8")), 1.9);
        RefreshBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Refresh, 13.5, new SolidColorBrush(Color.Parse("#C8D8EA")), 1.9);
        UpdateOutputModeButtons();
        RenderMissionFilters();
        RenderQuotaBars();
        SizeChanged += (_, e) => ApplyResponsiveLayout(e.NewSize.Width);
    }

    private void ApplyResponsiveLayout(double width)
    {
        bool compact = width > 0 && width < 820;
        if (_isCompact == compact) return;
        _isCompact = compact;

        if (compact)
        {
            PositronOuterScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            PositronWorkspaceGrid.ColumnDefinitions = new ColumnDefinitions("*");
            PositronWorkspaceGrid.RowDefinitions = new RowDefinitions("Auto,Auto");
            PositronWorkspaceGrid.ColumnSpacing = 0;
            PositronWorkspaceGrid.RowSpacing = 12;
            Grid.SetColumn(PositronLeftRail, 0); Grid.SetRow(PositronLeftRail, 0);
            Grid.SetColumn(PositronRightRail, 0); Grid.SetRow(PositronRightRail, 1);
            MissionsCard.MaxHeight = 260;
            OutputCard.MinHeight = 260;
        }
        else
        {
            PositronOuterScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
            PositronWorkspaceGrid.ColumnDefinitions = new ColumnDefinitions("340,*");
            PositronWorkspaceGrid.RowDefinitions = new RowDefinitions("*");
            PositronWorkspaceGrid.ColumnSpacing = 14;
            PositronWorkspaceGrid.RowSpacing = 0;
            Grid.SetColumn(PositronLeftRail, 0); Grid.SetRow(PositronLeftRail, 0);
            Grid.SetColumn(PositronRightRail, 1); Grid.SetRow(PositronRightRail, 0);
            MissionsCard.MaxHeight = double.PositiveInfinity;
            OutputCard.MinHeight = 0;
        }
    }

    public async Task EnsureLoadedAsync()
    {
        var s = LinuxSettingsService.Load();
        DaemonUrlBox.Text = s.PositronDaemonUrl;
        if (!_loaded)
        {
            _loaded = true;
            await _positron.RefreshAsync();
        }
        RenderState();
    }

    public void ApplySkin(AppUiSkin skin)
    {
        var cards = new[] { TargetCard, QuotaCard, MissionsCard, ComposerCard, DetailCard, OutputCard };
        foreach (var c in cards)
        {
            if (skin.IsLcars())
            {
                var p = LcarsPalette.ForSkin(skin);
                c.Classes.Remove("glassCard");
                if (!c.Classes.Contains("lcarsCard")) c.Classes.Add("lcarsCard");
                c.BorderBrush = new SolidColorBrush(p.Primary);
            }
            else
            {
                c.Classes.Remove("lcarsCard");
                if (!c.Classes.Contains("glassCard")) c.Classes.Add("glassCard");
                c.ClearValue(Border.BorderBrushProperty);
            }
        }
    }

    private void RenderState()
    {
        ConnBadgeText.Text = _positron.ConnectionLabel;
        ConnDot.Fill = new SolidColorBrush(Color.Parse(_positron.LanConnected ? "#34D399" : "#64748B"));
        if (!string.IsNullOrWhiteSpace(_positron.LastStatus))
            ShowToast(_positron.LastStatus);

        var prevSlug = (ProjectCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString();
        ProjectCombo.Items.Clear();
        int selIdx = 0;
        for (int i = 0; i < _positron.Projects.Count; i++)
        {
            var prj = _positron.Projects[i];
            ProjectCombo.Items.Add(new ComboBoxItem { Content = prj.Label, Tag = prj.Slug });
            if (prj.Slug == prevSlug) selIdx = i;
        }
        if (ProjectCombo.Items.Count > 0) ProjectCombo.SelectedIndex = selIdx;

        RenderQuotaBars();
        RenderMissionsList();

        if (_selectedMission != null)
        {
            var updated = _positron.Missions.FirstOrDefault(x => x.Id == _selectedMission.Id);
            if (updated != null) SelectMission(updated, startStream: false);
        }
    }

    private void RenderQuotaBars()
    {
        QuotaBarsPanel.Children.Clear();
        var q = _positron.Quotas;
        if (q == null)
        {
            QuotaBarsPanel.Children.Add(new TextBlock { Text = "No quota snapshot loaded.", FontSize = 11.5, Foreground = new SolidColorBrush(Color.Parse("#8FA5BC")) });
            return;
        }

        QuotaBarsPanel.Children.Add(BuildQuotaBarRow("Gemini 5h", q.GeminiFiveHourPct));
        QuotaBarsPanel.Children.Add(BuildQuotaBarRow("Gemini Wk", q.GeminiWeeklyPct));
        QuotaBarsPanel.Children.Add(BuildQuotaBarRow("3P 5h", q.ThirdPartyFiveHourPct));
        QuotaBarsPanel.Children.Add(BuildQuotaBarRow("3P Wk", q.ThirdPartyWeeklyPct));
    }

    private static StackPanel BuildQuotaBarRow(string label, double? pctRaw)
    {
        var pct = pctRaw.HasValue ? Math.Clamp(pctRaw.Value, 0, 100) : 0;
        // RemainingPercent: 100% left = healthy green, <=35% = warning amber, <=15% = critical red
        string colorHex = !pctRaw.HasValue ? "#64748B" : (pct <= 15 ? "#FF453A" : (pct <= 35 ? "#FBBF24" : "#34D399"));
        return new StackPanel
        {
            Spacing = 3,
            Children =
            {
                new Grid
                {
                    ColumnDefinitions = new ColumnDefinitions("*,Auto"),
                    Children =
                    {
                        new TextBlock { Text = label, FontSize = 11, Foreground = new SolidColorBrush(Color.Parse("#C8D8EA")) },
                        SetCol(new TextBlock { Text = pctRaw.HasValue ? $"{pct:0}% left" : "--%", FontSize = 11, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(Color.Parse(colorHex)) }, 1)
                    }
                },
                new Border
                {
                    Height = 6,
                    CornerRadius = new CornerRadius(3),
                    Background = new SolidColorBrush(Color.Parse("#20FFFFFF")),
                    ClipToBounds = true,
                    Child = new Border
                    {
                        HorizontalAlignment = HorizontalAlignment.Left,
                        Width = pctRaw.HasValue ? Math.Max(4, pct * 2.95) : 0,
                        CornerRadius = new CornerRadius(3),
                        Background = new SolidColorBrush(Color.Parse(colorHex))
                    }
                }
            }
        };
    }

    private void RenderMissionFilters()
    {
        MissionFiltersPanel.Children.Clear();
        foreach (var (key, label) in new[] { ("all", "All"), ("active", "Active"), ("approval", "Approval"), ("done", "Done") })
        {
            bool active = _missionFilter == key;
            var btn = new Button
            {
                Content = label,
                Margin = new Thickness(0, 0, 4, 4),
                Padding = new Thickness(8, 3),
                CornerRadius = new CornerRadius(8),
                FontSize = 10.5,
                Background = new SolidColorBrush(Color.Parse(active ? "#3838BDF8" : "#12FFFFFF")),
                Foreground = active ? Brushes.White : new SolidColorBrush(Color.Parse("#9FB3C8"))
            };
            btn.Click += (_, _) => { _missionFilter = key; RenderMissionFilters(); RenderMissionsList(); };
            MissionFiltersPanel.Children.Add(btn);
        }
    }

    private void RenderMissionsList()
    {
        MissionsListPanel.Children.Clear();
        IEnumerable<PositronMissionRecord> list = _positron.Missions;
        list = _missionFilter switch
        {
            "active" => list.Where(m => m.IsActive && !m.IsWaitingApproval),
            "approval" => list.Where(m => m.IsWaitingApproval),
            "done" => list.Where(m => !m.IsActive),
            _ => list
        };

        var items = list.Take(40).ToList();
        if (items.Count == 0)
        {
            MissionsListPanel.Children.Add(new TextBlock { Text = "No missions in this filter.", FontSize = 11.5, Foreground = new SolidColorBrush(Color.Parse("#8FA5BC")), Margin = new Thickness(4) });
            return;
        }

        foreach (var m in items)
        {
            bool isSel = _selectedMission?.Id == m.Id;
            string statusHex = m.IsWaitingApproval ? "#FBBF24" : (m.IsActive ? "#38BDF8" : (m.Status.Contains("fail", StringComparison.OrdinalIgnoreCase) ? "#FF453A" : "#34D399"));
            var btn = new Button
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Background = new SolidColorBrush(Color.Parse(isSel ? "#2E38BDF8" : (m.IsWaitingApproval ? "#1CFBBF24" : "#10FFFFFF"))),
                BorderBrush = new SolidColorBrush(Color.Parse(isSel ? "#7738BDF8" : (m.IsWaitingApproval ? "#55FBBF24" : "#1EFFFFFF"))),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(10, 8),
                Content = new StackPanel
                {
                    Spacing = 3,
                    Children =
                    {
                        new TextBlock { Text = m.DisplayTitle, FontWeight = FontWeight.SemiBold, FontSize = 12, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis },
                        new TextBlock { Text = $"{m.Status.ToUpperInvariant()} · {m.Provider} · {m.ProjectSlug}", FontSize = 10, Foreground = new SolidColorBrush(Color.Parse(statusHex)) }
                    }
                }
            };
            btn.Click += (_, _) => SelectMission(m);
            MissionsListPanel.Children.Add(btn);
        }
    }

    private void SelectMission(PositronMissionRecord m, bool startStream = true)
    {
        _selectedMission = m;
        MissionTitleText.Text = m.DisplayTitle;
        MissionMetaText.Text = $"{m.Status.ToUpperInvariant()} · {m.Provider} ({m.Model ?? "default"}) · Branch: {m.WorktreeBranch ?? "(none)"}";
        ApprovalBanner.IsVisible = m.IsWaitingApproval;
        if (m.IsWaitingApproval && m.PendingApproval != null)
        {
            ApprovalTitleText.Text = $"Approval: {m.PendingApproval.Title}";
            ApprovalPreviewText.Text = m.PendingApproval.CommandPreview ?? "";
        }
        if (!string.IsNullOrWhiteSpace(m.SummaryMarkdown) && startStream)
            OutputTextBox.Text = m.SummaryMarkdown;
        if (startStream && m.IsActive && _positron.LanConnected)
            _positron.StartStream(m.Id);
        RenderMissionsList();
    }

    private void RenderSyntaxColoredDiff(string unifiedDiff)
    {
        DiffLinesPanel.Children.Clear();
        if (string.IsNullOrWhiteSpace(unifiedDiff))
        {
            DiffLinesPanel.Children.Add(new TextBlock { Text = "(No changes in this worktree)", FontFamily = new FontFamily("monospace"), FontSize = 12, Foreground = new SolidColorBrush(Color.Parse("#8FA5BC")), Margin = new Thickness(6) });
            return;
        }

        var mono = new FontFamily("JetBrains Mono, DejaVu Sans Mono, monospace");
        foreach (var line in unifiedDiff.Split('\n'))
        {
            string bgHex = "Transparent";
            string fgHex = "#CBD5E1";
            bool bold = false;

            if (line.StartsWith("diff --git") || line.StartsWith("+++") || line.StartsWith("---"))
            { bgHex = "#1AFFFFFF"; fgHex = "#FFFFFF"; bold = true; }
            else if (line.StartsWith("@@"))
            { bgHex = "#2238BDF8"; fgHex = "#7DD3FC"; }
            else if (line.StartsWith('+'))
            { bgHex = "#1D34D399"; fgHex = "#6EE7B7"; }
            else if (line.StartsWith('-'))
            { bgHex = "#1DFB7185"; fgHex = "#FDA4AF"; }

            DiffLinesPanel.Children.Add(new Border
            {
                Background = bgHex == "Transparent" ? Brushes.Transparent : new SolidColorBrush(Color.Parse(bgHex)),
                Padding = new Thickness(8, 1),
                Child = new TextBlock
                {
                    Text = line.Length == 0 ? " " : line,
                    FontFamily = mono,
                    FontSize = 11.5,
                    FontWeight = bold ? FontWeight.Bold : FontWeight.Normal,
                    Foreground = new SolidColorBrush(Color.Parse(fgHex))
                }
            });
        }
    }

    private void UpdateOutputModeButtons()
    {
        StreamScroll.IsVisible = !_showingDiff;
        DiffScroll.IsVisible = _showingDiff;
        ViewStreamBtn.Background = new SolidColorBrush(Color.Parse(!_showingDiff ? "#4400E5FF" : "Transparent"));
        ViewStreamBtn.Foreground = !_showingDiff ? Brushes.White : new SolidColorBrush(Color.Parse("#A8BDD3"));
        ViewDiffBtn.Background = new SolidColorBrush(Color.Parse(_showingDiff ? "#4400E5FF" : "Transparent"));
        ViewDiffBtn.Foreground = _showingDiff ? Brushes.White : new SolidColorBrush(Color.Parse("#A8BDD3"));
    }

    private void OnBackClick(object? sender, RoutedEventArgs e) => NavigateBackRequested?.Invoke();
    private async void OnRefreshClick(object? sender, RoutedEventArgs e) => await _positron.RefreshAsync();
    private void OnOpenSetupModalClick(object? sender, RoutedEventArgs e) => SetupModal.IsVisible = true;
    private void OnCloseSetupModalClick(object? sender, RoutedEventArgs e) => SetupModal.IsVisible = false;
    private void OnShowStreamModeClick(object? sender, RoutedEventArgs e) { _showingDiff = false; UpdateOutputModeButtons(); }

    private async void OnShowDiffModeClick(object? sender, RoutedEventArgs e)
    {
        _showingDiff = true;
        UpdateOutputModeButtons();
        if (_selectedMission != null)
        {
            var diff = await _positron.LoadDiffAsync(_selectedMission.Id);
            RenderSyntaxColoredDiff(diff?.UnifiedDiff ?? "");
        }
    }

    private async void OnStartDaemonClick(object? sender, RoutedEventArgs e) { ShowToast((await _positron.InitConfigAndStartLocalDaemonAsync()).Message); }
    private async void OnInstallSystemdClick(object? sender, RoutedEventArgs e) { ShowToast((await _positron.InstallSystemdUserServiceAsync()).Message); }

    private async void OnSaveEndpointClick(object? sender, RoutedEventArgs e)
    {
        LinuxSettingsService.Update(s =>
        {
            if (!string.IsNullOrWhiteSpace(DaemonUrlBox.Text)) s.PositronDaemonUrl = DaemonUrlBox.Text.Trim();
            if (!string.IsNullOrWhiteSpace(DaemonTokenBox.Text)) s.PositronDaemonToken = DaemonTokenBox.Text.Trim();
        });
        SetupModal.IsVisible = false;
        await _positron.RefreshAsync();
    }

    private async void OnDispatchClick(object? sender, RoutedEventArgs e)
    {
        var slug = (ProjectCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "";
        var provider = (ProviderCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "antigravity";
        var mode = (ModeCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "safe-worktree";
        var prompt = PromptBox.Text?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(prompt)) { ShowToast("Enter a mission prompt"); return; }
        var created = await _positron.DispatchMissionAsync(slug, provider, ModelBox.Text?.Trim() ?? "", mode, prompt, mode == "safe-worktree");
        if (created != null) { PromptBox.Text = ""; _showingDiff = false; UpdateOutputModeButtons(); SelectMission(created); }
    }

    private async void OnFollowUpClick(object? sender, RoutedEventArgs e)
    {
        if (_selectedMission == null || string.IsNullOrWhiteSpace(PromptBox.Text)) return;
        await _positron.SendFollowUpAsync(_selectedMission.Id, PromptBox.Text.Trim());
        PromptBox.Text = "";
    }

    private async void OnMergeClick(object? sender, RoutedEventArgs e) { if (_selectedMission != null) await _positron.MergeWorktreeAsync(_selectedMission.Id); }
    private async void OnDiscardClick(object? sender, RoutedEventArgs e) { if (_selectedMission != null) await _positron.DiscardWorktreeAsync(_selectedMission.Id); }
    private async void OnCancelClick(object? sender, RoutedEventArgs e) { if (_selectedMission != null) await _positron.CancelMissionAsync(_selectedMission.Id); }
    private async void OnApproveClick(object? sender, RoutedEventArgs e) { if (_selectedMission?.PendingApproval != null) await _positron.ApproveOrDenyAsync(_selectedMission.Id, _selectedMission.PendingApproval.RequestId, "allow"); }
    private async void OnDenyClick(object? sender, RoutedEventArgs e) { if (_selectedMission?.PendingApproval != null) await _positron.ApproveOrDenyAsync(_selectedMission.Id, _selectedMission.PendingApproval.RequestId, "deny"); }

    private void ShowToast(string msg)
    {
        ToastText.Text = msg;
        ToastBanner.IsVisible = true;
        _toastTimer?.Stop();
        _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.5) };
        _toastTimer.Tick += (_, _) => { ToastBanner.IsVisible = false; _toastTimer?.Stop(); };
        _toastTimer.Start();
    }

    private static Control SetCol(Control c, int col) { Grid.SetColumn(c, col); return c; }
}
