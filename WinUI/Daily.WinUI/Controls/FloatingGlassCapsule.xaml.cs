using System;
using Daily_WinUI.Services;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace Daily_WinUI.Controls
{
    public sealed partial class FloatingGlassCapsule : UserControl
    {
        private int _selectedTabIndex = 1;

        public event EventHandler<int>? TabSelected;

        public int SelectedTabIndex => _selectedTabIndex;

        public FloatingGlassCapsule()
        {
            this.InitializeComponent();
            this.ActualThemeChanged += (_, _) => UpdateVisualState();
            SkinManager.SkinChanged += OnSkinChanged;
            this.Unloaded += (_, _) => SkinManager.SkinChanged -= OnSkinChanged;
            UpdateVisualState();
        }

        private void OnSkinChanged(AppUiSkin _)
        {
            DispatcherQueue?.TryEnqueue(UpdateVisualState);
        }

        private void TabButton_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is string tagStr && int.TryParse(tagStr, out int index))
            {
                LcarsSoundEngine.Play(LcarsSoundEffect.Tab);
                SetSelectedTab(index);
                TabSelected?.Invoke(this, index);
            }
        }

        public void SetSelectedTab(int tabIndex)
        {
            if (tabIndex < 1 || tabIndex > 11) return;
            _selectedTabIndex = tabIndex;
            UpdateVisualState();
        }

        private void UpdateVisualState()
        {
            var isLcars = SkinManager.IsLcars;
            var palette = SkinManager.CurrentPalette;
            var lcarsFont = Application.Current.Resources.TryGetValue("LcarsFont", out var lf) ? lf as FontFamily : null;
            var defaultFont = new FontFamily("Segoe UI Variable Text");

            if (CapsuleBorder != null)
            {
                if (isLcars)
                {
                    CapsuleBorder.Background = new SolidColorBrush(Colors.Black);
                    CapsuleBorder.BorderBrush = new SolidColorBrush(palette.Primary);
                    CapsuleBorder.BorderThickness = new Thickness(2);
                    CapsuleBorder.CornerRadius = new CornerRadius(22);
                    CapsuleBorder.Translation = new System.Numerics.Vector3(0, 0, 0);
                }
                else
                {
                    if (Application.Current.Resources.TryGetValue("CapsuleBackgroundBrush", out var cbg) && cbg is Brush bg)
                        CapsuleBorder.Background = bg;
                    if (Application.Current.Resources.TryGetValue("CapsuleBorderBrush", out var cbr) && cbr is Brush br)
                        CapsuleBorder.BorderBrush = br;
                    CapsuleBorder.BorderThickness = new Thickness(1);
                    CapsuleBorder.CornerRadius = new CornerRadius(25);
                    CapsuleBorder.Translation = new System.Numerics.Vector3(0, 0, 64);
                }
            }

            var isLight = (this.ActualTheme == ElementTheme.Light);
            var activeGradient = isLcars
                ? (Brush)new SolidColorBrush(palette.Primary)
                : (Resources["ActiveTabGradientBrush"] as Brush ?? new SolidColorBrush(Color.FromArgb(0xCC, 0x00, 0x78, 0xD4)));
            var activeBorder = isLcars
                ? new SolidColorBrush(palette.Primary)
                : new SolidColorBrush(Color.FromArgb(0x99, 0x00, 0xE5, 0xFF));
            var transparentBrush = new SolidColorBrush(Colors.Transparent);
            var activeTextBrush = isLcars
                ? new SolidColorBrush(palette.TextOnBar)
                : new SolidColorBrush(Colors.White);

            var inactiveBrush = isLcars
                ? new SolidColorBrush(palette.Secondary)
                : (isLight
                    ? new SolidColorBrush(Color.FromArgb(0x99, 0x1A, 0x1A, 0x1A))
                    : new SolidColorBrush(Color.FromArgb(0xB3, 0xFF, 0xFF, 0xFF)));

            for (int i = 1; i <= 11; i++)
            {
                var button = FindName($"TabButton{i}") as Button;
                var icon = FindName($"TabIcon{i}") as FontIcon;
                var text = FindName($"TabText{i}") as TextBlock;

                if (button == null || icon == null || text == null) continue;

                bool isActive = (i == _selectedTabIndex);
                button.CornerRadius = new CornerRadius(isLcars ? 16 : 20);
                text.FontFamily = isLcars && lcarsFont != null ? lcarsFont : defaultFont;
                text.CharacterSpacing = isLcars ? 60 : 0;

                if (isActive)
                {
                    button.Background = activeGradient;
                    button.BorderBrush = activeBorder;
                    text.Visibility = Visibility.Visible;
                    text.Foreground = activeTextBrush;
                    icon.Foreground = activeTextBrush;
                }
                else
                {
                    button.Background = isLcars ? new SolidColorBrush(palette.Surface) : transparentBrush;
                    button.BorderBrush = isLcars ? new SolidColorBrush(palette.Accent) : transparentBrush;
                    text.Visibility = Visibility.Collapsed;
                    text.Foreground = inactiveBrush;
                    icon.Foreground = inactiveBrush;
                }
            }
        }
    }
}
