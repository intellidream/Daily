using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Daily_WinUI.Models;
using Daily_WinUI.Services;
using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using Windows.UI;

namespace Daily_WinUI.Views;

public sealed partial class FeedbackSettingsPage : Page
{
    private bool _suppressToggle;
    private bool _isInitialized;
    private string _proposalFilter = "all";

    public FeedbackSettingsPage()
    {
        InitializeComponent();
        _isInitialized = true;
        Unloaded += FeedbackSettingsPage_Unloaded;
    }

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        _suppressToggle = true;
        QuickOrbToggle.IsOn = FeedbackService.Shared.ShowQuickFeedbackButton;
        _suppressToggle = false;

        FeedbackService.Shared.StateChanged -= OnFeedbackStateChanged;
        FeedbackService.Shared.StateChanged += OnFeedbackStateChanged;

        await LoadAllAsync(force: false);
    }

    private void FeedbackSettingsPage_Unloaded(object sender, RoutedEventArgs e)
    {
        FeedbackService.Shared.StateChanged -= OnFeedbackStateChanged;
    }

    private void OnFeedbackStateChanged()
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            _suppressToggle = true;
            QuickOrbToggle.IsOn = FeedbackService.Shared.ShowQuickFeedbackButton;
            _suppressToggle = false;
        });
    }

    private void QuickOrbToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (!_isInitialized || _suppressToggle) return;
        FeedbackService.Shared.SetShowQuickFeedbackButton(QuickOrbToggle.IsOn);
    }

    private void SendFeedbackBtn_Click(object sender, RoutedEventArgs e)
    {
        var theme = ActualTheme == ElementTheme.Light ? ElementTheme.Light : ElementTheme.Dark;
        var win = new FeedbackCaptureWindow("settings", suggestedSnapshotBytes: null, captureMainWindowAsync: null, theme: theme);
        win.Activate();
    }

    private async void RefreshBtn_Click(object sender, RoutedEventArgs e)
    {
        await LoadAllAsync(force: true);
    }

    private void ProposalFilterCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_isInitialized || ProposalFilterCombo == null) return;
        if (ProposalFilterCombo.SelectedItem is ComboBoxItem item && item.Tag is string tag)
        {
            _proposalFilter = tag;
            RenderProposals();
        }
    }

    private async Task LoadAllAsync(bool force)
    {
        var hasSession = App.SupabaseClient?.Auth?.CurrentSession != null;
        if (!hasSession)
        {
            ShowBanner("Sign in to DayOne to view your personal feedback history, delete submissions, or vote on Feature Board proposals.");
            MyFeedbackListPanel.Children.Clear();
            MyFeedbackCountText.Text = "Signed out";
            ProposalsListPanel.Children.Clear();
            return;
        }

        HideBanner();
        RefreshBtn.IsEnabled = false;
        try
        {
            await Task.WhenAll(
                FeedbackService.Shared.FetchMyFeedbackAsync(force),
                FeedbackService.Shared.FetchProposalsAsync(force));
            RenderMyFeedback();
            RenderProposals();
        }
        catch (Exception ex)
        {
            ShowBanner($"Could not refresh Feedback Hub: {ex.Message}");
        }
        finally
        {
            RefreshBtn.IsEnabled = true;
        }
    }

    private void RenderMyFeedback()
    {
        if (MyFeedbackListPanel == null) return;
        MyFeedbackListPanel.Children.Clear();
        var items = FeedbackService.Shared.MyFeedback ?? new();
        if (MyFeedbackCountText != null)
        {
            MyFeedbackCountText.Text = items.Count == 1 ? "1 item" : $"{items.Count} items";
        }

        if (items.Count == 0)
        {
            MyFeedbackListPanel.Children.Add(new TextBlock
            {
                Text = "No identified feedback submitted yet. Note: 100% anonymous feedback is not linked to your account for GDPR minimization.",
                FontSize = 12.5,
                Opacity = 0.65,
                TextWrapping = TextWrapping.Wrap
            });
            return;
        }

        foreach (var item in items)
        {
            MyFeedbackListPanel.Children.Add(BuildMyFeedbackCard(item));
        }
    }

    private Border BuildMyFeedbackCard(MyFeedbackItem item)
    {
        var stack = new StackPanel { Spacing = 8 };

        var header = new Grid();
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var badges = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        badges.Children.Add(BuildChip(item.Kind.ToUpperInvariant(), Color.FromArgb(0x28, 0x38, 0xBD, 0xF8), Color.FromArgb(0xFF, 0x38, 0xBD, 0xF8)));
        badges.Children.Add(BuildChip(item.Module, Color.FromArgb(0x22, 0x94, 0xA3, 0xB8), Color.FromArgb(0xFF, 0x94, 0xA3, 0xB8)));
        badges.Children.Add(BuildStatusChip(item.Status));
        Grid.SetColumn(badges, 0);
        header.Children.Add(badges);

        var deleteBtn = new Button
        {
            Content = "Delete Permanently",
            FontSize = 11.5,
            Padding = new Thickness(9, 4, 9, 4),
            Foreground = new SolidColorBrush(Color.FromArgb(0xFF, 0xEF, 0x44, 0x44))
        };
        deleteBtn.Click += async (_, _) => await ConfirmAndDeleteFeedbackAsync(item);
        Grid.SetColumn(deleteBtn, 1);
        header.Children.Add(deleteBtn);
        stack.Children.Add(header);

        stack.Children.Add(new TextBlock
        {
            Text = string.IsNullOrWhiteSpace(item.Title) ? "(Untitled feedback)" : item.Title,
            FontWeight = FontWeights.SemiBold,
            FontSize = 13.5,
            TextWrapping = TextWrapping.Wrap
        });

        stack.Children.Add(new TextBlock
        {
            Text = item.Body,
            FontSize = 12.5,
            Opacity = 0.85,
            MaxLines = 3,
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = TextWrapping.Wrap
        });

        if (!string.IsNullOrWhiteSpace(item.PublicReply))
        {
            var replyBorder = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(0x1E, 0x10, 0xB9, 0x81)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x55, 0x10, 0xB9, 0x81)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(10, 8, 10, 8)
            };
            var replyStack = new StackPanel { Spacing = 3 };
            replyStack.Children.Add(new TextBlock
            {
                Text = "Team Reply",
                FontSize = 11,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Color.FromArgb(0xFF, 0x10, 0xB9, 0x81))
            });
            replyStack.Children.Add(new TextBlock
            {
                Text = item.PublicReply,
                FontSize = 12.5,
                TextWrapping = TextWrapping.Wrap
            });
            replyBorder.Child = replyStack;
            stack.Children.Add(replyBorder);
        }

        return new Border
        {
            Background = Application.Current.Resources["SubtleFillColorSecondaryBrush"] as Brush ?? new SolidColorBrush(Color.FromArgb(0x14, 0x80, 0x80, 0x80)),
            BorderBrush = Application.Current.Resources["DividerStrokeColorDefaultBrush"] as Brush ?? new SolidColorBrush(Color.FromArgb(0x33, 0x80, 0x80, 0x80)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(12),
            Child = stack
        };
    }

    private async Task ConfirmAndDeleteFeedbackAsync(MyFeedbackItem item)
    {
        var dlg = new ContentDialog
        {
            Title = "Delete Feedback Permanently?",
            Content = "This permanently removes your feedback and all attached screenshots or audio clips from DayOne servers (GDPR Art. 17). This action cannot be undone.",
            PrimaryButtonText = "Delete Permanently",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot
        };

        var result = await dlg.ShowAsync();
        if (result != ContentDialogResult.Primary) return;

        try
        {
            await FeedbackService.Shared.DeleteFeedbackAsync(item.Id);
            RenderMyFeedback();
        }
        catch (Exception ex)
        {
            ShowBanner($"GDPR deletion failed: {ex.Message}");
        }
    }

    private void RenderProposals()
    {
        if (ProposalsListPanel == null) return;
        ProposalsListPanel.Children.Clear();
        var filtered = (FeedbackService.Shared.Proposals ?? new())
            .Where(p => _proposalFilter == "all" || string.Equals(p.Status, _proposalFilter, StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (filtered.Count == 0)
        {
            ProposalsListPanel.Children.Add(new TextBlock
            {
                Text = "No proposals match this filter yet.",
                FontSize = 12.5,
                Opacity = 0.65
            });
            return;
        }

        foreach (var proposal in filtered)
        {
            ProposalsListPanel.Children.Add(BuildProposalCard(proposal));
        }
    }

    private Border BuildProposalCard(FeatureProposal proposal)
    {
        var row = new Grid { ColumnSpacing = 12 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var info = new StackPanel { Spacing = 6 };
        var chips = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        chips.Children.Add(BuildChip(proposal.Module, Color.FromArgb(0x22, 0x94, 0xA3, 0xB8), Color.FromArgb(0xFF, 0x94, 0xA3, 0xB8)));
        chips.Children.Add(BuildStatusChip(proposal.Status));
        info.Children.Add(chips);

        info.Children.Add(new TextBlock
        {
            Text = proposal.Title,
            FontWeight = FontWeights.SemiBold,
            FontSize = 13.5,
            TextWrapping = TextWrapping.Wrap
        });

        if (!string.IsNullOrWhiteSpace(proposal.Description))
        {
            info.Children.Add(new TextBlock
            {
                Text = proposal.Description,
                FontSize = 12.5,
                Opacity = 0.78,
                TextWrapping = TextWrapping.Wrap
            });
        }

        Grid.SetColumn(info, 0);
        row.Children.Add(info);

        var voteBtn = new Button
        {
            MinWidth = 68,
            VerticalAlignment = VerticalAlignment.Center,
            Padding = new Thickness(10, 8, 10, 8),
            Content = $"▲ {proposal.VoteCount}"
        };
        if (proposal.HasUserVoted)
        {
            voteBtn.Background = new SolidColorBrush(Color.FromArgb(0x33, 0x00, 0xE5, 0xFF));
            voteBtn.BorderBrush = new SolidColorBrush(Color.FromArgb(0xAA, 0x00, 0xE5, 0xFF));
            voteBtn.Foreground = new SolidColorBrush(Color.FromArgb(0xFF, 0x00, 0xE5, 0xFF));
        }
        voteBtn.Click += async (_, _) =>
        {
            voteBtn.IsEnabled = false;
            try
            {
                await FeedbackService.Shared.ToggleVoteAsync(proposal.Id);
                RenderProposals();
            }
            catch (Exception ex)
            {
                ShowBanner($"Vote update failed: {ex.Message}");
                voteBtn.IsEnabled = true;
            }
        };
        Grid.SetColumn(voteBtn, 1);
        row.Children.Add(voteBtn);

        return new Border
        {
            Background = Application.Current.Resources["SubtleFillColorSecondaryBrush"] as Brush ?? new SolidColorBrush(Color.FromArgb(0x14, 0x80, 0x80, 0x80)),
            BorderBrush = Application.Current.Resources["DividerStrokeColorDefaultBrush"] as Brush ?? new SolidColorBrush(Color.FromArgb(0x33, 0x80, 0x80, 0x80)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(12),
            Child = row
        };
    }

    private static Border BuildStatusChip(string status)
    {
        return status switch
        {
            "resolved" or "shipped" => BuildChip(status.Replace('_', ' ').ToUpperInvariant(), Color.FromArgb(0x28, 0x10, 0xB9, 0x81), Color.FromArgb(0xFF, 0x10, 0xB9, 0x81)),
            "in_progress" or "planned" => BuildChip(status.Replace('_', ' ').ToUpperInvariant(), Color.FromArgb(0x28, 0x3B, 0x82, 0xF6), Color.FromArgb(0xFF, 0x3B, 0x82, 0xF6)),
            "wont_fix" or "declined" => BuildChip(status.Replace('_', ' ').ToUpperInvariant(), Color.FromArgb(0x28, 0xEF, 0x44, 0x44), Color.FromArgb(0xFF, 0xEF, 0x44, 0x44)),
            _ => BuildChip(status.Replace('_', ' ').ToUpperInvariant(), Color.FromArgb(0x28, 0xF5, 0x9E, 0x0B), Color.FromArgb(0xFF, 0xF5, 0x9E, 0x0B)),
        };
    }

    private static Border BuildChip(string label, Color bg, Color fg)
    {
        return new Border
        {
            Background = new SolidColorBrush(bg),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(7, 2, 7, 2),
            Child = new TextBlock
            {
                Text = label,
                FontSize = 10.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(fg)
            }
        };
    }

    private void ShowBanner(string msg)
    {
        StatusBannerText.Text = msg;
        StatusBanner.Visibility = Visibility.Visible;
    }

    private void HideBanner()
    {
        StatusBanner.Visibility = Visibility.Collapsed;
    }
}
