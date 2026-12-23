import SwiftUI
import WatchKit

struct WatchDashboardView: View {
    let onNavigate: (Int) -> Void
    let onOpenConstellationTarget: (WatchOrbitDevice) -> Void

    @ObservedObject private var habitStore = WatchHabitStore.shared
    @ObservedObject private var tagdosStore = WatchTagdosStore.shared
    @ObservedObject private var pulseStore = WatchPulseStore.shared
    @ObservedObject private var ledgerStore = WatchSmartLedgerStore.shared
    @ObservedObject private var constellationStore = WatchConstellationStore.shared
    @ObservedObject private var positronStore = WatchPositronStore.shared
    @ObservedObject private var theme = WatchThemeManager.shared

    // MARK: - Derived Snapshot Computations (Zero Network, Pure Local Cache)

    private var timeOfDayLabel: String {
        let hour = Calendar.current.component(.hour, from: Date())
        if hour < 12 { return "Morning" }
        if hour < 18 { return "Afternoon" }
        return "Evening"
    }

    private var hydrationPct: Int {
        let goal = max(1, habitStore.waterGoal)
        return Int(round((Double(habitStore.waterTotalToday) / Double(goal)) * 100.0))
    }

    private var waterProgress: CGFloat {
        let goal = CGFloat(max(1, habitStore.waterGoal))
        return min(1.0, CGFloat(habitStore.waterAmountToday) / goal)
    }

    private var coffeeProgress: CGFloat {
        let goal = CGFloat(max(1, habitStore.waterGoal))
        return min(max(0.0, 1.0 - waterProgress), CGFloat(habitStore.coffeeAmountToday) / goal)
    }

    private var smokesRingProgress: CGFloat {
        let baseline = max(1, habitStore.smokesBaseline)
        let remaining = max(0, baseline - habitStore.smokesTotalToday)
        return CGFloat(remaining) / CGFloat(baseline)
    }

    private var smokesColor: Color {
        if habitStore.smokesTotalToday > habitStore.smokesBaseline {
            return .red
        }
        let ratio = Double(habitStore.smokesTotalToday) / Double(max(1, habitStore.smokesBaseline))
        if ratio <= 0.6 { return .green }
        if ratio <= 1.0 { return .yellow }
        return .red
    }

    private var cravingColor: Color {
        if habitStore.isCravingWarning {
            return .orange
        } else if habitStore.timeSinceLastSmoke == nil || (habitStore.timeSinceLastSmoke ?? 0) >= 2 * 3600 {
            return .green
        } else {
            return .yellow
        }
    }

    private var activePillsCount: Int {
        tagdosStore.streams.reduce(0) { $0 + $1.activePills.count }
    }

    private var drivingStreamInfo: (code: String, text: String, color: Color)? {
        for stream in tagdosStore.streams {
            if let pill = stream.drivingPill {
                return (stream.streamShortCode, pill.rawText, stream.streamColor)
            }
        }
        return nil
    }

    private var effectivePulseScore: Int? {
        let snap = pulseStore.snapshot
        if !snap.hasSleepData && snap.readinessScore == nil {
            return nil
        }
        return snap.readinessScore ?? snap.sleepScore
    }

    private var readinessLabel: String {
        pulseStore.snapshot.readinessScore != nil ? "Ready" : "Sleep"
    }

    private var readinessColor: Color {
        guard let score = effectivePulseScore else { return .white.opacity(0.6) }
        if score >= 85 { return Color(hex: "#34C759") }
        if score >= 70 { return Color(hex: "#00C7BE") }
        if score >= 55 { return Color(hex: "#FBBF24") }
        return Color(hex: "#F87171")
    }

    private var stressColor: Color {
        let snap = pulseStore.snapshot
        if !snap.hasStressData { return Color(hex: "#38BDF8") }
        if snap.stressScore <= 25 { return Color(hex: "#00E5FF") }
        if snap.stressScore <= 50 { return Color(hex: "#34D399") }
        if snap.stressScore <= 75 { return Color(hex: "#FBBF24") }
        return Color(hex: "#F87171")
    }

