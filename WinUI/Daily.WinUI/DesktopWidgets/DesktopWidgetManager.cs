using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Windowing;
using Windows.Graphics;
using Daily_WinUI.Services;

namespace Daily_WinUI.DesktopWidgets
{
    public sealed class DesktopWidgetManager
    {
        public static DesktopWidgetManager Instance { get; } = new();

        private readonly List<DesktopWidgetWindow> _activeWidgets = new();
        public IReadOnlyList<DesktopWidgetWindow> ActiveWidgets => _activeWidgets;

        public event EventHandler? StateChanged;

        public bool AreWidgetsVisible
        {
            get
            {
                if (!WidgetsHostIpc.IsRunningInHostProcess && WidgetsHostIpc.IsHostAvailable())
                {
                    return SettingsService.Load().DesktopWidgetsEnabled && WidgetsHostIpc.IsHostRunning();
                }
                return _activeWidgets.Count > 0 && _activeWidgets.Any(w => !w.IsExplicitlyHidden && w.AppWindow.IsVisible);
            }
        }

        private bool _isInitialized = false;

        private DesktopWidgetManager() { }

        private void NotifyStateChanged()
        {
            try
            {
                StateChanged?.Invoke(this, EventArgs.Empty);
            }
            catch { }
        }

        public void Initialize()
        {
            if (_isInitialized) return;
            _isInitialized = true;

            try
            {
                var settings = SettingsService.Load();

                // If running in main app (Daily.WinUI) and host process executable is available,
                // delegate widget hosting to the standalone Daily.WidgetsHost micro-process.
                if (!WidgetsHostIpc.IsRunningInHostProcess && WidgetsHostIpc.IsHostAvailable())
                {
                    if (settings.DesktopWidgetsEnabled)
                    {
                        WidgetsHostIpc.EnsureHostRunning();
                    }
                    return;
                }

                if (!settings.DesktopWidgetsEnabled)
                {
                    return;
                }

                LoadWidgets();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[DesktopWidgetManager] Initialize error: {ex}");
            }
        }

