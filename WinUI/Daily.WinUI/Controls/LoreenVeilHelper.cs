using System;
using System.IO;
using System.Numerics;
using System.Text.Json;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.UI;
using Windows.UI.Text;

namespace Daily_WinUI.Controls;

public static class LoreenVeilHelper
{
    public static readonly FontFamily DefaultLoreenFont = new("ms-appx:///Assets/Fonts/Loreen-Regular.ttf#Loreen");
    public static readonly FontFamily LatinFont = new("Segoe UI Variable Text");

    private static readonly object _fontLock = new();
    private static FontFamily? _explicitOverrideFont;
    private static bool _hasExplicitOverride;
    private static DateTime _cachedConfigWriteUtc = DateTime.MinValue;
    private static FontFamily _cachedDiskFont = DefaultLoreenFont;

    public static event Action? ActiveFontChanged;

    public static void SetActiveLoreenFont(FontFamily? customFont)
    {
        lock (_fontLock)
        {
            _explicitOverrideFont = customFont;
            _hasExplicitOverride = true;
        }
        ActiveFontChanged?.Invoke();
    }

    public static FontFamily LoreenFont
    {
        get
        {
            lock (_fontLock)
            {
                if (_hasExplicitOverride)
                {
                    return _explicitOverrideFont ?? DefaultLoreenFont;
                }
            }
            return ResolveCustomFontFromDisk();
        }
    }

    private static FontFamily ResolveCustomFontFromDisk()
    {
        try
        {
            string baseDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Daily.WinUI");
            string configPath = Path.Combine(baseDir, "loreen_custom_script.json");
            if (!File.Exists(configPath)) return DefaultLoreenFont;

            DateTime writeUtc = File.GetLastWriteTimeUtc(configPath);
            lock (_fontLock)
            {
                if (writeUtc == _cachedConfigWriteUtc)
                {
                    return _cachedDiskFont;
                }
            }

            using var doc = JsonDocument.Parse(File.ReadAllText(configPath));
            var root = doc.RootElement;
            bool isActive = (root.TryGetProperty("IsActive", out var activeEl) && activeEl.ValueKind == JsonValueKind.True)
                || (root.TryGetProperty("isActive", out var activeElLower) && activeElLower.ValueKind == JsonValueKind.True);
            int version = 1;
            if (root.TryGetProperty("Version", out var verEl) && verEl.TryGetInt32(out int v1)) version = v1;
            else if (root.TryGetProperty("version", out var verElLower) && verElLower.TryGetInt32(out int v2)) version = v2;

            FontFamily resolved = DefaultLoreenFont;
            if (isActive)
            {
                string ttfPath = Path.Combine(baseDir, "LoreenFonts", $"LoreenCustom-v{version}.ttf");
                if (File.Exists(ttfPath) && new FileInfo(ttfPath).Length > 1024)
                {
                    resolved = new FontFamily($"{ttfPath}#LoreenCustom-v{version}");
                }
            }

            lock (_fontLock)
            {
                _cachedConfigWriteUtc = writeUtc;
                _cachedDiskFont = resolved;
                return resolved;
            }
        }
        catch
        {
            return DefaultLoreenFont;
        }
    }

    public static void ApplyVeil(TextBlock textBlock, bool isVeiled, FontFamily? latinFallback = null)
    {
        textBlock.FontFamily = isVeiled ? LoreenFont : (latinFallback ?? LatinFont);
        textBlock.CharacterSpacing = isVeiled ? 60 : 0;
    }

    public static void ApplyVeil(TextBox textBox, bool isVeiled, FontFamily? latinFallback = null)
    {
        textBox.FontFamily = isVeiled ? LoreenFont : (latinFallback ?? LatinFont);
    }
}

/// <summary>
/// Reusable TextBlock wrapper that performs a DWM GPU-composited 340ms Optical Prism Sweep
/// via Windows.UI.Composition animations on Loreen &lt;-&gt; Latin transitions, with zero
/// per-frame XAML churn and zero overlay overhead at rest.
/// </summary>
public sealed class LoreenVeilTextBlock : Grid
{
    private readonly TextBlock _textBlock;
    private readonly TextBlock _outgoingTextBlock;
    private readonly Border _sweepBeam;
    private bool _isVeiled;
    private bool _hasRenderedOnce;
    private bool _isAnimating;
    private int _animGen;
    private FontFamily _latinFont = LoreenVeilHelper.LatinFont;

    public LoreenVeilTextBlock()
    {
        _textBlock = new TextBlock
        {
            FontFamily = _latinFont,
            VerticalAlignment = VerticalAlignment.Center
        };
        _outgoingTextBlock = new TextBlock
        {
            FontFamily = _latinFont,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false,
            Visibility = Visibility.Collapsed
        };
        _sweepBeam = new Border
        {
            Width = 56,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Stretch,
            IsHitTestVisible = false,
            Visibility = Visibility.Collapsed
        };

        Children.Add(_textBlock);
        Children.Add(_outgoingTextBlock);
        Children.Add(_sweepBeam);

        SizeChanged += (_, e) =>
        {
            if (_isAnimating)
            {
                ApplyGridClip(e.NewSize);
            }
        };
        Loaded += LoreenVeilTextBlock_Loaded;
        Unloaded += LoreenVeilTextBlock_Unloaded;
    }

