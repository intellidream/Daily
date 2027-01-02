using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Daily.Linux.Controls;
using Daily.Linux.Services;

namespace Daily.Linux.Views;

/// <summary>
/// Frameless translucent, interactive, resizable Desktop Widget window (v2):
/// - Supports all 11 macOS/WinUI widgets across adaptive Small (190×190), Medium (376×190), Large (376×376) + free drag resize.
/// - Authentic Starfleet LCARS vector elbow chrome when LCARS skin is active.
/// - Clean right-click ContextMenu (Size, Opacity, Lock, Always on Top, Open in DayOne, Remove).
/// - 16px magnetic grid snap on drag release &amp; debounced persistence.
/// </summary>
public partial class DesktopWidgetWindow : Window
{
    public string WidgetKind { get; }
    private string _sizePreset;
    private double _opacity;
    private bool _locked;
    private bool _topmost;
    private AppUiSkin _skin = AppUiSkin.LiquidGlass;
    private LinuxWidgetSnapshot _lastSnapshot = new();
    private DispatcherTimer? _posSaveTimer;
    private DispatcherTimer? _resizeSaveTimer;
    private bool _isHovered;
    private Point _pressOrigin;
    private PixelPoint _dragStartScreenPt;
    private PixelPoint _dragStartWinPos;
    private bool _pressPending;
    private bool _didStartDrag;

    public event Action<string>? OpenRouteRequested;
    public event Action<string>? HideRequested;
    public event Action<string, int, int>? WidgetPositionChanged;
    public event Action<string, int, int>? WidgetResized;
    public event Action<string, string>? SizePresetRequested;
    public event Action<string, double>? OpacityChangeRequested;
    public event Action<string, bool>? LockToggleRequested;
    public event Action<string, bool>? TopmostToggleRequested;
    public event Action<double, string>? QuickDrinkRequested;
    public event Action<string>? QuickSmokeTypeRequested;
    public event Action<string, string>? CompleteTagdoRequested;
    public event Action<string>? CompleteTodoRequested;

    public DesktopWidgetWindow() : this("combined", 48, 64, "Medium", null, null, 0.92, false, false) { }

    public DesktopWidgetWindow(
        string kind,
        int x,
        int y,
        string sizePreset,
        int? customWidth,
        int? customHeight,
        double opacity,
        bool alwaysOnTop,
        bool locked)
    {
        InitializeComponent();
        WidgetKind = WidgetPlacement.NormalizeKind(kind);
        _sizePreset = sizePreset is "Small" or "Large" ? sizePreset : "Medium";
        _opacity = Math.Clamp(opacity, 0.45, 1.0);
        _locked = locked;
        _topmost = alwaysOnTop;
        Topmost = alwaysOnTop;
        Title = $"DayOne · {DesktopWidgetViewBuilder.GetDisplayName(WidgetKind)}";

        var (pw, ph) = DesktopWidgetViewBuilder.GetPresetDimensions(_sizePreset);
        Width = customWidth.HasValue && customWidth.Value >= 170 ? customWidth.Value : pw;
        Height = customHeight.HasValue && customHeight.Value >= 170 ? customHeight.Value : ph;
        Position = new PixelPoint(x, y);

        base.PositionChanged += OnNativePositionChanged;
        SizeChanged += OnNativeSizeChanged;
        RootCard.ContextMenu = BuildContextMenu();
        ApplySurfaceTheme();
        UpdateChromeVisibility();
    }

    public void ApplyPresetSize(string sizePreset)
    {
        _sizePreset = sizePreset is "Small" or "Large" ? sizePreset : "Medium";
        var (w, h) = DesktopWidgetViewBuilder.GetPresetDimensions(_sizePreset);
        Width = w;
        Height = h;
        RootCard.ContextMenu = BuildContextMenu();
        RenderSnapshot(_lastSnapshot);
    }

