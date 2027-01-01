using System.Text.Json;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Daily.Linux.Controls;
using Daily.Linux.Services;
using Daily.Models;
using Daily.Services;
using Microsoft.Extensions.DependencyInjection;
using SkiaSharp;

namespace Daily.Linux.Views;

/// <summary>
/// True macOS-parity Poesis Literary Folio Studio matching PoesisMainView.swift,
/// PoesisFolioReaderView.swift, PoesisEditorSheet.swift, and PoesisPoemCardRenderer.swift.
/// </summary>
public partial class PoesisView : UserControl
{
    private sealed record PaperThemeSpec(string Key, string Label, string Bg1, string Bg2, string Ink, string Muted, string Accent, bool IsLight);

    private static readonly PaperThemeSpec[] PaperThemes =
    [
        new("midnight_ink", "Midnight", "#0B1020", "#131C33", "#E8EDF7", "#92A3C4", "#7DD3FC", false),
        new("warm_parchment", "Parchment", "#F5EFE1", "#EAE0CB", "#2C2318", "#73634E", "#92400E", true),
        new("obsidian_gold", "Obsidian", "#0D0B09", "#191510", "#F4EFE6", "#B7A684", "#D4AF37", false),
        new("aurora_glass", "Aurora", "#0F172A", "#18243D", "#EEF6FF", "#8FB2D9", "#38BDF8", false),
        new("rose_velvet", "Velvet", "#1E1218", "#2D1924", "#F7E9EF", "#C29BAE", "#E5A0B8", false)
    ];

    private static readonly string[] CollectionPalette = ["#C4B5FD", "#7DD3FC", "#34D399", "#FBBF24", "#F472B6", "#FB7185", "#60A5FA", "#94A3B8"];
    private static readonly string[] MoodOptions = ["Serene", "Melancholic", "Radiant", "Nocturnal", "Reflective"];

    private readonly IPoesisService _poesis;
    private AppUiSkin _skin = AppUiSkin.LiquidGlass;
    private List<LocalPoesisEntry> _activeEntries = [];
    private List<LocalPoesisEntry> _trashedEntries = [];
    private List<LocalPoesisCollection> _collections = [];
    private LocalPoesisEntry? _selected;

    private string _filter = "all"; // "all"|"poem"|"prose"|"journal"|"drafts"|"favorites"|"trash"
    private string? _selectedCollectionId;
    private bool _isPeeking;
    private bool _isZenMode;
    private bool _isFullStudio;
    private bool _isReorderMode;
    private bool _isCompactPane;
    private bool _compactShowingReader;
    private bool _loaded;

    // Editor state
    private LocalPoesisEntry? _editingEntry;
    private string _editorKind = "poem";
    private string _editorPaper = "midnight_ink";
    private string? _editorMood;
    private bool _suppressEditorStyle;
    private (string Title, string Subtitle, string Body) _editorInitialSnapshot;
    private bool _cancelConfirmArmed;
    private bool _emptyTrashConfirmArmed;
    private readonly HashSet<string> _deleteForeverArmedIds = new();
    private DateTime _lastAutoSyncUtc = DateTime.MinValue;

    // Export preview state
    private string _exportPaper = "midnight_ink";
    private string _exportAlign = "center";
    private string _exportAspect = "auto"; // "auto"|"4:5"|"1:1"
    private string _newCollectionColor = "#C4B5FD";
    private DispatcherTimer? _toastTimer;

    public event Action? NavigateBackRequested;
    public event Action<bool>? FullStudioModeChanged;
    public event Action<string, string>? SendToTagdosRequested;

    public PoesisView()
    {
        InitializeComponent();
        _poesis = App.Services.GetRequiredService<IPoesisService>();
        _poesis.DataChanged += (_, _) => Dispatcher.UIThread.Post(() => _ = ReloadLocalAsync());

        MountIcons();
        ApplySkin(_skin);
        RenderFilterChips();
        SizeChanged += (_, e) => UpdateResponsiveLayout(e.NewSize.Width);
    }

    private void UpdateResponsiveLayout(double width)
    {
        _isCompactPane = width > 0 && width < 780 && !_isFullStudio;
        ApplyPaneVisibility();
    }

    private void ApplyPaneVisibility()
    {
        if (_isCompactPane)
        {
            MainWorkspaceGrid.ColumnDefinitions = new ColumnDefinitions("*");
            Grid.SetColumn(ListColumn, 0);
            Grid.SetColumn(ReaderSurface, 0);
            ListColumn.Width = double.NaN;
            ListColumn.HorizontalAlignment = HorizontalAlignment.Stretch;
            ListColumn.BorderThickness = new Thickness(0);
            bool showReader = _compactShowingReader || _isZenMode;
            ListColumn.IsVisible = !showReader;
            ReaderSurface.IsVisible = showReader;
            ReaderBackToListBtn.IsVisible = showReader && !_isZenMode;
            ReaderScroll.Padding = new Thickness(18, 18, 18, 96);
        }
        else
        {
            MainWorkspaceGrid.ColumnDefinitions = new ColumnDefinitions("Auto,*");
            Grid.SetColumn(ListColumn, 0);
            Grid.SetColumn(ReaderSurface, 1);
            ListColumn.Width = 300;
            ListColumn.BorderThickness = new Thickness(0, 0, 1, 0);
            ListColumn.IsVisible = !_isZenMode;
            ReaderSurface.IsVisible = true;
            ReaderBackToListBtn.IsVisible = false;
            ReaderScroll.Padding = new Thickness(32, 26, 32, 96);
        }
    }

    private void OnCompactBackToListClick(object? sender, RoutedEventArgs e)
    {
        _compactShowingReader = false;
        ApplyPaneVisibility();
    }

