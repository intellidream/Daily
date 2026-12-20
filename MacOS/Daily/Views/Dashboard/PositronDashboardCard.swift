import SwiftUI
import DailyCore

/// Modular Positron Agentic Coding Studio Card on the macOS Dashboard.
/// Supports Small (1x1), Wide (2x1), Tall (1x2), and Large (2x2) modular layouts.
public struct PositronDashboardCard: View, Equatable {
    @ObservedObject private var store = PositronStore.shared
    @ObservedObject private var settingsService = SettingsService.shared

    private var isVeiled: Bool {
        settingsService.settings.isLoreenVeilActiveForTagdos || settingsService.settings.isLoreenVeilActiveForNotes
    }

    private var availableEngineCount: Int {
        store.providers.filter { $0.available }.count
    }

    public let size: DashboardWidgetSize
    private let uiSkin: AppUISkin = ActiveUISkinCache.current
    private let onTap: () -> Void

    public init(size: DashboardWidgetSize = .wide, onTap: @escaping () -> Void = {}) {
        self.size = size
        self.onTap = onTap
    }

    public static func == (lhs: PositronDashboardCard, rhs: PositronDashboardCard) -> Bool {
        lhs.size == rhs.size &&
        lhs.uiSkin == rhs.uiSkin &&
        lhs.store.connectionMode == rhs.store.connectionMode &&
        lhs.store.quotas == rhs.store.quotas &&
        lhs.store.missions.count == rhs.store.missions.count &&
        lhs.store.missions.first?.id == rhs.store.missions.first?.id &&
        lhs.store.missions.first?.status == rhs.store.missions.first?.status
    }

    private var accentColor: Color { Color(hex: "#38BDF8") }

    private var nodePillText: String {
        switch store.connectionMode {
        case .localDaemon:
            return "\(store.health?.displayName ?? "Node") · Local"
        case .cloudControlPlane:
            if let first = store.nodes.first {
                return "\(first.displayName) · Cloud"
            }
            return "Cloud"
        case .offline:
            return "Setup"
        }
    }

    private var nodePillColor: Color {
        switch store.connectionMode {
        case .localDaemon: return .green
        case .cloudControlPlane: return accentColor
        case .offline: return .orange
        }
    }

    private var awaitingApprovalCount: Int {
        store.missions.filter { $0.status == .awaitingApproval }.count
    }

    private var activeCount: Int {
        store.missions.filter { $0.status == .running || $0.status == .queued }.count
    }

    public var body: some View {
        Button(action: onTap) {
            GlassCard(cornerRadius: 20, padding: size == .small ? 14 : 18, panelCode: "10-ENG") {
                switch size {
                case .small:
                    smallContent
                case .wide:
                    wideContent
                case .tall:
                    tallContent
                case .large:
                    largeContent
                }
            }
            .dashboardCardFrame(for: size)
        }
        .buttonStyle(.plain)
    }

