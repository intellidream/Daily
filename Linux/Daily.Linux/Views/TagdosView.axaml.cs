using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Daily.Linux.Services;
using Daily.Models;
using Daily.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Daily.Linux.Views;

public partial class TagdosView : UserControl
{
    private readonly ITagdosService _tagdos;
    private readonly LinuxDBusService _dbus;

    private bool _showingNotes;
    private bool _peeking;
    private List<TagDoStream> _streams = [];
    private List<TagDoQuickNote> _notes = [];
    private TagDoStream? _selectedStream;
    private TagDoQuickNote? _selectedNote;
    private bool _populating;

    public TagdosView()
    {
        InitializeComponent();
        _tagdos = App.Services.GetRequiredService<ITagdosService>();
        _dbus = App.Services.GetRequiredService<LinuxDBusService>();
        _tagdos.DataChanged += (_, _) => Dispatcher.UIThread.Post(() => _ = LoadAsync());
        ApplyLoreenVeil();
    }

    public void ApplySkin(AppUiSkin skin)
    {
        var cards = new[] { ListCard, EditorCard };
        if (skin.IsLcars())
        {
            var p = LcarsPalette.ForSkin(skin);
            foreach (var c in cards)
            {
                c.Classes.Remove("glassCard");
                if (!c.Classes.Contains("lcarsCard")) c.Classes.Add("lcarsCard");
                c.BorderBrush = new SolidColorBrush(p.Primary);
            }
            if (Application.Current?.Resources["LcarsFont"] is FontFamily f)
                TitleText.FontFamily = f;
            TitleText.Text = "OPERATIONS // TAGDOS & NOTES";
        }
        else
        {
            foreach (var c in cards)
            {
                c.Classes.Remove("lcarsCard");
                if (!c.Classes.Contains("glassCard")) c.Classes.Add("glassCard");
                c.BorderBrush = new SolidColorBrush(Color.Parse("#32FFFFFF"));
            }
            TitleText.FontFamily = FontFamily.Default;
            TitleText.Text = "TagDoS & Notes";
        }
    }

    public void ApplyLoreenVeil()
    {
        var s = LinuxSettingsService.Load();
        var veilFont = Application.Current?.Resources["LoreenFont"] as FontFamily;
        var veilActive = s.IsLoreenVeilActive && !_peeking && veilFont != null;
        var veilStreams = veilActive && s.LoreenVeilApplyToTagdos;
        var veilNotes = veilActive && s.LoreenVeilApplyToNotes;

        var useVeil = _showingNotes ? veilNotes : veilStreams;
        ItemTitleBox.FontFamily = useVeil ? veilFont! : FontFamily.Default;
        ParsedPreviewText.FontFamily = veilStreams ? veilFont! : FontFamily.Default;
        RawDslBox.FontFamily = veilStreams ? veilFont! : new FontFamily("monospace");
        MemosBox.FontFamily = veilStreams ? veilFont! : FontFamily.Default;
        NoteContentBox.FontFamily = veilNotes ? veilFont! : FontFamily.Default;
        ItemsList.FontFamily = useVeil ? veilFont! : FontFamily.Default;
    }

    public async Task LoadAsync()
    {
        _populating = true;
        try
        {
            _streams = await _tagdos.GetStreamsAsync();
            _notes = await _tagdos.GetQuickNotesAsync();

            StreamEditorPanel.IsVisible = !_showingNotes;
            NoteEditorPanel.IsVisible = _showingNotes;
            ReminderBtn.IsVisible = !_showingNotes;

            if (_showingNotes)
            {
                ItemsList.ItemsSource = _notes.Select(n => (n.IsPinned ? "📌 " : "") + (string.IsNullOrWhiteSpace(n.Title) ? "Untitled Note" : n.Title)).ToList();
                var idx = _selectedNote != null ? _notes.FindIndex(n => n.Id == _selectedNote.Id) : (_notes.Count > 0 ? 0 : -1);
                ItemsList.SelectedIndex = idx;
                ShowNote(idx >= 0 ? _notes[idx] : null);
                StatusText.Text = $"{_notes.Count} Quick Notes";
            }
            else
            {
                ItemsList.ItemsSource = _streams.Select(s => string.IsNullOrWhiteSpace(s.DisplayTitle) ? $"Stream #{s.OrderIndex + 1}" : s.DisplayTitle).ToList();
                var idx = _selectedStream != null ? _streams.FindIndex(s => s.Id == _selectedStream.Id) : (_streams.Count > 0 ? 0 : -1);
                ItemsList.SelectedIndex = idx;
                ShowStream(idx >= 0 ? _streams[idx] : null);
                StatusText.Text = $"{_streams.Count} TagDoS Streams";
            }

            ApplyLoreenVeil();
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Load warning: {ex.Message}";
        }
        finally
        {
            _populating = false;
        }
    }

