using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Daily.Linux.Controls;
using Daily.Linux.Services;
using Daily.Models;
using Microsoft.Extensions.DependencyInjection;

namespace Daily.Linux.Views;

/// <summary>
/// Polished Orbit Constellation, Continuity Inbox &amp; Multi-Cam Director Studio.
/// </summary>
public partial class OrbitView : UserControl
{
    private readonly LinuxOrbitConstellationService _orbit;
    private readonly LinuxSystemControlService _sysControl;
    private readonly LinuxMultiCamService _multiCam;
    private AppUiSkin _skin = AppUiSkin.LiquidGlass;
    private string _activeTab = "fleet"; // "fleet" | "inbox" | "cam"
    private bool _suppressVolumeEvent;
    private bool _isRefreshing;
    private bool? _isCompact;
    private string? _lastRenderedToast;
    private string? _preferredMediaDeviceKey;
    private Bitmap? _previewBitmap;
    private DispatcherTimer? _toastTimer;

    public event Action? NavigateBackRequested;
    public event Action<string, string>? OpenInPrismRequested;
    public event Action<string, string>? SendToTagdosRequested;

    public OrbitView()
    {
        InitializeComponent();
        _orbit = App.Services.GetRequiredService<LinuxOrbitConstellationService>();
        _sysControl = App.Services.GetRequiredService<LinuxSystemControlService>();
        _multiCam = App.Services.GetRequiredService<LinuxMultiCamService>();

        _orbit.StateChanged += () => Dispatcher.UIThread.Post(RenderOrbitState);
        _orbit.CameraOfferReceived += (sid, host, port, tok) => Dispatcher.UIThread.Post(() =>
        {
            var uid = App.Services.GetRequiredService<LinuxAuthService>().CurrentUserId;
            if (string.IsNullOrWhiteSpace(uid)) return;
            _multiCam.StartOrbitTcpIngest(sid, host, port, tok, LinuxMultiCamService.DeriveLanAuthToken(uid));
        });
        _multiCam.StateChanged += () => Dispatcher.UIThread.Post(RenderMultiCamState);
        _multiCam.PreviewFrameReceived += jpeg => Dispatcher.UIThread.Post(() =>
        {
            try
            {
                using var ms = new MemoryStream(jpeg);
                var next = new Bitmap(ms);
                var prev = _previewBitmap;
                CamPreviewImage.Source = next;
                _previewBitmap = next;
                prev?.Dispose();
                CamPreviewHintPanel.IsVisible = false;
                OnAirBadge.Background = new SolidColorBrush(Color.Parse("#CCFF3B30"));
                OnAirDot.Fill = Brushes.White;
                OnAirText.Text = "ON AIR";
            }
            catch { }
        });
        Unloaded += (_, _) =>
        {
            CamPreviewImage.Source = null;
            _previewBitmap?.Dispose();
            _previewBitmap = null;
        };

        MountIcons();
        RenderModeTabs();
        SizeChanged += (_, e) => ApplyResponsiveLayout(e.NewSize.Width);
    }

    private void ApplyResponsiveLayout(double width)
    {
        bool compact = width > 0 && width < 820;
        if (_isCompact == compact) return;
        _isCompact = compact;

        if (compact)
        {
            FleetOuterScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            FleetLocalScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
            FleetListScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
            FleetTabPanel.ColumnDefinitions = new ColumnDefinitions("*");
            FleetTabPanel.RowDefinitions = new RowDefinitions("Auto,Auto");
            FleetTabPanel.ColumnSpacing = 0;
            FleetTabPanel.RowSpacing = 12;
            Grid.SetColumn(FleetCard, 0); Grid.SetRow(FleetCard, 0);
            Grid.SetColumn(FleetLocalScroll, 0); Grid.SetRow(FleetLocalScroll, 1);

            InboxOuterScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            DropsListScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
            InboxTabPanel.ColumnDefinitions = new ColumnDefinitions("*");
            InboxTabPanel.RowDefinitions = new RowDefinitions("Auto,Auto");
            InboxTabPanel.ColumnSpacing = 0;
            InboxTabPanel.RowSpacing = 12;
            Grid.SetColumn(DropComposerCard, 0); Grid.SetRow(DropComposerCard, 0);
            Grid.SetColumn(DropsListCard, 0); Grid.SetRow(DropsListCard, 1);

            CamOuterScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            CamControlsScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
            CamTabPanel.ColumnDefinitions = new ColumnDefinitions("*");
            CamTabPanel.RowDefinitions = new RowDefinitions("Auto,Auto");
            CamTabPanel.ColumnSpacing = 0;
            CamTabPanel.RowSpacing = 12;
            PreviewCard.Height = 230;
            Grid.SetColumn(PreviewCard, 0); Grid.SetRow(PreviewCard, 0);
            Grid.SetColumn(CamControlsScroll, 0); Grid.SetRow(CamControlsScroll, 1);
        }
        else
        {
            FleetOuterScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
            FleetLocalScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            FleetListScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            FleetTabPanel.ColumnDefinitions = new ColumnDefinitions("340,*");
            FleetTabPanel.RowDefinitions = new RowDefinitions("*");
            FleetTabPanel.ColumnSpacing = 14;
            FleetTabPanel.RowSpacing = 0;
            Grid.SetColumn(FleetLocalScroll, 0); Grid.SetRow(FleetLocalScroll, 0);
            Grid.SetColumn(FleetCard, 1); Grid.SetRow(FleetCard, 0);

            InboxOuterScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
            DropsListScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            InboxTabPanel.ColumnDefinitions = new ColumnDefinitions("340,*");
            InboxTabPanel.RowDefinitions = new RowDefinitions("*");
            InboxTabPanel.ColumnSpacing = 14;
            InboxTabPanel.RowSpacing = 0;
            Grid.SetColumn(DropComposerCard, 0); Grid.SetRow(DropComposerCard, 0);
            Grid.SetColumn(DropsListCard, 1); Grid.SetRow(DropsListCard, 0);

            CamOuterScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
            CamControlsScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            CamTabPanel.ColumnDefinitions = new ColumnDefinitions("340,*");
            CamTabPanel.RowDefinitions = new RowDefinitions("*");
            CamTabPanel.ColumnSpacing = 14;
            CamTabPanel.RowSpacing = 0;
            PreviewCard.Height = double.NaN;
            Grid.SetColumn(CamControlsScroll, 0); Grid.SetRow(CamControlsScroll, 0);
            Grid.SetColumn(PreviewCard, 1); Grid.SetRow(PreviewCard, 0);
        }
    }

