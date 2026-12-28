using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Daily.Linux.Services;
using Daily.Models;
using Daily.Services;
using Microsoft.Extensions.DependencyInjection;
using SkiaSharp;

namespace Daily.Linux.Views;

public partial class PoesisView : UserControl
{
    private readonly IPoesisService _poesis;
    private List<LocalPoesisEntry> _activeEntries = [];
    private List<LocalPoesisEntry> _trashedEntries = [];
    private LocalPoesisEntry? _selected;
    private string _filter = "all";
    private bool _isEditing;
    private bool _isPeeking;
    private bool _suppressStyleEvents;
    private bool _loaded;

    public PoesisView()
    {
        InitializeComponent();
        _poesis = App.Services.GetRequiredService<IPoesisService>();
        _poesis.DataChanged += (_, _) => Dispatcher.UIThread.Post(() => _ = ReloadLocalAsync());
    }

    public async Task EnsureLoadedAsync()
    {
        if (!_loaded)
        {
            _loaded = true;
            await _poesis.InitializeAsync();
        }
        await ReloadLocalAsync();
    }

    public async Task CreateEntryFromExternalAsync(string title, string body, string kind = "journal")
    {
        await EnsureLoadedAsync();
        var entry = new LocalPoesisEntry
        {
            EntryKind = kind,
            Title = title,
            Body = body,
            StyleJson = JsonSerializer.Serialize(PoesisStyle.DefaultFor(kind)),
            WrittenAtIso = DateTime.UtcNow.ToString("O")
        };
        entry.RecomputeDerived();
        _selected = await _poesis.UpsertEntryAsync(entry, immediatePush: true);
        _isEditing = true;
        await ReloadLocalAsync();
        RenderSelected();
        StatusText.Text = "Captured entry from Prism into Poesis.";
    }

    public void ApplySkin(AppUiSkin skin)
    {
        var cards = new[] { ListCard, ToolbarCard };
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
        ApplyLoreenVeil();
    }

    public void ApplyLoreenVeil()
    {
        var settings = LinuxSettingsService.Load();
        var globalVeil = settings.IsLoreenVeilActive && settings.LoreenVeilApplyToPoesis;
        var shouldHide = _selected != null && !_isPeeking && (globalVeil || _selected.IsVeiled);
        VeilOverlay.IsVisible = shouldHide;
        RenderList();
    }

    private async Task ReloadLocalAsync()
    {
        _activeEntries = await _poesis.GetActiveEntriesAsync();
        _trashedEntries = await _poesis.GetTrashedEntriesAsync();
        FilterTrashBtn.Content = $"Trash ({_trashedEntries.Count})";

        if (_selected != null)
        {
            var pool = _filter == "trash" ? _trashedEntries : _activeEntries;
            _selected = pool.FirstOrDefault(e => e.Id == _selected.Id) ?? pool.FirstOrDefault();
        }
        else
        {
            _selected = (_filter == "trash" ? _trashedEntries : _activeEntries).FirstOrDefault();
        }

        RenderList();
        RenderSelected();
    }

