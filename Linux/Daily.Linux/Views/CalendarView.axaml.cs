using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Daily.Linux.Controls;
using Daily.Linux.Services;
using Daily.Models;
using Microsoft.Extensions.DependencyInjection;

namespace Daily.Linux.Views;

/// <summary>
/// Upgraded Calendar &amp; Tasks Studio (Day | Work Week | Week | Month | Agenda) with
/// Google/Microsoft/Yahoo cloud sync, Microsoft To Do bidirectional completion, Connected Accounts
/// sidebar (inline rename, color swatches, reorder, reconnect), Mini Month event dots,
/// Event Inspector popover with Meeting Join links, click-empty-slot creation, and full LCARS parity.
/// </summary>
public partial class CalendarView : UserControl
{
    private const double HourHeight = 52;
    private const int StartHour = 0;
    private const int EndHour = 23;
    private static readonly string[] ColorPalette = ["#38BDF8", "#0078D4", "#818CF8", "#A78BFA", "#EA4335", "#FBBF24", "#107C41", "#34D399"];

    private readonly LinuxCalendarService _calendar;
    private AppUiSkin _skin = AppUiSkin.LiquidGlass;
    private string _viewMode = "month"; // "day" | "workweek" | "week" | "month" | "agenda"
    private bool _sidebarOpen;
    private bool _sidebarPinned;
    private bool _isFullWindow;
    private string? _viewModeBeforeAutoAgenda;
    private double _lastWidth;
    private bool? _wasWideLayout;
    private DateTime _selectedDay = DateTime.Today;
    private DateTime _miniMonth = new(DateTime.Today.Year, DateTime.Today.Month, 1);

    private List<LocalCalendarAccount> _accounts = [];
    private List<LocalCalendarEvent> _events = [];
    private List<LocalCalendarEvent> _miniMonthEvents = [];
    private List<LocalCalendarTodo> _todos = [];
    private LocalCalendarEvent? _editingEvent;
    private LocalCalendarEvent? _inspectedEvent;
    private string? _editingAccountId;
    private string? _armedDisconnectAccountId;
    private string _editingColor = "#38BDF8";
    private string _newCalColor = "#34D399";
    private string _newCalMode = "local"; // "local" | "yahoo" | "ics" | "caldav"
    private bool _deleteEventConfirmArmed;
    private bool _inspectorDeleteArmed;
    private bool _didAutoScrollTimeline;
    private bool _syncTriggeredOnOpen;
    private bool _loaded;
    private DispatcherTimer? _toastTimer;
    private DispatcherTimer? _nowLineTimer;

    public event Action? NavigateBackRequested;
    public event Action<string, string>? OpenUrlRequested;
    public event Action<bool>? FullWindowModeChanged;

