import SwiftUI
import DailyCore

/// Full Clinical Readiness Studio (3 Pillars / 10 Contributors + 28d Personal Baselines + Dynamic Sensor Weighting).
public struct ReadinessStudioView: View {
    @ObservedObject private var healthService = HealthDataService.shared

    public init() {}

    public var body: some View {
        VStack(spacing: 16) {
            if let summary = healthService.readinessAnalysis, summary.hasData {
                heroReadinessCard(summary: summary)

                ForEach(summary.pillars.allPillars) { pillar in
                    pillarCard(pillar: pillar)
                }
            } else {
                emptyReadinessCard
            }
        }
    }

    // MARK: - Hero Ring & Verdict Card

    private func heroReadinessCard(summary: ReadinessSummary) -> some View {
        let accent = Color(hex: summary.statusEnum.colorHex)

        return GlassCard(cornerRadius: 22, padding: 20) {
            VStack(alignment: .leading, spacing: 18) {
                HStack(spacing: 18) {
                    ZStack {
                        Circle()
                            .stroke(Color.white.opacity(0.08), lineWidth: 11)
                            .frame(width: 108, height: 108)

                        Circle()
                            .trim(from: 0, to: min(1.0, CGFloat(summary.score) / 100.0))
                            .stroke(
                                AngularGradient(
                                    colors: [accent.opacity(0.65), accent],
                                    center: .center
                                ),
                                style: StrokeStyle(lineWidth: 11, lineCap: .round)
                            )
                            .rotationEffect(.degrees(-90))
                            .frame(width: 108, height: 108)

                        VStack(spacing: 0) {
                            Text("\(summary.score)")
                                .font(.system(size: 32, weight: .bold, design: .rounded))
                                .foregroundColor(.white)
                            Text("READINESS")
                                .font(.system(size: 8.5, weight: .bold, design: .rounded))
                                .foregroundColor(accent)
                        }
                    }

                    VStack(alignment: .leading, spacing: 6) {
                        HStack(spacing: 6) {
                            HStack(spacing: 4) {
                                Image(systemName: summary.statusEnum.systemImage)
                                    .font(.system(size: 10, weight: .bold))
                                Text(summary.status.uppercased())
                                    .font(.system(size: 10, weight: .bold, design: .rounded))
                            }
                            .foregroundColor(accent)
                            .padding(.horizontal, 8)
                            .padding(.vertical, 3.5)
                            .background(accent.opacity(0.15))
                            .clipShape(Capsule())

                            if let dev = summary.primarySourceDevice, !dev.isEmpty {
                                DeviceOriginBadge(device: dev, compact: true)
                            }
                        }

                        Text(summary.headline)
                            .font(.system(size: 18, weight: .bold, design: .rounded))
                            .foregroundColor(.white)
                            .fixedSize(horizontal: false, vertical: true)

                        Text(summary.narrative)
                            .font(.system(size: 12.5, weight: .regular))
                            .foregroundColor(.white.opacity(0.8))
                            .lineSpacing(2)
                            .fixedSize(horizontal: false, vertical: true)

                        HStack(spacing: 6) {
                            Image(systemName: "waveform.path.ecg")
                                .font(.system(size: 10, weight: .semibold))
                                .foregroundColor(ThemeColors.accentCyan)
                            Text("\(summary.activeSignalsCount)/\(summary.totalSignalsCount) signals • \(summary.confidence) confidence")
                                .font(.system(size: 10.5, weight: .medium, design: .rounded))
                                .foregroundColor(ThemeColors.fgMutedDark)
                        }
                        .padding(.top, 2)
                    }
                }

                Divider()
                    .background(Color.white.opacity(0.08))

                // 3 Pillar Quick Overview Strip
                HStack(spacing: 12) {
                    ForEach(summary.pillars.allPillars) { pillar in
                        let pColor = Color(hex: pillar.statusEnum.colorHex)
                        VStack(alignment: .leading, spacing: 5) {
                            HStack {
                                Text(pillar.title.uppercased())
                                    .font(.system(size: 9, weight: .bold, design: .rounded))
                                    .foregroundColor(ThemeColors.fgMutedDark)
                                    .lineLimit(1)
                                Spacer()
                                Text(pillar.hasData ? "\(pillar.score)" : "--")
                                    .font(.system(size: 13, weight: .bold, design: .rounded))
                                    .foregroundColor(pillar.hasData ? pColor : ThemeColors.fgMutedDark)
                            }
                            GeometryReader { geo in
                                ZStack(alignment: .leading) {
                                    Capsule().fill(Color.white.opacity(0.08))
                                    if pillar.hasData {
                                        Capsule()
                                            .fill(pColor)
                                            .frame(width: max(4, geo.size.width * CGFloat(pillar.score) / 100.0))
                                    }
                                }
                            }
                            .frame(height: 5)
                        }
                        .frame(maxWidth: .infinity)
                    }
                }
            }
        }
    }

    // MARK: - Pillar Breakdown Card

