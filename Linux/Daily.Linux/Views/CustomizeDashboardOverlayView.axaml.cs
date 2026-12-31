using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Daily.Linux.Controls;
using Daily.Linux.Services;

namespace Daily.Linux.Views;

public partial class CustomizeDashboardOverlayView : UserControl
{
    private AppUiSkin _currentSkin = AppUiSkin.LiquidGlass;
    private List<DashboardWidgetItemConfig> _widgets = [];

    public event Action? LayoutChanged;
    public event Action? ArrangeInlineRequested;
    public event Action? Closed;

    public CustomizeDashboardOverlayView()
    {
        InitializeComponent();
        HeaderIconHost.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Sliders, 16, new SolidColorBrush(Color.Parse("#00E5FF")));
        GuidanceIconHost.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Layers, 18, new SolidColorBrush(Color.Parse("#00E5FF")));
        ResetIconHost.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Undo, 14, new SolidColorBrush(Color.Parse("#FF6B8A")));
    }

    public void Present(AppUiSkin skin)
    {
        _currentSkin = skin;
        var s = LinuxSettingsService.Load();
        if (DashboardWidgetCatalog.EnsureInitialized(s))
            LinuxSettingsService.Save(s);
        _widgets = s.DashboardWidgets!.Select(w => w.Clone()).ToList();

        ApplySkin(skin);
        RebuildRows();
        IsVisible = true;
    }

    public void Dismiss()
    {
        IsVisible = false;
        Closed?.Invoke();
    }

    public void ApplySkin(AppUiSkin skin)
    {
        _currentSkin = skin;
        var isLcars = skin.IsLcars();
        var lcarsFont = Application.Current?.Resources["LcarsFont"] as FontFamily;

        if (isLcars)
        {
            var p = LcarsPalette.ForSkin(skin);
            SheetCard.Background = new SolidColorBrush(Colors.Black);
            SheetCard.BorderBrush = new SolidColorBrush(p.Primary);
            SheetCard.BorderThickness = new Thickness(1.5);
            SheetCard.BoxShadow = default;
            HeaderIconBadge.Background = new SolidColorBrush(p.Primary) { Opacity = 0.22 };
            HeaderIconHost.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Sliders, 16, new SolidColorBrush(p.Primary));
            SheetTitleText.Text = "DASHBOARD LAYOUT";
            SheetTitleText.FontFamily = lcarsFont ?? FontFamily.Default;
            SheetTitleText.Foreground = new SolidColorBrush(p.Primary);
            DoneBtn.Background = new SolidColorBrush(p.Primary);
            DoneBtn.BorderBrush = Brushes.Transparent;
            DoneBtn.Foreground = Brushes.Black;
            GuidanceCard.Background = new SolidColorBrush(p.SurfaceElevated);
            GuidanceCard.BorderBrush = new SolidColorBrush(p.Primary) { Opacity = 0.35 };
        }
        else
        {
            SheetCard.Background = new SolidColorBrush(Color.Parse("#E8091122"));
            SheetCard.BorderBrush = new SolidColorBrush(Color.Parse("#4000E5FF"));
            SheetCard.BorderThickness = new Thickness(1.2);
            SheetCard.BoxShadow = BoxShadows.Parse("0 16 40 0 #A0000000");
            HeaderIconBadge.Background = new SolidColorBrush(Color.Parse("#2400E5FF"));
            HeaderIconHost.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Sliders, 16, new SolidColorBrush(Color.Parse("#00E5FF")));
            SheetTitleText.Text = "Customize Dashboard";
            SheetTitleText.FontFamily = FontFamily.Default;
            SheetTitleText.Foreground = Brushes.White;
            DoneBtn.Background = new SolidColorBrush(Color.Parse("#3300E5FF"));
            DoneBtn.BorderBrush = new SolidColorBrush(Color.Parse("#6600E5FF"));
            DoneBtn.Foreground = Brushes.White;
            GuidanceCard.Background = new SolidColorBrush(Color.Parse("#18FFFFFF"));
            GuidanceCard.BorderBrush = new SolidColorBrush(Color.Parse("#24FFFFFF"));
        }

        if (IsVisible) RebuildRows();
    }

    private void RebuildRows()
    {
        WidgetRowsPanel.Children.Clear();
        var isLcars = _currentSkin.IsLcars();
        var p = LcarsPalette.ForSkin(_currentSkin);
        var lcarsFont = Application.Current?.Resources["LcarsFont"] as FontFamily;

        for (int i = 0; i < _widgets.Count; i++)
        {
            int idx = i;
            var cfg = _widgets[i];
            var meta = DashboardWidgetCatalog.Find(cfg.Id);
            var accent = Color.Parse(meta?.AccentHex ?? "#00E5FF");
            var currentSize = cfg.ParsedSize;

            var rowCard = new Border
            {
                CornerRadius = isLcars ? new CornerRadius(10) : new CornerRadius(15),
                Padding = new Thickness(13, 11),
                Background = isLcars
                    ? new SolidColorBrush(p.SurfaceElevated)
                    : new SolidColorBrush(Color.Parse(cfg.IsVisible ? "#1AFFFFFF" : "#0DFFFFFF")),
                BorderBrush = isLcars
                    ? new SolidColorBrush(p.Primary) { Opacity = cfg.IsVisible ? 0.55 : 0.22 }
                    : new SolidColorBrush(Color.Parse(cfg.IsVisible ? "#28FFFFFF" : "#14FFFFFF")),
                BorderThickness = new Thickness(1),
                Opacity = cfg.IsVisible ? 1.0 : 0.62
            };

            var outer = new StackPanel { Spacing = 9 };

            // Top row: Visibility toggle + Icon + Title + Move Up/Down
            var topGrid = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*,Auto,Auto"),
                ColumnSpacing = 8
            };

            var visCheck = new CheckBox
            {
                IsChecked = cfg.IsVisible,
                MinWidth = 22,
                VerticalAlignment = VerticalAlignment.Center,
                Padding = new Thickness(0)
            };
            ToolTip.SetTip(visCheck, cfg.IsVisible ? "Hide widget" : "Show widget");
            visCheck.IsCheckedChanged += (_, _) =>
            {
                _widgets[idx].IsVisible = visCheck.IsChecked == true;
                PersistAndNotify();
                RebuildRows();
            };
            Grid.SetColumn(visCheck, 0);
            topGrid.Children.Add(visCheck);

            var iconHost = new Border
            {
                Width = 26,
                Height = 26,
                CornerRadius = new CornerRadius(8),
                Background = new SolidColorBrush(accent) { Opacity = 0.16 },
                VerticalAlignment = VerticalAlignment.Center,
                Child = VectorIcons.CreateStrokeIcon(meta?.IconPath ?? VectorIcons.Dashboard, 13.5, new SolidColorBrush(accent))
            };
            Grid.SetColumn(iconHost, 1);
            topGrid.Children.Add(iconHost);

            var titleTb = new TextBlock
            {
                Text = isLcars ? (meta?.Title ?? cfg.Id).ToUpperInvariant() : (meta?.Title ?? cfg.Id),
                FontSize = isLcars ? 13 : 13,
                FontWeight = FontWeight.SemiBold,
                FontFamily = (isLcars && lcarsFont != null) ? lcarsFont : FontFamily.Default,
                Foreground = Brushes.White,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            Grid.SetColumn(titleTb, 2);
            topGrid.Children.Add(titleTb);

            var upBtn = MakeMoveButton(VectorIcons.ArrowUp, idx > 0, () => SwapWidgets(idx, idx - 1));
            ToolTip.SetTip(upBtn, "Move Up");
            Grid.SetColumn(upBtn, 3);
            topGrid.Children.Add(upBtn);

            var downBtn = MakeMoveButton(VectorIcons.ArrowDown, idx < _widgets.Count - 1, () => SwapWidgets(idx, idx + 1));
            ToolTip.SetTip(downBtn, "Move Down");
            Grid.SetColumn(downBtn, 4);
            topGrid.Children.Add(downBtn);

            outer.Children.Add(topGrid);

            // Size Picker row (Small / Wide / Tall / Large)
            var sizeStack = new StackPanel { Spacing = 5 };
            sizeStack.Children.Add(new TextBlock
            {
                Text = "SIZE",
                FontSize = 9,
                FontWeight = FontWeight.Bold,
                Foreground = new SolidColorBrush(Color.Parse("#7F95AD"))
            });

            var sizeGrid = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("*,*,*,*"),
                ColumnSpacing = 6
            };

            var sizes = new[] { DashboardCardSize.Small, DashboardCardSize.Wide, DashboardCardSize.Tall, DashboardCardSize.Large };
            for (int si = 0; si < sizes.Length; si++)
            {
                var sz = sizes[si];
                bool selected = currentSize == sz;
                var activeColor = isLcars ? p.Primary : Color.Parse("#00E5FF");

                var btn = new Button
                {
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    HorizontalContentAlignment = HorizontalAlignment.Center,
                    Padding = new Thickness(6, 6),
                    CornerRadius = isLcars ? new CornerRadius(6) : new CornerRadius(9),
                    Background = selected
                        ? new SolidColorBrush(activeColor) { Opacity = isLcars ? 0.92 : 0.28 }
                        : new SolidColorBrush(Color.Parse("#10FFFFFF")),
                    BorderBrush = selected
                        ? new SolidColorBrush(activeColor) { Opacity = isLcars ? 1.0 : 0.7 }
                        : Brushes.Transparent,
                    BorderThickness = new Thickness(1),
                    Content = new TextBlock
                    {
                        Text = $"{sz.DisplayName()} ({sz.ShortCode()})",
                        FontSize = 10.5,
                        FontWeight = selected ? FontWeight.Bold : FontWeight.Medium,
                        Foreground = selected
                            ? (isLcars ? Brushes.Black : Brushes.White)
                            : new SolidColorBrush(Color.Parse("#94A3B8")),
                        TextTrimming = TextTrimming.CharacterEllipsis
                    }
                };
                btn.Click += (_, _) =>
                {
                    _widgets[idx].SetSize(sz);
                    LinuxLcarsSoundEngine.Play(LcarsSoundEffect.Tab);
                    PersistAndNotify();
                    RebuildRows();
                };
                Grid.SetColumn(btn, si);
                sizeGrid.Children.Add(btn);
            }
            sizeStack.Children.Add(sizeGrid);
            outer.Children.Add(sizeStack);

            rowCard.Child = outer;
            WidgetRowsPanel.Children.Add(rowCard);
        }
    }

    private static Button MakeMoveButton(string iconPath, bool enabled, Action onClick)
    {
        var btn = new Button
        {
            Width = 28,
            Height = 28,
            Padding = new Thickness(0),
            CornerRadius = new CornerRadius(14),
            Background = new SolidColorBrush(Color.Parse(enabled ? "#1EFFFFFF" : "#0AFFFFFF")),
            BorderThickness = new Thickness(0),
            IsEnabled = enabled,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Content = VectorIcons.CreateStrokeIcon(iconPath, 12.5,
                new SolidColorBrush(enabled ? Colors.White : Color.Parse("#44FFFFFF")))
        };
        btn.Click += (_, _) => onClick();
        return btn;
    }

    private void SwapWidgets(int a, int b)
    {
        if (a < 0 || b < 0 || a >= _widgets.Count || b >= _widgets.Count) return;
        (_widgets[a], _widgets[b]) = (_widgets[b], _widgets[a]);
        LinuxLcarsSoundEngine.Play(LcarsSoundEffect.Tab);
        PersistAndNotify();
        RebuildRows();
    }

    private void PersistAndNotify()
    {
        var copy = _widgets.Select(w => w.Clone()).ToList();
        LinuxSettingsService.Update(s =>
        {
            s.DashboardWidgets = copy;
            DashboardWidgetCatalog.SyncLegacyVisibilityFlags(s);
        });
        LayoutChanged?.Invoke();
    }

    private void OnResetClick(object? sender, RoutedEventArgs e)
    {
        _widgets = DashboardWidgetCatalog.CreateDefaultLayout();
        LinuxLcarsSoundEngine.Play(LcarsSoundEffect.Confirm);
        PersistAndNotify();
        RebuildRows();
    }

    private void OnArrangeInlineClick(object? sender, RoutedEventArgs e)
    {
        Dismiss();
        ArrangeInlineRequested?.Invoke();
    }

    private void OnDoneClick(object? sender, RoutedEventArgs e) => Dismiss();
    private void OnBackdropPressed(object? sender, PointerPressedEventArgs e) => Dismiss();
    private void OnSheetPointerPressed(object? sender, PointerPressedEventArgs e) => e.Handled = true;
}
