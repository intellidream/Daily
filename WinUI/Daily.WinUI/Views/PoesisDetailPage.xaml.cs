using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text.Json;
using System.Threading.Tasks;
using Daily.Models;
using Daily.Services;
using Daily_WinUI.Controls;
using Daily_WinUI.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Shapes;
using Windows.Graphics.Imaging;
using Windows.Media.SpeechRecognition;
using Windows.Storage;
using Windows.UI;
using FontWeight = Windows.UI.Text.FontWeight;
using TextFontStyle = Windows.UI.Text.FontStyle;

namespace Daily_WinUI.Views;

public sealed class PoesisRowItem
{
    public LocalPoesisEntry Entry { get; init; } = null!;
    public string Id => Entry.Id;
    public string KindLabel { get; init; } = "";
    public string DateLabel { get; init; } = "";
    public string DisplayTitle => Entry.DisplayTitle;
    public string Excerpt => Entry.Excerpt;
    public FontFamily DisplayFont { get; init; } = new("Georgia");
    public FontWeight TitleWeight { get; init; } = FontWeights.SemiBold;
    public Visibility TrashActionsVisibility { get; init; } = Visibility.Collapsed;
    public Visibility ReorderActionsVisibility { get; init; } = Visibility.Collapsed;
}

public sealed partial class PoesisDetailPage : Page
{
    private sealed record PaperPalette(string Key, string Label, Color Bg, Color Bg2, Color Ink, Color Muted, Color Accent, bool IsLight);

    private static readonly PaperPalette[] Papers =
    {
        new("midnight_ink", "Midnight Ink", Hex("#0C1222"), Hex("#16203A"), Hex("#E8EDF7"), Hex("#92A3C4"), Hex("#7DD3FC"), false),
        new("warm_parchment", "Warm Parchment", Hex("#F5EFE0"), Hex("#EAE0CB"), Hex("#2C2318"), Hex("#73634E"), Hex("#92400E"), true),
        new("obsidian_gold", "Obsidian Gold", Hex("#0E0C0A"), Hex("#191510"), Hex("#F4EFE6"), Hex("#B7A684"), Hex("#D4AF37"), false),
        new("aurora_glass", "Aurora Glass", Hex("#0D1528"), Hex("#18243D"), Hex("#EEF6FF"), Hex("#8FB2D9"), Hex("#38BDF8"), false),
        new("rose_velvet", "Rose Velvet", Hex("#1A0E15"), Hex("#2D1924"), Hex("#F7E9EF"), Hex("#C29BAE"), Hex("#E5A0B8"), false)
    };

    private static Color Hex(string h)
    {
        h = h.TrimStart('#');
        byte r = Convert.ToByte(h.Substring(0, 2), 16);
        byte g = Convert.ToByte(h.Substring(2, 2), 16);
        byte b = Convert.ToByte(h.Substring(4, 2), 16);
        return Color.FromArgb(255, r, g, b);
    }

    private static PaperPalette FindPaper(string? key) =>
        Papers.FirstOrDefault(p => string.Equals(p.Key, key, StringComparison.OrdinalIgnoreCase)) ?? Papers[0];

    private static FontFamily? TryGetLcarsFont() =>
        Application.Current.Resources.TryGetValue("LcarsFont", out var lf) ? lf as FontFamily : null;

    private readonly IPoesisService? _poesis;
    private readonly ITagdosService? _tagdos;
    private readonly List<LocalPoesisEntry> _activeEntries = new();
    private readonly List<LocalPoesisEntry> _trashedEntries = new();
    private LocalPoesisEntry? _activeEntry;
    private LocalPoesisEntry? _previousEntryBeforeNew;
    private bool _isNewUnsavedEntry;
    private string _initialEditTitle = "";
    private string _initialEditSubtitle = "";
    private string _initialEditBody = "";
    private readonly ObservableCollection<PoesisRowItem> _visibleRows = new();
    private PoesisStyle _activeStyle = new();
    private string? _kindFilter;
    private bool _draftsOnly;
    private bool _showTrashMode;
    private bool _isReorderMode;
    private bool _isEditMode;
    private bool _isPeeking;
    private bool _suppressSelectionEvents;
    private string _voiceLocaleTag = "ro-RO";
    private bool _isZenMode;
    private bool _isRecording;
    private string _baseTextBeforeDictation = "";
    private SpeechRecognizer? _recognizer;

    public PoesisDetailPage()
    {
        InitializeComponent();
        _poesis = App.Current?.Services?.GetService<IPoesisService>();
        _tagdos = App.Current?.Services?.GetService<ITagdosService>();
    }

    private async void Page_Loaded(object sender, RoutedEventArgs e)
    {
        SkinManager.SkinChanged += OnSkinChanged;
        Daily_WinUI.Services.SettingsService.SettingsChanged += OnSettingsChanged;
        if (_poesis != null)
        {
            _poesis.DataChanged += OnDataChanged;
            await _poesis.InitializeAsync();
            await ReloadListAsync();
            _ = _poesis.SyncWithSupabaseAsync(false);
        }
        ApplySkinChrome();
    }

    private void Page_Unloaded(object sender, RoutedEventArgs e)
    {
        SkinManager.SkinChanged -= OnSkinChanged;
        Daily_WinUI.Services.SettingsService.SettingsChanged -= OnSettingsChanged;
        if (_poesis != null) _poesis.DataChanged -= OnDataChanged;
        StopSpeech();
    }

    private void OnSkinChanged(AppUiSkin _) => DispatcherQueue.TryEnqueue(ApplySkinChrome);
    private void OnSettingsChanged(Daily_WinUI.Services.AppSettings _) => DispatcherQueue.TryEnqueue(() => { ApplyFilter(); RenderActiveEntry(); ApplySkinChrome(); });
    private void OnDataChanged(object? sender, EventArgs e) => DispatcherQueue.TryEnqueue(async () => await ReloadListAsync());