    private var diurnalWeather: (temp: Int, condition: String) {
        let hour = Calendar.current.component(.hour, from: Date())
        let high = 21
        let low = 11
        let radians = (Double(hour - 6) / 24.0) * 2.0 * .pi
        let tempFraction = (sin(radians - .pi / 2.0) + 1.0) / 2.0
        let current = low + Int(round(Double(high - low) * tempFraction))

        let cond: String
        if hour >= 6 && hour < 11 {
            cond = "Clear"
        } else if hour >= 11 && hour < 16 {
            cond = "Partly sunny"
        } else if hour >= 16 && hour < 20 {
            cond = "Dusk"
        } else {
            cond = "Clear"
        }
        return (current, cond)
    }

    var body: some View {
        ScrollView {
            VStack(spacing: 7) {
                // Header
                if theme.isLCARS {
                    WatchLcarsHeaderBar(title: "DayOne", accent: theme.palette.primary)
                } else {
                    HStack(spacing: 5) {
                        Image(systemName: "sparkles")
                            .font(.system(size: 13, weight: .bold))
                            .foregroundColor(Color(hex: "#00E5FF"))
                        Text("DayOne")
                            .font(.system(size: 15, weight: .bold))
                            .foregroundColor(.white)
                        Spacer()
                        Text(timeOfDayLabel)
                            .font(.system(size: 10, weight: .medium))
                            .foregroundColor(.white.opacity(0.55))
                            .lineLimit(1)
                    }
                    .padding(.horizontal, 4)
                    .padding(.top, 2)
                }

                // 1. Bubbles At-a-Glance + Quick Add (+150 ml Water)
                HStack(spacing: 6) {
                    Button {
                        WKInterfaceDevice.current().play(.click)
                        onNavigate(1)
                    } label: {
                        HStack(spacing: 7) {
                            ZStack {
                                Circle()
                                    .stroke(Color.white.opacity(0.12), lineWidth: 3.5)
                                Circle()
                                    .trim(from: 0, to: waterProgress)
                                    .stroke(Color.cyan, style: StrokeStyle(lineWidth: 3.5, lineCap: .round))
                                    .rotationEffect(.degrees(-90))
                                if coffeeProgress > 0 {
                                    Circle()
                                        .trim(from: waterProgress, to: min(1.0, waterProgress + coffeeProgress))
                                        .stroke(Color.orange, style: StrokeStyle(lineWidth: 3.5, lineCap: .round))
                                        .rotationEffect(.degrees(-90))
                                }
                                Image(systemName: "drop.fill")
                                    .font(.system(size: 10, weight: .bold))
                                    .foregroundColor(.cyan)
                            }
                            .frame(width: 30, height: 30)

                            VStack(alignment: .leading, spacing: 1) {
                                Text("BUBBLES")
                                    .font(.system(size: 8, weight: .bold))
                                    .foregroundColor(Color(hex: "#38BDF8"))
                                    .tracking(0.5)
                                Text("\(habitStore.waterTotalToday) ml")
                                    .font(.system(size: 14, weight: .bold, design: .rounded))
                                    .foregroundColor(.white)
                                    .contentTransition(.numericText())
                                    .lineLimit(1)
                                    .minimumScaleFactor(0.8)
                                Text("/ \(habitStore.waterGoal) ml · \(hydrationPct)%")
                                    .font(.system(size: 9))
                                    .foregroundColor(.white.opacity(0.6))
                                    .lineLimit(1)
                                    .minimumScaleFactor(0.8)
                            }
                        }
                        .frame(maxWidth: .infinity, alignment: .leading)
                        .contentShape(Rectangle())
                    }
                    .buttonStyle(.plain)

                    Button {
                        theme.playFeedback(.success)
                        habitStore.logWater(amount: 150, type: "Small Water", dayOffset: 0)
                    } label: {
                        HStack(spacing: 3) {
                            Image(systemName: "drop.fill")
                                .font(.system(size: 10, weight: .bold))
                            Text("+150")
                                .font(.system(size: 10.5, weight: .bold, design: .rounded))
                                .lineLimit(1)
                                .fixedSize(horizontal: true, vertical: false)
                        }
                        .foregroundColor(Color(hex: "#38BDF8"))
                        .padding(.horizontal, 9)
                        .frame(height: 34)
                        .background(Color(hex: "#38BDF8").opacity(0.20), in: RoundedRectangle(cornerRadius: 10))
                        .overlay(
                            RoundedRectangle(cornerRadius: 10)
                                .stroke(Color(hex: "#38BDF8").opacity(0.35), lineWidth: 1)
                        )
                    }
                    .buttonStyle(.plain)
                }
                .padding(.horizontal, 9)
                .padding(.vertical, 8)
                .background(Color(hex: "#0D1B2A").opacity(0.92), in: RoundedRectangle(cornerRadius: 14))
                .overlay(
                    RoundedRectangle(cornerRadius: 14)
                        .stroke(Color(hex: "#38BDF8").opacity(0.22), lineWidth: 1)
                )

                // 2. Smokes At-a-Glance + Quick Add (+1 Cig / +1 Heat)
                VStack(spacing: 7) {
                    Button {
                        WKInterfaceDevice.current().play(.click)
                        onNavigate(2)
                    } label: {
                        HStack(spacing: 7) {
                            ZStack {
                                Circle()
                                    .stroke(Color.white.opacity(0.12), lineWidth: 3.5)
                                Circle()
                                    .trim(from: 0, to: smokesRingProgress)
                                    .stroke(smokesColor, style: StrokeStyle(lineWidth: 3.5, lineCap: .round))
                                    .rotationEffect(.degrees(-90))
                                Image(systemName: "flame.fill")
                                    .font(.system(size: 10, weight: .bold))
                                    .foregroundColor(.red)
                            }
                            .frame(width: 30, height: 30)

                            VStack(alignment: .leading, spacing: 1) {
                                HStack {
                                    Text("SMOKES")
                                        .font(.system(size: 8, weight: .bold))
                                        .foregroundColor(Color(hex: "#FF453A"))
                                        .tracking(0.5)
                                    Spacer()
                                    Text("\(habitStore.cigsCountToday)c · \(habitStore.heatCountToday)h")
                                        .font(.system(size: 9, weight: .medium, design: .rounded))
                                        .foregroundColor(.white.opacity(0.6))
                                        .lineLimit(1)
                                }

                                HStack(alignment: .firstTextBaseline, spacing: 4) {
                                    Text("\(habitStore.smokesTotalToday)")
                                        .font(.system(size: 14, weight: .bold, design: .rounded))
                                        .foregroundColor(habitStore.smokesTotalToday > habitStore.smokesBaseline ? .red : .white)
                                        .contentTransition(.numericText())
                                    Text("/ \(habitStore.smokesBaseline)")
                                        .font(.system(size: 10, weight: .medium))
                                        .foregroundColor(.white.opacity(0.55))
                                }

                                Text(habitStore.formattedTimeSinceLastSmoke)
                                    .font(.system(size: 9, weight: .semibold, design: .rounded))
                                    .foregroundColor(cravingColor)
                                    .lineLimit(1)
                            }

                            Image(systemName: "chevron.right")
                                .font(.system(size: 9, weight: .semibold))
                                .foregroundColor(.white.opacity(0.35))
                        }
                        .frame(maxWidth: .infinity, alignment: .leading)
                        .contentShape(Rectangle())
                    }
                    .buttonStyle(.plain)

                    HStack(spacing: 6) {
                        Button {
                            habitStore.logSmoke(type: "Cigarette", dayOffset: 0)
                        } label: {
                            HStack(spacing: 4) {
                                Image(systemName: "flame.fill")
                                    .font(.system(size: 10, weight: .bold))
                                Text("+1 Cig")
                                    .font(.system(size: 10.5, weight: .bold))
                                    .lineLimit(1)
                                    .fixedSize(horizontal: true, vertical: false)
                            }
                            .foregroundColor(Color(hex: "#FF6961"))
                            .frame(maxWidth: .infinity)
                            .frame(height: 30)
                            .background(Color(hex: "#FF453A").opacity(0.20), in: RoundedRectangle(cornerRadius: 10))
                            .overlay(
                                RoundedRectangle(cornerRadius: 10)
                                    .stroke(Color(hex: "#FF453A").opacity(0.35), lineWidth: 1)
                            )
                        }
                        .buttonStyle(.plain)

                        Button {
                            habitStore.logSmoke(type: "Heated Tobacco", dayOffset: 0)
                        } label: {
                            HStack(spacing: 4) {
                                Image(systemName: "bolt.fill")
                                    .font(.system(size: 10, weight: .bold))
                                Text("+1 Heat")
                                    .font(.system(size: 10.5, weight: .bold))
                                    .lineLimit(1)
                                    .fixedSize(horizontal: true, vertical: false)
                            }
                            .foregroundColor(Color(hex: "#60A5FA"))
                            .frame(maxWidth: .infinity)
                            .frame(height: 30)
                            .background(Color(hex: "#5E5CE6").opacity(0.24), in: RoundedRectangle(cornerRadius: 10))
                            .overlay(
                                RoundedRectangle(cornerRadius: 10)
                                    .stroke(Color(hex: "#60A5FA").opacity(0.35), lineWidth: 1)
                            )
                        }
                        .buttonStyle(.plain)
                    }
                }
                .padding(.horizontal, 9)
                .padding(.vertical, 8)
                .background(Color(hex: "#1C1418").opacity(0.92), in: RoundedRectangle(cornerRadius: 14))
                .overlay(
                    RoundedRectangle(cornerRadius: 14)
                        .stroke(Color(hex: "#FF453A").opacity(0.22), lineWidth: 1)
                )

                // 3. Constellation / Mesh Dual Shortcut
                HStack(spacing: 6) {
                    if let target = constellationStore.resolvedLastControlledDevice {
                        Button {
                            WKInterfaceDevice.current().play(.click)
                            onOpenConstellationTarget(target)
                        } label: {
                            HStack(spacing: 7) {
                                Image(systemName: target.sfSymbol)
                                    .font(.system(size: 14, weight: .semibold))
                                    .foregroundColor(Color(hex: "#00E5FF"))
                                    .frame(width: 18)

                                VStack(alignment: .leading, spacing: 1) {
                                    Text("LAST DEVICE")
                                        .font(.system(size: 8, weight: .bold))
                                        .foregroundColor(Color(hex: "#00E5FF"))
                                        .tracking(0.5)
                                    Text(target.displayName)
                                        .font(.system(size: 11.5, weight: .semibold))
                                        .foregroundColor(.white)
                                        .lineLimit(1)
                                    Text(target.isOnline ? "Live · Control" : "Tap to control")
                                        .font(.system(size: 9))
                                        .foregroundColor(target.isOnline ? Color(hex: "#00E676") : .white.opacity(0.55))
                                        .lineLimit(1)
                                }
                            }
                            .frame(maxWidth: .infinity, alignment: .leading)
                            .contentShape(Rectangle())
                        }
                        .buttonStyle(.plain)
                    } else {
                        Button {
                            WKInterfaceDevice.current().play(.click)
                            onNavigate(6)
                        } label: {
                            HStack(spacing: 7) {
                                Image(systemName: "dot.radiowaves.left.and.right")
                                    .font(.system(size: 13, weight: .semibold))
                                    .foregroundColor(Color(hex: "#00E5FF"))
                                    .frame(width: 18)

                                VStack(alignment: .leading, spacing: 1) {
                                    Text("CONSTELLATION")
                                        .font(.system(size: 8, weight: .bold))
                                        .foregroundColor(Color(hex: "#00E5FF"))
                                        .tracking(0.5)
                                    Text("Orbit Mesh")
                                        .font(.system(size: 11.5, weight: .semibold))
                                        .foregroundColor(.white)
                                        .lineLimit(1)
                                    Text("Tap to connect")
                                        .font(.system(size: 9))
                                        .foregroundColor(.white.opacity(0.55))
                                        .lineLimit(1)
                                }
                            }
                            .frame(maxWidth: .infinity, alignment: .leading)
                            .contentShape(Rectangle())
                        }
                        .buttonStyle(.plain)
                    }

                    Button {
                        WKInterfaceDevice.current().play(.click)
                        onNavigate(6)
                    } label: {
                        HStack(spacing: 3) {
                            Image(systemName: "dot.radiowaves.left.and.right")
                                .font(.system(size: 10, weight: .bold))
                            Text("Mesh")
                                .font(.system(size: 10, weight: .bold))
                                .lineLimit(1)
                                .fixedSize(horizontal: true, vertical: false)
                        }
                        .foregroundColor(Color(hex: "#00E5FF"))
                        .padding(.horizontal, 8)
                        .frame(height: 32)
                        .background(Color(hex: "#00E5FF").opacity(0.16), in: RoundedRectangle(cornerRadius: 10))
                        .overlay(
                            RoundedRectangle(cornerRadius: 10)
                                .stroke(Color(hex: "#00E5FF").opacity(0.32), lineWidth: 1)
                        )
                    }
                    .buttonStyle(.plain)
                }
                .padding(.horizontal, 9)
                .padding(.vertical, 8)
                .background(Color(hex: "#141B2B"), in: RoundedRectangle(cornerRadius: 14))
                .overlay(
                    RoundedRectangle(cornerRadius: 14)
                        .stroke(Color(hex: "#00E5FF").opacity(0.26), lineWidth: 1)
                )

                // 4. TagDoS Shortcut Card
                Button {
                    WKInterfaceDevice.current().play(.click)
                    onNavigate(3)
                } label: {
                    VStack(alignment: .leading, spacing: 4) {
                        HStack(spacing: 5) {
                            Image(systemName: "list.bullet.rectangle.portrait")
                                .font(.system(size: 10, weight: .bold))
                                .foregroundColor(Color(hex: "#00E5FF"))
                            Text("TAGDOS")
                                .font(.system(size: 8.5, weight: .bold))
                                .foregroundColor(Color(hex: "#00E5FF"))
                                .tracking(0.5)
                            Spacer()
                            Text("\(activePillsCount) active")
                                .font(.system(size: 9, weight: .semibold))
                                .foregroundColor(.white.opacity(0.65))
                                .lineLimit(1)
                            Image(systemName: "chevron.right")
                                .font(.system(size: 8.5, weight: .semibold))
                                .foregroundColor(.white.opacity(0.35))
                        }

                        if let driving = drivingStreamInfo {
                            HStack(spacing: 5) {
                                Text(driving.code)
                                    .font(.system(size: 9, weight: .bold))
                                    .padding(.horizontal, 5)
                                    .padding(.vertical, 1.5)
                                    .background(driving.color.opacity(0.22), in: Capsule())
                                    .foregroundColor(driving.color)
                                Text(driving.text)
                                    .font(.system(size: 11, weight: .semibold))
                                    .foregroundColor(.white)
                                    .lineLimit(1)
                            }
                        } else {
                            Text("All streams clear ✓")
                                .font(.system(size: 10.5, weight: .medium))
                                .foregroundColor(Color(hex: "#34D399"))
                                .lineLimit(1)
                        }
                    }
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .padding(.horizontal, 9)
                    .padding(.vertical, 8)
                    .background(Color(hex: "#141820"), in: RoundedRectangle(cornerRadius: 14))
                    .overlay(
                        RoundedRectangle(cornerRadius: 14)
                            .stroke(Color(hex: "#00E5FF").opacity(0.16), lineWidth: 1)
                    )
                }
                .buttonStyle(.plain)

                // 5. Pulse Studio Shortcut Card
                Button {
                    WKInterfaceDevice.current().play(.click)
                    onNavigate(4)
                } label: {
                    VStack(alignment: .leading, spacing: 4) {
                        HStack(spacing: 5) {
                            Image(systemName: "heart.fill")
                                .font(.system(size: 10, weight: .bold))
                                .foregroundColor(Color(hex: "#FF2D55"))
                            Text("PULSE STUDIO")
                                .font(.system(size: 8.5, weight: .bold))
                                .foregroundColor(Color(hex: "#FF2D55"))
                                .tracking(0.5)
                            Spacer()
                            Text(pulseStore.snapshot.sleepDurationFormatted)
                                .font(.system(size: 9, weight: .semibold))
                                .foregroundColor(.white.opacity(0.65))
                                .lineLimit(1)
                            Image(systemName: "chevron.right")
                                .font(.system(size: 8.5, weight: .semibold))
                                .foregroundColor(.white.opacity(0.35))
                        }

                        HStack(spacing: 8) {
                            HStack(alignment: .firstTextBaseline, spacing: 3) {
                                Text(effectivePulseScore.map { "\($0)" } ?? "--")
                                    .font(.system(size: 14, weight: .bold, design: .rounded))
                                    .foregroundColor(readinessColor)
                                Text(readinessLabel)
                                    .font(.system(size: 9, weight: .medium))
                                    .foregroundColor(.white.opacity(0.6))
                            }

                            Rectangle()
                                .fill(Color.white.opacity(0.12))
                                .frame(width: 1, height: 14)

                            VStack(alignment: .leading, spacing: 0) {
                                Text(pulseStore.snapshot.hasStressData ? "Stress \(pulseStore.snapshot.stressScore)" : "Stress --")
                                    .font(.system(size: 10, weight: .bold))
                                    .foregroundColor(stressColor)
                                    .lineLimit(1)
                                Text(pulseStore.snapshot.stepsText)
                                    .font(.system(size: 9))
                                    .foregroundColor(.white.opacity(0.6))
                                    .lineLimit(1)
                            }
                        }
                    }
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .padding(.horizontal, 9)
                    .padding(.vertical, 8)
                    .background(Color(hex: "#141820"), in: RoundedRectangle(cornerRadius: 14))
                    .overlay(
                        RoundedRectangle(cornerRadius: 14)
                            .stroke(Color(hex: "#FF2D55").opacity(0.18), lineWidth: 1)
                    )
                }
                .buttonStyle(.plain)

                // 6. Orbit Context Shortcut Card
                Button {
                    WKInterfaceDevice.current().play(.click)
                    onNavigate(5)
                } label: {
                    VStack(alignment: .leading, spacing: 4) {
                        HStack(spacing: 5) {
                            Image(systemName: "globe.europe.africa.fill")
                                .font(.system(size: 10, weight: .bold))
                                .foregroundColor(Color(hex: "#38BDF8"))
                            Text("ORBIT CONTEXT")
                                .font(.system(size: 8.5, weight: .bold))
                                .foregroundColor(Color(hex: "#38BDF8"))
                                .tracking(0.5)
                            Spacer()
                            Text("\(diurnalWeather.temp)° · \(diurnalWeather.condition)")
                                .font(.system(size: 9, weight: .semibold))
                                .foregroundColor(.white.opacity(0.7))
                                .lineLimit(1)
                            Image(systemName: "chevron.right")
                                .font(.system(size: 8.5, weight: .semibold))
                                .foregroundColor(.white.opacity(0.35))
                        }

                        HStack(alignment: .firstTextBaseline) {
                            Text(ledgerStore.netWorth)
                                .font(.system(size: 12.5, weight: .bold, design: .rounded))
                                .foregroundColor(Color(hex: "#34D399"))
                                .lineLimit(1)
                            Spacer()
                            Text(ledgerStore.netWorthEUR)
                                .font(.system(size: 9.5, weight: .semibold, design: .monospaced))
                                .foregroundColor(.white.opacity(0.6))
                                .lineLimit(1)
                        }
                    }
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .padding(.horizontal, 9)
                    .padding(.vertical, 8)
                    .background(Color(hex: "#101D2D").opacity(0.92), in: RoundedRectangle(cornerRadius: 14))
                    .overlay(
                        RoundedRectangle(cornerRadius: 14)
                            .stroke(Color(hex: "#10B981").opacity(0.18), lineWidth: 1)
                    )
                }
                .buttonStyle(.plain)

                // 7. Positron Coding Shortcut Card (Zero Egress Local Cache)
                Button {
                    WKInterfaceDevice.current().play(.click)
                    onNavigate(7)
                } label: {
                    HStack(spacing: 6) {
                        Image(systemName: "cpu.fill")
                            .font(.system(size: 11, weight: .bold))
                            .foregroundColor(Color(hex: "#38BDF8"))
                        VStack(alignment: .leading, spacing: 1) {
                            Text("POSITRON")
                                .font(.system(size: 8.5, weight: .bold))
                                .foregroundColor(Color(hex: "#38BDF8"))
                                .tracking(0.5)
                            Text(positronStore.activeMissionCount > 0 ? "\(positronStore.activeMissionCount) active mission(s)" : "Voice prompt · Code")
                                .font(.system(size: 9.5, weight: .medium))
                                .foregroundColor(.white.opacity(0.75))
                                .lineLimit(1)
                        }
                        Spacer()
                        if let g5 = positronStore.primaryNode?.geminiFiveHourPct {
                            Text("\(g5)%")
                                .font(.system(size: 10.5, weight: .bold, design: .monospaced))
                                .foregroundColor(.cyan)
                        }
                        Image(systemName: "chevron.right")
                            .font(.system(size: 8.5, weight: .semibold))
                            .foregroundColor(.white.opacity(0.35))
                    }
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .padding(.horizontal, 9)
                    .padding(.vertical, 8)
                    .background(Color(hex: "#0D1A2B").opacity(0.95), in: RoundedRectangle(cornerRadius: 14))
                        .overlay(
                        RoundedRectangle(cornerRadius: 14)
                            .stroke(Color(hex: "#38BDF8").opacity(0.24), lineWidth: 1)
                    )
                }
                .buttonStyle(.plain)

                // 8. Poesis / Personal Log Shortcut Card
                Button {
                    WKInterfaceDevice.current().play(.click)
                    onNavigate(8)
                } label: {
                    HStack(spacing: 6) {
                        Image(systemName: "text.book.closed.fill")
                            .font(.system(size: 11, weight: .bold))
                            .foregroundColor(Color(hex: "#C4B5FD"))
                        VStack(alignment: .leading, spacing: 1) {
                            Text(theme.isLCARS ? "PERSONAL LOG" : "POESIS")
                                .font(.system(size: 8.5, weight: .bold))
                                .foregroundColor(Color(hex: "#C4B5FD"))
                                .tracking(0.5)
                            Text("Dictate poem or log")
                                .font(.system(size: 9.5, weight: .medium))
                                .foregroundColor(.white.opacity(0.75))
                                .lineLimit(1)
                        }
                        Spacer()
                        Image(systemName: "chevron.right")
                            .font(.system(size: 8.5, weight: .semibold))
                            .foregroundColor(.white.opacity(0.35))
                    }
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .padding(.horizontal, 9)
                    .padding(.vertical, 8)
                    .background(Color(hex: "#171429").opacity(0.95), in: RoundedRectangle(cornerRadius: 14))
                    .overlay(
                        RoundedRectangle(cornerRadius: 14)
                            .stroke(Color(hex: "#C4B5FD").opacity(0.24), lineWidth: 1)
                    )
                }
                .buttonStyle(.plain)

                Spacer(minLength: 14)
            }
            .padding(.horizontal, 4)
        }
    }
}