    private func pillarCard(pillar: ReadinessPillarScore) -> some View {
        let pColor = Color(hex: pillar.statusEnum.colorHex)
        let effPct = Int((pillar.effectiveWeight * 100.0).rounded())
        let basePct = Int((pillar.baseWeight * 100.0).rounded())

        return GlassCard(cornerRadius: 20, padding: 18) {
            VStack(alignment: .leading, spacing: 14) {
                HStack(alignment: .center) {
                    HStack(spacing: 8) {
                        Image(systemName: iconForPillar(pillar.id))
                            .font(.system(size: 15, weight: .bold))
                            .foregroundColor(pColor)
                        VStack(alignment: .leading, spacing: 1) {
                            Text(pillar.title)
                                .font(.system(size: 16, weight: .bold, design: .rounded))
                                .foregroundColor(.white)
                            Text(pillar.hasData && effPct != basePct ? "Weight \(effPct)% (re-weighted from \(basePct)%)" : "Pillar weight \(basePct)%")
                                .font(.system(size: 10.5, weight: .medium))
                                .foregroundColor(ThemeColors.fgMutedDark)
                        }
                    }

                    Spacer()

                    if pillar.hasData {
                        HStack(spacing: 5) {
                            Text("\(pillar.score)")
                                .font(.system(size: 15, weight: .heavy, design: .rounded))
                            Text("• \(pillar.status)")
                                .font(.system(size: 11, weight: .bold, design: .rounded))
                        }
                        .foregroundColor(pColor)
                        .padding(.horizontal, 10)
                        .padding(.vertical, 4)
                        .background(pColor.opacity(0.14))
                        .clipShape(Capsule())
                    } else {
                        Text("No Sensor Data")
                            .font(.system(size: 11, weight: .semibold))
                            .foregroundColor(ThemeColors.fgMutedDark)
                            .padding(.horizontal, 10)
                            .padding(.vertical, 4)
                            .background(Color.white.opacity(0.06))
                            .clipShape(Capsule())
                    }
                }

                Divider()
                    .background(Color.white.opacity(0.08))

                VStack(spacing: 12) {
                    ForEach(pillar.contributors) { contrib in
                        contributorRow(contrib: contrib)
                    }
                }
            }
        }
    }

    private func contributorRow(contrib: ReadinessContributor) -> some View {
        let cColor = Color(hex: contrib.statusEnum.colorHex)

        return VStack(alignment: .leading, spacing: 6) {
            HStack(alignment: .firstTextBaseline, spacing: 8) {
                VStack(alignment: .leading, spacing: 2) {
                    HStack(spacing: 6) {
                        Text(contrib.title)
                            .font(.system(size: 13.5, weight: .semibold, design: .rounded))
                            .foregroundColor(contrib.isAvailable ? .white : .white.opacity(0.5))

                        if let src = contrib.sourceDevice, !src.isEmpty, contrib.isAvailable {
                            DeviceOriginBadge(device: src, compact: true)
                        }
                    }

                    HStack(spacing: 6) {
                        if let delta = contrib.deltaText, !delta.isEmpty {
                            Text(delta)
                                .font(.system(size: 11, weight: .medium))
                                .foregroundColor(contrib.isAvailable ? cColor.opacity(0.95) : ThemeColors.fgMutedDark)
                        }
                        if let base = contrib.baselineText, !base.isEmpty {
                            Text("• \(base)")
                                .font(.system(size: 10.5, weight: .regular))
                                .foregroundColor(ThemeColors.fgMutedDark)
                        }
                        if !contrib.isAvailable {
                            Text("Not recorded by active sensor")
                                .font(.system(size: 10.5, weight: .regular))
                                .foregroundColor(ThemeColors.fgMutedDark)
                        }
                    }
                }

                Spacer()

                VStack(alignment: .trailing, spacing: 2) {
                    Text(contrib.formattedValue)
                        .font(.system(size: 15, weight: .bold, design: .rounded))
                        .foregroundColor(contrib.isAvailable ? .white : ThemeColors.fgMutedDark)

                    if contrib.isAvailable, let sc = contrib.score {
                        Text("\(contrib.status) • \(sc)")
                            .font(.system(size: 10, weight: .bold, design: .rounded))
                            .foregroundColor(cColor)
                    }
                }
            }

            GeometryReader { geo in
                ZStack(alignment: .leading) {
                    Capsule().fill(Color.white.opacity(0.07))
                    if contrib.isAvailable, let sc = contrib.score {
                        Capsule()
                            .fill(
                                LinearGradient(
                                    colors: [cColor.opacity(0.75), cColor],
                                    startPoint: .leading,
                                    endPoint: .trailing
                                )
                            )
                            .frame(width: max(6, geo.size.width * CGFloat(sc) / 100.0))
                    }
                }
            }
            .frame(height: 5)
        }
    }

    private var emptyReadinessCard: some View {
        GlassCard(cornerRadius: 22, padding: 24) {
            VStack(spacing: 12) {
                Image(systemName: "bolt.heart.fill")
                    .font(.system(size: 34))
                    .foregroundColor(ThemeColors.accentCyan)

                Text("Readiness Calibrating")
                    .font(.system(size: 18, weight: .bold, design: .rounded))
                    .foregroundColor(.white)

                Text("Wear your ring or smartwatch overnight to unlock HRV balance, resting heart rate, sleep architecture, and body temperature readiness.")
                    .font(.system(size: 13))
                    .foregroundColor(ThemeColors.fgMutedDark)
                    .multilineTextAlignment(.center)
            }
            .frame(maxWidth: .infinity)
        }
    }

    private func iconForPillar(_ id: String) -> String {
        switch id {
        case "recovery": return "heart.circle.fill"
        case "sleep": return "moon.stars.fill"
        default: return "thermometer.medium"
        }
    }
}