    private void MountIcons()
    {
        var white = Brushes.White;
        var cyan = new SolidColorBrush(Color.Parse("#38BDF8"));
        var green = new SolidColorBrush(Color.Parse("#34D399"));
        BackBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.ChevronLeft, 14, white, 2.2);
        HeaderIconHost.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Orbit, 20, cyan, 1.9);
        RefreshBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Refresh, 13.5, new SolidColorBrush(Color.Parse("#C8D8EA")), 1.9);
        MediaPrevBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.SkipPrev, 14, white, 1.9);
        MediaPlayBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Play, 17, white, 2.0);
        MediaNextBtn.Content = VectorIcons.CreateStrokeIcon(VectorIcons.SkipNext, 14, white, 1.9);
        AudioIconHost.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Volume, 14, green, 1.9);
        CamIconHost.Content = VectorIcons.CreateStrokeIcon(VectorIcons.Radio, 34, new SolidColorBrush(Color.Parse("#6638BDF8")), 1.6);
    }

    public async Task EnsureLoadedAsync()
    {
        try
        {
            if (Dispatcher.UIThread.CheckAccess())
                LocalDeviceKeyText.Text = $"{_orbit.LocalDisplayName} · {_orbit.LocalDeviceKey}";
            else
                Dispatcher.UIThread.Post(() => LocalDeviceKeyText.Text = $"{_orbit.LocalDisplayName} · {_orbit.LocalDeviceKey}");

            await RefreshAllAsync(forceReconnect: !_orbit.IsConnected, showSuccessToast: false);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[OrbitView] EnsureLoaded error: {ex}");
            ShowToast($"Orbit warning: {ex.Message}");
        }
    }

    public void ApplySkin(AppUiSkin skin)
    {
        _skin = skin;
        var cards = new[] { LocalMediaCard, LocalAudioCard, LocalPowerCard, FleetCard, DropComposerCard, DropsListCard, ObsCard, AvahiCard, StreamInputCard, V4l2Card, PreviewCard };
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
        if (skin.IsLcars())
        {
            var lp = LcarsPalette.ForSkin(skin);
            FleetNowPlayingBanner.Background = new SolidColorBrush(lp.SurfaceElevated);
            FleetNowPlayingBanner.BorderBrush = new SolidColorBrush(lp.Primary);
            FleetNpSourceText.Foreground = new SolidColorBrush(lp.Primary);
        }
        else
        {
            FleetNowPlayingBanner.Background = new SolidColorBrush(Color.Parse("#1E00E5FF"));
            FleetNowPlayingBanner.BorderBrush = new SolidColorBrush(Color.Parse("#5500E5FF"));
            FleetNpSourceText.Foreground = new SolidColorBrush(Color.Parse("#7DD3FC"));
        }
        RenderModeTabs();
    }

    private void RenderModeTabs()
    {
        ModeTabsPanel.Children.Clear();
        int drops = _orbit.IncomingDrops.Count;
        var defs = new (string Id, string Label, int Badge)[]
        {
            ("fleet", "Constellation", 0),
            ("inbox", "Continuity Inbox", drops),
            ("cam", "Multi-Cam Director", 0)
        };
        var lp = LcarsPalette.ForSkin(_skin);
        bool isLcars = _skin.IsLcars();

        foreach (var (id, label, badge) in defs)
        {
            bool active = _activeTab == id;
            var sp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(new TextBlock
            {
                Text = label,
                FontSize = 12,
                FontWeight = active ? FontWeight.Bold : FontWeight.Medium,
                Foreground = active ? (isLcars ? Brushes.Black : Brushes.White) : new SolidColorBrush(Color.Parse("#A8BDD3"))
            });
            if (badge > 0)
            {
                sp.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(5, 1),
                    Background = new SolidColorBrush(Color.Parse(active ? "#33000000" : "#3334D399")),
                    Child = new TextBlock { Text = badge.ToString(), FontSize = 10, FontWeight = FontWeight.Bold, Foreground = Brushes.White }
                });
            }

            var btn = new Button
            {
                Content = sp,
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(13, 5),
                Background = active ? (isLcars ? new SolidColorBrush(lp.Primary) : new SolidColorBrush(Color.Parse("#4400E5FF"))) : Brushes.Transparent,
                BorderThickness = new Thickness(0)
            };
            btn.Click += (_, _) =>
            {
                _activeTab = id;
                FleetOuterScroll.IsVisible = id == "fleet";
                InboxOuterScroll.IsVisible = id == "inbox";
                CamOuterScroll.IsVisible = id == "cam";
                if (id == "cam") RenderMultiCamState();
                RenderModeTabs();
            };
            ModeTabsPanel.Children.Add(btn);
        }
    }

    private async Task RefreshAllAsync(bool forceReconnect = false, bool showSuccessToast = false)
    {
        if (_isRefreshing) return;
        _isRefreshing = true;
        Dispatcher.UIThread.Post(() =>
        {
            RefreshBtn.IsEnabled = false;
            RefreshBtn.Opacity = 0.55;
        });
        try
        {
            var resyncTask = _orbit.ForceResyncPresenceAsync(forceReconnect);
            await resyncTask.WaitAsync(TimeSpan.FromSeconds(18)).ConfigureAwait(false);
            var refreshTask = _orbit.RefreshFleetAndDropsAsync();
            await refreshTask.WaitAsync(TimeSpan.FromSeconds(15)).ConfigureAwait(false);
            await RefreshLocalHardwareAsync().ConfigureAwait(false);
            Dispatcher.UIThread.Post(() =>
            {
                RenderOrbitState();
                RenderMultiCamState();
                if (showSuccessToast && string.IsNullOrWhiteSpace(_orbit.LastToast))
                {
                    var onlineCount = _orbit.FleetDevices.Count(d => d.IsOnline);
                    ShowToast($"Synced · {onlineCount} online");
                }
            });
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[OrbitView] Refresh error: {ex}");
            ShowToast($"Refresh warning: {ex.Message}");
        }
        finally
        {
            _isRefreshing = false;
            Dispatcher.UIThread.Post(() =>
            {
                RefreshBtn.IsEnabled = true;
                RefreshBtn.Opacity = 1.0;
            });
        }
    }

    private async Task RefreshLocalHardwareAsync()
    {
        try
        {
            var players = await _sysControl.GetActivePlayersAsync().ConfigureAwait(false);
            var active = players.FirstOrDefault();
            var audio = await _sysControl.GetAudioStateAsync().ConfigureAwait(false);
            var bat = await _sysControl.GetBatteryStatusAsync().ConfigureAwait(false);

            Dispatcher.UIThread.Post(() =>
            {
                if (active != null)
                {
                    MediaTitleText.Text = string.IsNullOrWhiteSpace(active.Title) ? $"{active.Identity} ({active.PlaybackStatus})" : active.Title;
                    MediaArtistText.Text = $"{active.Identity} · {active.PlaybackStatus}" + (string.IsNullOrWhiteSpace(active.Artist) ? "" : $" · {active.Artist}");
                }
                else
                {
                    MediaTitleText.Text = "No active MPRIS2 player";
                    MediaArtistText.Text = "Open Spotify, Chrome, Firefox, or VLC";
                }

                _suppressVolumeEvent = true;
                VolumeSlider.Value = Math.Clamp(audio.VolumePct, 0, 100);
                _suppressVolumeEvent = false;
                AudioPctText.Text = audio.IsMuted ? "MUTED" : $"{audio.VolumePct}%";
                MuteBtn.Content = audio.IsMuted ? "Unmute" : "Mute";

                LocalBatteryText.Text = bat.Summary;
                var pctMatch = System.Text.RegularExpressions.Regex.Match(bat.Summary ?? "", @"(\d{1,3})%");
                if (pctMatch.Success && int.TryParse(pctMatch.Groups[1].Value, out var pct))
                {
                    LocalBatteryBar.Width = Math.Clamp(pct, 4, 100) * 3.0;
                    LocalBatteryBar.Background = new SolidColorBrush(Color.Parse(pct < 20 ? "#FF453A" : (pct < 45 ? "#FBBF24" : "#34D399")));
                }
            });
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[OrbitView] Local hardware warning: {ex.Message}");
        }
    }

    private void RenderOrbitState()
    {
        if (!Dispatcher.UIThread.CheckAccess())
        {
            Dispatcher.UIThread.Post(RenderOrbitState);
            return;
        }
        try
        {
        ConnBadgeText.Text = _orbit.IsConnected ? "Realtime Live" : "Offline / REST";
        ConnDot.Fill = new SolidColorBrush(Color.Parse(_orbit.IsConnected ? "#34D399" : "#64748B"));
        if (!string.IsNullOrWhiteSpace(_orbit.LastToast) && !string.Equals(_orbit.LastToast, _lastRenderedToast, StringComparison.Ordinal))
        {
            _lastRenderedToast = _orbit.LastToast;
            ShowToast(_orbit.LastToast);
        }
        RenderModeTabs();

        var previousTarget = (DropTargetCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString();
        DropTargetCombo.Items.Clear();
        var allItem = new ComboBoxItem { Content = "All Devices", Tag = "all" };
        DropTargetCombo.Items.Add(allItem);
        ComboBoxItem selectedItem = allItem;
        foreach (var d in _orbit.FleetDevices.Where(d => !d.IsLocalDevice))
        {
            var ci = new ComboBoxItem { Content = $"{d.DisplayName} ({d.Platform})", Tag = d.DeviceKey };
            DropTargetCombo.Items.Add(ci);
            if (!string.IsNullOrWhiteSpace(previousTarget) && string.Equals(previousTarget, d.DeviceKey, StringComparison.OrdinalIgnoreCase))
                selectedItem = ci;
        }
        DropTargetCombo.SelectedItem = selectedItem;

        var totalDevices = _orbit.FleetDevices.Count;
        var onlineDevices = _orbit.FleetDevices.Count(d => d.IsOnline);
        FleetCountText.Text = $"{totalDevices} device{(totalDevices == 1 ? "" : "s")} · {onlineDevices} online";
        RenderFleetNowPlayingBanner();
        FleetListPanel.Children.Clear();
        if (_orbit.FleetDevices.Count == 0)
        {
            FleetListPanel.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(18),
                Background = new SolidColorBrush(Color.Parse("#10FFFFFF")),
                Child = new TextBlock
                {
                    Text = "No Orbit devices found yet. Sign in to Supabase to discover your iPhone, Mac, Pixel, Fold, Windows, Linux, and Watches.",
                    FontSize = 12.5,
                    Foreground = new SolidColorBrush(Color.Parse("#9FB3C8")),
                    TextWrapping = TextWrapping.Wrap
                }
            });
        }
        else
        {
            foreach (var d in _orbit.FleetDevices)
            {
                var dotHex = d.IsOnline ? "#34D399" : "#64748B";
                var batPct = d.BatteryPct;
                var batHex = !batPct.HasValue ? "#64748B" : (batPct.Value < 20 ? "#FF453A" : (batPct.Value < 45 ? "#FBBF24" : "#34D399"));

                var header = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 8 };
                header.Children.Add(new Ellipse { Width = 9, Height = 9, Fill = new SolidColorBrush(Color.Parse(dotHex)), VerticalAlignment = VerticalAlignment.Center });
                var titleStack = new StackPanel { Spacing = 1 };
                var nameRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7, VerticalAlignment = VerticalAlignment.Center };
                nameRow.Children.Add(new TextBlock { Text = d.DisplayName, FontSize = 14.5, FontWeight = FontWeight.Bold, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center });
                if (d.IsLocalDevice)
                {
                    nameRow.Children.Add(new Border
                    {
                        CornerRadius = new CornerRadius(6),
                        Padding = new Thickness(6, 1.5),
                        Background = new SolidColorBrush(Color.Parse("#2B38BDF8")),
                        BorderBrush = new SolidColorBrush(Color.Parse("#6638BDF8")),
                        BorderThickness = new Thickness(1),
                        VerticalAlignment = VerticalAlignment.Center,
                        Child = new TextBlock { Text = "THIS DEVICE", FontSize = 9, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(Color.Parse("#7DD3FC")), LetterSpacing = 0.4 }
                    });
                }
                titleStack.Children.Add(nameRow);
                titleStack.Children.Add(new TextBlock { Text = $"{d.Platform} · {d.State.DisplayLabel()}" + (!string.IsNullOrWhiteSpace(d.ActiveModule) ? $" · {d.ActiveModule}" : ""), FontSize = 11, Foreground = new SolidColorBrush(Color.Parse("#9FB3C8")) });
                Grid.SetColumn(titleStack, 1); header.Children.Add(titleStack);

                if (batPct.HasValue)
                {
                    var batStack = new StackPanel { Spacing = 3, VerticalAlignment = VerticalAlignment.Center, MinWidth = 74 };
                    batStack.Children.Add(new TextBlock { Text = $"{batPct}% {d.BatteryState}", FontSize = 10.5, FontWeight = FontWeight.SemiBold, Foreground = new SolidColorBrush(Color.Parse(batHex)), HorizontalAlignment = HorizontalAlignment.Right });
                    batStack.Children.Add(new Border
                    {
                        Height = 5,
                        Width = 74,
                        CornerRadius = new CornerRadius(2.5),
                        Background = new SolidColorBrush(Color.Parse("#22FFFFFF")),
                        ClipToBounds = true,
                        Child = new Border { Width = Math.Clamp(batPct.Value, 4, 100) * 0.74, HorizontalAlignment = HorizontalAlignment.Left, Background = new SolidColorBrush(Color.Parse(batHex)), CornerRadius = new CornerRadius(2.5) }
                    });
                    Grid.SetColumn(batStack, 2); header.Children.Add(batStack);
                }

                var cardContent = new StackPanel { Spacing = 10, Children = { header } };
                if (d.NowPlaying?.HasContent == true)
                {
                    var npTag = d.NowPlaying.IsPlaying ? "♪" : "⏸";
                    var appSuffix = !string.IsNullOrWhiteSpace(d.NowPlaying.App) ? $" · {d.NowPlaying.App}" : "";
                    cardContent.Children.Add(new Border
                    {
                        CornerRadius = new CornerRadius(8),
                        Padding = new Thickness(9, 5),
                        Background = new SolidColorBrush(Color.Parse(d.NowPlaying.IsPlaying ? "#1D00E5FF" : "#12FFFFFF")),
                        Child = new TextBlock
                        {
                            Text = $"{npTag} {d.NowPlaying.DisplayLine}{appSuffix}",
                            FontSize = 11,
                            FontWeight = FontWeight.SemiBold,
                            Foreground = new SolidColorBrush(Color.Parse(d.NowPlaying.IsPlaying ? "#BAE6FD" : "#CBD5E1")),
                            TextTrimming = TextTrimming.CharacterEllipsis
                        }
                    });
                }
                if (!d.IsLocalDevice)
                {
                    var actions = new WrapPanel { Orientation = Orientation.Horizontal };
                    actions.Children.Add(MakeActionChip("Nudge", async () => await _orbit.SendCommandAsync(d.DeviceKey, "haptic_nudge")));
                    actions.Children.Add(MakeActionChip("Find Ring", async () => await _orbit.SendCommandAsync(d.DeviceKey, "find_ping")));
                    actions.Children.Add(MakeActionChip("Veil", async () =>
                    {
                        bool nextEnabled = !LinuxSettingsService.Load().LoreenVeilEnabled;
                        await _orbit.SendCommandAsync(d.DeviceKey, "loreen_veil_set", new() { ["enabled"] = nextEnabled ? "true" : "false" });
                    }));
                    if (d.Capabilities.CanMedia)
                    {
                        actions.Children.Add(MakeActionChip("⏮", async () => await _orbit.SendCommandAsync(d.DeviceKey, "media_toggle", new() { ["op"] = "previous" })));
                        actions.Children.Add(MakeActionChip("⏯", async () => await _orbit.SendCommandAsync(d.DeviceKey, "media_toggle", new() { ["op"] = "play_pause" })));
                        actions.Children.Add(MakeActionChip("⏭", async () => await _orbit.SendCommandAsync(d.DeviceKey, "media_toggle", new() { ["op"] = "next" })));
                    }
                    if (d.Capabilities.CanVolume)
                    {
                        actions.Children.Add(MakeActionChip("Vol -", async () => await _orbit.SendCommandAsync(d.DeviceKey, "volume_set", new() { ["delta"] = "-10" })));
                        actions.Children.Add(MakeActionChip(d.Capabilities.IsMuted == true ? "Unmute" : "Mute", async () => await _orbit.SendCommandAsync(d.DeviceKey, "volume_set", new() { ["muted"] = "toggle" })));
                        actions.Children.Add(MakeActionChip("Vol +", async () => await _orbit.SendCommandAsync(d.DeviceKey, "volume_set", new() { ["delta"] = "10" })));
                    }
                    if (d.Capabilities.CanLock)
                        actions.Children.Add(MakeActionChip("Lock", async () => await _orbit.SendCommandAsync(d.DeviceKey, "lock_device")));
                    actions.Children.Add(MakeActionChip("Drop →", () =>
                    {
                        _activeTab = "inbox";
                        FleetOuterScroll.IsVisible = false; InboxOuterScroll.IsVisible = true; CamOuterScroll.IsVisible = false;
                        RenderModeTabs();
                        foreach (var item in DropTargetCombo.Items)
                        {
                            if (item is ComboBoxItem ci && ci.Tag?.ToString() == d.DeviceKey)
                            { DropTargetCombo.SelectedItem = ci; break; }
                        }
                    }));
                    cardContent.Children.Add(actions);
                }

                FleetListPanel.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(14),
                    Padding = new Thickness(14, 12),
                    Background = new SolidColorBrush(Color.Parse(d.IsLocalDevice ? "#1B38BDF8" : "#14FFFFFF")),
                    BorderBrush = new SolidColorBrush(Color.Parse(d.IsLocalDevice ? "#6638BDF8" : (d.IsOnline ? "#4434D399" : "#22FFFFFF"))),
                    BorderThickness = new Thickness(1),
                    Child = cardContent
                });
            }
        }

        // Drops list
        DropsListPanel.Children.Clear();
        if (_orbit.IncomingDrops.Count == 0)
        {
            DropsListPanel.Children.Add(new TextBlock { Text = "Inbox empty — no pending 24h drops.", FontSize = 12.5, Foreground = new SolidColorBrush(Color.Parse("#9FB3C8")) });
        }
        else
        {
            foreach (var drop in _orbit.IncomingDrops)
            {
                var btns = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5 };
                if (!string.IsNullOrWhiteSpace(drop.Url))
                    btns.Children.Add(MakeActionChip("Open in Prism", () => OpenInPrismRequested?.Invoke(drop.Url!, drop.Title ?? drop.Url!)));
                btns.Children.Add(MakeActionChip("Copy", async () =>
                {
                    var text = !string.IsNullOrWhiteSpace(drop.Url) ? drop.Url! : (drop.ContentText ?? drop.Title ?? "");
                    await LinuxClipboardHelper.SetTextUtf8Async(TopLevel.GetTopLevel(this), text);
                    ShowToast("Copied drop content");
                }));
                btns.Children.Add(MakeActionChip("→ TagDoS", () =>
                {
                    var body = !string.IsNullOrWhiteSpace(drop.ContentText) ? drop.ContentText! : (drop.Url ?? "");
                    SendToTagdosRequested?.Invoke(drop.Title ?? drop.DisplayTypeLabel, body);
                }));
                btns.Children.Add(MakeActionChip("Dismiss", async () => await _orbit.ConsumeDropAsync(drop.Id)));

                DropsListPanel.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(12),
                    Padding = new Thickness(12, 10),
                    Background = new SolidColorBrush(Color.Parse("#14FFFFFF")),
                    BorderBrush = new SolidColorBrush(Color.Parse("#22FFFFFF")),
                    BorderThickness = new Thickness(1),
                    Child = new StackPanel
                    {
                        Spacing = 5,
                        Children =
                        {
                            new TextBlock { Text = $"{drop.DisplayTypeLabel} · from {drop.SourceDeviceName}", FontSize = 10.5, FontWeight = FontWeight.Bold, Foreground = new SolidColorBrush(Color.Parse("#38BDF8")) },
                            new TextBlock { Text = drop.DisplayPreview, FontSize = 12.5, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap },
                            btns
                        }
                    }
                });
            }
        }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[OrbitView] RenderOrbitState warning: {ex.Message}");
        }
    }

    private void RenderMultiCamState()
    {
        if (!Dispatcher.UIThread.CheckAccess())
        {
            Dispatcher.UIThread.Post(RenderMultiCamState);
            return;
        }
        bool running = _multiCam.IsServerRunning && _multiCam.ActiveObsUrl != null;
        ObsUrlText.Text = running ? _multiCam.ActiveObsUrl! : "Stopped (127.0.0.1:19847)";
        ObsStatusBadge.Text = running ? "LIVE" : "IDLE";
        ObsStatusBadge.Foreground = new SolidColorBrush(Color.Parse(running ? "#34D399" : "#9FB3C8"));
        ObsStatusPill.Background = new SolidColorBrush(Color.Parse(running ? "#2834D399" : "#22FFFFFF"));

        var v4 = _multiCam.ProbeV4l2Loopback();
        V4l2StatusText.Text =
            $"v4l2loopback: {(v4.ModuleLoaded ? "LOADED" : "not loaded")} · ffmpeg: {(v4.HasFfmpeg ? "YES" : "NO")}\n" +
            $"Devices: {(v4.VideoDevices.Count == 0 ? "none" : string.Join(", ", v4.VideoDevices))}" +
            (v4.BridgeRunning ? $"\nBridge ACTIVE → {v4.ActiveDevice}" : "");

        if (!string.IsNullOrWhiteSpace(_multiCam.LastStatus))
            ShowToast(_multiCam.LastStatus);
    }

    private void ResetMonitorStandby()
    {
        CamPreviewImage.Source = null;
        _previewBitmap?.Dispose();
        _previewBitmap = null;
        CamPreviewHintPanel.IsVisible = true;
        OnAirBadge.Background = new SolidColorBrush(Color.Parse("#88334155"));
        OnAirDot.Fill = new SolidColorBrush(Color.Parse("#94A3B8"));
        OnAirText.Text = "STANDBY";
    }

    private static Button MakeActionChip(string label, Func<Task> action)
    {
        var b = new Button { Content = label, FontSize = 11, Padding = new Thickness(9, 4), Margin = new Thickness(0, 0, 5, 5), CornerRadius = new CornerRadius(9), Background = new SolidColorBrush(Color.Parse("#1AFFFFFF")), BorderBrush = new SolidColorBrush(Color.Parse("#24FFFFFF")), BorderThickness = new Thickness(1), Foreground = Brushes.White };
        b.Click += async (_, _) => await action();
        return b;
    }

    private static Button MakeActionChip(string label, Action action)
    {
        var b = new Button { Content = label, FontSize = 11, Padding = new Thickness(9, 4), Margin = new Thickness(0, 0, 5, 5), CornerRadius = new CornerRadius(9), Background = new SolidColorBrush(Color.Parse("#1AFFFFFF")), BorderBrush = new SolidColorBrush(Color.Parse("#24FFFFFF")), BorderThickness = new Thickness(1), Foreground = Brushes.White };
        b.Click += (_, _) => action();
        return b;
    }

    private void OnBackClick(object? sender, RoutedEventArgs e) => NavigateBackRequested?.Invoke();
    private async void OnRefreshClick(object? sender, RoutedEventArgs e)
    {
        try { await RefreshAllAsync(forceReconnect: true, showSuccessToast: true); }
        catch (Exception ex) { Console.Error.WriteLine($"[OrbitView] OnRefreshClick error: {ex}"); ShowToast($"Refresh warning: {ex.Message}"); }
    }

    private async void OnMediaPrevClick(object? sender, RoutedEventArgs e)
    {
        try { ShowToast((await _sysControl.SendMediaCommandAsync("prev")).Message); await RefreshLocalHardwareAsync(); _ = _orbit.NotifyLocalMediaChangedAsync(); }
        catch (Exception ex) { ShowToast($"Media error: {ex.Message}"); }
    }
    private async void OnMediaPlayPauseClick(object? sender, RoutedEventArgs e)
    {
        try { ShowToast((await _sysControl.SendMediaCommandAsync("playpause")).Message); await RefreshLocalHardwareAsync(); _ = _orbit.NotifyLocalMediaChangedAsync(); }
        catch (Exception ex) { ShowToast($"Media error: {ex.Message}"); }
    }
    private async void OnMediaNextClick(object? sender, RoutedEventArgs e)
    {
        try { ShowToast((await _sysControl.SendMediaCommandAsync("next")).Message); await RefreshLocalHardwareAsync(); _ = _orbit.NotifyLocalMediaChangedAsync(); }
        catch (Exception ex) { ShowToast($"Media error: {ex.Message}"); }
    }

    private void RenderFleetNowPlayingBanner()
    {
        var activeList = _orbit.FleetDevices.Where(d => d.IsOnline && d.NowPlaying?.HasContent == true).ToList();
        var target = OrbitConstellationEngine.SelectActiveMediaDevice(_orbit.FleetDevices, _preferredMediaDeviceKey);
        if (target == null || target.NowPlaying == null)
        {
            FleetNowPlayingBanner.IsVisible = false;
            return;
        }

        _preferredMediaDeviceKey = target.DeviceKey;
        var np = target.NowPlaying;
        var appPart = !string.IsNullOrWhiteSpace(np.App) ? $"{np.App} on " : "";
        FleetNpSourceText.Text = $"{(np.IsPlaying ? "NOW PLAYING" : "PAUSED")} · {appPart}{target.DisplayName}".ToUpperInvariant();
        FleetNpTitleText.Text = np.DisplayLine;
        FleetNpSwitchBtn.IsVisible = activeList.Count > 1;

        FleetNpControlsPanel.Children.Clear();
        FleetNpControlsPanel.Children.Add(MakeActionChip("⏮", async () => await DispatchMediaAsync(target, "previous")));
        FleetNpControlsPanel.Children.Add(MakeActionChip(np.IsPlaying ? "⏸ Pause" : "▶ Play", async () => await DispatchMediaAsync(target, "play_pause")));
        FleetNpControlsPanel.Children.Add(MakeActionChip("⏭", async () => await DispatchMediaAsync(target, "next")));
        if (target.Capabilities.CanVolume)
        {
            FleetNpControlsPanel.Children.Add(MakeActionChip("Vol -", async () => await DispatchVolumeAsync(target, delta: -10, muteToggle: false)));
            FleetNpControlsPanel.Children.Add(MakeActionChip(target.Capabilities.IsMuted == true ? "Unmute" : "Mute", async () => await DispatchVolumeAsync(target, delta: 0, muteToggle: true)));
            FleetNpControlsPanel.Children.Add(MakeActionChip("Vol +", async () => await DispatchVolumeAsync(target, delta: 10, muteToggle: false)));
        }
        FleetNowPlayingBanner.IsVisible = true;
    }

    private void OnCycleFleetMediaClick(object? sender, RoutedEventArgs e)
    {
        var activeList = _orbit.FleetDevices.Where(d => d.IsOnline && d.NowPlaying?.HasContent == true).ToList();
        if (activeList.Count <= 1) return;
        int idx = activeList.FindIndex(d => string.Equals(d.DeviceKey, _preferredMediaDeviceKey, StringComparison.OrdinalIgnoreCase));
        _preferredMediaDeviceKey = activeList[(idx + 1) % activeList.Count].DeviceKey;
        RenderFleetNowPlayingBanner();
    }

    private async Task DispatchMediaAsync(OrbitConstellationDevice target, string op)
    {
        if (target.IsLocalDevice)
        {
            var localOp = op switch { "previous" => "prev", "play_pause" => "playpause", _ => op };
            ShowToast((await _sysControl.SendMediaCommandAsync(localOp)).Message);
            await RefreshLocalHardwareAsync();
            _ = _orbit.NotifyLocalMediaChangedAsync();
        }
        else
        {
            await _orbit.SendCommandAsync(target.DeviceKey, "media_toggle", new() { ["op"] = op });
        }
    }

    private async Task DispatchVolumeAsync(OrbitConstellationDevice target, int delta, bool muteToggle)
    {
        if (target.IsLocalDevice)
        {
            var res = muteToggle ? await _sysControl.ToggleMuteAsync() : await _sysControl.AdjustVolumeAsync(delta);
            ShowToast(res.Message);
            await RefreshLocalHardwareAsync();
            _ = _orbit.NotifyLocalMediaChangedAsync();
        }
        else if (muteToggle)
        {
            await _orbit.SendCommandAsync(target.DeviceKey, "volume_set", new() { ["muted"] = "toggle" });
        }
        else
        {
            await _orbit.SendCommandAsync(target.DeviceKey, "volume_set", new() { ["delta"] = delta.ToString() });
        }
    }

    private async void OnVolumeSliderChanged(object? sender, Avalonia.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        if (_suppressVolumeEvent) return;
        try
        {
            var pct = (int)Math.Round(e.NewValue);
            await _sysControl.SetVolumePercentAsync(pct);
            AudioPctText.Text = $"{pct}%";
        }
        catch (Exception ex) { Console.Error.WriteLine($"[OrbitView] Volume slider warning: {ex.Message}"); }
    }
    private async void OnVolDownClick(object? sender, RoutedEventArgs e)
    {
        try { ShowToast((await _sysControl.AdjustVolumeAsync(-10)).Message); await RefreshLocalHardwareAsync(); }
        catch (Exception ex) { ShowToast($"Volume error: {ex.Message}"); }
    }
    private async void OnVolUpClick(object? sender, RoutedEventArgs e)
    {
        try { ShowToast((await _sysControl.AdjustVolumeAsync(10)).Message); await RefreshLocalHardwareAsync(); }
        catch (Exception ex) { ShowToast($"Volume error: {ex.Message}"); }
    }
    private async void OnToggleMuteClick(object? sender, RoutedEventArgs e)
    {
        try { ShowToast((await _sysControl.ToggleMuteAsync()).Message); await RefreshLocalHardwareAsync(); }
        catch (Exception ex) { ShowToast($"Mute error: {ex.Message}"); }
    }
    private async void OnTestFindRingClick(object? sender, RoutedEventArgs e)
    {
        try { await _sysControl.TriggerFindRingAsync("Local Test"); ShowToast("Find My Linux chime sent"); }
        catch (Exception ex) { ShowToast($"Find Ring error: {ex.Message}"); }
    }
    private async void OnLockLocalClick(object? sender, RoutedEventArgs e)
    {
        try { ShowToast((await _sysControl.LockSessionAsync()).Message); }
        catch (Exception ex) { ShowToast($"Lock error: {ex.Message}"); }
    }

    private async void OnPasteClipboardClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            var txt = (await LinuxClipboardHelper.GetTextUtf8Async(TopLevel.GetTopLevel(this)))?.Trim();
            if (string.IsNullOrWhiteSpace(txt)) { ShowToast("Clipboard is empty"); return; }
            if (Uri.TryCreate(txt, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https") DropUrlBox.Text = txt;
            else DropTextBox.Text = txt;
            ShowToast("Pasted from clipboard");
        }
        catch (Exception ex) { ShowToast($"Clipboard error: {ex.Message}"); }
    }

    private async void OnSendDropClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            var target = (DropTargetCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString();
            var type = (DropTypeCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "clipboard_text";
            var res = await _orbit.SendDropAsync(target, type, DropTitleBox.Text, DropUrlBox.Text, DropTextBox.Text);
            ShowToast(res.Message);
            if (res.Ok) { DropTitleBox.Text = ""; DropUrlBox.Text = ""; DropTextBox.Text = ""; }
        }
        catch (Exception ex) { ShowToast($"Drop error: {ex.Message}"); }
    }

    private void OnStartObsClick(object? sender, RoutedEventArgs e) => _multiCam.StartObsServer();
    private void OnStopObsClick(object? sender, RoutedEventArgs e) { _multiCam.StopObsServer(); ResetMonitorStandby(); }
    private async void OnCopyObsUrlClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            if (_multiCam.ActiveObsUrl != null)
            {
                await LinuxClipboardHelper.SetTextUtf8Async(TopLevel.GetTopLevel(this), _multiCam.ActiveObsUrl);
                ShowToast("Copied OBS MJPEG URL");
            }
        }
        catch (Exception ex) { ShowToast($"Copy error: {ex.Message}"); }
    }
    private async void OnScanLanClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            LanPeersPanel.Children.Clear();
            var peers = await _multiCam.DiscoverLanPeersAsync();
            if (peers.Count == 0)
            {
                LanPeersPanel.Children.Add(new TextBlock { Text = "No _orbit-mesh._tcp peers discovered.", FontSize = 11.5, Foreground = new SolidColorBrush(Color.Parse("#9FB3C8")) });
                return;
            }
            foreach (var p in peers)
            {
                var peer = p;
                var tok = ExtractTxtValue(peer.Txt, "cam", "token", "tok");
                var b = new Button { Content = $"{peer.Name} ({peer.Host}:{peer.Port}){(string.IsNullOrEmpty(tok) ? "" : " · TCP")}", HorizontalAlignment = HorizontalAlignment.Stretch, FontSize = 11.5, CornerRadius = new CornerRadius(8) };
                b.Click += (_, _) =>
                {
                    var uid = App.Services.GetRequiredService<LinuxAuthService>().CurrentUserId;
                    if (!string.IsNullOrWhiteSpace(tok) && !string.IsNullOrWhiteSpace(uid))
                    {
                        MjpegUrlBox.Text = $"orbit-tcp://{peer.Host}:{peer.Port}?token={tok}";
                        _multiCam.StartOrbitTcpIngest(peer.Name, peer.Host, peer.Port, tok, LinuxMultiCamService.DeriveLanAuthToken(uid));
                    }
                    else
                    {
                        MjpegUrlBox.Text = $"http://{peer.Host}:{peer.Port}/cam.mjpeg";
                        _multiCam.StartMjpegIngest(peer.Name, MjpegUrlBox.Text);
                    }
                };
                LanPeersPanel.Children.Add(b);
            }
        }
        catch (Exception ex) { ShowToast($"LAN scan error: {ex.Message}"); }
    }

    private static string ExtractTxtValue(string txt, params string[] keys)
    {
        if (string.IsNullOrWhiteSpace(txt)) return "";
        foreach (var raw in txt.Split([' ', ';'], StringSplitOptions.RemoveEmptyEntries))
        {
            var part = raw.Trim().Trim('"');
            foreach (var k in keys)
            {
                var prefix = k + "=";
                if (part.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    return part[prefix.Length..].Trim('"');
            }
        }
        return "";
    }

    private void OnConnectStreamClick(object? sender, RoutedEventArgs e)
    {
        var raw = MjpegUrlBox.Text?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(raw)) return;
        if (raw.StartsWith("orbit-tcp://", StringComparison.OrdinalIgnoreCase) && Uri.TryCreate(raw, UriKind.Absolute, out var uri))
        {
            var uid = App.Services.GetRequiredService<LinuxAuthService>().CurrentUserId;
            if (string.IsNullOrWhiteSpace(uid)) { ShowToast("Sign in for Orbit TCP stream auth"); return; }
            var tok = "";
            foreach (var kv in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                var pair = kv.Split('=', 2);
                if (pair.Length == 2 && pair[0].Equals("token", StringComparison.OrdinalIgnoreCase))
                    tok = Uri.UnescapeDataString(pair[1]);
            }
            if (string.IsNullOrWhiteSpace(tok)) { ShowToast("Missing ?token= for orbit-tcp://"); return; }
            _multiCam.StartOrbitTcpIngest("orbit-cam", uri.Host, uri.Port > 0 ? uri.Port : 19848, tok, LinuxMultiCamService.DeriveLanAuthToken(uid));
            return;
        }
        _multiCam.StartMjpegIngest("cam", raw);
    }
    private void OnDisconnectStreamClick(object? sender, RoutedEventArgs e) { _multiCam.StopIngest(); ResetMonitorStandby(); }
    private void OnStartV4l2Click(object? sender, RoutedEventArgs e) => _multiCam.StartV4l2Bridge(V4l2DeviceBox.Text?.Trim() ?? "/dev/video10");
    private void OnStopV4l2Click(object? sender, RoutedEventArgs e) => _multiCam.StopV4l2Bridge();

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
        _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.4) };
        _toastTimer.Tick += (_, _) => { ToastBanner.IsVisible = false; _toastTimer?.Stop(); };
        _toastTimer.Start();
    }
}
