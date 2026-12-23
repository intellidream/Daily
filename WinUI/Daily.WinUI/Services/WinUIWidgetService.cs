using Daily.Models;
using Daily.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Daily_WinUI.Services
{
    public class WinUIWidgetService
    {
        private readonly ISettingsService _settingsService;

        public WinUIWidgetService(ISettingsService settingsService)
        {
            _settingsService = settingsService;
        }

        private List<WidgetModel> GetDefaultWidgets()
        {
            // WinUI Default Desktop Layout
            // A 2-column layout. Weather spans both columns.
            return new List<WidgetModel>
            {
                new WidgetModel { Title = "Weather", ComponentType = "WeatherWidget", ColumnSpan = 2, RowSpan = 1 },
                new WidgetModel { Title = "Finances", ComponentType = "FinancesWidget", ColumnSpan = 1, RowSpan = 1 },
                new WidgetModel { Title = "Health & Vitals", ComponentType = "HealthWidget", ColumnSpan = 1, RowSpan = 1 },
                new WidgetModel { Title = "Habits", ComponentType = "HabitsWidget", ColumnSpan = 1, RowSpan = 1 },
                new WidgetModel { Title = "Calendar", ComponentType = "CalendarWidget", ColumnSpan = 1, RowSpan = 1 },
                new WidgetModel { Title = "Cosmos", ComponentType = "CosmosWidget", ColumnSpan = 1, RowSpan = 1 },
                new WidgetModel { Title = "TagDoS & Notes", ComponentType = "NotesWidget", ColumnSpan = 1, RowSpan = 1 },
                new WidgetModel { Title = "Prism & Web Studio", ComponentType = "PrismWidget", ColumnSpan = 1, RowSpan = 1 },
                new WidgetModel { Title = "Positron Studio", ComponentType = "PositronWidget", ColumnSpan = 1, RowSpan = 1 },
                new WidgetModel { Title = "Poesis & Journal", ComponentType = "PoesisWidget", ColumnSpan = 1, RowSpan = 1 },
                new WidgetModel { Title = "News", ComponentType = "RssFeedWidget", ColumnSpan = 1, RowSpan = 2 }
            };
        }

        public async Task<List<WidgetModel>> GetWidgetsAsync()
        {
            if (App.Current != null)
            {
                await Task.WhenAny(App.Current.PreferencesHydratedTask, Task.Delay(3000));
            }

            var json = _settingsService.Settings.WinUIDashboardWidgetsJson;
            List<WidgetModel> widgets;
            if (string.IsNullOrEmpty(json)) 
            {
                widgets = GetDefaultWidgets();
            }
            else
            {
                try 
                {
                    widgets = Newtonsoft.Json.JsonConvert.DeserializeObject<List<WidgetModel>>(json) ?? GetDefaultWidgets();
                }
                catch 
                {
                    widgets = GetDefaultWidgets();
                }
            }

            // Ensure NotesWidget is present in dashboard layout
            if (!widgets.Any(w => w.ComponentType == "NotesWidget"))
            {
                widgets.Add(new WidgetModel { Title = "TagDoS & Notes", ComponentType = "NotesWidget", ColumnSpan = 1, RowSpan = 1 });
            }

            // Ensure CosmosWidget is present in dashboard layout
            if (!widgets.Any(w => w.ComponentType == "CosmosWidget"))
            {
                widgets.Add(new WidgetModel { Title = "Cosmos", ComponentType = "CosmosWidget", ColumnSpan = 1, RowSpan = 1 });
            }

            // Ensure PrismWidget is present in dashboard layout
            if (!widgets.Any(w => w.ComponentType == "PrismWidget"))
            {
                widgets.Add(new WidgetModel { Title = "Prism & Web Studio", ComponentType = "PrismWidget", ColumnSpan = 1, RowSpan = 1 });
            }

            // Ensure PositronWidget is present in dashboard layout
            if (!widgets.Any(w => w.ComponentType == "PositronWidget"))
            {
                widgets.Add(new WidgetModel { Title = "Positron Studio", ComponentType = "PositronWidget", ColumnSpan = 1, RowSpan = 1 });
            }

            // Ensure PoesisWidget is present in dashboard layout
            if (!widgets.Any(w => w.ComponentType == "PoesisWidget"))
            {
                widgets.Add(new WidgetModel { Title = "Poesis & Journal", ComponentType = "PoesisWidget", ColumnSpan = 1, RowSpan = 1 });
            }

            // Purge obsolete and orphaned widgets
            int removed = widgets.RemoveAll(w => w.ComponentType == "NewsRecommendationsWidget" || w.ComponentType == "HealthTelemetryWidget");
            if (removed > 0 && !string.IsNullOrEmpty(json))
            {
                _settingsService.Settings.WinUIDashboardWidgetsJson = Newtonsoft.Json.JsonConvert.SerializeObject(widgets);
                _ = _settingsService.SaveSettingsAsync();
            }

            return widgets;
        }

        public async Task SaveWidgetsAsync(List<WidgetModel> widgets)
        {
            if (App.Current != null)
            {
                await Task.WhenAny(App.Current.PreferencesHydratedTask, Task.Delay(3000));
            }

            _settingsService.Settings.WinUIDashboardWidgetsJson = Newtonsoft.Json.JsonConvert.SerializeObject(widgets);
            await _settingsService.SaveSettingsAsync();
        }
    }
}
