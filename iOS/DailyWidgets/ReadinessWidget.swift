import WidgetKit
import SwiftUI
import DailyCore

public struct ReadinessEntry: TimelineEntry {
    public let date: Date
    public let snapshot: ReadinessWidgetSnapshot

    public init(date: Date, snapshot: ReadinessWidgetSnapshot) {
        self.date = date
        self.snapshot = snapshot
    }
}

public struct ReadinessTimelineProvider: TimelineProvider {
    public func placeholder(in context: Context) -> ReadinessEntry {
        ReadinessEntry(date: Date(), snapshot: .placeholder)
    }

    public func getSnapshot(in context: Context, completion: @escaping (ReadinessEntry) -> Void) {
        let snapshot = WidgetDataCoordinator.shared.fetchReadinessSnapshot()
        completion(ReadinessEntry(date: Date(), snapshot: snapshot))
    }

    public func getTimeline(in context: Context, completion: @escaping (Timeline<ReadinessEntry>) -> Void) {
        let snapshot = WidgetDataCoordinator.shared.fetchReadinessSnapshot()
        let currentDate = Date()
        let nextUpdate = WidgetDataCoordinator.nextBoundaryAlignedDate(
            after: currentDate,
            defaultIntervalMinutes: 15,
            boundaryHours: [0]
        )
        let entry = ReadinessEntry(date: currentDate, snapshot: snapshot)
        let timeline = Timeline(entries: [entry], policy: .after(nextUpdate))
        completion(timeline)
    }
}

public struct ReadinessWidgetView: View {
    public let entry: ReadinessEntry
    @Environment(\.widgetFamily) var family

    private var snap: ReadinessWidgetSnapshot {
        entry.snapshot
    }

    private var statusColor: Color {
        guard snap.hasData else { return WidgetColors.fgMuted }
        switch snap.score {
        case 85...: return Color(hex: "#34C759")
        case 70...: return Color(hex: "#00C7BE")
        case 55...: return Color(hex: "#FF9500")
        default: return Color(hex: "#FF453A")
        }
    }

    private func pillarColor(_ score: Int) -> Color {
        switch score {
        case 85...: return Color(hex: "#34C759")
        case 70...: return Color(hex: "#00C7BE")
        case 55...: return Color(hex: "#FF9500")
        default: return Color(hex: "#FF453A")
        }
    }

    private var skin: AppUISkin { activeWidgetUISkin() }
    private var isLcars: Bool { skin.isLcars }

    public var body: some View {
        Group {
            if !snap.hasData {
                isLcars ? AnyView(lcarsEmptyView) : AnyView(emptyView)
            } else {
                switch family {
                case .systemSmall:
                    isLcars ? AnyView(lcarsSmallView) : AnyView(smallView)
                case .systemMedium:
                    isLcars ? AnyView(lcarsMediumView) : AnyView(mediumView)
                case .systemLarge:
                    isLcars ? AnyView(lcarsLargeView) : AnyView(largeView)
                case .accessoryCircular:
                    accessoryCircularView
                case .accessoryRectangular:
                    accessoryRectangularView
                case .accessoryInline:
                    accessoryInlineView
                default:
                    isLcars ? AnyView(lcarsMediumView) : AnyView(mediumView)
                }
            }
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity)
        .widgetLcarsFrame(
            title: "Readiness",
            badge: snap.hasData ? snap.status : "Syncing",
            badgeColor: statusColor,
            family: family
        )
        .widgetURL(URL(string: "daily://health/readiness"))
    }

    private var lcarsEmptyView: some View {
        let p = LCARSPalette.forSkin(skin)
        return VStack(spacing: 6) {
            Spacer(minLength: 0)
            Text("--")
                .font(.lcarsNumeric(size: 32, weight: .bold))
                .foregroundColor(p.textMuted)
            Text("WEAR DEVICE TONIGHT")
                .font(.lcars(size: 10.5, weight: .bold))
                .foregroundColor(p.secondary)
            Spacer(minLength: 0)
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity)
    }

