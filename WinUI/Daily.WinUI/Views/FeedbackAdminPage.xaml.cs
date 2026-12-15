using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Daily_WinUI.Models;
using Daily_WinUI.Services;
using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Navigation;
using Windows.ApplicationModel.DataTransfer;
using Windows.Media.Core;
using Windows.UI;

namespace Daily_WinUI.Views;

public sealed partial class FeedbackAdminPage : Page
{
    private bool _suppressHelloToggle;
    private bool _isInitialized;
    private string? _selectedFeedbackId;
    private AdminFeedbackDetailResponse? _currentDetail;

    public FeedbackAdminPage()
    {
        InitializeComponent();
        InitFilters();
        Unloaded += FeedbackAdminPage_Unloaded;
    }

    private void InitFilters()
    {
        StatusFilterCombo.Items.Clear();
        StatusFilterCombo.Items.Add(new ComboBoxItem { Content = "Status: All", Tag = "all" });
        foreach (var st in FeedbackCatalog.FeedbackStatuses)
        {
            StatusFilterCombo.Items.Add(new ComboBoxItem { Content = st.Replace('_', ' '), Tag = st });
        }
        StatusFilterCombo.SelectedIndex = 0;

        ModuleFilterCombo.Items.Clear();
        ModuleFilterCombo.Items.Add(new ComboBoxItem { Content = "Module: All", Tag = "all" });
        foreach (var m in FeedbackCatalog.Modules)
        {
            ModuleFilterCombo.Items.Add(new ComboBoxItem { Content = m.DisplayName, Tag = m.WireValue });
        }
        ModuleFilterCombo.SelectedIndex = 0;

        _isInitialized = true;
    }

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        _suppressHelloToggle = true;
        RequireHelloToggle.IsOn = FeedbackService.Shared.RequireAdminBiometrics;
        _suppressHelloToggle = false;

        var unlocked = await FeedbackService.Shared.UnlockAdminIfNeededAsync();
        if (!unlocked)
        {
            ShowBanner("Windows Hello authentication is required to view the Feedback Admin Console.");
            return;
        }

