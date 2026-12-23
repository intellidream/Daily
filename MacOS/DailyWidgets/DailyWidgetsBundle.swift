import WidgetKit
import SwiftUI
import DailyCore

@main
struct DailyWidgetsBundle: WidgetBundle {
    init() {
        LCARSFontRegistry.registerIfNeeded()
    }

    var body: some Widget {
        CombinedWidget()
        BubblesWidget()
        SmokesWidget()
        MoneyWidget()
        SleepWidget()
        TagdosWidget()
        StressWidget()
        ReadinessWidget()
        CosmosWidget()
        WeatherWidget()
        PoesisWidget()
    }
}