    private var lcarsSmallView: some View {
        let p = LCARSPalette.forSkin(skin)
        return VStack(spacing: 6) {
            Spacer(minLength: 0)
            ZStack {
                WidgetLcarsSegmentedRing(
                    progress: min(1.0, CGFloat(snap.score) / 100.0),
                    segments: 20,
                    activeColor: statusColor,
                    lineWidth: 7
                )
                VStack(spacing: 0) {
                    Text("\(snap.score)")
                        .font(.lcarsNumeric(size: 25, weight: .bold))
                        .foregroundColor(.white)
                    Text("/ 100")
                        .font(.lcars(size: 8.5, weight: .semibold))
                        .foregroundColor(p.secondary)
                }
            }
            .frame(width: 78, height: 78)

            Spacer(minLength: 0)

            HStack(spacing: 3) {
                lcarsPillarCap(label: "R", score: snap.recoveryScore, position: .leading)
                lcarsPillarCap(label: "S", score: snap.sleepScore, position: .middle)
                lcarsPillarCap(label: "B", score: snap.bodyBalanceScore, position: .trailing)
            }
        }
    }

    private var lcarsMediumView: some View {
        let p = LCARSPalette.forSkin(skin)
        return HStack(spacing: 10) {
            VStack(spacing: 4) {
                Spacer(minLength: 0)
                ZStack {
                    WidgetLcarsSegmentedRing(
                        progress: min(1.0, CGFloat(snap.score) / 100.0),
                        segments: 22,
                        activeColor: statusColor,
                        lineWidth: 7.5
                    )
                    VStack(spacing: 0) {
                        Text("\(snap.score)")
                            .font(.lcarsNumeric(size: 24, weight: .bold))
                            .foregroundColor(.white)
                        Text("/ 100")
                            .font(.lcars(size: 8, weight: .semibold))
                            .foregroundColor(p.secondary)
                    }
                }
                .frame(width: 78, height: 78)

                Text(snap.headline.uppercased())
                    .font(.lcars(size: 8.5, weight: .semibold))
                    .foregroundColor(p.secondary)
                    .lineLimit(1)
                    .minimumScaleFactor(0.75)
                Spacer(minLength: 0)
            }
            .frame(width: 96)

            VStack(alignment: .leading, spacing: 5) {
                lcarsPillarBar(title: "RECOVERY", score: snap.recoveryScore)
                lcarsPillarBar(title: "SLEEP", score: snap.sleepScore)
                lcarsPillarBar(title: "BODY BALANCE", score: snap.bodyBalanceScore)

                Spacer(minLength: 0)

                HStack(spacing: 4) {
                    lcarsVitalMiniBay(label: "HRV", value: snap.hrvText, color: WidgetColors.accentCyan)
                    lcarsVitalMiniBay(label: "RHR", value: snap.rhrText, color: Color(hex: "#FF5C75"))
                    lcarsVitalMiniBay(label: "SLEEP", value: snap.sleepText, color: Color(hex: "#34D399"))
                }
            }
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity)
    }

    private var lcarsLargeView: some View {
        let p = LCARSPalette.forSkin(skin)
        return VStack(alignment: .leading, spacing: 8) {
            HStack(spacing: 12) {
                ZStack {
                    WidgetLcarsSegmentedRing(
                        progress: min(1.0, CGFloat(snap.score) / 100.0),
                        segments: 26,
                        activeColor: statusColor,
                        lineWidth: 9
                    )
                    VStack(spacing: 0) {
                        Text("\(snap.score)")
                            .font(.lcarsNumeric(size: 28, weight: .bold))
                            .foregroundColor(.white)
                        Text("/ 100")
                            .font(.lcars(size: 8.5, weight: .semibold))
                            .foregroundColor(p.secondary)
                    }
                }
                .frame(width: 92, height: 92)

                VStack(alignment: .leading, spacing: 4) {
                    Text(snap.headline)
                        .font(.lcars(size: 14.5, weight: .bold))
                        .foregroundColor(.white)
                        .lineLimit(2)
                    Text("\(snap.activeSignalsCount)/10 SIGNALS · \(snap.sourceDevice.uppercased())")
                        .font(.lcars(size: 9, weight: .semibold))
                        .foregroundColor(p.secondary)
                        .lineLimit(1)
                }
                .frame(maxWidth: .infinity, alignment: .leading)
                .padding(.horizontal, 10)
                .padding(.vertical, 8)
                .widgetLcarsDataBay(accent: statusColor, isLcars: true)
            }

            VStack(spacing: 7) {
                lcarsPillarBar(title: "RECOVERY (40%)", score: snap.recoveryScore)
                lcarsPillarBar(title: "SLEEP (35%)", score: snap.sleepScore)
                lcarsPillarBar(title: "BODY BALANCE (25%)", score: snap.bodyBalanceScore)
            }
            .padding(.horizontal, 10)
            .padding(.vertical, 9)
            .widgetLcarsDataBay(accent: p.primary, isLcars: true)

            HStack(spacing: 5) {
                lcarsVitalMiniBay(label: "HRV", value: snap.hrvText, color: WidgetColors.accentCyan)
                lcarsVitalMiniBay(label: "RHR", value: snap.rhrText, color: Color(hex: "#FF5C75"))
            }
            HStack(spacing: 5) {
                lcarsVitalMiniBay(label: "SLEEP", value: snap.sleepText, color: Color(hex: "#34D399"))
                lcarsVitalMiniBay(label: "TEMP", value: snap.tempText, color: WidgetColors.accentAmber)
            }

            Spacer(minLength: 0)
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity)
    }

