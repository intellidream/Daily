import WidgetKit
import SwiftUI
#if canImport(ActivityKit)
import ActivityKit
#endif

@main
struct DailyWidgetsBundle: WidgetBundle {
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
        #if canImport(ActivityKit)
        if #available(iOS 16.2, *) {
            OrbitBreathingLiveActivity()
        }
        #endif
    }
}
