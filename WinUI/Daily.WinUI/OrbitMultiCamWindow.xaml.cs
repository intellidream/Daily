using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading;
using System.Threading.Tasks;
using Daily.Models;
using Daily_WinUI.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.ApplicationModel.DataTransfer;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;
using Windows.UI;

namespace Daily_WinUI;

public sealed partial class OrbitMultiCamWindow : Window
{
    private static OrbitMultiCamWindow? _instance;

    public static void OpenOrFocus()
    {
        if (_instance == null)
        {
            _instance = new OrbitMultiCamWindow();
        }
        _instance.Activate();
    }

    public static void CloseIfOpen()
    {
        _instance?.Close();
    }

    private sealed class CameraSlotUi
    {
        public required Border RootBorder;
        public required Image VideoImage;
        public required SoftwareBitmapSource BitmapSource;
        public required StackPanel PlaceholderPanel;
        public required TextBlock StatusText;
        public required Button RetryBtn;
        public required TextBlock NameText;
        public required TextBlock FpsText;
        public required Border ObsActiveBadge;
        public required Border RecBadge;
        public required TextBlock RecTimerText;
        public required Button FlipBtn;
        public required StackPanel ZoomPanel;
        public string ZoomSignature = string.Empty;
        public readonly List<(double Factor, Button Btn)> ZoomButtons = new();
        public required Button TorchBtn;
        public required Button RecBtn;
        public required Button CopyUrlBtn;
        public required Button DisconnectBtn;
        public int IsDecoding;
        public string BoundSessionId = string.Empty;
    }

    private readonly IOrbitConstellationService? _constellation;
    private readonly Dictionary<string, CameraSlotUi> _slots = new(StringComparer.OrdinalIgnoreCase);
    private readonly DispatcherTimer _recTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private string? _focusedSessionId;
    private bool _isClosing;

    public OrbitMultiCamWindow()
    {
        InitializeComponent();
        ExtendsContentIntoTitleBar = true;
        try { AppWindow.Resize(new Windows.Graphics.SizeInt32(980, 620)); } catch { }

        _constellation = App.Current?.Services?.GetService<IOrbitConstellationService>();
        if (_constellation != null)
        {
            _constellation.StateChanged += OnConstellationStateChanged;
            _constellation.IncomingCameraFrameReceived += OnIncomingCameraFrame;
            _constellation.IncomingCameraClosed += OnIncomingCameraClosed;
        }
        OrbitLocalObsMjpegServer.Shared.StateChanged += OnObsStateChanged;

        _recTimer.Tick += (_, _) => UpdateTimers();
        _recTimer.Start();
        Closed += OnWindowClosed;

        RebuildGridAndSyncObs();
    }

    private void OnConstellationStateChanged()
    {
        DispatcherQueue.TryEnqueue(RebuildGridAndSyncObs);
    }