    public void SetWidgetOpacity(double opacity)
    {
        _opacity = Math.Clamp(opacity, 0.45, 1.0);
        ApplySurfaceTheme();
        RootCard.ContextMenu = BuildContextMenu();
    }

    public void UpdateOptions(bool alwaysOnTop, bool locked)
    {
        _topmost = alwaysOnTop;
        _locked = locked;
        Topmost = alwaysOnTop;
        UpdateChromeVisibility();
        RootCard.ContextMenu = BuildContextMenu();
    }

    public void ApplySkin(AppUiSkin skin)
    {
        _skin = skin;
        ApplySurfaceTheme();
        UpdateChromeVisibility();
        RenderSnapshot(_lastSnapshot);
    }

    public void RenderSnapshot(LinuxWidgetSnapshot snap)
    {
        _lastSnapshot = snap;
        Dispatcher.UIThread.Post(() =>
        {
            var cb = new WidgetCallbacks(
                route => OpenRouteRequested?.Invoke(route),
                (ml, drink) => QuickDrinkRequested?.Invoke(ml, drink),
                smokeType => QuickSmokeTypeRequested?.Invoke(smokeType),
                (streamId, pillId) => CompleteTagdoRequested?.Invoke(streamId, pillId),
                todoId => CompleteTodoRequested?.Invoke(todoId));

            var effectiveSize = DesktopWidgetViewBuilder.InferSizePreset(Width, Height);
            _sizePreset = effectiveSize;
            var res = DesktopWidgetViewBuilder.Build(WidgetKind, effectiveSize, _skin, snap, cb);
            BodyHost.Content = res.Body;
            LinuxWidgetLcarsChrome.BuildChrome(
                LcarsChromeHost,
                BodyHost,
                _skin,
                effectiveSize,
                res.LcarsTitle,
                res.LcarsBadge,
                res.LcarsBadgeColor);
        });
    }