    private func lcarsPillarCap(label: String, score: Int, position: LcarsButtonPosition) -> some View {
        let col = score > 0 ? pillarColor(score) : Color(hex: "#3A4252")
        return Text("\(label) \(score > 0 ? "\(score)" : "--")")
            .font(.lcars(size: 9.5, weight: .bold))
            .foregroundColor(score > 0 ? .black : .white.opacity(0.6))
            .lineLimit(1)
            .frame(maxWidth: .infinity)
            .frame(height: 22)
            .background(WidgetLcarsCommandCapShape(position: position, outerRadius: 11, innerRadius: 2.5).fill(col))
    }

    private func lcarsPillarBar(title: String, score: Int) -> some View {
        let col = score > 0 ? pillarColor(score) : Color(hex: "#3A4252")
        return VStack(spacing: 2.5) {
            HStack {
                Text(title)
                    .font(.lcars(size: 8.5, weight: .bold))
                    .foregroundColor(.white)
                    .lineLimit(1)
                Spacer()
                Text(score > 0 ? "\(score)" : "--")
                    .font(.lcarsNumeric(size: 11, weight: .bold))
                    .foregroundColor(col)
            }
            WidgetLcarsSegmentedBar(progress: min(1.0, max(0.0, CGFloat(score) / 100.0)), segments: 14, activeColor: col, height: 6)
        }
    }

    private func lcarsVitalMiniBay(label: String, value: String, color: Color) -> some View {
        VStack(alignment: .leading, spacing: 1) {
            Text(label)
                .font(.lcars(size: 7.5, weight: .bold))
                .foregroundColor(color)
            Text(value.uppercased())
                .font(.lcarsNumeric(size: 12.5, weight: .bold))
                .foregroundColor(.white)
                .lineLimit(1)
                .minimumScaleFactor(0.75)
        }
        .padding(.leading, 8)
        .padding(.trailing, 5)
        .padding(.vertical, 5)
        .frame(maxWidth: .infinity, alignment: .leading)
        .widgetLcarsDataBay(accent: color, isLcars: true, cornerRadius: 3)
    }

    private var emptyView: some View {
        VStack(spacing: 6) {
            HStack(spacing: 5) {
                Image(systemName: "bolt.heart.fill")
                    .font(.system(size: 11, weight: .bold))
                    .foregroundColor(Color(hex: "#34C759"))
                Text("READINESS")
                    .font(.system(size: 9, weight: .heavy, design: .rounded))
                    .foregroundColor(WidgetColors.fgMuted)
                Spacer()
            }
            Spacer(minLength: 0)
            Text("--")
                .font(.system(size: 30, weight: .heavy, design: .rounded))
                .foregroundColor(.white.opacity(0.4))
            Text("Wear Device Tonight")
                .font(.system(size: 10, weight: .bold, design: .rounded))
                .foregroundColor(WidgetColors.fgMuted)
                .lineLimit(1)
            Spacer(minLength: 0)
        }
        .padding(12)
    }

