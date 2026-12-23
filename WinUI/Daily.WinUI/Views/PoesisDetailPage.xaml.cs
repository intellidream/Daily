using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading.Tasks;
using Daily.Models;
using Daily.Services;
using Daily_WinUI.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.SpeechRecognition;
using Windows.Storage;
using Windows.UI;

namespace Daily_WinUI.Views;

public sealed partial class PoesisDetailPage : Page
{
    private readonly IPoesisService? _poesis;
    private readonly ITagdosService? _tagdos;
    private readonly List<LocalPoesisEntry> _allEntries = new();
    private LocalPoesisEntry? _activeEntry;
    private string? _kindFilter;
    private string _voiceLocaleTag = "ro-RO";
    private bool _isZenMode;
    private bool _isRecording;
    private string _baseTextBeforeDictation = "";
    private SpeechRecognizer? _recognizer;

    public PoesisDetailPage()
    {
        InitializeComponent();
        _poesis = App.Current?.Services?.GetService<IPoesisService>();
        _tagdos = App.Current?.Services?.GetService<ITagdosService>();
    }

    private async void Page_Loaded(object sender, RoutedEventArgs e)
    {
        SkinManager.SkinChanged += OnSkinChanged;
        if (_poesis != null)
        {
            _poesis.DataChanged += OnDataChanged;
            await _poesis.InitializeAsync();
            await ReloadListAsync();
            _ = _poesis.SyncWithSupabaseAsync(false);
        }
        ApplySkinChrome();
    }

    private void Page_Unloaded(object sender, RoutedEventArgs e)
    {
        SkinManager.SkinChanged -= OnSkinChanged;
        if (_poesis != null) _poesis.DataChanged -= OnDataChanged;
        StopSpeech();
    }

    private void OnSkinChanged(AppUiSkin _) => DispatcherQueue.TryEnqueue(ApplySkinChrome);
    private void OnDataChanged(object? sender, EventArgs e) => DispatcherQueue.TryEnqueue(async () => await ReloadListAsync());

    private void ApplySkinChrome()
    {
        var isLcars = SkinManager.IsLcars;
        RootGrid.Background = new SolidColorBrush(isLcars ? Colors.Black : Color.FromArgb(255, 7, 11, 20));
        HeaderTitleText.Text = isLcars ? "PERSONAL LOG" : "Poesis";
        HeaderSubtitleText.Text = isLcars ? PoesisStardate.DisplayString(DateTime.UtcNow) : "Poetry, Prose & Journal";
        LcarsHeaderRule.Visibility = isLcars ? Visibility.Visible : Visibility.Collapsed;
        PaneDivider.Width = isLcars ? 3 : 1;
        PaneDivider.Fill = new SolidColorBrush(isLcars ? Color.FromArgb(140, 255, 153, 0) : Color.FromArgb(32, 255, 255, 255));

        if (isLcars)
        {
            PoemCardExportHost.Background = new SolidColorBrush(Colors.Black);
            PoemCardExportHost.BorderBrush = new SolidColorBrush(Color.FromArgb(140, 255, 153, 0));
        }
        else
        {
            PoemCardExportHost.Background = new SolidColorBrush(Color.FromArgb(255, 11, 16, 32));
            PoemCardExportHost.BorderBrush = new SolidColorBrush(Color.FromArgb(38, 255, 255, 255));
        }

        // Preserve original literary casing & font in BodyBox even when LCARS is active!
        var globalVeil = Daily_WinUI.Services.SettingsService.Load().IsLoreenVeilActiveForPoesis;
        var veiled = globalVeil || (_activeEntry?.IsVeiled == true);
        BodyBox.FontFamily = veiled
            ? new FontFamily("ms-appx:///Assets/Fonts/Loreen-Regular.ttf#Loreen")
            : new FontFamily("Georgia");
    }

    private async Task ReloadListAsync()
    {
        if (_poesis == null) return;
        var rows = await _poesis.GetActiveEntriesAsync();
        _allEntries.Clear();
        _allEntries.AddRange(rows);
        ApplyFilter();

        if (_activeEntry == null && _allEntries.Count > 0)
        {
            SelectEntry(_allEntries[0]);
        }
    }

    private void ApplyFilter()
    {
        var q = (SearchBox.Text ?? "").Trim().ToLowerInvariant();
        var filtered = _allEntries.Where(e =>
            (_kindFilter == null || e.EntryKind == _kindFilter) &&
            (q.Length == 0 || e.Title.ToLowerInvariant().Contains(q) || e.Body.ToLowerInvariant().Contains(q))
        ).ToList();
        EntriesListView.ItemsSource = filtered;
    }

