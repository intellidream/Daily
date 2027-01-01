using Avalonia;
using Avalonia.Controls;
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

namespace Daily.Linux.Views;

/// <summary>
/// Full macOS-parity TagDoS &amp; Notes Hub matching TagdosNotesHubView.swift &amp; TagdosActiveMemoView.swift:
/// horizontal selector (All | S1..SN | Quick Notes), semantic colored interactive pill chips,
/// collapsible Active Memos, in-place Raw DSL toggle, Loreen Veil hold-to-peek,
/// and Pill Action / Add Tag / Rename / Import Tasks modal overlays.
/// </summary>
public partial class TagdosView : UserControl
{
    private readonly ITagdosService _tagdos;
    private readonly LinuxDBusService _dbus;
    private AppUiSkin _skin = AppUiSkin.LiquidGlass;

    private List<TagDoStream> _streams = [];
    private List<TagDoQuickNote> _notes = [];
    private int _selectedIndex = -1; // -1 = All, -2 = Quick Notes, 0..N-1 = Stream
    private bool _rawEditMode;
    private bool _memosExpanded;
    private bool _memosEditing;
    private bool _peeking;
    private TagDoQuickNote? _selectedNote;

    // Modal state
    private TagDoStream? _activePillStream;
    private TagDoPill? _activePill;
    private TagDoStream? _addTagStream;
    private int _addTagClusterIndex;
    private TagDoStream? _renameStream;
    private TagDoStream? _reminderStream;
    private int? _reminderClusterIdx;
    private string _notesSearch = "";
    private bool _deleteStreamArmed;
    private DispatcherTimer? _deleteStreamResetTimer;
    private string _importMode = "append"; // "append", "new", "replace"

    public event Action? NavigateBackRequested;
    public event Action<string, string>? PromoteToPoesisRequested;

    public TagdosView()
    {
        InitializeComponent();
        _tagdos = App.Services.GetRequiredService<ITagdosService>();
        _dbus = App.Services.GetRequiredService<LinuxDBusService>();
        _tagdos.DataChanged += (_, _) => Dispatcher.UIThread.Post(() => _ = LoadAsync());

        // Tunnel pointer events so Avalonia Button doesn't swallow Hold-to-Peek
        PeekBtn.AddHandler(InputElement.PointerPressedEvent, OnPeekDown, RoutingStrategies.Tunnel);
        PeekBtn.AddHandler(InputElement.PointerReleasedEvent, OnPeekUp, RoutingStrategies.Tunnel);
        PeekBtn.PointerCaptureLost += (_, _) => { if (_peeking) { _peeking = false; ApplyLoreenVeil(); } };
        PeekBtn.PointerExited += (_, _) => { if (_peeking) { _peeking = false; ApplyLoreenVeil(); } };

        MountIcons();
        ApplySkin(_skin);
        ApplyLoreenVeil();
    }

