using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading.Tasks;
using Daily_WinUI.Models;
using Daily_WinUI.Services;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Shapes;
using Windows.ApplicationModel.DataTransfer;
using Windows.Foundation;
using Windows.Graphics;
using Windows.Graphics.Imaging;
using Windows.Media.Capture;
using Windows.Media.MediaProperties;
using Windows.Media.SpeechRecognition;
using Windows.Storage;
using Windows.Storage.Pickers;
using Windows.Storage.Streams;
using Windows.UI;

namespace Daily_WinUI.Views;

public sealed class FeedbackCaptureWindow : Window
{
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    private readonly string _initialModule;
    private ElementTheme _theme;
    private readonly Func<Task<byte[]?>>? _captureMainWindowAsync;
    private readonly Grid _rootGrid;
    private readonly Border _headerBorder;
    private readonly Border _footerBorder;

    private string _selectedKind = "bug";
    private byte[]? _suggestedSnapshotBytes;
    private readonly List<FeedbackAttachmentDraft> _attachments = new();
    private byte[]? _recordedAudioBytes;
    private double? _recordedAudioDurationSec;
    private bool _usedVoiceStt;

    // Speech & Audio capture
    private SpeechRecognizer? _speechRecognizer;
    private MediaCapture? _mediaCapture;
    private StorageFile? _tempAudioFile;
    private DispatcherTimer? _recordTimer;
    private double _elapsedSec;
    private bool _isRecording;
    private bool _isRecordingAudio;
    private string _baseTextBeforeVoice = "";

    // UI Controls
    private readonly StackPanel _kindButtonsPanel;
    private readonly ComboBox _moduleCombo;
    private readonly TextBox _titleBox;
    private readonly TextBox _bodyBox;
    private readonly Button _dictateButton;
    private readonly CheckBox _attachAudioCheck;
    private readonly TextBlock _audioPillText;
    private readonly Border _audioPillBorder;
    private readonly Border _suggestedSnapBanner;
    private readonly TextBlock _suggestedSnapText;
    private readonly StackPanel _thumbnailsPanel;
    private readonly TextBlock _attachmentsTitle;
    private readonly ToggleSwitch _anonymousSwitch;
    private readonly CheckBox _basicContextCheck;
    private readonly CheckBox _diagnosticsCheck;
    private readonly CheckBox _aiConsentCheck;
    private readonly CheckBox _publicPromoCheck;
    private readonly Border _errorBanner;
    private readonly TextBlock _errorText;
    private readonly Button _sendButton;
    private readonly ScrollViewer _formScroll;
    private readonly StackPanel _successPanel;
    private readonly TextBlock _successTitleText;
    private readonly TextBlock _successSummaryText;

