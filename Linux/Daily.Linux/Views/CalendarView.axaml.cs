using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Daily.Linux.Services;
using Daily.Models;
using Microsoft.Extensions.DependencyInjection;

namespace Daily.Linux.Views;

public partial class CalendarView : UserControl
{
    private readonly LinuxCalendarService _calendar;
    private DateTime _displayMonth = new(DateTime.Today.Year, DateTime.Today.Month, 1);
    private DateTime _selectedDay = DateTime.Today;
    private List<LocalCalendarEvent> _monthEvents = [];
    private bool _loaded;

    public CalendarView()
    {
        InitializeComponent();
        _calendar = App.Services.GetRequiredService<LinuxCalendarService>();
        _calendar.EventsChanged += () => Dispatcher.UIThread.Post(() => _ = RefreshAsync());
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
        var cards = new[] { GridCard, AgendaCard, AddEventCard, AccountsCard };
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
                c.BorderBrush = new SolidColorBrush(Color.Parse("#32FFFFFF"));
            }
        }
    }

    private async Task RefreshAsync()
    {
        MonthTitleText.Text = _displayMonth.ToString("MMMM yyyy", CultureInfo.InvariantCulture);
        _monthEvents = await _calendar.GetEventsForMonthAsync(_displayMonth.Year, _displayMonth.Month);
        var accounts = await _calendar.GetAccountsAsync();

        RenderAccounts(accounts);
        RenderMonthGrid();
        await RenderSelectedDayAgendaAsync();
    }

    private void RenderAccounts(List<LocalCalendarAccount> accounts)
    {
        AccountsPanel.Children.Clear();
        foreach (var a in accounts)
        {
            var color = string.IsNullOrWhiteSpace(a.Color) ? "#38BDF8" : a.Color;
            AccountsPanel.Children.Add(new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8,
                Children =
                {
                    new Border { Width = 10, Height = 10, CornerRadius = new CornerRadius(5), Background = new SolidColorBrush(Color.Parse(color)), VerticalAlignment = VerticalAlignment.Center },
                    new TextBlock { Text = $"{(string.IsNullOrWhiteSpace(a.CustomName) ? a.Email : a.CustomName)} ({a.AccountType})", FontSize = 12, Foreground = Brushes.White }
                }
            });
        }
    }

    private void RenderMonthGrid()
    {
        MonthGrid.Children.Clear();
        var first = new DateTime(_displayMonth.Year, _displayMonth.Month, 1);
        int offset = ((int)first.DayOfWeek + 6) % 7; // Monday = 0
        var startDate = first.AddDays(-offset);

        for (int i = 0; i < 42; i++)
        {
            var d = startDate.AddDays(i);
            var inMonth = d.Month == _displayMonth.Month;
            var isToday = d.Date == DateTime.Today;
            var isSel = d.Date == _selectedDay.Date;
            var dayEvents = _monthEvents.Where(e => e.Start.Date <= d.Date && e.End.Date >= d.Date).ToList();

            var sp = new StackPanel { Spacing = 2 };
            sp.Children.Add(new TextBlock
            {
                Text = d.Day.ToString(),
                FontSize = 12.5,
                FontWeight = isToday || isSel ? FontWeight.Bold : FontWeight.Normal,
                Foreground = new SolidColorBrush(isToday ? Color.Parse("#38BDF8") : (inMonth ? Colors.White : Color.Parse("#64748B")))
            });

            foreach (var ev in dayEvents.Take(2))
            {
                var evColor = string.IsNullOrWhiteSpace(ev.Color) ? "#38BDF8" : ev.Color;
                sp.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(4),
                    Padding = new Thickness(4, 1),
                    Background = new SolidColorBrush(Color.Parse(evColor)) { Opacity = 0.28 },
                    Child = new TextBlock
                    {
                        Text = ev.Title,
                        FontSize = 9.5,
                        Foreground = Brushes.White,
                        TextTrimming = TextTrimming.CharacterEllipsis
                    }
                });
            }
            if (dayEvents.Count > 2)
                sp.Children.Add(new TextBlock { Text = $"+{dayEvents.Count - 2} more", FontSize = 9, Foreground = new SolidColorBrush(Color.Parse("#9FB3C8")) });

            var cell = new Button
            {
                Margin = new Thickness(2),
                Padding = new Thickness(6, 5),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                VerticalContentAlignment = VerticalAlignment.Top,
                CornerRadius = new CornerRadius(8),
                Background = new SolidColorBrush(Color.Parse(isSel ? "#3538BDF8" : (isToday ? "#1F38BDF8" : "#10FFFFFF"))),
                BorderBrush = new SolidColorBrush(Color.Parse(isSel ? "#38BDF8" : "#1AFFFFFF")),
                BorderThickness = new Thickness(1),
                Content = sp
            };
            cell.Click += async (_, _) =>
            {
                _selectedDay = d;
                RenderMonthGrid();
                await RenderSelectedDayAgendaAsync();
            };
            MonthGrid.Children.Add(cell);
        }
    }

    private async Task RenderSelectedDayAgendaAsync()
    {
        SelectedDayTitleText.Text = _selectedDay.ToString("dddd, MMM d, yyyy", CultureInfo.InvariantCulture);
        DayEventsPanel.Children.Clear();
        var events = await _calendar.GetEventsForDayAsync(_selectedDay);
        if (events.Count == 0)
        {
            DayEventsPanel.Children.Add(new TextBlock
            {
                Text = "No events scheduled for this day.",
                FontSize = 12,
                Foreground = new SolidColorBrush(Color.Parse("#9FB3C8"))
            });
            return;
        }

        foreach (var ev in events)
        {
            var timeStr = ev.IsAllDay ? "All day" : $"{ev.Start:HH:mm} – {ev.End:HH:mm}";
            var del = new Button { Content = "×", Padding = new Thickness(6, 1), FontSize = 11 };
            del.Click += async (_, _) => await _calendar.DeleteEventAsync(ev.Id);

            DayEventsPanel.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(10, 7),
                Background = new SolidColorBrush(Color.Parse("#14FFFFFF")),
                BorderBrush = new SolidColorBrush(Color.Parse("#22FFFFFF")),
                BorderThickness = new Thickness(1),
                Child = new Grid
                {
                    ColumnDefinitions = new ColumnDefinitions("*,Auto"),
                    Children =
                    {
                        new StackPanel
                        {
                            Spacing = 2,
                            Children =
                            {
                                new TextBlock { Text = ev.Title, FontWeight = FontWeight.SemiBold, FontSize = 13, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap },
                                new TextBlock { Text = string.IsNullOrWhiteSpace(ev.Location) ? timeStr : $"{timeStr} · {ev.Location}", FontSize = 11, Foreground = new SolidColorBrush(Color.Parse("#9FB3C8")) }
                            }
                        },
                        SetCol(del, 1)
                    }
                }
            });
        }
    }

    private static Control SetCol(Control c, int col) { Grid.SetColumn(c, col); return c; }

    private async void OnAddEventClick(object? sender, RoutedEventArgs e)
    {
        var title = EventTitleBox.Text?.Trim();
        if (string.IsNullOrWhiteSpace(title)) { StatusText.Text = "Please enter an event title."; return; }

        var isAllDay = AllDayCheck.IsChecked == true;
        DateTime start = _selectedDay.Date.AddHours(9);
        DateTime end = _selectedDay.Date.AddHours(10);

        if (!isAllDay)
        {
            if (TimeSpan.TryParse(StartTimeBox.Text?.Trim(), out var tsStart)) start = _selectedDay.Date + tsStart;
            if (TimeSpan.TryParse(EndTimeBox.Text?.Trim(), out var tsEnd)) end = _selectedDay.Date + tsEnd;
        }
        else
        {
            start = _selectedDay.Date;
            end = _selectedDay.Date.AddHours(23).AddMinutes(59);
        }

        await _calendar.AddEventAsync(title, start, end, isAllDay, LocationBox.Text ?? "");
        EventTitleBox.Text = "";
        LocationBox.Text = "";
        StatusText.Text = $"Added '{title}' on {_selectedDay:yyyy-MM-dd}.";
    }

    private async void OnPrevMonthClick(object? sender, RoutedEventArgs e) { _displayMonth = _displayMonth.AddMonths(-1); await RefreshAsync(); }
    private async void OnNextMonthClick(object? sender, RoutedEventArgs e) { _displayMonth = _displayMonth.AddMonths(1); await RefreshAsync(); }
    private async void OnTodayClick(object? sender, RoutedEventArgs e)
    {
        _selectedDay = DateTime.Today;
        _displayMonth = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        await RefreshAsync();
    }
}