        await LoadInboxAsync();
    }

    private void FeedbackAdminPage_Unloaded(object sender, RoutedEventArgs e)
    {
        FeedbackService.Shared.LockAdmin();
    }

    private void BackButton_Click(object sender, RoutedEventArgs e)
    {
        if (Frame?.CanGoBack == true) Frame.GoBack();
    }

    private async void RequireHelloToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_suppressHelloToggle) return;
        var ok = await FeedbackService.Shared.SetRequireBiometricsAsync(RequireHelloToggle.IsOn);
        if (!ok)
        {
            _suppressHelloToggle = true;
            RequireHelloToggle.IsOn = FeedbackService.Shared.RequireAdminBiometrics;
            _suppressHelloToggle = false;
        }
    }

    private async void ModeInboxBtn_Click(object sender, RoutedEventArgs e)
    {
        InboxViewGrid.Visibility = Visibility.Visible;
        ProposalsViewScroll.Visibility = Visibility.Collapsed;
        ModeInboxBtn.Style = Application.Current.Resources["AccentButtonStyle"] as Style;
        ModeProposalsBtn.Style = null;
        await LoadInboxAsync();
    }

    private async void ModeProposalsBtn_Click(object sender, RoutedEventArgs e)
    {
        InboxViewGrid.Visibility = Visibility.Collapsed;
        ProposalsViewScroll.Visibility = Visibility.Visible;
        ModeInboxBtn.Style = null;
        ModeProposalsBtn.Style = Application.Current.Resources["AccentButtonStyle"] as Style;
        await LoadAdminProposalsAsync();
    }

    private async void RefreshBtn_Click(object sender, RoutedEventArgs e)
    {
        if (ProposalsViewScroll.Visibility == Visibility.Visible)
        {
            await LoadAdminProposalsAsync();
        }
        else
        {
            await LoadInboxAsync();
        }
    }

    private async void FilterCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_isInitialized) return;
        await LoadInboxAsync();
    }

    private async void SearchBox_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == Windows.System.VirtualKey.Enter)
        {
            await LoadInboxAsync();
        }
    }

    private async Task LoadInboxAsync()
    {
        HideBanner();
        RefreshBtn.IsEnabled = false;
        try
        {
            var status = (StatusFilterCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? "all";
            var module = (ModuleFilterCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? "all";
            var search = SearchBox.Text?.Trim() ?? "";

            var page = await FeedbackService.Shared.FetchAdminInboxAsync(status, "all", module, search);
            UpdateGeminiBadge(page.GeminiConfigured);
            NewCountText.Text = $"{page.NewCount} New";
            CriticalCountText.Text = $"{page.CriticalCount} Critical";
            TotalCountText.Text = $"{page.TotalCount} Total";

            RenderInboxList(page.Items);
        }
        catch (Exception ex)
        {
            ShowBanner($"Admin inbox load failed: {ex.Message}");
        }
        finally
        {
            RefreshBtn.IsEnabled = true;
        }
    }

    private void UpdateGeminiBadge(bool configured)
    {
        if (configured)
        {
            GeminiBadgeText.Text = "GEMINI AI";
            GeminiBadgeText.Foreground = new SolidColorBrush(Color.FromArgb(0xFF, 0x10, 0xB9, 0x81));
            GeminiBadgeBorder.Background = new SolidColorBrush(Color.FromArgb(0x22, 0x10, 0xB9, 0x81));
            GeminiBadgeBorder.BorderBrush = new SolidColorBrush(Color.FromArgb(0x55, 0x10, 0xB9, 0x81));
        }
        else
        {
            GeminiBadgeText.Text = "DETERMINISTIC";
            GeminiBadgeText.Foreground = new SolidColorBrush(Color.FromArgb(0xFF, 0xF5, 0x9E, 0x0B));
            GeminiBadgeBorder.Background = new SolidColorBrush(Color.FromArgb(0x22, 0xF5, 0x9E, 0x0B));
            GeminiBadgeBorder.BorderBrush = new SolidColorBrush(Color.FromArgb(0x55, 0xF5, 0x9E, 0x0B));
        }
    }

    private void RenderInboxList(List<AdminFeedbackSummary> items)
    {
        InboxListPanel.Children.Clear();
        if (items.Count == 0)
        {
            InboxListPanel.Children.Add(new TextBlock
            {
                Text = "No feedback matches the selected filters.",
                FontSize = 12.5,
                Opacity = 0.65,
                Margin = new Thickness(4, 12, 4, 12)
            });
            return;
        }

        foreach (var item in items)
        {
            var isSelected = item.Id == _selectedFeedbackId;
            var stack = new StackPanel { Spacing = 4 };

            var chips = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5 };
            chips.Children.Add(BuildMiniChip(item.Kind.ToUpperInvariant(), Color.FromArgb(0x28, 0x38, 0xBD, 0xF8), Color.FromArgb(0xFF, 0x38, 0xBD, 0xF8)));
            chips.Children.Add(BuildMiniChip(item.Module, Color.FromArgb(0x22, 0x94, 0xA3, 0xB8), Color.FromArgb(0xFF, 0x94, 0xA3, 0xB8)));
            chips.Children.Add(BuildMiniChip(item.Severity.ToUpperInvariant(), Color.FromArgb(0x28, 0xF5, 0x9E, 0x0B), Color.FromArgb(0xFF, 0xF5, 0x9E, 0x0B)));
            if ((item.AttachmentCount ?? 0) > 0)
            {
                chips.Children.Add(BuildMiniChip($"{item.AttachmentCount} media", Color.FromArgb(0x28, 0x00, 0xE5, 0xFF), Color.FromArgb(0xFF, 0x00, 0xE5, 0xFF)));
            }
            stack.Children.Add(chips);

            stack.Children.Add(new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(item.Title) ? "(Untitled)" : item.Title,
                FontWeight = FontWeights.SemiBold,
                FontSize = 13,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            stack.Children.Add(new TextBlock
            {
                Text = item.AiSummary ?? item.Body,
                FontSize = 11.5,
                Opacity = 0.72,
                MaxLines = 2,
                TextTrimming = TextTrimming.CharacterEllipsis,
                TextWrapping = TextWrapping.Wrap
            });

            var btn = new Button
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Padding = new Thickness(10, 9, 10, 9),
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(1),
                BorderBrush = isSelected
                    ? new SolidColorBrush(Color.FromArgb(0xAA, 0x00, 0xE5, 0xFF))
                    : Application.Current.Resources["CardStrokeColorDefaultBrush"] as Brush ?? new SolidColorBrush(Color.FromArgb(0x33, 0x80, 0x80, 0x80)),
                Background = isSelected
                    ? new SolidColorBrush(Color.FromArgb(0x20, 0x00, 0xE5, 0xFF))
                    : Application.Current.Resources["CardBackgroundFillColorDefaultBrush"] as Brush ?? new SolidColorBrush(Colors.Transparent),
                Content = stack
            };
            btn.Click += async (_, _) => await LoadDetailAsync(item.Id);
            InboxListPanel.Children.Add(btn);
        }
    }

    private async Task LoadDetailAsync(string feedbackId)
    {
        _selectedFeedbackId = feedbackId;
        if (FeedbackService.Shared.LastAdminInbox != null)
        {
            RenderInboxList(FeedbackService.Shared.LastAdminInbox.Items);
        }

        DetailPanel.Children.Clear();
        DetailPanel.Children.Add(new ProgressRing { IsActive = true, Width = 28, Height = 28 });

        try
        {
            _currentDetail = await FeedbackService.Shared.FetchAdminDetailAsync(feedbackId);
            UpdateGeminiBadge(_currentDetail.GeminiConfigured);
            RenderDetailInspector(_currentDetail);
        }
        catch (Exception ex)
        {
            DetailPanel.Children.Clear();
            ShowBanner($"Failed to load detail: {ex.Message}");
        }
    }

    private void RenderDetailInspector(AdminFeedbackDetailResponse detail)
    {
        DetailPanel.Children.Clear();
        var item = detail.Item;

        // Meta Header
        var metaRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        metaRow.Children.Add(BuildMiniChip(item.Kind.ToUpperInvariant(), Color.FromArgb(0x28, 0x38, 0xBD, 0xF8), Color.FromArgb(0xFF, 0x38, 0xBD, 0xF8)));
        metaRow.Children.Add(BuildMiniChip(item.Platform.ToUpperInvariant(), Color.FromArgb(0x22, 0x94, 0xA3, 0xB8), Color.FromArgb(0xFF, 0x94, 0xA3, 0xB8)));
        metaRow.Children.Add(BuildMiniChip(item.Module, Color.FromArgb(0x22, 0x10, 0xB9, 0x81), Color.FromArgb(0xFF, 0x10, 0xB9, 0x81)));
        metaRow.Children.Add(BuildMiniChip(item.IsAnonymous ? "ANONYMOUS" : "IDENTIFIED", Color.FromArgb(0x22, 0xA8, 0x55, 0xF7), Color.FromArgb(0xFF, 0xA8, 0x55, 0xF7)));
        DetailPanel.Children.Add(metaRow);

        DetailPanel.Children.Add(new TextBlock
        {
            Text = string.IsNullOrWhiteSpace(item.Title) ? "(Untitled)" : item.Title,
            FontSize = 20,
            FontWeight = FontWeights.SemiBold,
            TextWrapping = TextWrapping.Wrap
        });

        DetailPanel.Children.Add(new TextBlock
        {
            Text = $"App {item.AppVersion} • OS {item.OsVersion} • {item.CreatedAt}",
            FontSize = 11.5,
            Opacity = 0.65
        });

        // Body Card
        DetailPanel.Children.Add(new Border
        {
            Background = Application.Current.Resources["CardBackgroundFillColorDefaultBrush"] as Brush ?? new SolidColorBrush(Colors.Transparent),
            BorderBrush = Application.Current.Resources["CardStrokeColorDefaultBrush"] as Brush ?? new SolidColorBrush(Color.FromArgb(0x33, 0x80, 0x80, 0x80)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(14),
            Child = new TextBlock
            {
                Text = item.Body,
                FontSize = 13.5,
                IsTextSelectionEnabled = true,
                TextWrapping = TextWrapping.Wrap
            }
        });

        // AI Summary Card
        if (!string.IsNullOrWhiteSpace(item.AiSummary) || (item.AiTags?.Count ?? 0) > 0)
        {
            var aiStack = new StackPanel { Spacing = 6 };
            aiStack.Children.Add(new TextBlock
            {
                Text = "AI Triage Summary",
                FontWeight = FontWeights.SemiBold,
                FontSize = 12.5,
                Foreground = new SolidColorBrush(Color.FromArgb(0xFF, 0x38, 0xBD, 0xF8))
            });
            if (!string.IsNullOrWhiteSpace(item.AiSummary))
            {
                aiStack.Children.Add(new TextBlock { Text = item.AiSummary, FontSize = 12.5, TextWrapping = TextWrapping.Wrap });
            }
            if (item.AiTags is { Count: > 0 })
            {
                aiStack.Children.Add(new TextBlock { Text = "Tags: " + string.Join(", ", item.AiTags), FontSize = 11.5, Opacity = 0.72 });
            }
            DetailPanel.Children.Add(new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(0x18, 0x38, 0xBD, 0xF8)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(0x44, 0x38, 0xBD, 0xF8)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(12),
                Child = aiStack
            });
        }

        // Lazy Media Attachments Section
        var activeAtts = detail.Attachments.Where(a => string.IsNullOrWhiteSpace(a.PurgedAt)).ToList();
        if (detail.Attachments.Count > 0)
        {
            var mediaContainer = new StackPanel { Spacing = 8 };
            var loadMediaBtn = new Button
            {
                Content = activeAtts.Count > 0
                    ? $"Load {activeAtts.Count} Media Attachment(s) (Signed URL)"
                    : "All Attachments Purged (30-Day Retention)"
            };
            loadMediaBtn.IsEnabled = activeAtts.Count > 0;
            loadMediaBtn.Click += async (_, _) => await LoadSignedMediaIntoPanelAsync(item.Id, mediaContainer, loadMediaBtn);
            mediaContainer.Children.Add(loadMediaBtn);
            DetailPanel.Children.Add(mediaContainer);
        }

        // Collapsible Diagnostics JSON
        if (item.DiagnosticsJson.HasValue)
        {
            var prettyDiag = JsonSerializer.Serialize(item.DiagnosticsJson.Value, new JsonSerializerOptions { WriteIndented = true });
            DetailPanel.Children.Add(new Expander
            {
                Header = "Attached Telemetry & Breadcrumbs (PII Scrubbed)",
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Content = new ScrollViewer
                {
                    MaxHeight = 240,
                    Content = new TextBlock
                    {
                        Text = prettyDiag,
                        FontFamily = new FontFamily("Consolas"),
                        FontSize = 11.5,
                        IsTextSelectionEnabled = true,
                        TextWrapping = TextWrapping.Wrap
                    }
                }
            });
        }

        // Triage Editor
        var triageStack = new StackPanel { Spacing = 10 };
        triageStack.Children.Add(new TextBlock { Text = "Triage & Reply", FontWeight = FontWeights.SemiBold, FontSize = 14 });

        var comboRow = new Grid { ColumnSpacing = 10 };
        comboRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        comboRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var statusCombo = new ComboBox { Header = "Status", HorizontalAlignment = HorizontalAlignment.Stretch };
        foreach (var s in FeedbackCatalog.FeedbackStatuses) statusCombo.Items.Add(s);
        statusCombo.SelectedItem = FeedbackCatalog.FeedbackStatuses.Contains(item.Status) ? item.Status : "new";
        Grid.SetColumn(statusCombo, 0);
        comboRow.Children.Add(statusCombo);

        var sevCombo = new ComboBox { Header = "Severity", HorizontalAlignment = HorizontalAlignment.Stretch };
        foreach (var s in FeedbackCatalog.FeedbackSeverities) sevCombo.Items.Add(s);
        sevCombo.SelectedItem = FeedbackCatalog.FeedbackSeverities.Contains(item.Severity) ? item.Severity : "medium";
        Grid.SetColumn(sevCombo, 1);
        comboRow.Children.Add(sevCombo);
        triageStack.Children.Add(comboRow);

        var notesBox = new TextBox
        {
            Header = "Internal Admin Notes (never visible to user)",
            AcceptsReturn = true,
            MinHeight = 64,
            Text = item.AdminNotes ?? ""
        };
        triageStack.Children.Add(notesBox);

        var replyBox = new TextBox
        {
            Header = item.IsAnonymous ? "Public Reply (disabled for anonymous feedback)" : "Public Reply (visible in user's My Feedback)",
            AcceptsReturn = true,
            MinHeight = 64,
            IsEnabled = !item.IsAnonymous,
            Text = item.PublicReply ?? ""
        };
        triageStack.Children.Add(replyBox);

        var actionsRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        var saveBtn = new Button { Content = "Save Triage", Style = Application.Current.Resources["AccentButtonStyle"] as Style };
        saveBtn.Click += async (_, _) =>
        {
            saveBtn.IsEnabled = false;
            try
            {
                await FeedbackService.Shared.UpdateFeedbackAsync(
                    item.Id,
                    statusCombo.SelectedItem as string ?? item.Status,
                    sevCombo.SelectedItem as string ?? item.Severity,
                    notesBox.Text,
                    item.IsAnonymous ? null : replyBox.Text);
                await LoadInboxAsync();
                await LoadDetailAsync(item.Id);
            }
            catch (Exception ex)
            {
                ShowBanner($"Save failed: {ex.Message}");
                saveBtn.IsEnabled = true;
            }
        };
        actionsRow.Children.Add(saveBtn);

        var promoteBtn = new Button { Content = "Promote to Feature Board" };
        promoteBtn.Click += async (_, _) => await PromptPromoteAsync(item);
        actionsRow.Children.Add(promoteBtn);

        var deleteBtn = new Button
        {
            Content = "Delete",
            Foreground = new SolidColorBrush(Color.FromArgb(0xFF, 0xEF, 0x44, 0x44))
        };
        deleteBtn.Click += async (_, _) => await PromptAdminDeleteAsync(item);
        actionsRow.Children.Add(deleteBtn);

        triageStack.Children.Add(actionsRow);

        DetailPanel.Children.Add(new Border
        {
            Background = Application.Current.Resources["CardBackgroundFillColorDefaultBrush"] as Brush ?? new SolidColorBrush(Colors.Transparent),
            BorderBrush = Application.Current.Resources["CardStrokeColorDefaultBrush"] as Brush ?? new SolidColorBrush(Color.FromArgb(0x33, 0x80, 0x80, 0x80)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(14),
            Child = triageStack
        });
    }

    private async Task LoadSignedMediaIntoPanelAsync(string feedbackId, StackPanel container, Button triggerBtn)
    {
        triggerBtn.IsEnabled = false;
        triggerBtn.Content = "Fetching short-lived signed URLs...";
        try
        {
            var mediaList = await FeedbackService.Shared.FetchSignedMediaUrlsAsync(feedbackId);
            container.Children.Clear();
            if (mediaList.Count == 0)
            {
                container.Children.Add(new TextBlock { Text = "No active attachments found.", FontSize = 12, Opacity = 0.7 });
                return;
            }

            foreach (var media in mediaList)
            {
                if (string.IsNullOrWhiteSpace(media.SignedUrl)) continue;
                if (media.Kind == "audio")
                {
                    var player = new MediaPlayerElement
                    {
                        Source = MediaSource.CreateFromUri(new Uri(media.SignedUrl)),
                        AreTransportControlsEnabled = true,
                        AutoPlay = false,
                        Height = 90
                    };
                    container.Children.Add(new TextBlock { Text = $"Voice Clip ({Math.Round(media.DurationSec ?? 0)}s • {media.SizeBytes / 1024} KB)", FontSize = 11.5, Opacity = 0.75 });
                    container.Children.Add(player);
                }
                else
                {
                    var img = new Image
                    {
                        Source = new BitmapImage(new Uri(media.SignedUrl)),
                        MaxHeight = 360,
                        Stretch = Stretch.Uniform
                    };
                    container.Children.Add(new Border
                    {
                        CornerRadius = new CornerRadius(8),
                        BorderBrush = new SolidColorBrush(Color.FromArgb(0x44, 0x80, 0x80, 0x80)),
                        BorderThickness = new Thickness(1),
                        Child = img
                    });
                }
            }
        }
        catch (Exception ex)
        {
            triggerBtn.IsEnabled = true;
            triggerBtn.Content = "Retry Loading Media";
            ShowBanner($"Signed URL fetch failed: {ex.Message}");
        }
    }

    private async Task PromptPromoteAsync(AdminFeedbackDetailItem item)
    {
        var titleBox = new TextBox { Header = "Public Feature Title", Text = item.Title };
        var descBox = new TextBox { Header = "Public Sanitized Description", AcceptsReturn = true, MinHeight = 80, Text = item.AiSummary ?? item.Body };
        var statusCombo = new ComboBox { Header = "Initial Roadmap Status", HorizontalAlignment = HorizontalAlignment.Stretch };
        foreach (var s in FeedbackCatalog.ProposalStatuses) statusCombo.Items.Add(s);
        statusCombo.SelectedItem = "under_review";
        var forceCheck = new CheckBox
        {
            Content = "Confirm author consent / manually sanitized for public board",
            IsChecked = item.AllowPublicPromotion
        };

        var panel = new StackPanel { Spacing = 10 };
        panel.Children.Add(titleBox);
        panel.Children.Add(descBox);
        panel.Children.Add(statusCombo);
        panel.Children.Add(forceCheck);

        var dlg = new ContentDialog
        {
            Title = "Promote to Public Feature Board",
            Content = panel,
            PrimaryButtonText = "Publish Proposal",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = XamlRoot
        };

        if (await dlg.ShowAsync() != ContentDialogResult.Primary) return;

        try
        {
            await FeedbackService.Shared.PromoteToProposalAsync(
                item.Id,
                titleBox.Text,
                descBox.Text,
                item.Module,
                statusCombo.SelectedItem as string ?? "under_review",
                forceCheck.IsChecked == true);
            await LoadInboxAsync();
            await LoadDetailAsync(item.Id);
        }
        catch (Exception ex)
        {
            ShowBanner($"Promotion failed: {ex.Message}");
        }
    }

    private async Task PromptAdminDeleteAsync(AdminFeedbackDetailItem item)
    {
        var dlg = new ContentDialog
        {
            Title = "Delete Feedback Item?",
            Content = "This permanently deletes the feedback record and all stored attachments from Supabase.",
            PrimaryButtonText = "Delete Permanently",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot
        };
        if (await dlg.ShowAsync() != ContentDialogResult.Primary) return;

        try
        {
            await FeedbackService.Shared.DeleteFeedbackAsync(item.Id);
            _selectedFeedbackId = null;
            DetailPanel.Children.Clear();
            await LoadInboxAsync();
        }
        catch (Exception ex)
        {
            ShowBanner($"Delete failed: {ex.Message}");
        }
    }

    private async Task LoadAdminProposalsAsync()
    {
        AdminProposalsPanel.Children.Clear();
        try
        {
            var proposals = await FeedbackService.Shared.FetchProposalsAsync(forceRefresh: true);
            foreach (var p in proposals)
            {
                var row = new Grid { ColumnSpacing = 12 };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var info = new StackPanel { Spacing = 4 };
                info.Children.Add(new TextBlock { Text = $"{p.Title} ({p.VoteCount} votes)", FontWeight = FontWeights.SemiBold, FontSize = 13.5 });
                info.Children.Add(new TextBlock { Text = p.Description, FontSize = 12, Opacity = 0.72, TextWrapping = TextWrapping.Wrap });
                Grid.SetColumn(info, 0);
                row.Children.Add(info);

                var stCombo = new ComboBox { MinWidth = 150, VerticalAlignment = VerticalAlignment.Center };
                foreach (var s in FeedbackCatalog.ProposalStatuses) stCombo.Items.Add(s);
                stCombo.SelectedItem = FeedbackCatalog.ProposalStatuses.Contains(p.Status) ? p.Status : "under_review";
                stCombo.SelectionChanged += async (_, _) =>
                {
                    if (stCombo.SelectedItem is string newSt && newSt != p.Status)
                    {
                        try
                        {
                            await FeedbackService.Shared.UpdateProposalStatusAsync(p.Id, newSt);
                            p.Status = newSt;
                        }
                        catch (Exception ex)
                        {
                            ShowBanner($"Status update failed: {ex.Message}");
                        }
                    }
                };
                Grid.SetColumn(stCombo, 1);
                row.Children.Add(stCombo);

                AdminProposalsPanel.Children.Add(new Border
                {
                    Background = Application.Current.Resources["CardBackgroundFillColorDefaultBrush"] as Brush ?? new SolidColorBrush(Colors.Transparent),
                    BorderBrush = Application.Current.Resources["CardStrokeColorDefaultBrush"] as Brush ?? new SolidColorBrush(Color.FromArgb(0x33, 0x80, 0x80, 0x80)),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(14),
                    Child = row
                });
            }
        }
        catch (Exception ex)
        {
            ShowBanner($"Could not load proposals: {ex.Message}");
        }
    }

    private async void DigestBtn_Click(object sender, RoutedEventArgs e)
    {
        DigestBtn.IsEnabled = false;
        try
        {
            var digest = await FeedbackService.Shared.GenerateAIDigestAsync();
            UpdateGeminiBadge(digest.GeminiConfigured);

            var stack = new StackPanel { Spacing = 10 };
            stack.Children.Add(new TextBlock
            {
                Text = $"Engine: {digest.AiEngine.ToUpperInvariant()} • {digest.GeneratedAt}",
                FontSize = 11.5,
                Opacity = 0.7
            });
            stack.Children.Add(new TextBlock { Text = digest.ExecutiveSummary, FontSize = 13, TextWrapping = TextWrapping.Wrap });

            if (digest.Themes.Count > 0)
            {
                stack.Children.Add(new TextBlock { Text = "Top Themes", FontWeight = FontWeights.SemiBold, FontSize = 13 });
                foreach (var t in digest.Themes)
                {
                    stack.Children.Add(new TextBlock
                    {
                        Text = $"• [{t.Module} / {t.Severity}] {t.ClusterTitle} ({t.Count}) — {t.Recommendation}",
                        FontSize = 12,
                        TextWrapping = TextWrapping.Wrap
                    });
                }
            }

            var dlg = new ContentDialog
            {
                Title = "Feedback AI Digest",
                Content = new ScrollViewer { MaxHeight = 420, Content = stack },
                PrimaryButtonText = "Copy Markdown",
                CloseButtonText = "Close",
                DefaultButton = ContentDialogButton.Close,
                XamlRoot = XamlRoot
            };
            if (await dlg.ShowAsync() == ContentDialogResult.Primary)
            {
                var pkg = new DataPackage();
                pkg.SetText(digest.MarkdownReport);
                Clipboard.SetContent(pkg);
            }
        }
        catch (Exception ex)
        {
            ShowBanner($"AI Digest failed: {ex.Message}");
        }
        finally
        {
            DigestBtn.IsEnabled = true;
        }
    }

    private async void SweepBtn_Click(object sender, RoutedEventArgs e)
    {
        SweepBtn.IsEnabled = false;
        try
        {
            var res = await FeedbackService.Shared.SweepExpiredMediaAsync();
            var dlg = new ContentDialog
            {
                Title = "Media Hygiene Sweep Completed",
                Content = res,
                CloseButtonText = "OK",
                XamlRoot = XamlRoot
            };
            await dlg.ShowAsync();
        }
        catch (Exception ex)
        {
            ShowBanner($"Media sweep failed: {ex.Message}");
        }
        finally
        {
            SweepBtn.IsEnabled = true;
        }
    }

    private static Border BuildMiniChip(string label, Color bg, Color fg)
    {
        return new Border
        {
            Background = new SolidColorBrush(bg),
            CornerRadius = new CornerRadius(5),
            Padding = new Thickness(6, 2, 6, 2),
            Child = new TextBlock
            {
                Text = label,
                FontSize = 10,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(fg)
            }
        };
    }

    private void ShowBanner(string msg)
    {
        AdminBannerText.Text = msg;
        AdminBanner.Visibility = Visibility.Visible;
    }

    private void HideBanner()
    {
        AdminBanner.Visibility = Visibility.Collapsed;
    }
}
