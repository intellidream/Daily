using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Daily.Linux.Controls;
using Daily.Linux.Services;
using Daily.Models;
using Daily.Models.Health;
using Daily.Services;
using Daily.Services.Finances;
using Daily_WinUI.Services.Cosmos;
using Microsoft.Extensions.DependencyInjection;

namespace Daily.Linux.Views;

public partial class DashboardView : UserControl
{
    private readonly LinuxAuthService _auth;
    private readonly LinuxUserAvatarService _avatar;
    private readonly IHabitsService _habits;
    private readonly LinuxWeatherService _weather;
    private readonly LinuxHealthService _health;
    private readonly IFinancesService _finances;
    private readonly ITagdosService _tagdos;
    private readonly IRssFeedService _rss;
    private readonly LinuxNewsStore _newsStore;
    private readonly LinuxCalendarService _calendar;
    private readonly IPoesisService _poesis;
    private readonly LinuxPrismService _prism;
    private readonly LinuxPositronService _positron;
    private readonly IAstronomyService _astro = AstronomyService.Shared;
    private readonly CosmosCatalogRepository _catalog = CosmosCatalogRepository.Shared;

    private readonly Dictionary<string, Control> _cardRegistry = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Border> _cardSurfaceMap = new(StringComparer.OrdinalIgnoreCase);
    private AppUiSkin _currentSkin = AppUiSkin.LiquidGlass;
    private bool _inlineArrangeMode;
    private int _lastStepsCount;
    private int? _lastCloudCoverPct;
    private int? _lastReadinessScore;
    private bool _lastReadinessIsSleepFallback;
    private bool _healthCardCompact;
    private DashboardCardSize _tagdosSize = DashboardCardSize.Wide;
    private DashboardCardSize _poesisSize = DashboardCardSize.Wide;
    private DashboardCardSize _prismSize = DashboardCardSize.Wide;
    private DashboardCardSize _calendarSize = DashboardCardSize.Wide;

    public event Action<string>? NavigateRequested;
    public event Action<string, string>? OpenUrlInPrismRequested;
    public event Action? SyncRequested;
    public event Action? VeilToggleRequested;
    public event Action? SettingsRequested;
    public event Action? OpenBriefingRequested;
    public event Action? CustomizeRequested;
    public event Action? DashboardLayoutChanged;

    public DashboardView()
    {
        InitializeComponent();

        _auth = App.Services.GetRequiredService<LinuxAuthService>();
        _avatar = App.Services.GetRequiredService<LinuxUserAvatarService>();
        _habits = App.Services.GetRequiredService<IHabitsService>();
        _weather = App.Services.GetRequiredService<LinuxWeatherService>();
        _health = App.Services.GetRequiredService<LinuxHealthService>();
        _finances = App.Services.GetRequiredService<IFinancesService>();
        _tagdos = App.Services.GetRequiredService<ITagdosService>();
        _rss = App.Services.GetRequiredService<IRssFeedService>();
        _newsStore = App.Services.GetRequiredService<LinuxNewsStore>();
        _calendar = App.Services.GetRequiredService<LinuxCalendarService>();
        _poesis = App.Services.GetRequiredService<IPoesisService>();
        _prism = App.Services.GetRequiredService<LinuxPrismService>();
        _positron = App.Services.GetRequiredService<LinuxPositronService>();

        RegisterModularCards();
        MountVectorIcons();

        ScrollSafeTapHelper.Attach(HeroGreetingBorder, () => OpenBriefingRequested?.Invoke());
        ScrollSafeTapHelper.Attach(HabitsWaterBlock, () => NavigateRequested?.Invoke("habits/water"), canTap: () => !_inlineArrangeMode);
        ScrollSafeTapHelper.Attach(HabitsSmokesBlock, () => NavigateRequested?.Invoke("habits/smokes"), canTap: () => !_inlineArrangeMode);
        ScrollSafeTapHelper.Attach(HabitsCard, () => NavigateRequested?.Invoke("habits"), canTap: () => !_inlineArrangeMode);

        StepsProgressTrack.SizeChanged += (_, _) => UpdateStepsProgressBarWidth();

        _habits.OnHabitsUpdated += () => Dispatcher.UIThread.Post(() => _ = RefreshHabitsCardAsync());
        _tagdos.DataChanged += (_, _) => Dispatcher.UIThread.Post(() => _ = RefreshTagdosCardAsync());
        _rss.OnItemsUpdated += () => Dispatcher.UIThread.Post(RefreshNewsCard);
        _newsStore.StateChanged += () => Dispatcher.UIThread.Post(RefreshNewsCard);
        _calendar.EventsChanged += () => Dispatcher.UIThread.Post(() => _ = RefreshCalendarCardAsync());
        _positron.StateChanged += () => Dispatcher.UIThread.Post(RefreshPositronCard);
        _avatar.AvatarChanged += bmp => Dispatcher.UIThread.Post(() => ApplyHeroAvatar(bmp));

        ApplyHeroAvatar(_avatar.CurrentAvatar);
        ApplyDashboardVisibility();
    }

    private void RegisterModularCards()
    {
        _cardRegistry[DashboardWidgetCatalog.Weather] = WeatherCardBtn;
        _cardRegistry[DashboardWidgetCatalog.Cosmos] = CosmosCardBtn;
        _cardRegistry[DashboardWidgetCatalog.News] = NewsCardBtn;
        _cardRegistry[DashboardWidgetCatalog.Calendar] = CalendarCardBtn;
        _cardRegistry[DashboardWidgetCatalog.Health] = HealthCardBtn;
        _cardRegistry[DashboardWidgetCatalog.Habits] = HabitsCard;
        _cardRegistry[DashboardWidgetCatalog.Finances] = MoneyCardBtn;
        _cardRegistry[DashboardWidgetCatalog.TagdosNotes] = TagdosCardBtn;
        _cardRegistry[DashboardWidgetCatalog.Poesis] = PoesisCardBtn;
        _cardRegistry[DashboardWidgetCatalog.Prism] = PrismCardBtn;
        _cardRegistry[DashboardWidgetCatalog.Positron] = PositronCardBtn;

        _cardSurfaceMap[DashboardWidgetCatalog.Weather] = WeatherCard;
        _cardSurfaceMap[DashboardWidgetCatalog.Cosmos] = CosmosCard;
        _cardSurfaceMap[DashboardWidgetCatalog.News] = NewsCard;
        _cardSurfaceMap[DashboardWidgetCatalog.Calendar] = CalendarCard;
        _cardSurfaceMap[DashboardWidgetCatalog.Health] = HealthCard;
        _cardSurfaceMap[DashboardWidgetCatalog.Habits] = HabitsCard;
        _cardSurfaceMap[DashboardWidgetCatalog.Finances] = MoneyCard;
        _cardSurfaceMap[DashboardWidgetCatalog.TagdosNotes] = TagdosCard;
        _cardSurfaceMap[DashboardWidgetCatalog.Poesis] = PoesisCard;
        _cardSurfaceMap[DashboardWidgetCatalog.Prism] = PrismCard;
        _cardSurfaceMap[DashboardWidgetCatalog.Positron] = PositronCard;

        CardStagingHost.Children.Clear();
    }

