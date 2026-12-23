import WidgetKit
import SwiftUI
import DailyCore

public struct PoesisWidgetEntry: TimelineEntry {
    public let date: Date
    public let snapshot: PoesisWidgetSnapshot
    public let isLoreenVeiled: Bool
    public let skin: AppUISkin
}

public struct PoesisTimelineProvider: TimelineProvider {
    public func placeholder(in context: Context) -> PoesisWidgetEntry {
        LoreenFontRegistry.registerIfNeeded()
        let sample = PoesisEntry(
            entryKind: .poem,
            title: "Nocturne",
            body: "Beneath the quiet silver sky\nA lantern holds the gentle tide"
        )
        return PoesisWidgetEntry(
            date: Date(),
            snapshot: PoesisWidgetSnapshot(
                totalEntries: 12,
                draftCount: 1,
                latestEntries: [PoesisWidgetEntryPreview(from: sample)]
            ),
            isLoreenVeiled: false,
            skin: activeWidgetUISkin()
        )
    }

    public func getSnapshot(in context: Context, completion: @escaping (PoesisWidgetEntry) -> Void) {
        LoreenFontRegistry.registerIfNeeded()
        let settings = GroupDefaults.shared.loadSettings()
        completion(PoesisWidgetEntry(
            date: Date(),
            snapshot: PoesisWidgetSnapshot.load(),
            isLoreenVeiled: settings.isLoreenVeilActiveForWidgets || settings.isLoreenVeilActiveForPoesis,
            skin: activeWidgetUISkin()
        ))
    }

    public func getTimeline(in context: Context, completion: @escaping (Timeline<PoesisWidgetEntry>) -> Void) {
        LoreenFontRegistry.registerIfNeeded()
        let settings = GroupDefaults.shared.loadSettings()
        let entry = PoesisWidgetEntry(
            date: Date(),
            snapshot: PoesisWidgetSnapshot.load(),
            isLoreenVeiled: settings.isLoreenVeilActiveForWidgets || settings.isLoreenVeilActiveForPoesis,
            skin: activeWidgetUISkin()
        )
        let next = Calendar.current.date(byAdding: .minute, value: 30, to: Date()) ?? Date()
        completion(Timeline(entries: [entry], policy: .after(next)))
    }
}

public struct PoesisWidgetView: View {
    @Environment(\.widgetFamily) var family
    public let entry: PoesisWidgetEntry

    public var body: some View {
        let isLcars = entry.skin.isLcars
        let p = LCARSPalette.forSkin(entry.skin)
        let accent = isLcars ? p.tertiary : Color(hex: "#C4B5FD")
        let latest = entry.snapshot.latestEntries.first
        let veiled = entry.isLoreenVeiled || (latest?.isVeiled ?? false)

        VStack(alignment: .leading, spacing: 8) {
            HStack(spacing: 6) {
                Image(systemName: "text.book.closed.fill")
                    .font(.system(size: 11, weight: .bold))
                    .foregroundColor(isLcars ? p.textOnPill : accent)
                    .frame(width: 20, height: 20)
                    .background(isLcars ? accent : accent.opacity(0.2), in: RoundedRectangle(cornerRadius: 5))
                Text(isLcars ? "PERSONAL LOG" : "Poesis")
                    .font(isLcars ? .lcars(size: 11.5, weight: .bold) : .system(size: 12, weight: .bold, design: .rounded))
                    .foregroundColor(isLcars ? p.textPrimary : .white)
                Spacer()
                Link(destination: URL(string: "daily://poesis?action=dictate")!) {
                    Image(systemName: "mic.fill")
                        .font(.system(size: 10, weight: .bold))
                        .foregroundColor(.black)
                        .frame(width: 22, height: 22)
                        .background(isLcars ? p.primary : accent, in: Circle())
                }
            }

            if let latest {
                Text(isLcars ? "SD \(latest.stardate)" : latest.entryKind.displayName)
                    .font(.system(size: 9.5, weight: .semibold, design: isLcars ? .monospaced : .default))
                    .foregroundColor(isLcars ? p.textMuted : accent)
                Text(latest.title)
                    .font(veiled ? .loreen(size: 14) : .system(size: 14, weight: .bold, design: .serif))
                    .foregroundColor(.white)
                    .lineLimit(1)
                if !latest.excerpt.isEmpty {
                    Text(latest.excerpt)
                        .font(veiled ? .loreen(size: 11) : .system(size: 11, design: .serif))
                        .foregroundColor(.white.opacity(0.75))
                        .lineLimit(family == .systemLarge ? 5 : 3)
                }
            } else {
                Text("Open Poesis to begin writing.")
                    .font(.system(size: 11, design: .serif).italic())
                    .foregroundColor(.white.opacity(0.65))
            }

            Spacer(minLength: 0)
        }
        .padding(14)
        .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
        .widgetURL(latest.flatMap { URL(string: "daily://poesis?entryId=\($0.id.uuidString)") } ?? URL(string: "daily://poesis")!)
        .containerBackground(for: .widget) {
            if isLcars {
                Color.black
            } else {
                LinearGradient(colors: [Color(hex: "#0B1020"), Color(hex: "#19152E")], startPoint: .topLeading, endPoint: .bottomTrailing)
            }
        }
    }
}

public struct PoesisWidget: Widget {
    public let kind: String = PoesisStore.widgetKind
    public init() {}

    public var body: some WidgetConfiguration {
        StaticConfiguration(kind: kind, provider: PoesisTimelineProvider()) { entry in
            PoesisWidgetView(entry: entry)
        }
        .configurationDisplayName("Poesis & Personal Log")
        .description("Your latest poem, prose, or journal entry with instant voice capture.")
        .supportedFamilies([.systemSmall, .systemMedium, .systemLarge])
    }
}
