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
/// Multi-view Calendar Studio (Month | Week | Day | Agenda) with collapsible Mini Month,
/// Accounts filter, Tasks (LocalCalendarTodo), Event Editor Modal, live current-time line,
/// search, and RFC 5545 .ics export.
/// </summary>
public partial class CalendarView : UserControl
{
    private const double HourHeight = 52;
    private const int StartHour = 0;
    private const int EndHour = 23;
    private static readonly string[] ColorPalette = ["#38BDF8", "#818CF8", "#A78BFA", "#F472B6", "#FB7185", "#FBBF24", "#34D399", "#94A3B8"];

    private readonly LinuxCalendarService _calendar;
    private AppUiSkin _skin = AppUiSkin.LiquidGlass;
    private string _viewMode = "month"; // "month" | "week" | "day" | "agenda"
    private bool _sidebarVisible = true;
    private bool _userToggledSidebar;
    private DateTime _selectedDay = DateTime.Today;
    private DateTime _miniMonth = new(DateTime.Today.Year, DateTime.Today.Month, 1);

    private List<LocalCalendarAccount> _accounts = [];
    private List<LocalCalendarEvent> _events = [];
    private LocalCalendarEvent? _editingEvent;
    private string _editingColor = "#38BDF8";
    private string _newCalColor = "#34D399";
    private string _newCalMode = "local"; // "local" | "ics" | "caldav"
    private bool _deleteEventConfirmArmed;
    private bool _didAutoScrollTimeline;
    private DispatcherTimer? _toastTimer;
    private DispatcherTimer? _nowLineTimer;
    private bool _loaded;

    public event Action? NavigateBackRequested;

