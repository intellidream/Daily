using System;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using Daily_WinUI.Services;

namespace Daily_WinUI.Views;

public sealed partial class AboutPage : Page
{
    public AboutPage()
    {
        InitializeComponent();
        Loaded += AboutPage_Loaded;
        Unloaded += AboutPage_Unloaded;
    }

    private void AboutPage_Loaded(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
    {
        SkinManager.SkinChanged -= OnSkinChanged;
        SkinManager.SkinChanged += OnSkinChanged;
        ApplyLogo();
        try
        {
            var v = Windows.ApplicationModel.Package.Current.Id.Version;
            VersionText.Text = $"Version {v.Major}.{v.Minor}.{v.Build}";
        }
        catch
        {
            // Unpackaged / debug — fall back to assembly version
            var asm = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;
            VersionText.Text = asm is not null
                ? $"Version {asm.Major}.{asm.Minor}.{asm.Build}"
                : "Version 1.0.0";
        }

        CopyrightText.Text = $"© {System.DateTime.Now.Year} Intellidream. All rights reserved.";
    }

    private void AboutPage_Unloaded(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
    {
        SkinManager.SkinChanged -= OnSkinChanged;
    }

    private void OnSkinChanged(AppUiSkin _)
    {
        DispatcherQueue?.TryEnqueue(ApplyLogo);
    }

    private void ApplyLogo()
    {
        if (AppIconImage == null) return;
        AppIconImage.Source = new BitmapImage(new Uri(SkinManager.GetOrbitLogo256Uri()))
        {
            DecodePixelWidth = 256,
            DecodePixelHeight = 256
        };
    }
}