    private void LoreenVeilTextBlock_Loaded(object sender, RoutedEventArgs e)
    {
        LoreenVeilHelper.ActiveFontChanged -= OnCustomScriptChanged;
        LoreenVeilHelper.ActiveFontChanged += OnCustomScriptChanged;
        if (_hasRenderedOnce && _isVeiled)
        {
            LoreenVeilHelper.ApplyVeil(_textBlock, true, _latinFont);
        }
    }

    private void LoreenVeilTextBlock_Unloaded(object sender, RoutedEventArgs e)
    {
        LoreenVeilHelper.ActiveFontChanged -= OnCustomScriptChanged;
        _animGen++;
        ResetAnimationVisuals();
    }

    private void OnCustomScriptChanged()
    {
        DispatcherQueue?.TryEnqueue(() =>
        {
            if (_isVeiled)
            {
                LoreenVeilHelper.ApplyVeil(_textBlock, true, _latinFont);
            }
        });
    }

    public string Text
    {
        get => _textBlock.Text;
        set => _textBlock.Text = value ?? string.Empty;
    }

    public bool IsVeiled
    {
        get => _isVeiled;
        set => SetVeiled(value, animate: true);
    }

    public void SetVeiled(bool value, bool animate)
    {
        if (_hasRenderedOnce && _isVeiled == value) return;
        bool wasFirst = !_hasRenderedOnce;
        _hasRenderedOnce = true;
        bool oldVeiled = _isVeiled;
        _isVeiled = value;

        if (!animate || wasFirst)
        {
            _animGen++;
            ResetAnimationVisuals();
            LoreenVeilHelper.ApplyVeil(_textBlock, value, _latinFont);
            return;
        }

        StartOpticalSweep(oldVeiled: oldVeiled, newVeiled: value);
    }

    public FontFamily LatinFontFamily
    {
        get => _latinFont;
        set
        {
            _latinFont = value ?? LoreenVeilHelper.LatinFont;
            if (!_isVeiled) _textBlock.FontFamily = _latinFont;
        }
    }

    public double FontSize
    {
        get => _textBlock.FontSize;
        set => _textBlock.FontSize = value;
    }

    public FontWeight FontWeight
    {
        get => _textBlock.FontWeight;
        set => _textBlock.FontWeight = value;
    }

    public Brush Foreground
    {
        get => _textBlock.Foreground;
        set => _textBlock.Foreground = value;
    }

    public TextWrapping TextWrapping
    {
        get => _textBlock.TextWrapping;
        set => _textBlock.TextWrapping = value;
    }

    public TextTrimming TextTrimming
    {
        get => _textBlock.TextTrimming;
        set => _textBlock.TextTrimming = value;
    }

    public int MaxLines
    {
        get => _textBlock.MaxLines;
        set => _textBlock.MaxLines = value;
    }

    public TextDecorations TextDecorations
    {
        get => _textBlock.TextDecorations;
        set => _textBlock.TextDecorations = value;
    }

