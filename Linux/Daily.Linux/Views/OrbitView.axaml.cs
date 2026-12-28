using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Daily.Linux.Services;
using Daily.Models;
using Microsoft.Extensions.DependencyInjection;

namespace Daily.Linux.Views;

public partial class OrbitView : UserControl
{
    private readonly LinuxOrbitConstellationService _orbit;
    private readonly LinuxSystemControlService _sysControl;
    private readonly LinuxMultiCamService _multiCam;
    private bool _suppressVolumeEvent;
    private bool _loaded;

    public event Action<string, string>? OpenInPrismRequested;
    public event Action<string, string>? SendToTagdosRequested;

    public OrbitView()
    {
        InitializeComponent();
        _orbit = App.Services.GetRequiredService<LinuxOrbitConstellationService>();
        _sysControl = App.Services.GetRequiredService<LinuxSystemControlService>();
        _multiCam = App.Services.GetRequiredService<LinuxMultiCamService>();

        _orbit.StateChanged += () => Dispatcher.UIThread.Post(RenderOrbitState);
        _multiCam.StateChanged += () => Dispatcher.UIThread.Post(RenderMultiCamState);
        _multiCam.PreviewFrameReceived += jpeg => Dispatcher.UIThread.Post(() =>
        {
            try
            {
                using var ms = new MemoryStream(jpeg);
                CamPreviewImage.Source = new Bitmap(ms);
                CamPreviewHintText.IsVisible = false;
            }
            catch { }
        });
    }

    public async Task EnsureLoadedAsync()
    {
        LocalDeviceKeyText.Text = $"Device Key: {_orbit.LocalDeviceKey} ({_orbit.LocalDisplayName})";
        if (!_loaded)
        {
            _loaded = true;
            await _orbit.StartAsync();
        }
        await RefreshAllAsync();
    }

