using Daily.Models;
using Daily_WinUI.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Windows.Foundation;
using Windows.Graphics.Imaging;
using Windows.Storage;
using Windows.Storage.Pickers;
using Windows.Storage.Streams;
using Windows.System;
using Windows.UI;
using WinRT.Interop;

namespace Daily_WinUI.Views;

public sealed partial class PrismPhotoViewerControl : UserControl
{
    private enum PhotoSourceMode { Vault, LocalFolder }
    private enum PhotoViewMode { Thumbnails, List, Details }

    private sealed class PhotoEntry
    {
        public string Id { get; init; } = string.Empty;
        public string Title { get; init; } = string.Empty;
        public string SourceLabel { get; init; } = string.Empty;
        public DateTime ModifiedAt { get; init; }
        public long? SizeBytes { get; init; }
        public int? Width { get; init; }
        public int? Height { get; init; }
        public string? LocalPath { get; init; }
        public StorageFile? LocalFile { get; init; }
        public string? RemoteUrl { get; init; }
        public PrismClip? VaultClip { get; init; }

        public string DimensionsText => (Width > 0 && Height > 0) ? $"{Width} × {Height}" : "—";
        public string SizeText => SizeBytes.HasValue ? FormatBytes(SizeBytes.Value) : "—";
    }