        private void LoadWidgets()
        {
            List<DesktopWidgetModel>? models = null;
            var settings = SettingsService.Load();
            string? json = settings.DesktopWidgetsConfigJson;

            if (!string.IsNullOrWhiteSpace(json))
            {
                try
                {
                    models = JsonSerializer.Deserialize<List<DesktopWidgetModel>>(json);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[DesktopWidgetManager] Error deserializing config: {ex.Message}");
                }
            }

            if (models == null || models.Count == 0)
            {
                models = CreateDefaultWidgets();
            }

            bool migrated = false;
            foreach (var model in models)
            {
                // Auto-migrate legacy Acrylic widgets to MicaAlt for crisp, artifact-free Liquid Glass
                if (model.Backdrop == DesktopBackdropType.Acrylic)
                {
                    model.Backdrop = DesktopBackdropType.MicaAlt;
                    migrated = true;
                }

                // Auto-migrate legacy 0.95 opacity to 1.0 default so 100% Solid Glass checkmark is always clean
                if (model.Opacity >= 0.93 && model.Opacity <= 0.99)
                {
                    model.Opacity = 1.0;
                    migrated = true;
                }

                SpawnWidgetWindow(model);
            }

            if (migrated)
            {
                SaveConfiguration();
            }

            NotifyStateChanged();
        }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
        [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
        private static extern bool SystemParametersInfo(uint uiAction, uint uiParam, out RECT pvParam, uint fWinIni);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern uint GetDpiForSystem();

        private const uint SPI_GETWORKAREA = 0x0030;

        public static double GetDesktopDpiScale()
        {
            try
            {
                uint dpi = GetDpiForSystem();
                if (dpi > 0)
                {
                    return (double)dpi / 96.0;
                }
            }
            catch { }
            return 1.0;
        }

        public static RectInt32 GetDesktopWorkArea()
        {
            try
            {
                if (SystemParametersInfo(SPI_GETWORKAREA, 0, out RECT r, 0))
                {
                    int w = r.Right - r.Left;
                    int h = r.Bottom - r.Top;
                    if (w > 200 && h > 200)
                    {
                        return new RectInt32(r.Left, r.Top, w, h);
                    }
                }
            }
            catch { }

            var displayArea = DisplayArea.Primary;
            return displayArea?.WorkArea ?? new RectInt32(0, 0, 1382, 728);
        }

        public static void ClampModelToWorkArea(DesktopWidgetModel model, RectInt32 workArea)
        {
            double scale = GetDesktopDpiScale();
            int widgetWidth = (int)((model.Size == DesktopWidgetSize.Small ? 170 : 360) * scale);
            int widgetHeight = (int)((model.Size == DesktopWidgetSize.Large ? 360 : 170) * scale);

            int maxX = workArea.X + workArea.Width - widgetWidth - (int)(16 * scale);
            int maxY = workArea.Y + workArea.Height - widgetHeight - (int)(16 * scale);

            if (model.X > maxX) model.X = Math.Max(workArea.X + (int)(16 * scale), maxX);
            if (model.X < workArea.X) model.X = workArea.X + (int)(16 * scale);
            if (model.Y > maxY) model.Y = Math.Max(workArea.Y + (int)(16 * scale), maxY);
            if (model.Y < workArea.Y) model.Y = workArea.Y + (int)(16 * scale);
        }

        private List<DesktopWidgetModel> CreateDefaultWidgets()
        {
            var list = new List<DesktopWidgetModel>();
            var workArea = GetDesktopWorkArea();
            double scale = GetDesktopDpiScale();

            int mediumWidth = (int)(360 * scale);
            int smallWidth = (int)(170 * scale);
            int mediumHeight = (int)(170 * scale);
            int smallHeight = (int)(170 * scale);
            int padding = (int)(24 * scale);
            int gap = (int)(12 * scale);

            // Place on the right side of the desktop wallpaper with 24pt padding
            int rightX = Math.Max(padding, workArea.X + workArea.Width - mediumWidth - padding);
            int startY = workArea.Y + padding;

            // 1. Combined Widget (Medium)
            list.Add(new DesktopWidgetModel
            {
                Type = DesktopWidgetType.Combined,
                Size = DesktopWidgetSize.Medium,
                X = rightX,
                Y = startY,
                IsLocked = false
            });

            // 2. Bubbles Widget (Small) & Smokes Widget (Small) side-by-side
            list.Add(new DesktopWidgetModel
            {
                Type = DesktopWidgetType.Bubbles,
                Size = DesktopWidgetSize.Small,
                X = rightX,
                Y = startY + mediumHeight + gap,
                IsLocked = false
            });

            list.Add(new DesktopWidgetModel
            {
                Type = DesktopWidgetType.Smokes,
                Size = DesktopWidgetSize.Small,
                X = rightX + smallWidth + gap,
                Y = startY + mediumHeight + gap,
                IsLocked = false
            });

            // 3. Money Widget (Medium)
            list.Add(new DesktopWidgetModel
            {
                Type = DesktopWidgetType.Money,
                Size = DesktopWidgetSize.Medium,
                X = rightX,
                Y = startY + mediumHeight + gap + smallHeight + gap,
                IsLocked = false
            });

            return list;
        }

        private DesktopWidgetWindow SpawnWidgetWindow(DesktopWidgetModel model)
        {
            var workArea = GetDesktopWorkArea();
            ClampModelToWorkArea(model, workArea);

            var window = new DesktopWidgetWindow(model);
            _activeWidgets.Add(window);

            App.Current.RegisterSecondaryWindow(window);

            window.Closed += (s, e) =>
            {
                _activeWidgets.Remove(window);
                NotifyStateChanged();
            };

            window.Activate();
            return window;
        }

        public void AddWidget(DesktopWidgetType type, DesktopWidgetSize size, int x, int y)
        {
            if (!WidgetsHostIpc.IsRunningInHostProcess && WidgetsHostIpc.IsHostAvailable())
            {
                WidgetsHostIpc.EnsureHostRunning();
                _ = WidgetsHostIpc.SendCommandAsync($"add:{type}:{size}:{x}:{y}");
                NotifyStateChanged();
                return;
            }

            var dq = App.Current?.DispatcherQueue;
            if (dq != null && !dq.HasThreadAccess)
            {
                dq.TryEnqueue(() => AddWidget(type, size, x, y));
                return;
            }

            // Ensure widgets are enabled in settings
            var settings = SettingsService.Load();
            if (!settings.DesktopWidgetsEnabled)
            {
                settings.DesktopWidgetsEnabled = true;
                SettingsService.Save(settings);
            }

            // Cascade default spawn coordinates so multiple added widgets don't overlap identically
            if (x <= 200 && y <= 200)
            {
                double scale = GetDesktopDpiScale();
                var workArea = GetDesktopWorkArea();
                int step = (int)(28 * scale) * (_activeWidgets.Count % 6);
                x = workArea.X + (int)(120 * scale) + step;
                y = workArea.Y + (int)(100 * scale) + step;
            }

            var model = new DesktopWidgetModel
            {
                Type = type,
                Size = size,
                X = x,
                Y = y,
                IsLocked = settings.DesktopWidgetsLocked
            };

            var window = SpawnWidgetWindow(model);
            window.IsExplicitlyHidden = false;
            window.AppWindow.Show();
            window.SendToBottom();

            SaveConfiguration();
            NotifyStateChanged();
        }

        public void RemoveWidget(DesktopWidgetWindow window)
        {
            var dq = App.Current?.DispatcherQueue;
            if (dq != null && !dq.HasThreadAccess)
            {
                dq.TryEnqueue(() => RemoveWidget(window));
                return;
            }

            _activeWidgets.Remove(window);
            try
            {
                window.Close();
            }
            catch { }

            SaveConfiguration();
            NotifyStateChanged();
        }

        public void SaveConfiguration()
        {
            try
            {
                var settings = SettingsService.Load();
                var models = _activeWidgets.Select(w => w.Model).ToList();
                string json = JsonSerializer.Serialize(models, new JsonSerializerOptions { WriteIndented = true });
                settings.DesktopWidgetsConfigJson = json;
                SettingsService.Save(settings);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[DesktopWidgetManager] SaveConfiguration error: {ex.Message}");
            }
        }

        public void ShowAll()
        {
            if (!WidgetsHostIpc.IsRunningInHostProcess && WidgetsHostIpc.IsHostAvailable())
            {
                var settings = SettingsService.Load();
                settings.DesktopWidgetsEnabled = true;
                SettingsService.Save(settings);
                WidgetsHostIpc.EnsureHostRunning();
                _ = WidgetsHostIpc.SendCommandAsync("show_all");
                NotifyStateChanged();
                return;
            }

            var dq = App.Current?.DispatcherQueue;
            if (dq != null && !dq.HasThreadAccess)
            {
                dq.TryEnqueue(ShowAll);
                return;
            }

            var s = SettingsService.Load();
            s.DesktopWidgetsEnabled = true;
            SettingsService.Save(s);

            if (_activeWidgets.Count == 0)
            {
                LoadWidgets();
            }

            foreach (var w in _activeWidgets)
            {
                w.IsExplicitlyHidden = false;
                w.AppWindow.Show();
                w.SendToBottom();
            }

            NotifyStateChanged();
        }

        public void HideAll()
        {
            if (!WidgetsHostIpc.IsRunningInHostProcess && WidgetsHostIpc.IsHostAvailable())
            {
                var settings = SettingsService.Load();
                settings.DesktopWidgetsEnabled = false;
                SettingsService.Save(settings);
                _ = WidgetsHostIpc.SendCommandAsync("hide_all");
                NotifyStateChanged();
                return;
            }

            var dq = App.Current?.DispatcherQueue;
            if (dq != null && !dq.HasThreadAccess)
            {
                dq.TryEnqueue(HideAll);
                return;
            }

            var s = SettingsService.Load();
            s.DesktopWidgetsEnabled = false;
            SettingsService.Save(s);

            foreach (var w in _activeWidgets)
            {
                w.IsExplicitlyHidden = true;
                w.AppWindow.Hide();
            }

            NotifyStateChanged();
        }

        public void ToggleVisibility()
        {
            var dq = App.Current?.DispatcherQueue;
            if (dq != null && !dq.HasThreadAccess)
            {
                dq.TryEnqueue(ToggleVisibility);
                return;
            }

            if (AreWidgetsVisible)
            {
                HideAll();
            }
            else
            {
                ShowAll();
            }
        }

        public void SetAllLocked(bool locked)
        {
            if (!WidgetsHostIpc.IsRunningInHostProcess && WidgetsHostIpc.IsHostAvailable())
            {
                var settings = SettingsService.Load();
                settings.DesktopWidgetsLocked = locked;
                SettingsService.Save(settings);
                _ = WidgetsHostIpc.SendCommandAsync(locked ? "lock" : "unlock");
                NotifyStateChanged();
                return;
            }

            var dq = App.Current?.DispatcherQueue;
            if (dq != null && !dq.HasThreadAccess)
            {
                dq.TryEnqueue(() => SetAllLocked(locked));
                return;
            }

            var s = SettingsService.Load();
            s.DesktopWidgetsLocked = locked;
            SettingsService.Save(s);

            foreach (var w in _activeWidgets)
            {
                w.Model.IsLocked = locked;
                w.UpdateLockVisuals();
            }
            SaveConfiguration();
            NotifyStateChanged();
        }

        public void RefreshAllWidgets()
        {
            if (!WidgetsHostIpc.IsRunningInHostProcess && WidgetsHostIpc.IsHostAvailable())
            {
                _ = WidgetsHostIpc.SendCommandAsync("refresh");
                return;
            }

            var dq = App.Current?.DispatcherQueue;
            if (dq != null && !dq.HasThreadAccess)
            {
                dq.TryEnqueue(RefreshAllWidgets);
                return;
            }

            foreach (var w in _activeWidgets)
            {
                w.RefreshViewData();
            }
        }

        public void ApplySkinToAllWidgets()
        {
            if (!WidgetsHostIpc.IsRunningInHostProcess && WidgetsHostIpc.IsHostAvailable())
            {
                _ = WidgetsHostIpc.SendCommandAsync("skin");
                return;
            }

            var dq = App.Current?.DispatcherQueue;
            if (dq != null && !dq.HasThreadAccess)
            {
                dq.TryEnqueue(ApplySkinToAllWidgets);
                return;
            }

            SettingsService.Reload();
            foreach (var w in _activeWidgets)
            {
                w.ApplySkin();
            }
        }

        public void ResetToDefaults()
        {
            if (!WidgetsHostIpc.IsRunningInHostProcess && WidgetsHostIpc.IsHostAvailable())
            {
                var settings = SettingsService.Load();
                settings.DesktopWidgetsEnabled = true;
                settings.DesktopWidgetsLocked = false;
                settings.DesktopWidgetsConfigJson = string.Empty;
                SettingsService.Save(settings);
                WidgetsHostIpc.EnsureHostRunning();
                _ = WidgetsHostIpc.SendCommandAsync("reset");
                NotifyStateChanged();
                return;
            }

            var dq = App.Current?.DispatcherQueue;
            if (dq != null && !dq.HasThreadAccess)
            {
                dq.TryEnqueue(ResetToDefaults);
                return;
            }

            // Close all
            var copy = _activeWidgets.ToList();
            foreach (var w in copy)
            {
                try { w.Close(); } catch { }
            }
            _activeWidgets.Clear();

            // Clear json and ensure enabled
            var s = SettingsService.Load();
            s.DesktopWidgetsEnabled = true;
            s.DesktopWidgetsLocked = false;
            s.DesktopWidgetsConfigJson = string.Empty;
            SettingsService.Save(s);

            // Respawn
            LoadWidgets();
            SaveConfiguration();
            NotifyStateChanged();
        }
    }
}
