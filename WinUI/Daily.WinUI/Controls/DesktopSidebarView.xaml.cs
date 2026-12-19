using System;
using Daily_WinUI.Services;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace Daily_WinUI.Controls
{
    public sealed partial class DesktopSidebarView : UserControl
    {
        private int _selectedTabIndex = 1;

        public event EventHandler<int>? TabSelected;
        public event EventHandler? CollapseRequested;
        public event EventHandler? SettingsRequested;
        public event EventHandler? FeedbackRequested;

        public int SelectedTabIndex => _selectedTabIndex;

        public DesktopSidebarView()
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

        private void CollapseSidebarButton_Click(object sender, RoutedEventArgs e)
        {
            LcarsSoundEngine.Play(LcarsSoundEffect.Tap);
            CollapseRequested?.Invoke(this, EventArgs.Empty);
        }

        private void SidebarItem_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is string tagStr && int.TryParse(tagStr, out int index))
            {
                LcarsSoundEngine.Play(LcarsSoundEffect.Tab);
                SetSelectedTab(index);
                TabSelected?.Invoke(this, index);
            }
        }

        private void SidebarFeedbackButton_Click(object sender, RoutedEventArgs e)
        {
            LcarsSoundEngine.Play(LcarsSoundEffect.Tap);
            FeedbackRequested?.Invoke(this, EventArgs.Empty);
        }

        private void SidebarSettingsButton_Click(object sender, RoutedEventArgs e)
        {
            LcarsSoundEngine.Play(LcarsSoundEffect.Tap);
            SettingsRequested?.Invoke(this, EventArgs.Empty);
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

            var isLight = (this.ActualTheme == ElementTheme.Light);
            var activeBg = isLcars
                ? (Brush)new SolidColorBrush(palette.Primary)
                : (Resources["SidebarActiveTabBrush"] as Brush ?? new SolidColorBrush(Color.FromArgb(0x40, 0x00, 0x78, 0xD4)));
            var transparentBrush = new SolidColorBrush(Colors.Transparent);
            var activeIconBrush = isLcars
                ? new SolidColorBrush(palette.TextOnBar)
                : new SolidColorBrush(Color.FromArgb(0xFF, 0x00, 0xE5, 0xFF));

            var fgBrush = isLcars
                ? new SolidColorBrush(palette.TextOnBar)
                : (isLight
                    ? new SolidColorBrush(Color.FromArgb(0xFF, 0x1A, 0x1A, 0x1A))
                    : new SolidColorBrush(Colors.White));

            var mutedBrush = isLcars
                ? new SolidColorBrush(palette.Secondary)
                : (isLight
                    ? new SolidColorBrush(Color.FromArgb(0xBB, 0x1A, 0x1A, 0x1A))
                    : new SolidColorBrush(Color.FromArgb(0x99, 0xFF, 0xFF, 0xFF)));

            Color[] lcarsAccents =
            {
                palette.Primary, palette.Secondary, palette.Accent, palette.Info, palette.Highlight
            };

            for (int i = 1; i <= 11; i++)
            {
                var item = FindName($"SidebarItem{i}") as Button;
                var icon = FindName($"SidebarIcon{i}") as FontIcon;
                var text = FindName($"SidebarText{i}") as TextBlock;

                if (item == null || icon == null || text == null) continue;

                bool isActive = (i == _selectedTabIndex);
                item.CornerRadius = new CornerRadius(isLcars ? 18 : 8);
                text.FontFamily = isLcars && lcarsFont != null ? lcarsFont : defaultFont;
                text.CharacterSpacing = isLcars ? 50 : 0;

                if (isActive)
                {
                    item.Background = activeBg;
                    item.BorderThickness = new Thickness(0);
                    icon.Foreground = activeIconBrush;
                    text.Foreground = fgBrush;
                    text.FontWeight = Microsoft.UI.Text.FontWeights.Bold;
                }
                else
                {
                    item.Background = isLcars ? new SolidColorBrush(palette.Surface) : transparentBrush;
                    item.BorderBrush = isLcars ? new SolidColorBrush(lcarsAccents[(i - 1) % lcarsAccents.Length]) : transparentBrush;
                    item.BorderThickness = isLcars ? new Thickness(6, 0, 0, 0) : new Thickness(0);
                    icon.Foreground = isLcars ? new SolidColorBrush(lcarsAccents[(i - 1) % lcarsAccents.Length]) : mutedBrush;
                    text.Foreground = mutedBrush;
                    text.FontWeight = Microsoft.UI.Text.FontWeights.Normal;
                }
            }
        }
    }
}