    private void StartOpticalSweep(bool oldVeiled, bool newVeiled)
    {
        int gen = ++_animGen;
        _isAnimating = true;

        _outgoingTextBlock.Text = _textBlock.Text;
        _outgoingTextBlock.FontSize = _textBlock.FontSize;
        _outgoingTextBlock.FontWeight = _textBlock.FontWeight;
        _outgoingTextBlock.Foreground = _textBlock.Foreground;
        _outgoingTextBlock.TextWrapping = _textBlock.TextWrapping;
        _outgoingTextBlock.TextTrimming = _textBlock.TextTrimming;
        _outgoingTextBlock.MaxLines = _textBlock.MaxLines;
        _outgoingTextBlock.TextDecorations = _textBlock.TextDecorations;

        LoreenVeilHelper.ApplyVeil(_outgoingTextBlock, oldVeiled, _latinFont);
        LoreenVeilHelper.ApplyVeil(_textBlock, newVeiled, _latinFont);

        var accent = newVeiled
            ? Color.FromArgb(0xFF, 0xB8, 0x85, 0xFF)
            : Color.FromArgb(0xFF, 0x38, 0xE8, 0xFF);
        var beamBrush = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0.5),
            EndPoint = new Point(1, 0.5)
        };
        beamBrush.GradientStops.Add(new GradientStop { Color = Color.FromArgb(0x00, accent.R, accent.G, accent.B), Offset = 0.0 });
        beamBrush.GradientStops.Add(new GradientStop { Color = Color.FromArgb(0x66, accent.R, accent.G, accent.B), Offset = 0.30 });
        beamBrush.GradientStops.Add(new GradientStop { Color = Color.FromArgb(0xB8, 0xFF, 0xFF, 0xFF), Offset = 0.55 });
        beamBrush.GradientStops.Add(new GradientStop { Color = Color.FromArgb(0x44, accent.R, accent.G, accent.B), Offset = 0.78 });
        beamBrush.GradientStops.Add(new GradientStop { Color = Color.FromArgb(0x00, accent.R, accent.G, accent.B), Offset = 1.0 });
        _sweepBeam.Background = beamBrush;

        _outgoingTextBlock.Visibility = Visibility.Visible;
        _sweepBeam.Visibility = Visibility.Visible;

        double wRaw = ActualWidth > 4 ? ActualWidth : (_textBlock.ActualWidth > 4 ? _textBlock.ActualWidth : 180.0);
        double hRaw = ActualHeight > 4 ? ActualHeight : (_textBlock.ActualHeight > 4 ? _textBlock.ActualHeight : 28.0);
        ApplyGridClip(new Size(wRaw, hRaw));

        float w = (float)wRaw;
        var incomingVisual = ElementCompositionPreview.GetElementVisual(_textBlock);
        var outgoingVisual = ElementCompositionPreview.GetElementVisual(_outgoingTextBlock);
        var beamVisual = ElementCompositionPreview.GetElementVisual(_sweepBeam);
        var compositor = incomingVisual.Compositor;

        var ease = compositor.CreateCubicBezierEasingFunction(new Vector2(0.22f, 0.85f), new Vector2(0.32f, 1.0f));
        var duration = TimeSpan.FromMilliseconds(340);

        var batch = compositor.CreateScopedBatch(CompositionBatchTypes.Animation);

        var incomingClip = compositor.CreateInsetClip(0f, 0f, w, 0f);
        incomingVisual.Clip = incomingClip;
        var incomingRightAnim = compositor.CreateScalarKeyFrameAnimation();
        incomingRightAnim.Duration = duration;
        incomingRightAnim.InsertKeyFrame(0.0f, w);
        incomingRightAnim.InsertKeyFrame(1.0f, 0f, ease);
        incomingClip.StartAnimation(nameof(InsetClip.RightInset), incomingRightAnim);

        var outgoingClip = compositor.CreateInsetClip(0f, 0f, 0f, 0f);
        outgoingVisual.Clip = outgoingClip;
        var outgoingLeftAnim = compositor.CreateScalarKeyFrameAnimation();
        outgoingLeftAnim.Duration = duration;
        outgoingLeftAnim.InsertKeyFrame(0.0f, 0f);
        outgoingLeftAnim.InsertKeyFrame(1.0f, w, ease);
        outgoingClip.StartAnimation(nameof(InsetClip.LeftInset), outgoingLeftAnim);

        outgoingVisual.Opacity = 1f;
        var outgoingFadeAnim = compositor.CreateScalarKeyFrameAnimation();
        outgoingFadeAnim.Duration = duration;
        outgoingFadeAnim.InsertKeyFrame(0.0f, 1f);
        outgoingFadeAnim.InsertKeyFrame(0.5f, 0.9f);
        outgoingFadeAnim.InsertKeyFrame(1.0f, 0f, ease);
        outgoingVisual.StartAnimation(nameof(Visual.Opacity), outgoingFadeAnim);

        beamVisual.Offset = new Vector3(-56f, 0f, 0f);
        var beamOffsetAnim = compositor.CreateScalarKeyFrameAnimation();
        beamOffsetAnim.Duration = duration;
        beamOffsetAnim.InsertKeyFrame(0.0f, -56f);
        beamOffsetAnim.InsertKeyFrame(1.0f, w + 8f, ease);
        beamVisual.StartAnimation("Offset.X", beamOffsetAnim);

        beamVisual.Opacity = 0f;
        var beamOpacityAnim = compositor.CreateScalarKeyFrameAnimation();
        beamOpacityAnim.Duration = duration;
        beamOpacityAnim.InsertKeyFrame(0.0f, 0f);
        beamOpacityAnim.InsertKeyFrame(0.45f, 0.9f);
        beamOpacityAnim.InsertKeyFrame(1.0f, 0f, ease);
        beamVisual.StartAnimation(nameof(Visual.Opacity), beamOpacityAnim);

        batch.End();
        batch.Completed += (_, __) =>
        {
            DispatcherQueue?.TryEnqueue(() =>
            {
                if (_animGen != gen) return;
                ResetAnimationVisuals();
            });
        };
    }

    private void ApplyGridClip(Size size)
    {
        Clip = new RectangleGeometry
        {
            Rect = new Rect(0, 0, Math.Max(0, size.Width), Math.Max(0, size.Height))
        };
    }

    private void ResetAnimationVisuals()
    {
        _isAnimating = false;
        Clip = null;
        _outgoingTextBlock.Visibility = Visibility.Collapsed;
        _sweepBeam.Visibility = Visibility.Collapsed;

        var incomingVisual = ElementCompositionPreview.GetElementVisual(_textBlock);
        incomingVisual.Clip = null;
        incomingVisual.Opacity = 1f;

        var outgoingVisual = ElementCompositionPreview.GetElementVisual(_outgoingTextBlock);
        outgoingVisual.Clip = null;
        outgoingVisual.Opacity = 1f;

        var beamVisual = ElementCompositionPreview.GetElementVisual(_sweepBeam);
        beamVisual.Opacity = 0f;
    }
}