    public FeedbackCaptureWindow(
        string initialModule = "dashboard",
        byte[]? suggestedSnapshotBytes = null,
        Func<Task<byte[]?>>? captureMainWindowAsync = null,
        ElementTheme theme = ElementTheme.Dark)
    {
        _initialModule = string.IsNullOrWhiteSpace(initialModule) ? "dashboard" : initialModule;
        _suggestedSnapshotBytes = suggestedSnapshotBytes;
        _captureMainWindowAsync = captureMainWindowAsync;
        _theme = theme == ElementTheme.Default ? ElementTheme.Dark : theme;

        Title = "DayOne – Feedback Hub";
        Daily_WinUI.Services.SkinManager.ApplyWindowIcon(AppWindow);
        SystemBackdrop = new MicaBackdrop();
        App.Current.RegisterSecondaryWindow(this);

        _rootGrid = new Grid
        {
            RequestedTheme = _theme,
            Background = new SolidColorBrush(Colors.Transparent)
        };
        var rootGrid = _rootGrid;
        rootGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        rootGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        rootGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        // Header
        _headerBorder = new Border
        {
            Padding = new Thickness(20, 14, 20, 14),
            BorderThickness = new Thickness(0, 0, 0, 1),
            BorderBrush = GetDividerBrush(_theme)
        };
        var headerBorder = _headerBorder;
        var headerStack = new StackPanel { Spacing = 2 };
        headerStack.Children.Add(new TextBlock { Text = "Feedback Hub", FontSize = 16, FontWeight = Microsoft.UI.Text.FontWeights.Bold });
        headerStack.Children.Add(new TextBlock { Text = "Fast text, voice dictation, local screenshot redaction & transparent telemetry", FontSize = 11.5, Opacity = 0.65 });
        headerBorder.Child = headerStack;
        Grid.SetRow(headerBorder, 0);
        rootGrid.Children.Add(headerBorder);

        // Form Body
        _formScroll = new ScrollViewer { Padding = new Thickness(20, 14, 20, 14) };
        var formStack = new StackPanel { Spacing = 14 };

        _errorBanner = new Border
        {
            Visibility = Visibility.Collapsed,
            Background = new SolidColorBrush(Color.FromArgb(35, 239, 68, 68)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(120, 239, 68, 68)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(12, 8, 12, 8)
        };
        _errorText = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = new SolidColorBrush(Color.FromArgb(255, 252, 165, 165)), FontSize = 12 };
        _errorBanner.Child = _errorText;
        formStack.Children.Add(_errorBanner);

        // Kind & Module
        _kindButtonsPanel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        RebuildKindButtons();
        formStack.Children.Add(_kindButtonsPanel);

        var modRow = new Grid { ColumnSpacing = 12 };
        modRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        modRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        _moduleCombo = new ComboBox
        {
            DisplayMemberPath = "DisplayName",
            SelectedValuePath = "WireValue",
            ItemsSource = FeedbackCatalog.Modules,
            MinWidth = 180
        };
        _moduleCombo.SelectedValue = _initialModule;
        _moduleCombo.SelectionChanged += (_, _) => UpdatePublicPromoVisibility();
        Grid.SetColumn(_moduleCombo, 0);
        modRow.Children.Add(_moduleCombo);

        _titleBox = new TextBox { PlaceholderText = "Optional short title" };
        Grid.SetColumn(_titleBox, 1);
        modRow.Children.Add(_titleBox);
        formStack.Children.Add(modRow);

        // Details + Voice
        var voiceBar = new Grid { ColumnSpacing = 8 };
        voiceBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        voiceBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        voiceBar.Children.Add(new TextBlock { Text = "Details", FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });

        _dictateButton = new Button { Content = "Dictate / Voice" };
        _dictateButton.Click += DictateButton_Click;
        Grid.SetColumn(_dictateButton, 1);
        voiceBar.Children.Add(_dictateButton);
        formStack.Children.Add(voiceBar);

        _bodyBox = new TextBox
        {
            PlaceholderText = "Describe the bug, idea, or tap Dictate...",
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            MinHeight = 110,
            MaxHeight = 180
        };
        _bodyBox.TextChanged += (_, _) => UpdateSendButtonState();
        formStack.Children.Add(_bodyBox);

        _attachAudioCheck = new CheckBox
        {
            Content = "Attach original voice recording (max 60s · auto-deleted after 30 days)"
        };
        formStack.Children.Add(_attachAudioCheck);

        _audioPillBorder = new Border
        {
            Visibility = Visibility.Collapsed,
            Background = new SolidColorBrush(Color.FromArgb(30, 56, 189, 248)),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(10, 6, 10, 6)
        };
        var audioPillRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        _audioPillText = new TextBlock { VerticalAlignment = VerticalAlignment.Center, FontSize = 12 };
        var removeAudioBtn = new Button { Content = "Remove" };
        removeAudioBtn.Click += (_, _) =>
        {
            _recordedAudioBytes = null;
            _recordedAudioDurationSec = null;
            _audioPillBorder.Visibility = Visibility.Collapsed;
        };
        audioPillRow.Children.Add(_audioPillText);
        audioPillRow.Children.Add(removeAudioBtn);
        _audioPillBorder.Child = audioPillRow;
        formStack.Children.Add(_audioPillBorder);

        // Screenshots
        var shotHeader = new Grid { ColumnSpacing = 8 };
        shotHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        shotHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _attachmentsTitle = new TextBlock { Text = "Screenshots (0/3 · click thumbnail to blur)", FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        shotHeader.Children.Add(_attachmentsTitle);

        var shotBtns = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        var snapBtn = new Button { Content = "Capture Window" };
        snapBtn.Click += SnapBtn_Click;
        var pasteBtn = new Button { Content = "Paste (Ctrl+V)" };
        pasteBtn.Click += PasteBtn_Click;
        var browseBtn = new Button { Content = "Browse" };
        browseBtn.Click += BrowseBtn_Click;
        shotBtns.Children.Add(snapBtn);
        shotBtns.Children.Add(pasteBtn);
        shotBtns.Children.Add(browseBtn);
        Grid.SetColumn(shotBtns, 1);
        shotHeader.Children.Add(shotBtns);
        formStack.Children.Add(shotHeader);

        // Opt-in RAM snapshot chip
        _suggestedSnapBanner = new Border
        {
            Visibility = _suggestedSnapshotBytes != null ? Visibility.Visible : Visibility.Collapsed,
            Background = new SolidColorBrush(Color.FromArgb(30, 56, 189, 248)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(90, 56, 189, 248)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(10, 6, 10, 6)
        };
        var snapBannerGrid = new Grid { ColumnSpacing = 8 };
        snapBannerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        snapBannerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _suggestedSnapText = new TextBlock { Text = $"Attach screenshot of {_initialModule} (captured locally)", VerticalAlignment = VerticalAlignment.Center, FontSize = 12 };
        var attachSnapBtn = new Button { Content = "Attach" };
        attachSnapBtn.Click += async (_, _) =>
        {
            if (_suggestedSnapshotBytes != null)
            {
                await AddImageBytesAsync(_suggestedSnapshotBytes, "screenshot");
                _suggestedSnapshotBytes = null;
                _suggestedSnapBanner.Visibility = Visibility.Collapsed;
            }
        };
        var dismissSnapBtn = new Button { Content = "Dismiss" };
        dismissSnapBtn.Click += (_, _) =>
        {
            _suggestedSnapshotBytes = null;
            _suggestedSnapBanner.Visibility = Visibility.Collapsed;
        };
        var snapActions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        snapActions.Children.Add(attachSnapBtn);
        snapActions.Children.Add(dismissSnapBtn);
        Grid.SetColumn(snapActions, 1);
        snapBannerGrid.Children.Add(_suggestedSnapText);
        snapBannerGrid.Children.Add(snapActions);
        _suggestedSnapBanner.Child = snapBannerGrid;
        formStack.Children.Add(_suggestedSnapBanner);

        _thumbnailsPanel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        formStack.Children.Add(_thumbnailsPanel);

        // Privacy & Telemetry
        var privHeader = new Grid();
        privHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        privHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        privHeader.Children.Add(new TextBlock { Text = "Privacy, GDPR & Telemetry", FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
        var previewJsonBtn = new Button { Content = "Preview Exact JSON" };
        previewJsonBtn.Click += PreviewJsonBtn_Click;
        Grid.SetColumn(previewJsonBtn, 1);
        privHeader.Children.Add(previewJsonBtn);
        formStack.Children.Add(privHeader);

        _anonymousSwitch = new ToggleSwitch
        {
            Header = "Submit Anonymously (no user ID stored)",
            OnContent = "Anonymous",
            OffContent = "Identified (Replies & GDPR Control)"
        };
        formStack.Children.Add(_anonymousSwitch);

        _basicContextCheck = new CheckBox { Content = "Include minimal app context (version, OS, module)", IsChecked = true };
        _diagnosticsCheck = new CheckBox { Content = "Include sanitized error log ring-buffer (<=16 KB · no PII)", IsChecked = false };
        _aiConsentCheck = new CheckBox { Content = "Allow server-side AI categorization (no PII, no model training)", IsChecked = true };
        _publicPromoCheck = new CheckBox { Content = "Allow anonymized promotion to public Feature Board (no attachments)", IsChecked = false, Visibility = Visibility.Collapsed };

        formStack.Children.Add(_basicContextCheck);
        formStack.Children.Add(_diagnosticsCheck);
        formStack.Children.Add(_aiConsentCheck);
        formStack.Children.Add(_publicPromoCheck);

        formStack.Children.Add(new TextBlock
        {
            Text = "GDPR Notice: Stored in EU (eu-west-1). Voice clips auto-delete after 30 days; resolved screenshots after 90 days. Identified items can be permanently deleted anytime in Settings → Feedback.",
            FontSize = 11,
            Opacity = 0.65,
            TextWrapping = TextWrapping.Wrap
        });

        _formScroll.Content = formStack;
        Grid.SetRow(_formScroll, 1);
        rootGrid.Children.Add(_formScroll);

        // Success View
        _successPanel = new StackPanel
        {
            Visibility = Visibility.Collapsed,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Spacing = 12,
            Padding = new Thickness(32)
        };
        _successPanel.Children.Add(new FontIcon { Glyph = "\uE73E", FontFamily = new FontFamily("Segoe Fluent Icons"), FontSize = 44, Foreground = new SolidColorBrush(Color.FromArgb(255, 16, 185, 129)) });
        _successTitleText = new TextBlock { FontSize = 18, FontWeight = Microsoft.UI.Text.FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center };
        _successSummaryText = new TextBlock { FontSize = 13, Opacity = 0.75, TextWrapping = TextWrapping.Wrap, MaxWidth = 480, HorizontalAlignment = HorizontalAlignment.Center };
        var doneBtn = new Button { Content = "Done", HorizontalAlignment = HorizontalAlignment.Center };
        doneBtn.Click += (_, _) => Close();
        _successPanel.Children.Add(_successTitleText);
        _successPanel.Children.Add(_successSummaryText);
        _successPanel.Children.Add(doneBtn);
        Grid.SetRow(_successPanel, 1);
        rootGrid.Children.Add(_successPanel);

        // Footer
        _footerBorder = new Border
        {
            Padding = new Thickness(20, 12, 20, 14),
            BorderThickness = new Thickness(0, 1, 0, 0),
            BorderBrush = GetDividerBrush(_theme)
        };
        var footerBorder = _footerBorder;
        var footerGrid = new Grid();
        footerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        footerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var cancelBtn = new Button { Content = "Cancel" };
        cancelBtn.Click += (_, _) => Close();
        footerGrid.Children.Add(cancelBtn);

        _sendButton = new Button { Content = "Send Feedback", IsEnabled = false };
        _sendButton.Click += SendButton_Click;
        Grid.SetColumn(_sendButton, 1);
        footerGrid.Children.Add(_sendButton);

        footerBorder.Child = footerGrid;
        Grid.SetRow(footerBorder, 2);
        rootGrid.Children.Add(footerBorder);

        Content = rootGrid;
        Closed += (_, _) => CleanupCapture();
        ConfigureWindowSize();
    }

    private void ConfigureWindowSize()
    {
        try
        {
            var hWnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
            var winId = Win32Interop.GetWindowIdFromWindow(hWnd);
            var appWindow = AppWindow.GetFromWindowId(winId);
            Daily_WinUI.Services.SkinManager.ApplyWindowIcon(appWindow);

            var displayArea = DisplayArea.GetFromWindowId(winId, DisplayAreaFallback.Primary);
            var workArea = displayArea.WorkArea;
            double scale = GetDpiForWindow(hWnd) / 96.0;
            if (scale <= 0) scale = 1.0;

            int w = Math.Min((int)(840 * scale), (int)(workArea.Width * 0.92));
            int h = Math.Min((int)(860 * scale), (int)(workArea.Height * 0.92));
            int x = workArea.X + (workArea.Width - w) / 2;
            int y = workArea.Y + (workArea.Height - h) / 2;
            appWindow.MoveAndResize(new RectInt32(x, y, w, h));

            ApplyTitleBarTheme(hWnd, appWindow, _theme);
        }
        catch { }
    }

    public void ApplyTheme(ElementTheme theme)
    {
        _theme = theme == ElementTheme.Default ? ElementTheme.Dark : theme;
        _rootGrid.RequestedTheme = _theme;
        var divider = GetDividerBrush(_theme);
        _headerBorder.BorderBrush = divider;
        _footerBorder.BorderBrush = divider;

        try
        {
            var hWnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
            var winId = Win32Interop.GetWindowIdFromWindow(hWnd);
            var appWindow = AppWindow.GetFromWindowId(winId);
            ApplyTitleBarTheme(hWnd, appWindow, _theme);
        }
        catch { }
    }

    private static SolidColorBrush GetDividerBrush(ElementTheme theme)
    {
        return theme == ElementTheme.Light
            ? new SolidColorBrush(Color.FromArgb(28, 0, 0, 0))
            : new SolidColorBrush(Color.FromArgb(28, 255, 255, 255));
    }

    private static void ApplyTitleBarTheme(IntPtr hWnd, AppWindow appWindow, ElementTheme theme)
    {
        bool isDark = theme != ElementTheme.Light;
        int dark = isDark ? 1 : 0;
        DwmSetWindowAttribute(hWnd, 20, ref dark, sizeof(int));
        DwmSetWindowAttribute(hWnd, 19, ref dark, sizeof(int));

        if (!AppWindowTitleBar.IsCustomizationSupported()) return;

        var titleBar = appWindow.TitleBar;
        if (isDark)
        {
            var bg = Color.FromArgb(255, 24, 24, 28);
            var fg = Color.FromArgb(255, 245, 245, 247);
            var inactiveFg = Color.FromArgb(255, 160, 160, 168);
            var hoverBg = Color.FromArgb(255, 48, 48, 56);
            var pressedBg = Color.FromArgb(255, 64, 64, 74);

            titleBar.BackgroundColor = bg;
            titleBar.ForegroundColor = fg;
            titleBar.InactiveBackgroundColor = bg;
            titleBar.InactiveForegroundColor = inactiveFg;
            titleBar.ButtonBackgroundColor = bg;
            titleBar.ButtonForegroundColor = fg;
            titleBar.ButtonHoverBackgroundColor = hoverBg;
            titleBar.ButtonHoverForegroundColor = fg;
            titleBar.ButtonPressedBackgroundColor = pressedBg;
            titleBar.ButtonPressedForegroundColor = fg;
            titleBar.ButtonInactiveBackgroundColor = bg;
            titleBar.ButtonInactiveForegroundColor = inactiveFg;
        }
        else
        {
            var bg = Color.FromArgb(255, 243, 243, 243);
            var fg = Color.FromArgb(255, 26, 26, 26);
            var inactiveFg = Color.FromArgb(255, 120, 120, 128);
            var hoverBg = Color.FromArgb(255, 224, 224, 228);
            var pressedBg = Color.FromArgb(255, 206, 206, 212);

            titleBar.BackgroundColor = bg;
            titleBar.ForegroundColor = fg;
            titleBar.InactiveBackgroundColor = bg;
            titleBar.InactiveForegroundColor = inactiveFg;
            titleBar.ButtonBackgroundColor = bg;
            titleBar.ButtonForegroundColor = fg;
            titleBar.ButtonHoverBackgroundColor = hoverBg;
            titleBar.ButtonHoverForegroundColor = fg;
            titleBar.ButtonPressedBackgroundColor = pressedBg;
            titleBar.ButtonPressedForegroundColor = fg;
            titleBar.ButtonInactiveBackgroundColor = bg;
            titleBar.ButtonInactiveForegroundColor = inactiveFg;
        }
    }

    private void RebuildKindButtons()
    {
        _kindButtonsPanel.Children.Clear();
        foreach (var k in FeedbackCatalog.Kinds)
        {
            var isSel = _selectedKind == k.WireValue;
            var btn = new Button
            {
                Content = k.DisplayName,
                Background = new SolidColorBrush(isSel ? Color.FromArgb(90, 56, 189, 248) : Color.FromArgb(20, 255, 255, 255)),
                CornerRadius = new CornerRadius(14)
            };
            var wire = k.WireValue;
            btn.Click += (_, _) =>
            {
                _selectedKind = wire;
                RebuildKindButtons();
                UpdatePublicPromoVisibility();
            };
            _kindButtonsPanel.Children.Add(btn);
        }
    }

    private void UpdatePublicPromoVisibility()
    {
        _publicPromoCheck.Visibility = _selectedKind == "idea" ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdateSendButtonState()
    {
        _sendButton.IsEnabled = !string.IsNullOrWhiteSpace(_bodyBox.Text);
    }

    private async void DictateButton_Click(object sender, RoutedEventArgs e)
    {
        _errorBanner.Visibility = Visibility.Collapsed;
        if (_isRecording)
        {
            await StopVoiceOrAudioAsync();
            return;
        }

        _usedVoiceStt = true;
        _baseTextBeforeVoice = (_bodyBox.Text ?? "").Trim();
        _isRecordingAudio = _attachAudioCheck.IsChecked == true;
        _elapsedSec = 0;

        if (_isRecordingAudio)
        {
            await StartCompressedAudioAsync();
        }
        else
        {
            await StartSpeechDictationAsync();
        }
    }

    private async Task StartSpeechDictationAsync()
    {
        try
        {
            _speechRecognizer = new SpeechRecognizer();
            await _speechRecognizer.CompileConstraintsAsync();
            _speechRecognizer.ContinuousRecognitionSession.ResultGenerated += (_, args) =>
            {
                var text = args.Result?.Text?.Trim();
                if (!string.IsNullOrEmpty(text))
                {
                    DispatcherQueue.TryEnqueue(() =>
                    {
                        _bodyBox.Text = string.IsNullOrEmpty(_baseTextBeforeVoice)
                            ? text
                            : $"{_baseTextBeforeVoice} {text}";
                    });
                }
            };
            _speechRecognizer.HypothesisGenerated += (_, args) =>
            {
                var text = args.Hypothesis?.Text?.Trim();
                if (!string.IsNullOrEmpty(text))
                {
                    DispatcherQueue.TryEnqueue(() =>
                    {
                        _bodyBox.Text = string.IsNullOrEmpty(_baseTextBeforeVoice)
                            ? text
                            : $"{_baseTextBeforeVoice} {text}";
                    });
                }
            };

            _isRecording = true;
            _dictateButton.Content = "Stop Dictating";
            await _speechRecognizer.ContinuousRecognitionSession.StartAsync();
        }
        catch (Exception ex)
        {
            _isRecording = false;
            _dictateButton.Content = "Dictate / Voice";
            try { _speechRecognizer?.Dispose(); } catch { }
            _speechRecognizer = null;
            if (ex.HResult == unchecked((int)0x80045509))
            {
                ShowError("Enable Online Speech Recognition in Windows Settings -> Privacy & Security -> Speech, or check \"Attach original voice recording\".");
            }
            else
            {
                ShowError($"Speech dictation unavailable: {ex.Message}");
            }
        }
    }

    private async Task StartCompressedAudioAsync()
    {
        try
        {
            _mediaCapture = new MediaCapture();
            await _mediaCapture.InitializeAsync(new MediaCaptureInitializationSettings
            {
                StreamingCaptureMode = StreamingCaptureMode.Audio
            });
            var tempFolder = ApplicationData.Current.TemporaryFolder;
            _tempAudioFile = await tempFolder.CreateFileAsync($"daily_fb_{Guid.NewGuid():N}.m4a", CreationCollisionOption.ReplaceExisting);
            var profile = MediaEncodingProfile.CreateM4a(AudioEncodingQuality.Low);
            await _mediaCapture.StartRecordToStorageFileAsync(profile, _tempAudioFile);

            _isRecording = true;
            _recordTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            _recordTimer.Tick += async (_, _) =>
            {
                _elapsedSec += 0.25;
                _dictateButton.Content = $"Stop ({(int)_elapsedSec}s)";
                if (_elapsedSec >= 60)
                {
                    await StopVoiceOrAudioAsync();
                }
            };
            _recordTimer.Start();
        }
        catch (Exception ex)
        {
            _isRecording = false;
            _dictateButton.Content = "Dictate / Voice";
            ShowError($"Audio capture unavailable: {ex.Message}");
        }
    }

    private async Task StopVoiceOrAudioAsync()
    {
        _recordTimer?.Stop();
        _recordTimer = null;
        _isRecording = false;
        _dictateButton.Content = "Dictate / Voice";

        if (_isRecordingAudio)
        {
            try
            {
                if (_mediaCapture != null)
                {
                    await _mediaCapture.StopRecordAsync();
                    _mediaCapture.Dispose();
                    _mediaCapture = null;
                }
                if (_tempAudioFile != null)
                {
                    var bytes = File.ReadAllBytes(_tempAudioFile.Path);
                    if (bytes.Length > 0 && bytes.Length <= 524_288)
                    {
                        _recordedAudioBytes = bytes;
                        _recordedAudioDurationSec = Math.Clamp(_elapsedSec, 1.0, 60.0);
                        _audioPillText.Text = $"Audio {(int)_recordedAudioDurationSec}s ({bytes.Length / 1024} KB)";
                        _audioPillBorder.Visibility = Visibility.Visible;
                    }
                    else if (bytes.Length > 524_288)
                    {
                        ShowError("Audio exceeded 512 KB limit; please record a shorter clip.");
                    }
                }
            }
            catch { }
        }
        else
        {
            try
            {
                if (_speechRecognizer != null)
                {
                    await _speechRecognizer.ContinuousRecognitionSession.StopAsync();
                    _speechRecognizer.Dispose();
                    _speechRecognizer = null;
                }
            }
            catch { }
        }
    }

    private async void SnapBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_captureMainWindowAsync == null || _attachments.Count >= 3) return;
        var bytes = await _captureMainWindowAsync();
        if (bytes != null)
        {
            await AddImageBytesAsync(bytes, "screenshot");
            _suggestedSnapshotBytes = null;
            _suggestedSnapBanner.Visibility = Visibility.Collapsed;
        }
    }

    private async void PasteBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_attachments.Count >= 3) return;
        try
        {
            var dp = Clipboard.GetContent();
            if (dp.Contains(StandardDataFormats.Bitmap))
            {
                var streamRef = await dp.GetBitmapAsync();
                using var stream = await streamRef.OpenReadAsync();
                var bytes = new byte[stream.Size];
                await stream.ReadAsync(bytes.AsBuffer(), (uint)stream.Size, InputStreamOptions.None);
                await AddImageBytesAsync(bytes, "image");
                return;
            }
            if (dp.Contains(StandardDataFormats.StorageItems))
            {
                var items = await dp.GetStorageItemsAsync();
                if (items.FirstOrDefault() is StorageFile file)
                {
                    var bytes = File.ReadAllBytes(file.Path);
                    await AddImageBytesAsync(bytes, "image");
                    return;
                }
            }
            ShowError("No image found in clipboard.");
        }
        catch (Exception ex)
        {
            ShowError($"Clipboard error: {ex.Message}");
        }
    }

    private async void BrowseBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_attachments.Count >= 3) return;
        try
        {
            var picker = new FileOpenPicker();
            picker.FileTypeFilter.Add(".png");
            picker.FileTypeFilter.Add(".jpg");
            picker.FileTypeFilter.Add(".jpeg");
            picker.FileTypeFilter.Add(".webp");
            var hWnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
            WinRT.Interop.InitializeWithWindow.Initialize(picker, hWnd);
            var file = await picker.PickSingleFileAsync();
            if (file != null)
            {
                var bytes = File.ReadAllBytes(file.Path);
                await AddImageBytesAsync(bytes, "image");
            }
        }
        catch (Exception ex)
        {
            ShowError($"File open error: {ex.Message}");
        }
    }

    private async Task AddImageBytesAsync(byte[] rawBytes, string kind)
    {
        _errorBanner.Visibility = Visibility.Collapsed;
        var compressed = await FeedbackMediaProcessor.CompressImageAsync(rawBytes);
        if (compressed == null)
        {
            ShowError("Image could not be compressed under 512 KB.");
            return;
        }
        _attachments.Add(new FeedbackAttachmentDraft
        {
            Kind = kind,
            Bytes = compressed.Value.ImageBytes,
            ThumbnailBytes = compressed.Value.ThumbBytes,
            MimeType = "image/jpeg",
            Width = compressed.Value.Width,
            Height = compressed.Value.Height,
            IsRedacted = false
        });
        await RebuildThumbnailsAsync();
    }

    private async Task RebuildThumbnailsAsync()
    {
        _thumbnailsPanel.Children.Clear();
        _attachmentsTitle.Text = $"Screenshots ({_attachments.Count}/3 · click thumbnail to blur)";

        foreach (var att in _attachments.ToList())
        {
            var bmp = new BitmapImage();
            using (var ms = new InMemoryRandomAccessStream())
            {
                await ms.WriteAsync((att.ThumbnailBytes ?? att.Bytes).AsBuffer());
                ms.Seek(0);
                await bmp.SetSourceAsync(ms);
            }

            var card = new StackPanel { Spacing = 4, Width = 128 };
            var imgBtn = new Button
            {
                Padding = new Thickness(0),
                Content = new Image { Source = bmp, Width = 120, Height = 76, Stretch = Stretch.UniformToFill }
            };
            imgBtn.Click += async (_, _) => await OpenRedactionDialogAsync(att);

            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            row.Children.Add(new TextBlock
            {
                Text = att.IsRedacted ? $"Redacted {att.Bytes.Length / 1024}KB" : $"Blur · {att.Bytes.Length / 1024}KB",
                FontSize = 10.5,
                VerticalAlignment = VerticalAlignment.Center
            });
            var delBtn = new Button { Content = "×", Padding = new Thickness(6, 1, 6, 1) };
            delBtn.Click += async (_, _) =>
            {
                _attachments.Remove(att);
                await RebuildThumbnailsAsync();
            };
            row.Children.Add(delBtn);

            card.Children.Add(imgBtn);
            card.Children.Add(row);
            _thumbnailsPanel.Children.Add(card);
        }
    }

    private async Task OpenRedactionDialogAsync(FeedbackAttachmentDraft att)
    {
        var bmp = new BitmapImage();
        using (var ms = new InMemoryRandomAccessStream())
        {
            await ms.WriteAsync(att.Bytes.AsBuffer());
            ms.Seek(0);
            await bmp.SetSourceAsync(ms);
        }

        var rects = new List<Rect>();
        var canvas = new Canvas { Width = 460, Height = 300, Background = new SolidColorBrush(Colors.Black) };
        var img = new Image { Source = bmp, Width = 460, Height = 300, Stretch = Stretch.Fill };
        canvas.Children.Add(img);

        Point? startPt = null;
        Rectangle? previewRect = null;

        canvas.PointerPressed += (_, args) =>
        {
            startPt = args.GetCurrentPoint(canvas).Position;
            previewRect = new Rectangle
            {
                Fill = new SolidColorBrush(Color.FromArgb(210, 18, 23, 33)),
                Stroke = new SolidColorBrush(Color.FromArgb(255, 56, 189, 248)),
                StrokeThickness = 1.5
            };
            canvas.Children.Add(previewRect);
        };
        canvas.PointerMoved += (_, args) =>
        {
            if (startPt == null || previewRect == null) return;
            var cur = args.GetCurrentPoint(canvas).Position;
            var x = Math.Min(startPt.Value.X, cur.X);
            var y = Math.Min(startPt.Value.Y, cur.Y);
            var w = Math.Abs(cur.X - startPt.Value.X);
            var h = Math.Abs(cur.Y - startPt.Value.Y);
            Canvas.SetLeft(previewRect, x);
            Canvas.SetTop(previewRect, y);
            previewRect.Width = w;
            previewRect.Height = h;
        };
        canvas.PointerReleased += (_, args) =>
        {
            if (startPt == null) return;
            var cur = args.GetCurrentPoint(canvas).Position;
            var x = Math.Clamp(Math.Min(startPt.Value.X, cur.X) / canvas.Width, 0, 1);
            var y = Math.Clamp(Math.Min(startPt.Value.Y, cur.Y) / canvas.Height, 0, 1);
            var w = Math.Clamp(Math.Abs(cur.X - startPt.Value.X) / canvas.Width, 0, 1 - x);
            var h = Math.Clamp(Math.Abs(cur.Y - startPt.Value.Y) / canvas.Height, 0, 1 - y);
            if (w > 0.01 && h > 0.01) rects.Add(new Rect(x, y, w, h));
            startPt = null;
            previewRect = null;
        };

        var dlg = new ContentDialog
        {
            Title = "Drag rectangles to blur sensitive info locally",
            Content = canvas,
            PrimaryButtonText = "Apply Redaction",
            CloseButtonText = "Cancel",
            XamlRoot = Content.XamlRoot
        };
        if (await dlg.ShowAsync() == ContentDialogResult.Primary && rects.Count > 0)
        {
            var redacted = await FeedbackMediaProcessor.ApplyRedactionRectsAsync(att.Bytes, rects);
            if (redacted != null)
            {
                var compressed = await FeedbackMediaProcessor.CompressImageAsync(redacted);
                if (compressed != null)
                {
                    att.Bytes = compressed.Value.ImageBytes;
                    att.ThumbnailBytes = compressed.Value.ThumbBytes;
                    att.Width = compressed.Value.Width;
                    att.Height = compressed.Value.Height;
                    att.IsRedacted = true;
                    await RebuildThumbnailsAsync();
                }
            }
        }
    }

    private async void PreviewJsonBtn_Click(object sender, RoutedEventArgs e)
    {
        var mod = _moduleCombo.SelectedValue as string ?? "dashboard";
        var json = FeedbackDiagnosticsBuffer.Shared.BuildPrettyPreviewJson(
            mod,
            _basicContextCheck.IsChecked == true,
            _diagnosticsCheck.IsChecked == true);

        var dlg = new ContentDialog
        {
            Title = "Exact Telemetry Payload Preview",
            Content = new ScrollViewer
            {
                MaxHeight = 380,
                Content = new TextBlock
                {
                    Text = json,
                    FontFamily = new FontFamily("Consolas"),
                    FontSize = 11.5,
                    IsTextSelectionEnabled = true,
                    TextWrapping = TextWrapping.Wrap
                }
            },
            CloseButtonText = "Close",
            XamlRoot = Content.XamlRoot
        };
        await dlg.ShowAsync();
    }

    private async void SendButton_Click(object sender, RoutedEventArgs e)
    {
        if (_isRecording) await StopVoiceOrAudioAsync();
        _sendButton.IsEnabled = false;
        _errorBanner.Visibility = Visibility.Collapsed;

        try
        {
            var allAtts = new List<FeedbackAttachmentDraft>(_attachments);
            var hasAudio = _recordedAudioBytes != null;
            if (_recordedAudioBytes != null)
            {
                allAtts.Add(new FeedbackAttachmentDraft
                {
                    Kind = "audio",
                    Bytes = _recordedAudioBytes,
                    MimeType = "audio/mp4",
                    DurationSec = _recordedAudioDurationSec ?? 1.0
                });
            }

            var draft = new FeedbackSubmissionDraft
            {
                Kind = _selectedKind,
                Module = _moduleCombo.SelectedValue as string ?? "dashboard",
                Title = _titleBox.Text,
                Body = _bodyBox.Text,
                InputMethod = hasAudio ? "voice_hybrid" : (_usedVoiceStt ? "voice_stt" : "text"),
                IsAnonymous = _anonymousSwitch.IsOn,
                AllowFollowup = !_anonymousSwitch.IsOn,
                AllowPublicPromotion = _selectedKind == "idea" && _publicPromoCheck.IsChecked == true,
                AiConsent = _aiConsentCheck.IsChecked == true,
                IncludeBasicContext = _basicContextCheck.IsChecked == true,
                IncludeDiagnostics = _diagnosticsCheck.IsChecked == true,
                Attachments = allAtts
            };

            var res = await FeedbackService.Shared.SubmitFeedbackAsync(draft);
            _formScroll.Visibility = Visibility.Collapsed;
            _sendButton.Visibility = Visibility.Collapsed;
            _successTitleText.Text = $"Feedback Received: {res.Title}";
            _successSummaryText.Text = string.IsNullOrWhiteSpace(res.AiSummary)
                ? "Your feedback has been routed to the DayOne Feedback Hub."
                : res.AiSummary;
            _successPanel.Visibility = Visibility.Visible;
        }
        catch (Exception ex)
        {
            ShowError(ex.Message);
            UpdateSendButtonState();
        }
    }

    private void ShowError(string msg)
    {
        _errorText.Text = msg;
        _errorBanner.Visibility = Visibility.Visible;
    }

    private void CleanupCapture()
    {
        _recordTimer?.Stop();
        try { _speechRecognizer?.Dispose(); } catch { }
        try { _mediaCapture?.Dispose(); } catch { }
    }
}
