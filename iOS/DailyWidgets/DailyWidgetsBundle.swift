import WidgetKit
import SwiftUI
import DailyCore
#if canImport(ActivityKit)
import ActivityKit
#endif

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
        PoesisWidget()
        #if canImport(ActivityKit)
        if #available(iOS 16.2, *) {
            OrbitBreathingLiveActivity()
        }
        #endif
    }
}