    private var smallView: some View {
        VStack(spacing: 6) {
            HStack(spacing: 4) {
                Image(systemName: "bolt.heart.fill")
                    .font(.system(size: 10, weight: .bold))
                    .foregroundColor(statusColor)
                Text("READINESS")
                    .font(.system(size: 8.5, weight: .heavy, design: .rounded))
                    .foregroundColor(WidgetColors.fgMuted)
                    .lineLimit(1)
                Spacer()
            }

            Spacer(minLength: 0)

            ZStack {
                Circle()
                    .stroke(Color.white.opacity(0.1), lineWidth: 5.5)
                    .frame(width: 66, height: 66)
                Circle()
                    .trim(from: 0, to: min(1.0, CGFloat(snap.score) / 100.0))
                    .stroke(statusColor, style: StrokeStyle(lineWidth: 5.5, lineCap: .round))
                    .rotationEffect(.degrees(-90))
                    .frame(width: 66, height: 66)
                VStack(spacing: -1) {
                    Text("\(snap.score)")
                        .font(.system(size: 23, weight: .heavy, design: .rounded))
                        .foregroundColor(.white)
                    Text(snap.status.uppercased())
                        .font(.system(size: 7, weight: .bold, design: .rounded))
                        .foregroundColor(statusColor)
                        .lineLimit(1)
                        .minimumScaleFactor(0.75)
                }
            }

            Spacer(minLength: 0)

            HStack(spacing: 5) {
                pillarMiniChip(label: "R", score: snap.recoveryScore)
                pillarMiniChip(label: "S", score: snap.sleepScore)
                pillarMiniChip(label: "B", score: snap.bodyBalanceScore)
            }
        }
        .padding(12)
    }

    private func pillarMiniChip(label: String, score: Int) -> some View {
        let col = score > 0 ? pillarColor(score) : WidgetColors.fgMuted
        return HStack(spacing: 2) {
            Text(label)
                .font(.system(size: 8, weight: .bold, design: .rounded))
                .foregroundColor(WidgetColors.fgMuted)
            Text(score > 0 ? "\(score)" : "--")
                .font(.system(size: 8.5, weight: .heavy, design: .rounded))
                .foregroundColor(col)
        }
        .lineLimit(1)
        .fixedSize(horizontal: true, vertical: false)
        .padding(.horizontal, 5)
        .padding(.vertical, 2.5)
        .background(col.opacity(0.14))
        .clipShape(Capsule())
    }

    private var mediumView: some View {
        HStack(spacing: 12) {
            VStack(spacing: 6) {
                HStack(spacing: 4) {
                    Image(systemName: "bolt.heart.fill")
                        .font(.system(size: 10, weight: .bold))
                        .foregroundColor(statusColor)
                    Text("READINESS")
                        .font(.system(size: 8.5, weight: .heavy, design: .rounded))
                        .foregroundColor(WidgetColors.fgMuted)
                    Spacer()
                }

                ZStack {
                    Circle()
                        .stroke(Color.white.opacity(0.1), lineWidth: 5.5)
                        .frame(width: 66, height: 66)
                    Circle()
                        .trim(from: 0, to: min(1.0, CGFloat(snap.score) / 100.0))
                        .stroke(statusColor, style: StrokeStyle(lineWidth: 5.5, lineCap: .round))
                        .rotationEffect(.degrees(-90))
                        .frame(width: 66, height: 66)
                    VStack(spacing: 0) {
                        Text("\(snap.score)")
                            .font(.system(size: 22, weight: .heavy, design: .rounded))
                            .foregroundColor(.white)
                        Text(snap.status)
                            .font(.system(size: 7.5, weight: .bold, design: .rounded))
                            .foregroundColor(statusColor)
                            .lineLimit(1)
                    }
                }

                Text(snap.headline)
                    .font(.system(size: 9.5, weight: .semibold, design: .rounded))
                    .foregroundColor(.white.opacity(0.85))
                    .lineLimit(1)
                    .minimumScaleFactor(0.8)
            }
            .frame(width: 112)

            VStack(alignment: .leading, spacing: 6) {
                pillarBarRow(title: "Recovery", score: snap.recoveryScore)
                pillarBarRow(title: "Sleep", score: snap.sleepScore)
                pillarBarRow(title: "Body Balance", score: snap.bodyBalanceScore)

                Spacer(minLength: 0)

                HStack(spacing: 6) {
                    vitalPill(label: "HRV", value: snap.hrvText, color: WidgetColors.accentCyan)
                    vitalPill(label: "RHR", value: snap.rhrText, color: WidgetColors.accentPink)
                    vitalPill(label: "SLEEP", value: snap.sleepText, color: Color(hex: "#34C759"))
                }
            }
        }
        .padding(12)
    }

