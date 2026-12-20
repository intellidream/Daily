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
            let skin = activeWidgetUISkin()
            let isLcars = skin.isLcars
            let p = LCARSPalette.forSkin(skin)
            let accent = isLcars ? p.primary : .cyan
            HStack(spacing: 12) {
                if isLcars {
                    RoundedRectangle(cornerRadius: 2, style: .continuous)
                        .fill(p.primary)
                        .frame(width: 4, height: 42)
                }
                Image(systemName: "wind")
                    .font(.system(size: 22, weight: .bold))
                    .foregroundColor(accent)
                    .frame(width: 40, height: 40)
                    .background(accent.opacity(0.16), in: Circle())

                VStack(alignment: .leading, spacing: 3) {
                    Text(isLcars ? context.attributes.title.uppercased() : context.attributes.title)
                        .font(isLcars ? .lcars(size: 14, weight: .bold) : .system(size: 14, weight: .bold, design: .rounded))
                        .foregroundColor(isLcars ? p.textPrimary : .white)
                    Text("\(context.state.phaseLabel) · \(context.state.sourceDeviceName)")
                        .font(.system(size: 11.5, weight: .medium))
                        .foregroundColor(isLcars ? p.textMuted : .white.opacity(0.72))
                }

                Spacer()

                Text(timerInterval: Date()...max(Date().addingTimeInterval(1), context.state.endsAt), countsDown: true)
                    .font(isLcars ? .lcarsNumeric(size: 18, weight: .bold) : .system(size: 18, weight: .bold, design: .rounded))
                    .monospacedDigit()
                    .foregroundColor(accent)
            }
            .padding(.horizontal, 16)
            .padding(.vertical, 12)
            .activityBackgroundTint(isLcars ? .black : Color(red: 0.04, green: 0.07, blue: 0.14))
            .activitySystemActionForegroundColor(accent)
        } dynamicIsland: { context in
            let skin = activeWidgetUISkin()
            let isLcars = skin.isLcars
            let accent = isLcars ? LCARSPalette.forSkin(skin).primary : .cyan
            return DynamicIsland {
                DynamicIslandExpandedRegion(.leading) {
                    Label(isLcars ? context.attributes.title.uppercased() : context.attributes.title, systemImage: "wind")
                        .font(isLcars ? .lcars(size: 12, weight: .bold) : .system(size: 12, weight: .bold))
                        .foregroundColor(accent)
                }
                DynamicIslandExpandedRegion(.trailing) {
                    Text(timerInterval: Date()...max(Date().addingTimeInterval(1), context.state.endsAt), countsDown: true)
                        .font(isLcars ? .lcarsNumeric(size: 14, weight: .bold) : .system(size: 14, weight: .bold, design: .rounded))
                        .monospacedDigit()
                        .foregroundColor(accent)
                }
                DynamicIslandExpandedRegion(.bottom) {
                    Text("\(context.state.phaseLabel) · Synced from \(context.state.sourceDeviceName)")
                        .font(.system(size: 11.5, weight: .medium))
                        .foregroundColor(.white.opacity(0.8))
                }
            } compactLeading: {
                Image(systemName: "wind")
                    .foregroundColor(accent)
            } compactTrailing: {
                Text(timerInterval: Date()...max(Date().addingTimeInterval(1), context.state.endsAt), countsDown: true)
                    .font(isLcars ? .lcarsNumeric(size: 12, weight: .bold) : .system(size: 12, weight: .bold, design: .rounded))
                    .monospacedDigit()
                    .foregroundColor(accent)
                    .frame(width: 42)
            } minimal: {
                Image(systemName: "wind")
                    .foregroundColor(accent)
            }
        }
    }
}
#endif