    private void MountVectorIcons()
    {
        HeroSyncBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Sync, 15, Brushes.White);
        HeroCustomizeBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Sliders, 15, Brushes.White);
        HeroVeilBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Veil, 15, Brushes.White);
        HeroSettingsBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Settings, 15, Brushes.White);
        HeroBriefingSparkleHost.Child = VectorIcons.CreateFillIcon(VectorIcons.Sparkles, 12.5, new SolidColorBrush(Color.Parse("#00E5FF")));

        WeatherIconHost.Child = VectorIcons.CreateStrokeIcon(VectorIcons.Weather, 14, new SolidColorBrush(Color.Parse("#00E5FF")));
        WeatherChevronHost.Child = VectorIcons.CreateStrokeIcon(VectorIcons.ChevronRight, 11, new SolidColorBrush(Color.Parse("#88FFFFFF")));
        WeatherCondIconHost.Child = VectorIcons.CreateStrokeIcon(VectorIcons.Cloud, 15, new SolidColorBrush(Color.Parse("#BAE6FD")));
        WeatherHumIconHost.Child = VectorIcons.CreateStrokeIcon(VectorIcons.Drop, 11, new SolidColorBrush(Color.Parse("#00E5FF")));
        WeatherWindIconHost.Child = VectorIcons.CreateStrokeIcon(VectorIcons.Wind, 11, new SolidColorBrush(Color.Parse("#94A3B8")));

        HabitsIconHost.Child = VectorIcons.CreateFillIcon(VectorIcons.Drop, 13, new SolidColorBrush(Color.Parse("#00E5FF")));
        HabitsChevronHost.Child = VectorIcons.CreateStrokeIcon(VectorIcons.ChevronRight, 11, new SolidColorBrush(Color.Parse("#00E5FF")));
        WaterRingIconHost.Child = VectorIcons.CreateFillIcon(VectorIcons.Drop, 12, new SolidColorBrush(Color.Parse("#00E5FF")));
        SmokesRingIconHost.Child = VectorIcons.CreateFillIcon(VectorIcons.Flame, 12, new SolidColorBrush(Color.Parse("#00FFB2")));

        HealthIconHost.Child = VectorIcons.CreateFillIcon(VectorIcons.Heart, 13, new SolidColorBrush(Color.Parse("#FF2D55")));
        ReadinessIconHost.Child = VectorIcons.CreateFillIcon(VectorIcons.Bolt, 9.5, new SolidColorBrush(Color.Parse("#00E676")));
        StepsLabelIconHost.Child = VectorIcons.CreateStrokeIcon(VectorIcons.Activity, 9.5, new SolidColorBrush(Color.Parse("#FF2D55")), 2.0);
        HeartLabelIconHost.Child = VectorIcons.CreateStrokeIcon(VectorIcons.Activity, 9.5, new SolidColorBrush(Color.Parse("#FF2D55")), 2.0);
        HeartRestIconHost.Child = VectorIcons.CreateFillIcon(VectorIcons.Heart, 7.5, new SolidColorBrush(Color.Parse("#FF2D55")));
        SleepIconHost.Child = VectorIcons.CreateFillIcon(VectorIcons.Moon, 9.5, new SolidColorBrush(Color.Parse("#00E5FF")));
        KcalIconHost.Child = VectorIcons.CreateFillIcon(VectorIcons.Flame, 8.5, new SolidColorBrush(Color.Parse("#FF9500")));
        HealthStressMascot.Update("zen", animate: false);

        MoneyIconHost.Child = VectorIcons.CreateStrokeIcon(VectorIcons.Finances, 13, new SolidColorBrush(Color.Parse("#00E676")));
        TagdosIconHost.Child = VectorIcons.CreateStrokeIcon(VectorIcons.Tagdos, 13, new SolidColorBrush(Color.Parse("#AF52DE")));
        CosmosIconHost.Child = VectorIcons.CreateFillIcon(VectorIcons.Moon, 13, new SolidColorBrush(Color.Parse("#FDE047")));
        NewsIconHost.Child = VectorIcons.CreateStrokeIcon(VectorIcons.News, 13, new SolidColorBrush(Color.Parse("#4A9EFF")));
        CalendarIconHost.Child = VectorIcons.CreateStrokeIcon(VectorIcons.Calendar, 13, new SolidColorBrush(Color.Parse("#38BDF8")));
        PoesisIconHost.Child = VectorIcons.CreateStrokeIcon(VectorIcons.Poesis, 13, new SolidColorBrush(Color.Parse("#C084FC")));
        PoesisVeilIconHost.Child = VectorIcons.CreateStrokeIcon(VectorIcons.Veil, 10, new SolidColorBrush(Color.Parse("#C084FC")), 1.8);
        PrismIconHost.Child = VectorIcons.CreateStrokeIcon(VectorIcons.Prism, 13, new SolidColorBrush(Color.Parse("#38BDF8")));
        PositronIconHost.Child = VectorIcons.CreateStrokeIcon(VectorIcons.Positron, 13, new SolidColorBrush(Color.Parse("#38BDF8")));
    }

    private void ApplyHeroAvatar(Avalonia.Media.Imaging.Bitmap? bmp)
    {
        if (bmp != null)
        {
            HeroAvatarImage.Source = bmp;
            HeroAvatarImage.IsVisible = true;
            HeroAvatarInitial.IsVisible = false;
        }
        else
        {
            HeroAvatarImage.IsVisible = false;
            HeroAvatarInitial.IsVisible = true;
        }
    }

    public void SetInlineArrangeMode(bool enabled)
    {
        _inlineArrangeMode = enabled;
        ArrangeModeBanner.IsVisible = enabled;
        RebuildModularLayout();
    }

    public void ApplyDashboardVisibility()
    {
        var s = LinuxSettingsService.Load();
        HeroBriefingSparkleBtn.IsVisible = s.SmartBriefingEnabled;
        LcarsBriefingPillBtn.IsVisible = s.SmartBriefingEnabled;
        HeroVeilBtn.IsVisible = s.LoreenVeilUnlocked;
        LcarsVeilBtn.IsVisible = s.LoreenVeilUnlocked;
        UpdateLcarsDecorations(LcarsHeroPanel.IsVisible, s);
        RebuildModularLayout();
    }

    public void RebuildModularLayout()
    {
        var s = LinuxSettingsService.Load();
        if (DashboardWidgetCatalog.EnsureInitialized(s))
            LinuxSettingsService.Save(s);

        HeroVeilBtn.IsVisible = s.LoreenVeilUnlocked;
        LcarsVeilBtn.IsVisible = s.LoreenVeilUnlocked;

        // Detach all registered card controls cleanly from previous parents
        foreach (var ctrl in _cardRegistry.Values)
            DetachFromParent(ctrl);
        ModularCardsHost.Children.Clear();

        var visible = s.DashboardWidgets!
            .Where(w => w.IsVisible && _cardRegistry.ContainsKey(w.Id))
            .ToList();

        var indexMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < visible.Count; i++)
            indexMap[visible[i].Id] = i;

        var rows = LinuxDashboardRowBuilder.BuildRows(visible);

        foreach (var row in rows)
        {
            switch (row)
            {
                case FullRow full:
                    ModularCardsHost.Children.Add(WrapCard(full.Item, indexMap[full.Item.Id], visible.Count));
                    break;

                case PairRow pair:
                {
                    var grid = new Grid
                    {
                        ColumnDefinitions = new ColumnDefinitions("*,*"),
                        ColumnSpacing = 12
                    };
                    var left = WrapCard(pair.Left, indexMap[pair.Left.Id], visible.Count);
                    var right = WrapCard(pair.Right, indexMap[pair.Right.Id], visible.Count);
                    Grid.SetColumn(left, 0);
                    Grid.SetColumn(right, 1);
                    grid.Children.Add(left);
                    grid.Children.Add(right);
                    ModularCardsHost.Children.Add(grid);
                    break;
                }

                case TallWithSmallsRow tws:
                {
                    var grid = new Grid
                    {
                        ColumnDefinitions = new ColumnDefinitions("*,*"),
                        ColumnSpacing = 12
                    };
                    var tallCtrl = WrapCard(tws.Tall, indexMap[tws.Tall.Id], visible.Count);
                    var smallStack = new StackPanel { Spacing = 14 };
                    foreach (var sm in tws.Smalls)
                        smallStack.Children.Add(WrapCard(sm, indexMap[sm.Id], visible.Count));

                    Grid.SetColumn(tallCtrl, tws.TallOnLeft ? 0 : 1);
                    Grid.SetColumn(smallStack, tws.TallOnLeft ? 1 : 0);
                    grid.Children.Add(tallCtrl);
                    grid.Children.Add(smallStack);
                    ModularCardsHost.Children.Add(grid);
                    break;
                }

                case SingleSmallRow single:
                {
                    var grid = new Grid
                    {
                        ColumnDefinitions = new ColumnDefinitions("*,*"),
                        ColumnSpacing = 12
                    };
                    var left = WrapCard(single.Item, indexMap[single.Item.Id], visible.Count);
                    Grid.SetColumn(left, 0);
                    grid.Children.Add(left);
                    ModularCardsHost.Children.Add(grid);
                    break;
                }
            }
        }

        ApplyCardSkins();
        UpdateStepsProgressBarWidth();
    }

    private static void DetachFromParent(Control control)
    {
        switch (control.Parent)
        {
            case Panel p:
                p.Children.Remove(control);
                break;
            case Decorator d:
                d.Child = null;
                break;
            case ContentControl cc:
                cc.Content = null;
                break;
        }
    }

    private Control WrapCard(DashboardWidgetItemConfig cfg, int visibleIndex, int visibleCount)
    {
        var size = cfg.ParsedSize;
        var cardCtrl = _cardRegistry[cfg.Id];
        var fixedH = size.FixedHeight();

        ApplyCardSizeAdaptation(cfg.Id, size);

        cardCtrl.HorizontalAlignment = HorizontalAlignment.Stretch;
        cardCtrl.VerticalAlignment = VerticalAlignment.Stretch;
        if (_cardSurfaceMap.TryGetValue(cfg.Id, out var surface))
        {
            surface.HorizontalAlignment = HorizontalAlignment.Stretch;
            surface.VerticalAlignment = VerticalAlignment.Stretch;
            if (fixedH.HasValue)
            {
                surface.Height = fixedH.Value;
                surface.MinHeight = fixedH.Value;
            }
            else
            {
                surface.Height = double.NaN;
                surface.MinHeight = 112;
            }
        }

        var container = new Grid
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            ContextMenu = BuildCardContextMenu(cfg, visibleIndex, visibleCount)
        };
        if (fixedH.HasValue)
            container.Height = fixedH.Value;

        container.Children.Add(cardCtrl);

        if (_inlineArrangeMode)
        {
            var isLcars = _currentSkin.IsLcars();
            var p = LcarsPalette.ForSkin(_currentSkin);
            var pill = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 6, 6, 0),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(4, 3),
                Background = isLcars ? new SolidColorBrush(Colors.Black) : new SolidColorBrush(Color.Parse("#DC071020")),
                BorderBrush = isLcars ? new SolidColorBrush(p.Primary) : new SolidColorBrush(Color.Parse("#8800E5FF")),
                BorderThickness = new Thickness(1),
                BoxShadow = BoxShadows.Parse("0 4 12 0 #80000000")
            };

            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 3 };
            row.Children.Add(MakeInlineArrangeIconBtn(VectorIcons.ArrowUp, visibleIndex > 0, "Move Up",
                () => MoveWidget(cfg.Id, -1)));
            row.Children.Add(MakeInlineArrangeIconBtn(VectorIcons.ArrowDown, visibleIndex < visibleCount - 1, "Move Down",
                () => MoveWidget(cfg.Id, 1)));

            var sizeBtn = new Button
            {
                Content = size.ShortCode(),
                FontSize = 9.5,
                FontWeight = FontWeight.Bold,
                Padding = new Thickness(6, 2),
                CornerRadius = new CornerRadius(8),
                Background = new SolidColorBrush(isLcars ? p.Primary : Color.Parse("#3300E5FF")),
                Foreground = isLcars ? Brushes.Black : Brushes.White,
                BorderThickness = new Thickness(0)
            };
            ToolTip.SetTip(sizeBtn, $"Size: {size.DisplayName()} (click to cycle)");
            sizeBtn.Click += (_, _) => SetWidgetSize(cfg.Id, size.CycleNext());
            row.Children.Add(sizeBtn);

            row.Children.Add(MakeInlineArrangeIconBtn(VectorIcons.Close, true, "Hide Widget",
                () => SetWidgetVisible(cfg.Id, false), tintHex: "#FF6B8A"));

            pill.Child = row;
            container.Children.Add(pill);
        }

        return container;
    }

    private static Button MakeInlineArrangeIconBtn(string iconPath, bool enabled, string tip, Action onClick, string tintHex = "#FFFFFF")
    {
        var btn = new Button
        {
            Width = 22,
            Height = 22,
            Padding = new Thickness(0),
            CornerRadius = new CornerRadius(11),
            Background = new SolidColorBrush(Color.Parse(enabled ? "#20FFFFFF" : "#0AFFFFFF")),
            BorderThickness = new Thickness(0),
            IsEnabled = enabled,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Content = VectorIcons.CreateStrokeIcon(iconPath, 10.5,
                new SolidColorBrush(Color.Parse(enabled ? tintHex : "#44FFFFFF")))
        };
        ToolTip.SetTip(btn, tip);
        btn.Click += (_, _) => onClick();
        return btn;
    }

    private ContextMenu BuildCardContextMenu(DashboardWidgetItemConfig cfg, int visibleIndex, int visibleCount)
    {
        var currentSize = cfg.ParsedSize;
        var menu = new ContextMenu();

        var sizeHeader = new MenuItem { Header = "Size", IsEnabled = false };
        menu.Items.Add(sizeHeader);

        foreach (var sz in new[] { DashboardCardSize.Small, DashboardCardSize.Wide, DashboardCardSize.Tall, DashboardCardSize.Large })
        {
            var captured = sz;
            var prefix = currentSize == sz ? "✓ " : "    ";
            var mi = new MenuItem { Header = $"{prefix}{sz.DisplayName()} ({sz.ShortCode()})" };
            mi.Click += (_, _) => SetWidgetSize(cfg.Id, captured);
            menu.Items.Add(mi);
        }

        menu.Items.Add(new Separator());

        var upItem = new MenuItem { Header = "Move Up", IsEnabled = visibleIndex > 0 };
        upItem.Click += (_, _) => MoveWidget(cfg.Id, -1);
        menu.Items.Add(upItem);

        var downItem = new MenuItem { Header = "Move Down", IsEnabled = visibleIndex < visibleCount - 1 };
        downItem.Click += (_, _) => MoveWidget(cfg.Id, 1);
        menu.Items.Add(downItem);

        menu.Items.Add(new Separator());

        var arrangeItem = new MenuItem { Header = _inlineArrangeMode ? "Exit Arrange Mode" : "Arrange Inline..." };
        arrangeItem.Click += (_, _) => SetInlineArrangeMode(!_inlineArrangeMode);
        menu.Items.Add(arrangeItem);

        var customizeItem = new MenuItem { Header = "Customize Dashboard..." };
        customizeItem.Click += (_, _) => CustomizeRequested?.Invoke();
        menu.Items.Add(customizeItem);

        var hideItem = new MenuItem { Header = "Hide Widget" };
        hideItem.Click += (_, _) => SetWidgetVisible(cfg.Id, false);
        menu.Items.Add(hideItem);

        return menu;
    }

    private void ApplyCardSizeAdaptation(string id, DashboardCardSize size)
    {
        bool compact = size is DashboardCardSize.Small or DashboardCardSize.Tall;
        bool isSmall = size == DashboardCardSize.Small;

        switch (id)
        {
            case DashboardWidgetCatalog.Weather:
                WeatherTempText.FontSize = isSmall ? 34 : 46;
                WeatherTempText.LineHeight = isSmall ? 36 : 48;
                WeatherSideMetrics.IsVisible = !compact;
                WeatherMidCol.IsVisible = !isSmall;
                WeatherLocText.MaxWidth = compact ? 90 : 160;
                WeatherCard.Padding = compact ? new Thickness(13, 12) : new Thickness(16, 14);
                break;

            case DashboardWidgetCatalog.Cosmos:
                CosmosMoonVisualWrap.Width = isSmall ? 38 : 58;
                CosmosMoonVisualWrap.Height = isSmall ? 38 : 58;
                CosmosMoonVisualWrap.CornerRadius = new CornerRadius(isSmall ? 19 : 29);
                CosmosMoonCanvas.Width = isSmall ? 34 : 54;
                CosmosMoonCanvas.Height = isSmall ? 34 : 54;
                CosmosIllumText.IsVisible = !isSmall;
                CosmosMoonText.FontSize = isSmall ? 13 : 15.5;
                CosmosBodyGrid.ColumnSpacing = isSmall ? 9 : 14;
                CosmosCard.Padding = compact ? new Thickness(13, 12) : new Thickness(16, 14);
                break;

            case DashboardWidgetCatalog.Health:
                _healthCardCompact = compact;
                HealthTitleText.Text = compact ? "Health" : "Health & Vitals";
                HealthWideBody.IsVisible = !compact;
                HealthCompactBody.IsVisible = compact;
                ReadinessPill.IsVisible = !compact;
                HealthCompactStressPill.IsVisible = compact;
                HealthOpenHint.IsVisible = !compact;
                UpdateReadinessBadgeText();
                HealthCard.Padding = compact ? new Thickness(13, 12) : new Thickness(15, 14);
                break;

            case DashboardWidgetCatalog.Finances:
                MoneyTitleText.Text = compact ? "Money" : "Finances & Money";
                MoneyWideBody.IsVisible = !compact;
                MoneyCompactBody.IsVisible = compact;
                MoneyOpenHint.IsVisible = !compact;
                MoneyCard.Padding = compact ? new Thickness(13, 12) : new Thickness(15, 14);
                break;

            case DashboardWidgetCatalog.News:
                NewsExploreHint.IsVisible = !compact;
                NewsHeadlineText.FontSize = isSmall ? 12.5 : 14;
                NewsCard.Padding = compact ? new Thickness(13, 12) : new Thickness(16, 14);
                break;

            case DashboardWidgetCatalog.Calendar:
                _calendarSize = size;
                CalendarTitleText.Text = compact ? "Agenda" : "Agenda & Tasks";
                CalendarOpenHint.IsVisible = !compact;
                CalendarCard.Padding = compact ? new Thickness(13, 12) : new Thickness(15, 14);
                _ = RefreshCalendarCardAsync();
                break;

            case DashboardWidgetCatalog.Habits:
                HabitsTitleText.Text = compact ? "Habits" : "Habits & Cravings";
                HabitsOpenHubBtn.IsVisible = !compact;
                WaterGoalText.IsVisible = !compact;
                SmokesGoalText.IsVisible = !compact;
                HabitsQuickChipsRow.IsVisible = !isSmall;
                HabitsRingsDivider.IsVisible = !compact;
                if (compact)
                {
                    HabitsRingsGrid.ColumnDefinitions = new ColumnDefinitions("*");
                    HabitsRingsGrid.RowDefinitions = new RowDefinitions("Auto,Auto");
                    HabitsRingsGrid.RowSpacing = 8;
                    Grid.SetColumn(HabitsWaterBlock, 0);
                    Grid.SetRow(HabitsWaterBlock, 0);
                    Grid.SetColumn(HabitsSmokesBlock, 0);
                    Grid.SetRow(HabitsSmokesBlock, 1);
                }
                else
                {
                    HabitsRingsGrid.ColumnDefinitions = new ColumnDefinitions("*,1,*");
                    HabitsRingsGrid.RowDefinitions = new RowDefinitions("Auto");
                    HabitsRingsGrid.RowSpacing = 0;
                    Grid.SetColumn(HabitsWaterBlock, 0);
                    Grid.SetRow(HabitsWaterBlock, 0);
                    Grid.SetColumn(HabitsSmokesBlock, 2);
                    Grid.SetRow(HabitsSmokesBlock, 0);
                }
                HabitsCard.Padding = compact ? new Thickness(13, 12) : new Thickness(16, 14);
                break;

            case DashboardWidgetCatalog.TagdosNotes:
                _tagdosSize = size;
                TagdosTitleText.Text = compact ? "TagDoS" : "TagDoS & Notes";
                TagdosOpenHint.IsVisible = !compact;
                TagdosCard.Padding = compact ? new Thickness(13, 12) : new Thickness(15, 14);
                _ = RefreshTagdosCardAsync();
                break;

            case DashboardWidgetCatalog.Poesis:
                _poesisSize = size;
                PoesisExcerptText.MaxLines = size is DashboardCardSize.Tall or DashboardCardSize.Large ? 4 : 2;
                PoesisOpenHint.IsVisible = !compact;
                PoesisCard.Padding = compact ? new Thickness(13, 12) : new Thickness(15, 14);
                break;

            case DashboardWidgetCatalog.Prism:
                _prismSize = size;
                PrismTitleText.Text = compact ? "Prism" : "Prism & Web Studio";
                PrismPinsScroll.IsVisible = !isSmall;
                PrismCard.Padding = compact ? new Thickness(13, 12) : new Thickness(15, 14);
                break;

            case DashboardWidgetCatalog.Positron:
                PositronTitleText.Text = compact ? "Positron" : "Positron Studio";
                PositronMidRow.IsVisible = !isSmall;
                PositronCard.Padding = compact ? new Thickness(13, 12) : new Thickness(15, 14);
                break;
        }
    }

    public void SetWidgetSize(string id, DashboardCardSize size)
    {
        LinuxSettingsService.Update(s =>
        {
            DashboardWidgetCatalog.EnsureInitialized(s);
            var item = s.DashboardWidgets!.FirstOrDefault(w => string.Equals(w.Id, id, StringComparison.OrdinalIgnoreCase));
            item?.SetSize(size);
        });
        LinuxLcarsSoundEngine.Play(LcarsSoundEffect.Tab);
        RebuildModularLayout();
        DashboardLayoutChanged?.Invoke();
    }

    public void MoveWidget(string id, int delta)
    {
        LinuxSettingsService.Update(s =>
        {
            DashboardWidgetCatalog.EnsureInitialized(s);
            var list = s.DashboardWidgets!;
            int idx = list.FindIndex(w => string.Equals(w.Id, id, StringComparison.OrdinalIgnoreCase));
            if (idx < 0) return;

            // Skip hidden entries so Move Up/Down always moves past an adjacent visible card
            int step = delta < 0 ? -1 : 1;
            int target = idx + step;
            while (target >= 0 && target < list.Count && (!list[target].IsVisible || !_cardRegistry.ContainsKey(list[target].Id)))
                target += step;

            if (target < 0 || target >= list.Count) return;
            (list[idx], list[target]) = (list[target], list[idx]);
        });
        LinuxLcarsSoundEngine.Play(LcarsSoundEffect.Tab);
        RebuildModularLayout();
        DashboardLayoutChanged?.Invoke();
    }

    public void SetWidgetVisible(string id, bool visible)
    {
        LinuxSettingsService.Update(s => DashboardWidgetCatalog.ApplyLegacyFlagChange(s, id, visible));
        LinuxLcarsSoundEngine.Play(LcarsSoundEffect.Tab);
        RebuildModularLayout();
        DashboardLayoutChanged?.Invoke();
    }

    public void ResetLayoutToDefault()
    {
        LinuxSettingsService.Update(s =>
        {
            s.DashboardWidgets = DashboardWidgetCatalog.CreateDefaultLayout();
            DashboardWidgetCatalog.SyncLegacyVisibilityFlags(s);
        });
        LinuxLcarsSoundEngine.Play(LcarsSoundEffect.Confirm);
        RebuildModularLayout();
        DashboardLayoutChanged?.Invoke();
    }

    private void UpdateLcarsDecorations(bool isLcars, LinuxAppSettings s)
    {
        LcarsCommandDeckStrip.IsVisible = isLcars && s.LcarsCommandDeckEnabled;
        bool showCodes = isLcars && s.LcarsPanelCodesEnabled;
        foreach (var tb in new[]
                 {
                     WeatherCodeText, HabitsCodeText, HealthCodeText, MoneyCodeText,
                     TagdosCodeText, CosmosCodeText, NewsCodeText, CalendarCodeText, PoesisCodeText,
                     PrismCodeText, PositronCodeText
                 })
        {
            tb.IsVisible = showCodes;
        }
    }

    public void UpdateGreeting()
    {
        var dateUpper = DateTime.Now.ToString("ddd, MMM d").ToUpperInvariant();
        var first = _auth.CurrentUserFirstName;
        var name = string.IsNullOrWhiteSpace(first) ? "Friend" : first;

        HeroDatePillText.Text = dateUpper;
        HeroGreetingText.Text = $"Hi, {name}!";
        HeroAvatarInitial.Text = name[..1].ToUpperInvariant();
        ApplyHeroAvatar(_avatar.CurrentAvatar);
        HeroStatusDot.Background = new SolidColorBrush(Color.Parse(_auth.IsAuthenticated ? "#00E676" : "#64748B"));

        LcarsHeroDateText.Text = dateUpper;
        LcarsHeroGreetingText.Text = $"HI, {name.ToUpperInvariant()}";
        LcarsHeroStardateText.Text = $"STARDATE {LcarsStardate.NowString()} · LCARS";
    }

    public void ApplySkin(AppUiSkin skin)
    {
        _currentSkin = skin;
        var isLcars = skin.IsLcars();
        var lcarsFont = Application.Current?.Resources["LcarsFont"] as FontFamily;
        GlassHeroBanner.IsVisible = !isLcars;
        LcarsHeroPanel.IsVisible = isLcars;
        UpdateLcarsDecorations(isLcars, LinuxSettingsService.Load());

        if (isLcars)
        {
            var p = LcarsPalette.ForSkin(skin);
            LcarsHeroElbow.Background = new SolidColorBrush(p.Primary);
            LcarsHeroTopRule.Background = new SolidColorBrush(p.Accent);
            LcarsHeroLeftBar.Background = new SolidColorBrush(p.Highlight);
            LcarsHeroDateText.Foreground = new SolidColorBrush(p.Primary);
            LcarsHeroGreetingText.Foreground = new SolidColorBrush(p.TextPrimary);
            LcarsHeroStardateText.Text = $"STARDATE {LcarsStardate.NowString()} · {skin.ShortLabel()}";
            LcarsBriefingPillBtn.Background = new SolidColorBrush(p.Info);

            CosmosMoonVisualWrap.BorderBrush = new SolidColorBrush(p.Primary);
            CosmosScorePill.Background = new SolidColorBrush(p.Info);
            CosmosScoreText.Foreground = Brushes.Black;
            NewsExploreHint.Foreground = new SolidColorBrush(p.Primary);
            NewsSourcePill.Background = new SolidColorBrush(p.Secondary);
            NewsSourceText.Foreground = Brushes.Black;
            CalendarOpenHint.Foreground = new SolidColorBrush(p.Primary);
            CalendarCountPill.Background = new SolidColorBrush(p.Secondary);
            CalendarCountText.Foreground = Brushes.Black;
            ReadinessPill.Background = new SolidColorBrush(p.Primary);
            ReadinessText.Foreground = Brushes.Black;
            HealthOpenHint.Foreground = new SolidColorBrush(p.Primary);
            MoneyOpenHint.Foreground = new SolidColorBrush(p.Primary);
            TagdosOpenHint.Foreground = new SolidColorBrush(p.Primary);
            PoesisOpenHint.Foreground = new SolidColorBrush(p.Primary);
            PoesisCardHeaderLabel.Text = "PERSONAL LOG";
            PoesisCardHeaderLabel.FontFamily = lcarsFont ?? FontFamily.Default;
            PoesisStardateSub.IsVisible = true;
            PoesisKindPill.Background = new SolidColorBrush(p.Secondary);
            PoesisKindText.Foreground = Brushes.Black;
            PoesisIconBadge.Background = new SolidColorBrush(p.Accent);
            PoesisIconBadge.CornerRadius = new CornerRadius(5);
            PrismSavedText.Foreground = new SolidColorBrush(p.Primary);
            PositronConnPill.Background = new SolidColorBrush(p.Secondary);
            PositronConnText.Foreground = Brushes.Black;
            StepsProgressFill.Background = new SolidColorBrush(p.Primary);
        }
        else
        {
            CosmosMoonVisualWrap.BorderBrush = new SolidColorBrush(Color.Parse("#38FDE047"));
            CosmosScorePill.Background = new SolidColorBrush(Color.Parse("#2238BDF8"));
            CosmosScoreText.Foreground = new SolidColorBrush(Color.Parse("#38BDF8"));
            NewsExploreHint.Foreground = new SolidColorBrush(Color.Parse("#4A9EFF"));
            NewsSourcePill.Background = new SolidColorBrush(Color.Parse("#224A9EFF"));
            NewsSourceText.Foreground = new SolidColorBrush(Color.Parse("#7CC4FF"));
            CalendarOpenHint.Foreground = new SolidColorBrush(Color.Parse("#38BDF8"));
            CalendarCountPill.Background = new SolidColorBrush(Color.Parse("#2238BDF8"));
            CalendarCountText.Foreground = new SolidColorBrush(Color.Parse("#7DD3FC"));
            ReadinessPill.Background = new SolidColorBrush(Color.Parse("#2200E676"));
            ReadinessText.Foreground = new SolidColorBrush(Color.Parse("#00E676"));
            HealthOpenHint.Foreground = new SolidColorBrush(Color.Parse("#FF2D55"));
            MoneyOpenHint.Foreground = new SolidColorBrush(Color.Parse("#00E676"));
            TagdosOpenHint.Foreground = new SolidColorBrush(Color.Parse("#00E5FF"));
            PoesisOpenHint.Foreground = new SolidColorBrush(Color.Parse("#C084FC"));
            PoesisCardHeaderLabel.Text = "Poesis & Journal";
            PoesisCardHeaderLabel.FontFamily = FontFamily.Default;
            PoesisStardateSub.IsVisible = false;
            PoesisKindPill.Background = new SolidColorBrush(Color.Parse("#2CC084FC"));
            PoesisKindText.Foreground = new SolidColorBrush(Color.Parse("#E9D5FF"));
            PoesisIconBadge.Background = new SolidColorBrush(Color.Parse("#28C084FC"));
            PoesisIconBadge.CornerRadius = new CornerRadius(7);
            PrismSavedText.Foreground = new SolidColorBrush(Color.Parse("#38BDF8"));
            PositronConnPill.Background = new SolidColorBrush(Color.Parse("#2264748B"));
            PositronConnText.Foreground = new SolidColorBrush(Color.Parse("#CBD5E1"));
            StepsProgressFill.Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
                GradientStops =
                [
                    new GradientStop(Color.Parse("#FF2D55"), 0.0),
                    new GradientStop(Color.Parse("#00E5FF"), 1.0)
                ]
            };
        }

        ApplyCardSkins();
        UpdateGreeting();
        _ = RefreshTagdosCardAsync();
        _ = RefreshCalendarCardAsync();
        _ = RefreshPrismCardAsync();
        RefreshPositronCard();
    }

    private void ApplyCardSkins()
    {
        foreach (var c in _cardSurfaceMap.Values)
            LiquidGlassCardStyle.ApplyTo(c, _currentSkin, 20, keepPadding: true);
    }

    public void ApplyLoreenVeil()
    {
        _ = RefreshTagdosCardAsync();
        _ = RefreshPoesisCardAsync();
    }

    public async Task RefreshAllCardsAsync(bool forceNetwork = false)
    {
        UpdateGreeting();
        await Task.WhenAll(
            RefreshHabitsCardAsync(),
            RefreshWeatherCardAsync(forceNetwork),
            RefreshHealthCardAsync(forceNetwork),
            RefreshFinancesCardAsync(),
            RefreshTagdosCardAsync(),
            RefreshCosmosCardAsync(),
            RefreshNewsCardAsync(forceNetwork),
            RefreshCalendarCardAsync(),
            RefreshPoesisCardAsync(),
            RefreshPrismCardAsync());
        RefreshPositronCard();
    }

    public async Task RefreshHabitsCardAsync()
    {
        try
        {
            var today = DateTime.Today;
            var waterGoal = await _habits.GetGoalAsync("water");
            var waterLogs = await _habits.GetLogsAsync("water", today);
            var smokeGoal = await _habits.GetGoalAsync("smokes");
            var smokeLogs = await _habits.GetLogsAsync("smokes", today);

            var targetMl = waterGoal.TargetValue > 0
                ? (waterGoal.Unit?.Equals("L", StringComparison.OrdinalIgnoreCase) == true ? waterGoal.TargetValue * 1000 : waterGoal.TargetValue)
                : LinuxSettingsService.Load().HabitsWaterTargetLiters * 1000;
            var waterMl = waterLogs.Sum(l =>
                string.Equals(l.Unit, "L", StringComparison.OrdinalIgnoreCase) ? l.Value * 1000.0 : l.Value);

            var waterPct = Math.Clamp(waterMl / Math.Max(targetMl, 1), 0, 1);
            var waterMet = waterMl >= targetMl;
            WaterValueText.Text = $"{waterMl:0}";
            WaterGoalText.Text = $"/ {targetMl:0} ml";
            WaterRing.Progress = waterPct;
            WaterRing.StartColor = Color.Parse(waterMet ? "#00FFB2" : "#00E5FF");
            WaterRing.EndColor = Color.Parse(waterMet ? "#00E5FF" : "#0077B6");
            WaterRingIconHost.Child = VectorIcons.CreateFillIcon(
                waterMet ? VectorIcons.Check : VectorIcons.Drop, 12,
                new SolidColorBrush(Color.Parse(waterMet ? "#00FFB2" : "#00E5FF")));

            var baseline = smokeGoal.TargetValue > 0
                ? smokeGoal.TargetValue
                : Math.Max(1.0, LinuxSettingsService.Load().HabitsSmokesBaseline);
            var smokes = smokeLogs.Sum(l => Math.Max(1.0, l.Value));
            var smokePct = Math.Clamp(smokes / baseline, 0, 1);
            var over = smokes > baseline;
            var warn = !over && smokes >= baseline * 0.8;
            var sStart = over ? "#FF3B30" : (warn ? "#FFB800" : "#00FFB2");
            var sEnd = over ? "#FF9500" : (warn ? "#FF9500" : "#00E5FF");

            SmokesValueText.Text = $"{smokes}";
            SmokesValueText.Foreground = new SolidColorBrush(Color.Parse(sStart));
            SmokesGoalText.Text = $"/ {baseline:0} max";
            SmokesRing.Progress = smokePct;
            SmokesRing.StartColor = Color.Parse(sStart);
            SmokesRing.EndColor = Color.Parse(sEnd);
            SmokesRingIconHost.Child = VectorIcons.CreateFillIcon(
                VectorIcons.Flame, 12, new SolidColorBrush(Color.Parse(sStart)));
        }
        catch { }
    }

    private async Task RefreshWeatherCardAsync(bool force)
    {
        try
        {
            var snap = await _weather.GetWeatherForSavedOrDetectedAsync(force);
            if (snap == null) return;
            WeatherLocText.Text = snap.CityName;
            WeatherTempText.Text = $"{snap.Temperature:0}";
            WeatherDescText.Text = snap.Description;
            if (snap.Daily.Count > 0)
            {
                var d0 = snap.Daily[0];
                WeatherHiLoText.Text = $"H: {d0.TempMax:0}°  L: {d0.TempMin:0}° · Feels {snap.FeelsLike:0}°";
            }
            else
            {
                WeatherHiLoText.Text = $"Feels {snap.FeelsLike:0}{snap.TempUnitSymbol} | Clouds {snap.Clouds}%";
            }
            WeatherHumidityText.Text = $"{snap.Humidity}%";
            WeatherWindText.Text = $"{snap.WindSpeed:0.0} {snap.WindUnitLabel}";

            if (_lastCloudCoverPct != snap.Clouds)
            {
                _lastCloudCoverPct = snap.Clouds;
                _ = RefreshCosmosCardAsync();
            }

            var desc = (snap.Description ?? "").ToLowerInvariant();
            var (condPath, condHex) = desc switch
            {
                var d when d.Contains("thunder") || d.Contains("storm") => (VectorIcons.Bolt, "#FBBF24"),
                var d when d.Contains("rain") || d.Contains("drizzle") || d.Contains("shower") => (VectorIcons.Drop, "#38BDF8"),
                var d when d.Contains("snow") || d.Contains("sleet") || d.Contains("ice") => (VectorIcons.Sparkles, "#E0F2FE"),
                var d when d.Contains("mist") || d.Contains("fog") || d.Contains("haze") || d.Contains("wind") => (VectorIcons.Wind, "#94A3B8"),
                var d when d.Contains("clear") || d.Contains("sun") => (VectorIcons.Sun, "#FDE047"),
                _ => (VectorIcons.Cloud, "#BAE6FD")
            };
            WeatherCondIconHost.Child = VectorIcons.CreateStrokeIcon(condPath, 15, new SolidColorBrush(Color.Parse(condHex)), 1.9);
        }
        catch { }
    }

    private void UpdateStepsProgressBarWidth()
    {
        var pct = Math.Clamp(_lastStepsCount / 10000.0, 0, 1);
        var trackW = StepsProgressTrack.Bounds.Width > 20 ? StepsProgressTrack.Bounds.Width : 150.0;
        StepsProgressFill.Width = _lastStepsCount > 0 ? Math.Max(4, pct * trackW) : 0;
    }

    private void UpdateReadinessBadgeText()
    {
        if (!_lastReadinessScore.HasValue)
        {
            ReadinessText.Text = "--";
            return;
        }
        var score = _lastReadinessScore.Value;
        if (_lastReadinessIsSleepFallback)
            ReadinessText.Text = _healthCardCompact ? $"S {score}" : $"Sleep {score}";
        else
            ReadinessText.Text = _healthCardCompact ? $"{score}" : $"{score} Readiness";
    }

    private async Task RefreshHealthCardAsync(bool force)
    {
        try
        {
            var sum = await _health.GetDailySummaryAsync(DateTime.Today, forceRefresh: force);
            if (sum == null) return;

            // Steps + Active Calories
            _lastStepsCount = (int)Math.Round((double)(sum.Steps ?? 0));
            var stepsStr = _lastStepsCount > 0 ? $"{_lastStepsCount:N0}" : "--";
            StepsValueText.Text = stepsStr;
            StepsCompactValueText.Text = stepsStr;
            UpdateStepsProgressBarWidth();

            if (sum.ActiveKcal.HasValue && sum.ActiveKcal.Value > 0)
            {
                KcalValueText.Text = $"{sum.ActiveKcal.Value:0} kcal";
                KcalCompactText.Text = $"{sum.ActiveKcal.Value:0} kcal";
                KcalFooterWrap.IsVisible = true;
            }
            else
            {
                KcalFooterWrap.IsVisible = false;
                KcalCompactText.Text = "";
            }

            // Heart Rate + Resting HR
            var latestBpm = sum.Summary?.Cardiovascular?.IntradayHeartRate?.LastOrDefault()?.Bpm;
            var bpm = latestBpm > 0 ? latestBpm : sum.Rhr;
            HeartValueText.Text = bpm is > 0 ? $"{bpm:0} bpm" : "--";
            HeartRestText.Text = sum.Rhr is > 0 ? $"Rest {sum.Rhr:0}" : "Rest --";

            // Sleep Duration + Efficiency
            if (sum.SleepAsleepS.HasValue && sum.SleepAsleepS.Value > 0)
            {
                var ts = TimeSpan.FromSeconds(sum.SleepAsleepS.Value);
                var slp = $"{(int)ts.TotalHours}h {ts.Minutes}m";
                SleepValueText.Text = slp;
                SleepCompactText.Text = slp;
            }
            var eff = sum.Summary?.Sleep?.PrimarySession?.EfficiencyPercent;
            SleepEffText.Text = eff is > 0 ? $"{eff}% eff" : (sum.SleepScore is > 0 ? $"Score {sum.SleepScore}" : "-- eff");

            // Readiness Header Pill
            var readinessScore = sum.Summary?.Readiness?.Score;
            if (readinessScore.HasValue)
            {
                var score = (int)Math.Round((double)readinessScore.Value);
                _lastReadinessScore = score;
                _lastReadinessIsSleepFallback = false;
                UpdateReadinessBadgeText();
                var col = score >= 80 ? "#00E676" : (score >= 60 ? "#FFD166" : "#FF6B6B");
                var isLcars = _currentSkin.IsLcars();
                IBrush brush = isLcars ? Brushes.Black : new SolidColorBrush(Color.Parse(col));
                ReadinessText.Foreground = brush;
                ReadinessIconHost.Child = VectorIcons.CreateFillIcon(VectorIcons.Bolt, 9.5, brush);
                ReadinessPill.Background = isLcars ? new SolidColorBrush(LcarsPalette.ForSkin(_currentSkin).Primary) : new SolidColorBrush(Color.Parse(col)) { Opacity = 0.16 };
            }
            else if (sum.SleepScore.HasValue)
            {
                var score = (int)Math.Round((double)sum.SleepScore.Value);
                _lastReadinessScore = score;
                _lastReadinessIsSleepFallback = true;
                UpdateReadinessBadgeText();
                var col = score >= 80 ? "#00E676" : (score >= 60 ? "#FFD166" : "#FF6B6B");
                var isLcars = _currentSkin.IsLcars();
                IBrush brush = isLcars ? Brushes.Black : new SolidColorBrush(Color.Parse(col));
                ReadinessText.Foreground = brush;
                ReadinessIconHost.Child = VectorIcons.CreateFillIcon(VectorIcons.Moon, 9.5, brush);
                ReadinessPill.Background = isLcars ? new SolidColorBrush(LcarsPalette.ForSkin(_currentSkin).Primary) : new SolidColorBrush(Color.Parse(col)) { Opacity = 0.16 };
            }

            // Stress (integrated 4th column with live Monkey Mascot — macOS HealthDashboardCard parity)
            var stressObj = sum.Summary?.Stress;
            var stFallback = stressObj?.CurrentScore > 0 ? stressObj.CurrentScore : (stressObj?.DailyAverageScore ?? 0);
            var stVal = sum.StressAvg ?? (stFallback > 0 ? stFallback : (int?)null);
            if (stVal.HasValue && stVal.Value > 0)
            {
                var st = stVal.Value;
                var band = st <= 35 ? "Calm" : (st <= 65 ? "Balanced" : "Elevated");
                var sCol = st <= 35 ? "#34D399" : (st <= 65 ? "#FBBF24" : "#FF453A");
                var mood = st >= 75 ? "overheated" : (st >= 50 ? "busy" : (st >= 25 ? "curious" : "zen"));
                var sBrush = new SolidColorBrush(Color.Parse(sCol));
                HealthStressScoreText.Text = $"{st}";
                HealthStressScoreText.Foreground = sBrush;
                HealthStressDot.Fill = sBrush;
                HealthStressLevelText.Text = band;
                HealthStressMascot.Update(mood, animate: false);

                HealthCompactStressText.Text = $"{st}";
                HealthCompactStressText.Foreground = sBrush;
                HealthCompactStressPill.Background = new SolidColorBrush(Color.Parse(sCol)) { Opacity = 0.18 };
            }
            else
            {
                HealthStressScoreText.Text = "--";
                HealthStressScoreText.Foreground = new SolidColorBrush(Color.Parse("#88FFFFFF"));
                HealthStressDot.Fill = new SolidColorBrush(Color.Parse("#64748B"));
                HealthStressLevelText.Text = "No Data";
                HealthStressMascot.Update("zen", animate: false);
                HealthCompactStressText.Text = "--";
            }
        }
        catch { }
    }

    private void RefreshPositronCard()
    {
        try
        {
            bool isLcars = _currentSkin.IsLcars();
            var lp = LcarsPalette.ForSkin(_currentSkin);
            var conn = _positron.ConnectionLabel;
            var active = _positron.Missions.Count(m => m.IsActive);
            var awaiting = _positron.Missions.Count(m => m.IsWaitingApproval);
            var nodeLabel = _positron.LanConnected
                ? $"{_positron.Nodes.FirstOrDefault()?.DisplayName ?? "Node"} · LAN"
                : (conn == "Cloud" ? (_positron.Nodes.FirstOrDefault()?.DisplayName is string nn && !string.IsNullOrWhiteSpace(nn) ? $"{nn} · Cloud" : "Cloud") : "Setup");

            var cHex = _positron.LanConnected ? "#34D399" : (conn == "Cloud" ? "#38BDF8" : "#F59E0B");
            PositronConnDot.Fill = isLcars ? Brushes.Black : new SolidColorBrush(Color.Parse(cHex));
            PositronConnText.Text = isLcars ? nodeLabel.ToUpperInvariant() : nodeLabel;
            PositronConnText.Foreground = isLcars ? Brushes.Black : new SolidColorBrush(Color.Parse(cHex));
            PositronConnPill.Background = isLcars ? new SolidColorBrush(lp.Secondary) : new SolidColorBrush(Color.Parse(cHex)) { Opacity = 0.16 };

            int availEngines = _positron.Providers.Count(p => p.Available);
            PositronEnginesBadge.IsVisible = availEngines > 1;
            PositronEnginesText.Text = $"{availEngines} Engines";

            // Quota strip pills
            PositronQuotaStrip.Children.Clear();
            if (_positron.Quotas != null)
            {
                AddQuotaPill("G-5h", _positron.Quotas.GeminiFiveHourPct);
                AddQuotaPill("G-wk", _positron.Quotas.GeminiWeeklyPct);
                AddQuotaPill("3P-5h", _positron.Quotas.ThirdPartyFiveHourPct);
            }

            // Mission status badge
            if (awaiting > 0)
            {
                PositronValueText.Text = $"{awaiting} approval!";
                PositronValueText.Foreground = isLcars ? Brushes.Black : new SolidColorBrush(Color.Parse("#FF9500"));
                PositronStatusBadge.Background = isLcars ? new SolidColorBrush(lp.Alert) : new SolidColorBrush(Color.Parse("#24FF9500"));
            }
            else if (active > 0)
            {
                PositronValueText.Text = $"{active} active";
                PositronValueText.Foreground = isLcars ? Brushes.Black : new SolidColorBrush(Color.Parse("#00E5FF"));
                PositronStatusBadge.Background = isLcars ? new SolidColorBrush(lp.Primary) : new SolidColorBrush(Color.Parse("#2200E5FF"));
            }
            else
            {
                PositronValueText.Text = "Standby";
                PositronValueText.Foreground = new SolidColorBrush(isLcars ? lp.TextMuted : Color.Parse("#94A3B8"));
                PositronStatusBadge.Background = new SolidColorBrush(Color.Parse("#14FFFFFF"));
            }

            // Latest mission row (Loreen Veil aware)
            var latest = _positron.Missions.FirstOrDefault();
            if (latest != null)
            {
                var s = LinuxSettingsService.Load();
                var veiled = s.IsLoreenVeilActive && (s.LoreenVeilApplyToTagdos || s.LoreenVeilApplyToNotes);
                var dotHex = latest.IsWaitingApproval ? "#FF9500" : (latest.IsActive ? "#00E5FF" : "#34D399");
                PositronMissionDot.Fill = new SolidColorBrush(Color.Parse(dotHex));
                PositronSubText.Text = veiled ? "Mission ••••" : latest.DisplayTitle;
                PositronSlugText.Text = veiled ? "repo" : latest.ProjectSlug;
            }
            else
            {
                PositronMissionDot.Fill = new SolidColorBrush(Color.Parse("#64748B"));
                PositronSubText.Text = "Isolated Git worktrees · Live Antigravity quotas · Voice dispatch";
                PositronSlugText.Text = "";
            }
        }
        catch { }
    }

    private void AddQuotaPill(string label, int? pct)
    {
        if (!pct.HasValue) return;
        var col = pct.Value >= 50 ? "#34D399" : (pct.Value >= 20 ? "#FBBF24" : "#FF453A");
        PositronQuotaStrip.Children.Add(new Border
        {
            Margin = new Thickness(0, 0, 5, 0),
            Padding = new Thickness(6, 2),
            CornerRadius = new CornerRadius(7),
            Background = new SolidColorBrush(Color.Parse(col)) { Opacity = 0.16 },
            Child = new TextBlock
            {
                Text = $"{label} {pct.Value}%",
                FontSize = 9,
                FontWeight = FontWeight.Bold,
                FontFamily = new FontFamily("monospace"),
                Foreground = new SolidColorBrush(Color.Parse(col))
            }
        });
    }

    private static string FormatCompactMoney(decimal value)
    {
        var abs = Math.Abs(value);
        if (abs >= 1_000_000m) return $"{value / 1_000_000m:0.0}M";
        if (abs >= 10_000m) return $"{value / 1_000m:0.0}k";
        if (abs >= 1_000m) return $"{value / 1_000m:0.0}k";
        return $"{value:0}";
    }

    private async Task RefreshFinancesCardAsync()
    {
        try
        {
            var latest = await _finances.GetSmartLedgerAsync(false);
            if (latest == null || string.IsNullOrWhiteSpace(latest.LedgerText)) return;
            var parsed = SmartLedgerParser.Parse(latest.LedgerText);

            var nwLei = $"{parsed.NetWorth:N0} lei";
            var eur = $"{parsed.NetWorthEUR:N0} EUR";
            NetWorthValueText.Text = nwLei;
            NetWorthCompactText.Text = $"{FormatCompactMoney(parsed.NetWorth)} lei";
            NetWorthEurText.Text = eur;
            NetWorthEurCompactText.Text = eur;
            MoneyInText.Text = $"{FormatCompactMoney(parsed.IncomingTotal)} lei";
            MoneyOutText.Text = $"{FormatCompactMoney(parsed.OutgoingTotal)} lei";
            MoneyDepositsText.Text = $"{FormatCompactMoney(parsed.DepositTotal)} lei";

            decimal cardAmt = 0, cashAmt = 0;
            var inc = parsed.Sections.FirstOrDefault(s => string.Equals(s.Name, "Incoming", StringComparison.OrdinalIgnoreCase));
            if (inc != null)
            {
                cardAmt = inc.Items.FirstOrDefault(i => string.Equals(i.Key, "Card", StringComparison.OrdinalIgnoreCase))?.CalculatedAmount ?? 0;
                cashAmt = inc.Items.FirstOrDefault(i => string.Equals(i.Key, "Cash", StringComparison.OrdinalIgnoreCase))?.CalculatedAmount ?? 0;
            }
            var liquid = $"Crd {FormatCompactMoney(cardAmt)} · Csh {FormatCompactMoney(cashAmt)}";
            MoneyLiquidText.Text = liquid;
            MoneyLiquidCompactText.Text = liquid;
        }
        catch { }
    }

    private async Task RefreshTagdosCardAsync()
    {
        try
        {
            var streams = await _tagdos.GetStreamsAsync();
            var totalActive = streams.Sum(st => st.Clusters.SelectMany(c => c.Pills).Count(p => !p.IsCompleted));
            TagdosCountBadge.Text = $"{totalActive} Active";

            var s = LinuxSettingsService.Load();
            var veiled = s.IsLoreenVeilActive && s.LoreenVeilApplyToTagdos;
            var veilFont = Application.Current?.Resources["LoreenFont"] as FontFamily;
            var font = (veiled && veilFont != null) ? veilFont : FontFamily.Default;
            bool isLcars = _currentSkin.IsLcars();

            TagdosStreamsHost.Children.Clear();
            int maxStreams = _tagdosSize switch
            {
                DashboardCardSize.Small => 1,
                DashboardCardSize.Tall or DashboardCardSize.Large => 3,
                _ => 2
            };
            int maxPills = _tagdosSize == DashboardCardSize.Small ? 3 : 6;

            var activeStreams = streams.Take(maxStreams).ToList();
            if (activeStreams.Count == 0)
            {
                TagdosStreamsHost.Children.Add(new TextBlock
                {
                    Text = "All Done! Zero pending tags.",
                    FontSize = 12,
                    FontWeight = FontWeight.SemiBold,
                    Foreground = new SolidColorBrush(Color.Parse("#00E676"))
                });
                return;
            }

            foreach (var stream in activeStreams)
            {
                var pills = stream.Clusters.SelectMany(c => c.Pills).Where(p => !p.IsCompleted).Take(maxPills).ToList();
                var row = new StackPanel { Spacing = 3.5 };
                row.Children.Add(new TextBlock
                {
                    Text = isLcars ? stream.Title.ToUpperInvariant() : stream.Title,
                    FontSize = 9.5,
                    FontWeight = FontWeight.Bold,
                    FontFamily = font,
                    Foreground = new SolidColorBrush(Color.Parse("#A0FFFFFF")),
                    TextTrimming = TextTrimming.CharacterEllipsis
                });

                var wrap = new WrapPanel { Orientation = Orientation.Horizontal };
                if (pills.Count == 0)
                {
                    wrap.Children.Add(new TextBlock
                    {
                        Text = "Clear ✓",
                        FontSize = 10,
                        Foreground = new SolidColorBrush(Color.Parse("#00E676"))
                    });
                }
                else
                {
                    foreach (var pill in pills)
                    {
                        var hex = pill.Type switch
                        {
                            TagDoPillType.Financial => "#00E676",
                            TagDoPillType.Urgent => "#FF2D55",
                            TagDoPillType.TemporalOrMetric => "#FF9500",
                            _ => "#00E5FF"
                        };
                        var col = Color.Parse(hex);
                        wrap.Children.Add(new Border
                        {
                            Margin = new Thickness(0, 0, 5, 4),
                            CornerRadius = new CornerRadius(isLcars ? 5 : 9),
                            Padding = new Thickness(7, 2.5),
                            Background = new SolidColorBrush(col) { Opacity = 0.16 },
                            BorderBrush = new SolidColorBrush(col) { Opacity = 0.45 },
                            BorderThickness = new Thickness(1),
                            Child = new TextBlock
                            {
                                Text = pill.Text,
                                FontSize = 10.5,
                                FontWeight = FontWeight.SemiBold,
                                FontFamily = font,
                                Foreground = new SolidColorBrush(col),
                                MaxWidth = 110,
                                TextTrimming = TextTrimming.CharacterEllipsis
                            }
                        });
                    }
                }
                row.Children.Add(wrap);
                TagdosStreamsHost.Children.Add(row);
            }
        }
        catch { }
    }

    private async Task RefreshCosmosCardAsync()
    {
        try
        {
            var settings = LinuxSettingsService.Load();
            var lat = settings.LastLatitude ?? 44.4323;
            var lon = settings.LastLongitude ?? 26.1063;
            var now = DateTime.UtcNow;
            var moon = _astro.GetMoonPhase(now, lat, lon);
            var bortle = _catalog.IsLoaded ? _catalog.GetBortleClass(lat, lon) : 5;
            var cond = _astro.EvaluateStargazingConditions(lat, lon, now, cloudCoverTotal: _lastCloudCoverPct, bortleClass: bortle);

            int visiblePlanets = 0;
            try
            {
                var bodies = _astro.GetAllVisibleBodies(now, lat, lon);
                visiblePlanets = bodies.Count(b =>
                    b.IsAboveHorizon &&
                    b.Body != CelestialBody.Sun &&
                    b.Body != CelestialBody.Moon);
            }
            catch { }

            CosmosMoonCanvas.Update(moon.IlluminatedFraction, moon.IsWaxing, nightVision: false);
            CosmosMoonText.Text = $"{moon.Description}";
            CosmosIllumText.Text = $"{moon.IlluminationPercent}% illuminated · Age {moon.AgeDays:0.0}d";
            CosmosSubText.Text = visiblePlanets > 0
                ? $"Bortle {bortle} · {visiblePlanets} planet{(visiblePlanets == 1 ? "" : "s")} up · 15.5k stars"
                : $"Bortle {bortle} · 15.5k stars";

            CosmosScoreText.Text = $"{cond.Score} {cond.Quality}";
            var sCol = cond.Score >= 80 ? "#34D399" : (cond.Score >= 60 ? "#38BDF8" : (cond.Score >= 40 ? "#FBBF24" : "#FF6B6B"));
            CosmosScoreText.Foreground = new SolidColorBrush(Color.Parse(sCol));
            CosmosScorePill.Background = new SolidColorBrush(Color.Parse(sCol)) { Opacity = 0.18 };
        }
        catch { }
    }

    private async Task RefreshNewsCardAsync(bool force)
    {
        try
        {
            BindTopNewsItem(_newsStore.TopHeadline);
            await _newsStore.EnsureLoadedAsync(forceRefresh: force).ConfigureAwait(false);
            Dispatcher.UIThread.Post(RefreshNewsCard);
        }
        catch
        {
            Dispatcher.UIThread.Post(RefreshNewsCard);
        }
    }

    private void RefreshNewsCard() => BindTopNewsItem(_newsStore.TopHeadline);

    private void BindTopNewsItem(RssItem? item)
    {
        var feedCount = _newsStore.ActiveFeedCount > 0 ? _newsStore.ActiveFeedCount : _rss.Feeds.Count;
        if (item == null)
        {
            NewsHeadlineText.Text = "Briefings & Headlines";
            NewsSourceText.Text = feedCount > 0 ? $"{feedCount} feeds" : "News";
            NewsSubText.Text = _newsStore.IsLoading ? "Loading consolidated feed..." : "Tap to load stories";
            return;
        }

        NewsHeadlineText.Text = string.IsNullOrWhiteSpace(item.Title) ? "Latest News" : item.Title.Trim();
        NewsSourceText.Text = LinuxNewsStore.SanitizePublicationName(item.PublicationName, null, item.Link);
        var rel = FormatRelativeAge(item.PublishDate);
        NewsSubText.Text = feedCount > 0 ? $"{rel} · {feedCount} feeds" : rel;
    }

    private static string FormatRelativeAge(DateTime dt)
    {
        if (dt == default || dt.Year < 2000) return "Recent";
        var utc = dt.Kind == DateTimeKind.Utc ? dt : dt.ToUniversalTime();
        var span = DateTime.UtcNow - utc;
        if (span.TotalMinutes < 2) return "Just now";
        if (span.TotalMinutes < 60) return $"{(int)span.TotalMinutes}m ago";
        if (span.TotalHours < 24) return $"{(int)span.TotalHours}h ago";
        if (span.TotalDays < 7) return $"{(int)span.TotalDays}d ago";
        return dt.ToLocalTime().ToString("MMM d");
    }

    private async Task RefreshPoesisCardAsync()
    {
        try
        {
            var entries = await _poesis.GetActiveEntriesAsync();
            var draftsCount = entries.Count(e => e.IsDraft);
            PoesisCountText.Text = _currentSkin.IsLcars() ? $"{entries.Count} LOGS" : $"{entries.Count} entries";
            PoesisDraftsText.IsVisible = draftsCount > 0;
            PoesisDraftsText.Text = $"· {draftsCount} draft{(draftsCount == 1 ? "" : "s")}";

            var latest = entries.FirstOrDefault();
            if (latest == null)
            {
                PoesisTitleText.Text = _currentSkin.IsLcars() ? "NO LOGS RECORDED" : "Begin Your Folio";
                PoesisExcerptText.IsVisible = false;
                PoesisDraftBadge.IsVisible = false;
                PoesisVeilIconHost.IsVisible = false;
                PoesisDateText.Text = "";
                PoesisStardateSub.Text = "";
                return;
            }

            var s = LinuxSettingsService.Load();
            var veiled = (s.IsLoreenVeilActive && s.LoreenVeilApplyToPoesis) || latest.IsVeiled;
            var veilFont = Application.Current?.Resources["LoreenFont"] as FontFamily;

            PoesisKindText.Text = _currentSkin.IsLcars()
                ? latest.LcarsKindLabel
                : (string.IsNullOrWhiteSpace(latest.EntryKind) ? "Poem" : char.ToUpperInvariant(latest.EntryKind[0]) + latest.EntryKind[1..]);
            PoesisDraftBadge.IsVisible = latest.IsDraft;
            PoesisVeilIconHost.IsVisible = veiled;
            PoesisDateText.Text = latest.WrittenAtUtc.ToLocalTime().ToString("MMM d");
            PoesisStardateSub.Text = $"SD {latest.Stardate}";

            PoesisTitleText.Text = latest.DisplayTitle;
            PoesisTitleText.FontFamily = (veiled && veilFont != null) ? veilFont : FontFamily.Default;
            if (!string.IsNullOrWhiteSpace(latest.Excerpt))
            {
                PoesisExcerptText.Text = latest.Excerpt;
                PoesisExcerptText.FontFamily = (veiled && veilFont != null) ? veilFont : FontFamily.Default;
                PoesisExcerptText.IsVisible = true;
            }
            else
            {
                PoesisExcerptText.IsVisible = false;
            }
        }
        catch { }
    }

    private async Task RefreshPrismCardAsync()
    {
        try
        {
            var clips = await _prism.GetClipsAsync();
            var pins = await _prism.GetPinnedSitesAsync();
            bool isLcars = _currentSkin.IsLcars();
            var lp = LcarsPalette.ForSkin(_currentSkin);

            PrismSavedText.Text = $"{clips.Count} Saved ›";
            PrismPinsPanel.Children.Clear();
            foreach (var pin in pins.Take(6))
            {
                var captured = pin;
                var chip = new Button
                {
                    Padding = new Thickness(9, 4.5),
                    CornerRadius = new CornerRadius(isLcars ? 6 : 12),
                    Background = isLcars ? new SolidColorBrush(lp.SurfaceElevated) : new SolidColorBrush(Color.Parse("#14FFFFFF")),
                    BorderBrush = isLcars ? new SolidColorBrush(lp.Primary) { Opacity = 0.6 } : new SolidColorBrush(Color.Parse("#24FFFFFF")),
                    BorderThickness = new Thickness(1),
                    Content = new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        Spacing = 5,
                        Children =
                        {
                            VectorIcons.CreateStrokeIcon(VectorIcons.Globe, 10, new SolidColorBrush(isLcars ? lp.Primary : Color.Parse("#38BDF8")), 1.8),
                            new TextBlock
                            {
                                Text = isLcars ? pin.Title.ToUpperInvariant() : pin.Title,
                                FontSize = 10.5,
                                FontWeight = FontWeight.SemiBold,
                                Foreground = Brushes.White,
                                MaxWidth = 92,
                                TextTrimming = TextTrimming.CharacterEllipsis
                            }
                        }
                    }
                };
                chip.Click += (_, e) =>
                {
                    e.Handled = true;
                    OpenUrlInPrismRequested?.Invoke(captured.Url, captured.Title);
                };
                PrismPinsPanel.Children.Add(chip);
            }

            var latest = clips.FirstOrDefault();
            if (latest != null)
            {
                var typeHex = latest.ClipType switch
                {
                    PrismClipType.Quote => "#AF52DE",
                    PrismClipType.Image => "#FF9500",
                    PrismClipType.AiSummary => "#34D399",
                    _ => "#38BDF8"
                };
                var tc = isLcars ? lp.Primary : Color.Parse(typeHex);
                PrismClipTypeText.Text = latest.TypeBadge.ToUpperInvariant();
                PrismClipTypeText.Foreground = isLcars ? Brushes.Black : new SolidColorBrush(tc);
                PrismClipTypePill.Background = isLcars ? new SolidColorBrush(lp.Primary) : new SolidColorBrush(tc) { Opacity = 0.18 };
                PrismClipTitleText.Text = latest.ClipType == PrismClipType.Quote && !string.IsNullOrWhiteSpace(latest.ContentText)
                    ? $"\"{latest.ContentText}\""
                    : latest.Title;
                PrismClipDomainText.Text = latest.Domain;
            }
            else
            {
                PrismClipTypeText.Text = "VAULT";
                PrismClipTitleText.Text = "Highlight passages or pin sites in Prism";
                PrismClipDomainText.Text = "";
            }
        }
        catch { }
    }

    private async Task LogHabitAsync(string type, double value, string unit, string metadataJson)
    {
        await _habits.AddLogAsync(type, value, unit, DateTime.UtcNow, metadataJson);
        LinuxLcarsSoundEngine.Play(type == "smokes" ? LcarsSoundEffect.Alert : LcarsSoundEffect.Confirm);
        await RefreshHabitsCardAsync();
    }

    private void OnSyncClick(object? sender, RoutedEventArgs e) => SyncRequested?.Invoke();
    private void OnCustomizeClick(object? sender, RoutedEventArgs e) => CustomizeRequested?.Invoke();
    private void OnVeilClick(object? sender, RoutedEventArgs e) => VeilToggleRequested?.Invoke();
    private void OnSettingsClick(object? sender, RoutedEventArgs e) => SettingsRequested?.Invoke();
    private void OnOpenBriefingClick(object? sender, RoutedEventArgs e) => OpenBriefingRequested?.Invoke();
    private void OnExitArrangeModeClick(object? sender, RoutedEventArgs e) => SetInlineArrangeMode(false);
    private void OnResetLayoutClick(object? sender, RoutedEventArgs e) => ResetLayoutToDefault();

    private void OnOpenWeatherClick(object? sender, RoutedEventArgs e) => NavigateRequested?.Invoke("weather");
    private void OnOpenHabitsClick(object? sender, RoutedEventArgs e) => NavigateRequested?.Invoke("habits");
    private void OnOpenHealthClick(object? sender, RoutedEventArgs e) => NavigateRequested?.Invoke("health");
    private void OnOpenFinancesClick(object? sender, RoutedEventArgs e) => NavigateRequested?.Invoke("finances");
    private void OnOpenTagdosClick(object? sender, RoutedEventArgs e) => NavigateRequested?.Invoke("tagdos");
    private void OnOpenCosmosClick(object? sender, RoutedEventArgs e) => NavigateRequested?.Invoke("cosmos");
    private void OnOpenNewsClick(object? sender, RoutedEventArgs e) => NavigateRequested?.Invoke("news");
    private void OnOpenCalendarClick(object? sender, RoutedEventArgs e) => NavigateRequested?.Invoke("calendar");
    private void OnOpenPoesisClick(object? sender, RoutedEventArgs e) => NavigateRequested?.Invoke("poesis");

    public async Task RefreshCalendarCardAsync()
    {
        try
        {
            var isSmall = _calendarSize == DashboardCardSize.Small;
            var isTallOrLarge = _calendarSize is DashboardCardSize.Tall or DashboardCardSize.Large;
            int max = isSmall ? 1 : (isTallOrLarge ? 5 : 3);
            var items = await _calendar.GetUpcomingAgendaItemsAsync(maxItems: max, daysAhead: 7);

            Dispatcher.UIThread.Post(() =>
            {
                CalendarItemsPanel.Children.Clear();
                CalendarCountPill.IsVisible = items.Count > 0;
                CalendarCountText.Text = $"{items.Count}";
                CalendarEmptyText.IsVisible = items.Count == 0;
                if (items.Count == 0) return;

                var isLcars = _currentSkin.IsLcars();
                var lp = LcarsPalette.ForSkin(_currentSkin);

                foreach (var it in items)
                {
                    var accent = Color.TryParse(it.ColorHex, out var c) ? c : Color.Parse("#38BDF8");
                    var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 8 };

                    if (it.IsTodo)
                    {
                        var cb = new Button
                        {
                            Width = 18,
                            Height = 18,
                            Padding = new Thickness(0),
                            CornerRadius = new CornerRadius(9),
                            Background = Brushes.Transparent,
                            BorderBrush = new SolidColorBrush(accent),
                            BorderThickness = new Thickness(1.6),
                            VerticalAlignment = VerticalAlignment.Center
                        };
                        cb.Click += async (_, e) => { e.Handled = true; await _calendar.ToggleTodoCompletedAsync(it.Id); };
                        Grid.SetColumn(cb, 0); row.Children.Add(cb);
                    }
                    else
                    {
                        var rail = new Border { Width = 3.5, Height = isSmall ? 26 : 22, CornerRadius = new CornerRadius(1.75), Background = new SolidColorBrush(accent), VerticalAlignment = VerticalAlignment.Center };
                        Grid.SetColumn(rail, 0); row.Children.Add(rail);
                    }

                    var info = new StackPanel { Spacing = 0.5, VerticalAlignment = VerticalAlignment.Center };
                    info.Children.Add(new TextBlock
                    {
                        Text = it.Title,
                        FontSize = isSmall ? 11.5 : 12,
                        FontWeight = FontWeight.SemiBold,
                        Foreground = Brushes.White,
                        TextTrimming = TextTrimming.CharacterEllipsis,
                        MaxLines = isSmall ? 2 : 1
                    });
                    if (!isSmall)
                    {
                        info.Children.Add(new TextBlock
                        {
                            Text = $"{it.TimeLabel} · {it.SourceName}",
                            FontSize = 9.5,
                            Foreground = new SolidColorBrush(Color.Parse("#8FA5BC")),
                            TextTrimming = TextTrimming.CharacterEllipsis
                        });
                    }
                    Grid.SetColumn(info, 1); row.Children.Add(info);

                    var pill = new Border
                    {
                        CornerRadius = new CornerRadius(6),
                        Padding = new Thickness(6, 1.5),
                        VerticalAlignment = VerticalAlignment.Center,
                        Background = new SolidColorBrush(it.IsNow
                            ? Color.Parse("#33FF453A")
                            : (isLcars ? lp.Secondary : Color.FromArgb(40, accent.R, accent.G, accent.B))),
                        Child = new TextBlock
                        {
                            Text = it.CountdownLabel,
                            FontSize = 9,
                            FontWeight = FontWeight.Bold,
                            Foreground = it.IsNow
                                ? new SolidColorBrush(Color.Parse("#FF9E98"))
                                : (isLcars ? Brushes.Black : new SolidColorBrush(accent))
                        }
                    };
                    if (!isSmall) { Grid.SetColumn(pill, 2); row.Children.Add(pill); }

                    CalendarItemsPanel.Children.Add(new Border
                    {
                        CornerRadius = new CornerRadius(isLcars ? 5 : 9),
                        Padding = new Thickness(8, 5.5),
                        Background = new SolidColorBrush(Color.Parse("#0FFFFFFF")),
                        Child = row
                    });
                }
            });
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[DashboardView] Calendar card warning: {ex.Message}");
        }
    }
    private void OnOpenPrismClick(object? sender, RoutedEventArgs e) => NavigateRequested?.Invoke("prism");
    private void OnOpenPositronClick(object? sender, RoutedEventArgs e) => NavigateRequested?.Invoke("positron");

    private async void OnCoffee100Click(object? sender, RoutedEventArgs e) => await LogHabitAsync("water", 100, "ml", "{\"drink\":\"Coffee\"}");
    private async void OnWater150Click(object? sender, RoutedEventArgs e) => await LogHabitAsync("water", 150, "ml", "{\"drink\":\"Small Water\"}");
    private async void OnWater300Click(object? sender, RoutedEventArgs e) => await LogHabitAsync("water", 300, "ml", "{\"drink\":\"Large Water\"}");
    private async void OnSmokeCigClick(object? sender, RoutedEventArgs e) => await LogHabitAsync("smokes", 1, "unit", "{\"type\":\"Cigarette\"}");
    private async void OnSmokeHeatClick(object? sender, RoutedEventArgs e) => await LogHabitAsync("smokes", 1, "unit", "{\"type\":\"Heated Tobacco\"}");
}
