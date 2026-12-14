#if canImport(ActivityKit) && canImport(WidgetKit)
import ActivityKit
import WidgetKit
import SwiftUI
import DailyCore

@available(iOS 16.2, *)
public struct OrbitBreathingLiveActivity: Widget {
    public init() {}

    public var body: some WidgetConfiguration {
        ActivityConfiguration(for: OrbitBreathingActivityAttributes.self) { context in
            HStack(spacing: 12) {
                Image(systemName: "wind")
                    .font(.system(size: 22, weight: .bold))
                    .foregroundColor(.cyan)
                    .frame(width: 40, height: 40)
                    .background(Color.cyan.opacity(0.16), in: Circle())

                VStack(alignment: .leading, spacing: 3) {
                    Text(context.attributes.title)
                        .font(.system(size: 14, weight: .bold, design: .rounded))
                        .foregroundColor(.white)
                    Text("\(context.state.phaseLabel) · \(context.state.sourceDeviceName)")
                        .font(.system(size: 11.5, weight: .medium))
                        .foregroundColor(.white.opacity(0.72))
                }

                Spacer()

                Text(timerInterval: Date()...max(Date().addingTimeInterval(1), context.state.endsAt), countsDown: true)
                    .font(.system(size: 18, weight: .bold, design: .rounded))
                    .monospacedDigit()
                    .foregroundColor(.cyan)
            }
            .padding(.horizontal, 16)
            .padding(.vertical, 12)
            .activityBackgroundTint(Color(red: 0.04, green: 0.07, blue: 0.14))
            .activitySystemActionForegroundColor(.cyan)
        } dynamicIsland: { context in
            DynamicIsland {
                DynamicIslandExpandedRegion(.leading) {
                    Label(context.attributes.title, systemImage: "wind")
                        .font(.system(size: 12, weight: .bold))
                        .foregroundColor(.cyan)
                }
                DynamicIslandExpandedRegion(.trailing) {
                    Text(timerInterval: Date()...max(Date().addingTimeInterval(1), context.state.endsAt), countsDown: true)
                        .font(.system(size: 14, weight: .bold, design: .rounded))
                        .monospacedDigit()
                        .foregroundColor(.cyan)
                }
                DynamicIslandExpandedRegion(.bottom) {
                    Text("\(context.state.phaseLabel) · Synced from \(context.state.sourceDeviceName)")
                        .font(.system(size: 11.5, weight: .medium))
                        .foregroundColor(.white.opacity(0.8))
                }
            } compactLeading: {
                Image(systemName: "wind")
                    .foregroundColor(.cyan)
            } compactTrailing: {
                Text(timerInterval: Date()...max(Date().addingTimeInterval(1), context.state.endsAt), countsDown: true)
                    .font(.system(size: 12, weight: .bold, design: .rounded))
                    .monospacedDigit()
                    .foregroundColor(.cyan)
                    .frame(width: 42)
            } minimal: {
                Image(systemName: "wind")
                    .foregroundColor(.cyan)
            }
        }
    }
}
#endif