    private var smallContent: some View {
        VStack(alignment: .leading, spacing: 8) {
            HStack {
                Image(systemName: "cpu.fill")
                    .font(.system(size: 14, weight: .semibold))
                    .foregroundColor(accentColor)
                Spacer()
                if let g5 = store.quotas?.geminiFiveHourPct {
                    Text("\(g5)%")
                        .font(.system(size: 10, weight: .bold, design: .monospaced))
                        .foregroundColor(ThemeColors.accentCyan)
                        .padding(.horizontal, 7)
                        .padding(.vertical, 3)
                        .background(ThemeColors.accentCyan.opacity(0.15), in: Capsule())
                } else {
                    Circle().fill(nodePillColor).frame(width: 7, height: 7)
                }
            }

            Spacer(minLength: 2)

            Text("Positron")
                .font(.system(size: 14, weight: .bold, design: .rounded))
                .foregroundColor(.white)
            if awaitingApprovalCount > 0 {
                Text("\(awaitingApprovalCount) approval needed")
                    .font(.system(size: 10.5, weight: .semibold))
                    .foregroundColor(.orange)
                    .lineLimit(1)
            } else if activeCount > 0 {
                Text("\(activeCount) active mission(s)")
                    .font(.system(size: 10.5, weight: .medium))
                    .foregroundColor(ThemeColors.accentCyan)
                    .lineLimit(1)
            } else {
                Text(nodePillText)
                    .font(.system(size: 10.5, weight: .medium))
                    .foregroundColor(ThemeColors.fgMutedDark)
                    .lineLimit(1)
            }
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
    }

    private var wideContent: some View {
        VStack(alignment: .leading, spacing: 10) {
            headerRow

            HStack(spacing: 12) {
                quotaStrip(showThirdParty: false)

                Spacer(minLength: 6)

                missionStatusBadge
            }

            if let latest = store.missions.first {
                HStack(spacing: 6) {
                    Image(systemName: latest.status.iconName)
                        .font(.system(size: 10, weight: .bold))
                        .foregroundColor(statusColor(latest.status))
                    Text(isVeiled ? "Mission ••••" : latest.displayTitle)
                        .font(.system(size: 12, weight: .medium))
                        .foregroundColor(.white.opacity(0.88))
                        .lineLimit(1)
                    Spacer()
                    Text(isVeiled ? "repo" : latest.projectSlug)
                        .font(.system(size: 10, design: .monospaced))
                        .foregroundColor(accentColor.opacity(0.9))
                }
            } else {
                Text("Isolated Git worktrees · Live Antigravity quotas · Voice dispatch")
                    .font(.system(size: 11.5))
                    .foregroundColor(ThemeColors.fgMutedDark)
                    .lineLimit(1)
            }
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
    }

    private var tallContent: some View {
        VStack(alignment: .leading, spacing: 12) {
            headerRow
            quotaVerticalList
            Divider().background(Color.white.opacity(0.1))
            recentMissionsList(maxItems: 3)
            Spacer(minLength: 0)
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
    }

    private var largeContent: some View {
        VStack(alignment: .leading, spacing: 12) {
            headerRow
            quotaStrip(showThirdParty: true)
            Divider().background(Color.white.opacity(0.1))
            recentMissionsList(maxItems: 3)
            Spacer(minLength: 0)
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
    }

    private var headerRow: some View {
        HStack(spacing: 8) {
            Label("Positron Studio", systemImage: "cpu.fill")
                .font(.system(size: 14, weight: .semibold))
                .foregroundColor(accentColor)

            Text("⌘⇧P")
                .font(.system(size: 10, weight: .semibold, design: .monospaced))
                .foregroundColor(.white.opacity(0.45))
                .padding(.horizontal, 6)
                .padding(.vertical, 2)
                .background(Color.white.opacity(0.06), in: RoundedRectangle(cornerRadius: 5))

            if availableEngineCount > 1 {
                Text("\(availableEngineCount) Engines")
                    .font(.system(size: 9.5, weight: .bold))
                    .foregroundColor(.green)
                    .padding(.horizontal, 6)
                    .padding(.vertical, 2)
                    .background(Color.green.opacity(0.14), in: Capsule())
            }

            Spacer()

            HStack(spacing: 5) {
                Circle().fill(nodePillColor).frame(width: 6, height: 6)
                Text(nodePillText)
                    .font(.system(size: 10.5, weight: .bold))
                    .foregroundColor(nodePillColor)
                    .lineLimit(1)
            }
            .padding(.horizontal, 8)
            .padding(.vertical, 4)
            .background(nodePillColor.opacity(0.14), in: Capsule())
        }
    }

    private func quotaStrip(showThirdParty: Bool) -> some View {
        HStack(spacing: 12) {
            if let q = store.quotas {
                if let g5 = q.geminiFiveHourPct {
                    quotaMetric(label: "Gemini 5h", pct: g5, color: ThemeColors.accentCyan)
                }
                if let gw = q.geminiWeeklyPct {
                    quotaMetric(label: "Weekly", pct: gw, color: Color(hex: "#818CF8"))
                }
                if showThirdParty, let tp = q.thirdPartyFiveHourPct {
                    quotaMetric(label: "Claude/GPT", pct: tp, color: Color(hex: "#34D399"))
                }
            } else {
                Text("Quotas awaiting sync")
                    .font(.system(size: 11))
                    .foregroundColor(ThemeColors.fgMutedDark)
            }
        }
    }

    private var quotaVerticalList: some View {
        VStack(alignment: .leading, spacing: 8) {
            if let q = store.quotas {
                if let g5 = q.geminiFiveHourPct {
                    quotaBarRow(label: "Gemini 5h", pct: g5, color: ThemeColors.accentCyan)
                }
                if let gw = q.geminiWeeklyPct {
                    quotaBarRow(label: "Gemini Weekly", pct: gw, color: Color(hex: "#818CF8"))
                }
                if let tp = q.thirdPartyFiveHourPct {
                    quotaBarRow(label: "Claude / GPT 5h", pct: tp, color: Color(hex: "#34D399"))
                }
            } else {
                Text("Connect daemon to view quotas")
                    .font(.system(size: 11))
                    .foregroundColor(ThemeColors.fgMutedDark)
            }
        }
    }

    private func quotaMetric(label: String, pct: Int, color: Color) -> some View {
        VStack(alignment: .leading, spacing: 2) {
            Text(label)
                .font(.system(size: 10, weight: .semibold))
                .foregroundColor(.white.opacity(0.6))
            Text("\(pct)%")
                .font(.system(size: 16, weight: .bold, design: .monospaced))
                .foregroundColor(pct < 25 ? .orange : color)
        }
    }

    private func quotaBarRow(label: String, pct: Int, color: Color) -> some View {
        VStack(alignment: .leading, spacing: 3) {
            HStack {
                Text(label)
                    .font(.system(size: 11, weight: .medium))
                    .foregroundColor(.white.opacity(0.8))
                Spacer()
                Text("\(pct)%")
                    .font(.system(size: 11, weight: .bold, design: .monospaced))
                    .foregroundColor(.white)
            }
            ProgressView(value: Double(min(max(pct, 0), 100)) / 100.0)
                .tint(pct < 25 ? .orange : color)
        }
    }

    private var missionStatusBadge: some View {
        Group {
            if awaitingApprovalCount > 0 {
                Text("\(awaitingApprovalCount) Approval")
                    .font(.system(size: 10.5, weight: .bold))
                    .foregroundColor(.orange)
                    .padding(.horizontal, 9)
                    .padding(.vertical, 4)
                    .background(Color.orange.opacity(0.16), in: Capsule())
            } else if activeCount > 0 {
                Text("\(activeCount) Active")
                    .font(.system(size: 10.5, weight: .bold))
                    .foregroundColor(ThemeColors.accentCyan)
                    .padding(.horizontal, 9)
                    .padding(.vertical, 4)
                    .background(ThemeColors.accentCyan.opacity(0.16), in: Capsule())
            } else {
                Text("\(store.missions.count) Missions")
                    .font(.system(size: 10.5, weight: .semibold))
                    .foregroundColor(.white.opacity(0.75))
                    .padding(.horizontal, 9)
                    .padding(.vertical, 4)
                    .background(Color.white.opacity(0.08), in: Capsule())
            }
        }
    }

    private func recentMissionsList(maxItems: Int) -> some View {
        VStack(alignment: .leading, spacing: 8) {
            if store.missions.isEmpty {
                Text("No coding missions yet.")
                    .font(.system(size: 11.5))
                    .foregroundColor(ThemeColors.fgMutedDark)
            } else {
                ForEach(store.missions.prefix(maxItems)) { ms in
                    HStack(spacing: 8) {
                        Image(systemName: ms.status.iconName)
                            .font(.system(size: 10, weight: .bold))
                            .foregroundColor(statusColor(ms.status))
                        VStack(alignment: .leading, spacing: 1) {
                            Text(isVeiled ? "Mission ••••" : ms.displayTitle)
                                .font(.system(size: 12, weight: .semibold))
                                .foregroundColor(.white)
                                .lineLimit(1)
                            Text(ms.projectSlug)
                                .font(.system(size: 10, design: .monospaced))
                                .foregroundColor(accentColor.opacity(0.85))
                        }
                        Spacer()
                    }
                }
            }
        }
    }

    private func statusColor(_ status: PositronMissionStatus) -> Color {
        switch status {
        case .queued: return .gray
        case .running: return ThemeColors.accentCyan
        case .awaitingApproval: return .orange
        case .completed: return .green
        case .failed: return .red
        case .cancelled: return .secondary
        }
    }
}