    public CalendarView()
    {
        InitializeComponent();
        _calendar = App.Services.GetRequiredService<LinuxCalendarService>();
        _calendar.EventsChanged += () => Dispatcher.UIThread.Post(() => _ = RefreshAsync());

        BackBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.ChevronLeft, 14, Brushes.White, 2.2);
        SidebarToggleBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Sidebar, 13.5, new SolidColorBrush(Color.Parse("#C8D8EA")), 1.9);
        RenderViewModeTabs();

        SizeChanged += (_, e) =>
        {
            if (!_userToggledSidebar && e.NewSize.Width > 0)
            {
                _sidebarVisible = e.NewSize.Width >= 680;
                SidebarScroll.IsVisible = _sidebarVisible;
            }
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
        if (_viewMode == "week")
            RenderWeekView(GetWeekStart(_selectedDay));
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
    }

    public void ApplySkin(AppUiSkin skin)
    {
        _skin = skin;
        var cards = new[] { MiniCalCard, AccountsCard, TodosCard, MainViewCard };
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
                c.ClearValue(Border.BorderBrushProperty);
            }
        }
        RenderViewModeTabs();
    }

    private void RenderViewModeTabs()
    {
        ViewModePanel.Children.Clear();
        bool isLcars = _skin.IsLcars();
        var lp = LcarsPalette.ForSkin(_skin);
        foreach (var (id, label) in new[] { ("month", "Month"), ("week", "Week"), ("day", "Day"), ("agenda", "Agenda") })
        {
            bool active = _viewMode == id;
            var btn = new Button
            {
                Content = label,
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(13, 5),
                FontSize = 12,
                FontWeight = active ? FontWeight.Bold : FontWeight.Medium,
                Foreground = active ? (isLcars ? Brushes.Black : Brushes.White) : new SolidColorBrush(Color.Parse("#A8BDD3")),
                Background = active ? (isLcars ? new SolidColorBrush(lp.Primary) : new SolidColorBrush(Color.Parse("#4400E5FF"))) : Brushes.Transparent,
                BorderThickness = new Thickness(0)
            };
            btn.Click += async (_, _) =>
            {
                _viewMode = id;
                RenderViewModeTabs();
                await RefreshAsync();
            };
            ViewModePanel.Children.Add(btn);
        }
    }

    private async Task RefreshAsync()
    {
        _accounts = await _calendar.GetAccountsAsync();
        RenderAccountsSidebar();
        RenderMiniMonth();
        await RenderTodosSidebarAsync();

        var q = SearchBox.Text?.Trim() ?? "";
        if (!string.IsNullOrEmpty(q))
        {
            _events = await _calendar.SearchEventsAsync(q);
        }
        else if (_viewMode == "month")
        {
            _events = await _calendar.GetEventsForMonthAsync(_selectedDay.Year, _selectedDay.Month);
        }
        else if (_viewMode == "week")
        {
            var ws = GetWeekStart(_selectedDay);
            _events = await _calendar.GetEventsForRangeAsync(ws, ws.AddDays(7).AddTicks(-1));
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
        WeekViewHost.IsVisible = _viewMode == "week";
        DayViewHost.IsVisible = _viewMode == "day";
        AgendaViewHost.IsVisible = _viewMode == "agenda";

        switch (_viewMode)
        {
            case "month":
                PeriodTitleText.Text = _selectedDay.ToString("MMMM yyyy", CultureInfo.InvariantCulture);
                RenderMonthView();
                break;
            case "week":
                var ws = GetWeekStart(_selectedDay);
                PeriodTitleText.Text = $"{ws:MMM d} – {ws.AddDays(6):MMM d, yyyy}";
                RenderWeekView(ws);
                if (!_didAutoScrollTimeline)
                {
                    _didAutoScrollTimeline = true;
                    Dispatcher.UIThread.Post(() => WeekScroll.Offset = new Vector(0, 7 * HourHeight));
                }
                break;
            case "day":
                PeriodTitleText.Text = _selectedDay.ToString("dddd, MMM d, yyyy", CultureInfo.InvariantCulture);
                RenderDayView();
                if (!_didAutoScrollTimeline)
                {
                    _didAutoScrollTimeline = true;
                    Dispatcher.UIThread.Post(() => DayScroll.Offset = new Vector(0, 7 * HourHeight));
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

    // ── Sidebar: Mini Month, Accounts, Tasks ──────────────────────────────────

    private void RenderMiniMonth()
    {
        MiniMonthLabel.Text = _miniMonth.ToString("MMM yyyy", CultureInfo.InvariantCulture);
        MiniMonthGrid.Children.Clear();
        var first = new DateTime(_miniMonth.Year, _miniMonth.Month, 1);
        int offset = ((int)first.DayOfWeek + 6) % 7;
        var start = first.AddDays(-offset);
        for (int i = 0; i < 42; i++)
        {
            var d = start.AddDays(i);
            bool inMonth = d.Month == _miniMonth.Month;
            bool isToday = d.Date == DateTime.Today;
            bool isSel = d.Date == _selectedDay.Date;

            var btn = new Button
            {
                Content = d.Day.ToString(),
                Padding = new Thickness(0, 3),
                Margin = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                FontSize = 10.5,
                FontWeight = (isToday || isSel) ? FontWeight.Bold : FontWeight.Normal,
                CornerRadius = new CornerRadius(7),
                Background = new SolidColorBrush(Color.Parse(isSel ? "#4400E5FF" : (isToday ? "#2438BDF8" : "Transparent"))),
                Foreground = new SolidColorBrush(isToday ? Color.Parse("#7DD3FC") : (inMonth ? Colors.White : Color.Parse("#55667A")))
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
        foreach (var a in _accounts)
        {
            var color = ParseColor(a.Color, "#38BDF8");
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*,Auto"), ColumnSpacing = 7 };

            var cb = new CheckBox { IsChecked = a.IsActive, MinWidth = 0, Padding = new Thickness(0) };
            cb.IsCheckedChanged += async (_, _) => await _calendar.ToggleAccountActiveAsync(a.Id);
            Grid.SetColumn(cb, 0); row.Children.Add(cb);

            var dot = new Ellipse { Width = 8, Height = 8, Fill = new SolidColorBrush(color), VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(dot, 1); row.Children.Add(dot);

            var nameStack = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, VerticalAlignment = VerticalAlignment.Center };
            nameStack.Children.Add(new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(a.CustomName) ? a.Email : a.CustomName,
                FontSize = 12,
                Foreground = Brushes.White,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            if (a.AccountType is "ICS" or "CalDAV")
            {
                nameStack.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(5),
                    Padding = new Thickness(4, 1),
                    Background = new SolidColorBrush(Color.Parse("#2238BDF8")),
                    Child = new TextBlock { Text = a.AccountType, FontSize = 8.5, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(Color.Parse("#7DD3FC")) }
                });
            }
            Grid.SetColumn(nameStack, 2); row.Children.Add(nameStack);

            if (a.Id != LinuxCalendarService.DefaultAccountId)
            {
                var del = new Button { Content = "×", Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(4, 0), Foreground = new SolidColorBrush(Color.Parse("#8AA0B8")) };
                del.Click += async (_, _) => await _calendar.DeleteAccountAsync(a.Id);
                Grid.SetColumn(del, 3); row.Children.Add(del);
            }

            AccountsListPanel.Children.Add(row);
        }
    }

    private async Task RenderTodosSidebarAsync()
    {
        TodosListPanel.Children.Clear();
        var todos = await _calendar.GetTodosAsync();
        if (todos.Count == 0)
        {
            TodosListPanel.Children.Add(new TextBlock { Text = "No tasks yet.", FontSize = 11, Foreground = new SolidColorBrush(Color.Parse("#7F95AD")) });
            return;
        }
        foreach (var t in todos.Take(10))
        {
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 6 };
            var cb = new CheckBox { IsChecked = t.IsCompleted, MinWidth = 0, Padding = new Thickness(0) };
            cb.IsCheckedChanged += async (_, _) => await _calendar.ToggleTodoCompletedAsync(t.Id);
            Grid.SetColumn(cb, 0); row.Children.Add(cb);

            var txt = new TextBlock
            {
                Text = t.Title,
                FontSize = 11.5,
                Foreground = new SolidColorBrush(Color.Parse(t.IsCompleted ? "#6F859E" : "#E4EEF8")),
                TextDecorations = t.IsCompleted ? TextDecorations.Strikethrough : null,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            Grid.SetColumn(txt, 1); row.Children.Add(txt);

            var del = new Button { Content = "×", Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(4, 0), Foreground = new SolidColorBrush(Color.Parse("#8AA0B8")) };
            del.Click += async (_, _) => await _calendar.DeleteTodoAsync(t.Id);
            Grid.SetColumn(del, 2); row.Children.Add(del);

            TodosListPanel.Children.Add(row);
        }
    }

    // ── View 1: Month View ────────────────────────────────────────────────────

    private void RenderMonthView()
    {
        MonthGrid.Children.Clear();
        var first = new DateTime(_selectedDay.Year, _selectedDay.Month, 1);
        int offset = ((int)first.DayOfWeek + 6) % 7;
        var start = first.AddDays(-offset);

        for (int i = 0; i < 42; i++)
        {
            var d = start.AddDays(i);
            bool inMonth = d.Month == _selectedDay.Month;
            bool isToday = d.Date == DateTime.Today;
            bool isSel = d.Date == _selectedDay.Date;
            var dayEvents = _events.Where(e => e.Start.Date <= d.Date && e.End.Date >= d.Date).ToList();

            var sp = new StackPanel { Spacing = 3 };
            var numBadge = new Border
            {
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(6, 1),
                HorizontalAlignment = HorizontalAlignment.Left,
                Background = isToday ? new SolidColorBrush(Color.Parse("#38BDF8")) : Brushes.Transparent,
                Child = new TextBlock
                {
                    Text = d.Day.ToString(),
                    FontSize = 11.5,
                    FontWeight = (isToday || isSel) ? FontWeight.Bold : FontWeight.Normal,
                    Foreground = isToday ? Brushes.Black : new SolidColorBrush(inMonth ? Colors.White : Color.Parse("#55667A"))
                }
            };
            sp.Children.Add(numBadge);

            foreach (var ev in dayEvents.Take(3))
            {
                var c = ParseColor(ev.Color, "#38BDF8");
                var pill = new Button
                {
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    HorizontalContentAlignment = HorizontalAlignment.Left,
                    Padding = new Thickness(5, 2),
                    CornerRadius = new CornerRadius(5),
                    Background = new SolidColorBrush(c) { Opacity = 0.28 },
                    BorderBrush = new SolidColorBrush(c) { Opacity = 0.6 },
                    BorderThickness = new Thickness(2, 0, 0, 0),
                    Content = new TextBlock
                    {
                        Text = ev.IsAllDay ? ev.Title : $"{ev.Start:HH:mm} {ev.Title}",
                        FontSize = 9.5,
                        Foreground = Brushes.White,
                        TextTrimming = TextTrimming.CharacterEllipsis
                    }
                };
                pill.Click += (_, e) => { e.Handled = true; OpenEventEditor(ev, ev.Start.Date); };
                sp.Children.Add(pill);
            }
            if (dayEvents.Count > 3)
                sp.Children.Add(new TextBlock { Text = $"+{dayEvents.Count - 3} more", FontSize = 9, Foreground = new SolidColorBrush(Color.Parse("#9FB3C8")), Margin = new Thickness(4, 0, 0, 0) });

            var cell = new Border
            {
                Margin = new Thickness(2),
                Padding = new Thickness(6, 5),
                CornerRadius = new CornerRadius(9),
                Background = new SolidColorBrush(Color.Parse(isSel ? "#2200E5FF" : (isToday ? "#1438BDF8" : "#0DFFFFFF"))),
                BorderBrush = new SolidColorBrush(Color.Parse(isSel ? "#6600E5FF" : "#18FFFFFF")),
                BorderThickness = new Thickness(1),
                Child = sp
            };
            cell.PointerPressed += async (_, e) =>
            {
                _selectedDay = d;
                if (e.ClickCount >= 2) OpenEventEditor(null, d);
                else { RenderMiniMonth(); RenderMonthView(); await Task.CompletedTask; }
            };
            MonthGrid.Children.Add(cell);
        }
    }

    // ── View 2: Week View ─────────────────────────────────────────────────────

    private void RenderWeekView(DateTime weekStart)
    {
        WeekHeaderGrid.Children.Clear();
        WeekHeaderGrid.ColumnDefinitions.Clear();
        WeekAllDayGrid.Children.Clear();
        WeekAllDayGrid.ColumnDefinitions.Clear();
        WeekTimeGrid.Children.Clear();
        WeekTimeGrid.ColumnDefinitions.Clear();

        WeekTimeGrid.ColumnDefinitions.Add(new ColumnDefinition(54, GridUnitType.Pixel));
        for (int day = 0; day < 7; day++)
        {
            var d = weekStart.AddDays(day);
            bool isToday = d.Date == DateTime.Today;
            WeekHeaderGrid.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));
            WeekAllDayGrid.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));
            WeekTimeGrid.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));

            var hdr = new Border
            {
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(4, 5),
                Margin = new Thickness(2, 0),
                Background = new SolidColorBrush(Color.Parse(isToday ? "#2838BDF8" : "Transparent")),
                Child = new StackPanel
                {
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Children =
                    {
                        new TextBlock { Text = d.ToString("ddd", CultureInfo.InvariantCulture).ToUpperInvariant(), FontSize = 10, Foreground = new SolidColorBrush(isToday ? Color.Parse("#7DD3FC") : Color.Parse("#8FA5BC")), HorizontalAlignment = HorizontalAlignment.Center },
                        new TextBlock { Text = d.Day.ToString(), FontSize = 15, FontWeight = FontWeight.Bold, Foreground = isToday ? new SolidColorBrush(Color.Parse("#7DD3FC")) : Brushes.White, HorizontalAlignment = HorizontalAlignment.Center }
                    }
                }
            };
            Grid.SetColumn(hdr, day);
            WeekHeaderGrid.Children.Add(hdr);

            // All-day chips
            var allDayStack = new StackPanel { Spacing = 2, Margin = new Thickness(2, 0) };
            foreach (var ev in _events.Where(e => e.IsAllDay && e.Start.Date <= d.Date && e.End.Date >= d.Date))
            {
                var c = ParseColor(ev.Color, "#38BDF8");
                var chip = new Button
                {
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    Padding = new Thickness(5, 2),
                    CornerRadius = new CornerRadius(5),
                    Background = new SolidColorBrush(c) { Opacity = 0.35 },
                    Content = new TextBlock { Text = ev.Title, FontSize = 9.5, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis }
                };
                chip.Click += (_, _) => OpenEventEditor(ev, d);
                allDayStack.Children.Add(chip);
            }
            Grid.SetColumn(allDayStack, day);
            WeekAllDayGrid.Children.Add(allDayStack);
        }

        // Hour labels column
        var labelsCol = new Canvas { Height = (EndHour - StartHour + 1) * HourHeight };
        for (int h = StartHour; h <= EndHour; h++)
        {
            var lbl = new TextBlock { Text = $"{h:00}:00", FontSize = 10, Foreground = new SolidColorBrush(Color.Parse("#7F95AD")) };
            Canvas.SetLeft(lbl, 6);
            Canvas.SetTop(lbl, (h - StartHour) * HourHeight - 6);
            labelsCol.Children.Add(lbl);
        }
        Grid.SetColumn(labelsCol, 0);
        WeekTimeGrid.Children.Add(labelsCol);

        // Day time columns (including multi-day timed events spanning into this day)
        for (int day = 0; day < 7; day++)
        {
            var d = weekStart.AddDays(day);
            var colHost = BuildDayTimelineCanvas(d, _events.Where(e => !e.IsAllDay && e.Start.Date <= d.Date && e.End.Date >= d.Date).ToList());
            Grid.SetColumn(colHost, day + 1);
            WeekTimeGrid.Children.Add(colHost);
        }
    }

    // ── View 3: Day View ──────────────────────────────────────────────────────

    private void RenderDayView()
    {
        DayAllDayPanel.Children.Clear();
        DayTimeGrid.Children.Clear();
        DayTimeGrid.ColumnDefinitions.Clear();
        DayTimeGrid.ColumnDefinitions.Add(new ColumnDefinition(54, GridUnitType.Pixel));
        DayTimeGrid.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));

        foreach (var ev in _events.Where(e => e.IsAllDay))
        {
            var c = ParseColor(ev.Color, "#38BDF8");
            var chip = new Button
            {
                Content = ev.Title,
                Padding = new Thickness(9, 4),
                CornerRadius = new CornerRadius(7),
                Background = new SolidColorBrush(c) { Opacity = 0.35 },
                Foreground = Brushes.White,
                FontSize = 11
            };
            chip.Click += (_, _) => OpenEventEditor(ev, _selectedDay);
            DayAllDayPanel.Children.Add(chip);
        }

        var labelsCol = new Canvas { Height = (EndHour - StartHour + 1) * HourHeight };
        for (int h = StartHour; h <= EndHour; h++)
        {
            var lbl = new TextBlock { Text = $"{h:00}:00", FontSize = 10.5, Foreground = new SolidColorBrush(Color.Parse("#7F95AD")) };
            Canvas.SetLeft(lbl, 6);
            Canvas.SetTop(lbl, (h - StartHour) * HourHeight - 6);
            labelsCol.Children.Add(lbl);
        }
        Grid.SetColumn(labelsCol, 0);
        DayTimeGrid.Children.Add(labelsCol);

        var timeline = BuildDayTimelineCanvas(_selectedDay, _events.Where(e => !e.IsAllDay).ToList());
        Grid.SetColumn(timeline, 1);
        DayTimeGrid.Children.Add(timeline);

        // Side summary panel
        DaySideTitle.Text = _selectedDay.ToString("ddd, MMM d", CultureInfo.InvariantCulture);
        DaySideCount.Text = $"{_events.Count} event{(_events.Count == 1 ? "" : "s")}";
        DaySideEventsPanel.Children.Clear();
        foreach (var ev in _events)
            DaySideEventsPanel.Children.Add(BuildEventSummaryCard(ev));
        if (_events.Count == 0)
            DaySideEventsPanel.Children.Add(new TextBlock { Text = "Free day — tap '+ Add Event' to schedule something.", FontSize = 12, Foreground = new SolidColorBrush(Color.Parse("#8FA5BC")), TextWrapping = TextWrapping.Wrap });
    }

    private Grid BuildDayTimelineCanvas(DateTime day, List<LocalCalendarEvent> timedEvents)
    {
        double totalH = (EndHour - StartHour + 1) * HourHeight;
        var root = new Grid
        {
            Height = totalH,
            ClipToBounds = true,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Background = Brushes.Transparent
        };

        // Layer 0: Full-width responsive clickable hour rows
        var hourGrid = new Grid { HorizontalAlignment = HorizontalAlignment.Stretch };
        for (int h = StartHour; h <= EndHour; h++)
        {
            hourGrid.RowDefinitions.Add(new RowDefinition(HourHeight, GridUnitType.Pixel));
            var slot = new Border
            {
                BorderBrush = new SolidColorBrush(Color.Parse("#18FFFFFF")),
                BorderThickness = new Thickness(0, 1, 0, 0),
                Background = Brushes.Transparent,
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
            int capHour = h;
            slot.PointerPressed += (_, e) =>
            {
                if (e.GetCurrentPoint(slot).Properties.IsLeftButtonPressed)
                    OpenEventEditor(null, day.Date.AddHours(capHour), useHour: true);
            };
            Grid.SetRow(slot, h - StartHour);
            hourGrid.Children.Add(slot);
        }
        root.Children.Add(hourGrid);

        // Layer 1: Clipped overlay canvas for timed blocks + current-time bar
        var overlay = new Canvas
        {
            Height = totalH,
            ClipToBounds = true,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Background = Brushes.Transparent
        };

        Border? nowLine = null;
        if (day.Date == DateTime.Today)
        {
            var nowHrs = DateTime.Now.Hour + DateTime.Now.Minute / 60.0;
            if (nowHrs >= StartHour && nowHrs <= EndHour + 1)
            {
                double y = (nowHrs - StartHour) * HourHeight;
                nowLine = new Border { Height = 2, Width = 100, Background = new SolidColorBrush(Color.Parse("#FF453A")), IsHitTestVisible = false };
                Canvas.SetTop(nowLine, y);
                Canvas.SetLeft(nowLine, 0);
                overlay.Children.Add(nowLine);

                var dot = new Ellipse { Width = 8, Height = 8, Fill = new SolidColorBrush(Color.Parse("#FF453A")), IsHitTestVisible = false };
                Canvas.SetTop(dot, y - 3);
                Canvas.SetLeft(dot, -2);
                overlay.Children.Add(dot);
            }
        }

        // Compute day-clamped segments (handles multi-day timed events cleanly)
        var segments = timedEvents
            .Select(ev =>
            {
                var segStart = ev.Start.Date < day.Date ? day.Date : ev.Start;
                var segEnd = ev.End.Date > day.Date ? day.Date.AddDays(1) : ev.End;
                double sh = Math.Clamp((segStart - day.Date).TotalHours, StartHour, EndHour + 1);
                double eh = Math.Clamp((segEnd - day.Date).TotalHours, Math.Min(sh + 0.5, EndHour + 1), EndHour + 1);
                return (Event: ev, StartH: sh, EndH: eh);
            })
            .OrderBy(s => s.StartH)
            .ThenByDescending(s => s.EndH)
            .ToList();

        // Greedy column packing per overlapping cluster
        var placed = new List<(Button Block, int Col, int TotalCols)>();
        var cluster = new List<(LocalCalendarEvent Event, double StartH, double EndH, int Col)>();
        double clusterMaxEnd = double.MinValue;

        void FlushCluster()
        {
            if (cluster.Count == 0) return;
            int totalCols = cluster.Max(x => x.Col) + 1;
            foreach (var item in cluster)
            {
                double top = (item.StartH - StartHour) * HourHeight;
                double height = Math.Max(26, (item.EndH - item.StartH) * HourHeight - 2);
                var c = ParseColor(item.Event.Color, "#38BDF8");
                var evRef = item.Event;

                var block = new Button
                {
                    Height = height,
                    MinWidth = 0,
                    Padding = new Thickness(6, 3),
                    CornerRadius = new CornerRadius(7),
                    HorizontalContentAlignment = HorizontalAlignment.Left,
                    VerticalContentAlignment = VerticalAlignment.Top,
                    Background = new SolidColorBrush(c) { Opacity = 0.36 },
                    BorderBrush = new SolidColorBrush(c),
                    BorderThickness = new Thickness(3, 0, 0, 0),
                    Content = new StackPanel
                    {
                        Spacing = 1,
                        Children =
                        {
                            new TextBlock { Text = evRef.Title, FontSize = 10.5, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis },
                            new TextBlock { Text = $"{evRef.Start:HH:mm}–{evRef.End:HH:mm}", FontSize = 9, Foreground = new SolidColorBrush(Color.Parse("#DCEBF8")) }
                        }
                    }
                };
                block.Click += (_, e) => { e.Handled = true; OpenEventEditor(evRef, evRef.Start.Date); };
                Canvas.SetTop(block, top);
                overlay.Children.Add(block);
                placed.Add((block, item.Col, totalCols));
            }
            cluster.Clear();
            clusterMaxEnd = double.MinValue;
        }

        foreach (var seg in segments)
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

    // ── View 4: Agenda View ───────────────────────────────────────────────────

    private void RenderAgendaView()
    {
        AgendaListPanel.Children.Clear();
        if (_events.Count == 0)
        {
            AgendaListPanel.Children.Add(new TextBlock { Text = "No upcoming events in the next 30 days.", FontSize = 13.5, Foreground = new SolidColorBrush(Color.Parse("#8FA5BC")), Margin = new Thickness(8, 24) });
            return;
        }

        foreach (var grp in _events.GroupBy(e => e.Start.Date).OrderBy(g => g.Key))
        {
            string label = grp.Key == DateTime.Today ? "Today"
                : grp.Key == DateTime.Today.AddDays(1) ? "Tomorrow"
                : grp.Key.ToString("dddd, MMMM d", CultureInfo.InvariantCulture);

            AgendaListPanel.Children.Add(new TextBlock
            {
                Text = label,
                FontSize = 13,
                FontWeight = FontWeight.Bold,
                Foreground = new SolidColorBrush(grp.Key == DateTime.Today ? Color.Parse("#7DD3FC") : Color.Parse("#C8D8EA")),
                Margin = new Thickness(4, 10, 0, 2)
            });

            foreach (var ev in grp)
                AgendaListPanel.Children.Add(BuildEventSummaryCard(ev));
        }
    }

    private Border BuildEventSummaryCard(LocalCalendarEvent ev)
    {
        var c = ParseColor(ev.Color, "#38BDF8");
        var timeStr = ev.IsAllDay ? "All day" : $"{ev.Start:HH:mm} – {ev.End:HH:mm}";
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 12 };
        var bar = new Border { Width = 4, CornerRadius = new CornerRadius(2), Background = new SolidColorBrush(c) };
        Grid.SetColumn(bar, 0); grid.Children.Add(bar);

        var info = new StackPanel { Spacing = 2 };
        info.Children.Add(new TextBlock { Text = ev.Title, FontSize = 13.5, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap });
        info.Children.Add(new TextBlock { Text = string.IsNullOrWhiteSpace(ev.Location) ? timeStr : $"{timeStr}  ·  {ev.Location}", FontSize = 11.5, Foreground = new SolidColorBrush(Color.Parse("#9FB3C8")) });
        if (!string.IsNullOrWhiteSpace(ev.Description))
            info.Children.Add(new TextBlock { Text = ev.Description, FontSize = 11, Foreground = new SolidColorBrush(Color.Parse("#7F95AD")), MaxLines = 2, TextWrapping = TextWrapping.Wrap });
        Grid.SetColumn(info, 1); grid.Children.Add(info);

        var editBtn = new Button { Content = "Edit", CornerRadius = new CornerRadius(8), Padding = new Thickness(9, 4), Background = new SolidColorBrush(Color.Parse("#1AFFFFFF")), Foreground = Brushes.White, FontSize = 11 };
        editBtn.Click += (_, _) => OpenEventEditor(ev, ev.Start.Date);
        Grid.SetColumn(editBtn, 2); grid.Children.Add(editBtn);

        return new Border
        {
            CornerRadius = new CornerRadius(11),
            Padding = new Thickness(11, 9),
            Background = new SolidColorBrush(Color.Parse("#12FFFFFF")),
            BorderBrush = new SolidColorBrush(Color.Parse("#1EFFFFFF")),
            BorderThickness = new Thickness(1),
            Child = grid
        };
    }

    // ── Event & Calendar Modals ───────────────────────────────────────────────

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

        var choices = _accounts.Select(a => new AccountChoice(a.Id, string.IsNullOrWhiteSpace(a.CustomName) ? a.Email : a.CustomName)).ToList();
        EventAccountCombo.ItemsSource = choices;
        EventAccountCombo.SelectedItem = choices.FirstOrDefault(c => c.Id == existing?.AccountId) ?? choices.FirstOrDefault();

        // Populate recurrence & reminder metadata from Linux-side meta table
        EventRecurrenceCombo.SelectedIndex = 0;
        EventReminderCombo.SelectedIndex = 0;
        if (existing != null)
        {
            var meta = await _calendar.GetEventMetaAsync(LinuxCalendarService.GetMasterEventId(existing));
            EventRecurrenceCombo.SelectedIndex = meta.RecurrenceRule.ToUpperInvariant() switch
            {
                "DAILY" => 1,
                "WEEKLY" => 2,
                "MONTHLY" => 3,
                "YEARLY" => 4,
                _ => 0
            };
            EventReminderCombo.SelectedIndex = meta.ReminderMinutes switch
            {
                0 => 1,
                5 => 2,
                15 => 3,
                30 => 4,
                60 => 5,
                _ => 0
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

    // ── Event Handlers ────────────────────────────────────────────────────────

    private void OnBackClick(object? sender, RoutedEventArgs e) => NavigateBackRequested?.Invoke();
    private void OnToggleSidebarClick(object? sender, RoutedEventArgs e)
    {
        _userToggledSidebar = true;
        _sidebarVisible = !_sidebarVisible;
        SidebarScroll.IsVisible = _sidebarVisible;
    }
    private async void OnSearchChanged(object? sender, TextChangedEventArgs e) => await RefreshAsync();
    private async void OnMiniPrevClick(object? sender, RoutedEventArgs e) { _miniMonth = _miniMonth.AddMonths(-1); RenderMiniMonth(); await Task.CompletedTask; }
    private async void OnMiniNextClick(object? sender, RoutedEventArgs e) { _miniMonth = _miniMonth.AddMonths(1); RenderMiniMonth(); await Task.CompletedTask; }

    private async void OnPrevClick(object? sender, RoutedEventArgs e)
    {
        _selectedDay = _viewMode switch { "week" => _selectedDay.AddDays(-7), "day" => _selectedDay.AddDays(-1), _ => _selectedDay.AddMonths(-1) };
        _miniMonth = new DateTime(_selectedDay.Year, _selectedDay.Month, 1);
        await RefreshAsync();
    }

    private async void OnNextClick(object? sender, RoutedEventArgs e)
    {
        _selectedDay = _viewMode switch { "week" => _selectedDay.AddDays(7), "day" => _selectedDay.AddDays(1), _ => _selectedDay.AddMonths(1) };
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
            ShowToast($"Created '{title}'");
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
            ShowToast($"Updated '{title}'");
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
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                _deleteEventConfirmArmed = false;
                EventDeleteBtn.Content = "Delete";
                EventDeleteBtn.Background = new SolidColorBrush(Color.Parse("#28FF453A"));
            };
            timer.Start();
            return;
        }
        _deleteEventConfirmArmed = false;
        await _calendar.DeleteEventAsync(_editingEvent.Id);
        ShowToast("Event deleted");
        EventEditorModal.IsVisible = false;
    }

    private void OnOpenNewCalendarClick(object? sender, RoutedEventArgs e)
    {
        _newCalMode = "local";
        NewCalNameBox.Text = "";
        NewCalUrlBox.Text = "";
        NewCalUserBox.Text = "";
        NewCalPassBox.Text = "";
        _newCalColor = "#34D399";
        RenderNewCalModeTabs();
        RenderColorSwatches(NewCalColorSwatches, _newCalColor, null);
        NewCalendarModal.IsVisible = true;
    }

    private void RenderNewCalModeTabs()
    {
        NewCalModePanel.Children.Clear();
        foreach (var (id, label) in new[] { ("local", "Local"), ("ics", "ICS URL"), ("caldav", "CalDAV") })
        {
            bool active = _newCalMode == id;
            var btn = new Button
            {
                Content = label,
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(14, 5),
                FontSize = 11.5,
                FontWeight = active ? FontWeight.Bold : FontWeight.Normal,
                Background = new SolidColorBrush(Color.Parse(active ? "#4400E5FF" : "Transparent")),
                Foreground = active ? Brushes.White : new SolidColorBrush(Color.Parse("#A8BDD3"))
            };
            btn.Click += (_, _) => { _newCalMode = id; RenderNewCalModeTabs(); };
            NewCalModePanel.Children.Add(btn);
        }
        NewCalRemoteFields.IsVisible = _newCalMode != "local";
        NewCalHelpText.Text = _newCalMode == "caldav"
            ? "Supports Nextcloud, iCloud, Fastmail & Radicale CalDAV URLs (stored locally with 0600 permissions)."
            : "Supports any https:// or webcal:// .ics feed (Google secret iCal, Outlook, holidays).";
        NewCalSubmitBtn.Content = _newCalMode == "local" ? "Create" : "Subscribe & Sync";
    }

    private void OnCloseNewCalendarClick(object? sender, RoutedEventArgs e) => NewCalendarModal.IsVisible = false;
    private async void OnCreateCalendarConfirmClick(object? sender, RoutedEventArgs e)
    {
        var name = NewCalNameBox.Text?.Trim();
        if (_newCalMode == "local")
        {
            if (string.IsNullOrWhiteSpace(name)) return;
            await _calendar.AddLocalCalendarAsync(name, _newCalColor);
            NewCalendarModal.IsVisible = false;
            ShowToast($"Added calendar '{name}'");
            return;
        }

        var url = NewCalUrlBox.Text?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(url)) { ShowToast("Enter a calendar URL"); return; }
        NewCalSubmitBtn.IsEnabled = false;
        NewCalSubmitBtn.Content = "Syncing...";
        try
        {
            var (acc, count, err) = await _calendar.AddExternalSubscriptionAsync(
                name ?? "", _newCalMode, url, NewCalUserBox.Text ?? "", NewCalPassBox.Text ?? "", _newCalColor);
            NewCalendarModal.IsVisible = false;
            ShowToast(err == null
                ? $"Subscribed '{acc.CustomName}' ({count} events)"
                : $"Subscribed, sync warning: {err}");
        }
        finally
        {
            NewCalSubmitBtn.IsEnabled = true;
            NewCalSubmitBtn.Content = "Subscribe & Sync";
        }
    }

    private async void OnSyncCalendarsClick(object? sender, RoutedEventArgs e)
    {
        SyncCalBtn.IsEnabled = false;
        SyncCalBtn.Content = "...";
        try
        {
            var (synced, total, errs) = await _calendar.SyncExternalCalendarsAsync(force: true);
            if (synced == 0 && errs.Count == 0)
                ShowToast("No external calendars subscribed yet");
            else if (errs.Count > 0)
                ShowToast($"Synced {synced}, {errs.Count} error(s): {errs[0]}");
            else
                ShowToast($"Synced {synced} calendar(s) · {total} events");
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
        ToastText.Text = msg;
        ToastBanner.IsVisible = true;
        _toastTimer?.Stop();
        _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.5) };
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