    public CalendarView()
    {
        InitializeComponent();
        _calendar = App.Services.GetRequiredService<LinuxCalendarService>();
        _calendar.EventsChanged += () => Dispatcher.UIThread.Post(() => _ = RefreshAsync());

        BackBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.ChevronLeft, 14, Brushes.White, 2.2);
        SidebarToggleBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Sidebar, 13.5, new SolidColorBrush(Color.Parse("#C8D8EA")), 1.9);
        FullWindowBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Maximize, 12.5, new SolidColorBrush(Color.Parse("#C8D8EA")), 1.9);
        SearchIconHost.Child = VectorIcons.CreateStrokeIcon(VectorIcons.Search, 12.5, new SolidColorBrush(Color.Parse("#8FA5BC")), 1.8);
        RenderViewModeTabs();

        SizeChanged += (_, e) =>
        {
            if (e.NewSize.Width > 0)
                ApplyResponsiveLayout(e.NewSize.Width);
        };

        Loaded += (_, _) =>
        {
            _nowLineTimer ??= new DispatcherTimer { Interval = TimeSpan.FromSeconds(60) };
            _nowLineTimer.Tick -= OnNowLineTick;
            _nowLineTimer.Tick += OnNowLineTick;
            _nowLineTimer.Start();
        };
        Unloaded += (_, _) => _nowLineTimer?.Stop();
    }

    private void OnNowLineTick(object? sender, EventArgs e)
    {
        if (App.IsPausedForPower || !IsVisible) return;
        if (_viewMode is "week" or "workweek")
            RenderWeekView(GetWeekStart(_selectedDay), _viewMode == "workweek" ? 5 : 7);
        else if (_viewMode == "day" && _selectedDay.Date == DateTime.Today)
            RenderDayView();
    }

    public async Task EnsureLoadedAsync()
    {
        if (!_loaded)
        {
            _loaded = true;
            await _calendar.InitializeAsync();
        }
        await RefreshAsync();

        if (!_syncTriggeredOnOpen && !App.IsPausedForPower)
        {
            _syncTriggeredOnOpen = true;
            _ = Task.Run(async () =>
            {
                var (synced, totalEv, totalTd, errs) = await _calendar.SyncAllCalendarsAsync(force: false);
                if (synced > 0)
                    Dispatcher.UIThread.Post(() => ShowToast($"Synced {synced} calendar(s) · {totalEv} ev{(totalTd > 0 ? $" · {totalTd} tasks" : "")}"));
                else if (errs.Count > 0)
                    Dispatcher.UIThread.Post(() => ShowToast($"Calendar sync: {errs[0]}"));
            });
        }
    }

    public void ApplySkin(AppUiSkin skin)
    {
        _skin = skin;
        bool isLcars = skin.IsLcars();
        var lp = LcarsPalette.ForSkin(skin);

        LcarsHeaderRule.IsVisible = isLcars;
        if (isLcars)
        {
            LcarsBadge.Background = new SolidColorBrush(lp.Primary);
            LcarsBar.Background = new SolidColorBrush(lp.Secondary);
            LcarsStardateText.Text = $"STARDATE {LcarsStardate.NowString()}";
            LcarsStardateText.Foreground = new SolidColorBrush(lp.Accent);
            CalendarTitleText.FontFamily = LinuxWidgetLcarsChrome.GetLcarsFont();
            CalendarTitleText.Text = "CALENDAR & TASKS";
            PeriodTitleText.Foreground = new SolidColorBrush(lp.Accent);
            AccountsHeaderLabel.Foreground = new SolidColorBrush(lp.Primary);
            TodosHeaderLabel.Foreground = new SolidColorBrush(lp.Secondary);
            TodayNavBtn.Foreground = new SolidColorBrush(lp.Primary);
            SyncCalBtn.Foreground = Brushes.Black;
            SyncCalBtn.Background = new SolidColorBrush(lp.Accent);
            SyncCalBtn.BorderBrush = new SolidColorBrush(lp.Accent);
            NewEventBtn.Foreground = Brushes.Black;
            NewEventBtn.Background = new SolidColorBrush(lp.Primary);
            NewEventBtn.BorderBrush = new SolidColorBrush(lp.Primary);
            ViewModeShell.BorderBrush = new SolidColorBrush(lp.Primary);
            SearchCapsule.BorderBrush = new SolidColorBrush(lp.Secondary);
            NavClusterBorder.BorderBrush = new SolidColorBrush(lp.Primary);
            SidebarDrawerLabel.Foreground = new SolidColorBrush(lp.Primary);
            FloatingDrawerCard.Background = new SolidColorBrush(Color.Parse("#F5000000"));
            FloatingDrawerCard.BorderBrush = new SolidColorBrush(lp.Primary);
            SidebarPinBtn.BorderBrush = new SolidColorBrush(lp.Secondary);
            SidebarPinBtn.Foreground = new SolidColorBrush(lp.Accent);
        }
        else
        {
            CalendarTitleText.ClearValue(TextBlock.FontFamilyProperty);
            CalendarTitleText.Text = "Calendar";
            PeriodTitleText.Foreground = new SolidColorBrush(Color.Parse("#7DD3FC"));
            AccountsHeaderLabel.Foreground = new SolidColorBrush(Color.Parse("#7FB5FF"));
            TodosHeaderLabel.Foreground = new SolidColorBrush(Color.Parse("#34D399"));
            TodayNavBtn.Foreground = new SolidColorBrush(Color.Parse("#7DD3FC"));
            SyncCalBtn.Foreground = new SolidColorBrush(Color.Parse("#7DD3FC"));
            SyncCalBtn.Background = new SolidColorBrush(Color.Parse("#16FFFFFF"));
            SyncCalBtn.BorderBrush = new SolidColorBrush(Color.Parse("#26FFFFFF"));
            NewEventBtn.Foreground = Brushes.White;
            NewEventBtn.Background = new SolidColorBrush(Color.Parse("#3300E5FF"));
            NewEventBtn.BorderBrush = new SolidColorBrush(Color.Parse("#6600E5FF"));
            ViewModeShell.BorderBrush = new SolidColorBrush(Color.Parse("#24FFFFFF"));
            SearchCapsule.BorderBrush = new SolidColorBrush(Color.Parse("#24FFFFFF"));
            NavClusterBorder.BorderBrush = new SolidColorBrush(Color.Parse("#24FFFFFF"));
            SidebarDrawerLabel.Foreground = new SolidColorBrush(Color.Parse("#8FA5BC"));
            FloatingDrawerCard.Background = new SolidColorBrush(Color.Parse("#F00B1424"));
            FloatingDrawerCard.BorderBrush = new SolidColorBrush(Color.Parse("#36FFFFFF"));
            SidebarPinBtn.BorderBrush = new SolidColorBrush(Color.Parse("#28FFFFFF"));
            SidebarPinBtn.Foreground = new SolidColorBrush(Color.Parse("#C8D8EA"));
        }

        UpdateFullWindowButtonVisual();
        UpdateSidebarToggleVisual();

        foreach (var c in new[] { MiniCalCard, AccountsCard, TodosCard, MainViewCard, DaySideCard, EventInspectorCard, EventEditorCard, NewCalendarCard })
        {
            if (isLcars)
            {
                c.Classes.Remove("glassCard");
                if (!c.Classes.Contains("lcarsCard")) c.Classes.Add("lcarsCard");
                c.BorderBrush = new SolidColorBrush(lp.Primary);
            }
            else
            {
                c.Classes.Remove("lcarsCard");
                if (!c.Classes.Contains("glassCard")) c.Classes.Add("glassCard");
                if (c == EventInspectorCard || c == EventEditorCard || c == NewCalendarCard)
                    c.BorderBrush = new SolidColorBrush(Color.Parse("#36FFFFFF"));
                else if (c == DaySideCard)
                    c.BorderBrush = new SolidColorBrush(Color.Parse("#20FFFFFF"));
                else
                    c.ClearValue(Border.BorderBrushProperty);
            }
        }
        RenderViewModeTabs();
        if (_loaded) _ = RefreshAsync();
    }

    private void RenderViewModeTabs()
    {
        ViewModePanel.Children.Clear();
        bool isLcars = _skin.IsLcars();
        bool compact = _lastWidth > 0 && _lastWidth < 580;
        var lp = LcarsPalette.ForSkin(_skin);
        foreach (var (id, label) in new[] { ("day", "Day"), ("workweek", "Work"), ("week", "Week"), ("month", "Month"), ("agenda", "Agenda") })
        {
            bool active = _viewMode == id;
            var btn = new Button
            {
                Content = isLcars ? label.ToUpperInvariant() : label,
                CornerRadius = new CornerRadius(isLcars ? 8 : 12),
                Padding = new Thickness(compact ? 8 : 12, 4.5),
                FontSize = compact ? 10.5 : 11.5,
                FontWeight = active ? FontWeight.Bold : FontWeight.Medium,
                Foreground = active ? (isLcars ? Brushes.Black : Brushes.White) : new SolidColorBrush(Color.Parse("#A8BDD3")),
                Background = active ? (isLcars ? new SolidColorBrush(lp.Primary) : new SolidColorBrush(Color.Parse("#4400E5FF"))) : Brushes.Transparent,
                BorderThickness = new Thickness(0)
            };
            btn.Click += async (_, _) =>
            {
                _viewMode = id;
                // If user explicitly requests a grid view while sidebar is pinned in a narrow pane, auto-unpin so it fits cleanly.
                if (id != "agenda" && _sidebarOpen && _sidebarPinned && ComputeCalendarWidth(_lastWidth) < 560)
                {
                    _sidebarPinned = false;
                    _sidebarOpen = false;
                    _viewModeBeforeAutoAgenda = null;
                    ApplySidebarPresentation();
                    ShowToast("Sidebar unpinned to fit view");
                }
                else
                {
                    _viewModeBeforeAutoAgenda = null;
                }
                RenderViewModeTabs();
                await RefreshAsync();
            };
            ViewModePanel.Children.Add(btn);
        }
    }

    private double ComputeCalendarWidth(double totalWidth)
    {
        if (totalWidth <= 0) return 900;
        return totalWidth - 40 - (_sidebarOpen && _sidebarPinned ? 286 : 0);
    }

    private void ApplyResponsiveLayout(double width)
    {
        if (width <= 0) return;
        _lastWidth = width;
        bool isWide = width >= 980;

        if (!_wasWideLayout.HasValue)
        {
            _wasWideLayout = isWide;
            _sidebarPinned = isWide;
            _sidebarOpen = isWide;
        }
        else if (_wasWideLayout.Value != isWide)
        {
            _wasWideLayout = isWide;
            _sidebarPinned = isWide;
            _sidebarOpen = isWide;
        }

        // Responsive search capsule & tabs
        if (width < 940)
        {
            SearchCapsule.HorizontalAlignment = HorizontalAlignment.Stretch;
            SearchCapsule.Width = double.NaN;
            SearchCapsule.MinWidth = 120;
        }
        else
        {
            SearchCapsule.HorizontalAlignment = HorizontalAlignment.Right;
            SearchCapsule.Width = Math.Clamp(width * 0.42, 360, 560);
            SearchCapsule.MinWidth = 240;
        }
        SearchBox.PlaceholderText = width < 540 ? "Search..." : "Search events...";

        ApplySidebarPresentation();

        double calendarW = ComputeCalendarWidth(width);
        DaySideCard.IsVisible = calendarW >= 640;

        // Auto-Agenda rule: pinned sidebar + narrow calendar canvas -> switch to Agenda automatically.
        bool needsAutoAgenda = _sidebarOpen && _sidebarPinned && calendarW < 560;
        if (needsAutoAgenda)
        {
            if (_viewMode != "agenda")
            {
                _viewModeBeforeAutoAgenda ??= _viewMode;
                _viewMode = "agenda";
                RenderViewModeTabs();
                if (_loaded) _ = RefreshAsync();
                ShowToast("Compact pane — switched to Agenda");
            }
        }
        else if (_viewModeBeforeAutoAgenda != null && calendarW >= 560)
        {
            _viewMode = _viewModeBeforeAutoAgenda;
            _viewModeBeforeAutoAgenda = null;
            RenderViewModeTabs();
            if (_loaded) _ = RefreshAsync();
        }
        else
        {
            RenderViewModeTabs();
        }
    }

    private void ApplySidebarPresentation()
    {
        SidebarPinBtn.Content = _sidebarPinned ? "Unpin" : "Pin";
        bool dock = _sidebarOpen && _sidebarPinned;
        bool floatOverlay = _sidebarOpen && !_sidebarPinned;

        if (dock)
        {
            if (ReferenceEquals(FloatingDrawerCard.Child, SidebarScroll))
                FloatingDrawerCard.Child = null;
            if (!ReferenceEquals(DockedSidebarHost.Child, SidebarScroll))
                DockedSidebarHost.Child = SidebarScroll;
            DockedSidebarHost.IsVisible = true;
            FloatingDrawerOverlay.IsVisible = false;
        }
        else if (floatOverlay)
        {
            if (ReferenceEquals(DockedSidebarHost.Child, SidebarScroll))
                DockedSidebarHost.Child = null;
            if (!ReferenceEquals(FloatingDrawerCard.Child, SidebarScroll))
                FloatingDrawerCard.Child = SidebarScroll;
            DockedSidebarHost.IsVisible = false;
            FloatingDrawerOverlay.IsVisible = true;
        }
        else
        {
            DockedSidebarHost.IsVisible = false;
            FloatingDrawerOverlay.IsVisible = false;
        }

        UpdateSidebarToggleVisual();
    }

    private void UpdateSidebarToggleVisual()
    {
        bool isLcars = _skin.IsLcars();
        var lp = LcarsPalette.ForSkin(_skin);
        if (_sidebarOpen)
        {
            SidebarToggleBtn.Background = new SolidColorBrush(isLcars
                ? Color.FromArgb(65, lp.Primary.R, lp.Primary.G, lp.Primary.B)
                : Color.Parse("#3300E5FF"));
            SidebarToggleBtn.BorderBrush = new SolidColorBrush(isLcars ? lp.Primary : Color.Parse("#6600E5FF"));
            SidebarToggleBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Sidebar, 13.5,
                new SolidColorBrush(isLcars ? lp.Primary : Color.Parse("#7DD3FC")), 2.0);
        }
        else
        {
            SidebarToggleBtn.Background = new SolidColorBrush(Color.Parse("#16FFFFFF"));
            SidebarToggleBtn.BorderBrush = new SolidColorBrush(Color.Parse("#26FFFFFF"));
            SidebarToggleBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Sidebar, 13.5,
                new SolidColorBrush(Color.Parse("#C8D8EA")), 1.9);
        }
    }

    private void UpdateFullWindowButtonVisual()
    {
        bool isLcars = _skin.IsLcars();
        var lp = LcarsPalette.ForSkin(_skin);
        if (_isFullWindow)
        {
            FullWindowBtn.Background = new SolidColorBrush(isLcars
                ? Color.FromArgb(65, lp.Primary.R, lp.Primary.G, lp.Primary.B)
                : Color.Parse("#3300E5FF"));
            FullWindowBtn.BorderBrush = new SolidColorBrush(isLcars ? lp.Primary : Color.Parse("#6600E5FF"));
            FullWindowBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Maximize, 12.5,
                new SolidColorBrush(isLcars ? lp.Primary : Color.Parse("#7DD3FC")), 2.1);
            ToolTip.SetTip(FullWindowBtn, "Restore Dual-Pane");
        }
        else
        {
            FullWindowBtn.Background = new SolidColorBrush(Color.Parse("#16FFFFFF"));
            FullWindowBtn.BorderBrush = new SolidColorBrush(Color.Parse("#26FFFFFF"));
            FullWindowBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Maximize, 12.5,
                new SolidColorBrush(Color.Parse("#C8D8EA")), 1.9);
            ToolTip.SetTip(FullWindowBtn, "Expand Full Window");
        }
    }

    private async Task RefreshAsync()
    {
        _accounts = await _calendar.GetAccountsAsync();
        _todos = await _calendar.GetTodosAsync();
        _miniMonthEvents = await _calendar.GetEventsForMonthAsync(_miniMonth.Year, _miniMonth.Month);
        RenderAccountsSidebar();
        RenderMiniMonth();
        RenderTodosSidebar();

        var q = SearchBox.Text?.Trim() ?? "";
        if (!string.IsNullOrEmpty(q))
        {
            _events = await _calendar.SearchEventsAsync(q);
        }
        else if (_viewMode == "month")
        {
            _events = await _calendar.GetEventsForMonthAsync(_selectedDay.Year, _selectedDay.Month);
        }
        else if (_viewMode is "week" or "workweek")
        {
            var ws = GetWeekStart(_selectedDay);
            int days = _viewMode == "workweek" ? 5 : 7;
            _events = await _calendar.GetEventsForRangeAsync(ws, ws.AddDays(days).AddTicks(-1));
        }
        else if (_viewMode == "day")
        {
            _events = await _calendar.GetEventsForDayAsync(_selectedDay);
        }
        else
        {
            _events = await _calendar.GetEventsForRangeAsync(_selectedDay.Date, _selectedDay.Date.AddDays(30));
        }

        MonthViewHost.IsVisible = _viewMode == "month";
        WeekViewHost.IsVisible = _viewMode is "week" or "workweek";
        DayViewHost.IsVisible = _viewMode == "day";
        AgendaViewHost.IsVisible = _viewMode == "agenda";

        switch (_viewMode)
        {
            case "month":
                PeriodTitleText.Text = _selectedDay.ToString("MMMM yyyy", CultureInfo.InvariantCulture);
                RenderMonthView();
                break;
            case "week":
            case "workweek":
                var ws = GetWeekStart(_selectedDay);
                int days = _viewMode == "workweek" ? 5 : 7;
                PeriodTitleText.Text = $"{ws:MMM d} – {ws.AddDays(days - 1):MMM d, yyyy}";
                RenderWeekView(ws, days);
                if (!_didAutoScrollTimeline)
                {
                    _didAutoScrollTimeline = true;
                    Dispatcher.UIThread.Post(() => WeekScroll.Offset = new Vector(0, 7.5 * HourHeight));
                }
                break;
            case "day":
                PeriodTitleText.Text = _selectedDay.ToString("dddd, MMM d, yyyy", CultureInfo.InvariantCulture);
                RenderDayView();
                if (!_didAutoScrollTimeline)
                {
                    _didAutoScrollTimeline = true;
                    Dispatcher.UIThread.Post(() => DayScroll.Offset = new Vector(0, 7.5 * HourHeight));
                }
                break;
            default:
                PeriodTitleText.Text = !string.IsNullOrEmpty(q)
                    ? $"Search: '{q}'"
                    : (_selectedDay.Date == DateTime.Today ? "Next 30 Days" : $"30 Days from {_selectedDay:MMM d, yyyy}");
                RenderAgendaView();
                break;
        }
    }

    // ── Sidebar: Mini Month, Connected Accounts, Tasks ────────────────────────

    private void RenderMiniMonth()
    {
        MiniMonthLabel.Text = _miniMonth.ToString("MMM yyyy", CultureInfo.InvariantCulture);
        MiniMonthGrid.Children.Clear();
        var first = new DateTime(_miniMonth.Year, _miniMonth.Month, 1);
        int offset = ((int)first.DayOfWeek + 6) % 7;
        var start = first.AddDays(-offset);
        bool isLcars = _skin.IsLcars();
        var lp = LcarsPalette.ForSkin(_skin);

        var dotColorsByDay = new Dictionary<DateTime, List<string>>();
        foreach (var ev in _miniMonthEvents)
        {
            var cur = ev.Start.Date;
            var end = ev.End.Date;
            for (int guard = 0; cur <= end && guard < 31; cur = cur.AddDays(1), guard++)
            {
                if (!dotColorsByDay.TryGetValue(cur, out var list))
                {
                    list = [];
                    dotColorsByDay[cur] = list;
                }
                if (list.Count < 3 && !list.Contains(ev.Color, StringComparer.OrdinalIgnoreCase))
                    list.Add(ev.Color);
            }
        }

        for (int i = 0; i < 42; i++)
        {
            var d = start.AddDays(i);
            bool inMonth = d.Month == _miniMonth.Month;
            bool isToday = d.Date == DateTime.Today;
            bool isSel = d.Date == _selectedDay.Date;

            var inner = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Spacing = 1 };
            inner.Children.Add(new TextBlock
            {
                Text = d.Day.ToString(),
                FontSize = 10,
                FontWeight = (isToday || isSel) ? FontWeight.Bold : FontWeight.Normal,
                HorizontalAlignment = HorizontalAlignment.Center,
                Foreground = new SolidColorBrush(isToday
                    ? (isLcars ? lp.Primary : Color.Parse("#7DD3FC"))
                    : (inMonth ? Colors.White : Color.Parse("#55667A")))
            });

            if (dotColorsByDay.TryGetValue(d.Date, out var colors) && colors.Count > 0)
            {
                var dots = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, HorizontalAlignment = HorizontalAlignment.Center };
                foreach (var hex in colors)
                    dots.Children.Add(new Ellipse { Width = 3.5, Height = 3.5, Fill = new SolidColorBrush(ParseColor(hex, "#38BDF8")) });
                inner.Children.Add(dots);
            }
            else
            {
                inner.Children.Add(new Border { Height = 3.5 });
            }

            var btn = new Button
            {
                Content = inner,
                Padding = new Thickness(0, 2.5),
                Margin = new Thickness(0.5),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                CornerRadius = new CornerRadius(7),
                BorderThickness = new Thickness(isToday && !isSel ? 1 : 0),
                BorderBrush = new SolidColorBrush(isLcars ? lp.Primary : Color.Parse("#5538BDF8")),
                Background = new SolidColorBrush(isSel
                    ? (isLcars ? Color.FromArgb(85, lp.Primary.R, lp.Primary.G, lp.Primary.B) : Color.Parse("#4400E5FF"))
                    : Colors.Transparent)
            };
            btn.Click += async (_, _) =>
            {
                _selectedDay = d;
                _miniMonth = new DateTime(d.Year, d.Month, 1);
                await RefreshAsync();
            };
            MiniMonthGrid.Children.Add(btn);
        }
    }

    private void RenderAccountsSidebar()
    {
        AccountsListPanel.Children.Clear();
        for (int idx = 0; idx < _accounts.Count; idx++)
        {
            var a = _accounts[idx];
            var color = ParseColor(a.Color, "#38BDF8");
            var isCloud = LinuxCalendarService.IsCloudAccountType(a.AccountType);
            var badgeText = a.AccountType switch
            {
                "Google" => "G",
                "MicrosoftPersonal" or "MicrosoftWork" => "MS",
                "Yahoo" => "Y!",
                "CalDAV" => "DAV",
                "ICS" => "ICS",
                _ => "LOC"
            };
            var syncStatus = _calendar.GetAccountSyncStatus(a.Id);
            var isErr = syncStatus.Contains("HTTP", StringComparison.OrdinalIgnoreCase)
                        || syncStatus.Contains("fail", StringComparison.OrdinalIgnoreCase)
                        || syncStatus.Contains("reconnect", StringComparison.OrdinalIgnoreCase)
                        || syncStatus.Contains("error", StringComparison.OrdinalIgnoreCase);

            var stack = new StackPanel { Spacing = 6 };
            var topRow = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 8 };

            var iconCircle = new Border
            {
                Width = 28,
                Height = 28,
                CornerRadius = new CornerRadius(14),
                Background = new SolidColorBrush(color),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock { Text = badgeText, FontSize = badgeText.Length > 2 ? 8.5 : 10, FontWeight = FontWeight.Bold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
            };
            Grid.SetColumn(iconCircle, 0); topRow.Children.Add(iconCircle);

            if (string.Equals(_editingAccountId, a.Id, StringComparison.OrdinalIgnoreCase))
            {
                var editGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"), ColumnSpacing = 3 };
                var tb = new TextBox { Text = a.CustomName, FontSize = 11, Padding = new Thickness(6, 2), CornerRadius = new CornerRadius(6) };
                var saveBtn = new Button { Content = "✓", Padding = new Thickness(6, 2), FontSize = 11, CornerRadius = new CornerRadius(6), Background = new SolidColorBrush(Color.Parse("#3310B981")), Foreground = Brushes.White };
                saveBtn.Click += async (_, _) =>
                {
                    _editingAccountId = null;
                    await _calendar.UpdateAccountCustomNameAsync(a.Id, tb.Text ?? "");
                };
                var cancelBtn = new Button { Content = "×", Padding = new Thickness(5, 2), FontSize = 11, CornerRadius = new CornerRadius(6), Background = Brushes.Transparent, Foreground = new SolidColorBrush(Color.Parse("#9FB3C8")) };
                cancelBtn.Click += (_, _) => { _editingAccountId = null; RenderAccountsSidebar(); };
                Grid.SetColumn(tb, 0); Grid.SetColumn(saveBtn, 1); Grid.SetColumn(cancelBtn, 2);
                editGrid.Children.Add(tb); editGrid.Children.Add(saveBtn); editGrid.Children.Add(cancelBtn);
                Grid.SetColumn(editGrid, 1); Grid.SetColumnSpan(editGrid, 2);
                topRow.Children.Add(editGrid);
            }
            else
            {
                var info = new StackPanel { Spacing = 0.5, VerticalAlignment = VerticalAlignment.Center };
                info.Children.Add(new TextBlock
                {
                    Text = LinuxCalendarService.DisplayNameForAccount(a),
                    FontSize = 12,
                    FontWeight = FontWeight.SemiBold,
                    Foreground = Brushes.White,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
                info.Children.Add(new TextBlock
                {
                    Text = !string.IsNullOrWhiteSpace(syncStatus)
                        ? syncStatus
                        : (a.AccountType == "Local" ? "Local calendar" : a.Email),
                    FontSize = 9.5,
                    Foreground = new SolidColorBrush(isErr ? Color.Parse("#FCA5A5") : Color.Parse("#8FA5BC")),
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
                Grid.SetColumn(info, 1); topRow.Children.Add(info);

                var cb = new CheckBox { IsChecked = a.IsActive, MinWidth = 0, Padding = new Thickness(0), VerticalAlignment = VerticalAlignment.Center };
                cb.IsCheckedChanged += async (_, _) => await _calendar.ToggleAccountActiveAsync(a.Id);
                Grid.SetColumn(cb, 2); topRow.Children.Add(cb);
            }
            stack.Children.Add(topRow);

            // Compact bottom controls row: color swatches + reorder/edit/reconnect/delete
            var ctrlRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 4 };
            var dots = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
            foreach (var hex in ColorPalette.Take(6))
            {
                bool activeDot = string.Equals(a.Color, hex, StringComparison.OrdinalIgnoreCase);
                var swatch = new Button
                {
                    Width = 12,
                    Height = 12,
                    Padding = new Thickness(0),
                    CornerRadius = new CornerRadius(6),
                    Background = new SolidColorBrush(ParseColor(hex, "#38BDF8")),
                    BorderBrush = activeDot ? Brushes.White : Brushes.Transparent,
                    BorderThickness = new Thickness(activeDot ? 1.5 : 0)
                };
                swatch.Click += async (_, _) => await _calendar.UpdateAccountColorAsync(a.Id, hex);
                dots.Children.Add(swatch);
            }
            Grid.SetColumn(dots, 0); ctrlRow.Children.Add(dots);

            var tools = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
            if (idx > 0)
            {
                var up = MakeTinyIconBtn("↑", "Move up");
                up.Click += async (_, _) => await _calendar.MoveAccountOrderAsync(a.Id, -1);
                tools.Children.Add(up);
            }
            if (idx < _accounts.Count - 1)
            {
                var dn = MakeTinyIconBtn("↓", "Move down");
                dn.Click += async (_, _) => await _calendar.MoveAccountOrderAsync(a.Id, 1);
                tools.Children.Add(dn);
            }
            var edit = MakeTinyIconBtn("✎", "Rename");
            edit.Click += (_, _) => { _editingAccountId = a.Id; RenderAccountsSidebar(); };
            tools.Children.Add(edit);

            if (isCloud)
            {
                var reconn = MakeTinyIconBtn("↻", "Reconnect account");
                reconn.Click += async (_, _) =>
                {
                    if (a.AccountType.Equals("Google", StringComparison.OrdinalIgnoreCase))
                        await StartGoogleConnectAsync();
                    else if (a.AccountType.StartsWith("Microsoft", StringComparison.OrdinalIgnoreCase))
                        await StartMicrosoftConnectAsync();
                    else
                        OnOpenNewCalendarYahooReconnect(a);
                };
                tools.Children.Add(reconn);
            }

            if (a.Id != LinuxCalendarService.DefaultAccountId || isCloud)
            {
                bool armed = string.Equals(_armedDisconnectAccountId, a.Id, StringComparison.OrdinalIgnoreCase);
                var del = MakeTinyIconBtn(armed ? "Confirm?" : "×", armed ? "Click again to disconnect" : "Disconnect");
                if (armed) del.Foreground = new SolidColorBrush(Color.Parse("#FCA5A5"));
                del.Click += async (_, _) =>
                {
                    if (!string.Equals(_armedDisconnectAccountId, a.Id, StringComparison.OrdinalIgnoreCase))
                    {
                        _armedDisconnectAccountId = a.Id;
                        RenderAccountsSidebar();
                        return;
                    }
                    _armedDisconnectAccountId = null;
                    await _calendar.DeleteAccountAsync(a.Id);
                    ShowToast($"Disconnected {LinuxCalendarService.DisplayNameForAccount(a)}");
                };
                tools.Children.Add(del);
            }

            Grid.SetColumn(tools, 1); ctrlRow.Children.Add(tools);
            stack.Children.Add(ctrlRow);

            AccountsListPanel.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(11),
                Padding = new Thickness(9, 7),
                Background = new SolidColorBrush(Color.Parse("#10FFFFFF")),
                BorderBrush = new SolidColorBrush(isErr ? Color.Parse("#66EF4444") : Color.Parse("#1EFFFFFF")),
                BorderThickness = new Thickness(1),
                Child = stack
            });
        }
    }

    private static Button MakeTinyIconBtn(string text, string tip)
    {
        var b = new Button
        {
            Content = text,
            FontSize = 9.5,
            Padding = new Thickness(4, 1),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Foreground = new SolidColorBrush(Color.Parse("#8FA5BC"))
        };
        ToolTip.SetTip(b, tip);
        return b;
    }

    private void RenderTodosSidebar()
    {
        TodosListPanel.Children.Clear();
        var openCount = _todos.Count(t => !t.IsCompleted);
        TodosCountText.Text = openCount > 0 ? $"{openCount} open" : "";

        if (_todos.Count == 0)
        {
            TodosListPanel.Children.Add(new TextBlock { Text = "No tasks yet.", FontSize = 11, Foreground = new SolidColorBrush(Color.Parse("#7F95AD")) });
            return;
        }

        foreach (var t in _todos.Take(100))
        {
            var color = ParseColor(t.Color, "#34D399");
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 7 };

            var checkBtn = new Button
            {
                Width = 18,
                Height = 18,
                Padding = new Thickness(0),
                CornerRadius = new CornerRadius(9),
                Background = t.IsCompleted ? new SolidColorBrush(color) : Brushes.Transparent,
                BorderBrush = new SolidColorBrush(color),
                BorderThickness = new Thickness(1.6),
                Content = t.IsCompleted ? "✓" : "",
                FontSize = 10,
                Foreground = Brushes.White,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            checkBtn.Click += async (_, _) => await _calendar.ToggleTodoCompletedAsync(t.Id);
            Grid.SetColumn(checkBtn, 0); row.Children.Add(checkBtn);

            var info = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center };
            var titleTb = new TextBlock
            {
                Text = t.Title,
                FontSize = 11.5,
                Foreground = new SolidColorBrush(t.IsCompleted ? Color.Parse("#6E8299") : Colors.White),
                TextDecorations = t.IsCompleted ? TextDecorations.Strikethrough : null,
                TextWrapping = TextWrapping.Wrap,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxLines = 2
            };
            ToolTip.SetTip(titleTb, t.Title);

            if (string.Equals(t.Importance, "high", StringComparison.OrdinalIgnoreCase) && !t.IsCompleted)
            {
                var titleRow = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 4 };
                var star = new TextBlock { Text = "★", FontSize = 10, Foreground = new SolidColorBrush(Color.Parse("#FBBF24")), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 1, 0, 0) };
                Grid.SetColumn(star, 0); titleRow.Children.Add(star);
                Grid.SetColumn(titleTb, 1); titleRow.Children.Add(titleTb);
                info.Children.Add(titleRow);
            }
            else
            {
                info.Children.Add(titleTb);
            }

            if (t.DueDate.HasValue && !t.IsCompleted)
            {
                bool overdue = t.DueDate.Value.Date < DateTime.Today;
                bool isToday = t.DueDate.Value.Date == DateTime.Today;
                info.Children.Add(new TextBlock
                {
                    Text = overdue ? $"Overdue · {t.DueDate.Value:MMM d}" : (isToday ? "Due today" : $"Due {t.DueDate.Value:ddd, MMM d}"),
                    FontSize = 9.5,
                    FontWeight = (overdue || isToday) ? FontWeight.SemiBold : FontWeight.Normal,
                    Foreground = new SolidColorBrush(overdue ? Color.Parse("#FCA5A5") : (isToday ? Color.Parse("#7DD3FC") : Color.Parse("#7F95AD")))
                });
            }
            Grid.SetColumn(info, 1); row.Children.Add(info);

            var del = new Button { Content = "×", Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(3, 0), Foreground = new SolidColorBrush(Color.Parse("#64748B")), VerticalAlignment = VerticalAlignment.Center };
            del.Click += async (_, _) => await _calendar.DeleteTodoAsync(t.Id);
            Grid.SetColumn(del, 2); row.Children.Add(del);

            TodosListPanel.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(7, 5),
                Background = new SolidColorBrush(Color.Parse("#0DFFFFFF")),
                ClipToBounds = true,
                Child = row
            });
        }
    }

    // ── View 1: Month Grid (WinUI Today Glow + To-Do Badges + Double-Click) ───

    private void RenderMonthView()
    {
        MonthGrid.Children.Clear();
        var first = new DateTime(_selectedDay.Year, _selectedDay.Month, 1);
        int offset = ((int)first.DayOfWeek + 6) % 7;
        var gridStart = first.AddDays(-offset);
        bool isLcars = _skin.IsLcars();
        var lp = LcarsPalette.ForSkin(_skin);

        for (int i = 0; i < 42; i++)
        {
            var day = gridStart.AddDays(i);
            bool inMonth = day.Month == _selectedDay.Month;
            bool isToday = day.Date == DateTime.Today;
            bool isSel = day.Date == _selectedDay.Date;
            var dayEvents = _events.Where(e => e.Start.Date <= day.Date && e.End.Date >= day.Date).ToList();
            var dayTodos = _todos.Where(t => !t.IsCompleted && t.DueDate?.Date == day.Date).ToList();

            var cellStack = new StackPanel { Spacing = 2.5 };
            var numRow = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
            var badge = new Border
            {
                Width = 22,
                Height = 22,
                CornerRadius = new CornerRadius(11),
                Background = isToday
                    ? new SolidColorBrush(isLcars ? lp.Primary : Color.Parse("#FF00B4D8"))
                    : Brushes.Transparent,
                Child = new TextBlock
                {
                    Text = day.Day.ToString(),
                    FontSize = 11,
                    FontWeight = (isToday || isSel) ? FontWeight.Bold : FontWeight.Medium,
                    Foreground = isToday
                        ? Brushes.Black
                        : new SolidColorBrush(inMonth ? Colors.White : Color.Parse("#55667A")),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            Grid.SetColumn(badge, 0); numRow.Children.Add(badge);

            if (dayTodos.Count > 0)
            {
                var todoBadge = new Border
                {
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(4, 1),
                    Background = new SolidColorBrush(Color.Parse("#2634D399")),
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = new TextBlock { Text = $"✓{dayTodos.Count}", FontSize = 8.5, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(Color.Parse("#6EE7B7")) }
                };
                Grid.SetColumn(todoBadge, 2); numRow.Children.Add(todoBadge);
            }
            cellStack.Children.Add(numRow);

            foreach (var ev in dayEvents.Take(3))
            {
                var c = ParseColor(ev.Color, "#38BDF8");
                var pill = new Button
                {
                    Padding = new Thickness(5, 1.5),
                    CornerRadius = new CornerRadius(5),
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    HorizontalContentAlignment = HorizontalAlignment.Left,
                    Background = new SolidColorBrush(Color.FromArgb(62, c.R, c.G, c.B)),
                    BorderBrush = new SolidColorBrush(Color.FromArgb(140, c.R, c.G, c.B)),
                    BorderThickness = new Thickness(2.5, 0, 0, 0),
                    Content = new TextBlock
                    {
                        Text = ev.IsAllDay ? ev.Title : $"{ev.Start:HH:mm} {ev.Title}",
                        FontSize = 9.5,
                        Foreground = Brushes.White,
                        TextTrimming = TextTrimming.CharacterEllipsis
                    }
                };
                pill.Click += (_, e) => { OpenEventInspector(ev); e.Handled = true; };
                cellStack.Children.Add(pill);
            }

            if (dayEvents.Count > 3)
            {
                var more = new Button
                {
                    Content = $"+{dayEvents.Count - 3} more",
                    FontSize = 9.5,
                    Padding = new Thickness(3, 0),
                    Background = Brushes.Transparent,
                    BorderThickness = new Thickness(0),
                    Foreground = new SolidColorBrush(isLcars ? lp.Accent : Color.Parse("#7DD3FC")),
                    HorizontalAlignment = HorizontalAlignment.Left
                };
                more.Click += async (_, e) =>
                {
                    e.Handled = true;
                    _selectedDay = day;
                    _viewMode = "day";
                    RenderViewModeTabs();
                    await RefreshAsync();
                };
                cellStack.Children.Add(more);
            }

            var cell = new Border
            {
                Margin = new Thickness(1.5),
                Padding = new Thickness(5, 4),
                CornerRadius = new CornerRadius(isLcars ? 4 : 9),
                Background = new SolidColorBrush(isToday
                    ? (isLcars ? Color.FromArgb(30, lp.Primary.R, lp.Primary.G, lp.Primary.B) : Color.Parse("#1D00B4D8"))
                    : (isSel ? Color.Parse("#1A00E5FF") : (inMonth ? Color.Parse("#0BFFFFFF") : Color.Parse("#05FFFFFF")))),
                BorderBrush = new SolidColorBrush(isToday
                    ? (isLcars ? lp.Primary : Color.Parse("#6600E5FF"))
                    : (isSel ? Color.Parse("#4400E5FF") : Color.Parse("#14FFFFFF"))),
                BorderThickness = new Thickness(isToday || isSel ? 1.2 : 0.8),
                Child = cellStack
            };
            cell.PointerPressed += async (_, e) =>
            {
                if (e.ClickCount >= 2)
                {
                    _selectedDay = day;
                    OpenEventEditor(null, day);
                }
                else
                {
                    _selectedDay = day;
                    await RefreshAsync();
                }
            };
            MonthGrid.Children.Add(cell);
        }
    }

    // ── View 2: Week / Work Week View ─────────────────────────────────────────

    private void RenderWeekView(DateTime weekStart, int dayCount)
    {
        WeekHeaderGrid.Children.Clear();
        WeekHeaderGrid.ColumnDefinitions.Clear();
        WeekAllDayGrid.Children.Clear();
        WeekAllDayGrid.ColumnDefinitions.Clear();
        WeekTimeGrid.Children.Clear();
        WeekTimeGrid.ColumnDefinitions.Clear();

        WeekTimeGrid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(54)));
        var ruler = BuildHourRuler();
        Grid.SetColumn(ruler, 0);
        WeekTimeGrid.Children.Add(ruler);

        for (int d = 0; d < dayCount; d++)
        {
            var day = weekStart.AddDays(d);
            bool isToday = day.Date == DateTime.Today;

            WeekHeaderGrid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            var hdr = new Border
            {
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(4, 4),
                Margin = new Thickness(2, 0),
                Background = isToday ? new SolidColorBrush(Color.Parse("#2200E5FF")) : Brushes.Transparent,
                Child = new TextBlock
                {
                    Text = day.ToString("ddd d", CultureInfo.InvariantCulture),
                    FontSize = 11.5,
                    FontWeight = isToday ? FontWeight.Bold : FontWeight.Medium,
                    Foreground = new SolidColorBrush(isToday ? Color.Parse("#7DD3FC") : Colors.White),
                    HorizontalAlignment = HorizontalAlignment.Center
                }
            };
            Grid.SetColumn(hdr, d);
            WeekHeaderGrid.Children.Add(hdr);

            WeekAllDayGrid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            var adStack = new StackPanel { Spacing = 2, Margin = new Thickness(2, 0) };
            foreach (var ev in _events.Where(e => e.IsAllDay && e.Start.Date <= day.Date && e.End.Date >= day.Date))
            {
                var c = ParseColor(ev.Color, "#38BDF8");
                var pill = new Button
                {
                    Content = ev.Title,
                    FontSize = 9.5,
                    Padding = new Thickness(5, 1.5),
                    CornerRadius = new CornerRadius(4),
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    Background = new SolidColorBrush(Color.FromArgb(95, c.R, c.G, c.B)),
                    Foreground = Brushes.White
                };
                pill.Click += (_, _) => OpenEventInspector(ev);
                adStack.Children.Add(pill);
            }
            Grid.SetColumn(adStack, d);
            WeekAllDayGrid.Children.Add(adStack);

            WeekTimeGrid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            var colCanvas = BuildDayTimelineCanvas(day, _events.Where(e => !e.IsAllDay && e.Start.Date <= day.Date && e.End.Date >= day.Date).ToList());
            Grid.SetColumn(colCanvas, d + 1);
            WeekTimeGrid.Children.Add(colCanvas);
        }
    }

    // ── View 3: Day View ──────────────────────────────────────────────────────

    private void RenderDayView()
    {
        DayAllDayPanel.Children.Clear();
        DayTimeGrid.Children.Clear();
        DayTimeGrid.ColumnDefinitions.Clear();
        DaySideEventsPanel.Children.Clear();

        DayTimeGrid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(54)));
        DayTimeGrid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));

        var ruler = BuildHourRuler();
        Grid.SetColumn(ruler, 0); DayTimeGrid.Children.Add(ruler);

        foreach (var ev in _events.Where(e => e.IsAllDay))
        {
            var c = ParseColor(ev.Color, "#38BDF8");
            var pill = new Button { Content = ev.Title, FontSize = 10.5, Padding = new Thickness(8, 2.5), CornerRadius = new CornerRadius(6), Background = new SolidColorBrush(Color.FromArgb(100, c.R, c.G, c.B)), Foreground = Brushes.White };
            pill.Click += (_, _) => OpenEventInspector(ev);
            DayAllDayPanel.Children.Add(pill);
        }

        var canvas = BuildDayTimelineCanvas(_selectedDay, _events.Where(e => !e.IsAllDay).ToList());
        Grid.SetColumn(canvas, 1); DayTimeGrid.Children.Add(canvas);

        DaySideTitle.Text = _selectedDay.Date == DateTime.Today ? "Today" : _selectedDay.ToString("dddd, MMM d", CultureInfo.InvariantCulture);
        DaySideCount.Text = $"{_events.Count} event{(_events.Count == 1 ? "" : "s")}";
        if (_events.Count == 0)
        {
            DaySideEventsPanel.Children.Add(new TextBlock { Text = "No events scheduled for this day.", FontSize = 12, Foreground = new SolidColorBrush(Color.Parse("#8FA5BC")) });
        }
        else
        {
            foreach (var ev in _events)
                DaySideEventsPanel.Children.Add(BuildEventSummaryCard(ev));
        }
    }

    private StackPanel BuildHourRuler()
    {
        var sp = new StackPanel();
        for (int h = StartHour; h <= EndHour; h++)
        {
            sp.Children.Add(new Border
            {
                Height = HourHeight,
                Child = new TextBlock
                {
                    Text = $"{h:00}:00",
                    FontSize = 10,
                    Foreground = new SolidColorBrush(Color.Parse("#6F859E")),
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(0, -6, 8, 0)
                }
            });
        }
        return sp;
    }

    private Grid BuildDayTimelineCanvas(DateTime day, List<LocalCalendarEvent> timedEvents)
    {
        int totalHours = EndHour - StartHour + 1;
        double totalH = totalHours * HourHeight;
        var root = new Grid { Height = totalH, Margin = new Thickness(1, 0), ClipToBounds = true };

        var gridLines = new StackPanel();
        for (int h = StartHour; h <= EndHour; h++)
        {
            int capturedHour = h;
            var slot = new Border
            {
                Height = HourHeight,
                Background = Brushes.Transparent,
                BorderBrush = new SolidColorBrush(Color.Parse("#14FFFFFF")),
                BorderThickness = new Thickness(0, 1, 0, 0)
            };
            slot.PointerPressed += (_, e) =>
            {
                if (e.GetCurrentPoint(slot).Properties.IsLeftButtonPressed)
                    OpenEventEditor(null, day.Date.AddHours(capturedHour), useHour: true);
            };
            gridLines.Children.Add(slot);
        }
        root.Children.Add(gridLines);

        var overlay = new Canvas { Height = totalH, ClipToBounds = true };
        Border? nowLine = null;
        if (day.Date == DateTime.Today)
        {
            double nowH = DateTime.Now.Hour + DateTime.Now.Minute / 60.0 - StartHour;
            if (nowH >= 0 && nowH <= totalHours)
            {
                nowLine = new Border { Height = 2, Background = new SolidColorBrush(Color.Parse("#FF453A")) };
                Canvas.SetTop(nowLine, nowH * HourHeight);
                overlay.Children.Add(nowLine);
                var dot = new Ellipse { Width = 7, Height = 7, Fill = new SolidColorBrush(Color.Parse("#FF453A")) };
                Canvas.SetLeft(dot, 0);
                Canvas.SetTop(dot, nowH * HourHeight - 2.5);
                overlay.Children.Add(dot);
            }
        }

        // Clamp multi-day timed events & pack overlapping columns
        var segments = new List<(LocalCalendarEvent Event, double StartH, double EndH)>();
        foreach (var ev in timedEvents)
        {
            var clampedStart = ev.Start.Date < day.Date ? day.Date : ev.Start;
            var clampedEnd = ev.End.Date > day.Date ? day.Date.AddDays(1) : ev.End;
            double sH = Math.Clamp(clampedStart.Hour + clampedStart.Minute / 60.0 - StartHour, 0, totalHours - 0.15);
            double eH = ev.End.Date > day.Date
                ? totalHours
                : Math.Clamp(clampedEnd.Hour + clampedEnd.Minute / 60.0 - StartHour, sH + 0.45, totalHours);
            segments.Add((ev, sH, eH));
        }

        var placed = new List<(Border Block, int Col, int TotalCols)>();
        var cluster = new List<(LocalCalendarEvent Event, double StartH, double EndH, int Col)>();
        double clusterMaxEnd = -1;

        void FlushCluster()
        {
            if (cluster.Count == 0) return;
            int totalCols = cluster.Max(x => x.Col) + 1;
            foreach (var item in cluster)
            {
                var c = ParseColor(item.Event.Color, "#38BDF8");
                double top = item.StartH * HourHeight;
                double height = Math.Max(22, (item.EndH - item.StartH) * HourHeight - 2);
                var block = new Border
                {
                    Height = height,
                    CornerRadius = new CornerRadius(7),
                    Padding = new Thickness(6, 3),
                    Background = new SolidColorBrush(Color.FromArgb(88, c.R, c.G, c.B)),
                    BorderBrush = new SolidColorBrush(c),
                    BorderThickness = new Thickness(3, 0, 0, 0),
                    ClipToBounds = true,
                    Child = new StackPanel
                    {
                        Children =
                        {
                            new TextBlock { Text = item.Event.Title, FontSize = 10.5, FontWeight = FontWeight.Bold, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis },
                            new TextBlock { Text = $"{item.Event.Start:HH:mm}–{item.Event.End:HH:mm}", FontSize = 9, Foreground = new SolidColorBrush(Color.Parse("#D8E8F8")) }
                        }
                    }
                };
                block.PointerPressed += (_, e) => { OpenEventInspector(item.Event); e.Handled = true; };
                Canvas.SetTop(block, top);
                overlay.Children.Add(block);
                placed.Add((block, item.Col, totalCols));
            }
            cluster.Clear();
            clusterMaxEnd = -1;
        }

        foreach (var seg in segments.OrderBy(s => s.StartH).ThenByDescending(s => s.EndH))
        {
            if (cluster.Count > 0 && seg.StartH >= clusterMaxEnd - 0.001)
                FlushCluster();
            var usedCols = cluster.Where(x => x.EndH > seg.StartH + 0.001).Select(x => x.Col).ToHashSet();
            int col = 0;
            while (usedCols.Contains(col)) col++;
            cluster.Add((seg.Event, seg.StartH, seg.EndH, col));
            if (seg.EndH > clusterMaxEnd) clusterMaxEnd = seg.EndH;
        }
        FlushCluster();

        void Relayout(double availWidth)
        {
            if (availWidth <= 4) return;
            if (nowLine != null) nowLine.Width = availWidth;
            double usable = Math.Max(12, availWidth - 6);
            foreach (var (block, col, totalCols) in placed)
            {
                double colW = usable / Math.Max(1, totalCols);
                block.Width = Math.Max(16, colW - 2);
                Canvas.SetLeft(block, 3 + col * colW);
            }
        }

        overlay.SizeChanged += (_, e) => Relayout(e.NewSize.Width);
        root.Children.Add(overlay);
        return root;
    }

    // ── View 4: Full-Width Agenda View (Events + Due Tasks) ───────────────────

    private void RenderAgendaView()
    {
        AgendaListPanel.Children.Clear();
        var end = _selectedDay.Date.AddDays(30);
        var todosInRange = _todos.Where(t => !t.IsCompleted && t.DueDate.HasValue && t.DueDate.Value.Date >= _selectedDay.Date && t.DueDate.Value.Date <= end).ToList();

        var dates = _events.Select(e => e.Start.Date)
            .Concat(todosInRange.Select(t => t.DueDate!.Value.Date))
            .Distinct()
            .OrderBy(d => d)
            .ToList();

        if (dates.Count == 0)
        {
            AgendaListPanel.Children.Add(new TextBlock
            {
                Text = "No upcoming events or due tasks in the next 30 days.",
                FontSize = 13.5,
                Foreground = new SolidColorBrush(Color.Parse("#8FA5BC")),
                Margin = new Thickness(8, 24)
            });
            return;
        }

        foreach (var day in dates)
        {
            string label = day == DateTime.Today ? "Today"
                : day == DateTime.Today.AddDays(1) ? "Tomorrow"
                : day.ToString("dddd, MMMM d", CultureInfo.InvariantCulture);

            AgendaListPanel.Children.Add(new TextBlock
            {
                Text = label,
                FontSize = 13,
                FontWeight = FontWeight.Bold,
                Foreground = new SolidColorBrush(day == DateTime.Today ? Color.Parse("#7DD3FC") : Color.Parse("#C8D8EA")),
                Margin = new Thickness(4, 10, 0, 2)
            });

            foreach (var ev in _events.Where(e => e.Start.Date == day).OrderBy(e => e.IsAllDay ? 0 : 1).ThenBy(e => e.Start))
                AgendaListPanel.Children.Add(BuildEventSummaryCard(ev));

            foreach (var td in todosInRange.Where(t => t.DueDate!.Value.Date == day))
            {
                var c = ParseColor(td.Color, "#34D399");
                var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 10 };
                var cb = new Button
                {
                    Width = 20,
                    Height = 20,
                    Padding = new Thickness(0),
                    CornerRadius = new CornerRadius(10),
                    BorderBrush = new SolidColorBrush(c),
                    BorderThickness = new Thickness(1.6),
                    Background = Brushes.Transparent,
                    VerticalAlignment = VerticalAlignment.Center
                };
                cb.Click += async (_, _) => await _calendar.ToggleTodoCompletedAsync(td.Id);
                Grid.SetColumn(cb, 0); row.Children.Add(cb);
                var sp = new StackPanel { Spacing = 1 };
                sp.Children.Add(new TextBlock { Text = td.Title, FontSize = 13, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White });
                sp.Children.Add(new TextBlock { Text = "Task due", FontSize = 10.5, Foreground = new SolidColorBrush(Color.Parse("#6EE7B7")) });
                Grid.SetColumn(sp, 1); row.Children.Add(sp);
                AgendaListPanel.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(12),
                    Padding = new Thickness(12, 9),
                    Background = new SolidColorBrush(Color.Parse("#120E2A22")),
                    BorderBrush = new SolidColorBrush(Color.FromArgb(80, c.R, c.G, c.B)),
                    BorderThickness = new Thickness(1),
                    Child = row
                });
            }
        }
    }

    private Border BuildEventSummaryCard(LocalCalendarEvent ev)
    {
        var c = ParseColor(ev.Color, "#38BDF8");
        var timeStr = ev.IsAllDay ? "All day" : $"{ev.Start:HH:mm} – {ev.End:HH:mm}";
        var acc = _accounts.FirstOrDefault(a => string.Equals(a.Id, ev.AccountId, StringComparison.OrdinalIgnoreCase));
        var meetingUrl = LinuxCalendarService.ExtractMeetingUrl(ev.Location, ev.Description);

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 12 };
        var bar = new Border { Width = 4, CornerRadius = new CornerRadius(2), Background = new SolidColorBrush(c) };
        Grid.SetColumn(bar, 0); grid.Children.Add(bar);

        var info = new StackPanel { Spacing = 2 };
        info.Children.Add(new TextBlock { Text = ev.Title, FontSize = 13.5, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap });
        var sub = string.IsNullOrWhiteSpace(ev.Location) ? timeStr : $"{timeStr}  ·  {ev.Location}";
        if (acc != null) sub += $"  ·  {LinuxCalendarService.DisplayNameForAccount(acc)}";
        info.Children.Add(new TextBlock { Text = sub, FontSize = 11.2, Foreground = new SolidColorBrush(Color.Parse("#9FB3C8")), TextTrimming = TextTrimming.CharacterEllipsis });
        if (!string.IsNullOrWhiteSpace(ev.Description))
            info.Children.Add(new TextBlock { Text = ev.Description, FontSize = 11, Foreground = new SolidColorBrush(Color.Parse("#7F95AD")), MaxLines = 2, TextWrapping = TextWrapping.Wrap });
        Grid.SetColumn(info, 1); grid.Children.Add(info);

        var right = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, VerticalAlignment = VerticalAlignment.Center };
        if (!string.IsNullOrWhiteSpace(meetingUrl))
        {
            var joinBtn = new Button { Content = "Join ↗", CornerRadius = new CornerRadius(8), Padding = new Thickness(9, 4), Background = new SolidColorBrush(Color.Parse("#2E10B981")), Foreground = new SolidColorBrush(Color.Parse("#A7F3D0")), FontSize = 11, FontWeight = FontWeight.Bold };
            joinBtn.Click += (_, _) => OpenUrlRequested?.Invoke(meetingUrl, ev.Title);
            right.Children.Add(joinBtn);
        }
        var viewBtn = new Button { Content = "Details", CornerRadius = new CornerRadius(8), Padding = new Thickness(9, 4), Background = new SolidColorBrush(Color.Parse("#1AFFFFFF")), Foreground = Brushes.White, FontSize = 11 };
        viewBtn.Click += (_, _) => OpenEventInspector(ev);
        right.Children.Add(viewBtn);
        Grid.SetColumn(right, 2); grid.Children.Add(right);

        var card = new Border
        {
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(12, 9),
            Background = new SolidColorBrush(Color.Parse("#12FFFFFF")),
            BorderBrush = new SolidColorBrush(Color.Parse("#1EFFFFFF")),
            BorderThickness = new Thickness(1),
            Child = grid
        };
        ScrollSafeTapHelper.Attach(card, () => OpenEventInspector(ev));
        return card;
    }

    // ── Event Inspector Modal ─────────────────────────────────────────────────

    private void OpenEventInspector(LocalCalendarEvent ev)
    {
        _inspectedEvent = ev;
        _inspectorDeleteArmed = false;
        InspectorDeleteBtn.Content = "Delete";
        InspectorDeleteBtn.Background = new SolidColorBrush(Color.Parse("#28FF453A"));

        var c = ParseColor(ev.Color, "#38BDF8");
        var acc = _accounts.FirstOrDefault(a => string.Equals(a.Id, ev.AccountId, StringComparison.OrdinalIgnoreCase));
        InspectorAccentBar.Background = new SolidColorBrush(c);
        InspectorAccountPill.Background = new SolidColorBrush(Color.FromArgb(48, c.R, c.G, c.B));
        InspectorAccountText.Foreground = new SolidColorBrush(c);
        InspectorAccountText.Text = acc != null ? $"{LinuxCalendarService.DisplayNameForAccount(acc)} · {acc.AccountType}" : "Calendar";
        InspectorTitleText.Text = ev.Title;
        InspectorTimeText.Text = ev.IsAllDay
            ? $"{ev.Start:dddd, MMMM d, yyyy} · All day"
            : $"{ev.Start:dddd, MMMM d, yyyy} · {ev.Start:HH:mm} – {ev.End:HH:mm}";

        InspectorLocationRow.IsVisible = !string.IsNullOrWhiteSpace(ev.Location);
        InspectorLocationText.Text = ev.Location;

        var meetingUrl = LinuxCalendarService.ExtractMeetingUrl(ev.Location, ev.Description);
        InspectorJoinBtn.IsVisible = !string.IsNullOrWhiteSpace(meetingUrl);
        InspectorJoinBtn.Tag = meetingUrl;

        InspectorDescScroll.IsVisible = !string.IsNullOrWhiteSpace(ev.Description);
        InspectorDescText.Text = ev.Description;

        EventInspectorModal.IsVisible = true;
    }

    private void OnCloseInspectorClick(object? sender, RoutedEventArgs e) => EventInspectorModal.IsVisible = false;
    private async void OnCopyInspectorLocationClick(object? sender, RoutedEventArgs e)
    {
        if (_inspectedEvent == null) return;
        await LinuxClipboardHelper.SetTextUtf8Async(TopLevel.GetTopLevel(this), _inspectedEvent.Location);
        ShowToast("Location copied");
    }
    private void OnJoinMeetingClick(object? sender, RoutedEventArgs e)
    {
        var url = InspectorJoinBtn.Tag?.ToString();
        if (!string.IsNullOrWhiteSpace(url))
            OpenUrlRequested?.Invoke(url, _inspectedEvent?.Title ?? "Meeting");
    }
    private void OnInspectorEditClick(object? sender, RoutedEventArgs e)
    {
        var ev = _inspectedEvent;
        EventInspectorModal.IsVisible = false;
        if (ev != null) OpenEventEditor(ev, ev.Start.Date);
    }
    private async void OnInspectorDeleteClick(object? sender, RoutedEventArgs e)
    {
        if (_inspectedEvent == null) return;
        if (!_inspectorDeleteArmed)
        {
            _inspectorDeleteArmed = true;
            InspectorDeleteBtn.Content = "Confirm?";
            InspectorDeleteBtn.Background = new SolidColorBrush(Color.Parse("#CCFF453A"));
            return;
        }
        _inspectorDeleteArmed = false;
        await _calendar.DeleteEventAsync(_inspectedEvent.Id);
        EventInspectorModal.IsVisible = false;
        ShowToast(_calendar.LastCloudNotice ?? "Event deleted");
    }

    // ── Event Editor Modal ────────────────────────────────────────────────────

    private sealed record AccountChoice(string Id, string Label) { public override string ToString() => Label; }

    private async void OpenEventEditor(LocalCalendarEvent? existing, DateTime date, bool useHour = false)
    {
        _editingEvent = existing;
        _deleteEventConfirmArmed = false;
        EventDeleteBtn.Content = "Delete";
        EventDeleteBtn.Background = new SolidColorBrush(Color.Parse("#28FF453A"));
        EventModalTitle.Text = existing == null ? "New Event" : "Edit Event";
        EventDeleteBtn.IsVisible = existing != null;

        EventTitleBox.Text = existing?.Title ?? "";
        EventDateBox.Text = (existing?.Start ?? date).ToString("yyyy-MM-dd");
        EventAllDayCheck.IsChecked = existing?.IsAllDay ?? false;
        EventTimeRow.IsVisible = EventAllDayCheck.IsChecked != true;

        var startDt = existing?.Start ?? (useHour ? date : date.Date.AddHours(9));
        var endDt = existing?.End ?? startDt.AddHours(1);
        EventStartBox.Text = startDt.ToString("HH:mm");
        EventEndBox.Text = endDt.ToString("HH:mm");
        EventLocationBox.Text = existing?.Location ?? "";
        EventDescBox.Text = existing?.Description ?? "";
        _editingColor = existing?.Color ?? "#38BDF8";

        var choices = _accounts.Select(a => new AccountChoice(a.Id, LinuxCalendarService.DisplayNameForAccount(a))).ToList();
        EventAccountCombo.ItemsSource = choices;
        EventAccountCombo.SelectedItem = choices.FirstOrDefault(c => c.Id == existing?.AccountId) ?? choices.FirstOrDefault();

        EventRecurrenceCombo.SelectedIndex = 0;
        EventReminderCombo.SelectedIndex = 0;
        if (existing != null)
        {
            var meta = await _calendar.GetEventMetaAsync(LinuxCalendarService.GetMasterEventId(existing));
            EventRecurrenceCombo.SelectedIndex = meta.RecurrenceRule.ToUpperInvariant() switch
            {
                "DAILY" => 1, "WEEKLY" => 2, "MONTHLY" => 3, "YEARLY" => 4, _ => 0
            };
            EventReminderCombo.SelectedIndex = meta.ReminderMinutes switch
            {
                0 => 1, 5 => 2, 15 => 3, 30 => 4, 60 => 5, _ => 0
            };
        }

        RenderColorSwatches(EventColorSwatches, _editingColor, hex => { _editingColor = hex; RenderColorSwatches(EventColorSwatches, _editingColor, null); });
        EventEditorModal.IsVisible = true;
        EventTitleBox.Focus();
    }

    private void RenderColorSwatches(WrapPanel panel, string selectedHex, Action<string>? onPick)
    {
        panel.Children.Clear();
        foreach (var hex in ColorPalette)
        {
            bool sel = string.Equals(selectedHex, hex, StringComparison.OrdinalIgnoreCase);
            var b = new Button
            {
                Width = 24,
                Height = 24,
                Margin = new Thickness(0, 0, 6, 6),
                CornerRadius = new CornerRadius(12),
                Background = new SolidColorBrush(ParseColor(hex, "#38BDF8")),
                BorderBrush = sel ? Brushes.White : Brushes.Transparent,
                BorderThickness = new Thickness(sel ? 2.5 : 0)
            };
            b.Click += (_, _) =>
            {
                if (panel == EventColorSwatches) { _editingColor = hex; RenderColorSwatches(panel, _editingColor, null); }
                else { _newCalColor = hex; RenderColorSwatches(panel, _newCalColor, null); }
                onPick?.Invoke(hex);
            };
            panel.Children.Add(b);
        }
    }

    // ── Header & Modal Handlers ───────────────────────────────────────────────

    private void OnBackClick(object? sender, RoutedEventArgs e) => NavigateBackRequested?.Invoke();
    private void OnToggleFullWindowClick(object? sender, RoutedEventArgs e)
    {
        _isFullWindow = !_isFullWindow;
        UpdateFullWindowButtonVisual();
        FullWindowModeChanged?.Invoke(_isFullWindow);
        ShowToast(_isFullWindow ? "Full Window Calendar" : "Dual-Pane Restored");
    }
    private void OnToggleSidebarClick(object? sender, RoutedEventArgs e)
    {
        _sidebarOpen = !_sidebarOpen;
        if (_lastWidth > 0) ApplyResponsiveLayout(_lastWidth);
        else ApplySidebarPresentation();
    }
    private void OnTogglePinSidebarClick(object? sender, RoutedEventArgs e)
    {
        _sidebarPinned = !_sidebarPinned;
        _sidebarOpen = true;
        if (_lastWidth > 0) ApplyResponsiveLayout(_lastWidth);
        else ApplySidebarPresentation();
        ShowToast(_sidebarPinned ? "Sidebar pinned inline" : "Sidebar floating");
    }
    private void OnSidebarCloseClick(object? sender, RoutedEventArgs e)
    {
        _sidebarOpen = false;
        if (_lastWidth > 0) ApplyResponsiveLayout(_lastWidth);
        else ApplySidebarPresentation();
    }
    private void OnFloatingScrimPressed(object? sender, PointerPressedEventArgs e)
    {
        _sidebarOpen = false;
        ApplySidebarPresentation();
        e.Handled = true;
    }
    private async void OnSearchChanged(object? sender, TextChangedEventArgs e) => await RefreshAsync();
    private async void OnMiniPrevClick(object? sender, RoutedEventArgs e) { _miniMonth = _miniMonth.AddMonths(-1); _miniMonthEvents = await _calendar.GetEventsForMonthAsync(_miniMonth.Year, _miniMonth.Month); RenderMiniMonth(); }
    private async void OnMiniNextClick(object? sender, RoutedEventArgs e) { _miniMonth = _miniMonth.AddMonths(1); _miniMonthEvents = await _calendar.GetEventsForMonthAsync(_miniMonth.Year, _miniMonth.Month); RenderMiniMonth(); }

    private async void OnPrevClick(object? sender, RoutedEventArgs e)
    {
        _selectedDay = _viewMode switch { "week" or "workweek" => _selectedDay.AddDays(-7), "day" => _selectedDay.AddDays(-1), _ => _selectedDay.AddMonths(-1) };
        _miniMonth = new DateTime(_selectedDay.Year, _selectedDay.Month, 1);
        await RefreshAsync();
    }

    private async void OnNextClick(object? sender, RoutedEventArgs e)
    {
        _selectedDay = _viewMode switch { "week" or "workweek" => _selectedDay.AddDays(7), "day" => _selectedDay.AddDays(1), _ => _selectedDay.AddMonths(1) };
        _miniMonth = new DateTime(_selectedDay.Year, _selectedDay.Month, 1);
        await RefreshAsync();
    }

    private async void OnTodayClick(object? sender, RoutedEventArgs e)
    {
        _selectedDay = DateTime.Today;
        _miniMonth = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        await RefreshAsync();
    }

    private void OnOpenNewEventClick(object? sender, RoutedEventArgs e) => OpenEventEditor(null, _selectedDay);
    private void OnCloseEventModalClick(object? sender, RoutedEventArgs e) => EventEditorModal.IsVisible = false;
    private void OnEventAllDayChanged(object? sender, RoutedEventArgs e) => EventTimeRow.IsVisible = EventAllDayCheck.IsChecked != true;
    private void OnShiftEventDateMinus(object? sender, RoutedEventArgs e) => ShiftEventDate(-1);
    private void OnShiftEventDatePlus(object? sender, RoutedEventArgs e) => ShiftEventDate(1);
    private void OnShiftEventDateToday(object? sender, RoutedEventArgs e) => EventDateBox.Text = DateTime.Today.ToString("yyyy-MM-dd");

    private void ShiftEventDate(int days)
    {
        var baseDate = DateTime.TryParse(EventDateBox.Text, out var dt) ? dt : _selectedDay;
        EventDateBox.Text = baseDate.AddDays(days).ToString("yyyy-MM-dd");
    }

    private void OnQuickDurationClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button b || !int.TryParse(b.Tag?.ToString(), out var mins)) return;
        var st = TimeSpan.TryParse(EventStartBox.Text, out var ts) ? ts : TimeSpan.FromHours(9);
        EventEndBox.Text = DateTime.Today.Add(st).AddMinutes(mins).ToString("HH:mm");
    }

    private async void OnSaveEventClick(object? sender, RoutedEventArgs e)
    {
        var title = EventTitleBox.Text?.Trim();
        if (string.IsNullOrWhiteSpace(title)) { ShowToast("Please enter an event title"); return; }

        var date = DateTime.TryParse(EventDateBox.Text?.Trim(), out var d) ? d.Date : _selectedDay.Date;
        bool allDay = EventAllDayCheck.IsChecked == true;
        DateTime start = allDay ? date : date + (TimeSpan.TryParse(EventStartBox.Text, out var sTs) ? sTs : TimeSpan.FromHours(9));
        DateTime end = allDay ? date.AddHours(23).AddMinutes(59) : date + (TimeSpan.TryParse(EventEndBox.Text, out var eTs) ? eTs : TimeSpan.FromHours(10));
        var accountId = (EventAccountCombo.SelectedItem as AccountChoice)?.Id ?? LinuxCalendarService.DefaultAccountId;
        var recurrenceRule = (EventRecurrenceCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "";
        var remTag = (EventReminderCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "";
        int? reminderMins = int.TryParse(remTag, out var rm) ? rm : null;

        if (_editingEvent == null)
        {
            await _calendar.AddEventAsync(title, start, end, allDay, EventLocationBox.Text ?? "", EventDescBox.Text ?? "", _editingColor, accountId, recurrenceRule, reminderMins);
            ShowToast(_calendar.LastCloudNotice ?? $"Created '{title}'");
        }
        else
        {
            _editingEvent.Title = title;
            _editingEvent.Start = start;
            _editingEvent.End = end;
            _editingEvent.IsAllDay = allDay;
            _editingEvent.Location = EventLocationBox.Text?.Trim() ?? "";
            _editingEvent.Description = EventDescBox.Text?.Trim() ?? "";
            _editingEvent.Color = _editingColor;
            _editingEvent.AccountId = accountId;
            await _calendar.UpdateEventAsync(_editingEvent, recurrenceRule, reminderMins);
            ShowToast(_calendar.LastCloudNotice ?? $"Updated '{title}'");
        }

        _selectedDay = date;
        EventEditorModal.IsVisible = false;
    }

    private async void OnDeleteEventConfirmClick(object? sender, RoutedEventArgs e)
    {
        if (_editingEvent == null) { EventEditorModal.IsVisible = false; return; }
        if (!_deleteEventConfirmArmed)
        {
            _deleteEventConfirmArmed = true;
            EventDeleteBtn.Content = "Confirm Delete?";
            EventDeleteBtn.Background = new SolidColorBrush(Color.Parse("#CCFF453A"));
            return;
        }
        _deleteEventConfirmArmed = false;
        await _calendar.DeleteEventAsync(_editingEvent.Id);
        ShowToast(_calendar.LastCloudNotice ?? "Event deleted");
        EventEditorModal.IsVisible = false;
    }

    // ── Add / Connect Calendar Modal ──────────────────────────────────────────

    private void OnOpenNewCalendarClick(object? sender, RoutedEventArgs e)
    {
        _newCalMode = "local";
        NewCalNameBox.Text = "";
        NewCalUrlBox.Text = "";
        NewCalUserBox.Text = "";
        NewCalPassBox.Text = "";
        NewCalStatusText.Text = "";
        _newCalColor = "#34D399";
        RenderNewCalModeTabs();
        RenderColorSwatches(NewCalColorSwatches, _newCalColor, null);
        NewCalendarModal.IsVisible = true;
    }

    private void OnOpenNewCalendarYahooReconnect(LocalCalendarAccount acc)
    {
        _newCalMode = "yahoo";
        NewCalNameBox.Text = acc.CustomName;
        NewCalUserBox.Text = acc.Email;
        NewCalPassBox.Text = "";
        NewCalStatusText.Text = "Enter a fresh Yahoo App Password to reconnect.";
        _newCalColor = acc.Color;
        RenderNewCalModeTabs();
        RenderColorSwatches(NewCalColorSwatches, _newCalColor, null);
        NewCalendarModal.IsVisible = true;
    }

    private void OnSelectYahooModeClick(object? sender, RoutedEventArgs e)
    {
        _newCalMode = "yahoo";
        _newCalColor = "#7C3AED";
        NewCalStatusText.Text = "";
        RenderNewCalModeTabs();
        RenderColorSwatches(NewCalColorSwatches, _newCalColor, null);
    }

    private async void OnConnectGoogleClick(object? sender, RoutedEventArgs e) => await StartGoogleConnectAsync();
    private async void OnConnectMicrosoftClick(object? sender, RoutedEventArgs e) => await StartMicrosoftConnectAsync();

    private async Task StartGoogleConnectAsync()
    {
        NewCalendarModal.IsVisible = true;
        NewCalStatusText.Text = "Opening browser for Google Calendar sign-in...";
        ConnectGoogleBtn.IsEnabled = false;
        try
        {
            var (ok, msg, _) = await _calendar.ConnectGoogleAccountAsync();
            NewCalStatusText.Text = msg;
            ShowToast(msg);
            if (ok) NewCalendarModal.IsVisible = false;
        }
        finally { ConnectGoogleBtn.IsEnabled = true; }
    }

    private async Task StartMicrosoftConnectAsync()
    {
        NewCalendarModal.IsVisible = true;
        NewCalStatusText.Text = "Opening browser for Microsoft Outlook + To Do sign-in...";
        ConnectMicrosoftBtn.IsEnabled = false;
        try
        {
            var (ok, msg, _) = await _calendar.ConnectMicrosoftAccountAsync();
            NewCalStatusText.Text = msg;
            ShowToast(msg);
            if (ok) NewCalendarModal.IsVisible = false;
        }
        finally { ConnectMicrosoftBtn.IsEnabled = true; }
    }

    private void RenderNewCalModeTabs()
    {
        NewCalModePanel.Children.Clear();
        foreach (var (id, label) in new[] { ("local", "Local"), ("yahoo", "Yahoo"), ("ics", "ICS URL"), ("caldav", "CalDAV") })
        {
            bool active = _newCalMode == id;
            var btn = new Button
            {
                Content = label,
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(12, 4.5),
                FontSize = 11.5,
                FontWeight = active ? FontWeight.Bold : FontWeight.Normal,
                Background = new SolidColorBrush(Color.Parse(active ? "#4400E5FF" : "Transparent")),
                Foreground = active ? Brushes.White : new SolidColorBrush(Color.Parse("#A8BDD3"))
            };
            btn.Click += (_, _) => { _newCalMode = id; RenderNewCalModeTabs(); };
            NewCalModePanel.Children.Add(btn);
        }
        NewCalRemoteFields.IsVisible = _newCalMode != "local";
        NewCalUrlBox.IsVisible = _newCalMode is "ics" or "caldav";
        NewCalHelpText.Text = _newCalMode switch
        {
            "yahoo" => "Generate an App Password in Yahoo Account Security → App passwords (CalDAV sync).",
            "caldav" => "Supports Nextcloud, iCloud, Fastmail & Radicale CalDAV URLs (stored locally, 0600).",
            _ => "Supports any https:// or webcal:// .ics feed (Google secret iCal, Outlook, holidays)."
        };
        NewCalSubmitBtn.Content = _newCalMode switch
        {
            "local" => "Create",
            "yahoo" => "Connect Yahoo",
            _ => "Subscribe & Sync"
        };
    }

    private void OnCloseNewCalendarClick(object? sender, RoutedEventArgs e) => NewCalendarModal.IsVisible = false;
    private async void OnCreateCalendarConfirmClick(object? sender, RoutedEventArgs e)
    {
        var name = NewCalNameBox.Text?.Trim() ?? "";
        if (_newCalMode == "local")
        {
            if (string.IsNullOrWhiteSpace(name)) { ShowToast("Enter a calendar name"); return; }
            await _calendar.AddLocalCalendarAsync(name, _newCalColor);
            NewCalendarModal.IsVisible = false;
            ShowToast($"Added calendar '{name}'");
            return;
        }

        NewCalSubmitBtn.IsEnabled = false;
        NewCalStatusText.Text = "Syncing...";
        try
        {
            if (_newCalMode == "yahoo")
            {
                var (ok, msg, _) = await _calendar.ConnectYahooAccountAsync(NewCalUserBox.Text ?? "", NewCalPassBox.Text ?? "", name, _newCalColor);
                NewCalStatusText.Text = msg;
                ShowToast(msg);
                if (ok) NewCalendarModal.IsVisible = false;
                return;
            }

            var url = NewCalUrlBox.Text?.Trim() ?? "";
            if (string.IsNullOrWhiteSpace(url)) { ShowToast("Enter a calendar URL"); return; }
            var (acc, count, err) = await _calendar.AddExternalSubscriptionAsync(
                name, _newCalMode, url, NewCalUserBox.Text ?? "", NewCalPassBox.Text ?? "", _newCalColor);
            NewCalendarModal.IsVisible = false;
            ShowToast(err == null
                ? $"Subscribed '{acc.CustomName}' ({count} events)"
                : $"Subscribed, sync warning: {err}");
        }
        finally
        {
            NewCalSubmitBtn.IsEnabled = true;
        }
    }

    private async void OnSyncCalendarsClick(object? sender, RoutedEventArgs e)
    {
        SyncCalBtn.IsEnabled = false;
        SyncCalBtn.Content = "Syncing...";
        try
        {
            var (synced, totalEv, totalTd, errs) = await _calendar.SyncAllCalendarsAsync(force: true);
            if (synced == 0 && errs.Count == 0)
                ShowToast("No cloud/external calendars active");
            else if (errs.Count > 0)
                ShowToast($"Synced {synced}, {errs.Count} issue(s): {errs[0]}");
            else
                ShowToast($"Synced {synced} account(s) · {totalEv} ev{(totalTd > 0 ? $" · {totalTd} tasks" : "")}");
        }
        finally
        {
            SyncCalBtn.IsEnabled = true;
            SyncCalBtn.Content = "Sync";
        }
    }

    private async void OnImportIcsClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            var top = TopLevel.GetTopLevel(this);
            if (top?.StorageProvider == null) return;
            var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Import .ics Calendar File",
                AllowMultiple = false,
                FileTypeFilter = [new FilePickerFileType("iCalendar") { Patterns = ["*.ics"] }]
            });
            var path = files.FirstOrDefault()?.TryGetLocalPath();
            if (string.IsNullOrWhiteSpace(path)) return;
            var (imp, upd) = await _calendar.ImportIcsFileAsync(path, LinuxCalendarService.DefaultAccountId);
            ShowToast($"Imported {imp} new, updated {upd} events");
            await RefreshAsync();
        }
        catch (Exception ex) { ShowToast($"Import failed: {ex.Message}"); }
    }

    private void OnNewTodoKeyDown(object? sender, KeyEventArgs e) { if (e.Key == Key.Enter) { OnAddTodoClick(sender, e); e.Handled = true; } }
    private async void OnAddTodoClick(object? sender, RoutedEventArgs e)
    {
        var title = NewTodoBox.Text?.Trim();
        if (string.IsNullOrWhiteSpace(title)) return;
        NewTodoBox.Text = "";
        await _calendar.AddTodoAsync(title, _selectedDay);
    }

    private async void OnExportIcsClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            var start = new DateTime(_selectedDay.Year, _selectedDay.Month, 1);
            var end = start.AddMonths(1).AddTicks(-1);
            var path = await _calendar.ExportRangeToIcsAsync(start, end, _selectedDay.ToString("yyyy_MM"));
            ShowToast($"Exported {System.IO.Path.GetFileName(path)} to ~/Documents");
        }
        catch (Exception ex) { ShowToast($"Export failed: {ex.Message}"); }
    }

    private void ShowToast(string msg)
    {
        if (!Dispatcher.UIThread.CheckAccess())
        {
            Dispatcher.UIThread.Post(() => ShowToast(msg));
            return;
        }
        ToastText.Text = msg;
        ToastBanner.IsVisible = true;
        _toastTimer?.Stop();
        _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.8) };
        _toastTimer.Tick += (_, _) => { ToastBanner.IsVisible = false; _toastTimer?.Stop(); };
        _toastTimer.Start();
    }

    private static DateTime GetWeekStart(DateTime date)
    {
        int diff = ((int)date.DayOfWeek + 6) % 7;
        return date.Date.AddDays(-diff);
    }

    private static Color ParseColor(string? hex, string fallback) =>
        Color.TryParse(hex, out var c) ? c : Color.Parse(fallback);
}