    private var largeView: some View {
        VStack(alignment: .leading, spacing: 10) {
            HStack(spacing: 12) {
                ZStack {
                    Circle()
                        .stroke(Color.white.opacity(0.1), lineWidth: 6.5)
                        .frame(width: 78, height: 78)
                    Circle()
                        .trim(from: 0, to: min(1.0, CGFloat(snap.score) / 100.0))
                        .stroke(statusColor, style: StrokeStyle(lineWidth: 6.5, lineCap: .round))
                        .rotationEffect(.degrees(-90))
                        .frame(width: 78, height: 78)
                    VStack(spacing: 0) {
                        Text("\(snap.score)")
                            .font(.system(size: 26, weight: .heavy, design: .rounded))
                            .foregroundColor(.white)
                        Text("/100")
                            .font(.system(size: 8.5, weight: .bold, design: .rounded))
                            .foregroundColor(WidgetColors.fgMuted)
                    }
                }

                VStack(alignment: .leading, spacing: 4) {
                    HStack(spacing: 5) {
                        Image(systemName: "bolt.heart.fill")
                            .font(.system(size: 11, weight: .bold))
                            .foregroundColor(statusColor)
                        Text("CLINICAL READINESS")
                            .font(.system(size: 9, weight: .heavy, design: .rounded))
                            .foregroundColor(WidgetColors.fgMuted)
                        Spacer()
                        Text(snap.status)
                            .font(.system(size: 9.5, weight: .bold, design: .rounded))
                            .foregroundColor(statusColor)
                            .padding(.horizontal, 7)
                            .padding(.vertical, 2.5)
                            .background(statusColor.opacity(0.18))
                            .clipShape(Capsule())
                    }

                    Text(snap.headline)
                        .font(.system(size: 13.5, weight: .bold, design: .rounded))
                        .foregroundColor(.white)
                        .lineLimit(2)

                    Text("\(snap.activeSignalsCount)/10 signals · \(snap.sourceDevice)")
                        .font(.system(size: 9.5, weight: .medium, design: .rounded))
                        .foregroundColor(WidgetColors.fgMuted)
                        .lineLimit(1)
                }
            }

            VStack(spacing: 7) {
                pillarBarRow(title: "Recovery (40%)", score: snap.recoveryScore)
                pillarBarRow(title: "Sleep (35%)", score: snap.sleepScore)
                pillarBarRow(title: "Body Balance (25%)", score: snap.bodyBalanceScore)
            }
            .padding(10)
            .background(Color.white.opacity(0.05))
            .clipShape(RoundedRectangle(cornerRadius: 12, style: .continuous))

            HStack(spacing: 7) {
                largeVitalTile(title: "HRV", value: snap.hrvText, color: WidgetColors.accentCyan)
                largeVitalTile(title: "RHR", value: snap.rhrText, color: WidgetColors.accentPink)
            }
            HStack(spacing: 7) {
                largeVitalTile(title: "Sleep", value: snap.sleepText, color: Color(hex: "#00C7BE"))
                largeVitalTile(title: "Temp", value: snap.tempText, color: WidgetColors.accentAmber)
            }

            Spacer(minLength: 0)
        }
        .padding(14)
    }

