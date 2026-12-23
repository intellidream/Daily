import SwiftUI
import DailyCore

public struct PoesisDashboardCard: View, Equatable {
    public let size: DashboardWidgetSize
    public let onTap: () -> Void
    public let onDictate: () -> Void

    @ObservedObject private var store = PoesisStore.shared
    @ObservedObject private var settingsService = SettingsService.shared
    @ObservedObject private var scriptStore = LoreenCustomScriptStore.shared

    public init(
        size: DashboardWidgetSize,
        onTap: @escaping () -> Void,
        onDictate: @escaping () -> Void = {}
    ) {
        self.size = size
        self.onTap = onTap
        self.onDictate = onDictate
    }

    public static func == (lhs: PoesisDashboardCard, rhs: PoesisDashboardCard) -> Bool {
        lhs.size == rhs.size
    }

    public var body: some View {
        let skin = settingsService.settings.uiSkin
        let isLcars = skin.isLcars
        let p = LCARSPalette.forSkin(skin)
        let globalVeil = settingsService.settings.isLoreenVeilActiveForPoesis
        let latest = store.entries.first
        let isLatestVeiled = globalVeil || (latest?.isVeiled ?? false)
        let accent = isLcars ? p.tertiary : Color(hex: "#C4B5FD")

        Button {
            if isLcars { LCARSSoundEngine.shared.play(.tab) }
            onTap()
        } label: {
            VStack(alignment: .leading, spacing: 10) {
                HStack(spacing: 8) {
                    Image(systemName: "text.book.closed.fill")
                        .font(.system(size: 13, weight: .bold))
                        .foregroundColor(isLcars ? p.textOnPill : accent)
                        .frame(width: 24, height: 24)
                        .background(isLcars ? accent : accent.opacity(0.16), in: RoundedRectangle(cornerRadius: isLcars ? 5 : 7))

                    VStack(alignment: .leading, spacing: 1) {
                        Text(isLcars ? "PERSONAL LOG" : "Poesis & Journal")
                            .font(isLcars ? .lcars(size: 13, weight: .bold) : .system(size: 13, weight: .bold, design: .rounded))
                            .foregroundColor(isLcars ? p.textPrimary : .white)
                            .lineLimit(1)
                        if isLcars, let latest {
                            Text("SD \(latest.stardate)")
                                .font(.lcarsNumeric(size: 9.5, weight: .semibold))
                                .foregroundColor(p.textMuted)
                        }
                    }

                    Spacer()

                    Button {
                        if isLcars { LCARSSoundEngine.shared.play(.confirm) }
                        onDictate()
                    } label: {
                        Image(systemName: "mic.fill")
                            .font(.system(size: 11, weight: .bold))
                            .foregroundColor(isLcars ? p.textOnPill : .black)
                            .frame(width: 26, height: 26)
                            .background(isLcars ? p.primary : accent, in: isLcars ? AnyShape(RoundedRectangle(cornerRadius: 6)) : AnyShape(Circle()))
                    }
                    .buttonStyle(.plain)
                }

                if let latest {
                    VStack(alignment: .leading, spacing: 5) {
                        HStack(spacing: 5) {
                            Text(isLcars ? latest.entryKind.lcarsLabel : latest.entryKind.displayName)
                                .font(isLcars ? .lcars(size: 9.5, weight: .bold) : .system(size: 9.5, weight: .semibold, design: .rounded))
                                .foregroundColor(isLcars ? p.textOnPill : accent)
                                .padding(.horizontal, 6)
                                .padding(.vertical, 2)
                                .background(isLcars ? p.secondary : accent.opacity(0.18), in: Capsule())

                            if isLatestVeiled {
                                Image(systemName: "eye.slash.fill")
                                    .font(.system(size: 9))
                                    .foregroundColor(accent.opacity(0.8))
                            }
                            if latest.isDraft {
                                Text(isLcars ? "DRAFT" : "Draft")
                                    .font(.system(size: 9, weight: .bold))
                                    .foregroundColor(.orange)
                            }
                            Spacer()
                            Text(latest.writtenAt.formatted(.dateTime.day().month(.abbreviated)))
                                .font(isLcars ? .lcarsNumeric(size: 9.5, weight: .medium) : .system(size: 10))
                                .foregroundColor(isLcars ? p.textMuted : .white.opacity(0.5))
                        }

                        LoreenVeilText(
                            latest.displayTitle,
                            isVeiled: isLatestVeiled,
                            size: size == .small ? 13 : 15,
                            weight: .bold,
                            design: .serif
                        )
                        .foregroundColor(isLcars ? .white : .white.opacity(0.95))
                        .lineLimit(1)

                        if !latest.excerpt.isEmpty {
                            LoreenVeilText(
                                latest.excerpt,
                                isVeiled: isLatestVeiled,
                                size: size == .small ? 11.5 : 12.5,
                                design: .serif
                            )
                            .foregroundColor(isLcars ? p.textMuted : .white.opacity(0.7))
                            .lineLimit(size == .tall || size == .large ? 4 : 2)
                            .lineSpacing(3)
                        }
                    }

                    if size == .large && store.entries.count > 1 {
                        Divider().background(Color.white.opacity(0.08))
                        VStack(alignment: .leading, spacing: 6) {
                            ForEach(store.entries.dropFirst().prefix(3)) { item in
                                HStack(spacing: 6) {
                                    Image(systemName: item.entryKind.iconName)
                                        .font(.system(size: 10))
                                        .foregroundColor(accent.opacity(0.8))
                                    LoreenVeilText(item.displayTitle, isVeiled: globalVeil || item.isVeiled, size: 12, weight: .medium, design: .serif)
                                        .foregroundColor(.white.opacity(0.85))
                                        .lineLimit(1)
                                    Spacer()
                                    if isLcars {
                                        Text(item.stardate)
                                            .font(.lcarsNumeric(size: 9.5, weight: .medium))
                                            .foregroundColor(p.textMuted)
                                    }
                                }
                            }
                        }
                    }
                } else {
                    VStack(alignment: .leading, spacing: 4) {
                        Text(isLcars ? "NO LOGS RECORDED" : "Begin Your Folio")
                            .font(isLcars ? .lcars(size: 12.5, weight: .bold) : .system(size: 13.5, weight: .semibold, design: .serif))
                            .foregroundColor(isLcars ? p.textPrimary : .white.opacity(0.9))
                        Text("Write or dictate poetry, prose, and reflections in RO/EN.")
                            .font(.system(size: 11.5))
                            .foregroundColor(isLcars ? p.textMuted : .white.opacity(0.55))
                            .lineLimit(2)
                    }
                }

                Spacer(minLength: 0)

                HStack {
                    Text(isLcars ? "\(store.entries.count) LOGS" : "\(store.entries.count) entries")
                        .font(isLcars ? .lcarsNumeric(size: 10, weight: .bold) : .system(size: 10.5, weight: .medium))
                        .foregroundColor(isLcars ? p.textMuted : .white.opacity(0.5))
                    if !store.drafts.isEmpty {
                        Text("· \(store.drafts.count) drafts")
                            .font(isLcars ? .lcarsNumeric(size: 10, weight: .bold) : .system(size: 10.5, weight: .medium))
                            .foregroundColor(.orange.opacity(0.9))
                    }
                    Spacer()
                }
            }
            .padding(14)
            .padding(.leading, isLcars ? 4 : 0)
            .frame(maxWidth: .infinity, minHeight: size.rowSpan == 2 ? 220 : 120, alignment: .topLeading)
            .background {
                if isLcars {
                    RoundedRectangle(cornerRadius: 12, style: .continuous)
                        .fill(p.surface)
                        .overlay(alignment: .leading) {
                            RoundedRectangle(cornerRadius: 12, style: .continuous)
                                .fill(accent)
                                .frame(width: 4)
                        }
                        .overlay(
                            RoundedRectangle(cornerRadius: 12, style: .continuous)
                                .strokeBorder(accent.opacity(0.28), lineWidth: 1)
                        )
                } else {
                    RoundedRectangle(cornerRadius: 20, style: .continuous)
                        .fill(.ultraThinMaterial)
                        .overlay(
                            RoundedRectangle(cornerRadius: 20, style: .continuous)
                                .strokeBorder(
                                    LinearGradient(
                                        colors: [accent.opacity(0.35), Color.white.opacity(0.08)],
                                        startPoint: .topLeading,
                                        endPoint: .bottomTrailing
                                    ),
                                    lineWidth: 1
                                )
                        )
                }
            }
        }
        .buttonStyle(.plain)
        .onAppear { LoreenFontRegistry.registerIfNeeded() }
    }
}