    private void MountIcons()
    {
        var white = Brushes.White;
        var muted = new SolidColorBrush(Color.Parse("#B0C4D8"));
        var dark = new SolidColorBrush(Color.Parse("#0B1020"));

        BackBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.ChevronLeft, 14, white, 2.2);
        FullStudioBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Maximize, 12.5, muted, 1.9);
        ReorderBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.ListView, 12.5, muted, 1.9);
        PeekAllBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Eye, 12.5, new SolidColorBrush(Color.Parse("#C4B5FD")), 1.9);
        SyncBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Sync, 12.5, muted, 1.9);
        NewEntryBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Plus, 13, dark, 2.4);
        SearchIconHost.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Search, 12.5, muted, 1.9);

        AlignLeftBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.AlignLeft, 12, white, 2.0);
        AlignCenterBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.AlignCenter, 12, white, 2.0);
        AlignRightBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.AlignRight, 12, white, 2.0);

        ZenToggleBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Sidebar, 12.5, white, 1.9);
        ExportCardBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.ExportCard, 12.5, white, 1.9);
        TrashBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Trash, 12.5, new SolidColorBrush(Color.Parse("#FF8A80")), 1.9);
        EmptyIconHost.Content = VectorIcons.CreateStrokeIcon(VectorIcons.BookOpen, 38, new SolidColorBrush(Color.Parse("#66C4B5FD")), 1.5);

        ToolTip.SetTip(FullStudioBtn, "Expand Full Studio");
        ToolTip.SetTip(ReorderBtn, "Reorder Entries");
        ToolTip.SetTip(PeekAllBtn, "Peek / Re-veil Loreen Entries");
        ToolTip.SetTip(SyncBtn, "Sync Poesis with Supabase");
        ToolTip.SetTip(NewEntryBtn, "New Entry");
        ToolTip.SetTip(ZenToggleBtn, "Zen Focus Mode");
        ToolTip.SetTip(ExportCardBtn, "Export Poem Card PNG");
        ToolTip.SetTip(TrashBtn, "Move to Trash");
    }

    public async Task EnsureLoadedAsync()
    {
        if (!_loaded)
        {
            _loaded = true;
            await _poesis.InitializeAsync();
        }
        await ReloadLocalAsync();
        if ((DateTime.UtcNow - _lastAutoSyncUtc) >= TimeSpan.FromMinutes(3))
        {
            _lastAutoSyncUtc = DateTime.UtcNow;
            _ = _poesis.SyncWithSupabaseAsync(force: false);
        }
    }

    public async Task CreateEntryFromExternalAsync(string title, string body, string kind = "journal")
    {
        await EnsureLoadedAsync();
        var entry = new LocalPoesisEntry
        {
            EntryKind = kind,
            Title = title,
            Body = body,
            StyleJson = JsonSerializer.Serialize(PoesisStyle.DefaultFor(kind)),
            WrittenAtIso = DateTime.UtcNow.ToString("O")
        };
        entry.RecomputeDerived();
        _selected = await _poesis.UpsertEntryAsync(entry, immediatePush: true);
        _filter = "all";
        await ReloadLocalAsync();
        OpenEditor(_selected);
        ShowToast("Captured entry from Prism into Poesis");
    }

    public void ApplySkin(AppUiSkin skin)
    {
        _skin = skin;
        bool isLcars = skin.IsLcars();
        var p = LcarsPalette.ForSkin(skin);
        LcarsHeaderRule.IsVisible = isLcars;
        HeaderTitleText.Text = isLcars ? "PERSONAL LOG" : "Poesis";
        HeaderSubtitleText.Text = isLcars ? $"STARDATE {PoesisStardate.Format(DateTime.UtcNow)}" : "Poetry, Prose & Journal";
        if (isLcars)
        {
            LcarsBadge.Background = new SolidColorBrush(p.Primary);
            LcarsBar.Background = new SolidColorBrush(p.Accent);
            ListColumn.Background = Brushes.Black;
        }
        else
        {
            ListColumn.Background = new SolidColorBrush(Color.Parse("#B0070B14"));
        }
        ApplyLoreenVeil();
        RenderSelected();
    }

    public void ApplyLoreenVeil()
    {
        bool anyVeiled = IsGlobalVeilActive() || _activeEntries.Any(e => e.IsVeiled);
        PeekAllBtn.IsVisible = anyVeiled;
        ReaderPeekBtn.IsVisible = _selected != null && (IsGlobalVeilActive() || _selected.IsVeiled);
        EditorPeekBtn.IsVisible = _editingEntry != null && (IsGlobalVeilActive() || _editingEntry.IsVeiled);
        var eyeBrush = new SolidColorBrush(Color.Parse(_isPeeking ? "#34D399" : "#C4B5FD"));
        PeekAllBtn.Content = VectorIcons.CreateStrokeIcon(_isPeeking ? VectorIcons.Eye : VectorIcons.Veil, 12.5, eyeBrush, 1.9);
        ReaderPeekBtn.Content = VectorIcons.CreateStrokeIcon(_isPeeking ? VectorIcons.Eye : VectorIcons.Veil, 12.5, eyeBrush, 1.9);
        RenderList();
        RenderSelected();
    }

    private bool IsGlobalVeilActive()
    {
        var s = LinuxSettingsService.Load();
        return s.IsLoreenVeilActive && s.LoreenVeilApplyToPoesis;
    }

    private FontFamily GetLoreenFont() =>
        Application.Current?.Resources["LoreenFont"] as FontFamily ?? FontFamily.Default;

    private static PaperThemeSpec GetPaper(string? key) =>
        PaperThemes.FirstOrDefault(p => p.Key.Equals(key, StringComparison.OrdinalIgnoreCase)) ?? PaperThemes[0];

    private async Task ReloadLocalAsync()
    {
        _activeEntries = await _poesis.GetActiveEntriesAsync();
        _trashedEntries = await _poesis.GetTrashedEntriesAsync();
        _collections = await _poesis.GetActiveCollectionsAsync();

        var pool = _filter == "trash" ? _trashedEntries : _activeEntries;
        if (_selected != null)
            _selected = pool.FirstOrDefault(e => e.Id == _selected.Id) ?? (_filter == "trash" ? null : pool.FirstOrDefault());
        else if (_filter != "trash")
            _selected = pool.FirstOrDefault();

        RenderFilterChips();
        RenderCollectionsStrip();
        RenderList();
        RenderSelected();
    }

    // ── Left Column: Filters, Collections, Cards ──────────────────────────────

    private void RenderFilterChips()
    {
        FilterChipsPanel.Children.Clear();
        int trashCount = _trashedEntries.Count;
        var defs = new (string Key, string Label)[]
        {
            ("all", "All"),
            ("poem", "Poem"),
            ("prose", "Prose"),
            ("journal", "Journal"),
            ("drafts", "Drafts"),
            ("favorites", "Fav"),
            ("trash", trashCount > 0 ? $"Trash ({trashCount})" : "Trash")
        };

        foreach (var (key, label) in defs)
        {
            bool active = _filter == key;
            var activeHex = key == "trash" ? "#44FF453A" : "#3DC4B5FD";
            object content = key == "favorites"
                ? new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 4,
                    VerticalAlignment = VerticalAlignment.Center,
                    Children =
                    {
                        VectorIcons.CreateFillIcon(VectorIcons.Star, 10.5, new SolidColorBrush(Color.Parse(active ? "#FDE047" : "#C4B5FD"))),
                        new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center }
                    }
                }
                : label;
            var btn = new Button
            {
                Content = content,
                CornerRadius = new CornerRadius(11),
                Padding = new Thickness(9, 4),
                FontSize = 11.5,
                FontWeight = active ? FontWeight.Bold : FontWeight.Medium,
                Foreground = active ? Brushes.White : new SolidColorBrush(Color.Parse("#A8BDD3")),
                Background = new SolidColorBrush(Color.Parse(active ? activeHex : "#12FFFFFF")),
                BorderBrush = new SolidColorBrush(Color.Parse(active ? (key == "trash" ? "#FF453A" : "#C4B5FD") : "#1EFFFFFF")),
                BorderThickness = new Thickness(1)
            };
            btn.Click += (_, _) =>
            {
                _filter = key;
                TrashBanner.IsVisible = key == "trash";
                if (key == "trash") _selected = null;
                RenderFilterChips();
                RenderList();
                RenderSelected();
            };
            FilterChipsPanel.Children.Add(btn);
        }

        var addCol = new Button
        {
            Content = "+ Folio",
            CornerRadius = new CornerRadius(11),
            Padding = new Thickness(9, 4),
            FontSize = 11,
            Background = new SolidColorBrush(Color.Parse("#18FFFFFF")),
            Foreground = new SolidColorBrush(Color.Parse("#C4B5FD"))
        };
        addCol.Click += (_, _) => OpenNewCollectionModal();
        FilterChipsPanel.Children.Add(addCol);
    }

    private void RenderCollectionsStrip()
    {
        CollectionsStripPanel.Children.Clear();
        CollectionsScroll.IsVisible = _collections.Count > 0;
        if (_collections.Count == 0) return;

        CollectionsStripPanel.Children.Add(MakeCollectionPill(null, "All Folios", "#94A3B8"));
        foreach (var col in _collections)
            CollectionsStripPanel.Children.Add(MakeCollectionPill(col.Id, col.Title, col.ColorHex));
    }

    private Button MakeCollectionPill(string? id, string label, string hex)
    {
        bool active = _selectedCollectionId == id;
        var dotColor = Color.TryParse(hex, out var dc) ? dc : Color.Parse("#C4B5FD");
        var btn = new Button
        {
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(9, 4),
            Background = new SolidColorBrush(Color.Parse(active ? "#30C4B5FD" : "#12FFFFFF")),
            BorderBrush = new SolidColorBrush(active ? dotColor : Color.Parse("#1EFFFFFF")),
            BorderThickness = new Thickness(1),
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 5,
                Children =
                {
                    new Ellipse { Width = 7, Height = 7, Fill = new SolidColorBrush(dotColor), VerticalAlignment = VerticalAlignment.Center },
                    new TextBlock { Text = label, FontSize = 11, Foreground = Brushes.White }
                }
            }
        };
        btn.Click += (_, _) => { _selectedCollectionId = id; RenderCollectionsStrip(); RenderList(); };
        return btn;
    }

    private List<LocalPoesisEntry> GetFilteredEntries()
    {
        var q = SearchBox.Text?.Trim() ?? "";
        IEnumerable<LocalPoesisEntry> src = _filter == "trash" ? _trashedEntries : _activeEntries;
        if (_filter != "trash")
        {
            src = _filter switch
            {
                "poem" => src.Where(e => e.EntryKind == "poem"),
                "prose" => src.Where(e => e.EntryKind == "prose"),
                "journal" => src.Where(e => e.EntryKind == "journal"),
                "drafts" => src.Where(e => e.IsDraft),
                "favorites" => src.Where(e => e.IsFavorite),
                _ => src
            };
            if (!string.IsNullOrEmpty(_selectedCollectionId))
                src = src.Where(e => e.CollectionId == _selectedCollectionId);
        }
        if (!string.IsNullOrWhiteSpace(q))
        {
            src = src.Where(e =>
                e.Title.Contains(q, StringComparison.OrdinalIgnoreCase)
                || e.Subtitle.Contains(q, StringComparison.OrdinalIgnoreCase)
                || e.Body.Contains(q, StringComparison.OrdinalIgnoreCase)
                || e.TagsJson.Contains(q, StringComparison.OrdinalIgnoreCase));
        }
        return src.ToList();
    }

    private void RenderList()
    {
        EntriesListPanel.Children.Clear();
        var list = GetFilteredEntries();
        bool globalVeil = IsGlobalVeilActive();
        var loreen = GetLoreenFont();
        var serif = new FontFamily("Georgia, Liberation Serif, Noto Serif, serif");

        if (list.Count == 0)
        {
            EntriesListPanel.Children.Add(new TextBlock
            {
                Text = _filter == "trash" ? "Trash is empty." : "No entries match your filter.",
                FontSize = 12,
                Foreground = new SolidColorBrush(Color.Parse("#8FA5BC")),
                Margin = new Thickness(6, 18)
            });
            return;
        }

        var visibleIds = list.Select(e => e.Id).ToList();
        for (int i = 0; i < list.Count; i++)
        {
            var entry = list[i];
            int idx = i;
            bool isSel = _selected?.Id == entry.Id;
            bool veiled = (globalVeil || entry.IsVeiled) && !_isPeeking;
            var paper = GetPaper(entry.ParseStyle().Paper);
            var accentColor = Color.TryParse(paper.Accent, out var ac) ? ac : Color.Parse("#7DD3FC");

            var stack = new StackPanel { Spacing = 4 };
            var top = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 6 };
            var badges = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
            badges.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(5, 1),
                Background = new SolidColorBrush(accentColor) { Opacity = 0.2 },
                Child = new TextBlock { Text = _skin.IsLcars() ? entry.LcarsKindLabel : char.ToUpperInvariant(entry.EntryKind[0]) + entry.EntryKind[1..], FontSize = 9.5, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(accentColor) }
            });
            if (entry.IsDraft)
                badges.Children.Add(new Border { CornerRadius = new CornerRadius(5), Padding = new Thickness(5, 1), Background = new SolidColorBrush(Color.Parse("#33FBBF24")), Child = new TextBlock { Text = "Draft", FontSize = 9, Foreground = new SolidColorBrush(Color.Parse("#FDE68A")) } });
            Grid.SetColumn(badges, 0);
            top.Children.Add(badges);

            if (entry.IsFavorite)
            {
                var heart = VectorIcons.CreateFillIcon(VectorIcons.Heart, 11, new SolidColorBrush(Color.Parse("#F472B6")));
                Grid.SetColumn(heart, 2);
                top.Children.Add(heart);
            }
            stack.Children.Add(top);

            stack.Children.Add(new TextBlock
            {
                Text = entry.DisplayTitle,
                FontSize = 13.5,
                FontWeight = FontWeight.SemiBold,
                FontFamily = veiled ? loreen : serif,
                Foreground = Brushes.White,
                TextTrimming = TextTrimming.CharacterEllipsis
            });

            if (!string.IsNullOrWhiteSpace(entry.Excerpt))
            {
                stack.Children.Add(new TextBlock
                {
                    Text = entry.Excerpt,
                    FontSize = 11.5,
                    FontFamily = veiled ? loreen : serif,
                    Foreground = new SolidColorBrush(Color.Parse("#9FB3C8")),
                    MaxLines = 2,
                    TextWrapping = TextWrapping.Wrap,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
            }

            stack.Children.Add(new TextBlock
            {
                Text = _skin.IsLcars()
                    ? $"SD {entry.Stardate} · {entry.WordCount}w"
                    : $"{entry.WrittenAtUtc.ToLocalTime():MMM d, yyyy} · {entry.WordCount}w",
                FontSize = 10,
                Foreground = new SolidColorBrush(Color.Parse("#6F859E"))
            });

            // Reorder or Trash inline buttons
            if (_filter == "trash")
            {
                var actRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(0, 4, 0, 0) };
                var restore = MakeMiniPill("Restore", "#2234D399");
                restore.Click += async (_, e) => { e.Handled = true; await _poesis.RestoreEntryAsync(entry.Id); ShowToast("Entry restored"); };
                var del = MakeMiniPill(_deleteForeverArmedIds.Contains(entry.Id) ? "Confirm?" : "Delete Forever",
                    _deleteForeverArmedIds.Contains(entry.Id) ? "#CCFF453A" : "#28FF453A");
                del.Click += async (_, e) =>
                {
                    e.Handled = true;
                    if (!_deleteForeverArmedIds.Contains(entry.Id))
                    {
                        _deleteForeverArmedIds.Add(entry.Id);
                        del.Content = "Confirm?";
                        del.Background = new SolidColorBrush(Color.Parse("#CCFF453A"));
                        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
                        timer.Tick += (_, _) =>
                        {
                            timer.Stop();
                            _deleteForeverArmedIds.Remove(entry.Id);
                            if (del.Content?.ToString() == "Confirm?")
                            {
                                del.Content = "Delete Forever";
                                del.Background = new SolidColorBrush(Color.Parse("#28FF453A"));
                            }
                        };
                        timer.Start();
                        return;
                    }
                    _deleteForeverArmedIds.Remove(entry.Id);
                    await _poesis.PermanentlyDeleteEntryAsync(entry.Id);
                    ShowToast("Deleted forever");
                };
                actRow.Children.Add(restore); actRow.Children.Add(del);
                stack.Children.Add(actRow);
            }
            else if (_isReorderMode)
            {
                var moveRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(0, 4, 0, 0) };
                var up = MakeMiniPill("↑ Up", "#1EFFFFFF");
                up.IsEnabled = idx > 0;
                up.Click += async (_, e) => { e.Handled = true; await _poesis.ReorderEntryAsync(visibleIds, entry.Id, idx - 1); };
                var dn = MakeMiniPill("↓ Down", "#1EFFFFFF");
                dn.IsEnabled = idx < list.Count - 1;
                dn.Click += async (_, e) => { e.Handled = true; await _poesis.ReorderEntryAsync(visibleIds, entry.Id, idx + 1); };
                moveRow.Children.Add(up); moveRow.Children.Add(dn);
                stack.Children.Add(moveRow);
            }

            var card = new Border
            {
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(12, 10),
                Background = new SolidColorBrush(Color.Parse(isSel ? "#28C4B5FD" : "#10FFFFFF")),
                BorderBrush = new SolidColorBrush(Color.Parse(isSel ? "#77C4B5FD" : "#1CFFFFFF")),
                BorderThickness = new Thickness(1),
                Cursor = new Cursor(StandardCursorType.Hand),
                Child = stack
            };
            card.PointerPressed += (_, e) =>
            {
                if (e.GetCurrentPoint(card).Properties.IsLeftButtonPressed && _filter != "trash")
                {
                    _selected = entry;
                    _compactShowingReader = true;
                    RenderList();
                    RenderSelected();
                }
            };
            EntriesListPanel.Children.Add(card);
        }
    }

    // ── Right Column: Literary Folio Reader ───────────────────────────────────

    private void RenderSelected()
    {
        ApplyPaneVisibility();
        bool isTrash = _filter == "trash";
        TrashReaderPanel.IsVisible = isTrash;
        EmptyReaderPanel.IsVisible = !isTrash && _selected == null;
        ReaderScroll.IsVisible = !isTrash && _selected != null;
        ReaderTopBar.IsVisible = !isTrash && _selected != null;

        if (isTrash || _selected == null)
        {
            ReaderSurface.Background = new SolidColorBrush(Color.Parse(_skin.IsLcars() ? "#000000" : "#0B1020"));
            return;
        }

        var style = _selected.ParseStyle();
        var paper = GetPaper(style.Paper);
        bool isLcars = _skin.IsLcars();
        var lp = LcarsPalette.ForSkin(_skin);

        var bg1 = isLcars ? Colors.Black : Color.Parse(paper.Bg1);
        var bg2 = isLcars ? lp.SurfaceElevated : Color.Parse(paper.Bg2);
        var ink = isLcars ? Colors.White : Color.Parse(paper.Ink);
        var muted = isLcars ? lp.TextMuted : Color.Parse(paper.Muted);
        var accent = isLcars ? lp.Primary : Color.Parse(paper.Accent);

        ReaderSurface.Background = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops = { new GradientStop(bg1, 0), new GradientStop(bg2, 1) }
        };

        var inkBrush = new SolidColorBrush(ink);
        var mutedBrush = new SolidColorBrush(muted);
        var accentBrush = new SolidColorBrush(accent);
        bool effectiveVeil = (IsGlobalVeilActive() || _selected.IsVeiled) && !_isPeeking;

        ReaderKindLabel.Text = isLcars ? $"PERSONAL LOG // {_selected.LcarsKindLabel}" : char.ToUpperInvariant(_selected.EntryKind[0]) + _selected.EntryKind[1..];
        ReaderKindLabel.Foreground = accentBrush;
        ReaderDateLabel.Text = isLcars ? PoesisStardate.DisplayString(_selected.WrittenAtUtc) : _selected.WrittenAtUtc.ToLocalTime().ToString("d MMMM yyyy");
        ReaderDateLabel.Foreground = mutedBrush;
        ReaderTopBar.BorderBrush = new SolidColorBrush(ink) { Opacity = 0.12 };

        // Alignment buttons highlight
        HighlightAlignBtn(AlignLeftBtn, style.Align == "leading", accentBrush, mutedBrush, paper.IsLight && !isLcars);
        HighlightAlignBtn(AlignCenterBtn, style.Align == "center", accentBrush, mutedBrush, paper.IsLight && !isLcars);
        HighlightAlignBtn(AlignRightBtn, style.Align == "trailing", accentBrush, mutedBrush, paper.IsLight && !isLcars);

        // Paper swatch dots
        ReaderPaperDotsPanel.Children.Clear();
        foreach (var pt in PaperThemes)
        {
            bool sel = pt.Key.Equals(paper.Key, StringComparison.OrdinalIgnoreCase);
            var dot = new Button
            {
                Width = 18,
                Height = 18,
                Padding = new Thickness(0),
                CornerRadius = new CornerRadius(9),
                Background = new SolidColorBrush(Color.Parse(pt.Bg1)),
                BorderBrush = sel ? accentBrush : new SolidColorBrush(Color.Parse(pt.Accent)) { Opacity = 0.5 },
                BorderThickness = new Thickness(sel ? 2.5 : 1)
            };
            ToolTip.SetTip(dot, pt.Label);
            dot.Click += async (_, _) =>
            {
                var st = _selected.ParseStyle();
                st.Paper = pt.Key;
                _selected.StyleJson = JsonSerializer.Serialize(st);
                await _poesis.UpsertEntryAsync(_selected, immediatePush: true);
                RenderSelected();
            };
            ReaderPaperDotsPanel.Children.Add(dot);
        }

        FavBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Heart, 13, _selected.IsFavorite ? new SolidColorBrush(Color.Parse("#F472B6")) : mutedBrush, _selected.IsFavorite ? 2.4 : 1.9);
        EditBtn.Background = accentBrush;
        EditBtn.Foreground = (paper.IsLight && !isLcars) ? Brushes.White : Brushes.Black;

        // Folio Body
        ReaderFolioStack.Children.Clear();
        var align = style.Align switch
        {
            "leading" => TextAlignment.Left,
            "trailing" => TextAlignment.Right,
            _ => TextAlignment.Center
        };
        var hAlign = style.Align switch
        {
            "leading" => HorizontalAlignment.Left,
            "trailing" => HorizontalAlignment.Right,
            _ => HorizontalAlignment.Center
        };
        double baseSize = style.FontSize switch { "small" => 15.5, "large" => 19.5, _ => 17.5 };
        var bodyFont = effectiveVeil ? GetLoreenFont() : ResolveFontFamily(style.Font);

        ReaderFolioStack.Children.Add(new TextBlock
        {
            Text = _selected.DisplayTitle,
            FontSize = 32,
            FontWeight = FontWeight.Bold,
            FontFamily = effectiveVeil ? GetLoreenFont() : (style.Font == "mono" ? new FontFamily("monospace") : new FontFamily("Georgia, Liberation Serif, Noto Serif, serif")),
            Foreground = inkBrush,
            TextAlignment = align,
            TextWrapping = TextWrapping.Wrap,
            HorizontalAlignment = hAlign
        });

        if (!string.IsNullOrWhiteSpace(_selected.Subtitle))
        {
            ReaderFolioStack.Children.Add(new TextBlock
            {
                Text = _selected.Subtitle,
                FontSize = 15,
                FontStyle = FontStyle.Italic,
                FontFamily = effectiveVeil ? GetLoreenFont() : bodyFont,
                Foreground = mutedBrush,
                TextAlignment = align,
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 23,
                HorizontalAlignment = hAlign
            });
        }

        ReaderFolioStack.Children.Add(new Border
        {
            Width = 60,
            Height = 1.5,
            Background = new SolidColorBrush(accent) { Opacity = 0.5 },
            HorizontalAlignment = hAlign,
            Margin = new Thickness(0, 2, 0, 8)
        });

        var normalized = (_selected.Body ?? "").Replace("\r\n", "\n");
        if (_selected.EntryKind == "poem")
        {
            var stanzas = normalized.Split("\n\n").Select(s => s.Trim('\n')).Where(s => !string.IsNullOrWhiteSpace(s)).ToList();
            for (int si = 0; si < stanzas.Count; si++)
            {
                var stStack = new StackPanel { Spacing = 6, HorizontalAlignment = hAlign };
                foreach (var line in stanzas[si].Split('\n'))
                {
                    stStack.Children.Add(CreateFormattedTextBlock(
                        line,
                        baseSize,
                        bodyFont,
                        new SolidColorBrush(ink) { Opacity = 0.94 },
                        align,
                        null,
                        effectiveVeil));
                }
                ReaderFolioStack.Children.Add(stStack);
                if (style.StanzaDivider && si < stanzas.Count - 1)
                {
                    ReaderFolioStack.Children.Add(new TextBlock
                    {
                        Text = "✦",
                        FontSize = 12,
                        Foreground = new SolidColorBrush(accent) { Opacity = 0.65 },
                        HorizontalAlignment = hAlign,
                        Margin = new Thickness(0, 4)
                    });
                }
            }
        }
        else
        {
            var paras = normalized.Split("\n\n").Select(s => s.Trim()).Where(s => !string.IsNullOrWhiteSpace(s)).ToList();
            for (int pi = 0; pi < paras.Count; pi++)
            {
                var pText = paras[pi];
                if (pi == 0 && style.DropCap && !effectiveVeil && pText.Length > 1)
                {
                    var dcGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 8 };
                    var cap = new TextBlock
                    {
                        Text = pText[..1],
                        FontSize = 48,
                        FontWeight = FontWeight.Bold,
                        FontFamily = bodyFont,
                        Foreground = accentBrush,
                        Margin = new Thickness(0, -8, 0, 0)
                    };
                    var rest = CreateFormattedTextBlock(
                        pText[1..],
                        baseSize,
                        bodyFont,
                        new SolidColorBrush(ink) { Opacity = 0.94 },
                        TextAlignment.Left,
                        baseSize * 1.6,
                        effectiveVeil);
                    Grid.SetColumn(cap, 0); Grid.SetColumn(rest, 1);
                    dcGrid.Children.Add(cap); dcGrid.Children.Add(rest);
                    ReaderFolioStack.Children.Add(dcGrid);
                }
                else
                {
                    ReaderFolioStack.Children.Add(CreateFormattedTextBlock(
                        pText,
                        baseSize,
                        bodyFont,
                        new SolidColorBrush(ink) { Opacity = 0.94 },
                        align,
                        baseSize * 1.6,
                        effectiveVeil));
                }
            }
        }

        // Mood & Tags
        var tags = ParseTags(_selected.TagsJson);
        if (!string.IsNullOrWhiteSpace(_selected.Mood) || tags.Count > 0)
        {
            var metaRow = new WrapPanel { HorizontalAlignment = hAlign, Margin = new Thickness(0, 8, 0, 0) };
            if (!string.IsNullOrWhiteSpace(_selected.Mood))
                metaRow.Children.Add(MakeTagBadge(_selected.Mood, accentBrush));
            foreach (var t in tags)
                metaRow.Children.Add(MakeTagBadge($"#{t}", mutedBrush));
            ReaderFolioStack.Children.Add(metaRow);
        }

        // Footer stamp
        ReaderFolioStack.Children.Add(new Border { Height = 1, Background = new SolidColorBrush(ink) { Opacity = 0.14 }, Margin = new Thickness(0, 18, 0, 4) });
        var footerMeta = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var countLabel = _selected.EntryKind == "poem"
            ? $"{PoesisFormattingEngine.CountVerses(_selected.Body)} verses · {_selected.StanzaCount} stanzas · {_selected.Language.ToUpperInvariant()}"
            : $"{_selected.WordCount} words · {_selected.Language.ToUpperInvariant()}";
        footerMeta.Children.Add(new TextBlock { Text = countLabel, FontSize = 11.5, Foreground = mutedBrush, FontFamily = bodyFont });
        var sd = new TextBlock { Text = $"SD {_selected.Stardate}", FontSize = 11, Foreground = mutedBrush, FontFamily = new FontFamily("monospace") };
        Grid.SetColumn(sd, 1);
        footerMeta.Children.Add(sd);
        ReaderFolioStack.Children.Add(footerMeta);

        var ctx = _selected.ParseContextMeta()?.SummaryLine();
        if (!string.IsNullOrWhiteSpace(ctx))
            ReaderFolioStack.Children.Add(new TextBlock { Text = $"✦ {ctx}", FontSize = 11.5, FontStyle = FontStyle.Italic, Foreground = mutedBrush });
    }

    private void HighlightAlignBtn(Button btn, bool active, IBrush accent, IBrush muted, bool isLight)
    {
        btn.Background = active ? accent : Brushes.Transparent;
        var iconPath = btn.Tag?.ToString() switch
        {
            "leading" => VectorIcons.AlignLeft,
            "trailing" => VectorIcons.AlignRight,
            _ => VectorIcons.AlignCenter
        };
        btn.Content = VectorIcons.CreateStrokeIcon(iconPath, 12, active ? (isLight ? Brushes.White : Brushes.Black) : muted, 2.0);
    }

    // ── Rich In-Place Editor ──────────────────────────────────────────────────

    private void OpenEditor(LocalPoesisEntry entry)
    {
        _editingEntry = entry;
        var st = entry.ParseStyle();
        _editorKind = entry.EntryKind;
        _editorPaper = st.Paper;
        _editorMood = entry.Mood;

        _suppressEditorStyle = true;
        EditorTitleBox.Text = entry.Title;
        EditorSubtitleBox.Text = entry.Subtitle;
        EditorBodyBox.Text = entry.Body;
        EditorTagsBox.Text = string.Join(", ", ParseTags(entry.TagsJson));
        EditorFontCombo.SelectedIndex = st.Font switch { "sans" => 1, "mono" => 2, _ => 0 };
        EditorSizeCombo.SelectedIndex = st.FontSize switch { "small" => 0, "large" => 2, _ => 1 };
        EditorAlignCombo.SelectedIndex = st.Align switch { "leading" => 0, "trailing" => 2, _ => 1 };
        EditorDropCapCheck.IsChecked = st.DropCap;
        EditorDividerCheck.IsChecked = st.StanzaDivider;
        EditorVeilCheck.IsChecked = entry.IsVeiled;

        var colChoices = new List<CollectionChoice> { new(null, "No Folio") };
        foreach (var c in _collections) colChoices.Add(new(c.Id, c.Title));
        EditorCollectionCombo.ItemsSource = colChoices;
        EditorCollectionCombo.SelectedItem = colChoices.FirstOrDefault(c => c.Id == entry.CollectionId) ?? colChoices[0];
        _suppressEditorStyle = false;

        RenderEditorKindButtons();
        RenderEditorPaperDots();
        RenderEditorMoodChips();
        _editorInitialSnapshot = (entry.Title, entry.Subtitle, entry.Body);
        _cancelConfirmArmed = false;
        EditorCancelBtn.Content = "Cancel";
        EditorCancelBtn.Background = new SolidColorBrush(Color.Parse("#18FFFFFF"));
        EditorPeekBtn.IsVisible = IsGlobalVeilActive() || entry.IsVeiled;
        EditorOverlay.IsVisible = true;
        ApplyLiveEditorStyle();
    }

    private void ApplyLiveEditorStyle()
    {
        if (!EditorOverlay.IsVisible) return;
        var paper = GetPaper(_editorPaper);
        bool isLcars = _skin.IsLcars();
        var lp = LcarsPalette.ForSkin(_skin);
        var bg1 = isLcars ? Colors.Black : Color.Parse(paper.Bg1);
        var bg2 = isLcars ? lp.SurfaceElevated : Color.Parse(paper.Bg2);
        var ink = isLcars ? Colors.White : Color.Parse(paper.Ink);
        var muted = isLcars ? lp.TextMuted : Color.Parse(paper.Muted);

        EditorOverlay.Background = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
            GradientStops = { new GradientStop(bg1, 0), new GradientStop(bg2, 1) }
        };

        var fontKey = (EditorFontCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "serif";
        var sizeKey = (EditorSizeCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "medium";
        var alignKey = (EditorAlignCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "center";

        bool veil = (IsGlobalVeilActive() || EditorVeilCheck.IsChecked == true) && !_isPeeking;
        var font = veil ? GetLoreenFont() : ResolveFontFamily(fontKey);
        double bodySize = sizeKey switch { "small" => 14.5, "large" => 19.5, _ => 16.5 };
        var align = alignKey switch { "leading" => TextAlignment.Left, "trailing" => TextAlignment.Right, _ => TextAlignment.Center };

        EditorTitleBox.Foreground = new SolidColorBrush(ink);
        EditorTitleBox.FontFamily = font;
        EditorTitleBox.TextAlignment = align;

        EditorSubtitleBox.Foreground = new SolidColorBrush(muted);
        EditorSubtitleBox.FontFamily = font;
        EditorSubtitleBox.TextAlignment = align;

        EditorBodyBox.Foreground = new SolidColorBrush(ink) { Opacity = 0.94 };
        EditorBodyBox.FontFamily = font;
        EditorBodyBox.FontSize = bodySize;
        EditorBodyBox.TextAlignment = align;

        EditorPeekBtn.IsVisible = IsGlobalVeilActive() || EditorVeilCheck.IsChecked == true;
    }

    private sealed record CollectionChoice(string? Id, string Label) { public override string ToString() => Label; }

    private void RenderEditorKindButtons()
    {
        EditorKindPanel.Children.Clear();
        foreach (var k in new[] { "poem", "prose", "journal" })
        {
            bool active = _editorKind == k;
            var btn = new Button
            {
                Content = char.ToUpperInvariant(k[0]) + k[1..],
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(12, 5),
                FontSize = 12,
                FontWeight = active ? FontWeight.Bold : FontWeight.Normal,
                Background = new SolidColorBrush(Color.Parse(active ? "#C4B5FD" : "#18FFFFFF")),
                Foreground = active ? Brushes.Black : Brushes.White
            };
            btn.Click += (_, _) => { _editorKind = k; RenderEditorKindButtons(); };
            EditorKindPanel.Children.Add(btn);
        }
    }

    private void RenderEditorPaperDots()
    {
        EditorPaperDotsPanel.Children.Clear();
        foreach (var pt in PaperThemes)
        {
            bool sel = pt.Key == _editorPaper;
            var b = new Button
            {
                Width = 20,
                Height = 20,
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(0),
                Background = new SolidColorBrush(Color.Parse(pt.Bg1)),
                BorderBrush = sel ? Brushes.White : new SolidColorBrush(Color.Parse(pt.Accent)),
                BorderThickness = new Thickness(sel ? 2.5 : 1)
            };
            ToolTip.SetTip(b, pt.Label);
            b.Click += (_, _) => { _editorPaper = pt.Key; RenderEditorPaperDots(); ApplyLiveEditorStyle(); };
            EditorPaperDotsPanel.Children.Add(b);
        }
    }

    private void RenderEditorMoodChips()
    {
        EditorMoodPanel.Children.Clear();
        foreach (var m in MoodOptions)
        {
            bool sel = string.Equals(_editorMood, m, StringComparison.OrdinalIgnoreCase);
            var b = new Button
            {
                Content = m,
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(8, 3),
                FontSize = 10.5,
                Background = new SolidColorBrush(Color.Parse(sel ? "#44C4B5FD" : "#14FFFFFF")),
                Foreground = sel ? Brushes.White : new SolidColorBrush(Color.Parse("#A8BDD3"))
            };
            b.Click += (_, _) => { _editorMood = sel ? null : m; RenderEditorMoodChips(); };
            EditorMoodPanel.Children.Add(b);
        }
    }

    private async Task SaveEditorAsync(bool asDraft)
    {
        if (_editingEntry == null) return;
        _editingEntry.Title = EditorTitleBox.Text?.Trim() ?? "";
        _editingEntry.Subtitle = EditorSubtitleBox.Text?.Trim() ?? "";
        _editingEntry.Body = EditorBodyBox.Text ?? "";
        _editingEntry.EntryKind = _editorKind;
        _editingEntry.Mood = _editorMood;
        _editingEntry.IsDraft = asDraft;
        _editingEntry.IsVeiled = EditorVeilCheck.IsChecked == true;
        _editingEntry.CollectionId = (EditorCollectionCombo.SelectedItem as CollectionChoice)?.Id;

        var tags = (EditorTagsBox.Text ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(t => t.TrimStart('#').ToLowerInvariant()).Distinct().ToList();
        _editingEntry.TagsJson = JsonSerializer.Serialize(tags);

        var st = _editingEntry.ParseStyle();
        st.Paper = _editorPaper;
        st.Font = (EditorFontCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "serif";
        st.FontSize = (EditorSizeCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "medium";
        st.Align = (EditorAlignCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "center";
        st.DropCap = EditorDropCapCheck.IsChecked == true;
        st.StanzaDivider = EditorDividerCheck.IsChecked == true;
        _editingEntry.StyleJson = JsonSerializer.Serialize(st);
        _editingEntry.RecomputeDerived();

        _selected = await _poesis.UpsertEntryAsync(_editingEntry, immediatePush: true);
        EditorOverlay.IsVisible = false;
        _editingEntry = null;
        await ReloadLocalAsync();
        ShowToast(asDraft ? "Draft saved" : $"Saved '{_selected.DisplayTitle}'");
    }

    // ── Interactive Export Poem Card Preview & SkiaSharp PNG ──────────────────

    private void OnOpenExportModalClick(object? sender, RoutedEventArgs e)
    {
        if (_selected == null) return;
        var st = _selected.ParseStyle();
        _exportPaper = st.Paper;
        _exportAlign = st.Align;
        _exportAspect = "auto";
        ExportLcarsCheck.IsChecked = _skin.IsLcars();
        ExportStardateCheck.IsChecked = _skin.IsLcars();
        ExportContextCheck.IsChecked = true;
        RenderExportControlsAndPreview();
        ExportPreviewModal.IsVisible = true;
    }

    private void RenderExportControlsAndPreview()
    {
        if (_selected == null) return;
        ExportPaperDotsPanel.Children.Clear();
        foreach (var pt in PaperThemes)
        {
            bool sel = pt.Key == _exportPaper;
            var b = new Button { Width = 20, Height = 20, CornerRadius = new CornerRadius(10), Padding = new Thickness(0), Background = new SolidColorBrush(Color.Parse(pt.Bg1)), BorderBrush = sel ? Brushes.White : new SolidColorBrush(Color.Parse(pt.Accent)), BorderThickness = new Thickness(sel ? 2.5 : 1) };
            b.Click += (_, _) => { _exportPaper = pt.Key; RenderExportControlsAndPreview(); };
            ExportPaperDotsPanel.Children.Add(b);
        }

        ExportAlignPanel.Children.Clear();
        foreach (var (key, label) in new[] { ("leading", "L"), ("center", "C"), ("trailing", "R") })
        {
            bool sel = _exportAlign == key;
            var b = new Button { Content = label, CornerRadius = new CornerRadius(7), Padding = new Thickness(8, 3), FontSize = 11, Background = new SolidColorBrush(Color.Parse(sel ? "#447DD3FC" : "#18FFFFFF")), Foreground = Brushes.White };
            b.Click += (_, _) => { _exportAlign = key; RenderExportControlsAndPreview(); };
            ExportAlignPanel.Children.Add(b);
        }

        ExportAspectPanel.Children.Clear();
        foreach (var (key, label) in new[] { ("auto", "Auto"), ("4:5", "4:5"), ("1:1", "1:1") })
        {
            bool sel = _exportAspect == key;
            var b = new Button { Content = label, CornerRadius = new CornerRadius(7), Padding = new Thickness(8, 3), FontSize = 11, Background = new SolidColorBrush(Color.Parse(sel ? "#447DD3FC" : "#18FFFFFF")), Foreground = Brushes.White };
            b.Click += (_, _) => { _exportAspect = key; RenderExportControlsAndPreview(); };
            ExportAspectPanel.Children.Add(b);
        }

        bool useLcars = ExportLcarsCheck.IsChecked == true;
        bool showSd = ExportStardateCheck.IsChecked == true || useLcars;
        bool showCtx = ExportContextCheck.IsChecked == true;
        var paper = GetPaper(_exportPaper);
        var lp = LcarsPalette.ForSkin(_skin);
        var bg1 = useLcars ? Colors.Black : Color.Parse(paper.Bg1);
        var bg2 = useLcars ? lp.SurfaceElevated : Color.Parse(paper.Bg2);
        var ink = useLcars ? Colors.White : Color.Parse(paper.Ink);
        var muted = useLcars ? lp.TextMuted : Color.Parse(paper.Muted);
        var accent = useLcars ? lp.Primary : Color.Parse(paper.Accent);

        var align = _exportAlign switch { "leading" => TextAlignment.Left, "trailing" => TextAlignment.Right, _ => TextAlignment.Center };
        var hAlign = _exportAlign switch { "leading" => HorizontalAlignment.Left, "trailing" => HorizontalAlignment.Right, _ => HorizontalAlignment.Center };

        var stack = new StackPanel { Spacing = 14 };
        stack.Children.Add(new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            Children =
            {
                new TextBlock { Text = useLcars ? $"PERSONAL LOG // {_selected.LcarsKindLabel}" : $"Poesis · {_selected.EntryKind}", FontSize = 10.5, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(accent) },
                SetCol(new TextBlock { Text = showSd ? $"SD {_selected.Stardate}" : _selected.WrittenAtUtc.ToLocalTime().ToString("d MMM yyyy"), FontSize = 10, Foreground = new SolidColorBrush(muted), FontFamily = new FontFamily("monospace") }, 1)
            }
        });
        stack.Children.Add(new Border { Width = 46, Height = 1.5, Background = new SolidColorBrush(accent) { Opacity = 0.6 }, HorizontalAlignment = hAlign });
        stack.Children.Add(new TextBlock { Text = _selected.DisplayTitle, FontSize = 23, FontWeight = FontWeight.Bold, FontFamily = new FontFamily("Georgia, Liberation Serif, Noto Serif, serif"), Foreground = new SolidColorBrush(ink), TextAlignment = align, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = hAlign });
        if (!string.IsNullOrWhiteSpace(_selected.Subtitle))
            stack.Children.Add(new TextBlock { Text = _selected.Subtitle, FontSize = 12.5, FontStyle = FontStyle.Italic, Foreground = new SolidColorBrush(muted), TextAlignment = align, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = hAlign });
        var bodyPreview = _selected.Body.Length > 700 ? _selected.Body[..700] + "…" : _selected.Body;
        stack.Children.Add(new TextBlock { Text = bodyPreview, FontSize = 14.5, FontFamily = new FontFamily("Georgia, Liberation Serif, Noto Serif, serif"), Foreground = new SolidColorBrush(ink), TextAlignment = align, TextWrapping = TextWrapping.Wrap, LineHeight = 23, HorizontalAlignment = hAlign });

        var ctx = _selected.ParseContextMeta()?.SummaryLine();
        if (showCtx && !string.IsNullOrWhiteSpace(ctx))
            stack.Children.Add(new TextBlock { Text = ctx, FontSize = 10, Foreground = new SolidColorBrush(muted), TextAlignment = align, HorizontalAlignment = hAlign, Margin = new Thickness(0, 6, 0, 0) });

        double cardW = _exportAspect == "1:1" ? 390 : 370;
        double minH = _exportAspect == "4:5" ? 462 : (_exportAspect == "1:1" ? 390 : 280);
        ExportCardPreviewFrame.Width = cardW;
        ExportCardPreviewFrame.MinHeight = minH;
        ExportCardPreviewFrame.Background = new LinearGradientBrush { StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative), GradientStops = { new GradientStop(bg1, 0), new GradientStop(bg2, 1) } };
        ExportCardPreviewFrame.BorderBrush = new SolidColorBrush(accent) { Opacity = useLcars ? 0.75 : 0.3 };
        ExportCardPreviewFrame.BorderThickness = new Thickness(useLcars ? 2 : 1);
        ExportCardPreviewFrame.Padding = new Thickness(26, 26);
        ExportCardPreviewFrame.Child = stack;
    }

    private void OnSaveExportPngClick(object? sender, RoutedEventArgs e)
    {
        if (_selected == null) return;
        try
        {
            var picturesDir = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
            if (string.IsNullOrWhiteSpace(picturesDir))
                picturesDir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Pictures");
            var outDir = System.IO.Path.Combine(picturesDir, "PoesisCards");
            Directory.CreateDirectory(outDir);

            var safeTitle = string.Join("_", _selected.DisplayTitle.Split(System.IO.Path.GetInvalidFileNameChars(), StringSplitOptions.RemoveEmptyEntries));
            if (safeTitle.Length > 40) safeTitle = safeTitle[..40];
            var outPath = System.IO.Path.Combine(outDir, $"{safeTitle}_{DateTime.Now:yyyyMMdd_HHmmss}.png");

            int width = 1080;
            bool useLcars = ExportLcarsCheck.IsChecked == true;
            bool showSd = ExportStardateCheck.IsChecked == true || useLcars;
            bool showCtx = ExportContextCheck.IsChecked == true;
            var style = _selected.ParseStyle();
            var paper = GetPaper(_exportPaper);
            var lp = LcarsPalette.ForSkin(_skin);
            var bg1 = useLcars ? SKColors.Black : SKColor.Parse(paper.Bg1);
            var bg2 = useLcars ? new SKColor(lp.SurfaceElevated.R, lp.SurfaceElevated.G, lp.SurfaceElevated.B) : SKColor.Parse(paper.Bg2);
            var fg = useLcars ? SKColors.White : SKColor.Parse(paper.Ink);
            var muted = useLcars ? new SKColor(lp.TextMuted.R, lp.TextMuted.G, lp.TextMuted.B) : SKColor.Parse(paper.Muted);
            var accent = useLcars ? new SKColor(lp.Primary.R, lp.Primary.G, lp.Primary.B) : SKColor.Parse(paper.Accent);

            var typeface = ResolveSkiaTypeface(style.Font);
            using var titleFont = new SKFont(typeface, 52f) { Embolden = true };
            using var subtitleFont = new SKFont(typeface, 28f);
            using var bodyFont = new SKFont(typeface, 31f);
            using var metaFont = new SKFont(SKTypeface.Default, 22f);
            using var headerFont = new SKFont(SKTypeface.Default, 20f) { Embolden = true };

            const float marginX = 112f;
            float maxTextWidth = width - marginX * 2f;

            var titleLines = WrapSkiaParagraph(_selected.DisplayTitle, titleFont, maxTextWidth);
            var subtitleLines = string.IsNullOrWhiteSpace(_selected.Subtitle)
                ? new List<string>()
                : _selected.Subtitle.Replace("\r\n", "\n").Split('\n')
                    .SelectMany(l => WrapSkiaParagraph(l, subtitleFont, maxTextWidth)).ToList();

            var stanzas = (_selected.Body ?? "").Replace("\r\n", "\n").Split("\n\n")
                .Select(s => s.Trim('\n'))
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .ToList();

            var wrappedStanzas = new List<List<string>>();
            foreach (var st in stanzas)
            {
                var sLines = new List<string>();
                foreach (var rawLine in st.Split('\n'))
                {
                    if (string.IsNullOrWhiteSpace(rawLine)) { sLines.Add(""); continue; }
                    sLines.AddRange(WrapSkiaParagraph(rawLine, bodyFont, maxTextWidth));
                }
                wrappedStanzas.Add(sLines);
            }

            string? ctxLine = showCtx ? _selected.ParseContextMeta()?.SummaryLine() : null;

            // Pre-compute vertical height for dynamic Auto aspect
            float contentHeight = 148f; // top header + padding
            contentHeight += titleLines.Count * 62f + 16f;
            if (subtitleLines.Count > 0) contentHeight += subtitleLines.Count * 38f + 18f;
            contentHeight += 42f; // accent rule
            for (int si = 0; si < wrappedStanzas.Count; si++)
            {
                foreach (var l in wrappedStanzas[si])
                    contentHeight += string.IsNullOrEmpty(l) ? 26f : 46f;
                if (si < wrappedStanzas.Count - 1)
                    contentHeight += style.StanzaDivider ? 54f : 32f;
            }
            contentHeight += (!string.IsNullOrWhiteSpace(ctxLine) ? 185f : 140f);

            int height = _exportAspect switch
            {
                "1:1" => 1080,
                "4:5" => 1350,
                _ => Math.Clamp((int)Math.Ceiling(contentHeight), 920, 3200)
            };

            using var surface = SKSurface.Create(new SKImageInfo(width, height));
            var canvas = surface.Canvas;
            using (var bg = new SKPaint { Shader = SKShader.CreateLinearGradient(new SKPoint(0, 0), new SKPoint(width, height), [bg1, bg2], SKShaderTileMode.Clamp) })
                canvas.DrawRect(0, 0, width, height, bg);

            using var borderPaint = new SKPaint { Color = accent.WithAlpha(useLcars ? (byte)190 : (byte)80), Style = SKPaintStyle.Stroke, StrokeWidth = useLcars ? 4f : 2f, IsAntialias = true };
            canvas.DrawRoundRect(new SKRoundRect(new SKRect(56, 56, width - 56, height - 56), 28, 28), borderPaint);

            using var paint = new SKPaint { Color = fg, IsAntialias = true };
            using var accentPaint = new SKPaint { Color = accent.WithAlpha(180), StrokeWidth = 2.5f, IsAntialias = true };

            var skAlign = _exportAlign switch { "leading" => SKTextAlign.Left, "trailing" => SKTextAlign.Right, _ => SKTextAlign.Center };
            float xAnchor = _exportAlign switch { "leading" => marginX, "trailing" => width - marginX, _ => width / 2f };

            // Top kind label
            paint.Color = accent;
            var topLabel = useLcars ? $"PERSONAL LOG // {_selected.LcarsKindLabel}" : $"POESIS · {_selected.EntryKind.ToUpperInvariant()}";
            canvas.DrawText(topLabel, xAnchor, 126f, skAlign, headerFont, paint);

            float y = 198f;
            paint.Color = fg;
            foreach (var tl in titleLines)
            {
                canvas.DrawText(tl, xAnchor, y, skAlign, titleFont, paint);
                y += 62f;
            }
            if (subtitleLines.Count > 0)
            {
                y += 8f;
                paint.Color = muted;
                foreach (var sl in subtitleLines)
                {
                    canvas.DrawText(sl, xAnchor, y, skAlign, subtitleFont, paint);
                    y += 38f;
                }
            }

            y += 16f;
            float lx1 = _exportAlign == "center" ? width / 2f - 70 : (_exportAlign == "trailing" ? width - marginX - 140 : marginX);
            canvas.DrawLine(lx1, y, lx1 + 140, y, accentPaint);
            y += 56f;

            paint.Color = fg;
            for (int si = 0; si < wrappedStanzas.Count && y < height - 150f; si++)
            {
                foreach (var l in wrappedStanzas[si])
                {
                    if (y > height - 150f) break;
                    if (string.IsNullOrEmpty(l)) { y += 26f; continue; }
                    canvas.DrawText(l, xAnchor, y, skAlign, bodyFont, paint);
                    y += 46f;
                }
                if (si < wrappedStanzas.Count - 1 && y < height - 170f)
                {
                    if (style.StanzaDivider)
                    {
                        paint.Color = accent;
                        canvas.DrawText("✦", xAnchor, y + 18f, skAlign, subtitleFont, paint);
                        paint.Color = fg;
                        y += 54f;
                    }
                    else y += 32f;
                }
            }

            paint.Color = muted;
            if (!string.IsNullOrWhiteSpace(ctxLine))
                canvas.DrawText($"✦ {ctxLine}", xAnchor, height - 134f, skAlign, metaFont, paint);
            var stamp = showSd ? $"POESIS // STARDATE {_selected.Stardate} · DAYONE" : $"POESIS · {_selected.WrittenAtUtc.ToLocalTime():d MMM yyyy} · DAYONE";
            canvas.DrawText(stamp, xAnchor, height - 96f, skAlign, metaFont, paint);

            using var image = surface.Snapshot();
            using var data = image.Encode(SKEncodedImageFormat.Png, 95);
            using var fs = File.Create(outPath);
            data.SaveTo(fs);

            ExportPreviewModal.IsVisible = false;
            ShowToast($"Saved PNG to ~/Pictures/PoesisCards/{System.IO.Path.GetFileName(outPath)}");
        }
        catch (Exception ex) { ShowToast($"Export failed: {ex.Message}"); }
    }

    // ── Event Handlers ────────────────────────────────────────────────────────

    private void OnBackClick(object? sender, RoutedEventArgs e) => NavigateBackRequested?.Invoke();
    private void OnToggleFullStudioClick(object? sender, RoutedEventArgs e) { _isFullStudio = !_isFullStudio; FullStudioModeChanged?.Invoke(_isFullStudio); ShowToast(_isFullStudio ? "Full Studio Mode ON" : "Split Workspace Restored"); }
    private void OnToggleZenClick(object? sender, RoutedEventArgs e) { _isZenMode = !_isZenMode; RenderSelected(); }
    private void OnToggleReorderClick(object? sender, RoutedEventArgs e) { _isReorderMode = !_isReorderMode; RenderList(); }
    private void OnTogglePeekClick(object? sender, RoutedEventArgs e) { _isPeeking = !_isPeeking; ApplyLoreenVeil(); ApplyLiveEditorStyle(); }
    private void OnSearchChanged(object? sender, TextChangedEventArgs e) => RenderList();

    private async void OnSyncClick(object? sender, RoutedEventArgs e)
    {
        ShowToast("Syncing Poesis...");
        await _poesis.SyncWithSupabaseAsync(force: true);
        await ReloadLocalAsync();
        ShowToast($"Synced {_activeEntries.Count} entries");
    }

    private void OnNewEntryClick(object? sender, RoutedEventArgs e)
    {
        var kind = _filter is "prose" or "journal" ? _filter : "poem";
        var draft = new LocalPoesisEntry
        {
            EntryKind = kind,
            CollectionId = _selectedCollectionId,
            StyleJson = JsonSerializer.Serialize(PoesisStyle.DefaultFor(kind)),
            WrittenAtIso = DateTime.UtcNow.ToString("O")
        };
        OpenEditor(draft);
    }

    private async void OnAlignClick(object? sender, RoutedEventArgs e)
    {
        if (_selected == null || sender is not Button b || b.Tag is not string align) return;
        var st = _selected.ParseStyle();
        st.Align = align;
        _selected.StyleJson = JsonSerializer.Serialize(st);
        await _poesis.UpsertEntryAsync(_selected, immediatePush: true);
        RenderSelected();
    }

    private async void OnFavoriteClick(object? sender, RoutedEventArgs e) { if (_selected != null) { await _poesis.ToggleFavoriteAsync(_selected.Id); await ReloadLocalAsync(); } }
    private async void OnSoftDeleteClick(object? sender, RoutedEventArgs e) { if (_selected != null) { await _poesis.SoftDeleteEntryAsync(_selected.Id); _selected = null; ShowToast("Moved to Trash"); await ReloadLocalAsync(); } }
    private async void OnEmptyTrashClick(object? sender, RoutedEventArgs e)
    {
        if (!_emptyTrashConfirmArmed)
        {
            _emptyTrashConfirmArmed = true;
            EmptyTrashBtn.Content = "Confirm Empty?";
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                _emptyTrashConfirmArmed = false;
                EmptyTrashBtn.Content = "Empty Trash";
            };
            timer.Start();
            return;
        }
        _emptyTrashConfirmArmed = false;
        EmptyTrashBtn.Content = "Empty Trash";
        await _poesis.EmptyTrashAsync();
        _selected = null;
        ShowToast("Trash emptied");
        await ReloadLocalAsync();
    }

    private void OnSendToTagdosClick(object? sender, RoutedEventArgs e) { if (_selected != null) SendToTagdosRequested?.Invoke(_selected.DisplayTitle, _selected.Body); }
    private void OnOpenEditorClick(object? sender, RoutedEventArgs e) { if (_selected != null) OpenEditor(_selected); }

    private void OnCancelEditorClick(object? sender, RoutedEventArgs e)
    {
        bool dirty = _editingEntry != null && (
            (EditorTitleBox.Text ?? "") != (_editorInitialSnapshot.Title ?? "") ||
            (EditorSubtitleBox.Text ?? "") != (_editorInitialSnapshot.Subtitle ?? "") ||
            (EditorBodyBox.Text ?? "") != (_editorInitialSnapshot.Body ?? ""));

        if (dirty && !_cancelConfirmArmed)
        {
            _cancelConfirmArmed = true;
            EditorCancelBtn.Content = "Discard?";
            EditorCancelBtn.Background = new SolidColorBrush(Color.Parse("#AAFF453A"));
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                _cancelConfirmArmed = false;
                EditorCancelBtn.Content = "Cancel";
                EditorCancelBtn.Background = new SolidColorBrush(Color.Parse("#18FFFFFF"));
            };
            timer.Start();
            return;
        }
        _cancelConfirmArmed = false;
        EditorCancelBtn.Content = "Cancel";
        EditorCancelBtn.Background = new SolidColorBrush(Color.Parse("#18FFFFFF"));
        EditorOverlay.IsVisible = false;
        _editingEntry = null;
    }

    private async void OnSaveDraftClick(object? sender, RoutedEventArgs e) => await SaveEditorAsync(true);
    private async void OnSaveEntryClick(object? sender, RoutedEventArgs e) => await SaveEditorAsync(false);
    private void OnEditorStyleChanged(object? sender, SelectionChangedEventArgs e) { if (!_suppressEditorStyle) ApplyLiveEditorStyle(); }
    private void OnEditorCheckChanged(object? sender, RoutedEventArgs e) { if (!_suppressEditorStyle) ApplyLiveEditorStyle(); }
    private void OnCloseExportModalClick(object? sender, RoutedEventArgs e) => ExportPreviewModal.IsVisible = false;
    private void OnExportOptionChanged(object? sender, RoutedEventArgs e) => RenderExportControlsAndPreview();

    private void OpenNewCollectionModal()
    {
        NewCollectionTitleBox.Text = "";
        _newCollectionColor = "#C4B5FD";
        RenderCollectionSwatches();
        NewCollectionModal.IsVisible = true;
    }

    private void RenderCollectionSwatches()
    {
        CollectionColorSwatches.Children.Clear();
        foreach (var hex in CollectionPalette)
        {
            bool sel = hex == _newCollectionColor;
            var b = new Button { Width = 26, Height = 26, Margin = new Thickness(0, 0, 6, 6), CornerRadius = new CornerRadius(13), Background = new SolidColorBrush(Color.Parse(hex)), BorderBrush = sel ? Brushes.White : Brushes.Transparent, BorderThickness = new Thickness(sel ? 2.5 : 0) };
            b.Click += (_, _) => { _newCollectionColor = hex; RenderCollectionSwatches(); };
            CollectionColorSwatches.Children.Add(b);
        }
    }

    private void OnCloseCollectionModalClick(object? sender, RoutedEventArgs e) => NewCollectionModal.IsVisible = false;
    private async void OnCreateCollectionConfirmClick(object? sender, RoutedEventArgs e)
    {
        var title = NewCollectionTitleBox.Text?.Trim();
        if (string.IsNullOrWhiteSpace(title)) return;
        await _poesis.CreateCollectionAsync(title, _newCollectionColor);
        NewCollectionModal.IsVisible = false;
        ShowToast($"Created folio '{title}'");
    }

    private void ShowToast(string msg)
    {
        ToastText.Text = msg;
        ToastBanner.IsVisible = true;
        _toastTimer?.Stop();
        _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.4) };
        _toastTimer.Tick += (_, _) => { ToastBanner.IsVisible = false; _toastTimer?.Stop(); };
        _toastTimer.Start();
    }

    private static List<string> ParseTags(string json)
    {
        try { return JsonSerializer.Deserialize<List<string>>(json) ?? []; }
        catch { return []; }
    }

    private static FontFamily ResolveFontFamily(string? key) => key switch
    {
        "mono" => new FontFamily("JetBrains Mono, DejaVu Sans Mono, monospace"),
        "sans" => FontFamily.Default,
        _ => new FontFamily("Georgia, Liberation Serif, Noto Serif, serif")
    };

    private static Border MakeTagBadge(string text, IBrush fg) => new()
    {
        Margin = new Thickness(0, 0, 6, 4),
        Padding = new Thickness(9, 3),
        CornerRadius = new CornerRadius(9),
        Background = new SolidColorBrush(Color.Parse("#14FFFFFF")),
        Child = new TextBlock { Text = text, FontSize = 11, Foreground = fg }
    };

    private static Button MakeMiniPill(string text, string bgHex) => new()
    {
        Content = text,
        Padding = new Thickness(8, 3),
        CornerRadius = new CornerRadius(7),
        FontSize = 10.5,
        Background = new SolidColorBrush(Color.Parse(bgHex)),
        Foreground = Brushes.White
    };

    private static Control SetCol(Control c, int col) { Grid.SetColumn(c, col); return c; }

    private static readonly Regex InlineMdRegex = new(@"(\*\*(.+?)\*\*|\*(.+?)\*|`([^`]+)`)", RegexOptions.Compiled);

    private static TextBlock CreateFormattedTextBlock(string text, double fontSize, FontFamily font, IBrush foreground, TextAlignment align, double? lineHeight, bool rawVeil)
    {
        var tb = new TextBlock
        {
            FontSize = fontSize,
            FontFamily = font,
            Foreground = foreground,
            TextAlignment = align,
            TextWrapping = TextWrapping.Wrap
        };
        if (lineHeight.HasValue) tb.LineHeight = lineHeight.Value;
        if (rawVeil || string.IsNullOrEmpty(text) || (!text.Contains('*') && !text.Contains('`')))
        {
            tb.Text = text;
            return tb;
        }
        tb.Inlines ??= new InlineCollection();
        int pos = 0;
        foreach (Match m in InlineMdRegex.Matches(text))
        {
            if (m.Index > pos)
                tb.Inlines.Add(new Run(text[pos..m.Index]));
            if (m.Groups[2].Success)
                tb.Inlines.Add(new Run(m.Groups[2].Value) { FontWeight = FontWeight.Bold });
            else if (m.Groups[3].Success)
                tb.Inlines.Add(new Run(m.Groups[3].Value) { FontStyle = FontStyle.Italic });
            else if (m.Groups[4].Success)
                tb.Inlines.Add(new Run(m.Groups[4].Value) { FontFamily = new FontFamily("JetBrains Mono, DejaVu Sans Mono, monospace") });
            pos = m.Index + m.Length;
        }
        if (pos < text.Length)
            tb.Inlines.Add(new Run(text[pos..]));
        return tb;
    }

    private static SKTypeface ResolveSkiaTypeface(string? fontKey) => fontKey switch
    {
        "mono" => SKTypeface.FromFamilyName("JetBrains Mono") ?? SKTypeface.FromFamilyName("DejaVu Sans Mono") ?? SKTypeface.FromFamilyName("Liberation Mono") ?? SKTypeface.Default,
        "sans" => SKTypeface.FromFamilyName("Inter") ?? SKTypeface.FromFamilyName("DejaVu Sans") ?? SKTypeface.Default,
        _ => SKTypeface.FromFamilyName("Georgia") ?? SKTypeface.FromFamilyName("Liberation Serif") ?? SKTypeface.FromFamilyName("DejaVu Serif") ?? SKTypeface.Default
    };

    private static List<string> WrapSkiaParagraph(string text, SKFont font, float maxWidth)
    {
        var lines = new List<string>();
        if (string.IsNullOrWhiteSpace(text)) { lines.Add(""); return lines; }
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var cur = "";
        foreach (var word in words)
        {
            var candidate = string.IsNullOrEmpty(cur) ? word : $"{cur} {word}";
            if (font.MeasureText(candidate) <= maxWidth)
            {
                cur = candidate;
                continue;
            }
            if (!string.IsNullOrEmpty(cur))
            {
                lines.Add(cur);
                cur = "";
            }
            if (font.MeasureText(word) <= maxWidth)
            {
                cur = word;
            }
            else
            {
                // Break ultra-long word cleanly by pixel width
                var chunk = "";
                foreach (var ch in word)
                {
                    if (font.MeasureText(chunk + ch) > maxWidth && chunk.Length > 0)
                    {
                        lines.Add(chunk);
                        chunk = ch.ToString();
                    }
                    else chunk += ch;
                }
                cur = chunk;
            }
        }
        if (!string.IsNullOrEmpty(cur)) lines.Add(cur);
        return lines;
    }
}