    private void ApplySurfaceTheme()
    {
        if (_skin.IsLcars())
        {
            var p = LcarsPalette.ForSkin(_skin);
            var alpha = (byte)Math.Clamp((int)Math.Round(180 + _opacity * 75), 180, 255);
            RootCard.Background = new SolidColorBrush(Color.FromArgb(alpha, 0, 0, 0));
            RootCard.BorderBrush = new SolidColorBrush(Color.FromArgb(0x55, p.Primary.R, p.Primary.G, p.Primary.B));
            RootCard.BorderThickness = new Thickness(1.2);
            RootCard.CornerRadius = new CornerRadius(14);
            return;
        }

        double t = Math.Clamp((_opacity - 0.40) / 0.60, 0.0, 1.0);
        byte topA = (byte)Math.Clamp((int)Math.Round(110 + t * 130), 96, 240);
        byte botA = (byte)Math.Clamp((int)Math.Round(96 + t * 138), 84, 234);

        RootCard.Background = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(Color.FromArgb(topA, 15, 24, 42), 0.0),
                new GradientStop(Color.FromArgb(botA, 9, 14, 26), 1.0)
            }
        };

        RootCard.BorderBrush = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(Color.Parse("#52FFFFFF"), 0.0),
                new GradientStop(Color.Parse("#1CFFFFFF"), 0.5),
                new GradientStop(Color.Parse("#30FFFFFF"), 1.0)
            }
        };
        RootCard.BorderThickness = new Thickness(1.1);
        RootCard.CornerRadius = new CornerRadius(20);
    }

    private void UpdateChromeVisibility()
    {
        bool canShow = _isHovered && !_locked;
        DragHandle.Opacity = canShow && !_skin.IsLcars() ? 0.6 : 0;
        ResizeGrip.Opacity = canShow ? 0.72 : 0;
        ResizeGrip.IsHitTestVisible = !_locked;
    }

    private ContextMenu BuildContextMenu()
    {
        var menu = new ContextMenu();
        menu.Items.Add(new MenuItem
        {
            Header = DesktopWidgetViewBuilder.GetDisplayName(WidgetKind),
            IsEnabled = false
        });
        menu.Items.Add(new Separator());

        var sizeItem = new MenuItem { Header = "Size" };
        AddCheckItem(sizeItem, "Small (190×190)", _sizePreset == "Small", () => SizePresetRequested?.Invoke(WidgetKind, "Small"));
        AddCheckItem(sizeItem, "Medium (376×190)", _sizePreset == "Medium", () => SizePresetRequested?.Invoke(WidgetKind, "Medium"));
        AddCheckItem(sizeItem, "Large (376×376)", _sizePreset == "Large", () => SizePresetRequested?.Invoke(WidgetKind, "Large"));
        menu.Items.Add(sizeItem);

        var opItem = new MenuItem { Header = "Opacity" };
        AddCheckItem(opItem, "100% Solid Glass", _opacity >= 0.96, () => OpacityChangeRequested?.Invoke(WidgetKind, 1.0));
        AddCheckItem(opItem, "90% Frosted Glass", _opacity is >= 0.80 and < 0.96, () => OpacityChangeRequested?.Invoke(WidgetKind, 0.90));
        AddCheckItem(opItem, "70% Liquid Glass", _opacity is >= 0.58 and < 0.80, () => OpacityChangeRequested?.Invoke(WidgetKind, 0.70));
        AddCheckItem(opItem, "45% Clear Glass", _opacity < 0.58, () => OpacityChangeRequested?.Invoke(WidgetKind, 0.45));
        menu.Items.Add(opItem);

        menu.Items.Add(new Separator());
        AddCheckItem(menu, "Lock Position & Size", _locked, () => LockToggleRequested?.Invoke(WidgetKind, !_locked));
        AddCheckItem(menu, "Always on Top", _topmost, () => TopmostToggleRequested?.Invoke(WidgetKind, !_topmost));
        menu.Items.Add(new Separator());

        var openItem = new MenuItem { Header = "Open in DayOne  ↗" };
        openItem.Click += (_, _) => OpenRouteRequested?.Invoke(DesktopWidgetViewBuilder.GetRouteForKind(WidgetKind));
        menu.Items.Add(openItem);

        var removeItem = new MenuItem { Header = "Remove Widget" };
        removeItem.Click += (_, _) => HideRequested?.Invoke(WidgetKind);
        menu.Items.Add(removeItem);
        return menu;
    }

    private static void AddCheckItem(ItemsControl parent, string label, bool checkedState, Action onClick)
    {
        var mi = new MenuItem { Header = checkedState ? $"✓  {label}" : $"     {label}" };
        mi.Click += (_, _) => onClick();
        parent.Items.Add(mi);
    }

    // ── Drag, Snap & Resize ─────────────────────────────────────────────────

    private void OnCardPointerEntered(object? sender, PointerEventArgs e)
    {
        _isHovered = true;
        UpdateChromeVisibility();
    }

    private void OnCardPointerExited(object? sender, PointerEventArgs e)
    {
        _isHovered = false;
        UpdateChromeVisibility();
    }

    private void OnDragPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        // Let interactive child buttons & resize grip handle their own clicks
        if (e.Source is Control c && IsInteractiveControl(c)) return;
        _pressOrigin = e.GetPosition(RootCard);
        _dragStartScreenPt = RootCard.PointToScreen(_pressOrigin);
        _dragStartWinPos = Position;
        _pressPending = true;
        _didStartDrag = false;
        e.Pointer.Capture(RootCard);
    }

    private void OnDragMoved(object? sender, PointerEventArgs e)
    {
        if ((!_pressPending && !_didStartDrag) || _locked) return;
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            _pressPending = false;
            _didStartDrag = false;
            e.Pointer.Capture(null);
            return;
        }
        var curScreen = RootCard.PointToScreen(e.GetPosition(RootCard));
        int dx = curScreen.X - _dragStartScreenPt.X;
        int dy = curScreen.Y - _dragStartScreenPt.Y;
        if (!_didStartDrag)
        {
            var localDelta = e.GetPosition(RootCard) - _pressOrigin;
            if (Math.Abs(localDelta.X) < 6 && Math.Abs(localDelta.Y) < 6)
                return;
            _didStartDrag = true;
            _pressPending = false;
        }
        Position = new PixelPoint(_dragStartWinPos.X + dx, _dragStartWinPos.Y + dy);
    }

    private void OnDragReleased(object? sender, PointerReleasedEventArgs e)
    {
        e.Pointer.Capture(null);
        if (_pressPending && !_didStartDrag)
        {
            _pressPending = false;
            OpenRouteRequested?.Invoke(DesktopWidgetViewBuilder.GetRouteForKind(WidgetKind));
            return;
        }
        if (_didStartDrag)
        {
            _didStartDrag = false;
            SnapAndPersistPosition();
        }
    }

    private void OnResizeGripPressed(object? sender, PointerPressedEventArgs e)
    {
        if (_locked) return;
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        e.Handled = true;
        BeginResizeDrag(WindowEdge.SouthEast, e);
    }

    private void OnNativePositionChanged(object? sender, PixelPointEventArgs e)
    {
        if (_locked) return;
        _posSaveTimer ??= new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
        _posSaveTimer.Stop();
        _posSaveTimer.Tick -= OnPosSaveTick;
        _posSaveTimer.Tick += OnPosSaveTick;
        _posSaveTimer.Start();
    }

    private void OnPosSaveTick(object? sender, EventArgs e)
    {
        _posSaveTimer?.Stop();
        SnapAndPersistPosition();
    }

    private void SnapAndPersistPosition()
    {
        if (_locked) return;
        int snappedX = (int)(Math.Round(Position.X / 16.0) * 16);
        int snappedY = (int)(Math.Round(Position.Y / 16.0) * 16);
        try
        {
            var scr = Screens.ScreenFromWindow(this) ?? Screens.Primary;
            if (scr != null)
            {
                var wa = scr.WorkingArea;
                var scale = scr.Scaling <= 0 ? 1.0 : scr.Scaling;
                int wPx = (int)Math.Round(Width * scale);
                int hPx = (int)Math.Round(Height * scale);
                snappedX = Math.Clamp(snappedX, wa.X, Math.Max(wa.X, wa.X + wa.Width - wPx));
                snappedY = Math.Clamp(snappedY, wa.Y, Math.Max(wa.Y, wa.Y + wa.Height - hPx));
            }
        }
        catch { }
        WidgetPositionChanged?.Invoke(WidgetKind, snappedX, snappedY);
    }

    private void OnNativeSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        if (e.NewSize.Width < 170 || e.NewSize.Height < 170) return;
        var nextPreset = DesktopWidgetViewBuilder.InferSizePreset(e.NewSize.Width, e.NewSize.Height);
        if (nextPreset != _sizePreset)
        {
            _sizePreset = nextPreset;
            RenderSnapshot(_lastSnapshot);
        }

        _resizeSaveTimer ??= new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        _resizeSaveTimer.Stop();
        _resizeSaveTimer.Tick -= OnResizeSaveTick;
        _resizeSaveTimer.Tick += OnResizeSaveTick;
        _resizeSaveTimer.Start();
    }

    private void OnResizeSaveTick(object? sender, EventArgs e)
    {
        _resizeSaveTimer?.Stop();
        WidgetResized?.Invoke(WidgetKind, (int)Math.Round(Width), (int)Math.Round(Height));
        RootCard.ContextMenu = BuildContextMenu();
    }

    private static bool IsInteractiveControl(Control c)
    {
        Control? cur = c;
        while (cur != null)
        {
            if (cur is Button or TextBox or CheckBox or ToggleSwitch or Slider)
                return true;
            if (cur.Name == "ResizeGrip")
                return true;
            cur = cur.Parent as Control;
        }
        return false;
    }
}
