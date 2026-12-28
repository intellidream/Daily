using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Daily.Linux.Services;
using Daily.Models;
using Microsoft.Extensions.DependencyInjection;

namespace Daily.Linux.Views;

public partial class PositronView : UserControl
{
    private readonly LinuxPositronService _positron;
    private PositronMissionRecord? _selectedMission;
    private bool _loaded;

    public PositronView()
    {
        InitializeComponent();
        _positron = App.Services.GetRequiredService<LinuxPositronService>();
        _positron.StateChanged += () => Dispatcher.UIThread.Post(RenderState);
        _positron.StreamLineReceived += line => Dispatcher.UIThread.Post(() =>
        {
            OutputTextBox.Text = (OutputTextBox.Text ?? "") + "\n" + line;
        });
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
                c.BorderBrush = new SolidColorBrush(Color.Parse("#32FFFFFF"));
            }
        }
    }

    private void RenderState()
    {
        ConnBadgeText.Text = _positron.ConnectionLabel;
        if (!string.IsNullOrWhiteSpace(_positron.LastStatus))
            StatusText.Text = _positron.LastStatus;

        // Projects dropdown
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

        // Quotas
        if (_positron.Quotas != null)
        {
            var q = _positron.Quotas;
            QuotaSummaryText.Text =
                $"Gemini 5h: {(q.GeminiFiveHourPct?.ToString() ?? "--")}% | Weekly: {(q.GeminiWeeklyPct?.ToString() ?? "--")}%\n" +
                $"3P     5h: {(q.ThirdPartyFiveHourPct?.ToString() ?? "--")}% | Weekly: {(q.ThirdPartyWeeklyPct?.ToString() ?? "--")}%";
        }
        else
        {
            QuotaSummaryText.Text = "No quota snapshot loaded.";
        }

        // Missions list
        MissionsListPanel.Children.Clear();
        foreach (var m in _positron.Missions.Take(40))
        {
            var isSel = _selectedMission?.Id == m.Id;
            var btn = new Button
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Background = new SolidColorBrush(Color.Parse(isSel ? "#3538BDF8" : "#12FFFFFF")),
                BorderBrush = new SolidColorBrush(Color.Parse(isSel ? "#38BDF8" : "#20FFFFFF")),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(9, 7),
                Content = new StackPanel
                {
                    Spacing = 2,
                    Children =
                    {
                        new TextBlock { Text = m.DisplayTitle, FontWeight = FontWeight.SemiBold, FontSize = 12, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis },
                        new TextBlock { Text = $"{m.Status.ToUpperInvariant()} | {m.Provider} | {m.ProjectSlug}", FontSize = 10, Foreground = new SolidColorBrush(Color.Parse(m.IsWaitingApproval ? "#FDE047" : "#9FB3C8")) }
                    }
                }
            };
            btn.Click += (_, _) => SelectMission(m);
            MissionsListPanel.Children.Add(btn);
        }

        if (_selectedMission != null)
        {
            var updated = _positron.Missions.FirstOrDefault(x => x.Id == _selectedMission.Id);
            if (updated != null) SelectMission(updated, startStream: false);
        }
    }

    private void SelectMission(PositronMissionRecord m, bool startStream = true)
    {
        _selectedMission = m;
        MissionTitleText.Text = m.DisplayTitle;
        MissionMetaText.Text = $"{m.Status} | {m.Provider} ({m.Model ?? "default"}) | Branch: {m.WorktreeBranch ?? "(none)"}";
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
    }

    private async void OnRefreshClick(object? sender, RoutedEventArgs e) => await _positron.RefreshAsync();

    private async void OnStartDaemonClick(object? sender, RoutedEventArgs e)
    {
        var res = await _positron.InitConfigAndStartLocalDaemonAsync();
        StatusText.Text = res.Message;
    }

    private async void OnInstallSystemdClick(object? sender, RoutedEventArgs e)
    {
        var res = await _positron.InstallSystemdUserServiceAsync();
        StatusText.Text = res.Message;
    }

    private async void OnSaveEndpointClick(object? sender, RoutedEventArgs e)
    {
        LinuxSettingsService.Update(s =>
        {
            if (!string.IsNullOrWhiteSpace(DaemonUrlBox.Text)) s.PositronDaemonUrl = DaemonUrlBox.Text.Trim();
            if (!string.IsNullOrWhiteSpace(DaemonTokenBox.Text)) s.PositronDaemonToken = DaemonTokenBox.Text.Trim();
        });
        await _positron.RefreshAsync();
    }

    private async void OnDispatchClick(object? sender, RoutedEventArgs e)
    {
        var slug = (ProjectCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "";
        var provider = (ProviderCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "antigravity";
        var mode = (ModeCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "safe-worktree";
        var prompt = PromptBox.Text?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(prompt)) { StatusText.Text = "Enter a mission prompt."; return; }
        var created = await _positron.DispatchMissionAsync(slug, provider, ModelBox.Text?.Trim() ?? "", mode, prompt, mode == "safe-worktree");
        if (created != null) { PromptBox.Text = ""; SelectMission(created); }
    }

    private async void OnFollowUpClick(object? sender, RoutedEventArgs e)
    {
        if (_selectedMission == null || string.IsNullOrWhiteSpace(PromptBox.Text)) return;
        await _positron.SendFollowUpAsync(_selectedMission.Id, PromptBox.Text.Trim());
        PromptBox.Text = "";
    }

    private async void OnLoadDiffClick(object? sender, RoutedEventArgs e)
    {
        if (_selectedMission == null) return;
        var diff = await _positron.LoadDiffAsync(_selectedMission.Id);
        if (diff != null) OutputTextBox.Text = string.IsNullOrWhiteSpace(diff.UnifiedDiff) ? "(No changes)" : diff.UnifiedDiff;
    }

    private async void OnMergeClick(object? sender, RoutedEventArgs e) { if (_selectedMission != null) await _positron.MergeWorktreeAsync(_selectedMission.Id); }
    private async void OnDiscardClick(object? sender, RoutedEventArgs e) { if (_selectedMission != null) await _positron.DiscardWorktreeAsync(_selectedMission.Id); }
    private async void OnCancelClick(object? sender, RoutedEventArgs e) { if (_selectedMission != null) await _positron.CancelMissionAsync(_selectedMission.Id); }

    private async void OnApproveClick(object? sender, RoutedEventArgs e)
    {
        if (_selectedMission?.PendingApproval != null)
            await _positron.ApproveOrDenyAsync(_selectedMission.Id, _selectedMission.PendingApproval.RequestId, "allow");
    }
    private async void OnDenyClick(object? sender, RoutedEventArgs e)
    {
        if (_selectedMission?.PendingApproval != null)
            await _positron.ApproveOrDenyAsync(_selectedMission.Id, _selectedMission.PendingApproval.RequestId, "deny");
    }
}