    private func pillarBarRow(title: String, score: Int) -> some View {
        let col = score > 0 ? pillarColor(score) : WidgetColors.fgMuted
        return VStack(spacing: 3) {
            HStack {
                Text(title)
                    .font(.system(size: 9.5, weight: .semibold, design: .rounded))
                    .foregroundColor(.white.opacity(0.85))
                    .lineLimit(1)
                Spacer()
                Text(score > 0 ? "\(score)" : "--")
                    .font(.system(size: 10, weight: .heavy, design: .rounded))
                    .foregroundColor(col)
            }
            GeometryReader { geo in
                ZStack(alignment: .leading) {
                    Capsule()
                        .fill(Color.white.opacity(0.08))
                        .frame(height: 4.5)
                    Capsule()
                        .fill(col)
                        .frame(width: geo.size.width * min(1.0, max(0.0, CGFloat(score) / 100.0)), height: 4.5)
                }
            }
            .frame(height: 4.5)
        }
    }

    private func vitalPill(label: String, value: String, color: Color) -> some View {
        VStack(alignment: .leading, spacing: 1) {
            Text(label)
                .font(.system(size: 7.5, weight: .bold, design: .rounded))
                .foregroundColor(WidgetColors.fgMuted)
            Text(value)
                .font(.system(size: 9.5, weight: .bold, design: .rounded))
                .foregroundColor(color)
                .lineLimit(1)
                .minimumScaleFactor(0.75)
        }
        .padding(.horizontal, 6)
        .padding(.vertical, 4)
        .frame(maxWidth: .infinity, alignment: .leading)
        .background(Color.white.opacity(0.06))
        .clipShape(RoundedRectangle(cornerRadius: 8, style: .continuous))
    }

    private func largeVitalTile(title: String, value: String, color: Color) -> some View {
        VStack(alignment: .leading, spacing: 2) {
            Text(title.uppercased())
                .font(.system(size: 8, weight: .bold, design: .rounded))
                .foregroundColor(WidgetColors.fgMuted)
            Text(value)
                .font(.system(size: 12.5, weight: .heavy, design: .rounded))
                .foregroundColor(color)
                .lineLimit(1)
                .minimumScaleFactor(0.75)
        }
        .padding(.horizontal, 10)
        .padding(.vertical, 8)
        .frame(maxWidth: .infinity, alignment: .leading)
        .background(Color.white.opacity(0.06))
        .clipShape(RoundedRectangle(cornerRadius: 10, style: .continuous))
    }

    private var accessoryCircularView: some View {
        ZStack {
            AccessoryWidgetBackground()
            VStack(spacing: 0) {
                Image(systemName: "bolt.heart.fill")
                    .font(.system(size: 10))
                Text(snap.hasData ? "\(snap.score)" : "--")
                    .font(.system(size: 14, weight: .heavy, design: .rounded))
            }
        }
    }

    private var accessoryRectangularView: some View {
        VStack(alignment: .leading, spacing: 2) {
            HStack(spacing: 4) {
                Image(systemName: "bolt.heart.fill")
                    .font(.system(size: 10))
                Text(snap.hasData ? "Readiness \(snap.score) · \(snap.status)" : "Readiness --")
                    .font(.system(size: 11, weight: .bold, design: .rounded))
                    .lineLimit(1)
            }
            Text("Rec \(snap.recoveryScore > 0 ? "\(snap.recoveryScore)" : "--") · Slp \(snap.sleepScore > 0 ? "\(snap.sleepScore)" : "--") · Body \(snap.bodyBalanceScore > 0 ? "\(snap.bodyBalanceScore)" : "--")")
                .font(.system(size: 9.5, weight: .medium, design: .rounded))
                .lineLimit(1)
        }
    }

    private var accessoryInlineView: some View {
        HStack(spacing: 4) {
            Image(systemName: "bolt.heart.fill")
            Text(snap.hasData ? "Readiness \(snap.score) · \(snap.status)" : "Readiness --")
        }
    }
}

public struct ReadinessWidget: Widget {
    public let kind: String = WidgetDataCoordinator.WidgetKind.readiness

    public init() {}

    public var body: some WidgetConfiguration {
        StaticConfiguration(
            kind: kind,
            provider: ReadinessTimelineProvider()
        ) { entry in
            ReadinessWidgetView(entry: entry)
        }
        .configurationDisplayName("Daily Readiness")
        .description("Clinical 3-pillar Readiness score combining Recovery, Sleep architecture, and Body Balance.")
        .supportedFamilies([
            .systemSmall,
            .systemMedium,
            .systemLarge,
            .accessoryCircular,
            .accessoryRectangular,
            .accessoryInline
        ])
    }
}
