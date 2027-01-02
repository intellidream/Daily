using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Daily.Models;
using Daily_WinUI.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage.Pickers;
using Windows.System;
using Windows.UI;

namespace Daily_WinUI.Controls;

public sealed partial class ConstellationPanelControl : UserControl
{
    private IOrbitConstellationService? _constellation;
    private IPrismService? _prismService;
    private string? _selectedTargetKey;
    private string? _preferredMediaDeviceKey;
    private OrbitConstellationDevice? _activeMediaDevice;

    public event Action<string, string?>? OpenPrismUrlRequested;

    public ConstellationPanelControl()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _constellation = App.Current?.Services?.GetService<IOrbitConstellationService>();
        _prismService = App.Current?.Services?.GetService<IPrismService>();
        if (_constellation != null)
        {
            _constellation.StateChanged -= OnConstellationStateChanged;
            _constellation.StateChanged += OnConstellationStateChanged;
        }
        Daily_WinUI.Services.SkinManager.SkinChanged -= OnSkinChanged;
        Daily_WinUI.Services.SkinManager.SkinChanged += OnSkinChanged;
        ApplySkinStyling();
        RefreshUI();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (_constellation != null)
        {
            _constellation.StateChanged -= OnConstellationStateChanged;
        }
        Daily_WinUI.Services.SkinManager.SkinChanged -= OnSkinChanged;
    }

    private void OnSkinChanged(AppUiSkin _)
    {
        DispatcherQueue?.TryEnqueue(() =>
        {
            ApplySkinStyling();
            RefreshUI();
        });
    }

    private void ApplySkinStyling()
    {
        bool isLcars = Daily_WinUI.Services.SkinManager.IsLcars;
        if (isLcars)
        {
            var p = Daily_WinUI.Services.SkinManager.CurrentPalette;
            RootPanelBorder.Background = new SolidColorBrush(Colors.Black);
            RootPanelBorder.BorderBrush = new SolidColorBrush(p.Primary);
            LcarsMeshHeader.Visibility = Visibility.Visible;
            LcarsMeshBarLeft.Background = new SolidColorBrush(p.Primary);
            LcarsMeshBarMid.Background = new SolidColorBrush(p.Accent);
            LcarsMeshBarRight.Background = new SolidColorBrush(p.Secondary);
            LcarsMeshStardateText.Text = $"SD {LcarsStardate.NowString()}";
            MeshTitleText.Text = "ORBIT CONSTELLATION // MESH";
            MeshTitleText.Foreground = new SolidColorBrush(p.TextPrimary);
            MeshHeaderIcon.Foreground = new SolidColorBrush(p.Primary);
        }
        else
        {
            LcarsMeshHeader.Visibility = Visibility.Collapsed;
            if (Application.Current.Resources.TryGetValue("CapsuleBackgroundBrush", out var bg) && bg is Brush bgBrush)
                RootPanelBorder.Background = bgBrush;
            if (Application.Current.Resources.TryGetValue("CapsuleBorderBrush", out var br) && br is Brush brBrush)
                RootPanelBorder.BorderBrush = brBrush;
            MeshTitleText.Text = "Orbit Constellation";
            if (Application.Current.Resources.TryGetValue("AppFgColorBrush", out var fg) && fg is Brush fgBrush)
                MeshTitleText.Foreground = fgBrush;
            MeshHeaderIcon.Foreground = new SolidColorBrush(Color.FromArgb(0xFF, 0x00, 0xE5, 0xFF));
        }
    }

    private void OnConstellationStateChanged()
    {
        DispatcherQueue?.TryEnqueue(RefreshUI);
    }

    public void RefreshUI()
    {
        if (_constellation == null) return;

        int onlineCount = _constellation.Devices.Count(d => d.IsOnline);
        MeshStatusText.Text = _constellation.IsConnected
            ? $"Mesh Live · {onlineCount} online"
            : "Connecting to Mesh...";

        if (_constellation.PendingCameraInvite is OrbitCameraShareInvite camInvite)
        {
            CameraInviteBanner.Visibility = Visibility.Visible;
            CameraInviteText.Text = $"{camInvite.SourceDeviceName} wants to share camera";
        }
        else
        {
            CameraInviteBanner.Visibility = Visibility.Collapsed;
        }
        MultiCamBtn.Visibility = _constellation.ActiveIncomingCameras.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        if (!string.IsNullOrWhiteSpace(_constellation.LastAckToast))
        {
            StatusBanner.Visibility = Visibility.Visible;
            StatusBannerText.Text = _constellation.LastAckToast;
        }
        else
        {
            StatusBanner.Visibility = Visibility.Collapsed;
        }

        if (!string.IsNullOrWhiteSpace(_constellation.ActiveFindRingSource))
        {
            FindRingBanner.Visibility = Visibility.Visible;
            FindRingBannerText.Text = $"Ringing from {_constellation.ActiveFindRingSource}";
        }
        else
        {
            FindRingBanner.Visibility = Visibility.Collapsed;
        }

        if (!string.IsNullOrWhiteSpace(_constellation.ActiveBreathingPhase))
        {
            BreathingBanner.Visibility = Visibility.Visible;
            BreathingBannerText.Text = _constellation.ActiveBreathingPhase;
            BreatheSyncLabel.Text = "Stop Breath";
        }
        else
        {
            BreathingBanner.Visibility = Visibility.Collapsed;
            BreatheSyncLabel.Text = "Breathe";
        }

        LanToggleLabel.Text = _constellation.LanFastLaneEnabled ? $"LAN · {_constellation.LanPeerCount}" : "LAN Off";
        LanToggleLabel.Foreground = new SolidColorBrush(_constellation.LanFastLaneEnabled ? Color.FromArgb(0xFF, 0x00, 0xE6, 0x76) : Color.FromArgb(0xFF, 0xAA, 0xAA, 0xAA));

        var settings = SettingsService.Load();
        LoreenAllLabel.Text = (settings.LoreenVeilUnlocked && settings.LoreenVeilEnabled)
            ? "Veil Active (All)"
            : "Loreen Veil All";

        var activeTab = _prismService?.GetActiveTab();
        bool hasBeamableTab = activeTab != null && !activeTab.IsPrivate && !string.IsNullOrWhiteSpace(activeTab.Url) && activeTab.Url != "about:blank";
        BeamTabBtn.Visibility = hasBeamableTab ? Visibility.Visible : Visibility.Collapsed;

        // Fleet list
        bool isLcars = Daily_WinUI.Services.SkinManager.IsLcars;
        var lcarsPalette = Daily_WinUI.Services.SkinManager.CurrentPalette;
        FleetListPanel.Children.Clear();
        foreach (var dev in _constellation.Devices)
        {
            bool isSelected = string.Equals(_selectedTargetKey, dev.DeviceKey, StringComparison.OrdinalIgnoreCase);
            var border = new Border
            {
                CornerRadius = isLcars ? new CornerRadius(12, 4, 4, 12) : new CornerRadius(10),
                Padding = new Thickness(9),
                Background = isLcars
                    ? new SolidColorBrush(isSelected ? lcarsPalette.SurfaceElevated : lcarsPalette.Surface)
                    : new SolidColorBrush(isSelected ? Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x10, 0xFF, 0xFF, 0xFF)),
                BorderBrush = isLcars
                    ? new SolidColorBrush(isSelected ? lcarsPalette.Primary : Color.FromArgb(0x55, lcarsPalette.Primary.R, lcarsPalette.Primary.G, lcarsPalette.Primary.B))
                    : new SolidColorBrush(isSelected ? Color.FromArgb(0x88, 0x00, 0xE5, 0xFF) : Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF)),
                BorderThickness = new Thickness(isLcars ? (isSelected ? 1.5 : 1) : 1)
            };

            var row = new Grid { ColumnSpacing = 8 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            if (isLcars)
            {
                var spine = new Border
                {
                    Width = 4,
                    CornerRadius = new CornerRadius(2),
                    Background = new SolidColorBrush(isSelected ? lcarsPalette.Primary : (dev.IsOnline ? Color.FromArgb(0xFF, 0x34, 0xD3, 0x99) : lcarsPalette.Alert))
                };
                Grid.SetColumn(spine, 0);
                row.Children.Add(spine);
            }

            var icon = new FontIcon
            {
                Glyph = dev.Platform.FluentGlyph(),
                FontFamily = new FontFamily("Segoe Fluent Icons"),
                FontSize = 15,
                Foreground = new SolidColorBrush(dev.IsOnline ? (isLcars ? lcarsPalette.TextPrimary : Colors.White) : Color.FromArgb(0x70, 0xFF, 0xFF, 0xFF)),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(icon, 1);
            row.Children.Add(icon);

            var info = new StackPanel { Spacing = 1 };
            var nameText = new TextBlock
            {
                Text = isLcars ? (dev.IsLocalDevice ? $"{dev.DisplayName.ToUpperInvariant()} *" : dev.DisplayName.ToUpperInvariant()) : (dev.IsLocalDevice ? $"{dev.DisplayName} (This)" : dev.DisplayName),
                FontSize = 12,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                Foreground = new SolidColorBrush(isLcars ? lcarsPalette.TextPrimary : Colors.White),
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            string sub = dev.IsOnline ? dev.State.DisplayLabel() : "Offline";
            if (dev.IsOnline && !string.IsNullOrWhiteSpace(dev.ActiveModule)) sub += $" · {dev.ActiveModule}";
            if (dev.Handoff != null) sub += $" · {dev.Handoff.Title}";
            var subText = new TextBlock
            {
                Text = sub,
                FontSize = 10.5,
                Foreground = new SolidColorBrush(dev.IsOnline ? (isLcars ? lcarsPalette.Secondary : Color.FromArgb(0xAA, 0xFF, 0xFF, 0xFF)) : Color.FromArgb(0x80, 0x8E, 0x8E, 0x93)),
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            info.Children.Add(nameText);
            info.Children.Add(subText);
            if (dev.IsOnline && dev.NowPlaying?.HasContent == true)
            {
                string npIcon = dev.NowPlaying.IsPlaying ? "♪" : "⏸";
                string npApp = !string.IsNullOrWhiteSpace(dev.NowPlaying.App) ? $" · {dev.NowPlaying.App}" : string.Empty;
                info.Children.Add(new TextBlock
                {
                    Text = $"{npIcon} {dev.NowPlaying.DisplayLine}{npApp}",
                    FontSize = 10,
                    FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                    Foreground = new SolidColorBrush(dev.NowPlaying.IsPlaying
                        ? (isLcars ? lcarsPalette.Accent : Color.FromArgb(0xFF, 0x7D, 0xD3, 0xFC))
                        : Color.FromArgb(0xAA, 0xCB, 0xD5, 0xE1)),
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
            }
            Grid.SetColumn(info, 2);
            row.Children.Add(info);

            if (dev.BatteryPct.HasValue)
            {
                var batText = new TextBlock
                {
                    Text = dev.BatteryState == OrbitBatteryState.Charging ? $"⚡{dev.BatteryPct}%" : $"{dev.BatteryPct}%",
                    FontSize = 11,
                    FontWeight = Microsoft.UI.Text.FontWeights.Bold,
                    Foreground = new SolidColorBrush(dev.BatteryPct <= 15 ? (isLcars ? lcarsPalette.Alert : Color.FromArgb(0xFF, 0xFF, 0x45, 0x3A)) : (isLcars ? lcarsPalette.TextPrimary : Color.FromArgb(0xCC, 0xFF, 0xFF, 0xFF))),
                    VerticalAlignment = VerticalAlignment.Center
                };
                Grid.SetColumn(batText, 3);
                row.Children.Add(batText);
            }

            border.Child = row;
            if (!dev.IsLocalDevice)
            {
                string key = dev.DeviceKey;
                border.Tapped += (_, _) =>
                {
                    LcarsSoundEngine.Play(LcarsSoundEffect.Scan);
                    _selectedTargetKey = string.Equals(_selectedTargetKey, key, StringComparison.OrdinalIgnoreCase) ? null : key;
                    RefreshUI();
                };
            }
            FleetListPanel.Children.Add(border);
        }

        // Auto-Active Fleet Now Playing Banner
        var mediaList = _constellation.Devices.Where(d => d.IsOnline && d.NowPlaying?.HasContent == true).ToList();
        var activeMedia = OrbitConstellationEngine.SelectActiveMediaDevice(_constellation.Devices, _preferredMediaDeviceKey);
        _activeMediaDevice = activeMedia;
        if (activeMedia?.NowPlaying != null)
        {
            _preferredMediaDeviceKey = activeMedia.DeviceKey;
            var np = activeMedia.NowPlaying;
            string appPart = !string.IsNullOrWhiteSpace(np.App) ? $"{np.App} on " : string.Empty;
            NowPlayingSourceText.Text = $"{(np.IsPlaying ? "NOW PLAYING" : "PAUSED")} · {appPart}{activeMedia.DisplayName}".ToUpperInvariant();
            NowPlayingTitleText.Text = np.DisplayLine;
            NowPlayingPlayBtn.Content = np.IsPlaying ? "⏸" : "▶";
            NowPlayingSwitchBtn.Visibility = mediaList.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
            NowPlayingVolPanel.Visibility = activeMedia.Capabilities.CanVolume ? Visibility.Visible : Visibility.Collapsed;
            if (isLcars)
            {
                var p = Daily_WinUI.Services.SkinManager.CurrentPalette;
                NowPlayingBanner.Background = new SolidColorBrush(p.SurfaceElevated);
                NowPlayingBanner.BorderBrush = new SolidColorBrush(p.Primary);
                NowPlayingSourceText.Foreground = new SolidColorBrush(p.Primary);
            }
            else
            {
                NowPlayingBanner.Background = new SolidColorBrush(Color.FromArgb(0x1E, 0x00, 0xE5, 0xFF));
                NowPlayingBanner.BorderBrush = new SolidColorBrush(Color.FromArgb(0x55, 0x00, 0xE5, 0xFF));
                NowPlayingSourceText.Foreground = new SolidColorBrush(Color.FromArgb(0xFF, 0x7D, 0xD3, 0xFC));
            }
            NowPlayingBanner.Visibility = Visibility.Visible;
        }
        else
        {
            NowPlayingBanner.Visibility = Visibility.Collapsed;
        }

        // Target Director Card
        var target = _constellation.Devices.FirstOrDefault(d => string.Equals(d.DeviceKey, _selectedTargetKey, StringComparison.OrdinalIgnoreCase) && !d.IsLocalDevice);
        if (target != null)
        {
            bool isWatch = target.Platform is OrbitDevicePlatform.Watchos or OrbitDevicePlatform.Wearos;
            TargetDirectorCard.Visibility = Visibility.Visible;
            TargetDirectorTitle.Text = $"DIRECT {target.DisplayName.ToUpperInvariant()}";

            RingTargetBtn.Visibility = target.Capabilities.CanFindRing ? Visibility.Visible : Visibility.Collapsed;
            NudgeTargetBtn.Visibility = target.Capabilities.CanNudge ? Visibility.Visible : Visibility.Collapsed;
            ToggleVeilBtn.Visibility = (!isWatch && target.Capabilities.CanLoreenVeil) ? Visibility.Visible : Visibility.Collapsed;
            ToggleVeilBtn.Content = target.LoreenVeil ? "Unveil" : "Veil";
            LockTargetBtn.Visibility = target.Capabilities.CanLock ? Visibility.Visible : Visibility.Collapsed;

            DesktopDirectorRow.Visibility = (!isWatch && target.Capabilities.CanScreenDirector) ? Visibility.Visible : Visibility.Collapsed;
            CalendarDirectorBtn.Visibility = target.Platform == OrbitDevicePlatform.Windows ? Visibility.Visible : Visibility.Collapsed;
            WatchDirectorRow.Visibility = isWatch ? Visibility.Visible : Visibility.Collapsed;

            bool showVol = !isWatch && target.Capabilities.CanVolume;
            bool showMedia = !isWatch && target.Capabilities.CanMedia;
            bool showSlides = !isWatch && target.Capabilities.CanSlides;
            VolumeRow.Visibility = showVol ? Visibility.Visible : Visibility.Collapsed;
            MediaRow.Visibility = showMedia ? Visibility.Visible : Visibility.Collapsed;
            SlidesRow.Visibility = showSlides ? Visibility.Visible : Visibility.Collapsed;
            SystemRemoteRow.Visibility = (showVol || showMedia || showSlides) ? Visibility.Visible : Visibility.Collapsed;

            bool isCameraCapable = !isWatch && (target.Platform is OrbitDevicePlatform.Ios or OrbitDevicePlatform.Android || target.Capabilities.CanCameraShutter);
            bool isTorchCapable = !isWatch && (target.Platform is OrbitDevicePlatform.Ios or OrbitDevicePlatform.Android || target.Capabilities.CanTorch);
            ShutterRow.Visibility = isCameraCapable ? Visibility.Visible : Visibility.Collapsed;
            TorchBtn.Visibility = isTorchCapable ? Visibility.Visible : Visibility.Collapsed;
            bool torchLit = target.Capabilities.TorchOn == true;
            TorchBtn.Content = torchLit ? "Torch ON" : "Torch";
            TorchBtn.Foreground = new SolidColorBrush(torchLit ? Color.FromArgb(0xFF, 0xFF, 0xD6, 0x0A) : Colors.White);
            HardwareRow.Visibility = (isCameraCapable || isTorchCapable) ? Visibility.Visible : Visibility.Collapsed;

            bool isShortcutsCapable = !isWatch && (target.Capabilities.CanShortcuts || target.Platform is OrbitDevicePlatform.Macos or OrbitDevicePlatform.Ios);
            ShortcutsRow.Visibility = isShortcutsCapable ? Visibility.Visible : Visibility.Collapsed;
            ShortcutPresetsPanel.Children.Clear();
            if (isShortcutsCapable)
            {
                var presets = target.Platform == OrbitDevicePlatform.Macos
                    ? new[] { "Lock Mac", "Play Pause", "Focus" }
                    : new[] { "Focus", "Low Power", "Home" };
                foreach (var preset in presets)
                {
                    var pName = preset;
                    var pBtn = new Button { Content = pName, FontSize = 10.5, Padding = new Thickness(7, 3, 7, 3), CornerRadius = new CornerRadius(10) };
                    pBtn.Click += (_, _) => _ = _constellation.SendShortcutRunAsync(pName, target.DeviceKey);
                    ShortcutPresetsPanel.Children.Add(pBtn);
                }
            }
        }
        else
        {
            TargetDirectorCard.Visibility = Visibility.Collapsed;
            HardwareRow.Visibility = Visibility.Collapsed;
            ShortcutsRow.Visibility = Visibility.Collapsed;
        }

        // Drops
        FileUploadProgressRow.Visibility = _constellation.IsUploadingFile ? Visibility.Visible : Visibility.Collapsed;
        bool watchTarget = target?.Platform is OrbitDevicePlatform.Watchos or OrbitDevicePlatform.Wearos;
        AttachFileDropBtn.IsEnabled = !watchTarget && !_constellation.IsUploadingFile;
        AttachFileDropBtn.Opacity = AttachFileDropBtn.IsEnabled ? 1.0 : 0.35;

        DropsListPanel.Children.Clear();
        if (_constellation.IncomingDrops.Count > 0)
        {
            IncomingDropsSection.Visibility = Visibility.Visible;
            foreach (var drop in _constellation.IncomingDrops.Take(4))
            {
                var dropGrid = new Grid { ColumnSpacing = 6 };
                dropGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                dropGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                dropGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var textStack = new StackPanel();
                string viaLabel = string.Equals(drop.DropType, "file", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(drop.Transport)
                    ? $" · {drop.Transport!.ToUpperInvariant()}"
                    : string.Empty;
                textStack.Children.Add(new TextBlock
                {
                    Text = $"{drop.DisplayTypeLabel} · {drop.SourceDeviceName}{viaLabel}",
                    FontSize = 10,
                    FontWeight = Microsoft.UI.Text.FontWeights.Bold,
                    Foreground = new SolidColorBrush(Color.FromArgb(0xFF, 0x00, 0xE5, 0xFF))
                });
                textStack.Children.Add(new TextBlock
                {
                    Text = drop.DisplayPreview,
                    FontSize = 11.5,
                    Foreground = new SolidColorBrush(Colors.White),
                    TextWrapping = TextWrapping.Wrap,
                    MaxLines = 2,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
                Grid.SetColumn(textStack, 0);
                dropGrid.Children.Add(textStack);

                if (string.Equals(drop.DropType, "file", StringComparison.OrdinalIgnoreCase))
                {
                    bool busy = _constellation.IsDropDownloading(drop.Id);
                    var saveBtn = new Button
                    {
                        Content = busy ? "..." : "Save",
                        IsEnabled = !busy,
                        FontSize = 10.5,
                        Padding = new Thickness(8, 3, 8, 3),
                        CornerRadius = new CornerRadius(10)
                    };
                    saveBtn.Click += async (_, _) =>
                    {
                        if (_constellation == null) return;
                        string? saved = await _constellation.DownloadFileDropAsync(drop);
                        if (!string.IsNullOrWhiteSpace(saved))
                        {
                            _constellation.ReportLocalNotice($"Saved {Path.GetFileName(saved)}");
                            try
                            {
                                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{saved}\"") { UseShellExecute = true });
                            }
                            catch { }
                            await _constellation.ConsumeDropAsync(drop);
                        }
                        else
                        {
                            _constellation.ReportLocalNotice("File download failed");
                        }
                    };
                    Grid.SetColumn(saveBtn, 1);
                    dropGrid.Children.Add(saveBtn);
                }
                else if (!string.IsNullOrWhiteSpace(drop.Url))
                {
                    var openBtn = new Button { Content = "Open", FontSize = 10.5, Padding = new Thickness(8, 3, 8, 3), CornerRadius = new CornerRadius(10) };
                    openBtn.Click += async (_, _) =>
                    {
                        OpenPrismUrlRequested?.Invoke(drop.Url!, drop.Title);
                        if (_constellation != null) await _constellation.ConsumeDropAsync(drop);
                    };
                    Grid.SetColumn(openBtn, 1);
                    dropGrid.Children.Add(openBtn);
                }
                else if (!string.IsNullOrWhiteSpace(drop.ContentText))
                {
                    var copyBtn = new Button { Content = "Copy", FontSize = 10.5, Padding = new Thickness(8, 3, 8, 3), CornerRadius = new CornerRadius(10) };
                    copyBtn.Click += async (_, _) =>
                    {
                        var dp = new DataPackage();
                        dp.SetText(drop.ContentText);
                        Clipboard.SetContent(dp);
                        if (_constellation != null) await _constellation.ConsumeDropAsync(drop);
                    };
                    Grid.SetColumn(copyBtn, 1);
                    dropGrid.Children.Add(copyBtn);
                }

                var closeBtn = new Button { Content = "✕", FontSize = 10, Padding = new Thickness(6, 3, 6, 3), Background = new SolidColorBrush(Colors.Transparent), BorderThickness = new Thickness(0) };
                closeBtn.Click += async (_, _) =>
                {
                    if (_constellation != null) await _constellation.ConsumeDropAsync(drop);
                };
                Grid.SetColumn(closeBtn, 2);
                dropGrid.Children.Add(closeBtn);

                DropsListPanel.Children.Add(new Border
                {
                    Background = new SolidColorBrush(Color.FromArgb(0x12, 0xFF, 0xFF, 0xFF)),
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(8),
                    Child = dropGrid
                });
            }
        }
        else
        {
            IncomingDropsSection.Visibility = Visibility.Collapsed;
        }
    }

    private void RefreshBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_constellation != null) _ = _constellation.RefreshFleetAndDropsAsync();
    }

    private void LoreenAllBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_constellation == null) return;
        var s = SettingsService.Load();
        bool next = !(s.LoreenVeilUnlocked && s.LoreenVeilEnabled);
        _ = _constellation.BroadcastLoreenVeilAllAsync(next);
    }

    private async void DropClipboardBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_constellation == null) return;
        try
        {
            var view = Clipboard.GetContent();
            if (view.Contains(StandardDataFormats.Text))
            {
                string clip = (await view.GetTextAsync()).Trim();
                if (!string.IsNullOrWhiteSpace(clip))
                {
                    bool isUrl = clip.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                                 || clip.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
                    await _constellation.SendDropAsync(
                        text: isUrl ? null : clip,
                        url: isUrl ? clip : null,
                        title: null,
                        dropType: isUrl ? "link" : "clipboard_text",
                        targetDeviceKey: _selectedTargetKey);
                    return;
                }
            }
            StatusBanner.Visibility = Visibility.Visible;
            StatusBannerText.Text = "Clipboard is empty — copy text or a link first.";
        }
        catch { }
    }

    private void BeamTabBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_constellation == null) return;
        var tab = _prismService?.GetActiveTab();
        if (tab != null && !tab.IsPrivate && !string.IsNullOrWhiteSpace(tab.Url))
        {
            _ = _constellation.BeamPrismAsync(tab.Url, string.IsNullOrWhiteSpace(tab.Title) ? tab.Domain : tab.Title, _selectedTargetKey);
        }
    }

    private void DirectModuleBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_constellation == null || string.IsNullOrWhiteSpace(_selectedTargetKey)) return;
        if (sender is Button btn && btn.Tag is string mod)
        {
            _ = _constellation.SendScreenDirectorAsync(mod, _selectedTargetKey);
        }
    }

    private void RingTargetBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_constellation == null || string.IsNullOrWhiteSpace(_selectedTargetKey)) return;
        _ = _constellation.SendFindPingAsync(_selectedTargetKey);
    }

    private void NudgeTargetBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_constellation == null || string.IsNullOrWhiteSpace(_selectedTargetKey)) return;
        _ = _constellation.SendHapticNudgeAsync("Ping", _selectedTargetKey);
    }

    private void LockTargetBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_constellation == null || string.IsNullOrWhiteSpace(_selectedTargetKey)) return;
        _ = _constellation.SendLockDeviceAsync(_selectedTargetKey);
    }

    private void RemoteSlideBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_constellation == null || string.IsNullOrWhiteSpace(_selectedTargetKey)) return;
        if (sender is Button btn && btn.Tag is string dir)
        {
            _ = _constellation.SendSlideAsync(dir, _selectedTargetKey);
        }
    }

    private void RemoteTorchBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_constellation == null || string.IsNullOrWhiteSpace(_selectedTargetKey)) return;
        _ = _constellation.SendTorchToggleAsync("toggle", _selectedTargetKey);
    }

    private void ShortcutInputBox_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter) RunCustomShortcut();
    }

    private void RunShortcutBtn_Click(object sender, RoutedEventArgs e) => RunCustomShortcut();

    private void RunCustomShortcut()
    {
        if (_constellation == null || string.IsNullOrWhiteSpace(_selectedTargetKey)) return;
        string name = ShortcutInputBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(name)) return;
        ShortcutInputBox.Text = string.Empty;
        _ = _constellation.SendShortcutRunAsync(name, _selectedTargetKey);
    }

    private void StopFindRingBtn_Click(object sender, RoutedEventArgs e)
    {
        _constellation?.StopFindRing();
    }

    private void ToggleTargetVeilBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_constellation == null || string.IsNullOrWhiteSpace(_selectedTargetKey)) return;
        var dev = _constellation.Devices.FirstOrDefault(d => d.DeviceKey == _selectedTargetKey);
        if (dev != null)
        {
            _ = _constellation.ToggleLoreenVeilOnDeviceAsync(dev.DeviceKey, !dev.LoreenVeil);
        }
    }

    private void RemoteVolumeBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_constellation == null || string.IsNullOrWhiteSpace(_selectedTargetKey)) return;
        if (sender is Button btn && btn.Tag is string tag)
        {
            if (tag == "mute")
                _ = _constellation.SendVolumeAsync(null, null, "toggle", _selectedTargetKey);
            else if (int.TryParse(tag, out int delta))
                _ = _constellation.SendVolumeAsync(null, delta, null, _selectedTargetKey);
        }
    }

    private void RemoteMediaBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_constellation == null || string.IsNullOrWhiteSpace(_selectedTargetKey)) return;
        if (sender is Button btn && btn.Tag is string op)
        {
            _ = _constellation.SendMediaAsync(op, _selectedTargetKey);
        }
    }

    private void NowPlayingSwitchBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_constellation == null) return;
        var list = _constellation.Devices.Where(d => d.IsOnline && d.NowPlaying?.HasContent == true).ToList();
        if (list.Count <= 1) return;
        int idx = list.FindIndex(d => string.Equals(d.DeviceKey, _preferredMediaDeviceKey, StringComparison.OrdinalIgnoreCase));
        _preferredMediaDeviceKey = list[(idx + 1) % list.Count].DeviceKey;
        RefreshUI();
    }

    private async void NowPlayingMediaBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_constellation == null || _activeMediaDevice == null) return;
        if (sender is not Button btn || btn.Tag is not string op) return;
        if (_activeMediaDevice.IsLocalDevice)
            await WindowsSystemRemoteController.HandleMediaAsync(op);
        else
            await _constellation.SendMediaAsync(op, _activeMediaDevice.DeviceKey);
    }

    private void NowPlayingVolBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_constellation == null || _activeMediaDevice == null) return;
        if (sender is not Button btn || btn.Tag is not string tag) return;
        if (_activeMediaDevice.IsLocalDevice)
        {
            if (tag == "mute") WindowsSystemRemoteController.HandleVolume(null, null, "toggle");
            else if (int.TryParse(tag, out int d)) WindowsSystemRemoteController.HandleVolume(null, d, null);
        }
        else
        {
            if (tag == "mute") _ = _constellation.SendVolumeAsync(null, null, "toggle", _activeMediaDevice.DeviceKey);
            else if (int.TryParse(tag, out int d)) _ = _constellation.SendVolumeAsync(null, d, null, _activeMediaDevice.DeviceKey);
        }
    }

    private void LanToggleBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_constellation == null) return;
        _ = _constellation.SetLanFastLaneEnabledAsync(!_constellation.LanFastLaneEnabled);
    }

    private void BreatheSyncBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_constellation == null) return;
        bool nextActive = string.IsNullOrWhiteSpace(_constellation.ActiveBreathingPhase);
        _ = _constellation.SendSyncedBreathingAsync(nextActive);
    }

    private void MultiCamBtn_Click(object sender, RoutedEventArgs e)
    {
        OrbitMultiCamWindow.OpenOrFocus();
    }

    private void AcceptCamInviteBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_constellation?.PendingCameraInvite is OrbitCameraShareInvite invite)
        {
            OrbitMultiCamWindow.OpenOrFocus();
            _ = _constellation.AcceptCameraShareAsync(invite);
        }
    }

    private void DeclineCamInviteBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_constellation?.PendingCameraInvite is OrbitCameraShareInvite invite)
        {
            _ = _constellation.DeclineCameraShareAsync(invite);
        }
    }

    private void StopBreathingBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_constellation == null) return;
        _ = _constellation.SendSyncedBreathingAsync(false);
    }

    private void RemoteShutterBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_constellation == null || string.IsNullOrWhiteSpace(_selectedTargetKey)) return;
        if (sender is Button btn && btn.Tag is string spec)
        {
            var parts = spec.Split(':');
            string op = parts[0];
            int delaySec = parts.Length > 1 && int.TryParse(parts[1], out int d) ? d : 0;
            _ = _constellation.SendCameraShutterAsync(op, delaySec, _selectedTargetKey);
        }
    }

    private async void AttachFileDropBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_constellation == null) return;
        try
        {
            var picker = new FileOpenPicker
            {
                SuggestedStartLocation = PickerLocationId.Downloads
            };
            picker.FileTypeFilter.Add("*");
            if (MainWindow.ActiveHwnd != IntPtr.Zero)
            {
                WinRT.Interop.InitializeWithWindow.Initialize(picker, MainWindow.ActiveHwnd);
            }
            var file = await picker.PickSingleFileAsync();
            if (file != null && !string.IsNullOrWhiteSpace(file.Path))
            {
                await _constellation.SendFileDropAsync(file.Path, _selectedTargetKey);
            }
        }
        catch (Exception ex)
        {
            _constellation?.ReportLocalNotice($"File picker error: {ex.Message}");
        }
    }

    private void QuickDropInput_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter)
        {
            SendQuickDrop();
        }
    }

    private void SendQuickDropBtn_Click(object sender, RoutedEventArgs e) => SendQuickDrop();

    private void SendQuickDrop()
    {
        if (_constellation == null) return;
        string text = QuickDropInput.Text.Trim();
        if (string.IsNullOrWhiteSpace(text)) return;
        QuickDropInput.Text = string.Empty;
        bool isUrl = text.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                     || text.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
        _ = _constellation.SendDropAsync(
            text: isUrl ? null : text,
            url: isUrl ? text : null,
            title: null,
            dropType: isUrl ? "link" : "quick_note",
            targetDeviceKey: _selectedTargetKey);
    }
}