    private void MountIcons()
    {
        var white = Brushes.White;
        BackBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.ChevronLeft, 14, white, 2.2);
        PeekBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Veil, 14, new SolidColorBrush(Color.Parse("#D0DCEB")), 1.9);
        SyncBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Sync, 14, new SolidColorBrush(Color.Parse("#00E5FF")), 1.9);
        PillModalCloseBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Close, 13, white, 2.0);
        AddTagCloseBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Close, 13, white, 2.0);
        RenameCloseBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Close, 13, white, 2.0);
        ImportCloseBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Close, 13, white, 2.0);
        ReminderCloseBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Close, 13, white, 2.0);
    }

    public void ApplySkin(AppUiSkin skin)
    {
        _skin = skin;
        var isLcars = skin.IsLcars();
        var p = LcarsPalette.ForSkin(skin);
        var lcarsFont = Application.Current?.Resources["LcarsFont"] as FontFamily;

        LcarsHeaderRule.IsVisible = isLcars;
        if (isLcars)
        {
            TitleText.FontFamily = lcarsFont ?? FontFamily.Default;
            TitleText.Text = "OPERATIONS // TAGDOS";
            TitleText.Foreground = new SolidColorBrush(p.Primary);
            LcarsHeaderLabel.Foreground = new SolidColorBrush(p.Primary);
        }
        else
        {
            TitleText.FontFamily = FontFamily.Default;
            TitleText.Text = "TagDoS & Notes";
            TitleText.Foreground = Brushes.White;
        }

        RebuildSelectorBar();
        RenderActiveContent();
    }

    public void ApplyLoreenVeil()
    {
        RebuildSelectorBar();
        RenderActiveContent();
    }

    private (bool VeilStreams, bool VeilNotes, FontFamily? VeilFont) GetVeilState()
    {
        var s = LinuxSettingsService.Load();
        PeekBtn.IsVisible = s.IsLoreenVeilActive;
        var font = Application.Current?.Resources["LoreenFont"] as FontFamily;
        var active = s.IsLoreenVeilActive && !_peeking && font != null;
        return (active && s.LoreenVeilApplyToTagdos, active && s.LoreenVeilApplyToNotes, font);
    }

    public async Task LoadAsync()
    {
        try
        {
            _streams = await _tagdos.GetStreamsAsync();
            _notes = (await _tagdos.GetQuickNotesAsync())
                .OrderByDescending(n => n.IsPinned)
                .ThenByDescending(n => n.UpdatedAt)
                .ToList();

            if (_selectedIndex >= _streams.Count)
                _selectedIndex = _streams.Count > 0 ? 0 : -1;

            if (_selectedNote != null)
                _selectedNote = _notes.FirstOrDefault(n => n.Id == _selectedNote.Id);
            if (_selectedNote == null && _notes.Count > 0)
                _selectedNote = _notes[0];

            StatusText.Text = $"{_streams.Count} streams  •  {_notes.Count} quick notes";
            RebuildSelectorBar();
            RenderActiveContent();
        }
        catch (Exception ex) { StatusText.Text = $"Load warning: {ex.Message}"; }
    }

    // ── Horizontal Selector Bar ────────────────────────────────────────────

    private void RebuildSelectorBar()
    {
        SelectorBar.Children.Clear();
        var (veilStreams, _, veilFont) = GetVeilState();
        var isLcars = _skin.IsLcars();
        var p = LcarsPalette.ForSkin(_skin);

        void AddTab(string label, int targetIdx, int? badgeCount = null, bool applyVeil = false)
        {
            var isSel = _selectedIndex == targetIdx;
            var accent = isLcars ? p.Primary : Color.Parse("#00E5FF");
            var sp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(new TextBlock
            {
                Text = isLcars ? label.ToUpperInvariant() : label,
                FontSize = 12,
                FontWeight = isSel ? FontWeight.Bold : FontWeight.SemiBold,
                FontFamily = applyVeil && veilFont != null ? veilFont : FontFamily.Default,
                Foreground = isSel ? (isLcars ? Brushes.Black : Brushes.White) : new SolidColorBrush(Color.Parse("#A8B8CC"))
            });
            if (badgeCount.HasValue && badgeCount.Value > 0)
            {
                sp.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(8),
                    Background = isSel ? new SolidColorBrush(Color.Parse("#33000000")) : new SolidColorBrush(Color.Parse("#1FFFFFFF")),
                    Padding = new Thickness(5, 1),
                    Child = new TextBlock { Text = badgeCount.Value.ToString(), FontSize = 9.5, FontWeight = FontWeight.Bold, Foreground = isSel && isLcars ? Brushes.Black : new SolidColorBrush(Color.Parse("#D0DCEB")) }
                });
            }

            var btn = new Button
            {
                Content = sp,
                Padding = new Thickness(12, 7),
                CornerRadius = isLcars ? new CornerRadius(12, 3, 3, 12) : new CornerRadius(16),
                Background = isSel ? new SolidColorBrush(accent) { Opacity = isLcars ? 1 : 0.24 } : new SolidColorBrush(Color.Parse("#10FFFFFF")),
                BorderBrush = isSel ? new SolidColorBrush(accent) : new SolidColorBrush(Color.Parse("#1FFFFFFF")),
                BorderThickness = new Thickness(1),
                Cursor = new Cursor(StandardCursorType.Hand)
            };
            btn.Click += (_, _) =>
            {
                _selectedIndex = targetIdx;
                _rawEditMode = false;
                _memosEditing = false;
                RebuildSelectorBar();
                RenderActiveContent();
                MainScroll.Offset = Vector.Zero;
            };
            SelectorBar.Children.Add(btn);
        }

        AddTab("All", -1, _streams.Count);
        for (int i = 0; i < _streams.Count; i++)
        {
            var st = _streams[i];
            var activeCount = st.AllPills.Count(pl => !pl.IsCompleted);
            var title = string.IsNullOrWhiteSpace(st.DisplayTitle) ? $"S{i + 1}" : st.DisplayTitle;
            if (title.Length > 20) title = title[..18] + "…";
            if (st.StreamReminder.HasValue)
                title = $"{title} · {st.StreamReminder.Value:HH:mm}";
            AddTab(title, i, activeCount, applyVeil: veilStreams);
        }
        AddTab("Quick Notes", -2, _notes.Count);
    }

    private void RenderActiveContent()
    {
        ContentHost.Children.Clear();
        if (_selectedIndex == -1) BuildAllOverview();
        else if (_selectedIndex == -2) BuildQuickNotesView();
        else if (_selectedIndex >= 0 && _selectedIndex < _streams.Count) BuildStreamDetail(_streams[_selectedIndex]);
    }

    // ── All Streams Overview Tab ───────────────────────────────────────────

    private void BuildAllOverview()
    {
        var (veilStreams, veilNotes, veilFont) = GetVeilState();
        var sFont = veilStreams && veilFont != null ? veilFont : FontFamily.Default;
        var nFont = veilNotes && veilFont != null ? veilFont : FontFamily.Default;

        if (_streams.Count == 0)
        {
            ContentHost.Children.Add(Card(new StackPanel
            {
                Spacing = 8, HorizontalAlignment = HorizontalAlignment.Center,
                Children =
                {
                    new TextBlock { Text = "No TagDoS streams yet", FontSize = 16, FontWeight = FontWeight.Bold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center },
                    new TextBlock { Text = "Click '+ New' to start a stream or 'Import' to paste tasks.", FontSize = 12, Foreground = MutedBrush(), HorizontalAlignment = HorizontalAlignment.Center }
                }
            }, 28, "#00E5FF"));
        }
        else
        {
            for (int i = 0; i < _streams.Count; i++)
            {
                var idx = i;
                var st = _streams[i];
                var activeCount = st.AllPills.Count(p => !p.IsCompleted);

                var stack = new StackPanel { Spacing = 10 };
                var hdr = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 8 };
                var titleBtn = new Button
                {
                    Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(0),
                    HorizontalAlignment = HorizontalAlignment.Left, Cursor = new Cursor(StandardCursorType.Hand),
                    Content = new StackPanel
                    {
                        Orientation = Orientation.Horizontal, Spacing = 8,
                        Children =
                        {
                            new TextBlock { Text = string.IsNullOrWhiteSpace(st.DisplayTitle) ? $"Stream #{i + 1}" : st.DisplayTitle, FontSize = 15.5, FontWeight = FontWeight.Bold, FontFamily = sFont, Foreground = Brushes.White },
                            new TextBlock { Text = $"{activeCount} active", FontSize = 11, Foreground = CyanBrush(), VerticalAlignment = VerticalAlignment.Center }
                        }
                    }
                };
                titleBtn.Click += (_, _) => { _selectedIndex = idx; RebuildSelectorBar(); RenderActiveContent(); };
                hdr.Children.Add(titleBtn);

                var rightActions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, VerticalAlignment = VerticalAlignment.Center };
                if (st.DrivingPill != null)
                {
                    var drivePill = st.DrivingPill;
                    var doneBtn = new Button
                    {
                        Content = "✓",
                        Classes = { "quickChip" },
                        Padding = new Thickness(7, 2),
                        FontSize = 11,
                        Foreground = new SolidColorBrush(Color.Parse("#00E676")),
                        Background = new SolidColorBrush(Color.Parse("#2200E676")),
                        BorderBrush = new SolidColorBrush(Color.Parse("#5500E676")),
                        Cursor = new Cursor(StandardCursorType.Hand)
                    };
                    ToolTip.SetTip(doneBtn, $"Complete '{drivePill.Text}'");
                    doneBtn.Click += async (_, _) =>
                    {
                        TagdosParser.TogglePillCompletion(st, drivePill.Id);
                        await PersistStreamMutationAsync(st, $"Completed '{drivePill.Text}'");
                    };
                    var recBtn = new Button
                    {
                        Content = "↻",
                        Classes = { "quickChip" },
                        Padding = new Thickness(7, 2),
                        FontSize = 11,
                        Foreground = new SolidColorBrush(Color.Parse("#93C5FD")),
                        Background = new SolidColorBrush(Color.Parse("#2293C5FD")),
                        BorderBrush = new SolidColorBrush(Color.Parse("#5593C5FD")),
                        Cursor = new Cursor(StandardCursorType.Hand)
                    };
                    ToolTip.SetTip(recBtn, $"Recycle '{drivePill.Text}' to back");
                    recBtn.Click += async (_, _) =>
                    {
                        TagdosParser.RecyclePillToBack(st, drivePill.Id);
                        await PersistStreamMutationAsync(st, $"Recycled '{drivePill.Text}'");
                    };
                    rightActions.Children.Add(doneBtn);
                    rightActions.Children.Add(recBtn);
                }
                rightActions.Children.Add(VectorIcons.CreateStrokeIcon(VectorIcons.ChevronRight, 13, MutedBrush(), 2.0));
                Grid.SetColumn(rightActions, 1); hdr.Children.Add(rightActions);
                stack.Children.Add(hdr);

                var wrap = new WrapPanel();
                foreach (var pill in st.AllPills.Take(24))
                    wrap.Children.Add(CreatePillChip(st, pill, isLeading: pill == st.DrivingPill, sFont));
                if (!st.AllPills.Any())
                    wrap.Children.Add(new TextBlock { Text = "(Empty stream — click title to add tags)", FontSize = 11.5, Foreground = MutedBrush() });
                stack.Children.Add(wrap);

                ContentHost.Children.Add(Card(stack, 16, "#00E5FF"));
            }
        }

        // Pinned Quick Notes preview strip + Recent Unpinned Notes
        var pinned = _notes.Where(n => n.IsPinned).Take(3).ToList();
        var unpinned = _notes.Where(n => !n.IsPinned).Take(5).ToList();
        if (pinned.Count > 0)
        {
            ContentHost.Children.Add(new TextBlock { Text = $"PINNED QUICK NOTES ({pinned.Count})", FontSize = 11, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(Color.Parse("#FF9500")), Margin = new Thickness(4, 4, 0, -6) });
            foreach (var n in pinned)
            {
                var note = n;
                var sp = new StackPanel { Spacing = 4 };
                sp.Children.Add(new TextBlock { Text = string.IsNullOrWhiteSpace(note.Title) ? "Untitled Note" : note.Title, FontSize = 14, FontWeight = FontWeight.Bold, FontFamily = nFont, Foreground = Brushes.White });
                if (!string.IsNullOrWhiteSpace(note.Content))
                    sp.Children.Add(new TextBlock { Text = note.Content.Length > 140 ? note.Content[..140] + "…" : note.Content, FontSize = 12, FontFamily = nFont, Foreground = MutedBrush(), TextWrapping = TextWrapping.Wrap });
                var card = Card(sp, 14, "#FF9500");
                card.Cursor = new Cursor(StandardCursorType.Hand);
                ScrollSafeTapHelper.Attach(card, () => { _selectedNote = note; _selectedIndex = -2; RebuildSelectorBar(); RenderActiveContent(); });
                ContentHost.Children.Add(card);
            }
        }
        if (unpinned.Count > 0)
        {
            ContentHost.Children.Add(new TextBlock { Text = $"RECENT QUICK NOTES ({unpinned.Count})", FontSize = 11, FontWeight = FontWeight.Bold, Foreground = MutedBrush(), Margin = new Thickness(4, 4, 0, -6) });
            foreach (var n in unpinned)
            {
                var note = n;
                var sp = new StackPanel { Spacing = 2 };
                sp.Children.Add(new TextBlock { Text = string.IsNullOrWhiteSpace(note.Title) ? "Untitled Note" : note.Title, FontSize = 13.5, FontWeight = FontWeight.SemiBold, FontFamily = nFont, Foreground = Brushes.White });
                if (!string.IsNullOrWhiteSpace(note.Content))
                    sp.Children.Add(new TextBlock { Text = note.Content.Length > 120 ? note.Content[..120] + "…" : note.Content, FontSize = 11.5, FontFamily = nFont, Foreground = MutedBrush(), TextWrapping = TextWrapping.Wrap });
                var card = Card(sp, 12, "#38BDF8");
                card.Cursor = new Cursor(StandardCursorType.Hand);
                ScrollSafeTapHelper.Attach(card, () => { _selectedNote = note; _selectedIndex = -2; RebuildSelectorBar(); RenderActiveContent(); });
                ContentHost.Children.Add(card);
            }
        }
    }

    // ── Individual Stream Interactive Canvas ───────────────────────────────

    private void BuildStreamDetail(TagDoStream stream)
    {
        var (veilStreams, veilNotes, veilFont) = GetVeilState();
        var sFont = veilStreams && veilFont != null ? veilFont : FontFamily.Default;
        var nFont = veilNotes && veilFont != null ? veilFont : FontFamily.Default;

        // Interactive Canvas Card
        var canvasStack = new StackPanel { Spacing = 14 };
        var hdr = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 10 };

        var titleBtn = new Button
        {
            Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Left, Cursor = new Cursor(StandardCursorType.Hand),
            Content = new StackPanel
            {
                Spacing = 2,
                Children =
                {
                    new StackPanel
                    {
                        Orientation = Orientation.Horizontal, Spacing = 7,
                        Children =
                        {
                            new TextBlock { Text = string.IsNullOrWhiteSpace(stream.DisplayTitle) ? $"Stream #{stream.OrderIndex + 1}" : stream.DisplayTitle, FontSize = 17.5, FontWeight = FontWeight.Bold, FontFamily = sFont, Foreground = Brushes.White },
                            VectorIcons.CreateStrokeIcon(VectorIcons.Edit, 12.5, MutedBrush(), 1.9)
                        }
                    },
                    new TextBlock
                    {
                        Text = stream.StreamReminder.HasValue
                            ? $"{stream.AllPills.Count(p => !p.IsCompleted)} active tags  •  {stream.Clusters.Count} groups  •  ⏰ {stream.StreamReminder.Value:HH:mm}"
                            : $"{stream.AllPills.Count(p => !p.IsCompleted)} active tags  •  {stream.Clusters.Count} groups",
                        FontSize = 11.5, Foreground = MutedBrush()
                    }
                }
            }
        };
        titleBtn.Click += (_, _) => OpenRenameModal(stream);
        hdr.Children.Add(titleBtn);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        var rawBtn = new Button
        {
            Content = _rawEditMode ? "Pill View" : "Raw DSL",
            Classes = { "quickChip" },
            Padding = new Thickness(11, 5),
            FontSize = 11.5,
            Foreground = _rawEditMode ? new SolidColorBrush(Color.Parse("#00E676")) : CyanBrush()
        };
        rawBtn.Click += (_, _) => { _rawEditMode = !_rawEditMode; RenderActiveContent(); };
        var remBtn = new Button
        {
            Content = VectorIcons.CreateStrokeIcon(VectorIcons.Bell, 13, stream.StreamReminder.HasValue ? new SolidColorBrush(Color.Parse("#FF9500")) : CyanBrush(), 1.9),
            Classes = { "glassCircle" }, Width = 30, Height = 30, Padding = new Thickness(0)
        };
        ToolTip.SetTip(remBtn, stream.StreamReminder.HasValue ? $"Stream reminder: {stream.StreamReminder.Value:HH:mm} (click to edit)" : "Set stream reminder time");
        remBtn.Click += (_, _) => OpenReminderModal(stream, null);
        actions.Children.Add(rawBtn);
        actions.Children.Add(remBtn);
        Grid.SetColumn(actions, 1); hdr.Children.Add(actions);
        canvasStack.Children.Add(hdr);
        canvasStack.Children.Add(new Border { Height = 1, Background = new SolidColorBrush(Color.Parse("#14FFFFFF")) });

        if (_rawEditMode)
        {
            var rawBox = new TextBox
            {
                Text = stream.RawText,
                AcceptsReturn = true,
                TextWrapping = TextWrapping.Wrap,
                MinHeight = 200,
                FontFamily = veilStreams && veilFont != null ? veilFont : new FontFamily("monospace"),
                FontSize = 13
            };
            var saveRaw = new Button
            {
                Content = "Save & Sync Raw DSL",
                Background = new SolidColorBrush(Color.Parse("#3300E676")),
                BorderBrush = new SolidColorBrush(Color.Parse("#6600E676")),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(14),
                Padding = new Thickness(16, 8),
                Foreground = new SolidColorBrush(Color.Parse("#00E676")),
                FontWeight = FontWeight.Bold,
                HorizontalAlignment = HorizontalAlignment.Right,
                Cursor = new Cursor(StandardCursorType.Hand)
            };
            saveRaw.Click += async (_, _) =>
            {
                await _tagdos.UpdateStreamRawTextAsync(stream.Id, rawBox.Text ?? "");
                LinuxLcarsSoundEngine.Play(LcarsSoundEffect.Confirm);
                StatusText.Text = $"Saved Raw DSL at {DateTime.Now:HH:mm:ss}";
                await LoadAsync();
            };
            canvasStack.Children.Add(rawBox);
            canvasStack.Children.Add(saveRaw);
        }
        else
        {
            if (stream.Clusters.Count == 0)
            {
                var emptyRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
                emptyRow.Children.Add(new TextBlock { Text = "No tag clusters yet. Add a tag or import external tasks.", FontSize = 12, Foreground = MutedBrush(), VerticalAlignment = VerticalAlignment.Center });
                var addBtn = new Button { Content = "+ Tag", Classes = { "quickChip" }, Foreground = CyanBrush(), Padding = new Thickness(10, 4) };
                addBtn.Click += (_, _) => OpenAddTagModal(stream, 0);
                Grid.SetColumn(addBtn, 1); emptyRow.Children.Add(addBtn);
                canvasStack.Children.Add(emptyRow);
            }
            else
            {
                for (int cIdx = 0; cIdx < stream.Clusters.Count; cIdx++)
                {
                    var cluster = stream.Clusters[cIdx];
                    var localIdx = cIdx;
                    var clusterGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 8 };
                    var wrap = new WrapPanel();
                    for (int pIdx = 0; pIdx < cluster.Pills.Count; pIdx++)
                        wrap.Children.Add(CreatePillChip(stream, cluster.Pills[pIdx], isLeading: pIdx == 0, sFont));
                    clusterGrid.Children.Add(wrap);

                    var cActions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Top };
                    var cRemBtn = new Button
                    {
                        Content = VectorIcons.CreateStrokeIcon(VectorIcons.Bell, 11, cluster.ClusterReminder.HasValue ? new SolidColorBrush(Color.Parse("#FF9500")) : MutedBrush(), 1.9),
                        Classes = { "glassCircle" }, Width = 26, Height = 26, Padding = new Thickness(0)
                    };
                    ToolTip.SetTip(cRemBtn, cluster.ClusterReminder.HasValue ? $"Group reminder: {cluster.ClusterReminder.Value:HH:mm}" : "Set group reminder");
                    cRemBtn.Click += (_, _) => OpenReminderModal(stream, localIdx);

                    var addTagBtn = new Button
                    {
                        Content = VectorIcons.CreateStrokeIcon(VectorIcons.Plus, 11.5, CyanBrush(), 2.2),
                        Classes = { "glassCircle" }, Width = 26, Height = 26, Padding = new Thickness(0)
                    };
                    ToolTip.SetTip(addTagBtn, "Add tag to group");
                    addTagBtn.Click += (_, _) => OpenAddTagModal(stream, localIdx);
                    cActions.Children.Add(cRemBtn);
                    cActions.Children.Add(addTagBtn);
                    Grid.SetColumn(cActions, 1); clusterGrid.Children.Add(cActions);

                    canvasStack.Children.Add(new Border
                    {
                        Background = new SolidColorBrush(Color.Parse("#0BFFFFFF")),
                        BorderBrush = new SolidColorBrush(Color.Parse("#14FFFFFF")),
                        BorderThickness = new Thickness(1),
                        CornerRadius = new CornerRadius(14),
                        Padding = new Thickness(11, 9),
                        Child = clusterGrid
                    });
                }
            }
        }
        ContentHost.Children.Add(Card(canvasStack, 18, "#00E5FF"));

        // Collapsible Active Memos Card
        var memoStack = new StackPanel { Spacing = 10 };
        var mHdr = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"), ColumnSpacing = 8 };
        var toggleBtn = new Button
        {
            Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Left, Cursor = new Cursor(StandardCursorType.Hand),
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 8,
                Children =
                {
                    new TextBlock { Text = "ACTIVE MEMOS", FontSize = 11.5, FontWeight = FontWeight.Bold, Foreground = CyanBrush(), VerticalAlignment = VerticalAlignment.Center },
                    new Border
                    {
                        CornerRadius = new CornerRadius(8), Background = new SolidColorBrush(Color.Parse("#14FFFFFF")), Padding = new Thickness(6, 2),
                        Child = new TextBlock { Text = string.IsNullOrWhiteSpace(stream.ActiveMemos) ? "EMPTY" : "MEMO", FontSize = 9, FontWeight = FontWeight.Bold, Foreground = MutedBrush() }
                    }
                }
            }
        };
        toggleBtn.Click += (_, _) => { _memosExpanded = !_memosExpanded; RenderActiveContent(); };
        mHdr.Children.Add(toggleBtn);

        if (_memosExpanded)
        {
            var editMemoBtn = new Button
            {
                Content = _memosEditing ? "Cancel" : "Edit",
                Classes = { "quickChip" }, Padding = new Thickness(10, 4), FontSize = 11, Foreground = CyanBrush()
            };
            editMemoBtn.Click += (_, _) => { _memosEditing = !_memosEditing; RenderActiveContent(); };
            Grid.SetColumn(editMemoBtn, 1); mHdr.Children.Add(editMemoBtn);
        }
        var arrowTxt = new TextBlock { Text = _memosExpanded ? "▲" : "▼", FontSize = 10, Foreground = MutedBrush(), VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(arrowTxt, 2); mHdr.Children.Add(arrowTxt);
        memoStack.Children.Add(mHdr);

        if (_memosExpanded)
        {
            if (_memosEditing)
            {
                var memoBox = new TextBox { Text = stream.ActiveMemos, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 110, FontFamily = nFont, FontSize = 13 };
                var saveMemo = new Button
                {
                    Content = "Save Memo",
                    Background = new SolidColorBrush(Color.Parse("#3300E676")),
                    BorderBrush = new SolidColorBrush(Color.Parse("#6600E676")),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(12),
                    Padding = new Thickness(14, 6),
                    Foreground = new SolidColorBrush(Color.Parse("#00E676")),
                    FontWeight = FontWeight.Bold,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Cursor = new Cursor(StandardCursorType.Hand)
                };
                saveMemo.Click += async (_, _) =>
                {
                    await _tagdos.UpdateStreamMemosAsync(stream.Id, memoBox.Text ?? "", stream.AttachmentsJson);
                    _memosEditing = false;
                    await LoadAsync();
                };
                memoStack.Children.Add(memoBox);
                memoStack.Children.Add(saveMemo);
            }
            else
            {
                memoStack.Children.Add(new TextBlock
                {
                    Text = string.IsNullOrWhiteSpace(stream.ActiveMemos) ? "No memo text yet. Click Edit to add context, links, or notes." : stream.ActiveMemos,
                    FontSize = 13, FontFamily = nFont,
                    Foreground = string.IsNullOrWhiteSpace(stream.ActiveMemos) ? MutedBrush() : new SolidColorBrush(Color.Parse("#E6FFFFFF")),
                    TextWrapping = TextWrapping.Wrap
                });
            }
        }
        ContentHost.Children.Add(Card(memoStack, 16, "#4A9EFF"));
    }

    private Button CreatePillChip(TagDoStream stream, TagDoPill pill, bool isLeading, FontFamily font)
    {
        var hex = pill.IsCompleted ? "#9FB3C8" : pill.Type switch
        {
            TagDoPillType.Urgent => "#FF2D55",
            TagDoPillType.Financial => "#00E676",
            TagDoPillType.TemporalOrMetric => "#FF9500",
            _ => "#00E5FF"
        };
        var col = Color.Parse(hex);
        var sp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        if (pill.IsCompleted)
            sp.Children.Add(VectorIcons.CreateStrokeIcon(VectorIcons.Check, 11, new SolidColorBrush(Color.Parse("#00E676")), 2.3));
        sp.Children.Add(new TextBlock
        {
            Text = pill.Text,
            FontSize = 12,
            FontWeight = FontWeight.Bold,
            FontFamily = font,
            Foreground = pill.IsCompleted ? new SolidColorBrush(Color.Parse("#66FFFFFF")) : new SolidColorBrush(col),
            TextDecorations = pill.IsCompleted ? TextDecorations.Strikethrough : null
        });
        if (isLeading && !pill.IsCompleted)
            sp.Children.Add(VectorIcons.CreateFillIcon(VectorIcons.Star, 8.5, new SolidColorBrush(Color.Parse("#FF9500"))));

        var btn = new Button
        {
            Content = sp,
            Margin = new Thickness(0, 0, 6, 6),
            Padding = new Thickness(10, 5),
            CornerRadius = _skin.IsLcars() ? new CornerRadius(10, 3, 3, 10) : new CornerRadius(14),
            Background = pill.IsCompleted ? new SolidColorBrush(Color.Parse("#0DFFFFFF")) : new SolidColorBrush(col) { Opacity = 0.16 },
            BorderBrush = pill.IsCompleted ? new SolidColorBrush(Color.Parse("#1AFFFFFF")) : new SolidColorBrush(col) { Opacity = 0.40 },
            BorderThickness = new Thickness(1),
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        btn.Click += (_, _) => OpenPillModal(stream, pill);
        return btn;
    }

    // ── Quick Notes Tab ────────────────────────────────────────────────────

    private void BuildQuickNotesView()
    {
        var (_, veilNotes, veilFont) = GetVeilState();
        var nFont = veilNotes && veilFont != null ? veilFont : FontFamily.Default;

        var layout = new Grid { ColumnDefinitions = new ColumnDefinitions("280,*"), ColumnSpacing = 14 };

        // Left Notes List
        var listStack = new StackPanel { Spacing = 8 };
        var newNoteBtn = new Button
        {
            Content = "+ New Quick Note",
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            Background = new SolidColorBrush(Color.Parse("#2400E676")),
            BorderBrush = new SolidColorBrush(Color.Parse("#5900E676")),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(12, 8),
            Foreground = new SolidColorBrush(Color.Parse("#00E676")),
            FontWeight = FontWeight.Bold,
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        newNoteBtn.Click += async (_, _) =>
        {
            _selectedNote = await _tagdos.CreateQuickNoteAsync("New Note", "");
            await LoadAsync();
        };
        listStack.Children.Add(newNoteBtn);

        var searchBox = new TextBox { Text = _notesSearch, PlaceholderText = "Search quick notes...", FontSize = 12 };
        searchBox.TextChanged += (_, _) =>
        {
            _notesSearch = searchBox.Text ?? "";
            RenderActiveContent();
        };
        listStack.Children.Add(searchBox);

        var filteredNotes = string.IsNullOrWhiteSpace(_notesSearch)
            ? _notes
            : _notes.Where(n =>
                (n.Title ?? "").Contains(_notesSearch, StringComparison.OrdinalIgnoreCase) ||
                (n.Content ?? "").Contains(_notesSearch, StringComparison.OrdinalIgnoreCase)).ToList();

        foreach (var n in filteredNotes)
        {
            var note = n;
            var isSel = _selectedNote?.Id == note.Id;
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 6 };
            row.Children.Add(new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(note.Title) ? "Untitled Note" : note.Title,
                FontSize = 13, FontWeight = isSel ? FontWeight.Bold : FontWeight.Medium,
                FontFamily = nFont, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis
            });
            if (note.IsPinned)
            {
                var pinIc = VectorIcons.CreateStrokeIcon(VectorIcons.Pin, 11, new SolidColorBrush(Color.Parse("#FF9500")), 2.0);
                Grid.SetColumn(pinIc, 1); row.Children.Add(pinIc);
            }
            var itemBtn = new Button
            {
                Content = row,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Background = isSel ? new SolidColorBrush(Color.Parse("#2600E5FF")) : new SolidColorBrush(Color.Parse("#0CFFFFFF")),
                BorderBrush = isSel ? CyanBrush() : new SolidColorBrush(Color.Parse("#14FFFFFF")),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(12, 9),
                Cursor = new Cursor(StandardCursorType.Hand)
            };
            itemBtn.Click += (_, _) => { _selectedNote = note; RenderActiveContent(); };
            listStack.Children.Add(itemBtn);
        }
        layout.Children.Add(Card(listStack, 12, "#00E5FF"));

        // Right Note Editor
        if (_selectedNote == null)
        {
            var empty = Card(new TextBlock { Text = "Select or create a Quick Note.", FontSize = 13, Foreground = MutedBrush(), HorizontalAlignment = HorizontalAlignment.Center }, 28, "#FF9500");
            Grid.SetColumn(empty, 1); layout.Children.Add(empty);
        }
        else
        {
            var note = _selectedNote;
            var ed = new StackPanel { Spacing = 10 };
            var titleBox = new TextBox { Text = note.Title, PlaceholderText = "Note title...", FontSize = 16, FontWeight = FontWeight.Bold, FontFamily = nFont };
            var pinCheck = new CheckBox { Content = "Pinned Quick Note", IsChecked = note.IsPinned };
            var contentBox = new TextBox { Text = note.Content, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 300, FontSize = 14, FontFamily = nFont };

            var footer = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 8 };
            var delBtn = new Button
            {
                Content = "Delete", Background = new SolidColorBrush(Color.Parse("#24FF2D55")), BorderBrush = new SolidColorBrush(Color.Parse("#59FF2D55")),
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14), Padding = new Thickness(14, 8),
                Foreground = new SolidColorBrush(Color.Parse("#FF2D55")), FontWeight = FontWeight.Bold, Cursor = new Cursor(StandardCursorType.Hand)
            };
            delBtn.Click += async (_, _) =>
            {
                await _tagdos.DeleteQuickNoteAsync(note.Id);
                _selectedNote = null;
                await LoadAsync();
            };
            var saveBtn = new Button
            {
                Content = "Save & Sync", Background = new SolidColorBrush(Color.Parse("#3300E676")), BorderBrush = new SolidColorBrush(Color.Parse("#6600E676")),
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14), Padding = new Thickness(18, 8),
                Foreground = new SolidColorBrush(Color.Parse("#00E676")), FontWeight = FontWeight.Bold, Cursor = new Cursor(StandardCursorType.Hand)
            };
            saveBtn.Click += async (_, _) =>
            {
                note.Title = titleBox.Text ?? "";
                note.Content = contentBox.Text ?? "";
                note.IsPinned = pinCheck.IsChecked == true;
                await _tagdos.UpdateQuickNoteAsync(note);
                LinuxLcarsSoundEngine.Play(LcarsSoundEffect.Confirm);
                StatusText.Text = $"Saved Quick Note at {DateTime.Now:HH:mm:ss}";
                await LoadAsync();
            };
            var promoteBtn = new Button
            {
                Content = "→ Poesis", Background = new SolidColorBrush(Color.Parse("#24AF52DE")), BorderBrush = new SolidColorBrush(Color.Parse("#59AF52DE")),
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14), Padding = new Thickness(12, 8),
                Foreground = new SolidColorBrush(Color.Parse("#D8B4FE")), FontWeight = FontWeight.SemiBold, Cursor = new Cursor(StandardCursorType.Hand)
            };
            promoteBtn.Click += (_, _) => PromoteToPoesisRequested?.Invoke(titleBox.Text ?? note.Title, contentBox.Text ?? note.Content);

            var rightBtns = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            rightBtns.Children.Add(promoteBtn);
            rightBtns.Children.Add(saveBtn);
            Grid.SetColumn(rightBtns, 2);
            footer.Children.Add(delBtn); footer.Children.Add(rightBtns);

            ed.Children.Add(titleBox);
            ed.Children.Add(pinCheck);
            ed.Children.Add(contentBox);
            ed.Children.Add(footer);
            var edCard = Card(ed, 16, "#FF9500");
            Grid.SetColumn(edCard, 1); layout.Children.Add(edCard);
        }

        ContentHost.Children.Add(layout);
    }

    // ── Modals: Pill Actions / Add Tag / Rename / Import ───────────────────

    private void OpenPillModal(TagDoStream stream, TagDoPill pill)
    {
        _activePillStream = stream;
        _activePill = pill;
        PillModalTitle.Text = $"Pill in {stream.DisplayTitle}";
        PillEditBox.Text = pill.Text;
        PillToggleCompleteBtn.Content = pill.IsCompleted ? "Mark Active" : "Mark Completed";
        PillModalScrim.IsVisible = true;
    }

    private async Task PersistStreamMutationAsync(TagDoStream stream, string msg)
    {
        var serialized = TagdosParser.SerializeStream(stream);
        await _tagdos.UpdateStreamRawTextAsync(stream.Id, serialized);
        LinuxLcarsSoundEngine.Play(LcarsSoundEffect.Confirm);
        StatusText.Text = $"{msg} ({DateTime.Now:HH:mm:ss})";
        await LoadAsync();
    }

    private async void OnPillToggleCompleteClick(object? sender, RoutedEventArgs e)
    {
        if (_activePillStream == null || _activePill == null) return;
        PillModalScrim.IsVisible = false;
        TagdosParser.TogglePillCompletion(_activePillStream, _activePill.Id);
        await PersistStreamMutationAsync(_activePillStream, "Toggled pill state");
    }
    private async void OnPillMoveFrontClick(object? sender, RoutedEventArgs e)
    {
        if (_activePillStream == null || _activePill == null) return;
        PillModalScrim.IsVisible = false;
        TagdosParser.MovePillToFront(_activePillStream, _activePill.Id);
        await PersistStreamMutationAsync(_activePillStream, "Moved pill to front");
    }
    private async void OnPillRecycleBackClick(object? sender, RoutedEventArgs e)
    {
        if (_activePillStream == null || _activePill == null) return;
        PillModalScrim.IsVisible = false;
        TagdosParser.RecyclePillToBack(_activePillStream, _activePill.Id);
        await PersistStreamMutationAsync(_activePillStream, "Recycled pill to back");
    }
    private async void OnPillDeleteClick(object? sender, RoutedEventArgs e)
    {
        if (_activePillStream == null || _activePill == null) return;
        PillModalScrim.IsVisible = false;
        TagdosParser.RemovePill(_activePillStream, _activePill.Id);
        await PersistStreamMutationAsync(_activePillStream, "Deleted pill");
    }
    private async void OnPillSaveTextClick(object? sender, RoutedEventArgs e)
    {
        if (_activePillStream == null || _activePill == null) return;
        var next = PillEditBox.Text?.Trim();
        if (string.IsNullOrEmpty(next)) return;
        PillModalScrim.IsVisible = false;
        TagdosParser.UpdatePillText(_activePillStream, _activePill.Id, next);
        await PersistStreamMutationAsync(_activePillStream, "Updated pill text");
    }

    private void OpenAddTagModal(TagDoStream stream, int clusterIndex)
    {
        _addTagStream = stream;
        _addTagClusterIndex = clusterIndex;
        AddTagHeaderText.Text = $"Add Tag to {stream.DisplayTitle}";
        AddTagInputBox.Text = "";
        AddTagScrim.IsVisible = true;
        AddTagInputBox.Focus();
    }
    private async void OnAddTagSubmitClick(object? sender, RoutedEventArgs e)
    {
        if (_addTagStream == null) return;
        var txt = AddTagInputBox.Text?.Trim();
        if (string.IsNullOrEmpty(txt)) return;
        AddTagScrim.IsVisible = false;
        TagdosParser.AddPill(_addTagStream, _addTagClusterIndex, txt);
        await PersistStreamMutationAsync(_addTagStream, $"Added '{txt}'");
    }
    private void OnAddTagKeyDown(object? sender, KeyEventArgs e) { if (e.Key == Key.Enter) OnAddTagSubmitClick(sender, e); }

    private void OpenRenameModal(TagDoStream stream)
    {
        _renameStream = stream;
        _deleteStreamArmed = false;
        _deleteStreamResetTimer?.Stop();
        DeleteStreamBtn.Content = "Delete Stream";
        DeleteStreamBtn.IsEnabled = _streams.Count > 1;
        var idx = _streams.FindIndex(s => s.Id == stream.Id);
        MoveLeftBtn.IsEnabled = idx > 0;
        MoveRightBtn.IsEnabled = idx >= 0 && idx < _streams.Count - 1;
        RenameInputBox.Text = stream.CustomTitle ?? stream.Title;
        RenameScrim.IsVisible = true;
        RenameInputBox.Focus();
    }

    private async void OnMoveStreamLeftClick(object? sender, RoutedEventArgs e)
    {
        if (_renameStream == null) return;
        var idx = _streams.FindIndex(s => s.Id == _renameStream.Id);
        if (idx <= 0) return;
        RenameScrim.IsVisible = false;
        await _tagdos.MoveStreamAsync(idx, idx - 1);
        _selectedIndex = idx - 1;
        await LoadAsync();
    }

    private async void OnMoveStreamRightClick(object? sender, RoutedEventArgs e)
    {
        if (_renameStream == null) return;
        var idx = _streams.FindIndex(s => s.Id == _renameStream.Id);
        if (idx < 0 || idx >= _streams.Count - 1) return;
        RenameScrim.IsVisible = false;
        await _tagdos.MoveStreamAsync(idx, idx + 1);
        _selectedIndex = idx + 1;
        await LoadAsync();
    }

    private async void OnRenameSubmitClick(object? sender, RoutedEventArgs e)
    {
        if (_renameStream == null) return;
        RenameScrim.IsVisible = false;
        await _tagdos.UpdateStreamTitleAsync(_renameStream.Id, RenameInputBox.Text?.Trim());
        await LoadAsync();
    }

    private async void OnDeleteStreamConfirmClick(object? sender, RoutedEventArgs e)
    {
        if (_renameStream == null || _streams.Count <= 1) return;
        if (!_deleteStreamArmed)
        {
            _deleteStreamArmed = true;
            DeleteStreamBtn.Content = "Confirm Delete?";
            _deleteStreamResetTimer?.Stop();
            _deleteStreamResetTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
            _deleteStreamResetTimer.Tick += (_, _) =>
            {
                _deleteStreamArmed = false;
                DeleteStreamBtn.Content = "Delete Stream";
                _deleteStreamResetTimer?.Stop();
            };
            _deleteStreamResetTimer.Start();
            return;
        }
        _deleteStreamResetTimer?.Stop();
        _deleteStreamArmed = false;
        DeleteStreamBtn.Content = "Delete Stream";
        RenameScrim.IsVisible = false;
        await _tagdos.DeleteStreamAsync(_renameStream.Id);
        _selectedIndex = -1;
        await LoadAsync();
    }

    private void OpenReminderModal(TagDoStream stream, int? clusterIndex)
    {
        _reminderStream = stream;
        _reminderClusterIdx = clusterIndex;
        DateTime? existing = clusterIndex.HasValue && clusterIndex.Value >= 0 && clusterIndex.Value < stream.Clusters.Count
            ? stream.Clusters[clusterIndex.Value].ClusterReminder
            : stream.StreamReminder;
        ReminderTitleText.Text = clusterIndex.HasValue ? $"Group #{clusterIndex.Value + 1} Reminder" : $"Reminder · {stream.DisplayTitle}";
        ReminderHourBox.Text = existing.HasValue ? existing.Value.ToString("HH") : "09";
        ReminderMinBox.Text = existing.HasValue ? existing.Value.ToString("mm") : "00";
        ReminderScrim.IsVisible = true;
    }

    private void OnPreset09Click(object? sender, RoutedEventArgs e) { ReminderHourBox.Text = "09"; ReminderMinBox.Text = "00"; }
    private void OnPreset13Click(object? sender, RoutedEventArgs e) { ReminderHourBox.Text = "13"; ReminderMinBox.Text = "00"; }
    private void OnPreset18Click(object? sender, RoutedEventArgs e) { ReminderHourBox.Text = "18"; ReminderMinBox.Text = "00"; }
    private void OnPreset21Click(object? sender, RoutedEventArgs e) { ReminderHourBox.Text = "21"; ReminderMinBox.Text = "00"; }
    private void OnCloseReminderClick(object? sender, RoutedEventArgs e) => ReminderScrim.IsVisible = false;
    private void OnReminderScrimPressed(object? sender, PointerPressedEventArgs e) { if (e.Source == ReminderScrim) ReminderScrim.IsVisible = false; }

    private async void OnClearReminderClick(object? sender, RoutedEventArgs e)
    {
        if (_reminderStream == null) return;
        ReminderScrim.IsVisible = false;
        if (_reminderClusterIdx.HasValue)
            await _tagdos.SetClusterReminderAsync(_reminderStream.Id, _reminderClusterIdx.Value, null);
        else
            await _tagdos.SetStreamReminderAsync(_reminderStream.Id, null);
        StatusText.Text = "Reminder cleared.";
        await LoadAsync();
    }

    private async void OnSaveReminderClick(object? sender, RoutedEventArgs e)
    {
        if (_reminderStream == null) return;
        if (!int.TryParse(ReminderHourBox.Text?.Trim(), out var h) || h is < 0 or > 23) h = 9;
        if (!int.TryParse(ReminderMinBox.Text?.Trim(), out var m) || m is < 0 or > 59) m = 0;
        var dt = DateTime.Today.AddHours(h).AddMinutes(m);
        ReminderScrim.IsVisible = false;
        if (_reminderClusterIdx.HasValue)
            await _tagdos.SetClusterReminderAsync(_reminderStream.Id, _reminderClusterIdx.Value, dt);
        else
            await _tagdos.SetStreamReminderAsync(_reminderStream.Id, dt);
        LinuxLcarsSoundEngine.Play(LcarsSoundEffect.Confirm);
        StatusText.Text = $"Reminder saved for {dt:HH:mm}.";
        await LoadAsync();
    }

    private void OnOpenImportClick(object? sender, RoutedEventArgs e)
    {
        ImportInputBox.Text = "";
        ImportNewTitleBox.Text = "";
        RebuildImportModePills();
        ImportScrim.IsVisible = true;
    }
    private void RebuildImportModePills()
    {
        ImportModePills.Children.Clear();
        ImportNewTitleBox.IsVisible = _importMode == "new";
        foreach (var (m, lbl) in new[] { ("append", "Append to Current"), ("new", "New Stream"), ("replace", "Replace Current") })
        {
            var isSel = _importMode == m;
            var b = new Button
            {
                Content = lbl,
                Padding = new Thickness(11, 5),
                CornerRadius = new CornerRadius(12),
                FontSize = 11.5, FontWeight = FontWeight.Bold,
                Foreground = isSel ? CyanBrush() : MutedBrush(),
                Background = isSel ? new SolidColorBrush(Color.Parse("#2600E5FF")) : new SolidColorBrush(Color.Parse("#0FFFFFFF")),
                BorderBrush = isSel ? CyanBrush() : new SolidColorBrush(Color.Parse("#1FFFFFFF")),
                BorderThickness = new Thickness(1),
                Cursor = new Cursor(StandardCursorType.Hand)
            };
            b.Click += (_, _) => { _importMode = m; RebuildImportModePills(); };
            ImportModePills.Children.Add(b);
        }
    }
    private async void OnImportSubmitClick(object? sender, RoutedEventArgs e)
    {
        var lines = (ImportInputBox.Text ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (lines.Length == 0) return;
        ImportScrim.IsVisible = false;

        var dslChunks = new List<string>();
        var memoLines = new List<string>();
        foreach (var line in lines)
        {
            var prep = TagdosParser.PrepareImportItem(line, null, false);
            if (!string.IsNullOrWhiteSpace(prep.TagOrDsl)) dslChunks.Add(prep.TagOrDsl);
            if (!string.IsNullOrWhiteSpace(prep.MemoEntry)) memoLines.Add(prep.MemoEntry);
        }

        var targetId = (_selectedIndex >= 0 && _selectedIndex < _streams.Count) ? _streams[_selectedIndex].Id : _streams.FirstOrDefault()?.Id;
        var newTitle = _importMode == "new" ? (string.IsNullOrWhiteSpace(ImportNewTitleBox.Text) ? "Imported Tasks" : ImportNewTitleBox.Text.Trim()) : null;
        await _tagdos.ImportExternalTasksAsync(_importMode, targetId, newTitle, dslChunks, memoLines);
        LinuxLcarsSoundEngine.Play(LcarsSoundEffect.Confirm);
        StatusText.Text = $"Imported {dslChunks.Count} item(s).";
        await LoadAsync();
    }

    // ── Helpers & Event Handlers ───────────────────────────────────────────

    private Border Card(Control content, double padding, string lcarsAccentHex)
    {
        var border = new Border { Padding = new Thickness(padding), Child = content };
        LiquidGlassCardStyle.ApplyTo(border, _skin, 20, keepPadding: true);
        if (_skin.IsLcars()) border.BorderBrush = new SolidColorBrush(Color.Parse(lcarsAccentHex));
        return border;
    }

    private static SolidColorBrush CyanBrush() => new(Color.Parse("#00E5FF"));
    private static SolidColorBrush MutedBrush() => new(Color.Parse("#9FB3C8"));

    private void OnBackClick(object? sender, RoutedEventArgs e) => NavigateBackRequested?.Invoke();
    private void OnPeekDown(object? sender, PointerPressedEventArgs e) { _peeking = true; ApplyLoreenVeil(); }
    private void OnPeekUp(object? sender, PointerReleasedEventArgs e) { _peeking = false; ApplyLoreenVeil(); }

    private async void OnNewItemClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            if (_selectedIndex == -2)
            {
                _selectedNote = await _tagdos.CreateQuickNoteAsync("New Note", "");
            }
            else
            {
                await _tagdos.CreateStreamAsync($"Stream {_streams.Count + 1}", "");
                _selectedIndex = _streams.Count;
            }
            LinuxLcarsSoundEngine.Play(LcarsSoundEffect.Confirm);
            await LoadAsync();
        }
        catch (Exception ex) { StatusText.Text = $"Create error: {ex.Message}"; }
    }

    private async void OnSyncClick(object? sender, RoutedEventArgs e)
    {
        StatusText.Text = "Syncing TagDoS...";
        try
        {
            await _tagdos.SyncWithRemoteAsync();
            await LoadAsync();
            StatusText.Text = $"Synced at {DateTime.Now:HH:mm:ss}";
        }
        catch (Exception ex) { StatusText.Text = $"Sync warning: {ex.Message}"; }
    }

    private void OnClosePillModalClick(object? sender, RoutedEventArgs e) => PillModalScrim.IsVisible = false;
    private void OnPillModalScrimPressed(object? sender, PointerPressedEventArgs e) { if (ReferenceEquals(e.Source, PillModalScrim)) PillModalScrim.IsVisible = false; }
    private void OnCloseAddTagClick(object? sender, RoutedEventArgs e) => AddTagScrim.IsVisible = false;
    private void OnAddTagScrimPressed(object? sender, PointerPressedEventArgs e) { if (ReferenceEquals(e.Source, AddTagScrim)) AddTagScrim.IsVisible = false; }
    private void OnCloseRenameClick(object? sender, RoutedEventArgs e) => RenameScrim.IsVisible = false;
    private void OnRenameScrimPressed(object? sender, PointerPressedEventArgs e) { if (ReferenceEquals(e.Source, RenameScrim)) RenameScrim.IsVisible = false; }
    private void OnCloseImportClick(object? sender, RoutedEventArgs e) => ImportScrim.IsVisible = false;
    private void OnImportScrimPressed(object? sender, PointerPressedEventArgs e) { if (ReferenceEquals(e.Source, ImportScrim)) ImportScrim.IsVisible = false; }
}