    private bool GlobalVeil => Daily_WinUI.Services.SettingsService.Load().IsLoreenVeilActiveForPoesis;

    private bool EffectiveVeil(LocalPoesisEntry? entry) =>
        (GlobalVeil || entry?.IsVeiled == true) && !_isPeeking;

    private void BackButton_Click(object sender, RoutedEventArgs e)
    {
        if (App.Current?.MainWindow is MainWindow mw)
            mw.NavigateToTab(1);
        else if (Frame.CanGoBack)
            Frame.GoBack();
        else
            Frame.Navigate(typeof(MainPage));
    }

    private void ApplySkinChrome()
    {
        var isLcars = SkinManager.IsLcars;
        var p = SkinManager.CurrentPalette;
        var lcarsFont = TryGetLcarsFont();

        RootGrid.Background = new SolidColorBrush(isLcars ? Colors.Black : Hex("#070B14"));
        HeaderTitleText.Text = isLcars ? "PERSONAL LOG" : "Poesis";
        HeaderTitleText.FontFamily = isLcars && lcarsFont != null ? lcarsFont : new FontFamily("Georgia");
        HeaderTitleText.CharacterSpacing = isLcars ? 80 : 0;
        HeaderTitleText.Foreground = new SolidColorBrush(isLcars ? p.Primary : Colors.White);

        HeaderSubtitleText.Text = isLcars ? PoesisStardate.DisplayString(DateTime.UtcNow) : "Poetry, Prose & Journal";
        HeaderSubtitleText.Foreground = new SolidColorBrush(isLcars ? p.TextMuted : Color.FromArgb(160, 255, 255, 255));

        if (isLcars)
        {
            BackButton.Background = new SolidColorBrush(p.Secondary);
            BackButton.BorderThickness = new Thickness(0);
            BackButton.CornerRadius = new CornerRadius(14, 3, 3, 14);
            BackButtonIcon.Foreground = new SolidColorBrush(p.TextOnBar);

            PoesisIconBadge.Background = new SolidColorBrush(p.Primary);
            PoesisIconBadge.BorderThickness = new Thickness(0);
            PoesisIconBadge.CornerRadius = new CornerRadius(10, 3, 3, 10);
            PoesisIconGlyph.Foreground = new SolidColorBrush(p.TextOnBar);

            LcarsHeaderRule.Visibility = Visibility.Visible;
            LcarsRuleSeg1.Background = new SolidColorBrush(p.Primary);
            LcarsRuleSeg2.Background = new SolidColorBrush(p.Secondary);
            LcarsRuleSeg3.Background = new SolidColorBrush(p.Accent);
            LcarsRuleSeg4.Background = new SolidColorBrush(p.Info);
            LcarsRuleLabel.Foreground = new SolidColorBrush(p.Primary);
            if (lcarsFont != null) LcarsRuleLabel.FontFamily = lcarsFont;

            PaneDivider.Width = 3;
            PaneDivider.Fill = new SolidColorBrush(Color.FromArgb(150, p.Primary.R, p.Primary.G, p.Primary.B));
        }
        else
        {
            BackButton.Background = new SolidColorBrush(Color.FromArgb(22, 255, 255, 255));
            BackButton.BorderBrush = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255));
            BackButton.BorderThickness = new Thickness(1);
            BackButton.CornerRadius = new CornerRadius(19);
            BackButtonIcon.Foreground = new SolidColorBrush(Colors.White);

            PoesisIconBadge.Background = new SolidColorBrush(Color.FromArgb(36, 196, 181, 253));
            PoesisIconBadge.BorderBrush = new SolidColorBrush(Color.FromArgb(68, 196, 181, 253));
            PoesisIconBadge.BorderThickness = new Thickness(1);
            PoesisIconBadge.CornerRadius = new CornerRadius(19);
            PoesisIconGlyph.Foreground = new SolidColorBrush(Hex("#C4B5FD"));