    private void RenderList()
    {
        EntriesListPanel.Children.Clear();
        var settings = LinuxSettingsService.Load();
        var globalVeil = settings.IsLoreenVeilActive && settings.LoreenVeilApplyToPoesis;

        var q = SearchBox.Text?.Trim() ?? "";
        IEnumerable<LocalPoesisEntry> src = _filter == "trash" ? _trashedEntries : _activeEntries;
        src = _filter switch
        {
            "poem" => src.Where(e => e.EntryKind == "poem"),
            "prose" => src.Where(e => e.EntryKind == "prose"),
            "journal" => src.Where(e => e.EntryKind == "journal"),
            "favorites" => src.Where(e => e.IsFavorite),
            _ => src
        };
        if (!string.IsNullOrEmpty(q))
            src = src.Where(e => e.Title.Contains(q, StringComparison.OrdinalIgnoreCase) || e.Body.Contains(q, StringComparison.OrdinalIgnoreCase));

        var list = src.ToList();
        EmptyTrashBtn.IsVisible = _filter == "trash" && _trashedEntries.Count > 0;

        if (list.Count == 0)
        {
            EntriesListPanel.Children.Add(new TextBlock
            {
                Text = _filter == "trash" ? "Trash is empty." : "No entries yet. Click '+ New' or 'Sync'.",
                FontSize = 12,
                Foreground = new SolidColorBrush(Color.Parse("#9FB3C8")),
                Margin = new Thickness(8)
            });
            return;
        }

        foreach (var entry in list)
        {
            var veiled = globalVeil || entry.IsVeiled;
            var isSel = _selected?.Id == entry.Id;
            var title = veiled ? "••••••••••••" : entry.DisplayTitle;
            var sub = $"{entry.LcarsKindLabel} · STARDATE {entry.Stardate} · {entry.WordCount}w" + (entry.IsFavorite ? " ★" : "");

            var btn = new Button
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Background = new SolidColorBrush(Color.Parse(isSel ? "#3538BDF8" : "#14FFFFFF")),
                BorderBrush = new SolidColorBrush(Color.Parse(isSel ? "#38BDF8" : "#1FFFFFFF")),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(10, 8),
                Content = new StackPanel
                {
                    Spacing = 2,
                    Children =
                    {
                        new TextBlock { Text = title, FontWeight = FontWeight.SemiBold, FontSize = 13, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis },
                        new TextBlock { Text = sub, FontSize = 10.5, Foreground = new SolidColorBrush(Color.Parse("#9FB3C8")) }
                    }
                }
            };
            btn.Click += (_, _) =>
            {
                _selected = entry;
                _isPeeking = false;
                RenderList();
                RenderSelected();
            };
            EntriesListPanel.Children.Add(btn);
        }
    }

    private void RenderSelected()
    {
        var isTrash = _filter == "trash";
        PermDeleteBtn.IsVisible = isTrash && _selected != null;
        DeleteBtn.Content = isTrash ? "Restore" : "Trash";
        ModeToggleBtn.Content = _isEditing ? "Read" : "Edit";
        ReadModePanel.IsVisible = !_isEditing;
        EditModePanel.IsVisible = _isEditing;

        if (_selected == null)
        {
            ReadTitleText.Text = "Select or create an entry";
            ReadSubtitleText.Text = "";
            ReadBodyText.Text = "Use '+ New' to draft a poem, prose piece, or personal log entry. Tap 'Sync' to pull from Supabase.";
            ReadMetaText.Text = "";
            StardateText.Text = "";
            VeilOverlay.IsVisible = false;
            return;
        }

        var style = _selected.ParseStyle();
        _suppressStyleEvents = true;
        KindCombo.SelectedIndex = _selected.EntryKind switch { "prose" => 1, "journal" => 2, _ => 0 };
        PaperCombo.SelectedIndex = style.Paper switch { "warm_parchment" => 1, "obsidian_gold" => 2, "clean_paper" => 3, _ => 0 };
        AlignCombo.SelectedIndex = style.Align switch { "leading" => 0, "trailing" => 2, _ => 1 };
        _suppressStyleEvents = false;

        var (bg, fg) = style.Paper switch
        {
            "warm_parchment" => ("#F5EFE0", "#2A2118"),
            "obsidian_gold" => ("#0C0A09", "#FDE68A"),
            "clean_paper" => ("#F8FAFC", "#0F172A"),
            _ => ("#0F172A", "#E2E8F0")
        };
        var align = style.Align switch
        {
            "leading" => TextAlignment.Left,
            "trailing" => TextAlignment.Right,
            _ => TextAlignment.Center
        };
        var serif = new FontFamily("Georgia, Liberation Serif, Noto Serif, serif");

        PaperSurface.Background = new SolidColorBrush(Color.Parse(bg));
        var fgBrush = new SolidColorBrush(Color.Parse(fg));

        ReadTitleText.Foreground = fgBrush;
        ReadTitleText.FontFamily = serif;
        ReadTitleText.TextAlignment = align;
        ReadTitleText.Text = _selected.DisplayTitle;

        ReadSubtitleText.Foreground = fgBrush;
        ReadSubtitleText.FontFamily = serif;
        ReadSubtitleText.TextAlignment = align;
        ReadSubtitleText.Text = _selected.Subtitle;
        ReadSubtitleText.IsVisible = !string.IsNullOrWhiteSpace(_selected.Subtitle);

        ReadBodyText.Foreground = fgBrush;
        ReadBodyText.FontFamily = serif;
        ReadBodyText.TextAlignment = align;
        ReadBodyText.Text = _selected.Body;

        var ctx = _selected.ParseContextMeta()?.SummaryLine();
        ReadMetaText.Foreground = fgBrush;
        ReadMetaText.TextAlignment = align;
        ReadMetaText.Text = $"{_selected.LcarsKindLabel} · {_selected.WordCount} words · {_selected.StanzaCount} stanzas · {_selected.WrittenAtUtc.ToLocalTime():yyyy-MM-dd HH:mm}"
            + (string.IsNullOrWhiteSpace(ctx) ? "" : $"\n{ctx}");

        StardateText.Text = $"STARDATE {_selected.Stardate}";
        FavBtn.Content = _selected.IsFavorite ? "★" : "☆";
        VeilEntryBtn.Content = _selected.IsVeiled ? "Unveil" : "Veil";

        TitleEditBox.Text = _selected.Title;
        SubtitleEditBox.Text = _selected.Subtitle;
        BodyEditBox.Text = _selected.Body;

        ApplyLoreenVeil();
    }

    private void OnFilterClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button b && b.Tag is string tag)
        {
            _filter = tag;
            _selected = null;
            _ = ReloadLocalAsync();
        }
    }

    private void OnSearchChanged(object? sender, TextChangedEventArgs e) => RenderList();

    private void OnToggleModeClick(object? sender, RoutedEventArgs e)
    {
        if (_selected == null) return;
        _isEditing = !_isEditing;
        RenderSelected();
    }

    private async void OnNewEntryClick(object? sender, RoutedEventArgs e)
    {
        var kind = _filter is "prose" or "journal" ? _filter : "poem";
        var entry = new LocalPoesisEntry
        {
            EntryKind = kind,
            Title = "",
            Body = "",
            StyleJson = JsonSerializer.Serialize(PoesisStyle.DefaultFor(kind)),
            WrittenAtIso = DateTime.UtcNow.ToString("O")
        };
        _selected = await _poesis.UpsertEntryAsync(entry, immediatePush: false);
        _filter = "all";
        _isEditing = true;
        await ReloadLocalAsync();
        TitleEditBox.Focus();
    }

    private async void OnSaveClick(object? sender, RoutedEventArgs e)
    {
        if (_selected == null) return;
        _selected.Title = TitleEditBox.Text?.Trim() ?? "";
        _selected.Subtitle = SubtitleEditBox.Text?.Trim() ?? "";
        _selected.Body = BodyEditBox.Text ?? "";
        _selected.EntryKind = (KindCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "poem";

        var style = _selected.ParseStyle();
        style.Paper = (PaperCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "midnight_ink";
        style.Align = (AlignCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "center";
        _selected.StyleJson = JsonSerializer.Serialize(style);
        _selected.RecomputeDerived();

        _selected = await _poesis.UpsertEntryAsync(_selected, immediatePush: true);
        _isEditing = false;
        StatusText.Text = $"Saved '{_selected.DisplayTitle}' to local SQLite + queued cloud push.";
        await ReloadLocalAsync();
    }

    private void OnStyleControlChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_suppressStyleEvents || _selected == null) return;
        var style = _selected.ParseStyle();
        style.Paper = (PaperCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? style.Paper;
        style.Align = (AlignCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? style.Align;
        _selected.EntryKind = (KindCombo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? _selected.EntryKind;
        _selected.StyleJson = JsonSerializer.Serialize(style);
        if (!_isEditing) RenderSelected();
    }

    private async void OnFavoriteClick(object? sender, RoutedEventArgs e)
    {
        if (_selected == null) return;
        await _poesis.ToggleFavoriteAsync(_selected.Id);
        await ReloadLocalAsync();
    }

    private async void OnVeilEntryClick(object? sender, RoutedEventArgs e)
    {
        if (_selected == null) return;
        await _poesis.ToggleVeiledAsync(_selected.Id);
        await ReloadLocalAsync();
    }

    private async void OnDeleteOrRestoreClick(object? sender, RoutedEventArgs e)
    {
        if (_selected == null) return;
        if (_filter == "trash")
        {
            await _poesis.RestoreEntryAsync(_selected.Id);
            StatusText.Text = "Entry restored.";
        }
        else
        {
            await _poesis.SoftDeleteEntryAsync(_selected.Id);
            StatusText.Text = "Moved entry to Trash.";
        }
        _selected = null;
        await ReloadLocalAsync();
    }

    private async void OnPermanentDeleteClick(object? sender, RoutedEventArgs e)
    {
        if (_selected == null) return;
        await _poesis.PermanentlyDeleteEntryAsync(_selected.Id);
        _selected = null;
        StatusText.Text = "Entry permanently deleted.";
        await ReloadLocalAsync();
    }

    private async void OnEmptyTrashClick(object? sender, RoutedEventArgs e)
    {
        await _poesis.EmptyTrashAsync();
        _selected = null;
        StatusText.Text = "Trash emptied.";
        await ReloadLocalAsync();
    }

    private async void OnSyncClick(object? sender, RoutedEventArgs e)
    {
        StatusText.Text = "Syncing Poesis with Supabase...";
        await _poesis.SyncWithSupabaseAsync(force: true);
        await ReloadLocalAsync();
        StatusText.Text = $"Synced {_activeEntries.Count} entries at {DateTime.Now:HH:mm:ss}.";
    }

    private void OnVeilPeekPressed(object? sender, PointerPressedEventArgs e)
    {
        _isPeeking = true;
        VeilOverlay.IsVisible = false;
    }

    private void OnVeilPeekReleased(object? sender, PointerReleasedEventArgs e)
    {
        _isPeeking = false;
        ApplyLoreenVeil();
    }

    private void OnExportCardClick(object? sender, RoutedEventArgs e)
    {
        if (_selected == null) return;
        try
        {
            var picturesDir = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
            if (string.IsNullOrWhiteSpace(picturesDir))
                picturesDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Pictures");
            var outDir = Path.Combine(picturesDir, "PoesisCards");
            Directory.CreateDirectory(outDir);

            var safeTitle = string.Join("_", _selected.DisplayTitle.Split(Path.GetInvalidFileNameChars(), StringSplitOptions.RemoveEmptyEntries));
            if (safeTitle.Length > 40) safeTitle = safeTitle[..40];
            var outPath = Path.Combine(outDir, $"{safeTitle}_{DateTime.Now:yyyyMMdd_HHmmss}.png");

            const int width = 1080;
            const int height = 1350;
            using var surface = SKSurface.Create(new SKImageInfo(width, height));
            var canvas = surface.Canvas;

            var style = _selected.ParseStyle();
            var (c1, c2, fgHex) = style.Paper switch
            {
                "warm_parchment" => ("#F8F1E1", "#E7DAC0", "#2A2118"),
                "obsidian_gold" => ("#0A0806", "#1C160E", "#FDE68A"),
                "clean_paper" => ("#FFFFFF", "#E2E8F0", "#0F172A"),
                _ => ("#0B1120", "#1E293B", "#F1F5F9")
            };

            using (var bg = new SKPaint
            {
                Shader = SKShader.CreateLinearGradient(new SKPoint(0, 0), new SKPoint(width, height),
                    [SKColor.Parse(c1), SKColor.Parse(c2)], SKShaderTileMode.Clamp)
            })
                canvas.DrawRect(0, 0, width, height, bg);

            var fg = SKColor.Parse(fgHex);
            using var borderPaint = new SKPaint { Color = fg.WithAlpha(55), Style = SKPaintStyle.Stroke, StrokeWidth = 2f, IsAntialias = true };
            canvas.DrawRect(64, 64, width - 128, height - 128, borderPaint);

            var typeface = SKTypeface.FromFamilyName("Georgia") ?? SKTypeface.Default;
            using var titleFont = new SKFont(typeface, 48f) { Embolden = true };
            using var bodyFont = new SKFont(typeface, 30f);
            using var metaFont = new SKFont(SKTypeface.Default, 20f);
            using var paint = new SKPaint { Color = fg, IsAntialias = true };

            float y = 200f;
            canvas.DrawText(_selected.DisplayTitle, 110, y, SKTextAlign.Left, titleFont, paint);
            y += 72f;
            canvas.DrawLine(110, y, 260, y, borderPaint);
            y += 56f;

            foreach (var rawLine in _selected.Body.Replace("\r\n", "\n").Split('\n'))
            {
                if (y > height - 220) break;
                if (string.IsNullOrWhiteSpace(rawLine)) { y += 28f; continue; }
                var line = rawLine.Length > 52 ? rawLine[..50] + "…" : rawLine;
                canvas.DrawText(line, 110, y, SKTextAlign.Left, bodyFont, paint);
                y += 46f;
            }

            paint.Color = fg.WithAlpha(160);
            canvas.DrawText($"POESIS // STARDATE {_selected.Stardate} · DAYONE", 110, height - 110, SKTextAlign.Left, metaFont, paint);

            using var image = surface.Snapshot();
            using var data = image.Encode(SKEncodedImageFormat.Png, 95);
            using var fs = File.Create(outPath);
            data.SaveTo(fs);

            StatusText.Text = $"Exported Poem Card → {outPath}";
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Export failed: {ex.Message}";
        }
    }
}