    public void ApplySkin(AppUiSkin skin)
    {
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
                c.BorderBrush = new SolidColorBrush(Color.Parse("#32FFFFFF"));
            }
        }
    }

    private async Task RefreshAllAsync()
    {
        await _orbit.RefreshFleetAndDropsAsync();
        await RefreshLocalHardwareAsync();
        RenderOrbitState();
        RenderMultiCamState();
    }

    private async Task RefreshLocalHardwareAsync()
    {
        var players = await _sysControl.GetActivePlayersAsync();
        var active = players.FirstOrDefault();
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

        var audio = await _sysControl.GetAudioStateAsync();
        _suppressVolumeEvent = true;
        VolumeSlider.Value = Math.Clamp(audio.VolumePct, 0, 100);
        _suppressVolumeEvent = false;
        AudioPctText.Text = audio.IsMuted ? "MUTED" : $"{audio.VolumePct}% ({audio.Backend})";
        MuteBtn.Content = audio.IsMuted ? "Unmute" : "Mute";

        var bat = await _sysControl.GetBatteryStatusAsync();
        LocalBatteryText.Text = bat.Summary;
    }

    private void RenderOrbitState()
    {
        ConnBadgeText.Text = _orbit.IsConnected ? "Realtime Live" : "Offline / REST";
        if (!string.IsNullOrWhiteSpace(_orbit.LastToast)) StatusText.Text = _orbit.LastToast;

        // Target dropdown
        DropTargetCombo.Items.Clear();
        DropTargetCombo.Items.Add(new ComboBoxItem { Content = "All Devices", Tag = "all" });
        foreach (var d in _orbit.FleetDevices)
            DropTargetCombo.Items.Add(new ComboBoxItem { Content = $"{d.DisplayName} ({d.Platform})", Tag = d.DeviceKey });
        DropTargetCombo.SelectedIndex = 0;

        // Fleet cards
        FleetListPanel.Children.Clear();
        if (_orbit.FleetDevices.Count == 0)
        {
            FleetListPanel.Children.Add(new TextBlock
            {
                Text = "No other Orbit devices found. Sign in to Supabase to discover your iPhone, Mac, Pixel, Fold, Windows, and Watches.",
                FontSize = 12,
                Foreground = new SolidColorBrush(Color.Parse("#9FB3C8")),
                TextWrapping = TextWrapping.Wrap
            });
        }
        else
        {
            foreach (var d in _orbit.FleetDevices)
            {
                var dotColor = d.IsOnline ? "#34D399" : "#64748B";
                var batStr = d.BatteryPct.HasValue ? $" · {d.BatteryPct}% ({d.BatteryState})" : "";
                var modStr = !string.IsNullOrWhiteSpace(d.ActiveModule) ? $" · {d.ActiveModule}" : "";

                var actions = new WrapPanel { Orientation = Orientation.Horizontal };
                actions.Children.Add(MakeActionChip("Nudge", async () => await _orbit.SendCommandAsync(d.DeviceKey, "nudge")));
                actions.Children.Add(MakeActionChip("Find Ring", async () => await _orbit.SendCommandAsync(d.DeviceKey, "find_ping")));
                actions.Children.Add(MakeActionChip("Toggle Veil", async () => await _orbit.SendCommandAsync(d.DeviceKey, "loreen_veil")));
                actions.Children.Add(MakeActionChip("Play/Pause", async () => await _orbit.SendCommandAsync(d.DeviceKey, "media_control", new() { ["op"] = "playpause" })));
                actions.Children.Add(MakeActionChip("Vol -", async () => await _orbit.SendCommandAsync(d.DeviceKey, "volume_set", new() { ["delta"] = "-10" })));
                actions.Children.Add(MakeActionChip("Vol +", async () => await _orbit.SendCommandAsync(d.DeviceKey, "volume_set", new() { ["delta"] = "10" })));
                actions.Children.Add(MakeActionChip("Lock", async () => await _orbit.SendCommandAsync(d.DeviceKey, "lock_screen")));

                FleetListPanel.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(12),
                    Padding = new Thickness(12, 10),
                    Background = new SolidColorBrush(Color.Parse("#14FFFFFF")),
                    BorderBrush = new SolidColorBrush(Color.Parse("#24FFFFFF")),
                    BorderThickness = new Thickness(1),
                    Child = new StackPanel
                    {
                        Spacing = 6,
                        Children =
                        {
                            new StackPanel
                            {
                                Orientation = Orientation.Horizontal,
                                Spacing = 8,
                                Children =
                                {
                                    new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(4), Background = new SolidColorBrush(Color.Parse(dotColor)), VerticalAlignment = VerticalAlignment.Center },
                                    new TextBlock { Text = d.DisplayName, FontWeight = FontWeight.SemiBold, FontSize = 14, Foreground = Brushes.White },
                                    new TextBlock { Text = $"{d.Platform} · {d.State.DisplayLabel()}{batStr}{modStr}", FontSize = 11.5, Foreground = new SolidColorBrush(Color.Parse("#9FB3C8")), VerticalAlignment = VerticalAlignment.Center }
                                }
                            },
                            actions
                        }
                    }
                });
            }
        }

        // Drops list
        DropsListPanel.Children.Clear();
        if (_orbit.IncomingDrops.Count == 0)
        {
            DropsListPanel.Children.Add(new TextBlock
            {
                Text = "Inbox empty — no pending 24h drops.",
                FontSize = 12,
                Foreground = new SolidColorBrush(Color.Parse("#9FB3C8"))
            });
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
                    StatusText.Text = "Copied drop content.";
                }));
                btns.Children.Add(MakeActionChip("→ TagDoS", () =>
                {
                    var body = !string.IsNullOrWhiteSpace(drop.ContentText) ? drop.ContentText! : (drop.Url ?? "");
                    SendToTagdosRequested?.Invoke(drop.Title ?? drop.DisplayTypeLabel, body);
                }));
                btns.Children.Add(MakeActionChip("Dismiss", async () => await _orbit.ConsumeDropAsync(drop.Id)));

                DropsListPanel.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(10),
                    Padding = new Thickness(11, 9),
                    Background = new SolidColorBrush(Color.Parse("#14FFFFFF")),
                    BorderBrush = new SolidColorBrush(Color.Parse("#22FFFFFF")),
                    BorderThickness = new Thickness(1),
                    Child = new StackPanel
                    {
                        Spacing = 4,
                        Children =
                        {
                            new TextBlock { Text = $"{drop.DisplayTypeLabel} · from {drop.SourceDeviceName}", FontSize = 10.5, Foreground = new SolidColorBrush(Color.Parse("#38BDF8")) },
                            new TextBlock { Text = drop.DisplayPreview, FontSize = 12.5, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap },
                            btns
                        }
                    }
                });
            }
        }
    }

    private void RenderMultiCamState()
    {
        ObsUrlText.Text = _multiCam.IsServerRunning && _multiCam.ActiveObsUrl != null
            ? $"RUNNING: {_multiCam.ActiveObsUrl}"
            : "Stopped (127.0.0.1:19847)";

        var v4 = _multiCam.ProbeV4l2Loopback();
        V4l2StatusText.Text =
            $"v4l2loopback kernel module: {(v4.ModuleLoaded ? "LOADED" : "not loaded")} | ffmpeg: {(v4.HasFfmpeg ? "YES" : "NO")}\n" +
            $"Devices: {(v4.VideoDevices.Count == 0 ? "none" : string.Join(", ", v4.VideoDevices))}" +
            (v4.BridgeRunning ? $"\nBridge ACTIVE → {v4.ActiveDevice}" : "");

        if (!string.IsNullOrWhiteSpace(_multiCam.LastStatus))
            StatusText.Text = _multiCam.LastStatus;
    }

    private static Button MakeActionChip(string label, Func<Task> action)
    {
        var b = new Button { Content = label, FontSize = 11, Padding = new Thickness(8, 3), Margin = new Thickness(0, 0, 5, 4), CornerRadius = new CornerRadius(10) };
        b.Click += async (_, _) => await action();
        return b;
    }

    private static Button MakeActionChip(string label, Action action)
    {
        var b = new Button { Content = label, FontSize = 11, Padding = new Thickness(8, 3), Margin = new Thickness(0, 0, 5, 4), CornerRadius = new CornerRadius(10) };
        b.Click += (_, _) => action();
        return b;
    }

    // Tab switching
    private void OnShowFleetTabClick(object? sender, RoutedEventArgs e)
    {
        FleetTabPanel.IsVisible = true; InboxTabPanel.IsVisible = false; CamTabPanel.IsVisible = false;
    }
    private void OnShowInboxTabClick(object? sender, RoutedEventArgs e)
    {
        FleetTabPanel.IsVisible = false; InboxTabPanel.IsVisible = true; CamTabPanel.IsVisible = false;
    }
    private void OnShowCamTabClick(object? sender, RoutedEventArgs e)
    {
        FleetTabPanel.IsVisible = false; InboxTabPanel.IsVisible = false; CamTabPanel.IsVisible = true;
        RenderMultiCamState();
    }

    private async void OnRefreshClick(object? sender, RoutedEventArgs e) => await RefreshAllAsync();

    // Local Remote actions
    private async void OnMediaPrevClick(object? sender, RoutedEventArgs e) { StatusText.Text = (await _sysControl.SendMediaCommandAsync("prev")).Message; await RefreshLocalHardwareAsync(); }
    private async void OnMediaPlayPauseClick(object? sender, RoutedEventArgs e) { StatusText.Text = (await _sysControl.SendMediaCommandAsync("playpause")).Message; await RefreshLocalHardwareAsync(); }
    private async void OnMediaNextClick(object? sender, RoutedEventArgs e) { StatusText.Text = (await _sysControl.SendMediaCommandAsync("next")).Message; await RefreshLocalHardwareAsync(); }

    private async void OnVolumeSliderChanged(object? sender, Avalonia.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        if (_suppressVolumeEvent) return;
        var pct = (int)Math.Round(e.NewValue);
        await _sysControl.SetVolumePercentAsync(pct);
        AudioPctText.Text = $"{pct}%";
    }
    private async void OnVolDownClick(object? sender, RoutedEventArgs e) { StatusText.Text = (await _sysControl.AdjustVolumeAsync(-10)).Message; await RefreshLocalHardwareAsync(); }
    private async void OnVolUpClick(object? sender, RoutedEventArgs e) { StatusText.Text = (await _sysControl.AdjustVolumeAsync(10)).Message; await RefreshLocalHardwareAsync(); }
    private async void OnToggleMuteClick(object? sender, RoutedEventArgs e) { StatusText.Text = (await _sysControl.ToggleMuteAsync()).Message; await RefreshLocalHardwareAsync(); }
    private async void OnTestFindRingClick(object? sender, RoutedEventArgs e) { await _sysControl.TriggerFindRingAsync("Local Test"); StatusText.Text = "Find My Linux chime + critical notification sent."; }
    private async void OnLockLocalClick(object? sender, RoutedEventArgs e) { StatusText.Text = (await _sysControl.LockSessionAsync()).Message; }

    // Drops composer
    private async void OnSendDropClick(object? sender, RoutedEventArgs e)
    {
        var target = (DropTargetCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString();
        var type = (DropTypeCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "clipboard_text";
        var res = await _orbit.SendDropAsync(target, type, DropTitleBox.Text, DropUrlBox.Text, DropTextBox.Text);
        StatusText.Text = res.Message;
        if (res.Ok) { DropTitleBox.Text = ""; DropUrlBox.Text = ""; DropTextBox.Text = ""; }
    }

    // Multi-Cam & OBS
    private void OnStartObsClick(object? sender, RoutedEventArgs e) => _multiCam.StartObsServer();
    private void OnStopObsClick(object? sender, RoutedEventArgs e) { _multiCam.StopObsServer(); CamPreviewHintText.IsVisible = true; }
    private async void OnCopyObsUrlClick(object? sender, RoutedEventArgs e)
    {
        if (_multiCam.ActiveObsUrl != null)
        {
            await LinuxClipboardHelper.SetTextUtf8Async(TopLevel.GetTopLevel(this), _multiCam.ActiveObsUrl);
            StatusText.Text = "Copied OBS MJPEG URL to clipboard.";
        }
    }
    private async void OnScanLanClick(object? sender, RoutedEventArgs e)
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
            var b = new Button { Content = $"{p.Name} ({p.Host}:{p.Port})", HorizontalAlignment = HorizontalAlignment.Stretch, FontSize = 11.5 };
            b.Click += (_, _) =>
            {
                MjpegUrlBox.Text = $"http://{p.Host}:{p.Port}/cam.mjpeg";
                _multiCam.StartMjpegIngest(p.Name, MjpegUrlBox.Text);
            };
            LanPeersPanel.Children.Add(b);
        }
    }
    private void OnConnectStreamClick(object? sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(MjpegUrlBox.Text))
            _multiCam.StartMjpegIngest("cam", MjpegUrlBox.Text);
    }
    private void OnDisconnectStreamClick(object? sender, RoutedEventArgs e) { _multiCam.StopIngest(); CamPreviewHintText.IsVisible = true; }
    private void OnStartV4l2Click(object? sender, RoutedEventArgs e) => _multiCam.StartV4l2Bridge(V4l2DeviceBox.Text?.Trim() ?? "/dev/video10");
    private void OnStopV4l2Click(object? sender, RoutedEventArgs e) => _multiCam.StopV4l2Bridge();
}