    private void OnObsStateChanged()
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            ObsUrlText.Text = OrbitLocalObsMjpegServer.Shared.ActiveStreamUrl() ?? "OBS Server stopped";
        });
    }

    private void OnIncomingCameraClosed(string sessionId)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            _slots.Remove(sessionId);
            OrbitLocalObsMjpegServer.Shared.UnregisterSession(sessionId);
            if (string.Equals(_focusedSessionId, sessionId, StringComparison.OrdinalIgnoreCase))
            {
                _focusedSessionId = _constellation?.ActiveIncomingCameras.FirstOrDefault()?.SessionId;
                OrbitLocalObsMjpegServer.Shared.SetFocusedSession(_focusedSessionId);
            }
            RebuildGridAndSyncObs();
        });
    }

    private void OnIncomingCameraFrame(string sessionId, byte[] jpegBytes)
    {
        OrbitLocalObsMjpegServer.Shared.PushFrame(sessionId, jpegBytes);
        if (!_slots.TryGetValue(sessionId, out var slot)) return;
        if (Interlocked.CompareExchange(ref slot.IsDecoding, 1, 0) != 0) return;

        _ = Task.Run(async () =>
        {
            SoftwareBitmap? bgra = null;
            try
            {
                using var stream = new InMemoryRandomAccessStream();
                await stream.WriteAsync(jpegBytes.AsBuffer());
                stream.Seek(0);
                var decoder = await BitmapDecoder.CreateAsync(stream);
                bgra = await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied);
            }
            catch
            {
                bgra?.Dispose();
                Interlocked.Exchange(ref slot.IsDecoding, 0);
                return;
            }

            if (bgra == null || _isClosing)
            {
                bgra?.Dispose();
                Interlocked.Exchange(ref slot.IsDecoding, 0);
                return;
            }

            bool enqueued = DispatcherQueue.TryEnqueue(async () =>
            {
                try
                {
                    await slot.BitmapSource.SetBitmapAsync(bgra);
                    slot.PlaceholderPanel.Visibility = Visibility.Collapsed;
                }
                catch { }
                finally
                {
                    bgra.Dispose();
                    Interlocked.Exchange(ref slot.IsDecoding, 0);
                }
            });
            if (!enqueued)
            {
                bgra.Dispose();
                Interlocked.Exchange(ref slot.IsDecoding, 0);
            }
        });
    }

    private void RebuildGridAndSyncObs()
    {
        if (_constellation == null) return;
        var cams = _constellation.ActiveIncomingCameras;

        if (cams.Count == 0)
        {
            OrbitLocalObsMjpegServer.Shared.Stop();
            _focusedSessionId = null;
            _slots.Clear();
            CameraGrid.Children.Clear();
            CameraGrid.RowDefinitions.Clear();
            CameraGrid.ColumnDefinitions.Clear();
            EmptyStatePanel.Visibility = Visibility.Visible;
            StatusDot.Fill = new SolidColorBrush(Color.FromArgb(0xFF, 0xFF, 0x9F, 0x0A));
            MeshMetaText.Text = "0/3 · LAN Direct · 0 B Egress";
            RecordAllBtn.Visibility = Visibility.Collapsed;
            return;
        }

        EmptyStatePanel.Visibility = Visibility.Collapsed;
        RecordAllBtn.Visibility = Visibility.Visible;
        OrbitLocalObsMjpegServer.Shared.EnsureStarted();

        foreach (var cam in cams)
        {
            OrbitLocalObsMjpegServer.Shared.RegisterSession(cam.SessionId, OrbitConstellationEngine.CameraFeedSlug(cam.DeviceName));
        }
        if (string.IsNullOrEmpty(_focusedSessionId) || !cams.Any(c => string.Equals(c.SessionId, _focusedSessionId, StringComparison.OrdinalIgnoreCase)))
        {
            _focusedSessionId = cams[0].SessionId;
        }
        OrbitLocalObsMjpegServer.Shared.SetFocusedSession(_focusedSessionId);
        ObsUrlText.Text = OrbitLocalObsMjpegServer.Shared.ActiveStreamUrl() ?? "Starting OBS server...";

        bool anyConnected = cams.Any(c => c.IsConnected);
        StatusDot.Fill = new SolidColorBrush(anyConnected ? Color.FromArgb(0xFF, 0x34, 0xC7, 0x59) : Color.FromArgb(0xFF, 0xFF, 0x9F, 0x0A));
        MeshMetaText.Text = $"{cams.Count}/3 · LAN Direct · 0 B Egress";

        // Remove stale slots
        var validIds = new HashSet<string>(cams.Select(c => c.SessionId), StringComparer.OrdinalIgnoreCase);
        foreach (var stale in _slots.Keys.Where(k => !validIds.Contains(k)).ToList())
        {
            _slots.Remove(stale);
        }

        // Rebuild grid only when slot count or membership changes, otherwise update in place!
        bool layoutChanged = CameraGrid.Children.Count != cams.Count ||
                             cams.Any(c => !_slots.ContainsKey(c.SessionId));

        if (layoutChanged)
        {
            CameraGrid.Children.Clear();
            CameraGrid.RowDefinitions.Clear();
            CameraGrid.ColumnDefinitions.Clear();

            if (cams.Count == 1)
            {
                CameraGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
                CameraGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            }
            else if (cams.Count == 2)
            {
                CameraGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
                CameraGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                CameraGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            }
            else
            {
                CameraGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
                CameraGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
                CameraGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                CameraGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            }

            for (int i = 0; i < cams.Count; i++)
            {
                var cam = cams[i];
                var slot = _slots.TryGetValue(cam.SessionId, out var existing) ? existing : CreateSlot(cam);
                _slots[cam.SessionId] = slot;

                if (cams.Count == 3 && i == 2)
                {
                    Grid.SetRow(slot.RootBorder, 1);
                    Grid.SetColumn(slot.RootBorder, 0);
                    Grid.SetColumnSpan(slot.RootBorder, 2);
                }
                else
                {
                    Grid.SetRow(slot.RootBorder, 0);
                    Grid.SetColumn(slot.RootBorder, i);
                    Grid.SetColumnSpan(slot.RootBorder, 1);
                }
                CameraGrid.Children.Add(slot.RootBorder);
            }
        }

        foreach (var cam in cams)
        {
            if (_slots.TryGetValue(cam.SessionId, out var slot))
            {
                UpdateSlotUi(slot, cam);
            }
        }
        UpdateTimers();
    }

    private CameraSlotUi CreateSlot(OrbitCameraStreamSession session)
    {
        var src = new SoftwareBitmapSource();
        var img = new Image { Source = src, Stretch = Stretch.Uniform };

        var statusText = new TextBlock
        {
            Text = session.StatusText,
            FontSize = 12,
            Foreground = new SolidColorBrush(Color.FromArgb(0xCC, 0xFF, 0xFF, 0xFF)),
            HorizontalAlignment = HorizontalAlignment.Center
        };
        var retryBtn = new Button
        {
            Content = "Retry",
            FontSize = 11,
            FontWeight = Microsoft.UI.Text.FontWeights.Bold,
            Background = new SolidColorBrush(Color.FromArgb(0xFF, 0x00, 0xE5, 0xFF)),
            Foreground = new SolidColorBrush(Colors.Black),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(12, 5, 12, 5),
            HorizontalAlignment = HorizontalAlignment.Center
        };
        var placeholder = new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Spacing = 8
        };
        placeholder.Children.Add(new ProgressRing { IsActive = true, Width = 28, Height = 28 });
        placeholder.Children.Add(statusText);
        placeholder.Children.Add(retryBtn);

        var nameText = new TextBlock { Text = session.DeviceName, FontSize = 12, FontWeight = Microsoft.UI.Text.FontWeights.Bold, Foreground = new SolidColorBrush(Colors.White) };
        var fpsText = new TextBlock { Text = "0 fps", FontSize = 11, FontFamily = new FontFamily("Consolas"), Foreground = new SolidColorBrush(Color.FromArgb(0xFF, 0x34, 0xC7, 0x59)) };
        var metaChip = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7 };
        metaChip.Children.Add(nameText);
        metaChip.Children.Add(fpsText);
        var metaBorder = new Border { Background = new SolidColorBrush(Color.FromArgb(0xAA, 0x00, 0x00, 0x00)), CornerRadius = new CornerRadius(12), Padding = new Thickness(10, 4, 10, 4), Child = metaChip };

        var obsBadge = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0xFF, 0x00, 0xE5, 0xFF)),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(8, 3, 8, 3),
            Visibility = Visibility.Collapsed,
            Child = new TextBlock { Text = "OBS ACTIVE", FontSize = 10, FontWeight = Microsoft.UI.Text.FontWeights.Bold, Foreground = new SolidColorBrush(Colors.Black) }
        };

        var recTimerText = new TextBlock { Text = "REC 00:00", FontSize = 10.5, FontFamily = new FontFamily("Consolas"), FontWeight = Microsoft.UI.Text.FontWeights.Bold, Foreground = new SolidColorBrush(Colors.White) };
        var recBadge = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0xCC, 0xFF, 0x45, 0x3A)),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(8, 3, 8, 3),
            Visibility = Visibility.Collapsed,
            Child = recTimerText
        };

        var copyUrlBtn = new Button { Content = "OBS URL", FontSize = 10.5, Background = new SolidColorBrush(Color.FromArgb(0xAA, 0x00, 0x00, 0x00)), Foreground = new SolidColorBrush(Colors.White), CornerRadius = new CornerRadius(10), Padding = new Thickness(9, 4, 9, 4) };
        var disconnectBtn = new Button { Content = "✕", FontSize = 11, FontWeight = Microsoft.UI.Text.FontWeights.Bold, Background = new SolidColorBrush(Color.FromArgb(0xB8, 0x00, 0x00, 0x00)), Foreground = new SolidColorBrush(Colors.White), CornerRadius = new CornerRadius(14), Width = 28, Height = 28, Padding = new Thickness(0) };

        var topLeft = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        topLeft.Children.Add(metaBorder);
        topLeft.Children.Add(obsBadge);
        topLeft.Children.Add(recBadge);

        var topRight = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        topRight.Children.Add(copyUrlBtn);
        topRight.Children.Add(disconnectBtn);

        var topRow = new Grid();
        topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        topRow.Children.Add(topLeft);
        Grid.SetColumn(topRight, 1);
        topRow.Children.Add(topRight);

        var flipBtn = MakeCtrlBtn("Flip");
        var zoomPanel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        var torchBtn = MakeCtrlBtn("Torch");
        var recBtn = MakeCtrlBtn("Rec");

        var ctrlBar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, HorizontalAlignment = HorizontalAlignment.Center };
        ctrlBar.Children.Add(flipBtn);
        ctrlBar.Children.Add(zoomPanel);
        ctrlBar.Children.Add(torchBtn);
        ctrlBar.Children.Add(recBtn);

        var overlay = new Grid { Padding = new Thickness(10) };
        overlay.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        overlay.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        overlay.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        overlay.Children.Add(topRow);
        Grid.SetRow(ctrlBar, 2);
        overlay.Children.Add(ctrlBar);

        var rootGrid = new Grid { Background = new SolidColorBrush(Colors.Black) };
        rootGrid.Children.Add(img);
        rootGrid.Children.Add(placeholder);
        rootGrid.Children.Add(overlay);

        var rootBorder = new Border
        {
            CornerRadius = new CornerRadius(14),
            BorderThickness = new Thickness(2),
            Child = rootGrid
        };

        var slot = new CameraSlotUi
        {
            RootBorder = rootBorder,
            VideoImage = img,
            BitmapSource = src,
            PlaceholderPanel = placeholder,
            StatusText = statusText,
            RetryBtn = retryBtn,
            NameText = nameText,
            FpsText = fpsText,
            ObsActiveBadge = obsBadge,
            RecBadge = recBadge,
            RecTimerText = recTimerText,
            FlipBtn = flipBtn,
            ZoomPanel = zoomPanel,
            TorchBtn = torchBtn,
            RecBtn = recBtn,
            CopyUrlBtn = copyUrlBtn,
            DisconnectBtn = disconnectBtn,
            BoundSessionId = session.SessionId
        };

        string sid = session.SessionId;
        rootBorder.PointerPressed += (_, _) =>
        {
            _focusedSessionId = sid;
            OrbitLocalObsMjpegServer.Shared.SetFocusedSession(sid);
            RebuildGridAndSyncObs();
        };
        retryBtn.Click += (_, _) => _constellation?.RetryIncomingCamera(sid);
        flipBtn.Click += (_, _) => _ = SendControlForSlot(sid, "flip");
        torchBtn.Click += (_, _) => _ = SendControlForSlot(sid, "torch", "toggle");
        recBtn.Click += (_, _) =>
        {
            var cur = _constellation?.ActiveIncomingCameras.FirstOrDefault(c => c.SessionId == sid);
            if (cur != null) _ = SendControlForSlot(sid, cur.IsRecording ? "rec_stop" : "rec_start");
        };
        copyUrlBtn.Click += (_, _) =>
        {
            var cur = _constellation?.ActiveIncomingCameras.FirstOrDefault(c => c.SessionId == sid);
            if (cur == null) return;
            string? url = OrbitLocalObsMjpegServer.Shared.StreamUrl(OrbitConstellationEngine.CameraFeedSlug(cur.DeviceName));
            if (url != null) CopyText(url);
        };
        disconnectBtn.Click += (_, _) =>
        {
            if (_constellation != null) _ = _constellation.DisconnectIncomingCameraAsync(sid);
        };

        return slot;
    }

    private static Button MakeCtrlBtn(string label) => new()
    {
        Content = label,
        FontSize = 11,
        FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
        Background = new SolidColorBrush(Color.FromArgb(0xB0, 0x00, 0x00, 0x00)),
        Foreground = new SolidColorBrush(Colors.White),
        CornerRadius = new CornerRadius(12),
        Padding = new Thickness(10, 5, 10, 5)
    };

    private void UpdateSlotUi(CameraSlotUi slot, OrbitCameraStreamSession s)
    {
        slot.NameText.Text = s.DeviceName;
        slot.FpsText.Text = $"{s.Fps} fps";
        slot.FpsText.Foreground = new SolidColorBrush(s.IsConnected ? Color.FromArgb(0xFF, 0x34, 0xC7, 0x59) : Color.FromArgb(0xFF, 0xFF, 0x9F, 0x0A));
        slot.StatusText.Text = s.StatusText;

        bool isFocused = string.Equals(_focusedSessionId, s.SessionId, StringComparison.OrdinalIgnoreCase);
        slot.ObsActiveBadge.Visibility = isFocused ? Visibility.Visible : Visibility.Collapsed;
        slot.RootBorder.BorderBrush = new SolidColorBrush(isFocused ? Color.FromArgb(0xFF, 0x00, 0xE5, 0xFF) : Color.FromArgb(0x28, 0xFF, 0xFF, 0xFF));

        var zooms = s.AvailableZooms ?? new List<double> { 1.0 };
        string sig = string.Join(",", zooms.Select(z => z.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)));
        if (!string.Equals(slot.ZoomSignature, sig, StringComparison.Ordinal))
        {
            slot.ZoomSignature = sig;
            slot.ZoomPanel.Children.Clear();
            slot.ZoomButtons.Clear();
            if (zooms.Count > 1)
            {
                string sid = s.SessionId;
                foreach (var factor in zooms)
                {
                    var btn = MakeCtrlBtn(OrbitConstellationEngine.FormatZoomLabel(factor));
                    string valStr = factor.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
                    btn.Click += (_, _) => _ = SendControlForSlot(sid, "zoom", valStr);
                    slot.ZoomPanel.Children.Add(btn);
                    slot.ZoomButtons.Add((factor, btn));
                }
                slot.ZoomPanel.Visibility = Visibility.Visible;
            }
            else
            {
                slot.ZoomPanel.Visibility = Visibility.Collapsed;
            }
        }
        foreach (var (factor, btn) in slot.ZoomButtons)
        {
            StyleZoomBtn(btn, Math.Abs(s.Zoom - factor) < 0.18);
        }

        slot.TorchBtn.Visibility = string.Equals(s.Facing, "back", StringComparison.OrdinalIgnoreCase) ? Visibility.Visible : Visibility.Collapsed;
        slot.TorchBtn.Content = s.TorchOn ? "Torch ON" : "Torch";
        slot.TorchBtn.Foreground = new SolidColorBrush(s.TorchOn ? Color.FromArgb(0xFF, 0xFF, 0xD6, 0x0A) : Colors.White);

        slot.RecBtn.Content = s.IsRecording ? "Stop Rec" : "Rec";
        slot.RecBtn.Background = new SolidColorBrush(s.IsRecording ? Color.FromArgb(0xFF, 0xFF, 0x45, 0x3A) : Color.FromArgb(0x70, 0xFF, 0x45, 0x3A));
        slot.RecBadge.Visibility = s.IsRecording ? Visibility.Visible : Visibility.Collapsed;
    }

    private static void StyleZoomBtn(Button btn, bool selected)
    {
        btn.Background = new SolidColorBrush(selected ? Color.FromArgb(0xFF, 0x00, 0xE5, 0xFF) : Color.FromArgb(0xB0, 0x00, 0x00, 0x00));
        btn.Foreground = new SolidColorBrush(selected ? Colors.Black : Colors.White);
    }

    private void UpdateTimers()
    {
        if (_constellation == null) return;
        long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var cams = _constellation.ActiveIncomingCameras;
        bool anyRec = false;
        long earliestStart = long.MaxValue;
        foreach (var cam in cams)
        {
            if (cam.IsRecording && cam.RecStartedAtMs is long ts)
            {
                anyRec = true;
                if (ts < earliestStart) earliestStart = ts;
                if (_slots.TryGetValue(cam.SessionId, out var slot))
                {
                    int sec = Math.Max(0, (int)((nowMs - ts) / 1000));
                    slot.RecTimerText.Text = $"REC {sec / 60:D2}:{sec % 60:D2}";
                }
            }
        }
        if (anyRec && earliestStart < long.MaxValue)
        {
            int sec = Math.Max(0, (int)((nowMs - earliestStart) / 1000));
            RecordAllLabel.Text = $"Stop All ({sec / 60:D2}:{sec % 60:D2})";
            RecordAllBtn.Background = new SolidColorBrush(Color.FromArgb(0xFF, 0xFF, 0x45, 0x3A));
        }
        else
        {
            RecordAllLabel.Text = "Record All";
            RecordAllBtn.Background = new SolidColorBrush(Color.FromArgb(0x44, 0xFF, 0x45, 0x3A));
        }
    }

    private async Task SendControlForSlot(string sessionId, string cmd, string? value = null)
    {
        var cam = _constellation?.ActiveIncomingCameras.FirstOrDefault(c => c.SessionId == sessionId);
        if (cam == null || _constellation == null) return;
        await _constellation.SendCameraControlAsync(sessionId, cam.DeviceKey, cmd, value);
    }

    private void CopyObsBtn_Click(object sender, RoutedEventArgs e)
    {
        string? url = OrbitLocalObsMjpegServer.Shared.ActiveStreamUrl();
        if (url != null)
        {
            CopyText(url);
            CopyObsBtn.Content = "Copied!";
            _ = Task.Run(async () =>
            {
                await Task.Delay(1600);
                DispatcherQueue.TryEnqueue(() => CopyObsBtn.Content = "Copy OBS");
            });
        }
    }

    private async void ObsHelpBtn_Click(object sender, RoutedEventArgs e)
    {
        string port = OrbitLocalObsMjpegServer.Shared.ActivePort?.ToString() ?? "19847";
        var dlg = new ContentDialog
        {
            Title = "OBS Studio & Zoom / Google Meet",
            Content = $"1. In OBS Studio, add a Media Source (uncheck Local File, Input = http://127.0.0.1:{port}/cam/active.mjpeg) OR a Browser Source (URL = http://127.0.0.1:{port}/cam/active).\n\n" +
                      "2. Click any phone tile in Orbit Multi-Cam Director to live-switch /cam/active.\n\n" +
                      "3. Click 'Start Virtual Camera' in OBS and select 'OBS Virtual Camera' inside Zoom, Google Meet, or Teams.",
            CloseButtonText = "Got it",
            XamlRoot = Content.XamlRoot
        };
        try { await dlg.ShowAsync(); } catch { }
    }

    private void RecordAllBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_constellation == null) return;
        bool anyRec = _constellation.ActiveIncomingCameras.Any(c => c.IsRecording);
        _ = _constellation.SendRecordAllCamerasAsync(!anyRec);
    }

    private async void EndAllBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_constellation != null)
        {
            await _constellation.StopAllIncomingCamerasAsync();
        }
        Close();
    }

    private static void CopyText(string text)
    {
        try
        {
            var dp = new DataPackage();
            dp.SetText(text);
            Clipboard.SetContent(dp);
        }
        catch { }
    }

    private void OnWindowClosed(object sender, WindowEventArgs args)
    {
        _isClosing = true;
        _recTimer.Stop();
        if (_constellation != null)
        {
            _constellation.StateChanged -= OnConstellationStateChanged;
            _constellation.IncomingCameraFrameReceived -= OnIncomingCameraFrame;
            _constellation.IncomingCameraClosed -= OnIncomingCameraClosed;
            if (_constellation.IsMultiCamDirectorPresented || _constellation.ActiveIncomingCameras.Count > 0)
            {
                _ = _constellation.StopAllIncomingCamerasAsync();
            }
        }
        OrbitLocalObsMjpegServer.Shared.StateChanged -= OnObsStateChanged;
        OrbitLocalObsMjpegServer.Shared.Stop();
        _instance = null;
    }
}