    private void SelectEntry(LocalPoesisEntry entry)
    {
        _activeEntry = entry;
        TitleBox.Text = entry.Title;
        SubtitleBox.Text = entry.Subtitle;
        BodyBox.Text = entry.Body;
        DetailKindText.Text = entry.LcarsKindLabel;
        DetailStardateText.Text = PoesisStardate.DisplayString(entry.WrittenAtUtc);
        KindCombo.SelectedIndex = entry.EntryKind switch
        {
            "prose" => 1,
            "journal" => 2,
            _ => 0
        };
        UpdateMetrics();
        ApplySkinChrome();
    }

    private void UpdateMetrics()
    {
        var kind = GetSelectedKind();
        var body = BodyBox.Text ?? "";
        MetricsText.Text = kind == "poem"
            ? $"{PoesisFormattingEngine.CountVerses(body)} verses · {PoesisFormattingEngine.ComputeStanzaCount(body)} stanzas"
            : $"{PoesisFormattingEngine.ComputeWordCount(body)} words";
    }

    private string GetSelectedKind() => KindCombo.SelectedIndex switch
    {
        1 => "prose",
        2 => "journal",
        _ => "poem"
    };

    private void EntriesListView_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (EntriesListView.SelectedItem is LocalPoesisEntry entry)
        {
            SelectEntry(entry);
        }
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e) => ApplyFilter();
    private void FilterAll_Click(object sender, RoutedEventArgs e) { _kindFilter = null; ApplyFilter(); }
    private void FilterPoem_Click(object sender, RoutedEventArgs e) { _kindFilter = "poem"; ApplyFilter(); }
    private void FilterProse_Click(object sender, RoutedEventArgs e) { _kindFilter = "prose"; ApplyFilter(); }
    private void FilterJournal_Click(object sender, RoutedEventArgs e) { _kindFilter = "journal"; ApplyFilter(); }

    private void KindCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_activeEntry != null)
        {
            _activeEntry.EntryKind = GetSelectedKind();
            DetailKindText.Text = _activeEntry.LcarsKindLabel;
            UpdateMetrics();
        }
    }

    private void BodyBox_TextChanged(object sender, TextChangedEventArgs e) => UpdateMetrics();
    private void AddLine_Click(object sender, RoutedEventArgs e) { BodyBox.Text += "\n"; }
    private void AddStanza_Click(object sender, RoutedEventArgs e) { BodyBox.Text += "\n\n"; }

    private void ZenButton_Click(object sender, RoutedEventArgs e)
    {
        _isZenMode = !_isZenMode;
        ListColumnDef.Width = _isZenMode ? new GridLength(0) : new GridLength(320);
        PaneDivider.Visibility = _isZenMode ? Visibility.Collapsed : Visibility.Visible;
        ZenButton.Content = _isZenMode ? "List" : "Focus";
    }

    private async void SyncButton_Click(object sender, RoutedEventArgs e)
    {
        if (_poesis == null) return;
        ShowStatus("Syncing...");
        await _poesis.SyncWithSupabaseAsync(true);
        await ReloadListAsync();
        ShowStatus("Synced");
    }

    private void NewEntryButton_Click(object sender, RoutedEventArgs e)
    {
        var now = DateTime.UtcNow.ToString("O");
        var entry = new LocalPoesisEntry
        {
            EntryKind = _kindFilter ?? "poem",
            Language = _voiceLocaleTag.StartsWith("en") ? "en" : "ro",
            WrittenAtIso = now,
            CreatedAtIso = now,
            UpdatedAtIso = now
        };
        SelectEntry(entry);
        BodyBox.Focus(FocusState.Programmatic);
    }

    private async void SaveButton_Click(object sender, RoutedEventArgs e)
    {
        if (_poesis == null) return;
        _activeEntry ??= new LocalPoesisEntry();
        _activeEntry.Title = TitleBox.Text ?? "";
        _activeEntry.Subtitle = SubtitleBox.Text ?? "";
        _activeEntry.Body = BodyBox.Text ?? "";
        _activeEntry.EntryKind = GetSelectedKind();
        _activeEntry.IsDraft = false;
        await _poesis.UpsertEntryAsync(_activeEntry, immediatePush: true);
        await ReloadListAsync();
        ShowStatus("Saved locally & queued for sync");
    }

    private async void ToggleVeilButton_Click(object sender, RoutedEventArgs e)
    {
        if (_activeEntry == null || _poesis == null) return;
        await _poesis.ToggleVeiledAsync(_activeEntry.Id);
        _activeEntry.IsVeiled = !_activeEntry.IsVeiled;
        ApplySkinChrome();
    }

    private async void DeleteButton_Click(object sender, RoutedEventArgs e)
    {
        if (_activeEntry == null || _poesis == null) return;
        await _poesis.SoftDeleteEntryAsync(_activeEntry.Id);
        _activeEntry = null;
        TitleBox.Text = "";
        SubtitleBox.Text = "";
        BodyBox.Text = "";
        await ReloadListAsync();
        ShowStatus("Moved to Trash");
    }

    private async void SendTagdosButton_Click(object sender, RoutedEventArgs e)
    {
        if (_tagdos == null || _activeEntry == null) return;
        await _tagdos.CreateQuickNoteAsync(_activeEntry.DisplayTitle, BodyBox.Text ?? "");
        ShowStatus("Sent to TagDoS Notes");
    }

    private async void ExportCardButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var rtb = new RenderTargetBitmap();
            await rtb.RenderAsync(PoemCardExportHost);
            var pixels = await rtb.GetPixelsAsync();
            var folder = await KnownFolders.PicturesLibrary.CreateFolderAsync("PoesisCards", CreationCollisionOption.OpenIfExists);
            var file = await folder.CreateFileAsync($"Poesis_{DateTime.Now:yyyyMMdd_HHmmss}.png", CreationCollisionOption.GenerateUniqueName);
            using var stream = await file.OpenAsync(FileAccessMode.ReadWrite);
            var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, stream);
            encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, (uint)rtb.PixelWidth, (uint)rtb.PixelHeight, 96, 96, pixels.ToArray());
            await encoder.FlushAsync();
            ShowStatus($"Saved Poem Card → Pictures\\PoesisCards\\{file.Name}");
        }
        catch (Exception ex)
        {
            ShowStatus($"Export failed: {ex.Message}");
        }
    }

    private void LangToggleButton_Click(object sender, RoutedEventArgs e)
    {
        _voiceLocaleTag = _voiceLocaleTag.StartsWith("en") ? "ro-RO" : "en-US";
        LangToggleButton.Content = _voiceLocaleTag.StartsWith("en") ? "EN" : "RO";
    }

    private async void DictateButton_Click(object sender, RoutedEventArgs e)
    {
        if (_isRecording)
        {
            StopSpeech();
            return;
        }

        // Windows WinRT SpeechRecognizer lacks offline ro-RO packs on Windows 11;
        // guide cleanly to native Windows 11 Voice Typing (Win+H) instead of throwing 0x80045509!
        var supported = SpeechRecognizer.SupportedTopicLanguages
            .FirstOrDefault(l => l.LanguageTag.StartsWith(_voiceLocaleTag[..2], StringComparison.OrdinalIgnoreCase));

        if (supported == null)
        {
            BodyBox.Focus(FocusState.Programmatic);
            VoiceStatusText.Text = $"Press Win+H for native Windows 11 {_voiceLocaleTag} Voice Typing";
            return;
        }

        try
        {
            _baseTextBeforeDictation = (BodyBox.Text ?? "").TrimEnd();
            _recognizer = new SpeechRecognizer(supported);
            await _recognizer.CompileConstraintsAsync();
            _recognizer.ContinuousRecognitionSession.ResultGenerated += (_, args) =>
            {
                var raw = args.Result?.Text?.Trim();
                if (string.IsNullOrEmpty(raw)) return;
                var cmds = VoiceCommandsCheck.IsChecked == true;
                var processed = PoesisFormattingEngine.ProcessVoiceTranscript(raw, cmds);
                DispatcherQueue.TryEnqueue(() =>
                {
                    var sep = GetSelectedKind() == "poem" ? "\n" : " ";
                    BodyBox.Text = string.IsNullOrEmpty(_baseTextBeforeDictation)
                        ? processed
                        : $"{_baseTextBeforeDictation}{sep}{processed}";
                    _baseTextBeforeDictation = BodyBox.Text;
                });
            };
            _isRecording = true;
            DictateButton.Content = "Stop";
            VoiceStatusText.Text = $"Listening ({supported.LanguageTag})...";
            await _recognizer.ContinuousRecognitionSession.StartAsync();
        }
        catch
        {
            StopSpeech();
            BodyBox.Focus(FocusState.Programmatic);
            VoiceStatusText.Text = "Press Win+H to use Windows 11 Voice Typing";
        }
    }

    private void StopSpeech()
    {
        _isRecording = false;
        DictateButton.Content = "Dictate";
        VoiceStatusText.Text = "";
        try { _recognizer?.Dispose(); } catch { }
        _recognizer = null;
    }

    private void ShowStatus(string msg)
    {
        StatusToastText.Text = msg;
    }
}
