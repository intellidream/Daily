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
    private readonly IPoesisService _poesis;
    private readonly LinuxPrismService _prism;
    private readonly LinuxSystemControlService _sysControl;
    private readonly LinuxOrbitConstellationService _orbit;
    private readonly LinuxPositronService _positron;
    private readonly IAstronomyService _astro = AstronomyService.Shared;
    private readonly CosmosCatalogRepository _catalog = CosmosCatalogRepository.Shared;

    private readonly Dictionary<string, Control> _cardRegistry = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Border> _cardSurfaceMap = new(StringComparer.OrdinalIgnoreCase);
    private AppUiSkin _currentSkin = AppUiSkin.LiquidGlass;
    private bool _inlineArrangeMode;
    private int _lastStepsCount;
    private int? _lastCloudCoverPct;
    private int? _lastStressScore;
    private int? _lastReadinessScore;
    private bool _lastReadinessIsSleepFallback;
    private bool _healthCardCompact;
    private bool _newsPreloadAttempted;

    public event Action<string>? NavigateRequested;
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
        _poesis = App.Services.GetRequiredService<IPoesisService>();
        _prism = App.Services.GetRequiredService<LinuxPrismService>();
        _sysControl = App.Services.GetRequiredService<LinuxSystemControlService>();
        _orbit = App.Services.GetRequiredService<LinuxOrbitConstellationService>();
        _positron = App.Services.GetRequiredService<LinuxPositronService>();

        RegisterModularCards();
        MountVectorIcons();

        ScrollSafeTapHelper.Attach(HeroGreetingBorder, () => OpenBriefingRequested?.Invoke());
        ScrollSafeTapHelper.Attach(HabitsWaterBlock, () => NavigateRequested?.Invoke("habits/water"), canTap: () => !_inlineArrangeMode);
        ScrollSafeTapHelper.Attach(HabitsSmokesBlock, () => NavigateRequested?.Invoke("habits/smokes"), canTap: () => !_inlineArrangeMode);
        ScrollSafeTapHelper.Attach(HabitsCard, () => NavigateRequested?.Invoke("habits"), canTap: () => !_inlineArrangeMode);
        ScrollSafeTapHelper.Attach(SystemOrbitCard, () => NavigateRequested?.Invoke("orbit"), canTap: () => !_inlineArrangeMode);

        StepsProgressTrack.SizeChanged += (_, _) => UpdateStepsProgressBarWidth();
        StressGaugeTrack.SizeChanged += (_, _) => UpdateStressGaugeWidth();

        _habits.OnHabitsUpdated += () => Dispatcher.UIThread.Post(() => _ = RefreshHabitsCardAsync());
        _tagdos.DataChanged += (_, _) => Dispatcher.UIThread.Post(() => _ = RefreshTagdosCardAsync());
        _rss.OnItemsUpdated += () => Dispatcher.UIThread.Post(RefreshNewsCard);
        _orbit.StateChanged += () => Dispatcher.UIThread.Post(() => _ = RefreshSystemCardAsync());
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
        _cardRegistry[DashboardWidgetCatalog.Health] = HealthCardBtn;
        _cardRegistry[DashboardWidgetCatalog.Stress] = StressCardBtn;
        _cardRegistry[DashboardWidgetCatalog.Habits] = HabitsCard;
        _cardRegistry[DashboardWidgetCatalog.Finances] = MoneyCardBtn;
        _cardRegistry[DashboardWidgetCatalog.TagdosNotes] = TagdosCardBtn;
        _cardRegistry[DashboardWidgetCatalog.Poesis] = PoesisCardBtn;
        _cardRegistry[DashboardWidgetCatalog.Prism] = PrismCardBtn;
        _cardRegistry[DashboardWidgetCatalog.Positron] = PositronCardBtn;
        _cardRegistry[DashboardWidgetCatalog.SystemOrbit] = SystemOrbitCard;

        _cardSurfaceMap[DashboardWidgetCatalog.Weather] = WeatherCard;
        _cardSurfaceMap[DashboardWidgetCatalog.Cosmos] = CosmosCard;
        _cardSurfaceMap[DashboardWidgetCatalog.News] = NewsCard;
        _cardSurfaceMap[DashboardWidgetCatalog.Health] = HealthCard;
        _cardSurfaceMap[DashboardWidgetCatalog.Stress] = StressCard;
        _cardSurfaceMap[DashboardWidgetCatalog.Habits] = HabitsCard;
        _cardSurfaceMap[DashboardWidgetCatalog.Finances] = MoneyCard;
        _cardSurfaceMap[DashboardWidgetCatalog.TagdosNotes] = TagdosCard;
        _cardSurfaceMap[DashboardWidgetCatalog.Poesis] = PoesisCard;
        _cardSurfaceMap[DashboardWidgetCatalog.Prism] = PrismCard;
        _cardSurfaceMap[DashboardWidgetCatalog.Positron] = PositronCard;
        _cardSurfaceMap[DashboardWidgetCatalog.SystemOrbit] = SystemOrbitCard;

        CardStagingHost.Children.Clear();
    }

    private void MountVectorIcons()
    {
        HeroSyncBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Sync, 15, Brushes.White);
        HeroCustomizeBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Sliders, 15, Brushes.White);
        HeroVeilBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Veil, 15, Brushes.White);
        HeroSettingsBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Settings, 15, Brushes.White);
        QuickPlayBtn.Content = VectorIcons.CreateFillIcon(VectorIcons.Play, 12, new SolidColorBrush(Color.Parse("#00E5FF")));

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
        ReadinessIconHost.Child = VectorIcons.CreateFillIcon(VectorIcons.Bolt, 10, new SolidColorBrush(Color.Parse("#00E676")));
        StepsLabelIconHost.Child = VectorIcons.CreateStrokeIcon(VectorIcons.Activity, 10.5, new SolidColorBrush(Color.Parse("#88FFFFFF")), 2.0);
        SleepIconHost.Child = VectorIcons.CreateFillIcon(VectorIcons.Moon, 10.5, new SolidColorBrush(Color.Parse("#00E5FF")));
        KcalIconHost.Child = VectorIcons.CreateFillIcon(VectorIcons.Flame, 10.5, new SolidColorBrush(Color.Parse("#FF9500")));
        MoneyIconHost.Child = VectorIcons.CreateStrokeIcon(VectorIcons.Finances, 13, new SolidColorBrush(Color.Parse("#00E676")));
        TagdosIconHost.Child = VectorIcons.CreateStrokeIcon(VectorIcons.Tagdos, 13, new SolidColorBrush(Color.Parse("#AF52DE")));
        CosmosIconHost.Child = VectorIcons.CreateFillIcon(VectorIcons.Moon, 13, new SolidColorBrush(Color.Parse("#FDE047")));
        NewsIconHost.Child = VectorIcons.CreateStrokeIcon(VectorIcons.News, 13, new SolidColorBrush(Color.Parse("#4A9EFF")));
        PoesisIconHost.Child = VectorIcons.CreateStrokeIcon(VectorIcons.Poesis, 13, new SolidColorBrush(Color.Parse("#C084FC")));
        PrismIconHost.Child = VectorIcons.CreateStrokeIcon(VectorIcons.Prism, 13, new SolidColorBrush(Color.Parse("#38BDF8")));
        StressIconHost.Child = VectorIcons.CreateStrokeIcon(VectorIcons.Health, 13, new SolidColorBrush(Color.Parse("#A78BFA")));
        StressCardMascot.Update("zen", animate: false);
        PositronIconHost.Child = VectorIcons.CreateStrokeIcon(VectorIcons.Positron, 13, new SolidColorBrush(Color.Parse("#38BDF8")));
        OrbitIconHost.Child = VectorIcons.CreateStrokeIcon(VectorIcons.Orbit, 13, new SolidColorBrush(Color.Parse("#00E5FF")));
        BriefingSparkleHost.Child = VectorIcons.CreateFillIcon(VectorIcons.Sparkles, 13, new SolidColorBrush(Color.Parse("#00E5FF")));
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
        SmartBriefingStripBtn.IsVisible = s.SmartBriefingEnabled;
        BriefingStripTitle.Text = $"{LinuxSmartBriefingService.CurrentSlot().ToString().ToUpperInvariant()} BRIEFING";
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
                UpdateReadinessBadgeText();
                HealthCard.Padding = compact ? new Thickness(13, 12) : new Thickness(16, 14);
                break;

            case DashboardWidgetCatalog.Stress:
                StressMoodBadge.Width = isSmall ? 36 : 46;
                StressMoodBadge.Height = isSmall ? 36 : 46;
                StressMoodBadge.CornerRadius = new CornerRadius(isSmall ? 18 : 23);
                StressCardMascot.Width = isSmall ? 32 : 42;
                StressCardMascot.Height = isSmall ? 32 : 42;
                StressValueText.FontSize = isSmall ? 17 : 22;
                StressCard.Padding = compact ? new Thickness(13, 12) : new Thickness(16, 14);
                break;

            case DashboardWidgetCatalog.News:
                NewsExploreHint.IsVisible = !compact;
                NewsHeadlineText.FontSize = isSmall ? 12.5 : 14;
                NewsCard.Padding = compact ? new Thickness(13, 12) : new Thickness(16, 14);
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

            case DashboardWidgetCatalog.SystemOrbit:
                SystemQuickBtns.IsVisible = !compact;
                SystemOrbitCard.Padding = compact ? new Thickness(13, 12) : new Thickness(16, 13);
                break;

            case DashboardWidgetCatalog.TagdosNotes:
                TagdosFocusText.FontSize = compact ? 12.5 : 13.5;
                TagdosCard.Padding = compact ? new Thickness(13, 12) : new Thickness(16, 14);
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
                     TagdosCodeText, CosmosCodeText, NewsCodeText, PoesisCodeText,
                     PrismCodeText, StressCodeText, PositronCodeText, OrbitCodeText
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

            BriefingStripBorder.Background = new SolidColorBrush(p.SurfaceElevated);
            BriefingStripBorder.BorderBrush = new SolidColorBrush(p.Primary);
            BriefingStripBorder.BorderThickness = new Thickness(4, 1, 1, 1);
            BriefingStripBorder.CornerRadius = new CornerRadius(2, 14, 14, 2);
            BriefingStripTitle.Foreground = new SolidColorBrush(p.Primary);
            BriefingStripTitle.FontFamily = lcarsFont ?? FontFamily.Default;

            CosmosMoonVisualWrap.BorderBrush = new SolidColorBrush(p.Primary);
            CosmosScorePill.Background = new SolidColorBrush(p.Info);
            CosmosScoreText.Foreground = Brushes.Black;
            NewsExploreHint.Foreground = new SolidColorBrush(p.Primary);
            NewsSourcePill.Background = new SolidColorBrush(p.Secondary);
            NewsSourceText.Foreground = Brushes.Black;
            ReadinessPill.Background = new SolidColorBrush(p.Primary);
            ReadinessText.Foreground = Brushes.Black;
            StepsProgressFill.Background = new SolidColorBrush(p.Primary);
            StressBandPill.Background = new SolidColorBrush(p.Accent);
            StressBandText.Foreground = Brushes.Black;
            StressMoodBadge.BorderBrush = new SolidColorBrush(p.Primary);
            StressGaugeFill.Background = new SolidColorBrush(p.Accent);
        }
        else
        {
            BriefingStripBorder.Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
                GradientStops =
                [
                    new GradientStop(Color.Parse("#2200E5FF"), 0.0),
                    new GradientStop(Color.Parse("#20AF52DE"), 1.0)
                ]
            };
            BriefingStripBorder.BorderBrush = new SolidColorBrush(Color.Parse("#4400E5FF"));
            BriefingStripBorder.BorderThickness = new Thickness(1);
            BriefingStripBorder.CornerRadius = new CornerRadius(16);
            BriefingStripTitle.Foreground = new SolidColorBrush(Color.Parse("#00E5FF"));
            BriefingStripTitle.FontFamily = FontFamily.Default;

            CosmosMoonVisualWrap.BorderBrush = new SolidColorBrush(Color.Parse("#38FDE047"));
            CosmosScorePill.Background = new SolidColorBrush(Color.Parse("#2238BDF8"));
            CosmosScoreText.Foreground = new SolidColorBrush(Color.Parse("#38BDF8"));
            NewsExploreHint.Foreground = new SolidColorBrush(Color.Parse("#4A9EFF"));
            NewsSourcePill.Background = new SolidColorBrush(Color.Parse("#224A9EFF"));
            NewsSourceText.Foreground = new SolidColorBrush(Color.Parse("#7CC4FF"));
            ReadinessPill.Background = new SolidColorBrush(Color.Parse("#2200E676"));
            ReadinessText.Foreground = new SolidColorBrush(Color.Parse("#00E676"));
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
            StressBandPill.Background = new SolidColorBrush(Color.Parse("#22A78BFA"));
            StressBandText.Foreground = new SolidColorBrush(Color.Parse("#A78BFA"));
            StressMoodBadge.BorderBrush = new SolidColorBrush(Color.Parse("#4834D399"));
            StressGaugeFill.Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
                GradientStops =
                [
                    new GradientStop(Color.Parse("#34D399"), 0.0),
                    new GradientStop(Color.Parse("#FBBF24"), 0.55),
                    new GradientStop(Color.Parse("#FF453A"), 1.0)
                ]
            };
        }

        ApplyCardSkins();
        UpdateGreeting();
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
            RefreshPoesisCardAsync(),
            RefreshPrismCardAsync(),
            RefreshSystemCardAsync());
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

    private void UpdateStressGaugeWidth()
    {
        if (!_lastStressScore.HasValue)
        {
            StressGaugeFill.Width = 0;
            return;
        }
        var pct = Math.Clamp(_lastStressScore.Value / 100.0, 0, 1);
        var trackW = StressGaugeTrack.Bounds.Width > 20 ? StressGaugeTrack.Bounds.Width : 150.0;
        StressGaugeFill.Width = Math.Max(6, pct * trackW);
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
            _lastStepsCount = (int)Math.Round((double)(sum.Steps ?? 0));
            StepsValueText.Text = _lastStepsCount > 0 ? $"{_lastStepsCount:N0}" : "--";
            UpdateStepsProgressBarWidth();

            if (sum.SleepAsleepS.HasValue && sum.SleepAsleepS.Value > 0)
            {
                var ts = TimeSpan.FromSeconds(sum.SleepAsleepS.Value);
                SleepValueText.Text = $"{(int)ts.TotalHours}h {ts.Minutes}m";
            }
            if (sum.ActiveKcal.HasValue && sum.ActiveKcal.Value > 0)
            {
                KcalValueText.Text = $"{sum.ActiveKcal.Value:0} kcal";
                KcalFooterWrap.IsVisible = true;
            }
            else
            {
                KcalFooterWrap.IsVisible = false;
            }

            var readinessScore = sum.Summary?.Readiness?.Score;
            if (readinessScore.HasValue)
            {
                var score = (int)Math.Round((double)readinessScore.Value);
                _lastReadinessScore = score;
                _lastReadinessIsSleepFallback = false;
                UpdateReadinessBadgeText();
                var col = score >= 80 ? "#00E676" : (score >= 60 ? "#FFD166" : "#FF6B6B");
                var brush = new SolidColorBrush(Color.Parse(col));
                ReadinessText.Foreground = brush;
                ReadinessIconHost.Child = VectorIcons.CreateFillIcon(VectorIcons.Bolt, 10, brush);
                ReadinessPill.Background = new SolidColorBrush(Color.Parse(col)) { Opacity = 0.16 };
            }
            else if (sum.SleepScore.HasValue)
            {
                var score = (int)Math.Round((double)sum.SleepScore.Value);
                _lastReadinessScore = score;
                _lastReadinessIsSleepFallback = true;
                UpdateReadinessBadgeText();
                var col = score >= 80 ? "#00E676" : (score >= 60 ? "#FFD166" : "#FF6B6B");
                var brush = new SolidColorBrush(Color.Parse(col));
                ReadinessText.Foreground = brush;
                ReadinessIconHost.Child = VectorIcons.CreateFillIcon(VectorIcons.Moon, 10, brush);
                ReadinessPill.Background = new SolidColorBrush(Color.Parse(col)) { Opacity = 0.16 };
            }

            if (sum.StressAvg.HasValue)
            {
                var st = sum.StressAvg.Value;
                _lastStressScore = st;
                UpdateStressGaugeWidth();
                var band = st <= 35 ? "Calm" : (st <= 65 ? "Balanced" : "Elevated");
                var sCol = st <= 35 ? "#34D399" : (st <= 65 ? "#FBBF24" : "#FF453A");
                var mood = st >= 75 ? "overheated" : (st >= 50 ? "busy" : (st >= 25 ? "curious" : "zen"));
                StressValueText.Text = $"{st} / 100";
                StressBandText.Text = band;
                StressBandText.Foreground = new SolidColorBrush(Color.Parse(sCol));
                StressBandPill.Background = new SolidColorBrush(Color.Parse(sCol)) { Opacity = 0.18 };
                StressMoodBadge.Background = new SolidColorBrush(Color.Parse(sCol)) { Opacity = 0.14 };
                StressMoodBadge.BorderBrush = new SolidColorBrush(Color.Parse(sCol)) { Opacity = 0.40 };
                StressCardMascot.Update(mood, animate: false);
            }
            var hrvStr = sum.HrvSdnn.HasValue ? $"{sum.HrvSdnn:0} ms" : "-- ms";
            var rhrStr = sum.Rhr.HasValue ? $"{sum.Rhr:0} bpm" : "-- bpm";
            StressSubText.Text = $"HRV {hrvStr} · RHR {rhrStr}";
        }
        catch { }
    }

    private void RefreshPositronCard()
    {
        try
        {
            var conn = _positron.ConnectionLabel;
            var active = _positron.Missions.Count(m => m.IsActive);
            var awaiting = _positron.Missions.Count(m => m.IsWaitingApproval);
            var cHex = _positron.LanConnected ? "#34D399" : (conn == "Cloud" ? "#38BDF8" : "#94A3B8");
            PositronConnText.Text = conn.Contains("LAN") ? "LAN" : conn;
            PositronConnText.Foreground = new SolidColorBrush(Color.Parse(cHex));
            PositronConnPill.Background = new SolidColorBrush(Color.Parse(cHex)) { Opacity = 0.18 };
            PositronValueText.Text = awaiting > 0 ? $"{awaiting} approval!" : $"{active} active";

            int? minQuota = null;
            if (_positron.Quotas != null)
            {
                var vals = new[] { _positron.Quotas.GeminiFiveHourPct, _positron.Quotas.GeminiWeeklyPct, _positron.Quotas.ThirdPartyFiveHourPct, _positron.Quotas.ThirdPartyWeeklyPct }
                    .Where(v => v.HasValue).Select(v => v!.Value).ToList();
                if (vals.Count > 0) minQuota = vals.Min();
            }
            PositronSubText.Text = minQuota.HasValue
                ? $"{_positron.Missions.Count} missions · min quota {minQuota}% left"
                : $"OAP/1 · {_positron.Missions.Count} missions";
        }
        catch { }
    }

    private async Task RefreshFinancesCardAsync()
    {
        try
        {
            var latest = await _finances.GetSmartLedgerAsync(false);
            if (latest == null || string.IsNullOrWhiteSpace(latest.LedgerText)) return;
            var parsed = SmartLedgerParser.Parse(latest.LedgerText);
            NetWorthValueText.Text = $"{parsed.NetWorth:N0} RON";
            NetWorthEurText.Text = $"{parsed.NetWorthEUR:N0} EUR";
            MoneyFooterText.Text = $"In {parsed.IncomingTotal:N0} | Out {parsed.OutgoingTotal:N0}";
        }
        catch { }
    }

    private async Task RefreshTagdosCardAsync()
    {
        try
        {
            var streams = await _tagdos.GetStreamsAsync();
            var s1 = streams.FirstOrDefault();
            if (s1 == null) return;
            var activePills = s1.Clusters.SelectMany(c => c.Pills).Where(p => !p.IsCompleted).ToList();
            TagdosCountBadge.Text = $"{activePills.Count} tags";

            var s = LinuxSettingsService.Load();
            var veiled = s.IsLoreenVeilActive && s.LoreenVeilApplyToTagdos;
            var veilFont = Application.Current?.Resources["LoreenFont"] as FontFamily;

            var focus = activePills.FirstOrDefault();
            if (focus != null)
            {
                TagdosFocusText.Text = focus.Text;
                TagdosFocusText.FontFamily = (veiled && veilFont != null) ? veilFont : FontFamily.Default;
                var hex = focus.Type switch
                {
                    TagDoPillType.Financial => "#00E676",
                    TagDoPillType.Urgent => "#FF2D55",
                    TagDoPillType.TemporalOrMetric => "#FF9500",
                    _ => "#00E5FF"
                };
                TagdosFocusText.Foreground = new SolidColorBrush(Color.Parse(hex));
                TagdosFocusPill.BorderBrush = new SolidColorBrush(Color.Parse(hex)) { Opacity = 0.45 };
                TagdosFocusPill.Background = new SolidColorBrush(Color.Parse(hex)) { Opacity = 0.14 };

                var next = activePills.Skip(1).FirstOrDefault();
                TagdosNextText.Text = next != null ? $"Then: {next.Text}" : "Focus stream active";
                TagdosNextText.FontFamily = (veiled && veilFont != null) ? veilFont : FontFamily.Default;
            }
            else
            {
                TagdosFocusText.Text = "All Done!";
                TagdosNextText.Text = "Zero pending tags in primary stream.";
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
            var top = FindBestCachedNewsItem();
            if (top != null)
            {
                BindTopNewsItem(top);
                if (!force) return;
            }

            if (_newsPreloadAttempted && !force) return;
            _newsPreloadAttempted = true;

            if (_rss.Feeds.Count == 0)
            {
                try { await _rss.InitializeCustomFeedsAsync().WaitAsync(TimeSpan.FromSeconds(4)).ConfigureAwait(false); } catch { }
            }

            var firstFeed = _rss.Feeds.FirstOrDefault();
            if (firstFeed != null)
            {
                var items = await _rss.GetFeedItemsAsync(firstFeed, forceRefresh: force)
                    .WaitAsync(TimeSpan.FromSeconds(5))
                    .ConfigureAwait(false);
                var freshTop = items.OrderByDescending(i => i.PublishDate).FirstOrDefault() ?? FindBestCachedNewsItem();
                if (freshTop != null && string.IsNullOrWhiteSpace(freshTop.PublicationName))
                    freshTop.PublicationName = firstFeed.Name;
                Dispatcher.UIThread.Post(() => BindTopNewsItem(freshTop));
                return;
            }

            Dispatcher.UIThread.Post(() => BindTopNewsItem(FindBestCachedNewsItem()));
        }
        catch
        {
            Dispatcher.UIThread.Post(() => BindTopNewsItem(FindBestCachedNewsItem()));
        }
    }

    private RssItem? FindBestCachedNewsItem()
    {
        var current = _rss.Items.OrderByDescending(i => i.PublishDate).FirstOrDefault();
        if (current != null) return current;
        try
        {
            return _rss.GetCachedFeedsSnapshot().Values
                .SelectMany(v => v)
                .OrderByDescending(i => i.PublishDate)
                .FirstOrDefault();
        }
        catch { return null; }
    }

    private void RefreshNewsCard() => BindTopNewsItem(FindBestCachedNewsItem());

    private void BindTopNewsItem(RssItem? item)
    {
        var feedCount = _rss.Feeds.Count;
        if (item == null)
        {
            NewsHeadlineText.Text = "Briefings & RSS";
            NewsSourceText.Text = feedCount > 0 ? $"{feedCount} feeds" : "RSS";
            NewsSubText.Text = "Tap to load stories";
            return;
        }

        NewsHeadlineText.Text = string.IsNullOrWhiteSpace(item.Title) ? "Latest News" : item.Title.Trim();
        NewsSourceText.Text = item.PublicationName ?? _rss.CurrentFeed?.Name ?? "RSS";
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
            var latest = entries.FirstOrDefault();
            if (latest == null) return;
            var s = LinuxSettingsService.Load();
            var veiled = (s.IsLoreenVeilActive && s.LoreenVeilApplyToPoesis) || latest.IsVeiled;
            var veilFont = Application.Current?.Resources["LoreenFont"] as FontFamily;
            PoesisTitleText.Text = latest.DisplayTitle;
            PoesisTitleText.FontFamily = (veiled && veilFont != null) ? veilFont : FontFamily.Default;
            PoesisSubText.Text = $"{entries.Count} entries · STARDATE {latest.Stardate}";
        }
        catch { }
    }

    private async Task RefreshPrismCardAsync()
    {
        try
        {
            var clips = await _prism.GetClipsAsync();
            PrismValueText.Text = $"{clips.Count} saved clip{(clips.Count == 1 ? "" : "s")}";
            PrismSubText.Text = "WebKitGTK · Ollama Co-Pilot";
        }
        catch { }
    }

    private async Task RefreshSystemCardAsync()
    {
        try
        {
            var bat = await _sysControl.GetBatteryStatusAsync();
            var audio = await _sysControl.GetAudioStateAsync();
            var players = await _sysControl.GetActivePlayersAsync();
            var online = _orbit.FleetDevices.Count(d => d.IsOnline);

            SystemBatteryText.Text = $"{bat.Summary} | Orbit: {online} online";
            var p = players.FirstOrDefault();
            SystemMediaText.Text = p != null && !string.IsNullOrWhiteSpace(p.Title)
                ? $"{p.Identity}: {p.Title} | Audio {(audio.IsMuted ? "Muted" : audio.VolumePct + "%")}"
                : $"PipeWire: {(audio.IsMuted ? "Muted" : audio.VolumePct + "%")} | MPRIS2 standby";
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
    private void OnOpenPoesisClick(object? sender, RoutedEventArgs e) => NavigateRequested?.Invoke("poesis");
    private void OnOpenPrismClick(object? sender, RoutedEventArgs e) => NavigateRequested?.Invoke("prism");
    private void OnOpenOrbitClick(object? sender, RoutedEventArgs e) => NavigateRequested?.Invoke("orbit");
    private void OnOpenPositronClick(object? sender, RoutedEventArgs e) => NavigateRequested?.Invoke("positron");

    private async void OnCoffee100Click(object? sender, RoutedEventArgs e) => await LogHabitAsync("water", 100, "ml", "{\"drink\":\"Coffee\"}");
    private async void OnWater150Click(object? sender, RoutedEventArgs e) => await LogHabitAsync("water", 150, "ml", "{\"drink\":\"Small Water\"}");
    private async void OnWater300Click(object? sender, RoutedEventArgs e) => await LogHabitAsync("water", 300, "ml", "{\"drink\":\"Large Water\"}");
    private async void OnSmokeCigClick(object? sender, RoutedEventArgs e) => await LogHabitAsync("smokes", 1, "unit", "{\"type\":\"Cigarette\"}");
    private async void OnSmokeHeatClick(object? sender, RoutedEventArgs e) => await LogHabitAsync("smokes", 1, "unit", "{\"type\":\"Heated Tobacco\"}");

    private async void OnQuickPlayPauseClick(object? sender, RoutedEventArgs e)
    {
        await _sysControl.SendMediaCommandAsync("playpause");
        await RefreshSystemCardAsync();
    }
}