            LcarsHeaderRule.Visibility = Visibility.Collapsed;
            PaneDivider.Width = 1;
            PaneDivider.Fill = new SolidColorBrush(Color.FromArgb(32, 255, 255, 255));
        }

        var showPeek = GlobalVeil || _activeEntries.Any(x => x.IsVeiled);
        LoreenPeekButton.Visibility = showPeek ? Visibility.Visible : Visibility.Collapsed;
        LoreenPeekLabel.Text = _isPeeking ? "Veil" : "Peek";
        LoreenPeekIcon.Glyph = _isPeeking ? "\uE7B3" : "\uED1A";

        FilterTrashBtn.Content = _trashedEntries.Count > 0 ? $"Trash ({_trashedEntries.Count})" : "Trash";
        TrashBanner.Visibility = _showTrashMode ? Visibility.Visible : Visibility.Collapsed;

        ApplyAlignmentButtonsUI();
        RenderActiveEntry();
    }

    private void LoreenPeekButton_Click(object sender, RoutedEventArgs e)
    {
        _isPeeking = !_isPeeking;
        ApplyFilter();
        ApplySkinChrome();
    }

    private async Task ReloadListAsync()
    {
        if (_poesis == null) return;
        var active = await _poesis.GetActiveEntriesAsync();
        var trashed = await _poesis.GetTrashedEntriesAsync();
        _activeEntries.Clear(); _activeEntries.AddRange(active);
        _trashedEntries.Clear(); _trashedEntries.AddRange(trashed);

        if (_activeEntry != null)
            _activeEntry = _activeEntries.FirstOrDefault(x => x.Id == _activeEntry.Id);
        if (_activeEntry == null && !_showTrashMode && _activeEntries.Count > 0)
            SelectEntry(_activeEntries[0], enterEdit: false);

        ApplyFilter();
        ApplySkinChrome();
    }

    private void ApplyFilter()
    {
        var isLcars = SkinManager.IsLcars;
        var q = (SearchBox.Text ?? "").Trim().ToLowerInvariant();
        var source = _showTrashMode ? _trashedEntries : _activeEntries;
        var filtered = source.Where(e =>
            (_showTrashMode || ((_kindFilter == null || e.EntryKind == _kindFilter) && (!_draftsOnly || e.IsDraft))) &&
            (q.Length == 0 || e.Title.ToLowerInvariant().Contains(q) || e.Body.ToLowerInvariant().Contains(q))
        ).Select(e =>
        {
            var veiled = EffectiveVeil(e);
            return new PoesisRowItem
            {
                Entry = e,
                KindLabel = isLcars ? e.LcarsKindLabel : char.ToUpperInvariant(e.EntryKind[0]) + e.EntryKind[1..],
                DateLabel = isLcars ? $"SD {e.Stardate}" : e.WrittenAtUtc.ToString("dd MMM"),
                DisplayFont = veiled ? LoreenVeilHelper.LoreenFont : new FontFamily("Georgia"),
                TitleWeight = veiled ? FontWeights.Normal : FontWeights.SemiBold,
                TrashActionsVisibility = _showTrashMode ? Visibility.Visible : Visibility.Collapsed,
                ReorderActionsVisibility = (!_showTrashMode && _isReorderMode) ? Visibility.Visible : Visibility.Collapsed
            };
        }).ToList();

        _visibleRows.Clear();
        foreach (var row in filtered) _visibleRows.Add(row);
        if (EntriesListView.ItemsSource == null) EntriesListView.ItemsSource = _visibleRows;
        EntriesListView.CanReorderItems = !_showTrashMode;
        EntriesListView.AllowDrop = !_showTrashMode;
        HighlightFilterChips();
    }

    private void HighlightFilterChips()
    {
        var accent = new SolidColorBrush(SkinManager.IsLcars ? SkinManager.CurrentPalette.Primary : Hex("#C4B5FD"));
        var dim = new SolidColorBrush(Color.FromArgb(20, 255, 255, 255));
        var onAccent = new SolidColorBrush(Colors.Black);
        var white = new SolidColorBrush(Colors.White);

        void StyleBtn(Button b, bool active, bool isDanger = false)
        {
            b.Background = active ? (isDanger ? new SolidColorBrush(Hex("#EF4444")) : accent) : dim;
            b.Foreground = active ? (isDanger ? white : onAccent) : white;
        }
        StyleBtn(FilterAllBtn, !_showTrashMode && !_draftsOnly && _kindFilter == null);
        StyleBtn(FilterPoemBtn, !_showTrashMode && _kindFilter == "poem");
        StyleBtn(FilterProseBtn, !_showTrashMode && _kindFilter == "prose");
        StyleBtn(FilterJournalBtn, !_showTrashMode && _kindFilter == "journal");
        StyleBtn(FilterDraftsBtn, !_showTrashMode && _draftsOnly);
        StyleBtn(FilterTrashBtn, _showTrashMode, isDanger: true);
        StyleBtn(ReorderToggleBtn, !_showTrashMode && _isReorderMode);
        FilterDraftsBtn.Content = _activeEntries.Any(e => e.IsDraft) ? $"Drafts ({_activeEntries.Count(e => e.IsDraft)})" : "Drafts";
    }

    private void SelectEntry(LocalPoesisEntry entry, bool enterEdit)
    {
        _suppressSelectionEvents = true;
        _activeEntry = entry;
        _activeStyle = entry.ParseStyle();
        _isEditMode = enterEdit;

        TitleBox.Text = entry.Title;
        SubtitleBox.Text = entry.Subtitle;
        BodyBox.Text = entry.Body;
        if (enterEdit && !_isNewUnsavedEntry)
        {
            _initialEditTitle = entry.Title;
            _initialEditSubtitle = entry.Subtitle;
            _initialEditBody = entry.Body;
        }
        DetailKindText.Text = entry.LcarsKindLabel;
        DetailStardateText.Text = PoesisStardate.DisplayString(entry.WrittenAtUtc);
        KindCombo.SelectedIndex = entry.EntryKind switch { "prose" => 1, "journal" => 2, _ => 0 };
        PaperCombo.SelectedIndex = Math.Max(0, Array.FindIndex(Papers, p => string.Equals(p.Key, _activeStyle.Paper, StringComparison.OrdinalIgnoreCase)));
        _suppressSelectionEvents = false;

        ApplyAlignmentButtonsUI();
        UpdateMetrics();
        RenderActiveEntry();
    }

    private void RenderActiveEntry()
    {
        var isLcars = SkinManager.IsLcars;
        var paper = FindPaper(_activeStyle.Paper);
        var bg = isLcars ? Colors.Black : paper.Bg;
        var bg2 = isLcars ? SkinManager.CurrentPalette.SurfaceElevated : paper.Bg2;
        var ink = isLcars ? Colors.White : paper.Ink;
        var muted = isLcars ? SkinManager.CurrentPalette.TextMuted : paper.Muted;
        var accent = isLcars ? SkinManager.CurrentPalette.Primary : paper.Accent;

        FolioSurfaceBorder.Background = new LinearGradientBrush
        {
            StartPoint = new Windows.Foundation.Point(0, 0),
            EndPoint = new Windows.Foundation.Point(0, 1),
            GradientStops = { new GradientStop { Color = bg, Offset = 0 }, new GradientStop { Color = bg2, Offset = 1 } }
        };
        FolioSurfaceBorder.BorderBrush = new SolidColorBrush(Color.FromArgb((byte)(isLcars ? 140 : 60), accent.R, accent.G, accent.B));

        var veiled = EffectiveVeil(_activeEntry);
        var font = veiled ? LoreenVeilHelper.LoreenFont : (_activeStyle.Font == "mono" ? new FontFamily("Consolas") : new FontFamily("Georgia"));
        var textAlign = _activeStyle.Align switch
        {
            "center" => TextAlignment.Center,
            "trailing" => TextAlignment.Right,
            _ => TextAlignment.Left
        };
        var hAlign = _activeStyle.Align switch
        {
            "center" => HorizontalAlignment.Center,
            "trailing" => HorizontalAlignment.Right,
            _ => HorizontalAlignment.Left
        };

        // Update Mode Toggle UI
        ReaderScrollView.Visibility = _isEditMode ? Visibility.Collapsed : Visibility.Visible;
        EditorContainer.Visibility = _isEditMode ? Visibility.Visible : Visibility.Collapsed;
        AddLineBtn.Visibility = _isEditMode ? Visibility.Visible : Visibility.Collapsed;
        AddStanzaBtn.Visibility = _isEditMode ? Visibility.Visible : Visibility.Collapsed;
        VoiceCommandsCheck.Visibility = _isEditMode ? Visibility.Visible : Visibility.Collapsed;
        CancelEditButton.Visibility = _isEditMode ? Visibility.Visible : Visibility.Collapsed;
        SaveDraftButton.Visibility = _isEditMode ? Visibility.Visible : Visibility.Collapsed;
        ModeToggleButton.Content = _isEditMode ? "Folio" : "Edit";

        // Editor styling (always applies active Loreen font & alignment, NO italic when veiled!)
        TitleBox.FontFamily = font;
        TitleBox.Foreground = new SolidColorBrush(ink);
        TitleBox.TextAlignment = textAlign;
        SubtitleBox.FontFamily = font;
        SubtitleBox.FontStyle = veiled ? TextFontStyle.Normal : TextFontStyle.Italic;
        SubtitleBox.Foreground = new SolidColorBrush(muted);
        SubtitleBox.TextAlignment = textAlign;
        BodyBox.FontFamily = font;
        BodyBox.Foreground = new SolidColorBrush(ink);
        BodyBox.TextAlignment = textAlign;

        // Styled Reading View
        ReaderTitleText.Text = _activeEntry?.DisplayTitle ?? (isLcars ? "SELECT A PERSONAL LOG" : "Select an entry or click New Entry");
        ReaderTitleText.FontFamily = font;
        ReaderTitleText.FontWeight = veiled ? FontWeights.Normal : FontWeights.Bold;
        ReaderTitleText.Foreground = new SolidColorBrush(ink);
        ReaderTitleText.TextAlignment = textAlign;

        var sub = (_activeEntry?.Subtitle ?? "").Trim();
        ReaderSubtitleText.Visibility = string.IsNullOrEmpty(sub) ? Visibility.Collapsed : Visibility.Visible;
        ReaderSubtitleText.Text = sub;
        ReaderSubtitleText.FontFamily = font;
        ReaderSubtitleText.FontStyle = veiled ? TextFontStyle.Normal : TextFontStyle.Italic;
        ReaderSubtitleText.Foreground = new SolidColorBrush(muted);
        ReaderSubtitleText.TextAlignment = textAlign;

        ReaderAccentRule.Fill = new SolidColorBrush(accent);
        ReaderAccentRule.HorizontalAlignment = hAlign;

        ReaderBodyPanel.Children.Clear();
        var bodyText = (_activeEntry?.Body ?? "").Replace("\r\n", "\n");
        var blocks = bodyText.Split("\n\n", StringSplitOptions.RemoveEmptyEntries).Select(s => s.Trim()).Where(s => s.Length > 0).ToList();
        for (int i = 0; i < blocks.Count; i++)
        {
            var tb = new TextBlock
            {
                Text = blocks[i],
                FontFamily = font,
                FontSize = _activeStyle.FontSize == "large" ? 21 : (_activeStyle.FontSize == "small" ? 15.5 : 18),
                LineHeight = _activeStyle.FontSize == "large" ? 31 : 27,
                Foreground = new SolidColorBrush(ink),
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = textAlign
            };
            ReaderBodyPanel.Children.Add(tb);
            if (_activeEntry?.EntryKind == "poem" && _activeStyle.StanzaDivider && i < blocks.Count - 1)
            {
                ReaderBodyPanel.Children.Add(new TextBlock
                {
                    Text = "✦",
                    FontSize = 11,
                    Foreground = new SolidColorBrush(accent),
                    HorizontalAlignment = hAlign,
                    Margin = new Thickness(0, 2, 0, 2)
                });
            }
        }

        UpdateMetrics();
    }

    private void ApplyAlignmentButtonsUI()
    {
        var accent = new SolidColorBrush(SkinManager.IsLcars ? SkinManager.CurrentPalette.Primary : Hex("#C4B5FD"));
        var transparent = new SolidColorBrush(Colors.Transparent);
        void Mark(Button b, bool active)
        {
            b.Background = active ? accent : transparent;
            if (b.Content is FontIcon fi) fi.Foreground = new SolidColorBrush(active ? Colors.Black : Colors.White);
        }
        Mark(AlignLeftBtn, _activeStyle.Align == "leading");
        Mark(AlignCenterBtn, _activeStyle.Align == "center");
        Mark(AlignRightBtn, _activeStyle.Align == "trailing");
    }

    private async void SetAlignment(string align)
    {
        _activeStyle.Align = align;
        ApplyAlignmentButtonsUI();
        if (_activeEntry != null)
        {
            _activeEntry.StyleJson = JsonSerializer.Serialize(_activeStyle);
            RenderActiveEntry();
            if (_poesis != null && !_isEditMode)
                await _poesis.UpsertEntryAsync(_activeEntry, immediatePush: true);
        }
    }

    private void AlignLeft_Click(object sender, RoutedEventArgs e) => SetAlignment("leading");
    private void AlignCenter_Click(object sender, RoutedEventArgs e) => SetAlignment("center");
    private void AlignRight_Click(object sender, RoutedEventArgs e) => SetAlignment("trailing");

    private async void PaperCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressSelectionEvents) return;
        if (PaperCombo.SelectedItem is ComboBoxItem item && item.Tag is string key)
        {
            _activeStyle.Paper = key;
            if (_activeEntry != null)
            {
                _activeEntry.StyleJson = JsonSerializer.Serialize(_activeStyle);
                RenderActiveEntry();
                if (_poesis != null && !_isEditMode)
                    await _poesis.UpsertEntryAsync(_activeEntry, immediatePush: true);
            }
        }
    }

    private void ModeToggleButton_Click(object sender, RoutedEventArgs e)
    {
        if (_isEditMode && _activeEntry != null)
        {
            _activeEntry.Title = TitleBox.Text ?? "";
            _activeEntry.Subtitle = SubtitleBox.Text ?? "";
            _activeEntry.Body = BodyBox.Text ?? "";
            _activeEntry.EntryKind = GetSelectedKind();
            _activeEntry.StyleJson = JsonSerializer.Serialize(_activeStyle);
        }
        else if (!_isEditMode && _activeEntry != null)
        {
            _initialEditTitle = _activeEntry.Title;
            _initialEditSubtitle = _activeEntry.Subtitle;
            _initialEditBody = _activeEntry.Body;
        }
        _isEditMode = !_isEditMode;
        RenderActiveEntry();
    }

    private void UpdateMetrics()
    {
        var kind = GetSelectedKind();
        var body = _isEditMode ? (BodyBox.Text ?? "") : (_activeEntry?.Body ?? "");
        MetricsText.Text = kind == "poem"
            ? $"{PoesisFormattingEngine.CountVerses(body)} verses · {PoesisFormattingEngine.ComputeStanzaCount(body)} stanzas"
            : $"{PoesisFormattingEngine.ComputeWordCount(body)} words";
    }

    private string GetSelectedKind() => KindCombo.SelectedIndex switch { 1 => "prose", 2 => "journal", _ => "poem" };

    private void EntriesListView_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_showTrashMode) return;
        if (EntriesListView.SelectedItem is PoesisRowItem row)
            SelectEntry(row.Entry, enterEdit: false);
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e) => ApplyFilter();
    private void FilterAll_Click(object sender, RoutedEventArgs e) { _showTrashMode = false; _draftsOnly = false; _kindFilter = null; ApplyFilter(); ApplySkinChrome(); }
    private void FilterPoem_Click(object sender, RoutedEventArgs e) { _showTrashMode = false; _draftsOnly = false; _kindFilter = "poem"; ApplyFilter(); ApplySkinChrome(); }
    private void FilterProse_Click(object sender, RoutedEventArgs e) { _showTrashMode = false; _draftsOnly = false; _kindFilter = "prose"; ApplyFilter(); ApplySkinChrome(); }
    private void FilterJournal_Click(object sender, RoutedEventArgs e) { _showTrashMode = false; _draftsOnly = false; _kindFilter = "journal"; ApplyFilter(); ApplySkinChrome(); }
    private void FilterDrafts_Click(object sender, RoutedEventArgs e) { _showTrashMode = false; _draftsOnly = !_draftsOnly; ApplyFilter(); ApplySkinChrome(); }
    private void FilterTrash_Click(object sender, RoutedEventArgs e) { _showTrashMode = !_showTrashMode; if (_showTrashMode) _isReorderMode = false; ApplyFilter(); ApplySkinChrome(); }
    private void ReorderToggleBtn_Click(object sender, RoutedEventArgs e) { _isReorderMode = !_isReorderMode; ApplyFilter(); }

    private async void EntriesListView_DragItemsCompleted(ListViewBase sender, DragItemsCompletedEventArgs args)
    {
        if (_poesis == null || _showTrashMode) return;
        if (args.Items.FirstOrDefault() is not PoesisRowItem moved) return;
        var visIds = _visibleRows.Select(r => r.Id).ToList();
        var toIndex = visIds.IndexOf(moved.Id);
        if (toIndex < 0) return;
        await _poesis.ReorderEntryAsync(visIds, moved.Id, toIndex);
    }

    private async void MoveRowUp_Click(object sender, RoutedEventArgs e)
    {
        if (_poesis == null || sender is not Button btn || btn.Tag is not string id) return;
        var visIds = _visibleRows.Select(r => r.Id).ToList();
        var idx = visIds.IndexOf(id);
        if (idx <= 0) return;
        await _poesis.ReorderEntryAsync(visIds, id, idx - 1);
    }

    private async void MoveRowDown_Click(object sender, RoutedEventArgs e)
    {
        if (_poesis == null || sender is not Button btn || btn.Tag is not string id) return;
        var visIds = _visibleRows.Select(r => r.Id).ToList();
        var idx = visIds.IndexOf(id);
        if (idx < 0 || idx >= visIds.Count - 1) return;
        await _poesis.ReorderEntryAsync(visIds, id, idx + 1);
    }

    private void KindCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressSelectionEvents || _activeEntry == null) return;
        _activeEntry.EntryKind = GetSelectedKind();
        DetailKindText.Text = _activeEntry.LcarsKindLabel;
        RenderActiveEntry();
    }

    private void BodyBox_TextChanged(object sender, TextChangedEventArgs e) => UpdateMetrics();
    private void AddLine_Click(object sender, RoutedEventArgs e) { BodyBox.Text += "\n"; }
    private void AddStanza_Click(object sender, RoutedEventArgs e) { BodyBox.Text += "\n\n"; }

    private void ZenButton_Click(object sender, RoutedEventArgs e)
    {
        _isZenMode = !_isZenMode;
        ListColumnDef.Width = _isZenMode ? new GridLength(0) : new GridLength(320);
        PaneDivider.Visibility = _isZenMode ? Visibility.Collapsed : Visibility.Visible;
        ZenButton.Content = _isZenMode ? "List" : "Focus";
    }

    private async void SyncButton_Click(object sender, RoutedEventArgs e)
    {
        if (_poesis == null) return;
        ShowStatus("Syncing...");
        await _poesis.SyncWithSupabaseAsync(true);
        await ReloadListAsync();
        ShowStatus("Synced");
    }

    private void NewEntryButton_Click(object sender, RoutedEventArgs e)
    {
        _showTrashMode = false;
        _previousEntryBeforeNew = _activeEntry;
        _isNewUnsavedEntry = true;
        var now = DateTime.UtcNow.ToString("O");
        var kind = _kindFilter ?? "poem";
        var style = PoesisStyle.DefaultFor(kind);
        var entry = new LocalPoesisEntry
        {
            EntryKind = kind,
            Language = _voiceLocaleTag.StartsWith("en") ? "en" : "ro",
            StyleJson = JsonSerializer.Serialize(style),
            WrittenAtIso = now,
            CreatedAtIso = now,
            UpdatedAtIso = now
        };
        _initialEditTitle = ""; _initialEditSubtitle = ""; _initialEditBody = "";
        SelectEntry(entry, enterEdit: true);
        BodyBox.Focus(FocusState.Programmatic);
    }

    private async void CancelEditButton_Click(object sender, RoutedEventArgs e)
    {
        StopSpeech();
        var t = TitleBox.Text ?? "";
        var s = SubtitleBox.Text ?? "";
        var b = BodyBox.Text ?? "";
        var hasContent = !string.IsNullOrWhiteSpace(t) || !string.IsNullOrWhiteSpace(s) || !string.IsNullOrWhiteSpace(b);
        var changed = _isNewUnsavedEntry ? hasContent : (t != _initialEditTitle || s != _initialEditSubtitle || b != _initialEditBody);

        if (changed)
        {
            var dlg = new ContentDialog
            {
                XamlRoot = XamlRoot,
                Title = "Save changes before closing?",
                Content = _isNewUnsavedEntry ? "This new entry has not been saved yet." : "You have unsaved edits.",
                PrimaryButtonText = "Save as Draft",
                SecondaryButtonText = "Discard",
                CloseButtonText = "Keep Editing",
                DefaultButton = ContentDialogButton.Close
            };
            var res = await dlg.ShowAsync();
            if (res == ContentDialogResult.Primary)
            {
                await SaveCurrentEntryAsync(isDraft: true);
                return;
            }
            if (res != ContentDialogResult.Secondary) return;
        }

        if (_isNewUnsavedEntry)
        {
            _isNewUnsavedEntry = false;
            _activeEntry = _previousEntryBeforeNew;
            _previousEntryBeforeNew = null;
            if (_activeEntry != null) SelectEntry(_activeEntry, enterEdit: false);
            else { _isEditMode = false; RenderActiveEntry(); }
        }
        else
        {
            _isEditMode = false;
            if (_activeEntry != null) SelectEntry(_activeEntry, enterEdit: false);
            else RenderActiveEntry();
        }
    }

    private async void SaveDraftButton_Click(object sender, RoutedEventArgs e) => await SaveCurrentEntryAsync(isDraft: true);

    private async void SaveButton_Click(object sender, RoutedEventArgs e) => await SaveCurrentEntryAsync(isDraft: false);

    private async Task SaveCurrentEntryAsync(bool isDraft)
    {
        if (_poesis == null) return;
        _activeEntry ??= new LocalPoesisEntry();
        if (_isEditMode)
        {
            _activeEntry.Title = TitleBox.Text ?? "";
            _activeEntry.Subtitle = SubtitleBox.Text ?? "";
            _activeEntry.Body = BodyBox.Text ?? "";
        }
        _activeEntry.EntryKind = GetSelectedKind();
        _activeEntry.StyleJson = JsonSerializer.Serialize(_activeStyle);
        _activeEntry.IsDraft = isDraft;
        await _poesis.UpsertEntryAsync(_activeEntry, immediatePush: true);
        _isNewUnsavedEntry = false;
        _previousEntryBeforeNew = null;
        _isEditMode = false;
        await ReloadListAsync();
        ShowStatus(isDraft ? "Saved as Draft" : "Saved & queued for Supabase sync");
    }

    private async void ToggleVeilButton_Click(object sender, RoutedEventArgs e)
    {
        if (_activeEntry == null || _poesis == null) return;
        await _poesis.ToggleVeiledAsync(_activeEntry.Id);
        _activeEntry.IsVeiled = !_activeEntry.IsVeiled;
        ApplyFilter();
        ApplySkinChrome();
    }

    private async void DeleteButton_Click(object sender, RoutedEventArgs e)
    {
        if (_activeEntry == null || _poesis == null) return;
        await _poesis.SoftDeleteEntryAsync(_activeEntry.Id);
        _activeEntry = null;
        TitleBox.Text = ""; SubtitleBox.Text = ""; BodyBox.Text = "";
        await ReloadListAsync();
        ShowStatus("Moved to Trash");
    }

    private async void RestoreRow_Click(object sender, RoutedEventArgs e)
    {
        if (_poesis == null || sender is not Button btn || btn.Tag is not string id) return;
        await _poesis.RestoreEntryAsync(id);
        await ReloadListAsync();
        ShowStatus("Restored from Trash");
    }

    private async void HardDeleteRow_Click(object sender, RoutedEventArgs e)
    {
        if (_poesis == null || sender is not Button btn || btn.Tag is not string id) return;
        var dlg = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = "Delete Forever?",
            Content = "This entry will be permanently deleted from this device and Supabase.",
            PrimaryButtonText = "Delete Forever",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close
        };
        if (await dlg.ShowAsync() == ContentDialogResult.Primary)
        {
            await _poesis.PermanentlyDeleteEntryAsync(id);
            await ReloadListAsync();
            ShowStatus("Deleted forever");
        }
    }

    private async void EmptyTrash_Click(object sender, RoutedEventArgs e)
    {
        if (_poesis == null || _trashedEntries.Count == 0) return;
        var dlg = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = "Empty Trash?",
            Content = $"Permanently delete all {_trashedEntries.Count} trashed entries?",
            PrimaryButtonText = "Empty Trash",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close
        };
        if (await dlg.ShowAsync() == ContentDialogResult.Primary)
        {
            await _poesis.EmptyTrashAsync();
            await ReloadListAsync();
            ShowStatus("Trash emptied");
        }
    }

    private async void SendTagdosButton_Click(object sender, RoutedEventArgs e)
    {
        if (_tagdos == null || _activeEntry == null) return;
        await _tagdos.CreateQuickNoteAsync(_activeEntry.DisplayTitle, _activeEntry.Body);
        ShowStatus("Sent to TagDoS Notes");
    }

    private async void ExportCardButton_Click(object sender, RoutedEventArgs e)
    {
        if (_activeEntry == null) return;
        var selectedPaper = _activeStyle.Paper;
        var selectedAlign = _activeStyle.Align;
        var selectedAspect = "auto";
        var useLcarsCard = false;
        var showStardate = SkinManager.IsLcars;

        var cardBorder = new Border { CornerRadius = new CornerRadius(18), Padding = new Thickness(26) };
        void RefreshCard()
        {
            var paper = FindPaper(selectedPaper);
            var bg = useLcarsCard ? Colors.Black : paper.Bg;
            var bg2 = useLcarsCard ? Hex("#101725") : paper.Bg2;
            var ink = useLcarsCard ? Colors.White : paper.Ink;
            var muted = useLcarsCard ? Hex("#A0AEC0") : paper.Muted;
            var accent = useLcarsCard ? SkinManager.CurrentPalette.Primary : paper.Accent;
            var tAlign = selectedAlign switch { "center" => TextAlignment.Center, "trailing" => TextAlignment.Right, _ => TextAlignment.Left };
            var hAlign = selectedAlign switch { "center" => HorizontalAlignment.Center, "trailing" => HorizontalAlignment.Right, _ => HorizontalAlignment.Left };

            var rawBody = (_isEditMode ? BodyBox.Text : _activeEntry.Body) ?? "";
            var maxChars = (rawBody + "\n" + (_activeEntry.Subtitle ?? ""))
                .Split('\n').Select(l => l.Trim().Length).DefaultIfEmpty(20).Max();
            double cardW = selectedAspect switch
            {
                "4:5" => 352,
                "1:1" => 372,
                _ => maxChars <= 20 ? 296 : (maxChars <= 30 ? 326 : (maxChars <= 42 ? 358 : 392))
            };
            cardBorder.Width = cardW;
            cardBorder.MinHeight = selectedAspect switch { "4:5" => 440, "1:1" => 372, _ => 0 };

            cardBorder.Background = new LinearGradientBrush
            {
                StartPoint = new Windows.Foundation.Point(0, 0),
                EndPoint = new Windows.Foundation.Point(1, 1),
                GradientStops = { new GradientStop { Color = bg, Offset = 0 }, new GradientStop { Color = bg2, Offset = 1 } }
            };
            cardBorder.BorderBrush = new SolidColorBrush(Color.FromArgb((byte)(useLcarsCard ? 190 : 90), accent.R, accent.G, accent.B));
            cardBorder.BorderThickness = new Thickness(useLcarsCard ? 2 : 1);

            var stack = new StackPanel { Spacing = 14 };
            var header = new Grid();
            header.Children.Add(new TextBlock
            {
                Text = useLcarsCard ? $"PERSONAL LOG // {_activeEntry.LcarsKindLabel}" : $"Poesis · {_activeEntry.EntryKind}",
                FontSize = 10.5, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(accent)
            });
            if (showStardate)
            {
                header.Children.Add(new TextBlock
                {
                    Text = $"SD {_activeEntry.Stardate}",
                    FontSize = 10, FontFamily = new FontFamily("Consolas"),
                    Foreground = new SolidColorBrush(muted), HorizontalAlignment = HorizontalAlignment.Right
                });
            }
            stack.Children.Add(header);
            stack.Children.Add(new Rectangle { Width = 46, Height = 2, Fill = new SolidColorBrush(accent), HorizontalAlignment = hAlign });
            stack.Children.Add(new TextBlock
            {
                Text = _activeEntry.DisplayTitle,
                FontSize = 24, FontWeight = FontWeights.Bold, FontFamily = new FontFamily("Georgia"),
                Foreground = new SolidColorBrush(ink), TextWrapping = TextWrapping.Wrap, TextAlignment = tAlign
            });
            if (!string.IsNullOrWhiteSpace(_activeEntry.Subtitle))
            {
                stack.Children.Add(new TextBlock
                {
                    Text = _activeEntry.Subtitle,
                    FontSize = 13, LineHeight = 19, FontStyle = TextFontStyle.Italic, FontFamily = new FontFamily("Georgia"),
                    Foreground = new SolidColorBrush(muted), TextWrapping = TextWrapping.Wrap, TextAlignment = tAlign
                });
            }
            stack.Children.Add(new TextBlock
            {
                Text = rawBody.Length > 1200 ? rawBody[..1200] + "…" : rawBody,
                FontSize = 16, LineHeight = 24, FontFamily = new FontFamily("Georgia"),
                Foreground = new SolidColorBrush(ink), TextWrapping = TextWrapping.Wrap, TextAlignment = tAlign
            });
            var ctx = _activeEntry.ParseContextMeta()?.SummaryLine();
            if (!string.IsNullOrWhiteSpace(ctx))
            {
                stack.Children.Add(new TextBlock
                {
                    Text = ctx, FontSize = 10, FontStyle = TextFontStyle.Italic, FontFamily = new FontFamily("Georgia"),
                    Foreground = new SolidColorBrush(muted), TextAlignment = tAlign, Margin = new Thickness(0, 6, 0, 0)
                });
            }
            cardBorder.Child = stack;
        }
        RefreshCard();

        var styleRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        var paperBtn = new Button { Content = "Paper" };
        var lcarsBtn = new Button { Content = "LCARS" };
        paperBtn.Click += (_, _) => { useLcarsCard = false; RefreshCard(); };
        lcarsBtn.Click += (_, _) => { useLcarsCard = true; RefreshCard(); };
        styleRow.Children.Add(paperBtn);
        styleRow.Children.Add(lcarsBtn);

        var aspAuto = new Button { Content = "Auto" };
        var asp45 = new Button { Content = "4:5" };
        var asp11 = new Button { Content = "1:1" };
        aspAuto.Click += (_, _) => { selectedAspect = "auto"; RefreshCard(); };
        asp45.Click += (_, _) => { selectedAspect = "4:5"; RefreshCard(); };
        asp11.Click += (_, _) => { selectedAspect = "1:1"; RefreshCard(); };
        styleRow.Children.Add(aspAuto);
        styleRow.Children.Add(asp45);
        styleRow.Children.Add(asp11);

        var alignL = new Button { Content = "L" };
        var alignC = new Button { Content = "C" };
        var alignR = new Button { Content = "R" };
        alignL.Click += (_, _) => { selectedAlign = "leading"; RefreshCard(); };
        alignC.Click += (_, _) => { selectedAlign = "center"; RefreshCard(); };
        alignR.Click += (_, _) => { selectedAlign = "trailing"; RefreshCard(); };
        styleRow.Children.Add(alignL);
        styleRow.Children.Add(alignC);
        styleRow.Children.Add(alignR);

        var paperCombo = new ComboBox { MinWidth = 140 };
        foreach (var p in Papers) paperCombo.Items.Add(new ComboBoxItem { Content = p.Label, Tag = p.Key });
        paperCombo.SelectedIndex = Math.Max(0, Array.FindIndex(Papers, p => p.Key == selectedPaper));
        paperCombo.SelectionChanged += (_, _) =>
        {
            if (paperCombo.SelectedItem is ComboBoxItem ci && ci.Tag is string k) { selectedPaper = k; useLcarsCard = false; RefreshCard(); }
        };

        var root = new StackPanel { Spacing = 12 };
        root.Children.Add(new ScrollViewer { MaxHeight = 460, Content = cardBorder });
        root.Children.Add(styleRow);
        root.Children.Add(paperCombo);

        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = "Export Poem Card",
            Content = root,
            PrimaryButtonText = "Save PNG",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary
        };

        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
        {
            try
            {
                var rtb = new RenderTargetBitmap();
                await rtb.RenderAsync(cardBorder);
                var pixels = await rtb.GetPixelsAsync();
                var folder = await KnownFolders.PicturesLibrary.CreateFolderAsync("PoesisCards", CreationCollisionOption.OpenIfExists);
                var file = await folder.CreateFileAsync($"Poesis_{DateTime.Now:yyyyMMdd_HHmmss}.png", CreationCollisionOption.GenerateUniqueName);
                using var stream = await file.OpenAsync(FileAccessMode.ReadWrite);
                var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, stream);
                encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, (uint)rtb.PixelWidth, (uint)rtb.PixelHeight, 96, 96, pixels.ToArray());
                await encoder.FlushAsync();
                ShowStatus($"Saved Poem Card → Pictures\\PoesisCards\\{file.Name}");
            }
            catch (Exception ex)
            {
                ShowStatus($"Export failed: {ex.Message}");
            }
        }
    }

    private void LangToggleButton_Click(object sender, RoutedEventArgs e)
    {
        _voiceLocaleTag = _voiceLocaleTag.StartsWith("en") ? "ro-RO" : "en-US";
        LangToggleButton.Content = _voiceLocaleTag.StartsWith("en") ? "EN" : "RO";
    }

    private async void DictateButton_Click(object sender, RoutedEventArgs e)
    {
        if (!_isEditMode)
        {
            _isEditMode = true;
            RenderActiveEntry();
        }
        if (_isRecording) { StopSpeech(); return; }

        var supported = SpeechRecognizer.SupportedTopicLanguages
            .FirstOrDefault(l => l.LanguageTag.StartsWith(_voiceLocaleTag[..2], StringComparison.OrdinalIgnoreCase));
        if (supported == null)
        {
            BodyBox.Focus(FocusState.Programmatic);
            VoiceStatusText.Text = $"Press Win+H for native Windows 11 {_voiceLocaleTag} Voice Typing";
            return;
        }
        try
        {
            _baseTextBeforeDictation = (BodyBox.Text ?? "").TrimEnd();
            _recognizer = new SpeechRecognizer(supported);
            await _recognizer.CompileConstraintsAsync();
            _recognizer.ContinuousRecognitionSession.ResultGenerated += (_, args) =>
            {
                var raw = args.Result?.Text?.Trim();
                if (string.IsNullOrEmpty(raw)) return;
                var processed = PoesisFormattingEngine.ProcessVoiceTranscript(raw, VoiceCommandsCheck.IsChecked == true);
                DispatcherQueue.TryEnqueue(() =>
                {
                    var sep = GetSelectedKind() == "poem" ? "\n" : " ";
                    BodyBox.Text = string.IsNullOrEmpty(_baseTextBeforeDictation) ? processed : $"{_baseTextBeforeDictation}{sep}{processed}";
                    _baseTextBeforeDictation = BodyBox.Text;
                });
            };
            _isRecording = true;
            DictateButton.Content = "Stop";
            VoiceStatusText.Text = $"Listening ({supported.LanguageTag})...";
            await _recognizer.ContinuousRecognitionSession.StartAsync();
        }
        catch
        {
            StopSpeech();
            BodyBox.Focus(FocusState.Programmatic);
            VoiceStatusText.Text = "Press Win+H to use Windows 11 Voice Typing";
        }
    }

    private void StopSpeech()
    {
        _isRecording = false;
        DictateButton.Content = "Dictate";
        VoiceStatusText.Text = "";
        try { _recognizer?.Dispose(); } catch { }
        _recognizer = null;
    }

    private void ShowStatus(string msg) => StatusToastText.Text = msg;
}
