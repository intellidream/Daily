using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace Daily_WinUI.Views;

public sealed class PrismSinglePhotoEditRequest
{
    public string Title { get; init; } = "Image Editor";
    public byte[]? Bytes { get; init; }
    public string? LocalPath { get; init; }
    public string? RemoteUrl { get; init; }
}

public sealed partial class PrismImageEditorPage : Page
{
    public PrismImageEditorPage()
    {
        InitializeComponent();
    }

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        if (e.Parameter is PrismSinglePhotoEditRequest req)
        {
            await EditorControl.OpenSingleImageAsync(req);
        }
    }
}