    private static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".webp", ".gif", ".heic", ".heif", ".bmp", ".tiff", ".tif", ".avif"
    };

    private static readonly HttpClient SharedHttp = CreateHttpClient();

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 DailyPrism/1.0");
        return client;
    }

    private readonly IPrismService _prismService;
    private readonly System.Threading.SemaphoreSlim _thumbLoadSemaphore = new(4, 4);
    private readonly Dictionary<string, ImageSource> _thumbCache = new(StringComparer.Ordinal);
    private readonly Queue<string> _thumbOrder = new();
    private const int MaxThumbCacheCount = 80;

    private PhotoSourceMode _sourceMode = PhotoSourceMode.Vault;
    private PhotoViewMode _viewMode = PhotoViewMode.Thumbnails;
    private string _vaultFolderScope = "all";
    private string _sortTag = "newest";
    private StorageFolder? _localFolder;
    private List<PhotoEntry> _localEntries = new();
    private List<PhotoEntry> _displayedEntries = new();

    private int _lightboxIndex = -1;
    private string? _lightboxItemId;
    private bool _isSingleImageEditorMode;
    private string _singleImageTitle = "Image Editor";
    private FileSystemWatcher? _localFolderWatcher;
    private Microsoft.UI.Dispatching.DispatcherQueueTimer? _watcherDebounceTimer;
    private byte[]? _originalBytes;
    private byte[]? _workingBytes;
    private double _zoomFactor = 1.0;
    private double _panX = 0;
    private double _panY = 0;
    private uint _imagePixelWidth = 0;
    private uint _imagePixelHeight = 0;
    private bool _isCropMode;
    private Point? _cropStart;
    private Point? _cropEnd;
    private bool _showInfoBar = true;
    private bool _isInitializing = true;
    private bool _isCompactBrowseToolbar = false;

    public bool IsStandaloneWindow { get; set; }
    public event EventHandler? PopOutRequested;

    public PrismPhotoViewerControl()
    {
        InitializeComponent();
        _prismService = App.Current.Services.GetRequiredService<IPrismService>();
        SortCombo.SelectedIndex = 0;
        Loaded += PrismPhotoViewerControl_Loaded;
        Unloaded += PrismPhotoViewerControl_Unloaded;
    }

    private void PrismPhotoViewerControl_Loaded(object sender, RoutedEventArgs e)
    {
        PopOutWindowBtn.Visibility = IsStandaloneWindow ? Visibility.Collapsed : Visibility.Visible;
        _prismService.DataChanged += OnPrismDataChanged;
        _isInitializing = false;
        if (_isSingleImageEditorMode) return;
        RebuildVaultFolderOptions();
        UpdateSourceAndModeButtons();
        RefreshDisplayedPhotos();
    }

    private void PrismPhotoViewerControl_Unloaded(object sender, RoutedEventArgs e)
    {
        _prismService.DataChanged -= OnPrismDataChanged;
        StopLocalFolderWatcher();
        ClearThumbCache();
        _originalBytes = null;
        _workingBytes = null;
    }

    private void BrowseToolbar_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        bool wantCompact = e.NewSize.Width > 0 && e.NewSize.Width < 820;
        if (wantCompact == _isCompactBrowseToolbar) return;
        _isCompactBrowseToolbar = wantCompact;

        if (SearchSortPanel.Parent is Panel prevParent)
        {
            prevParent.Children.Remove(SearchSortPanel);
        }

        if (wantCompact)
        {
            Row0SearchSlot.Visibility = Visibility.Collapsed;
            Row1SearchSlot.Visibility = Visibility.Visible;
            SearchSortPanel.HorizontalAlignment = HorizontalAlignment.Stretch;
            SearchFilterBox.HorizontalAlignment = HorizontalAlignment.Stretch;
            Row1SearchSlot.Children.Add(SearchSortPanel);
        }
        else
        {
            Row1SearchSlot.Visibility = Visibility.Collapsed;
            Row0SearchSlot.Visibility = Visibility.Visible;
            SearchSortPanel.HorizontalAlignment = HorizontalAlignment.Right;
            SearchFilterBox.Width = 170;
            Row0SearchSlot.Children.Add(SearchSortPanel);
        }
    }

    private void StartLocalFolderWatcher(string folderPath)
    {
        StopLocalFolderWatcher();
        try
        {
            _watcherDebounceTimer ??= DispatcherQueue?.CreateTimer();
            if (_watcherDebounceTimer != null)
            {
                _watcherDebounceTimer.Interval = TimeSpan.FromMilliseconds(350);
                _watcherDebounceTimer.IsRepeating = false;
                _watcherDebounceTimer.Tick -= OnWatcherDebounceTick;
                _watcherDebounceTimer.Tick += OnWatcherDebounceTick;
            }
            var watcher = new FileSystemWatcher(folderPath)
            {
                IncludeSubdirectories = false,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size,
                EnableRaisingEvents = true
            };
            FileSystemEventHandler handler = (_, _) =>
            {
                DispatcherQueue?.TryEnqueue(() =>
                {
                    if (_watcherDebounceTimer != null)
                    {
                        _watcherDebounceTimer.Stop();
                        _watcherDebounceTimer.Start();
                    }
                });
            };
            RenamedEventHandler renHandler = (_, _) => handler(this, new FileSystemEventArgs(WatcherChangeTypes.Renamed, folderPath, string.Empty));
            watcher.Created += handler;
            watcher.Deleted += handler;
            watcher.Changed += handler;
            watcher.Renamed += renHandler;
            _localFolderWatcher = watcher;
        }
        catch { }
    }

    private void StopLocalFolderWatcher()
    {
        try
        {
            if (_watcherDebounceTimer != null)
            {
                _watcherDebounceTimer.Stop();
                _watcherDebounceTimer.Tick -= OnWatcherDebounceTick;
                _watcherDebounceTimer = null;
            }
            if (_localFolderWatcher != null)
            {
                _localFolderWatcher.EnableRaisingEvents = false;
                _localFolderWatcher.Dispose();
                _localFolderWatcher = null;
            }
        }
        catch { }
    }

    private async void OnWatcherDebounceTick(Microsoft.UI.Dispatching.DispatcherQueueTimer sender, object args)
    {
        if (_localFolder != null && _sourceMode == PhotoSourceMode.LocalFolder)
        {
            await RescanCurrentLocalFolderAsync(preserveCache: true);
        }
    }

    public async Task OpenSingleImageAsync(PrismSinglePhotoEditRequest req)
    {
        _isSingleImageEditorMode = true;
        _singleImageTitle = string.IsNullOrWhiteSpace(req.Title) ? "Image Editor" : req.Title;
        _lightboxItemId = "__single__";
        _lightboxIndex = 0;

        BrowseRootGrid.Visibility = Visibility.Collapsed;
        LightboxRootGrid.Visibility = Visibility.Visible;
        BackToGridBtn.Visibility = Visibility.Collapsed;
        LightboxCounterText.Visibility = Visibility.Collapsed;
        PrevPhotoBtn.Visibility = Visibility.Collapsed;
        NextPhotoBtn.Visibility = Visibility.Collapsed;

        _originalBytes = null;
        _workingBytes = null;
        _imagePixelWidth = 0;
        _imagePixelHeight = 0;
        _zoomFactor = 1.0;
        _panX = 0;
        _panY = 0;
        ResetCropState();
        UpdateStageLayoutAndTransform();
        InfoTitleText.Text = _singleImageTitle;
        InfoDateText.Text = string.Empty;
        InfoSourceText.Text = "Ephemeral Image Editor";
        InfoStatusText.Text = string.Empty;
        LightboxInfoBar.Visibility = _showInfoBar ? Visibility.Visible : Visibility.Collapsed;
        LightboxLoadingRing.Visibility = Visibility.Visible;
        LightboxLoadingRing.IsActive = true;

        byte[]? bytes = req.Bytes;
        if ((bytes == null || bytes.Length == 0) && !string.IsNullOrWhiteSpace(req.LocalPath) && File.Exists(req.LocalPath))
        {
            try { bytes = await File.ReadAllBytesAsync(req.LocalPath); } catch { }
        }
        if ((bytes == null || bytes.Length == 0) && !string.IsNullOrWhiteSpace(req.RemoteUrl))
        {
            try { bytes = await SharedHttp.GetByteArrayAsync(req.RemoteUrl); } catch { }
        }

        LightboxLoadingRing.IsActive = false;
        LightboxLoadingRing.Visibility = Visibility.Collapsed;

        if (bytes is { Length: > 0 })
        {
            _originalBytes = bytes;
            _workingBytes = bytes;
            InfoSizeText.Text = FormatBytes(bytes.Length);
            await DisplayBytesAsync(bytes);
        }
        else
        {
            InfoStatusText.Text = "Unable to load image";
        }
        Focus(FocusState.Programmatic);
    }

    private void OnPrismDataChanged(object? sender, EventArgs e)
    {
        DispatcherQueue?.TryEnqueue(() =>
        {
            if (_sourceMode == PhotoSourceMode.Vault)
            {
                RebuildVaultFolderOptions();
                RefreshDisplayedPhotos();
            }
        });
    }

    private IntPtr ResolveHostWindowHandle()
    {
        if (this.XamlRoot?.ContentIslandEnvironment?.AppWindowId is Microsoft.UI.WindowId winId && winId.Value != 0)
        {
            return Microsoft.UI.Win32Interop.GetWindowFromWindowId(winId);
        }
        if (App.Current?.MainWindow != null)
        {
            return WindowNative.GetWindowHandle(App.Current.MainWindow);
        }
        return IntPtr.Zero;
    }

    private void RebuildVaultFolderOptions()
    {
        bool prevInit = _isInitializing;
        _isInitializing = true;
        VaultFolderCombo.Items.Clear();
        VaultFolderCombo.Items.Add(new ComboBoxItem { Content = "All Photos", Tag = "all" });
        VaultFolderCombo.Items.Add(new ComboBoxItem { Content = "Unfiled", Tag = "unfiled" });
        foreach (var f in _prismService.Folders)
        {
            VaultFolderCombo.Items.Add(new ComboBoxItem { Content = f.Name, Tag = f.Id });
        }

        int targetIdx = 0;
        for (int i = 0; i < VaultFolderCombo.Items.Count; i++)
        {
            if (VaultFolderCombo.Items[i] is ComboBoxItem cbi &&
                string.Equals(cbi.Tag as string, _vaultFolderScope, StringComparison.OrdinalIgnoreCase))
            {
                targetIdx = i;
                break;
            }
        }
        VaultFolderCombo.SelectedIndex = targetIdx;
        _isInitializing = prevInit;
    }

    private void UpdateSourceAndModeButtons()
    {
        var activeBg = new SolidColorBrush(Color.FromArgb(255, 0, 229, 255));
        var activeFg = new SolidColorBrush(Colors.Black);
        var idleBg = new SolidColorBrush(Color.FromArgb(26, 255, 255, 255));
        var idleFg = new SolidColorBrush(Colors.White);

        SourceVaultBtn.Background = _sourceMode == PhotoSourceMode.Vault ? activeBg : idleBg;
        SourceVaultBtn.Foreground = _sourceMode == PhotoSourceMode.Vault ? activeFg : idleFg;
        SourceLocalBtn.Background = _sourceMode == PhotoSourceMode.LocalFolder ? activeBg : idleBg;
        SourceLocalBtn.Foreground = _sourceMode == PhotoSourceMode.LocalFolder ? activeFg : idleFg;

        VaultFolderCombo.Visibility = _sourceMode == PhotoSourceMode.Vault ? Visibility.Visible : Visibility.Collapsed;
        ChooseLocalFolderBtn.Visibility = _sourceMode == PhotoSourceMode.LocalFolder ? Visibility.Visible : Visibility.Collapsed;

        ViewGridBtn.Background = _viewMode == PhotoViewMode.Thumbnails ? activeBg : idleBg;
        ViewGridBtn.Foreground = _viewMode == PhotoViewMode.Thumbnails ? activeFg : idleFg;
        ViewListBtn.Background = _viewMode == PhotoViewMode.List ? activeBg : idleBg;
        ViewListBtn.Foreground = _viewMode == PhotoViewMode.List ? activeFg : idleFg;
        ViewDetailsBtn.Background = _viewMode == PhotoViewMode.Details ? activeBg : idleBg;
        ViewDetailsBtn.Foreground = _viewMode == PhotoViewMode.Details ? activeFg : idleFg;
    }

    private List<PhotoEntry> BuildVaultEntries()
    {
        var folderMap = _prismService.Folders.ToDictionary(f => f.Id, f => f.Name, StringComparer.OrdinalIgnoreCase);
        var list = new List<PhotoEntry>();
        foreach (var clip in _prismService.Clips)
        {
            bool isPhoto = clip.ClipType == PrismClipType.Image || !string.IsNullOrWhiteSpace(clip.ResolvedLinkThumbnailUrl);
            if (!isPhoto) continue;
            if (_vaultFolderScope == "unfiled" && !string.IsNullOrWhiteSpace(clip.FolderId)) continue;
            if (_vaultFolderScope != "all" && _vaultFolderScope != "unfiled" &&
                !string.Equals(clip.FolderId, _vaultFolderScope, StringComparison.OrdinalIgnoreCase)) continue;

            string folderName = (!string.IsNullOrWhiteSpace(clip.FolderId) && folderMap.TryGetValue(clip.FolderId, out var fn))
                ? fn
                : "Unfiled";

            string? cachedPath = _prismService.GetCachedClipImagePath(clip.Id);
            long? cachedSize = null;
            if (!string.IsNullOrWhiteSpace(cachedPath) && File.Exists(cachedPath))
            {
                try { cachedSize = new FileInfo(cachedPath).Length; } catch { }
            }

            list.Add(new PhotoEntry
            {
                Id = $"vault:{clip.Id}",
                Title = string.IsNullOrWhiteSpace(clip.Title) ? clip.Domain : clip.Title,
                SourceLabel = $"Vault · {folderName}",
                ModifiedAt = clip.CreatedAtUtc,
                SizeBytes = cachedSize,
                Width = clip.ImageWidth,
                Height = clip.ImageHeight,
                LocalPath = cachedPath,
                RemoteUrl = clip.ResolvedLinkThumbnailUrl ?? clip.PreviewImageUrl ?? (clip.ClipType == PrismClipType.Image ? null : clip.SourceUrl),
                VaultClip = clip
            });
        }
        return list;
    }

    public void RefreshDisplayedPhotos()
    {
        var raw = _sourceMode == PhotoSourceMode.Vault ? BuildVaultEntries() : _localEntries;
        string q = (SearchFilterBox.Text ?? string.Empty).Trim();
        IEnumerable<PhotoEntry> filtered = string.IsNullOrEmpty(q)
            ? raw
            : raw.Where(p => p.Title.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                             p.SourceLabel.Contains(q, StringComparison.OrdinalIgnoreCase));

        _displayedEntries = _sortTag switch
        {
            "oldest" => filtered.OrderBy(p => p.ModifiedAt).ToList(),
            "name_asc" => filtered.OrderBy(p => p.Title, StringComparer.CurrentCultureIgnoreCase).ToList(),
            "name_desc" => filtered.OrderByDescending(p => p.Title, StringComparer.CurrentCultureIgnoreCase).ToList(),
            "size_desc" => filtered.OrderByDescending(p => p.SizeBytes ?? -1).ToList(),
            _ => filtered.OrderByDescending(p => p.ModifiedAt).ToList()
        };

        CountSummaryText.Text = $"{_displayedEntries.Count}";
        string tipText = (_sourceMode == PhotoSourceMode.LocalFolder && _localFolder != null)
            ? $"{_displayedEntries.Count} photo(s) • {_localFolder.Path}"
            : $"{_displayedEntries.Count} photo(s)";
        ToolTipService.SetToolTip(CountBadgeBorder, tipText);

        // Keep active Lightbox ID stable across background refreshes
        if (!_isSingleImageEditorMode && !string.IsNullOrEmpty(_lightboxItemId))
        {
            int newIdx = _displayedEntries.FindIndex(p => string.Equals(p.Id, _lightboxItemId, StringComparison.Ordinal));
            if (newIdx >= 0)
            {
                _lightboxIndex = newIdx;
                LightboxCounterText.Text = $"{newIdx + 1} / {_displayedEntries.Count}";
                PrevPhotoBtn.IsEnabled = newIdx > 0;
                NextPhotoBtn.IsEnabled = newIdx + 1 < _displayedEntries.Count;
            }
            else
            {
                CloseLightbox();
            }
        }

        EmptyStateText.Visibility = _displayedEntries.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        EmptyStateText.Text = (_sourceMode == PhotoSourceMode.LocalFolder && _localFolder == null)
            ? "Select a local folder to browse & edit photos (0 cloud egress)."
            : "No photos found.";

        ThumbnailsScroller.Visibility = _viewMode == PhotoViewMode.Thumbnails ? Visibility.Visible : Visibility.Collapsed;
        ListScroller.Visibility = _viewMode == PhotoViewMode.List ? Visibility.Visible : Visibility.Collapsed;
        DetailsRootGrid.Visibility = _viewMode == PhotoViewMode.Details ? Visibility.Visible : Visibility.Collapsed;

        if (_viewMode == PhotoViewMode.Thumbnails)
        {
            ThumbnailsGridView.Items.Clear();
            for (int i = 0; i < _displayedEntries.Count; i++)
            {
                ThumbnailsGridView.Items.Add(BuildThumbnailCard(_displayedEntries[i], i));
            }
        }
        else if (_viewMode == PhotoViewMode.List)
        {
            ListRowsPanel.Children.Clear();
            for (int i = 0; i < _displayedEntries.Count; i++)
            {
                ListRowsPanel.Children.Add(BuildListRow(_displayedEntries[i], i));
            }
        }
        else
        {
            DetailsRowsPanel.Children.Clear();
            for (int i = 0; i < _displayedEntries.Count; i++)
            {
                DetailsRowsPanel.Children.Add(BuildDetailsRow(_displayedEntries[i], i));
            }
        }
    }

    private FrameworkElement BuildThumbnailCard(PhotoEntry item, int index)
    {
        var placeholder = new FontIcon
        {
            Glyph = "\uEB9F",
            FontSize = 22,
            Foreground = new SolidColorBrush(Color.FromArgb(72, 255, 255, 255)),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        var img = new Image
        {
            Width = 158,
            Height = 114,
            Stretch = Stretch.UniformToFill,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        var imgHost = new Grid { Width = 158, Height = 114 };
        imgHost.Children.Add(placeholder);
        imgHost.Children.Add(img);
        var imgBox = new Border
        {
            Width = 158,
            Height = 114,
            CornerRadius = new CornerRadius(8),
            Background = new SolidColorBrush(Color.FromArgb(14, 255, 255, 255)),
            Child = imgHost
        };
        LoadThumbnailIntoImage(item, img, placeholder);

        var titleText = new TextBlock
        {
            Text = item.Title,
            FontSize = 11,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Colors.White),
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxWidth = 158
        };

        var metaGrid = new Grid();
        metaGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        metaGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var dims = new TextBlock { Text = item.DimensionsText, FontSize = 9.5, Foreground = new SolidColorBrush(Color.FromArgb(130, 255, 255, 255)) };
        var sz = new TextBlock { Text = item.SizeText, FontSize = 9.5, Foreground = new SolidColorBrush(Color.FromArgb(130, 255, 255, 255)) };
        Grid.SetColumn(sz, 1);
        metaGrid.Children.Add(dims);
        metaGrid.Children.Add(sz);

        var stack = new StackPanel { Spacing = 5 };
        stack.Children.Add(imgBox);
        stack.Children.Add(titleText);
        stack.Children.Add(metaGrid);

        return new Border
        {
            Tag = index,
            Width = 176,
            Padding = new Thickness(8),
            Margin = new Thickness(0, 0, 10, 10),
            CornerRadius = new CornerRadius(12),
            Background = new SolidColorBrush(Color.FromArgb(14, 255, 255, 255)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(24, 255, 255, 255)),
            BorderThickness = new Thickness(1),
            Child = stack
        };
    }

    private FrameworkElement BuildListRow(PhotoEntry item, int index)
    {
        var placeholder = new FontIcon
        {
            Glyph = "\uEB9F",
            FontSize = 16,
            Foreground = new SolidColorBrush(Color.FromArgb(72, 255, 255, 255)),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        var img = new Image { Width = 48, Height = 48, Stretch = Stretch.UniformToFill };
        var imgHost = new Grid { Width = 48, Height = 48 };
        imgHost.Children.Add(placeholder);
        imgHost.Children.Add(img);
        var thumb = new Border { Width = 48, Height = 48, CornerRadius = new CornerRadius(8), Background = new SolidColorBrush(Color.FromArgb(14, 255, 255, 255)), Child = imgHost };
        LoadThumbnailIntoImage(item, img, placeholder);

        var g = new Grid { ColumnSpacing = 12 };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(76) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(96) });

        var textStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 2 };
        textStack.Children.Add(new TextBlock { Text = item.Title, FontSize = 12, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Foreground = new SolidColorBrush(Colors.White), TextTrimming = TextTrimming.CharacterEllipsis });
        textStack.Children.Add(new TextBlock { Text = item.SourceLabel, FontSize = 10.5, Foreground = new SolidColorBrush(Color.FromArgb(145, 255, 255, 255)), TextTrimming = TextTrimming.CharacterEllipsis });

        var dims = new TextBlock { Text = item.DimensionsText, FontSize = 11, Foreground = new SolidColorBrush(Color.FromArgb(180, 255, 255, 255)), VerticalAlignment = VerticalAlignment.Center };
        var sz = new TextBlock { Text = item.SizeText, FontSize = 11, Foreground = new SolidColorBrush(Color.FromArgb(150, 255, 255, 255)), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        var dt = new TextBlock { Text = item.ModifiedAt.ToLocalTime().ToString("yyyy-MM-dd"), FontSize = 11, Foreground = new SolidColorBrush(Color.FromArgb(135, 255, 255, 255)), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };

        Grid.SetColumn(thumb, 0);
        Grid.SetColumn(textStack, 1);
        Grid.SetColumn(dims, 2);
        Grid.SetColumn(sz, 3);
        Grid.SetColumn(dt, 4);
        g.Children.Add(thumb); g.Children.Add(textStack); g.Children.Add(dims); g.Children.Add(sz); g.Children.Add(dt);

        var btn = new Button
        {
            Tag = index,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(10, 7, 10, 7),
            CornerRadius = new CornerRadius(10),
            Background = new SolidColorBrush(Color.FromArgb(12, 255, 255, 255)),
            BorderThickness = new Thickness(0),
            Content = g
        };
        btn.Click += async (_, _) => await OpenLightboxAsync(index);
        return btn;
    }

    private FrameworkElement BuildDetailsRow(PhotoEntry item, int index)
    {
        var placeholder = new FontIcon
        {
            Glyph = "\uEB9F",
            FontSize = 13,
            Foreground = new SolidColorBrush(Color.FromArgb(72, 255, 255, 255)),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        var img = new Image { Width = 36, Height = 26, Stretch = Stretch.UniformToFill };
        var imgHost = new Grid { Width = 36, Height = 26 };
        imgHost.Children.Add(placeholder);
        imgHost.Children.Add(img);
        var thumb = new Border { Width = 36, Height = 26, CornerRadius = new CornerRadius(4), Background = new SolidColorBrush(Color.FromArgb(14, 255, 255, 255)), Child = imgHost };
        LoadThumbnailIntoImage(item, img, placeholder);

        var g = new Grid { ColumnSpacing = 10 };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(48) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(160) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(100) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(80) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });

        var nameTb = new TextBlock { Text = item.Title, FontSize = 11.5, Foreground = new SolidColorBrush(Colors.White), TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        var srcTb = new TextBlock { Text = item.SourceLabel, FontSize = 11, Foreground = new SolidColorBrush(Color.FromArgb(145, 255, 255, 255)), TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        var dimTb = new TextBlock { Text = item.DimensionsText, FontSize = 11, Foreground = new SolidColorBrush(Color.FromArgb(185, 255, 255, 255)), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        var szTb = new TextBlock { Text = item.SizeText, FontSize = 11, Foreground = new SolidColorBrush(Color.FromArgb(155, 255, 255, 255)), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        var dtTb = new TextBlock { Text = item.ModifiedAt.ToLocalTime().ToString("yyyy-MM-dd"), FontSize = 11, Foreground = new SolidColorBrush(Color.FromArgb(135, 255, 255, 255)), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };

        Grid.SetColumn(thumb, 0);
        Grid.SetColumn(nameTb, 1);
        Grid.SetColumn(srcTb, 2);
        Grid.SetColumn(dimTb, 3);
        Grid.SetColumn(szTb, 4);
        Grid.SetColumn(dtTb, 5);
        g.Children.Add(thumb); g.Children.Add(nameTb); g.Children.Add(srcTb); g.Children.Add(dimTb); g.Children.Add(szTb); g.Children.Add(dtTb);

        var btn = new Button
        {
            Tag = index,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(14, 5, 14, 5),
            CornerRadius = new CornerRadius(0),
            Background = new SolidColorBrush(index % 2 == 0 ? Color.FromArgb(8, 255, 255, 255) : Colors.Transparent),
            BorderThickness = new Thickness(0),
            Content = g
        };
        btn.Click += async (_, _) => await OpenLightboxAsync(index);
        return btn;
    }

    private void LoadThumbnailIntoImage(PhotoEntry item, Image target, FontIcon placeholder)
    {
        target.Tag = item.Id;
        if (_thumbCache.TryGetValue(item.Id, out var cached))
        {
            target.Source = cached;
            placeholder.Visibility = Visibility.Collapsed;
            return;
        }

        _ = Task.Run(async () =>
        {
            await _thumbLoadSemaphore.WaitAsync().ConfigureAwait(false);
            try
            {
                byte[]? rawBytes = null;

                // 1) Brokered WinRT StorageFile read (works for all FolderPicker paths, spaces, UNC, Parallels shares)
                if (item.LocalFile != null)
                {
                    try
                    {
                        using var stream = await item.LocalFile.OpenReadAsync();
                        using var netStream = stream.AsStreamForRead();
                        using var copy = new MemoryStream();
                        await netStream.CopyToAsync(copy).ConfigureAwait(false);
                        rawBytes = copy.ToArray();
                    }
                    catch { }
                }

                // 2) Direct local path (Vault cache or local file)
                string? filePath = item.LocalPath;
                if ((rawBytes == null || rawBytes.Length == 0) && string.IsNullOrWhiteSpace(filePath) && item.VaultClip != null)
                {
                    filePath = _prismService.GetCachedClipImagePath(item.VaultClip.Id);
                }

                if ((rawBytes == null || rawBytes.Length == 0) && !string.IsNullOrWhiteSpace(filePath) && File.Exists(filePath))
                {
                    try { rawBytes = await File.ReadAllBytesAsync(filePath).ConfigureAwait(false); } catch { }
                }

                // 3) One-time cached Vault download if not in Local-Only mode and StoragePath is set
                if ((rawBytes == null || rawBytes.Length == 0) &&
                    item.VaultClip != null &&
                    !_prismService.IsLocalOnlyMode &&
                    !string.IsNullOrWhiteSpace(item.VaultClip.StoragePath))
                {
                    try
                    {
                        var resolved = await _prismService.ResolveClipImageLocalPathAsync(item.VaultClip).ConfigureAwait(false);
                        if (!string.IsNullOrWhiteSpace(resolved) && File.Exists(resolved))
                        {
                            rawBytes = await File.ReadAllBytesAsync(resolved).ConfigureAwait(false);
                        }
                    }
                    catch { }
                }

                // 4) Remote HTTP(S) thumbnail fallback (for image-link clips or uncached preview URLs)
                if ((rawBytes == null || rawBytes.Length == 0) &&
                    !string.IsNullOrWhiteSpace(item.RemoteUrl) &&
                    (item.RemoteUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || item.RemoteUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
                {
                    try { rawBytes = await SharedHttp.GetByteArrayAsync(item.RemoteUrl).ConfigureAwait(false); } catch { }
                }

                if (rawBytes is not { Length: > 0 }) return;

                SoftwareBitmap? decodedBitmap = null;
                try
                {
                    using var decodeStream = new InMemoryRandomAccessStream();
                    await decodeStream.WriteAsync(rawBytes.AsBuffer());
                    decodeStream.Seek(0);
                    var decoder = await BitmapDecoder.CreateAsync(decodeStream);

                    const uint maxThumbDim = 320;
                    uint srcW = decoder.PixelWidth;
                    uint srcH = decoder.PixelHeight;
                    var transform = new BitmapTransform { InterpolationMode = BitmapInterpolationMode.Fant };
                    if (srcW > maxThumbDim || srcH > maxThumbDim)
                    {
                        double scale = Math.Min((double)maxThumbDim / srcW, (double)maxThumbDim / srcH);
                        transform.ScaledWidth = Math.Max(1u, (uint)Math.Round(srcW * scale));
                        transform.ScaledHeight = Math.Max(1u, (uint)Math.Round(srcH * scale));
                    }

                    try
                    {
                        decodedBitmap = await decoder.GetSoftwareBitmapAsync(
                            BitmapPixelFormat.Bgra8,
                            BitmapAlphaMode.Premultiplied,
                            transform,
                            ExifOrientationMode.RespectExifOrientation,
                            ColorManagementMode.DoNotColorManage);
                    }
                    catch
                    {
                        decodedBitmap = await decoder.GetSoftwareBitmapAsync(
                            BitmapPixelFormat.Bgra8,
                            BitmapAlphaMode.Premultiplied,
                            new BitmapTransform(),
                            ExifOrientationMode.IgnoreExifOrientation,
                            ColorManagementMode.DoNotColorManage);
                    }
                }
                catch (Exception ex)
                {
                    decodedBitmap?.Dispose();
                    decodedBitmap = null;
                    System.Diagnostics.Debug.WriteLine($"[PrismPhotoViewer] BitmapDecoder failed for {item.Title}: {ex.Message}");
                }

                var dq = DispatcherQueue;
                if (dq == null)
                {
                    decodedBitmap?.Dispose();
                    return;
                }

                bool enqueued = dq.TryEnqueue(async () =>
                {
                    try
                    {
                        if (!string.Equals(target.Tag as string, item.Id, StringComparison.Ordinal))
                        {
                            decodedBitmap?.Dispose();
                            return;
                        }

                        if (decodedBitmap != null)
                        {
                            SoftwareBitmap bgraBitmap = decodedBitmap;
                            if (bgraBitmap.BitmapPixelFormat != BitmapPixelFormat.Bgra8 || bgraBitmap.BitmapAlphaMode == BitmapAlphaMode.Straight)
                            {
                                bgraBitmap = SoftwareBitmap.Convert(decodedBitmap, BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied);
                                decodedBitmap.Dispose();
                            }

                            var sbSource = new SoftwareBitmapSource();
                            using (bgraBitmap)
                            {
                                await sbSource.SetBitmapAsync(bgraBitmap);
                            }
                            PutThumbInCache(item.Id, sbSource);
                            target.Source = sbSource;
                            placeholder.Visibility = Visibility.Collapsed;
                        }
                        else
                        {
                            using var ms = new InMemoryRandomAccessStream();
                            await ms.WriteAsync(rawBytes.AsBuffer());
                            ms.Seek(0);
                            var bmp = new BitmapImage();
                            await bmp.SetSourceAsync(ms);
                            PutThumbInCache(item.Id, bmp);
                            target.Source = bmp;
                            placeholder.Visibility = Visibility.Collapsed;
                        }
                    }
                    catch (Exception ex)
                    {
                        decodedBitmap?.Dispose();
                        System.Diagnostics.Debug.WriteLine($"[PrismPhotoViewer] Thumbnail decode failed for {item.Title}: {ex.Message}");
                    }
                });
                if (!enqueued)
                {
                    decodedBitmap?.Dispose();
                }
            }
            finally
            {
                _thumbLoadSemaphore.Release();
            }
        });
    }

    private void PutThumbInCache(string key, ImageSource img)
    {
        if (_thumbCache.ContainsKey(key)) return;
        while (_thumbOrder.Count >= MaxThumbCacheCount)
        {
            var oldest = _thumbOrder.Dequeue();
            _thumbCache.Remove(oldest);
        }
        _thumbCache[key] = img;
        _thumbOrder.Enqueue(key);
    }

    private void ClearThumbCache()
    {
        _thumbCache.Clear();
        _thumbOrder.Clear();
    }

    private async void PhotoItem_Click(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is FrameworkElement fe && fe.Tag is int idx)
        {
            await OpenLightboxAsync(idx);
        }
    }

    private async Task OpenLightboxAsync(int index)
    {
        if (index < 0 || index >= _displayedEntries.Count) return;
        _isSingleImageEditorMode = false;
        _lightboxIndex = index;
        var item = _displayedEntries[index];
        _lightboxItemId = item.Id;

        BackToGridBtn.Visibility = Visibility.Visible;
        LightboxCounterText.Visibility = Visibility.Visible;
        PrevPhotoBtn.Visibility = Visibility.Visible;
        NextPhotoBtn.Visibility = Visibility.Visible;
        BrowseRootGrid.Visibility = Visibility.Collapsed;
        LightboxRootGrid.Visibility = Visibility.Visible;
        LightboxImage.Source = null;
        LightboxLoadingRing.Visibility = Visibility.Visible;
        LightboxLoadingRing.IsActive = true;

        _originalBytes = null;
        _workingBytes = null;
        _imagePixelWidth = 0;
        _imagePixelHeight = 0;
        _zoomFactor = 1.0;
        _panX = 0;
        _panY = 0;
        ResetCropState();
        UpdateStageLayoutAndTransform();
        LightboxCounterText.Text = $"{index + 1} / {_displayedEntries.Count}";
        PrevPhotoBtn.IsEnabled = index > 0;
        NextPhotoBtn.IsEnabled = index + 1 < _displayedEntries.Count;
        InfoTitleText.Text = item.Title;
        InfoDimsText.Text = item.DimensionsText;
        InfoSizeText.Text = item.SizeText;
        InfoDateText.Text = item.ModifiedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
        InfoSourceText.Text = item.SourceLabel;
        InfoStatusText.Text = string.Empty;
        LightboxInfoBar.Visibility = _showInfoBar ? Visibility.Visible : Visibility.Collapsed;
        Focus(FocusState.Programmatic);

        byte[]? bytes = null;
        try
        {
            string? path = item.LocalPath;
            if (string.IsNullOrWhiteSpace(path) && item.VaultClip != null)
            {
                path = await _prismService.ResolveClipImageLocalPathAsync(item.VaultClip);
                if (!string.IsNullOrWhiteSpace(path) && _thumbCache.ContainsKey(item.Id))
                {
                    _thumbCache.Remove(item.Id);
                }
            }
            if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
            {
                bytes = await File.ReadAllBytesAsync(path);
            }
            else if (!string.IsNullOrWhiteSpace(item.RemoteUrl))
            {
                bytes = await SharedHttp.GetByteArrayAsync(item.RemoteUrl);
            }
        }
        catch { }

        if (_lightboxItemId != item.Id) return;

        LightboxLoadingRing.IsActive = false;
        LightboxLoadingRing.Visibility = Visibility.Collapsed;

        if (bytes is { Length: > 0 })
        {
            _originalBytes = bytes;
            _workingBytes = bytes;
            InfoSizeText.Text = FormatBytes(bytes.Length);
            await DisplayBytesAsync(bytes);
        }
        else
        {
            InfoStatusText.Text = "Unable to load photo";
        }
    }

    private async Task DisplayBytesAsync(byte[] bytes)
    {
        try
        {
            using var ms = new InMemoryRandomAccessStream();
            await ms.WriteAsync(bytes.AsBuffer());
            ms.Seek(0);
            var decoder = await BitmapDecoder.CreateAsync(ms);
            _imagePixelWidth = decoder.PixelWidth;
            _imagePixelHeight = decoder.PixelHeight;
            InfoDimsText.Text = $"{decoder.PixelWidth} × {decoder.PixelHeight} px";
            ms.Seek(0);
            var bmp = new BitmapImage();
            await bmp.SetSourceAsync(ms);
            LightboxImage.Source = bmp;
            UpdateStageLayoutAndTransform();
        }
        catch { }
    }

    private async Task TransformWorkingAsync(BitmapRotation rot, BitmapFlip flip, BitmapBounds? crop, string status)
    {
        if (_workingBytes == null || _workingBytes.Length == 0) return;
        try
        {
            using var input = new InMemoryRandomAccessStream();
            await input.WriteAsync(_workingBytes.AsBuffer());
            input.Seek(0);
            var decoder = await BitmapDecoder.CreateAsync(input);

            using var output = new InMemoryRandomAccessStream();
            var encoder = await BitmapEncoder.CreateForTranscodingAsync(output, decoder);
            if (rot != BitmapRotation.None) encoder.BitmapTransform.Rotation = rot;
            if (flip != BitmapFlip.None) encoder.BitmapTransform.Flip = flip;
            if (crop.HasValue) encoder.BitmapTransform.Bounds = crop.Value;
            await encoder.FlushAsync();

            output.Seek(0);
            var outBytes = new byte[output.Size];
            using var reader = new DataReader(output.GetInputStreamAt(0));
            await reader.LoadAsync((uint)output.Size);
            reader.ReadBytes(outBytes);
            _workingBytes = outBytes;
            await DisplayBytesAsync(outBytes);
            ResetCropState();
            UpdateZoom(1.0);
            InfoStatusText.Text = status;
        }
        catch (Exception ex)
        {
            InfoStatusText.Text = ex.Message;
        }
    }

    private (double fitW, double fitH) GetFitSize()
    {
        double vw = LightboxViewport.ActualWidth;
        double vh = LightboxViewport.ActualHeight;
        if (vw <= 1 || vh <= 1 || _imagePixelWidth == 0 || _imagePixelHeight == 0)
        {
            return (0, 0);
        }
        double availW = Math.Max(120, vw - 24);
        double availH = Math.Max(120, vh - 24);
        double imgAspect = (double)_imagePixelWidth / Math.Max(1.0, _imagePixelHeight);
        double boxAspect = availW / availH;
        double fitW = imgAspect > boxAspect ? availW : (availH * imgAspect);
        double fitH = imgAspect > boxAspect ? (availW / imgAspect) : availH;
        return (fitW, fitH);
    }

    private void UpdateStageLayoutAndTransform()
    {
        double vw = LightboxViewport.ActualWidth;
        double vh = LightboxViewport.ActualHeight;
        if (vw > 0 && vh > 0)
        {
            LightboxViewport.Clip = new RectangleGeometry { Rect = new Rect(0, 0, vw, vh) };
        }

        var (fitW, fitH) = GetFitSize();
        if (fitW > 0 && fitH > 0)
        {
            LightboxStage.Width = fitW;
            LightboxStage.Height = fitH;
            LightboxImage.Width = fitW;
            LightboxImage.Height = fitH;
            LightboxCropCanvas.Width = fitW;
            LightboxCropCanvas.Height = fitH;

            double maxX = Math.Max(0, (fitW * _zoomFactor - vw) / 2.0);
            double maxY = Math.Max(0, (fitH * _zoomFactor - vh) / 2.0);
            _panX = Math.Clamp(_panX, -maxX, maxX);
            _panY = Math.Clamp(_panY, -maxY, maxY);
        }
        else
        {
            _panX = 0;
            _panY = 0;
        }

        LightboxTransform.ScaleX = _zoomFactor;
        LightboxTransform.ScaleY = _zoomFactor;
        LightboxTransform.TranslateX = _panX;
        LightboxTransform.TranslateY = _panY;
        ZoomResetBtn.Content = $"{Math.Round(_zoomFactor * 100)}%";
    }

    private void ApplyAnchoredZoom(double targetZoom, Point? anchorInViewport)
    {
        double s1 = Math.Max(0.01, _zoomFactor);
        double s2 = Math.Clamp(targetZoom, 0.25, 6.0);
        double vw = LightboxViewport.ActualWidth;
        double vh = LightboxViewport.ActualHeight;
        if (vw > 0 && vh > 0)
        {
            double cx = vw / 2.0;
            double cy = vh / 2.0;
            double ux = (anchorInViewport?.X ?? cx) - cx;
            double uy = (anchorInViewport?.Y ?? cy) - cy;
            double ratio = s2 / s1;
            _panX = ux - (ux - _panX) * ratio;
            _panY = uy - (uy - _panY) * ratio;
        }
        _zoomFactor = s2;
        UpdateStageLayoutAndTransform();
    }

    private void UpdateZoom(double next)
    {
        if (Math.Abs(next - 1.0) < 0.001)
        {
            _zoomFactor = 1.0;
            _panX = 0;
            _panY = 0;
            UpdateStageLayoutAndTransform();
        }
        else
        {
            ApplyAnchoredZoom(next, null);
        }
    }

    private void ResetCropState()
    {
        _isCropMode = false;
        _cropStart = null;
        _cropEnd = null;
        LightboxCropCanvas.Visibility = Visibility.Collapsed;
        LightboxCropRect.Visibility = Visibility.Collapsed;
        ApplyCropBtn.Visibility = Visibility.Collapsed;
        CropToggleBtn.Content = "Crop";
        LightboxViewport.ManipulationMode = ManipulationModes.TranslateX | ManipulationModes.TranslateY | ManipulationModes.Scale;
    }

    private void CloseLightbox()
    {
        if (_isSingleImageEditorMode) return;
        _lightboxIndex = -1;
        _lightboxItemId = null;
        _originalBytes = null;
        _workingBytes = null;
        _imagePixelWidth = 0;
        _imagePixelHeight = 0;
        _zoomFactor = 1.0;
        _panX = 0;
        _panY = 0;
        LightboxImage.Source = null;
        ResetCropState();
        UpdateStageLayoutAndTransform();
        LightboxRootGrid.Visibility = Visibility.Collapsed;
        BrowseRootGrid.Visibility = Visibility.Visible;
    }

    private void LightboxViewport_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdateStageLayoutAndTransform();
    }

    private void LightboxViewport_PointerWheelChanged(object sender, PointerRoutedEventArgs e)
    {
        if (_isCropMode) return;
        var pt = e.GetCurrentPoint(LightboxViewport);
        int delta = pt.Properties.MouseWheelDelta;
        if (delta == 0) return;
        double factor = delta > 0 ? 1.12 : 0.89;
        ApplyAnchoredZoom(_zoomFactor * factor, pt.Position);
        e.Handled = true;
    }

    private void LightboxViewport_ManipulationDelta(object sender, ManipulationDeltaRoutedEventArgs e)
    {
        if (_isCropMode) return;
        if (Math.Abs(e.Delta.Scale - 1.0) > 0.0001)
        {
            ApplyAnchoredZoom(_zoomFactor * e.Delta.Scale, e.Position);
        }
        _panX += e.Delta.Translation.X;
        _panY += e.Delta.Translation.Y;
        UpdateStageLayoutAndTransform();
        e.Handled = true;
    }

    private void LightboxViewport_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        if (_isCropMode) return;
        if (_zoomFactor > 1.15)
        {
            _zoomFactor = 1.0;
            _panX = 0;
            _panY = 0;
            UpdateStageLayoutAndTransform();
            e.Handled = true;
            return;
        }
        var p = e.GetPosition(LightboxViewport);
        double vw = LightboxViewport.ActualWidth;
        double vh = LightboxViewport.ActualHeight;
        if (vw > 0 && vh > 0)
        {
            double s1 = Math.Max(0.01, _zoomFactor);
            const double s2 = 2.5;
            double ux = p.X - vw / 2.0;
            double uy = p.Y - vh / 2.0;
            double imgX = (ux - _panX) / s1;
            double imgY = (uy - _panY) / s1;
            _panX = -imgX * s2;
            _panY = -imgY * s2;
            _zoomFactor = s2;
            UpdateStageLayoutAndTransform();
        }
        e.Handled = true;
    }

    // Event Handlers
    private void SourceVaultBtn_Click(object sender, RoutedEventArgs e)
    {
        _sourceMode = PhotoSourceMode.Vault;
        UpdateSourceAndModeButtons();
        RefreshDisplayedPhotos();
    }

    private void SourceLocalBtn_Click(object sender, RoutedEventArgs e)
    {
        _sourceMode = PhotoSourceMode.LocalFolder;
        UpdateSourceAndModeButtons();
        RefreshDisplayedPhotos();
    }

    private void VaultFolderCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing) return;
        if (VaultFolderCombo.SelectedItem is ComboBoxItem cbi && cbi.Tag is string scope)
        {
            _vaultFolderScope = scope;
            RefreshDisplayedPhotos();
        }
    }

    private async void ChooseLocalFolderBtn_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FolderPicker
        {
            SuggestedStartLocation = PickerLocationId.PicturesLibrary
        };
        picker.FileTypeFilter.Add("*");
        var hwnd = ResolveHostWindowHandle();
        if (hwnd != IntPtr.Zero) InitializeWithWindow.Initialize(picker, hwnd);

        var folder = await picker.PickSingleFolderAsync();
        if (folder == null) return;

        _localFolder = folder;
        LocalFolderBtnLabel.Text = folder.Name;
        StartLocalFolderWatcher(folder.Path);
        await RescanCurrentLocalFolderAsync(preserveCache: false);
    }

    private async Task RescanCurrentLocalFolderAsync(bool preserveCache)
    {
        var folder = _localFolder;
        if (folder == null) return;
        if (!preserveCache)
        {
            ClearThumbCache();
            ScanProgressRing.Visibility = Visibility.Visible;
            ScanProgressRing.IsActive = true;
        }

        var prevById = _localEntries.ToDictionary(p => p.Id, p => p.ModifiedAt, StringComparer.Ordinal);
        var files = await folder.GetFilesAsync();
        var entries = new List<PhotoEntry>();
        var currentIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var f in files)
        {
            string ext = Path.GetExtension(f.Name);
            if (!SupportedExtensions.Contains(ext)) continue;
            var props = await f.GetBasicPropertiesAsync();
            string id = $"local:{f.Path}";
            currentIds.Add(id);
            DateTime modUtc = props.DateModified.UtcDateTime;
            if (preserveCache && prevById.TryGetValue(id, out var oldMod) && oldMod != modUtc)
            {
                _thumbCache.Remove(id);
            }
            entries.Add(new PhotoEntry
            {
                Id = id,
                Title = f.Name,
                SourceLabel = folder.Name,
                ModifiedAt = modUtc,
                SizeBytes = (long)props.Size,
                LocalPath = f.Path,
                LocalFile = f
            });
        }
        foreach (var stale in prevById.Keys.Where(k => !currentIds.Contains(k)).ToList())
        {
            _thumbCache.Remove(stale);
        }

        _localEntries = entries;
        ScanProgressRing.IsActive = false;
        ScanProgressRing.Visibility = Visibility.Collapsed;
        RefreshDisplayedPhotos();
    }

    private void SearchFilterBox_TextChanged(object sender, TextChangedEventArgs e) => RefreshDisplayedPhotos();

    private void SortCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializing) return;
        if (SortCombo.SelectedItem is ComboBoxItem cbi && cbi.Tag is string tag)
        {
            _sortTag = tag;
            RefreshDisplayedPhotos();
        }
    }

    private void ViewGridBtn_Click(object sender, RoutedEventArgs e) { _viewMode = PhotoViewMode.Thumbnails; UpdateSourceAndModeButtons(); RefreshDisplayedPhotos(); }
    private void ViewListBtn_Click(object sender, RoutedEventArgs e) { _viewMode = PhotoViewMode.List; UpdateSourceAndModeButtons(); RefreshDisplayedPhotos(); }
    private void ViewDetailsBtn_Click(object sender, RoutedEventArgs e) { _viewMode = PhotoViewMode.Details; UpdateSourceAndModeButtons(); RefreshDisplayedPhotos(); }
    private void RefreshBtn_Click(object sender, RoutedEventArgs e) => RefreshDisplayedPhotos();
    private void PopOutWindowBtn_Click(object sender, RoutedEventArgs e) => PopOutRequested?.Invoke(this, EventArgs.Empty);

    private void BackToGrid_Click(object sender, RoutedEventArgs e) => CloseLightbox();
    private async void PrevPhoto_Click(object sender, RoutedEventArgs e) => await OpenLightboxAsync(_lightboxIndex - 1);
    private async void NextPhoto_Click(object sender, RoutedEventArgs e) => await OpenLightboxAsync(_lightboxIndex + 1);
    private void ZoomOut_Click(object sender, RoutedEventArgs e) => UpdateZoom(_zoomFactor - 0.25);
    private void ZoomReset_Click(object sender, RoutedEventArgs e) => UpdateZoom(1.0);
    private void ZoomIn_Click(object sender, RoutedEventArgs e) => UpdateZoom(_zoomFactor + 0.25);
    private async void RotateLeft_Click(object sender, RoutedEventArgs e) => await TransformWorkingAsync(BitmapRotation.Clockwise270Degrees, BitmapFlip.None, null, "Rotated -90°");
    private async void RotateRight_Click(object sender, RoutedEventArgs e) => await TransformWorkingAsync(BitmapRotation.Clockwise90Degrees, BitmapFlip.None, null, "Rotated +90°");
    private async void FlipH_Click(object sender, RoutedEventArgs e) => await TransformWorkingAsync(BitmapRotation.None, BitmapFlip.Horizontal, null, "Flipped H");
    private async void FlipV_Click(object sender, RoutedEventArgs e) => await TransformWorkingAsync(BitmapRotation.None, BitmapFlip.Vertical, null, "Flipped V");
    private void ToggleInfoBar_Click(object sender, RoutedEventArgs e) { _showInfoBar = !_showInfoBar; LightboxInfoBar.Visibility = _showInfoBar ? Visibility.Visible : Visibility.Collapsed; }

    private void CropToggle_Click(object sender, RoutedEventArgs e)
    {
        _isCropMode = !_isCropMode;
        LightboxCropCanvas.Visibility = _isCropMode ? Visibility.Visible : Visibility.Collapsed;
        ApplyCropBtn.Visibility = _isCropMode ? Visibility.Visible : Visibility.Collapsed;
        CropToggleBtn.Content = _isCropMode ? "Cancel" : "Crop";
        LightboxCropRect.Visibility = Visibility.Collapsed;
        _cropStart = null;
        _cropEnd = null;
        LightboxViewport.ManipulationMode = _isCropMode
            ? ManipulationModes.None
            : (ManipulationModes.TranslateX | ManipulationModes.TranslateY | ManipulationModes.Scale);
        if (_isCropMode) UpdateZoom(1.0);
    }

    private void CropCanvas_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        if (!_isCropMode) return;
        _cropStart = e.GetCurrentPoint(LightboxCropCanvas).Position;
        _cropEnd = _cropStart;
        Canvas.SetLeft(LightboxCropRect, _cropStart.Value.X);
        Canvas.SetTop(LightboxCropRect, _cropStart.Value.Y);
        LightboxCropRect.Width = 0;
        LightboxCropRect.Height = 0;
        LightboxCropRect.Visibility = Visibility.Visible;
    }

    private void CropCanvas_PointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (!_isCropMode || _cropStart == null) return;
        _cropEnd = e.GetCurrentPoint(LightboxCropCanvas).Position;
        double x = Math.Max(0, Math.Min(_cropStart.Value.X, _cropEnd.Value.X));
        double y = Math.Max(0, Math.Min(_cropStart.Value.Y, _cropEnd.Value.Y));
        double w = Math.Min(LightboxCropCanvas.ActualWidth - x, Math.Abs(_cropEnd.Value.X - _cropStart.Value.X));
        double h = Math.Min(LightboxCropCanvas.ActualHeight - y, Math.Abs(_cropEnd.Value.Y - _cropStart.Value.Y));
        Canvas.SetLeft(LightboxCropRect, x);
        Canvas.SetTop(LightboxCropRect, y);
        LightboxCropRect.Width = Math.Max(0, w);
        LightboxCropRect.Height = Math.Max(0, h);
    }

    private async void ApplyCrop_Click(object sender, RoutedEventArgs e)
    {
        if (!_isCropMode || _cropStart == null || _cropEnd == null || _workingBytes == null) return;
        double cw = Math.Max(1, LightboxCropCanvas.ActualWidth);
        double ch = Math.Max(1, LightboxCropCanvas.ActualHeight);
        double nx = Math.Max(0, Math.Min(_cropStart.Value.X, _cropEnd.Value.X) / cw);
        double ny = Math.Max(0, Math.Min(_cropStart.Value.Y, _cropEnd.Value.Y) / ch);
        double nw = Math.Min(1.0 - nx, Math.Abs(_cropEnd.Value.X - _cropStart.Value.X) / cw);
        double nh = Math.Min(1.0 - ny, Math.Abs(_cropEnd.Value.Y - _cropStart.Value.Y) / ch);
        if (nw < 0.03 || nh < 0.03) return;

        using var ms = new InMemoryRandomAccessStream();
        await ms.WriteAsync(_workingBytes.AsBuffer());
        ms.Seek(0);
        var decoder = await BitmapDecoder.CreateAsync(ms);
        var bounds = new BitmapBounds
        {
            X = (uint)(nx * decoder.PixelWidth),
            Y = (uint)(ny * decoder.PixelHeight),
            Width = (uint)Math.Max(8, nw * decoder.PixelWidth),
            Height = (uint)Math.Max(8, nh * decoder.PixelHeight)
        };
        await TransformWorkingAsync(BitmapRotation.None, BitmapFlip.None, bounds, "Cropped");
    }

    private async void ResetEdits_Click(object sender, RoutedEventArgs e)
    {
        if (_originalBytes == null) return;
        _workingBytes = _originalBytes;
        ResetCropState();
        UpdateZoom(1.0);
        await DisplayBytesAsync(_workingBytes);
        InfoStatusText.Text = "Restored original";
    }

    private async void SaveCopy_Click(object sender, RoutedEventArgs e)
    {
        if (_workingBytes == null) return;
        try
        {
            var title = _isSingleImageEditorMode
                ? _singleImageTitle
                : (_lightboxIndex >= 0 && _lightboxIndex < _displayedEntries.Count ? _displayedEntries[_lightboxIndex].Title : "prism_photo");
            var picker = new FileSavePicker
            {
                SuggestedFileName = Regex.Replace(string.IsNullOrWhiteSpace(title) ? "prism_photo" : Path.GetFileNameWithoutExtension(title), @"[^\w\-]+", "_"),
                SuggestedStartLocation = PickerLocationId.PicturesLibrary
            };
            picker.FileTypeChoices.Add("PNG Image", new List<string> { ".png" });
            picker.FileTypeChoices.Add("JPEG Image", new List<string> { ".jpg" });
            var hwnd = ResolveHostWindowHandle();
            if (hwnd != IntPtr.Zero) InitializeWithWindow.Initialize(picker, hwnd);
            var file = await picker.PickSaveFileAsync();
            if (file != null)
            {
                await FileIO.WriteBytesAsync(file, _workingBytes);
                InfoStatusText.Text = $"Saved Copy: {file.Name}";
            }
        }
        catch (Exception ex)
        {
            InfoStatusText.Text = $"Save failed: {ex.Message}";
        }
    }

    private async void RootControl_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (_lightboxIndex < 0) return;
        if (FocusManager.GetFocusedElement(this.XamlRoot) is TextBox) return;

        switch (e.Key)
        {
            case VirtualKey.Left:
                await OpenLightboxAsync(_lightboxIndex - 1);
                e.Handled = true;
                break;
            case VirtualKey.Right:
                await OpenLightboxAsync(_lightboxIndex + 1);
                e.Handled = true;
                break;
            case VirtualKey.Escape:
                CloseLightbox();
                e.Handled = true;
                break;
            case VirtualKey.Add:
                UpdateZoom(_zoomFactor + 0.25);
                e.Handled = true;
                break;
            case VirtualKey.Subtract:
                UpdateZoom(_zoomFactor - 0.25);
                e.Handled = true;
                break;
            case VirtualKey.Number0:
                UpdateZoom(1.0);
                e.Handled = true;
                break;
            case VirtualKey.R:
                await TransformWorkingAsync(BitmapRotation.Clockwise90Degrees, BitmapFlip.None, null, "Rotated +90°");
                e.Handled = true;
                break;
            case VirtualKey.L:
                await TransformWorkingAsync(BitmapRotation.Clockwise270Degrees, BitmapFlip.None, null, "Rotated -90°");
                e.Handled = true;
                break;
            case VirtualKey.H:
                await TransformWorkingAsync(BitmapRotation.None, BitmapFlip.Horizontal, null, "Flipped H");
                e.Handled = true;
                break;
            case VirtualKey.V:
                await TransformWorkingAsync(BitmapRotation.None, BitmapFlip.Vertical, null, "Flipped V");
                e.Handled = true;
                break;
            case VirtualKey.I:
                _showInfoBar = !_showInfoBar;
                LightboxInfoBar.Visibility = _showInfoBar ? Visibility.Visible : Visibility.Collapsed;
                e.Handled = true;
                break;
        }
    }

    private static string FormatBytes(long bytes)
    {
        if (bytes < 0) return "—";
        if (bytes < 1024) return $"{bytes} B";
        double kb = bytes / 1024.0;
        if (kb < 1024) return $"{kb:0} KB";
        double mb = kb / 1024.0;
        if (mb < 1024) return $"{mb:0.0} MB";
        return $"{mb / 1024.0:0.00} GB";
    }
}