    private void ShowStream(TagDoStream? stream)
    {
        _selectedStream = stream;
        if (stream == null)
        {
            ItemTitleBox.Text = "";
            RawDslBox.Text = "";
            MemosBox.Text = "";
            ParsedPreviewText.Text = "No stream selected. Click '+ New' to create one.";
            return;
        }
        ItemTitleBox.Text = stream.DisplayTitle;
        RawDslBox.Text = stream.RawText;
        MemosBox.Text = stream.ActiveMemos;

        var clusters = stream.Clusters;
        if (clusters.Count == 0)
        {
            ParsedPreviewText.Text = "(No parsed pills yet)";
            return;
        }
        ParsedPreviewText.Text = string.Join("  ·  ", clusters.Select(c =>
            string.Join(" / ", c.Pills.Select(p => (p.IsCompleted ? "✓" : "") + p.Text))));
    }

    private void ShowNote(TagDoQuickNote? note)
    {
        _selectedNote = note;
        if (note == null)
        {
            ItemTitleBox.Text = "";
            NoteContentBox.Text = "";
            NotePinnedCheck.IsChecked = false;
            return;
        }
        ItemTitleBox.Text = note.Title;
        NoteContentBox.Text = note.Content;
        NotePinnedCheck.IsChecked = note.IsPinned;
    }

    private void OnItemSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_populating) return;
        var idx = ItemsList.SelectedIndex;
        if (idx < 0) return;

        if (_showingNotes && idx < _notes.Count) ShowNote(_notes[idx]);
        else if (!_showingNotes && idx < _streams.Count) ShowStream(_streams[idx]);
    }

    private async void OnModeStreamsClick(object? sender, RoutedEventArgs e) { _showingNotes = false; await LoadAsync(); }
    private async void OnModeNotesClick(object? sender, RoutedEventArgs e) { _showingNotes = true; await LoadAsync(); }

    private void OnPeekDown(object? sender, PointerPressedEventArgs e) { _peeking = true; ApplyLoreenVeil(); }
    private void OnPeekUp(object? sender, PointerReleasedEventArgs e) { _peeking = false; ApplyLoreenVeil(); }

    private async void OnNewItemClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            if (_showingNotes)
            {
                _selectedNote = await _tagdos.CreateQuickNoteAsync("New Note", "");
            }
            else
            {
                _selectedStream = await _tagdos.CreateStreamAsync($"Stream {_streams.Count + 1}", "");
            }
            LinuxLcarsSoundEngine.Play(LcarsSoundEffect.Confirm);
            await LoadAsync();
        }
        catch (Exception ex) { StatusText.Text = $"Create error: {ex.Message}"; }
    }

    private async void OnSaveClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            if (_showingNotes)
            {
                if (_selectedNote == null) return;
                _selectedNote.Title = ItemTitleBox.Text ?? "";
                _selectedNote.Content = NoteContentBox.Text ?? "";
                _selectedNote.IsPinned = NotePinnedCheck.IsChecked == true;
                await _tagdos.UpdateQuickNoteAsync(_selectedNote);
            }
            else
            {
                if (_selectedStream == null) return;
                await _tagdos.UpdateStreamTitleAsync(_selectedStream.Id, ItemTitleBox.Text);
                await _tagdos.UpdateStreamRawTextAsync(_selectedStream.Id, RawDslBox.Text ?? "");
                await _tagdos.UpdateStreamMemosAsync(_selectedStream.Id, MemosBox.Text ?? "", _selectedStream.AttachmentsJson);
            }
            LinuxLcarsSoundEngine.Play(LcarsSoundEffect.Confirm);
            StatusText.Text = $"Saved & queued sync at {DateTime.Now:HH:mm:ss}";
            await LoadAsync();
        }
        catch (Exception ex) { StatusText.Text = $"Save error: {ex.Message}"; }
    }

    private async void OnDeleteClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            if (_showingNotes && _selectedNote != null)
            {
                await _tagdos.DeleteQuickNoteAsync(_selectedNote.Id);
                _selectedNote = null;
            }
            else if (!_showingNotes && _selectedStream != null)
            {
                await _tagdos.DeleteStreamAsync(_selectedStream.Id);
                _selectedStream = null;
            }
            LinuxLcarsSoundEngine.Play(LcarsSoundEffect.Back);
            await LoadAsync();
        }
        catch (Exception ex) { StatusText.Text = $"Delete error: {ex.Message}"; }
    }

    private async void OnReminderClick(object? sender, RoutedEventArgs e)
    {
        if (_selectedStream == null) return;
        var title = string.IsNullOrWhiteSpace(_selectedStream.DisplayTitle) ? "TagDoS Reminder" : _selectedStream.DisplayTitle;
        var (ok, detail) = await _dbus.SendNotificationAsync($"Reminder: {title}", _selectedStream.RawText.Length > 120 ? _selectedStream.RawText[..120] + "…" : _selectedStream.RawText);
        StatusText.Text = ok ? $"Notification sent: {detail}" : detail;
    }

    private async void OnSyncClick(object? sender, RoutedEventArgs e)
    {
        StatusText.Text = "Syncing TagDoS...";
        try
        {
            await _tagdos.SyncWithRemoteAsync();
            await LoadAsync();
            StatusText.Text = $"Synced at {DateTime.Now:HH:mm:ss}";
        }
        catch (Exception ex) { StatusText.Text = $"Sync warning: {ex.Message}"; }
    }
}
