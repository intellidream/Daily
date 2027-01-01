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
using Daily.Models.Finances;
using Daily.Services.Finances;
using Microsoft.Extensions.DependencyInjection;

namespace Daily.Linux.Views;

/// <summary>
/// Full macOS-parity Finances Studio matching FinancesMainView.swift,
/// SmartLedgerQuickAdjustSheet.swift, AddLedgerItemSheet.swift, and SmartLedgerEditorSheet.swift:
/// Money (Net Worth hero, categorized sections, inline +/- steppers, Quick Adjust/Add/DSL modals),
/// Stocks (market filter pills, ticker lookup, rich quote cards), and World (Global Pulse + Real Rates Heatmap).
/// </summary>
public partial class FinancesView : UserControl
{
    public enum FinanceTab { Money, Stocks, World }

    private readonly IFinancesService _finances;
    private readonly IMacroService _macro;
    private readonly IHeatmapService _heatmap;
    private AppUiSkin _skin = AppUiSkin.LiquidGlass;
    private FinanceTab _activeTab = FinanceTab.Money;
    private bool _loaded;

    private string _rawLedgerText = SmartLedgerParser.DefaultLedgerText;
    private ParsedSmartLedger _parsed = SmartLedgerParser.Parse(SmartLedgerParser.DefaultLedgerText);
    private List<StockQuote> _quotes = [];
    private List<MacroIndicator> _macros = [];
    private List<CountryEconomicData> _heatmapRows = [];
    private string? _marketFilter; // null = All
    private string _lookupInput = "";

    private SmartLedgerItem? _adjustTarget;
    private string _addSection = "Outgoing";
    private bool _qaDeleteArmed;
    private DispatcherTimer? _qaDeleteResetTimer;

    public event Action? NavigateBackRequested;

    public FinancesView()
    {
        InitializeComponent();
        _finances = App.Services.GetRequiredService<IFinancesService>();
        _macro = App.Services.GetRequiredService<IMacroService>();
        _heatmap = App.Services.GetRequiredService<IHeatmapService>();
        _finances.OnSmartLedgerUpdated += () => Dispatcher.UIThread.Post(() => _ = LoadLedgerAsync(false));
        _finances.OnQuotesUpdated += () => Dispatcher.UIThread.Post(OnLiveQuotesUpdated);

        MountIcons();
        ApplySkin(_skin);
        RenderActiveTab();
    }

    private void MountIcons()
    {
        var white = Brushes.White;
        BackBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.ChevronLeft, 14, white, 2.2);
        RefreshBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Refresh, 14, new SolidColorBrush(Color.Parse("#D0DCEB")), 1.9);
        QaCloseBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Close, 13, white, 2.0);
        AddCloseBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Close, 13, white, 2.0);
        RawCloseBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Close, 13, white, 2.0);
    }

    public void ApplySkin(AppUiSkin skin)
    {
        _skin = skin;
        var isLcars = skin.IsLcars();
        var p = LcarsPalette.ForSkin(skin);
        LcarsHeaderRule.IsVisible = isLcars;

        if (isLcars)
        {
            LcarsHeaderLabel.Foreground = new SolidColorBrush(p.Primary);
            SubTabHost.Background = Brushes.Transparent;
            SubTabHost.BorderThickness = new Thickness(0);
            SubTabHost.Padding = new Thickness(0);
        }
        else
        {
            SubTabHost.Background = new SolidColorBrush(Color.Parse("#14FFFFFF"));
            SubTabHost.BorderBrush = new SolidColorBrush(Color.Parse("#1FFFFFFF"));
            SubTabHost.BorderThickness = new Thickness(1);
            SubTabHost.CornerRadius = new CornerRadius(20);
            SubTabHost.Padding = new Thickness(3);
        }

        RebuildSubTabs();
        RenderActiveTab();
    }

    public async Task EnsureLoadedAsync()
    {
        if (_loaded) return;
        _loaded = true;
        await Task.WhenAll(LoadLedgerAsync(false), LoadWatchlistInternalAsync(false), LoadWorldAsync(false));
    }

    private void RebuildSubTabs()
    {
        SubTabGrid.Children.Clear();
        var isLcars = _skin.IsLcars();
        var p = LcarsPalette.ForSkin(_skin);
        var lcarsFont = Application.Current?.Resources["LcarsFont"] as FontFamily;

        var tabs = new (FinanceTab Tab, string Label, string Icon)[]
        {
            (FinanceTab.Money, "Money", VectorIcons.Wallet),
            (FinanceTab.Stocks, "Stocks", VectorIcons.TrendingUp),
            (FinanceTab.World, "World", VectorIcons.Globe)
        };
        var lcarsColors = new[] { p.Secondary, p.Accent, p.Info };

        for (int i = 0; i < tabs.Length; i++)
        {
            var (tab, label, icon) = tabs[i];
            var isSel = tab == _activeTab;
            IBrush fg = isLcars
                ? (isSel ? Brushes.Black : new SolidColorBrush(p.TextPrimary))
                : (isSel ? Brushes.White : new SolidColorBrush(Color.Parse("#9FB3C8")));

            var sp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(VectorIcons.CreateStrokeIcon(icon, 12.5, fg, 2.0));
            sp.Children.Add(new TextBlock
            {
                Text = isLcars ? label.ToUpperInvariant() : label,
                FontSize = isLcars ? 12 : 12.5,
                FontWeight = FontWeight.SemiBold,
                FontFamily = isLcars && lcarsFont != null ? lcarsFont : FontFamily.Default,
                Foreground = fg,
                VerticalAlignment = VerticalAlignment.Center
            });

            var btn = new Button
            {
                Content = sp,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                Padding = new Thickness(12, 7),
                BorderThickness = isSel && !isLcars ? new Thickness(1) : new Thickness(0),
                BorderBrush = isSel && !isLcars ? new SolidColorBrush(Color.Parse("#59FFFFFF")) : Brushes.Transparent,
                CornerRadius = isLcars ? new CornerRadius(12, 3, 3, 12) : new CornerRadius(17),
                Background = isLcars
                    ? (isSel ? new SolidColorBrush(lcarsColors[i]) : new SolidColorBrush(Color.Parse("#14141A")))
                    : (isSel
                        ? new LinearGradientBrush
                        {
                            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                            EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                            GradientStops = [new GradientStop(Color.Parse("#B300E676"), 0), new GradientStop(Color.Parse("#6600E676"), 1)]
                        }
                        : Brushes.Transparent),
                Cursor = new Cursor(StandardCursorType.Hand)
            };
            btn.Click += (_, _) =>
            {
                if (_activeTab == tab) return;
                _activeTab = tab;
                RebuildSubTabs();
                RenderActiveTab();
                MainScroll.Offset = Vector.Zero;
            };
            Grid.SetColumn(btn, i);
            SubTabGrid.Children.Add(btn);
        }
    }

    private void RenderActiveTab()
    {
        ContentHost.Children.Clear();
        switch (_activeTab)
        {
            case FinanceTab.Money: BuildMoneyTab(); break;
            case FinanceTab.Stocks: BuildStocksTab(); break;
            case FinanceTab.World: BuildWorldTab(); break;
        }
    }

    // ── Data Loading ───────────────────────────────────────────────────────

    public async Task LoadLedgerAsync(bool forceRefresh)
    {
        try
        {
            var ledger = await _finances.GetSmartLedgerAsync(forceRefresh);
            _rawLedgerText = ledger?.LedgerText ?? SmartLedgerParser.DefaultLedgerText;
            _parsed = SmartLedgerParser.Parse(_rawLedgerText);
            if (_activeTab == FinanceTab.Money) RenderActiveTab();
        }
        catch (Exception ex) { ShowStatus($"SmartLedger warning: {ex.Message}"); }
    }

    private async Task LoadWatchlistInternalAsync(bool forceRefresh)
    {
        try
        {
            var wl = await _finances.GetWatchlistSymbolsAsync(forceRefresh);
            if (wl.Count == 0) wl = ["AAPL", "MSFT", "NVDA", "BTC-USD", "EURUSD=X"];
            _quotes = await _finances.GetStockQuotesAsync(wl, forceRefresh);
            if (_activeTab == FinanceTab.Stocks) RenderActiveTab();
        }
        catch (Exception ex) { ShowStatus($"Quotes warning: {ex.Message}"); }
    }

    private async Task LoadWorldAsync(bool forceRefresh)
    {
        try
        {
            var mTask = _macro.GetMacroIndicatorsAsync(forceRefresh);
            var hTask = _heatmap.GetGlobalHeatmapDataAsync(forceRefresh);
            await Task.WhenAll(mTask, hTask);
            _macros = mTask.Result;
            _heatmapRows = hTask.Result.OrderByDescending(c => c.RealRate).ToList();
            if (_activeTab == FinanceTab.World) RenderActiveTab();
        }
        catch (Exception ex) { ShowStatus($"World macro warning: {ex.Message}"); }
    }

    private async Task SaveAndReparseLedgerAsync(string newText, string confirmMsg)
    {
        _rawLedgerText = SmartLedgerParser.RecalculateTotals(newText);
        _parsed = SmartLedgerParser.Parse(_rawLedgerText);
        RenderActiveTab();
        try
        {
            await _finances.SaveSmartLedgerAsync(_rawLedgerText);
            LinuxLcarsSoundEngine.Play(LcarsSoundEffect.Confirm);
            ShowStatus($"{confirmMsg} ({DateTime.Now:HH:mm:ss})");
        }
        catch (Exception ex) { ShowStatus($"Save warning: {ex.Message}"); }
    }

    // ── Tab 1: Money (Smart Ledger) ────────────────────────────────────────

    private void BuildMoneyTab()
    {
        // Net Worth Hero Card
        var hero = new StackPanel { Spacing = 16 };
        var top = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var left = new StackPanel { Spacing = 3 };
        left.Children.Add(new TextBlock { Text = "TOTAL NET WORTH", FontSize = 11, FontWeight = FontWeight.Bold, Foreground = MutedBrush() });
        left.Children.Add(new TextBlock { Text = _parsed.FormattedNetWorth, FontSize = 36, FontWeight = FontWeight.Bold, Foreground = Brushes.White });
        var eurRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        eurRow.Children.Add(new TextBlock { Text = "Est.", FontSize = 12, Foreground = MutedBrush() });
        eurRow.Children.Add(new TextBlock { Text = _parsed.FormattedNetWorthEUR, FontSize = 14, FontWeight = FontWeight.Bold, Foreground = GreenBrush() });
        left.Children.Add(eurRow);
        top.Children.Add(left);

        var editBtnContent = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        editBtnContent.Children.Add(VectorIcons.CreateStrokeIcon(VectorIcons.Edit, 12.5, GreenBrush(), 2.0));
        editBtnContent.Children.Add(new TextBlock { Text = "Edit Ledger", FontSize = 12, FontWeight = FontWeight.Bold, Foreground = GreenBrush() });
        var editBtn = new Button
        {
            Content = editBtnContent,
            Background = new SolidColorBrush(Color.Parse("#2B00E676")),
            BorderBrush = new SolidColorBrush(Color.Parse("#6600E676")),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(16),
            Padding = new Thickness(12, 7),
            VerticalAlignment = VerticalAlignment.Top,
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        editBtn.Click += (_, _) => OpenRawEditor();
        Grid.SetColumn(editBtn, 1);
        top.Children.Add(editBtn);
        hero.Children.Add(top);

        // Breakdown Badges
        var badges = new Grid { ColumnSpacing = 8 };
        var badgeItems = new List<(string Label, string Val, string Hex)>
        {
            ("DEPOZITE", _parsed.FormattedDeposit, "#00E676"),
            ("SOLD", _parsed.FormattedBalance, "#00E5FF"),
            ("INCOMING", _parsed.FormattedIncoming, "#AF52DE")
        };
        if (_parsed.DentistTotal > 0)
            badgeItems.Add(("DENTIST", $"{_parsed.DentistTotal:N0} Lei", "#FF2D55"));
        for (int i = 0; i < badgeItems.Count; i++)
        {
            badges.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));
            var b = badgeItems[i];
            var col = Color.Parse(b.Hex);
            var card = new Border
            {
                Background = new SolidColorBrush(col) { Opacity = 0.12 },
                BorderBrush = new SolidColorBrush(col) { Opacity = 0.28 },
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(8, 8),
                Child = new StackPanel
                {
                    Spacing = 2, HorizontalAlignment = HorizontalAlignment.Center,
                    Children =
                    {
                        new TextBlock { Text = b.Label, FontSize = 9, FontWeight = FontWeight.Bold, Foreground = MutedBrush(), HorizontalAlignment = HorizontalAlignment.Center },
                        new TextBlock { Text = b.Val, FontSize = 13, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(col), HorizontalAlignment = HorizontalAlignment.Center }
                    }
                }
            };
            Grid.SetColumn(card, i);
            badges.Children.Add(card);
        }
        hero.Children.Add(badges);
        ContentHost.Children.Add(Card(hero, 20, "#00E676"));

        // Dynamic Section Cards
        foreach (var sec in _parsed.Sections)
            ContentHost.Children.Add(BuildSectionCard(sec));
    }

    private Border BuildSectionCard(SmartLedgerSection sec)
    {
        var (title, hex) = SectionStyle(sec.Name);
        var col = Color.Parse(hex);
        var stack = new StackPanel { Spacing = 12 };

        var hdr = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*,Auto"), ColumnSpacing = 10 };
        hdr.Children.Add(new Ellipse { Width = 9, Height = 9, Fill = new SolidColorBrush(col), VerticalAlignment = VerticalAlignment.Center });
        var titleTxt = new TextBlock { Text = title, FontSize = 15.5, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(col), VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(titleTxt, 1); hdr.Children.Add(titleTxt);

        var keyLower = sec.Name.ToLowerInvariant();
        if (keyLower is not "balance" and not "dentist")
        {
            var addContent = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
            addContent.Children.Add(VectorIcons.CreateStrokeIcon(VectorIcons.Plus, 10.5, new SolidColorBrush(col), 2.2));
            addContent.Children.Add(new TextBlock { Text = "Adaugă", FontSize = 11, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(col) });
            var addBtn = new Button
            {
                Content = addContent,
                Background = new SolidColorBrush(col) { Opacity = 0.14 },
                BorderBrush = new SolidColorBrush(col) { Opacity = 0.30 },
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(9, 3),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = new Cursor(StandardCursorType.Hand)
            };
            addBtn.Click += (_, _) => OpenAddItemModal(sec.Name);
            Grid.SetColumn(addBtn, 2); hdr.Children.Add(addBtn);
        }

        var totPanel = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        totPanel.Children.Add(new TextBlock { Text = sec.FormattedTotal, FontSize = 14.5, FontWeight = FontWeight.Bold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Right });
        if (sec.IsScaled && sec.TotalRaw > 0)
            totPanel.Children.Add(new TextBlock { Text = $"({sec.TotalRaw:G})", FontSize = 10, FontFamily = new FontFamily("monospace"), Foreground = MutedBrush(), HorizontalAlignment = HorizontalAlignment.Right });
        Grid.SetColumn(totPanel, 3); hdr.Children.Add(totPanel);
        stack.Children.Add(hdr);

        if (sec.Items.Count == 0)
        {
            var emptyText = keyLower == "balance"
                ? (sec.TotalCalculated == 0 ? "Zero-Based Budget Balanced · All funds allocated" : "Unallocated monthly surplus")
                : "Planned obligations / notes";
            stack.Children.Add(new Border
            {
                Background = new SolidColorBrush(col) { Opacity = 0.08 },
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(12, 8),
                Child = new TextBlock { Text = emptyText, FontSize = 12, Foreground = MutedBrush() }
            });
        }
        else
        {
            foreach (var item in sec.Items)
                stack.Children.Add(BuildLedgerItemRow(item, col));
        }

        return Card(stack, 18, hex);
    }

    private Control BuildLedgerItemRow(SmartLedgerItem item, Color secCol)
    {
        if (item.IsPureNote)
        {
            return new Border
            {
                Background = new SolidColorBrush(Color.Parse("#0BFFFFFF")),
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(10, 6),
                Child = new TextBlock { Text = item.Key, FontSize = 11.5, Foreground = MutedBrush(), TextWrapping = TextWrapping.Wrap }
            };
        }

        var rowStack = new StackPanel { Spacing = 6 };
        var top = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto,Auto"), ColumnSpacing = 8 };

        // Clickable Title
        var titleBtn = new Button
        {
            Content = new TextBlock { Text = item.DisplayName, FontSize = 13.5, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis },
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(0, 2),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        titleBtn.Click += (_, _) => OpenQuickAdjust(item);
        top.Children.Add(titleBtn);

        // Sliders quick adjust icon
        var adjBtn = new Button
        {
            Content = VectorIcons.CreateStrokeIcon(VectorIcons.Sliders, 12, new SolidColorBrush(Color.Parse("#80FFFFFF")), 1.8),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(4),
            VerticalAlignment = VerticalAlignment.Center,
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        ToolTip.SetTip(adjBtn, "Quick adjust");
        adjBtn.Click += (_, _) => OpenQuickAdjust(item);
        Grid.SetColumn(adjBtn, 1); top.Children.Add(adjBtn);

        // Amount readout
        var amtPanel = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0) };
        amtPanel.Children.Add(new TextBlock { Text = item.FormattedCalculatedAmount, FontSize = 13.5, FontWeight = FontWeight.Bold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Right });
        if (item.Currency == "EUR" && item.CalculatedAmount > 0)
            amtPanel.Children.Add(new TextBlock { Text = $"~{item.CalculatedAmount:N0} Lei", FontSize = 10, FontFamily = new FontFamily("monospace"), Foreground = MutedBrush(), HorizontalAlignment = HorizontalAlignment.Right });
        else if (item.IsScaled && item.RawAmount > 0 && item.Currency != "EUR")
            amtPanel.Children.Add(new TextBlock { Text = $"({item.FormattedRawAmount})", FontSize = 10, FontFamily = new FontFamily("monospace"), Foreground = MutedBrush(), HorizontalAlignment = HorizontalAlignment.Right });
        Grid.SetColumn(amtPanel, 2); top.Children.Add(amtPanel);

        // Inline Stepper [-] [+]
        var delta = item.IsScaled ? 1m : 100m;
        var steppers = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        var minusBtn = new Button
        {
            Width = 26, Height = 26, CornerRadius = new CornerRadius(13), Padding = new Thickness(0),
            Background = new SolidColorBrush(Color.Parse("#14FFFFFF")),
            BorderBrush = new SolidColorBrush(Color.Parse("#33FFFFFF")),
            BorderThickness = new Thickness(1),
            Content = VectorIcons.CreateStrokeIcon(VectorIcons.Minus, 11, Brushes.White, 2.2),
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        minusBtn.Click += async (_, _) =>
        {
            var updated = SmartLedgerParser.AdjustItemAmount(_rawLedgerText, item, -delta);
            await SaveAndReparseLedgerAsync(updated, $"Adjusted {item.DisplayName}");
        };
        var plusBtn = new Button
        {
            Width = 26, Height = 26, CornerRadius = new CornerRadius(13), Padding = new Thickness(0),
            Background = new SolidColorBrush(secCol) { Opacity = 0.25 },
            BorderBrush = new SolidColorBrush(secCol) { Opacity = 0.50 },
            BorderThickness = new Thickness(1),
            Content = VectorIcons.CreateStrokeIcon(VectorIcons.Plus, 11, Brushes.White, 2.2),
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        plusBtn.Click += async (_, _) =>
        {
            var updated = SmartLedgerParser.AdjustItemAmount(_rawLedgerText, item, delta);
            await SaveAndReparseLedgerAsync(updated, $"Adjusted {item.DisplayName}");
        };
        steppers.Children.Add(minusBtn);
        steppers.Children.Add(plusBtn);
        Grid.SetColumn(steppers, 3); top.Children.Add(steppers);
        rowStack.Children.Add(top);

        // Progress Bar (% of section)
        if (item.PercentageOfSection > 0)
        {
            var pct = Math.Clamp((double)item.PercentageOfSection, 0, 1);
            var pg = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 8 };
            pg.Children.Add(new Border
            {
                Height = 4, CornerRadius = new CornerRadius(2), Background = new SolidColorBrush(Color.Parse("#14FFFFFF")),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new Grid
                {
                    ColumnDefinitions = new ColumnDefinitions($"{Math.Max(0.01, pct):0.###}*,{Math.Max(0.001, 1 - pct):0.###}*"),
                    Children = { new Border { CornerRadius = new CornerRadius(2), Background = new SolidColorBrush(secCol) } }
                }
            });
            var pctTxt = new TextBlock { Text = $"{pct * 100:0.0}%", FontSize = 10, FontWeight = FontWeight.SemiBold, Foreground = new SolidColorBrush(secCol) };
            Grid.SetColumn(pctTxt, 1); pg.Children.Add(pctTxt);
            rowStack.Children.Add(pg);
        }

        // Note Chips
        if (item.HasNotes)
        {
            var notesWrap = new WrapPanel();
            foreach (var n in item.Notes)
            {
                var chip = new Button
                {
                    Content = n,
                    FontSize = 10,
                    FontFamily = new FontFamily("monospace"),
                    Foreground = MutedBrush(),
                    Background = new SolidColorBrush(Color.Parse("#10FFFFFF")),
                    BorderThickness = new Thickness(0),
                    CornerRadius = new CornerRadius(10),
                    Padding = new Thickness(7, 2),
                    Margin = new Thickness(0, 0, 5, 2),
                    Cursor = new Cursor(StandardCursorType.Hand)
                };
                chip.Click += (_, _) => OpenQuickAdjust(item);
                notesWrap.Children.Add(chip);
            }
            rowStack.Children.Add(notesWrap);
        }

        return new Border
        {
            Background = new SolidColorBrush(Color.Parse("#08FFFFFF")),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(11, 9),
            Child = rowStack
        };
    }

    // ── Tab 2: Stocks & Watchlist ──────────────────────────────────────────

    private void BuildStocksTab()
    {
        // Market Filter Chips + Symbol Lookup Bar
        var topBar = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 12 };
        var filters = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        foreach (var (lbl, val) in new[] { ("All", (string?)null), ("Equity", "Equity"), ("Crypto", "Crypto"), ("Forex", "Forex") })
        {
            var isSel = string.Equals(_marketFilter, val, StringComparison.OrdinalIgnoreCase);
            var fb = new Button
            {
                Content = lbl,
                Padding = new Thickness(13, 6),
                CornerRadius = new CornerRadius(15),
                FontSize = 12,
                FontWeight = FontWeight.SemiBold,
                Foreground = isSel ? Brushes.White : MutedBrush(),
                Background = isSel ? new SolidColorBrush(Color.Parse("#4500E676")) : new SolidColorBrush(Color.Parse("#10FFFFFF")),
                BorderBrush = isSel ? new SolidColorBrush(Color.Parse("#8C00E676")) : new SolidColorBrush(Color.Parse("#1FFFFFFF")),
                BorderThickness = new Thickness(1),
                Cursor = new Cursor(StandardCursorType.Hand)
            };
            fb.Click += (_, _) => { _marketFilter = val; RenderActiveTab(); };
            filters.Children.Add(fb);
        }
        topBar.Children.Add(filters);

        var lookup = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"), ColumnSpacing = 6, HorizontalAlignment = HorizontalAlignment.Right, MinWidth = 310 };
        var box = new TextBox { Text = _lookupInput, PlaceholderText = "Lookup (e.g. AAPL,BTC-USD)" };
        box.TextChanged += (_, _) => _lookupInput = box.Text ?? "";
        var goBtn = new Button { Content = "Lookup", Classes = { "quickChip" }, Padding = new Thickness(12, 6) };
        goBtn.Click += async (_, _) =>
        {
            var syms = _lookupInput.Split([',', ' ', ';'], StringSplitOptions.RemoveEmptyEntries).Select(s => s.Trim().ToUpperInvariant()).Distinct().ToList();
            if (syms.Count == 0) return;
            _quotes = await _finances.GetStockQuotesAsync(syms, forceRefresh: true);
            RenderActiveTab();
        };
        var wlBtn = new Button { Content = "Watchlist", Classes = { "quickChip" }, Padding = new Thickness(12, 6) };
        wlBtn.Click += async (_, _) => await LoadWatchlistInternalAsync(true);
        Grid.SetColumn(goBtn, 1); Grid.SetColumn(wlBtn, 2);
        lookup.Children.Add(box); lookup.Children.Add(goBtn); lookup.Children.Add(wlBtn);
        Grid.SetColumn(lookup, 1); topBar.Children.Add(lookup);
        ContentHost.Children.Add(topBar);

        var filtered = _quotes.Where(q => string.IsNullOrEmpty(_marketFilter) || string.Equals(q.MarketType, _marketFilter, StringComparison.OrdinalIgnoreCase)).ToList();
        if (filtered.Count == 0)
        {
            ContentHost.Children.Add(Card(new TextBlock { Text = "No quotes in this market category. Click Watchlist or enter symbols above.", FontSize = 13, Foreground = MutedBrush(), HorizontalAlignment = HorizontalAlignment.Center }, 24, "#00E676"));
            return;
        }

        foreach (var q in filtered)
        {
            var pos = q.Change >= 0;
            var chCol = pos ? "#00E676" : "#FF2D55";
            var stack = new StackPanel { Spacing = 10 };
            var main = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 12 };
            main.Children.Add(new Border
            {
                Width = 38, Height = 38, CornerRadius = new CornerRadius(19),
                Background = new SolidColorBrush(Color.Parse("#14FFFFFF")),
                Child = new TextBlock { Text = q.Symbol.Length > 2 ? q.Symbol[..2] : q.Symbol, FontSize = 12, FontWeight = FontWeight.Bold, Foreground = GreenBrush(), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
            });
            var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 1 };
            names.Children.Add(new TextBlock { Text = q.Symbol, FontSize = 15.5, FontWeight = FontWeight.Bold, Foreground = Brushes.White });
            names.Children.Add(new TextBlock { Text = $"{q.CompanyName} · {q.MarketType}", FontSize = 11.5, Foreground = MutedBrush(), TextTrimming = TextTrimming.CharacterEllipsis });
            Grid.SetColumn(names, 1); main.Children.Add(names);

            var price = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right, Spacing = 3 };
            price.Children.Add(new TextBlock { Text = $"{q.CurrencySymbol}{q.CurrentPrice:N2}", FontSize = 16, FontWeight = FontWeight.Bold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Right });
            price.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(10),
                Background = new SolidColorBrush(Color.Parse(chCol)) { Opacity = 0.16 },
                Padding = new Thickness(7, 2),
                HorizontalAlignment = HorizontalAlignment.Right,
                Child = new TextBlock { Text = $"{(pos ? "▲" : "▼")} {q.PercentChange:+0.00;-0.00}%", FontSize = 11, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(Color.Parse(chCol)) }
            });
            Grid.SetColumn(price, 2); main.Children.Add(price);
            stack.Children.Add(main);

            if (q.DayLow.HasValue && q.DayHigh.HasValue)
            {
                stack.Children.Add(new Border { Height = 1, Background = new SolidColorBrush(Color.Parse("#14FFFFFF")) });
                var footer = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
                footer.Children.Add(new TextBlock { Text = $"DAY RANGE  {q.DayLow:N2} – {q.DayHigh:N2}", FontSize = 10.5, FontWeight = FontWeight.SemiBold, Foreground = MutedBrush() });
                if (q.Volume.HasValue && q.Volume.Value > 0)
                {
                    var volTxt = new TextBlock { Text = $"VOL  {FormatVolume(q.Volume.Value)}", FontSize = 10.5, FontWeight = FontWeight.SemiBold, Foreground = MutedBrush() };
                    Grid.SetColumn(volTxt, 1); footer.Children.Add(volTxt);
                }
                stack.Children.Add(footer);
            }
            ContentHost.Children.Add(Card(stack, 14, chCol));
        }
    }

    // ── Tab 3: World (Macro & Global Real Rates Heatmap) ───────────────────

    private void BuildWorldTab()
    {
        // Global Pulse
        var pulse = new StackPanel { Spacing = 12 };
        var pHdr = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        pHdr.Children.Add(new TextBlock { Text = "Global Pulse", FontSize = 16, FontWeight = FontWeight.Bold, Foreground = CyanBrush() });
        var pSub = new TextBlock { Text = "6 Core Pillars", FontSize = 11.5, Foreground = MutedBrush(), VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(pSub, 1); pHdr.Children.Add(pSub);
        pulse.Children.Add(pHdr);

        if (_macros.Count == 0)
            pulse.Children.Add(new TextBlock { Text = "Loading macro indicators...", FontSize = 12.5, Foreground = MutedBrush() });
        else
        {
            foreach (var m in _macros)
            {
                var colHex = m.IsPositive ? "#00E676" : "#FF2D55";
                var rowStack = new StackPanel { Spacing = 8 };
                var top = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 12 };
                top.Children.Add(new Border
                {
                    Width = 36, Height = 36, CornerRadius = new CornerRadius(10),
                    Background = new SolidColorBrush(Color.Parse("#14FFFFFF")),
                    Child = new TextBlock { Text = m.Emoji, FontSize = 18, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
                });
                var meta = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                meta.Children.Add(new TextBlock { Text = m.Name, FontSize = 14, FontWeight = FontWeight.Bold, Foreground = Brushes.White });
                meta.Children.Add(new TextBlock { Text = m.Pillar, FontSize = 11, Foreground = MutedBrush() });
                Grid.SetColumn(meta, 1); top.Children.Add(meta);
                var val = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
                val.Children.Add(new TextBlock { Text = $"{m.CurrencySymbol}{m.CurrentPrice:N2}", FontSize = 14.5, FontWeight = FontWeight.Bold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Right });
                val.Children.Add(new TextBlock { Text = $"{(m.IsPositive ? "↗" : "↘")} {m.PercentChange:+0.00;-0.00}%", FontSize = 11, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(Color.Parse(colHex)), HorizontalAlignment = HorizontalAlignment.Right });
                Grid.SetColumn(val, 2); top.Children.Add(val);
                rowStack.Children.Add(top);

                if (!string.IsNullOrWhiteSpace(m.Insight))
                {
                    rowStack.Children.Add(new Border
                    {
                        Background = new SolidColorBrush(Color.Parse("#0FFFFFFF")),
                        CornerRadius = new CornerRadius(8),
                        Padding = new Thickness(10, 5),
                        Child = new TextBlock { Text = m.Insight, FontSize = 11.5, Foreground = new SolidColorBrush(Color.Parse("#D9FFFFFF")) }
                    });
                }
                pulse.Children.Add(new Border { Background = new SolidColorBrush(Color.Parse("#0AFFFFFF")), CornerRadius = new CornerRadius(14), Padding = new Thickness(12), Child = rowStack });
            }
        }
        ContentHost.Children.Add(Card(pulse, 18, "#00E5FF"));

        // Global Real Rates Heatmap
        var heat = new StackPanel { Spacing = 12 };
        var hHdr = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        hHdr.Children.Add(new TextBlock { Text = "Global Real Rates", FontSize = 16, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(Color.Parse("#FF9500")) });
        var hEq = new TextBlock { Text = "Rate − Inflation", FontSize = 11.5, Foreground = MutedBrush(), VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(hEq, 1); hHdr.Children.Add(hEq);
        heat.Children.Add(hHdr);
        heat.Children.Add(new TextBlock { Text = "Capital flows toward higher real yields. Positive real rates attract global liquidity.", FontSize = 12, Foreground = MutedBrush() });

        // Scale Legend
        var legend = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 8 };
        legend.Children.Add(new TextBlock { Text = "Negative", FontSize = 10, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(Color.Parse("#FF2D55")) });
        var gradBar = new Border
        {
            Height = 6, CornerRadius = new CornerRadius(3), VerticalAlignment = VerticalAlignment.Center,
            Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
                GradientStops = [new GradientStop(Color.Parse("#FF2D55"), 0), new GradientStop(Color.Parse("#FF9500"), 0.5), new GradientStop(Color.Parse("#00E676"), 1)]
            }
        };
        Grid.SetColumn(gradBar, 1); legend.Children.Add(gradBar);
        var highLbl = new TextBlock { Text = "High Yield", FontSize = 10, FontWeight = FontWeight.Bold, Foreground = GreenBrush() };
        Grid.SetColumn(highLbl, 2); legend.Children.Add(highLbl);
        heat.Children.Add(legend);

        foreach (var c in _heatmapRows.Take(28))
        {
            var rHex = c.RealRate >= 0 ? "#00E676" : "#FF2D55";
            var rCol = Color.Parse(rHex);
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("38,*,Auto,Auto,Auto"), ColumnSpacing = 10 };
            row.Children.Add(new TextBlock { Text = c.CountryCode, FontSize = 11.5, FontWeight = FontWeight.Bold, FontFamily = new FontFamily("monospace"), Foreground = CyanBrush(), VerticalAlignment = VerticalAlignment.Center });
            var cn = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            cn.Children.Add(new TextBlock { Text = c.CountryName, FontSize = 13, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White });
            cn.Children.Add(new TextBlock { Text = $"{c.CurrencyCode} · {c.Region}", FontSize = 10, Foreground = MutedBrush() });
            Grid.SetColumn(cn, 1); row.Children.Add(cn);
            var eq = new TextBlock { Text = $"{c.InterestRate:0.00}% − {c.InflationRate:0.00}% =", FontSize = 11.5, FontFamily = new FontFamily("monospace"), Foreground = MutedBrush(), VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(eq, 2); row.Children.Add(eq);
            var pill = new Border
            {
                CornerRadius = new CornerRadius(12),
                Background = new SolidColorBrush(rCol) { Opacity = 0.16 },
                Padding = new Thickness(9, 4),
                MinWidth = 68,
                Child = new TextBlock { Text = $"{c.RealRate:+0.00;-0.00}%", FontSize = 12, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(rCol), HorizontalAlignment = HorizontalAlignment.Center }
            };
            Grid.SetColumn(pill, 4); row.Children.Add(pill);
            heat.Children.Add(new Border { Background = new SolidColorBrush(Color.Parse("#08FFFFFF")), CornerRadius = new CornerRadius(10), Padding = new Thickness(10, 7), Child = row });
        }
        ContentHost.Children.Add(Card(heat, 18, "#FF9500"));
    }

    // ── Modals: Quick Adjust / Add Item / Raw Editor ───────────────────────

    private void OpenQuickAdjust(SmartLedgerItem item)
    {
        _adjustTarget = item;
        var (_, hex) = SectionStyle(item.SectionName);
        var col = Color.Parse(hex);
        QaSectionBadge.Background = new SolidColorBrush(col) { Opacity = 0.18 };
        QaSectionText.Text = item.SectionName.ToUpperInvariant();
        QaSectionText.Foreground = new SolidColorBrush(col);
        QaTitleText.Text = item.DisplayName;
        QaAmountHeroText.Text = item.FormattedCalculatedAmount;
        QaUnitHintText.Text = item.IsScaled ? $"Raw DSL: {item.FormattedRawAmount} (1 unit = 100 Lei)" : "Unscaled Lei value";
        QaAmountLabel.Text = item.IsScaled ? "RAW DSL VALUE (1 = 100 LEI)" : "EXACT AMOUNT (LEI)";
        QaAmountBox.Text = item.RawAmount % 1 == 0 ? $"{item.RawAmount:0}" : $"{item.RawAmount:0.##}";
        QaNotesBox.Text = item.NotesDisplay;
        UpdateQaPreview();

        QaDeltaChipsPanel.Children.Clear();
        var deltas = item.IsScaled
            ? new[] { (-5m, "-500"), (-2m, "-200"), (-1m, "-100"), (1m, "+100"), (2m, "+200"), (5m, "+500"), (10m, "+1.000") }
            : new[] { (-1000m, "-1.000"), (-500m, "-500"), (500m, "+500"), (1000m, "+1.000"), (5000m, "+5.000") };

        foreach (var (d, lbl) in deltas)
        {
            var isNeg = d < 0;
            var dCol = Color.Parse(isNeg ? "#FF2D55" : "#00E676");
            var chip = new Button
            {
                Content = $"{lbl} Lei",
                Margin = new Thickness(0, 0, 6, 6),
                Padding = new Thickness(12, 7),
                CornerRadius = new CornerRadius(12),
                FontSize = 12,
                FontWeight = FontWeight.Bold,
                Foreground = new SolidColorBrush(dCol),
                Background = new SolidColorBrush(dCol) { Opacity = 0.14 },
                BorderBrush = new SolidColorBrush(dCol) { Opacity = 0.35 },
                BorderThickness = new Thickness(1),
                Cursor = new Cursor(StandardCursorType.Hand)
            };
            chip.Click += async (_, _) =>
            {
                QuickAdjustScrim.IsVisible = false;
                var updated = SmartLedgerParser.AdjustItemAmount(_rawLedgerText, item, d);
                await SaveAndReparseLedgerAsync(updated, $"Adjusted {item.DisplayName}");
            };
            QaDeltaChipsPanel.Children.Add(chip);
        }
        QuickAdjustScrim.IsVisible = true;
        _qaDeleteArmed = false;
        QaDeleteBtn.Content = "Delete";
        _qaDeleteResetTimer?.Stop();
    }

    private DateTime _lastLiveQuotesRefreshUtc = DateTime.MinValue;
    private void OnLiveQuotesUpdated()
    {
        if ((DateTime.UtcNow - _lastLiveQuotesRefreshUtc).TotalSeconds < 2.0) return;
        _lastLiveQuotesRefreshUtc = DateTime.UtcNow;
        _ = LoadWatchlistInternalAsync(false);
    }

    private void OnQaAmountChanged(object? sender, TextChangedEventArgs e) => UpdateQaPreview();
    private void UpdateQaPreview()
    {
        if (_adjustTarget == null) return;
        var clean = (QaAmountBox.Text ?? "").Trim().Replace(',', '.');
        if (decimal.TryParse(clean, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var val))
        {
            if (_adjustTarget.Currency == "EUR")
                QaLivePreviewText.Text = $"= {val:N0} EUR (~{val * 5.0m:N0} Lei)";
            else
                QaLivePreviewText.Text = _adjustTarget.IsScaled ? $"= {val * 100m:N0} Lei" : $"= {val:N0} Lei";
        }
        else
            QaLivePreviewText.Text = "";
    }

    private async void OnQaSaveClick(object? sender, RoutedEventArgs e)
    {
        if (_adjustTarget == null) return;
        var clean = (QaAmountBox.Text ?? "").Trim().Replace(',', '.');
        if (!decimal.TryParse(clean, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var val)) return;
        QuickAdjustScrim.IsVisible = false;
        var updated = SmartLedgerParser.UpdateItemAmountAndNote(_rawLedgerText, _adjustTarget.LineIndex, val, QaNotesBox.Text?.Trim(), _adjustTarget.NotesDisplay);
        await SaveAndReparseLedgerAsync(updated, $"Updated {_adjustTarget.DisplayName}");
    }

    private async void OnQaDeleteClick(object? sender, RoutedEventArgs e)
    {
        if (_adjustTarget == null) return;
        if (!_qaDeleteArmed)
        {
            _qaDeleteArmed = true;
            QaDeleteBtn.Content = "Confirm Delete?";
            _qaDeleteResetTimer?.Stop();
            _qaDeleteResetTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
            _qaDeleteResetTimer.Tick += (_, _) =>
            {
                _qaDeleteArmed = false;
                QaDeleteBtn.Content = "Delete";
                _qaDeleteResetTimer?.Stop();
            };
            _qaDeleteResetTimer.Start();
            return;
        }
        _qaDeleteResetTimer?.Stop();
        _qaDeleteArmed = false;
        QaDeleteBtn.Content = "Delete";
        QuickAdjustScrim.IsVisible = false;
        var updated = SmartLedgerParser.DeleteItem(_rawLedgerText, _adjustTarget.LineIndex);
        await SaveAndReparseLedgerAsync(updated, $"Deleted {_adjustTarget.DisplayName}");
    }

    private void OpenAddItemModal(string sectionName)
    {
        _addSection = sectionName;
        AddNameBox.Text = "";
        AddAmountBox.Text = "";
        AddNoteBox.Text = "";
        AddPreviewText.Text = "";
        RebuildAddSectionPills();
        AddItemScrim.IsVisible = true;
        AddNameBox.Focus();
    }

    private void RebuildAddSectionPills()
    {
        AddSectionPills.Children.Clear();
        var isScaled = !_addSection.Equals("Deposit", StringComparison.OrdinalIgnoreCase);
        AddAmountLabel.Text = isScaled ? "RAW DSL VALUE (1 = 100 LEI)" : "AMOUNT (LEI)";
        foreach (var s in new[] { "Incoming", "Outgoing", "Deposit" })
        {
            var isSel = _addSection.Equals(s, StringComparison.OrdinalIgnoreCase);
            var (_, hex) = SectionStyle(s);
            var col = Color.Parse(hex);
            var b = new Button
            {
                Content = s,
                Padding = new Thickness(14, 6),
                CornerRadius = new CornerRadius(14),
                FontWeight = FontWeight.Bold,
                Foreground = isSel ? new SolidColorBrush(col) : MutedBrush(),
                Background = isSel ? new SolidColorBrush(col) { Opacity = 0.2 } : new SolidColorBrush(Color.Parse("#0FFFFFFF")),
                BorderBrush = isSel ? new SolidColorBrush(col) : new SolidColorBrush(Color.Parse("#1FFFFFFF")),
                BorderThickness = new Thickness(1),
                Cursor = new Cursor(StandardCursorType.Hand)
            };
            b.Click += (_, _) => { _addSection = s; RebuildAddSectionPills(); UpdateAddPreview(); };
            AddSectionPills.Children.Add(b);
        }
    }

    private void OnAddAmountChanged(object? sender, TextChangedEventArgs e) => UpdateAddPreview();
    private void UpdateAddPreview()
    {
        var isScaled = !_addSection.Equals("Deposit", StringComparison.OrdinalIgnoreCase);
        var clean = (AddAmountBox.Text ?? "").Trim().Replace(',', '.');
        if (decimal.TryParse(clean, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var val))
            AddPreviewText.Text = isScaled ? $"= {val * 100m:N0} Lei" : $"= {val:N0} Lei";
        else
            AddPreviewText.Text = "";
    }

    private async void OnAddSubmitClick(object? sender, RoutedEventArgs e)
    {
        var name = AddNameBox.Text?.Trim();
        var clean = (AddAmountBox.Text ?? "").Trim().Replace(',', '.');
        if (string.IsNullOrEmpty(name) || !decimal.TryParse(clean, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var val)) return;
        AddItemScrim.IsVisible = false;
        var note = string.IsNullOrWhiteSpace(AddNoteBox.Text) ? null : AddNoteBox.Text.Trim();
        var updated = SmartLedgerParser.AddItem(_rawLedgerText, _addSection, name, val, note);
        await SaveAndReparseLedgerAsync(updated, $"Added {name}");
    }

    private void OpenRawEditor()
    {
        RawLedgerBox.Text = _rawLedgerText;
        RawEditorScrim.IsVisible = true;
    }

    private void OnRawRecalcClick(object? sender, RoutedEventArgs e) =>
        RawLedgerBox.Text = SmartLedgerParser.RecalculateTotals(RawLedgerBox.Text ?? "");

    private async void OnRawSaveClick(object? sender, RoutedEventArgs e)
    {
        RawEditorScrim.IsVisible = false;
        await SaveAndReparseLedgerAsync(RawLedgerBox.Text ?? "", "Saved SmartLedger DSL");
    }

    // ── Helpers ────────────────────────────────────────────────────────────

    private Border Card(Control content, double padding, string lcarsAccentHex)
    {
        var border = new Border { Padding = new Thickness(padding), Child = content };
        LiquidGlassCardStyle.ApplyTo(border, _skin, 20, keepPadding: true);
        if (_skin.IsLcars()) border.BorderBrush = new SolidColorBrush(Color.Parse(lcarsAccentHex));
        return border;
    }

    private static (string Title, string Hex) SectionStyle(string name) => name.ToLowerInvariant() switch
    {
        "incoming" => ("Incoming", "#AF52DE"),
        "outgoing" => ("Outgoing", "#FF9500"),
        "balance" => ("Balance", "#00E5FF"),
        "dentist" => ("Dentist", "#FF2D55"),
        "deposit" => ("Deposits & Savings", "#00E676"),
        _ => (name, "#00E5FF")
    };

    private static string FormatVolume(long v) =>
        v >= 1_000_000_000 ? $"{v / 1_000_000_000.0:0.0}B"
        : v >= 1_000_000 ? $"{v / 1_000_000.0:0.0}M"
        : v >= 1_000 ? $"{v / 1_000.0:0.0}K"
        : v.ToString();

    private void ShowStatus(string msg) { StatusText.IsVisible = true; StatusText.Text = msg; }
    private static SolidColorBrush GreenBrush() => new(Color.Parse("#00E676"));
    private static SolidColorBrush CyanBrush() => new(Color.Parse("#00E5FF"));
    private static SolidColorBrush MutedBrush() => new(Color.Parse("#9FB3C8"));

    private void OnBackClick(object? sender, RoutedEventArgs e) => NavigateBackRequested?.Invoke();
    private async void OnRefreshAllClick(object? sender, RoutedEventArgs e)
    {
        ShowStatus("Refreshing SmartLedger, Watchlist & Global Macro...");
        await Task.WhenAll(LoadLedgerAsync(true), LoadWatchlistInternalAsync(true), LoadWorldAsync(true));
        ShowStatus($"Updated {DateTime.Now:HH:mm:ss}");
    }
    private void OnCloseQuickAdjustClick(object? sender, RoutedEventArgs e) => QuickAdjustScrim.IsVisible = false;
    private void OnQuickAdjustScrimPressed(object? sender, PointerPressedEventArgs e) { if (ReferenceEquals(e.Source, QuickAdjustScrim)) QuickAdjustScrim.IsVisible = false; }
    private void OnCloseAddItemClick(object? sender, RoutedEventArgs e) => AddItemScrim.IsVisible = false;
    private void OnAddItemScrimPressed(object? sender, PointerPressedEventArgs e) { if (ReferenceEquals(e.Source, AddItemScrim)) AddItemScrim.IsVisible = false; }
    private void OnCloseRawEditorClick(object? sender, RoutedEventArgs e) => RawEditorScrim.IsVisible = false;
    private void OnRawEditorScrimPressed(object? sender, PointerPressedEventArgs e) { if (ReferenceEquals(e.Source, RawEditorScrim)) RawEditorScrim.IsVisible = false; }
}
