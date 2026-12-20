import SwiftUI
import DailyCore

/// Modular Health & Vitals Card on the main Dashboard.
/// Adaptively renders across Small (1x1), Wide (2x1), Tall (1x2), and Large (2x2) modular sizes.
public struct HealthDashboardCard: View {
    @ObservedObject private var healthService = HealthDataService.shared
    
    public let size: DashboardWidgetSize
    private let uiSkin: AppUISkin = ActiveUISkinCache.current
    private let onTap: () -> Void

    public init(size: DashboardWidgetSize = .wide, onTap: @escaping () -> Void = {}) {
        self.size = size
        self.onTap = onTap
    }

    public var body: some View {
        Button(action: onTap) {
            GlassCard(cornerRadius: 20, padding: size == .small ? 14 : 18, panelCode: "04-BIO") {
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

    @ViewBuilder
    private func readinessHeaderPill(compact: Bool = false) -> some View {
        if let readiness = healthService.readinessAnalysis, readiness.hasData {
            let color = Color(hex: readiness.statusEnum.colorHex)
            HStack(spacing: 3.5) {
                Image(systemName: "bolt.heart.fill")
                    .font(.system(size: compact ? 9 : 9.5, weight: .bold))
                Text(compact ? "\(readiness.score)" : "\(readiness.score) Readiness")
                    .font(.system(size: compact ? 10 : 10.5, weight: .bold, design: .rounded))
                    .lineLimit(1)
            }
            .foregroundColor(color)
            .padding(.horizontal, compact ? 6 : 8)
            .padding(.vertical, 2.5)
            .background(color.opacity(0.16))
            .clipShape(Capsule())
        }
    }

    // MARK: - Small (1x1) Compact Vitals Glance
    @ViewBuilder
    private var smallContent: some View {
        VStack(alignment: .leading, spacing: 6) {
            HStack {
                Label("Health", systemImage: "heart.fill")
                    .font(.system(size: 13, weight: .semibold))
                    .foregroundColor(ThemeColors.accentPink)
                
                Spacer()
                
                if let stress = healthService.stressAnalysis {
                    let mood = stress.monkeyMood
                    let score = stress.stressScore
                    let stressColor = Color(hex: stress.stressLevel.hexColor)
                    HStack(spacing: 3) {
                        Text(mood.emoji)
                            .font(.system(size: 10.5))
                        Text("\(score)")
                            .font(.system(size: 10.5, weight: .heavy, design: .rounded))
                            .foregroundColor(stressColor)
                    }
                    .padding(.horizontal, 5)
                    .padding(.vertical, 1.5)
                    .background(stressColor.opacity(0.16))
                    .clipShape(Capsule())
                } else {
                    HStack(spacing: 3) {
                        Text("🐵")
                            .font(.system(size: 10))
                        Text("--")
                            .font(.system(size: 10, weight: .bold, design: .rounded))
                            .foregroundColor(ThemeColors.fgMutedDark)
                    }
                    .padding(.horizontal, 5)
                    .padding(.vertical, 1.5)
                    .background(Color.white.opacity(0.06))
                    .clipShape(Capsule())
                }
            }
            
            Spacer(minLength: 2)

            // Steps Glance with Walk Icon
            VStack(alignment: .leading, spacing: 1) {
                HStack(spacing: 3.5) {
                    Image(systemName: "figure.walk")
                        .font(.system(size: 8.5, weight: .bold))
                        .foregroundColor(ThemeColors.accentPink)
                    Text("STEPS")
                        .font(.system(size: 9, weight: .bold))
                        .foregroundColor(ThemeColors.fgMutedDark)
                }
                
                Text("\(healthService.totalStepsToday)")
                    .font(.system(size: 26, weight: .bold, design: .rounded))
                    .foregroundColor(.white)
            }
            
            // Progress Bar towards 10,000 steps
            let progress = min(Double(healthService.totalStepsToday) / 10000.0, 1.0)
            ZStack(alignment: .leading) {
                Capsule()
                    .fill(Color.white.opacity(0.12))
                Capsule()
                    .fill(LinearGradient(colors: [ThemeColors.accentPink, ThemeColors.accentCyan], startPoint: .leading, endPoint: .trailing))
                    .scaleEffect(x: CGFloat(progress), y: 1.0, anchor: .leading)
            }
            .frame(height: 5)
            
            Spacer(minLength: 2)

            // Sleep Duration & Active Calories Footer
            HStack {
                Image(systemName: "moon.fill")
                    .font(.system(size: 10))
                    .foregroundColor(ThemeColors.accentCyan)
                Text(healthService.primarySleepSession?.totalAsleepFormatted ?? "--")
                    .font(.system(size: 11, weight: .semibold, design: .rounded))
                    .foregroundColor(ThemeColors.accentCyan)
                
                Spacer()

                if healthService.totalActiveCalories > 0 {
                    HStack(spacing: 2.5) {
                        Image(systemName: "flame.fill")
                            .font(.system(size: 9))
                            .foregroundColor(ThemeColors.accentOrange)
                        Text("\(Int(healthService.totalActiveCalories)) kcal")
                            .font(.system(size: 10, weight: .semibold, design: .rounded))
                            .foregroundColor(ThemeColors.fgMutedDark)
                    }
                }
            }
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
    }

    // MARK: - Wide (2x1) Standard 3-Column Split
    @ViewBuilder
    private var wideContent: some View {
        VStack(alignment: .leading, spacing: 14) {
            HStack {
                Label("Health & Vitals", systemImage: "heart.fill")
                    .font(.system(size: 14, weight: .semibold))
                    .foregroundColor(ThemeColors.accentPink)
                Spacer()
                readinessHeaderPill()
                HStack(spacing: 4) {
                    Text("Open Hub")
                        .font(.system(size: 11, weight: .semibold))
                        .foregroundColor(ThemeColors.accentPink)
                    Image(systemName: "chevron.right")
                        .font(.system(size: 10, weight: .bold))
                        .foregroundColor(ThemeColors.accentPink)
                }
            }
            
            HStack(spacing: 10) {
                // Steps with walk & calories icons
                VStack(alignment: .leading, spacing: 4) {
                    HStack(spacing: 3.5) {
                        Image(systemName: "figure.walk")
                            .font(.system(size: 9, weight: .semibold))
                            .foregroundColor(ThemeColors.accentPink)
                        Text("STEPS")
                            .font(.system(size: 9.5, weight: .bold))
                            .foregroundColor(ThemeColors.fgMutedDark)
                    }
                    Text("\(healthService.totalStepsToday)")
                        .font(.system(size: 18, weight: .bold, design: .rounded))
                        .foregroundColor(.white)
                    if healthService.totalActiveCalories > 0 {
                        HStack(spacing: 2.5) {
                            Image(systemName: "flame.fill")
                                .font(.system(size: 7.5))
                                .foregroundColor(ThemeColors.accentOrange)
                            Text("\(Int(healthService.totalActiveCalories)) kcal")
                                .font(.system(size: 9, weight: .medium, design: .rounded))
                                .foregroundColor(ThemeColors.fgMutedDark)
                        }
                    }
                }
                .frame(maxWidth: .infinity, alignment: .leading)
                
                Divider()
                    .frame(height: 34)
                    .background(Color.white.opacity(0.15))
                
                // Heart Rate with ECG & Resting HR icons
                VStack(alignment: .leading, spacing: 4) {
                    HStack(spacing: 3.5) {
                        Image(systemName: "waveform.path.ecg")
                            .font(.system(size: 9, weight: .semibold))
                            .foregroundColor(ThemeColors.accentPink)
                        Text("HEART")
                            .font(.system(size: 9.5, weight: .bold))
                            .foregroundColor(ThemeColors.fgMutedDark)
                    }
                    let currentBpm = healthService.latestBpm ?? (healthService.averageBpm > 0 ? healthService.averageBpm : nil)
                    Text(currentBpm != nil ? "\(Int(currentBpm!)) bpm" : "--")
                        .font(.system(size: 18, weight: .bold, design: .rounded))
                        .foregroundColor(ThemeColors.accentPink)
                    if healthService.restingBpm > 0 {
                        HStack(spacing: 2.5) {
                            Image(systemName: "heart.fill")
                                .font(.system(size: 7.5))
                                .foregroundColor(ThemeColors.accentPink.opacity(0.85))
                            Text("Rest \(Int(healthService.restingBpm))")
                                .font(.system(size: 9, weight: .medium, design: .rounded))
                                .foregroundColor(ThemeColors.fgMutedDark)
                        }
                    }
                }
                .frame(maxWidth: .infinity, alignment: .leading)
                
                Divider()
                    .frame(height: 34)
                    .background(Color.white.opacity(0.15))
                
                // Sleep with Moon & Efficiency icons
                VStack(alignment: .leading, spacing: 4) {
                    HStack(spacing: 3.5) {
                        Image(systemName: "moon.fill")
                            .font(.system(size: 9, weight: .semibold))
                            .foregroundColor(ThemeColors.accentCyan)
                        Text("SLEEP")
                            .font(.system(size: 9.5, weight: .bold))
                            .foregroundColor(ThemeColors.fgMutedDark)
                    }
                    Text(healthService.primarySleepSession?.totalAsleepFormatted ?? "--")
                        .font(.system(size: 18, weight: .bold, design: .rounded))
                        .foregroundColor(ThemeColors.accentCyan)
                    if let session = healthService.primarySleepSession {
                        HStack(spacing: 2.5) {
                            Image(systemName: "sparkles")
                                .font(.system(size: 7.5))
                                .foregroundColor(ThemeColors.accentCyan.opacity(0.85))
                            Text("\(session.efficiencyPercent)% eff")
                                .font(.system(size: 9, weight: .medium, design: .rounded))
                                .foregroundColor(ThemeColors.fgMutedDark)
                        }
                    }
                }
                .frame(maxWidth: .infinity, alignment: .leading)
                
                Divider()
                    .frame(height: 34)
                    .background(Color.white.opacity(0.15))
                
                // Stress with Monkey Mascot & Status
                let stress = healthService.stressAnalysis
                let hasStress = stress != nil
                let mood = stress?.monkeyMood ?? .zen
                let score = stress?.stressScore ?? 0
                let level = stress?.stressLevel ?? .calm
                let stressColor = hasStress ? Color(hex: level.hexColor) : ThemeColors.fgMutedDark
                
                VStack(alignment: .leading, spacing: 4) {
                    HStack(spacing: 3.5) {
                        Text(mood.emoji)
                            .font(.system(size: 9.5))
                        Text("STRESS")
                            .font(.system(size: 9.5, weight: .bold))
                            .foregroundColor(ThemeColors.fgMutedDark)
                    }
                    Text(hasStress ? "\(score)" : "--")
                        .font(.system(size: 18, weight: .bold, design: .rounded))
                        .foregroundColor(hasStress ? stressColor : .white.opacity(0.5))
                    HStack(spacing: 3) {
                        Circle()
                            .fill(stressColor)
                            .frame(width: 4.5, height: 4.5)
                        Text(hasStress ? level.displayName : "No Data")
                            .font(.system(size: 9, weight: .medium, design: .rounded))
                            .foregroundColor(ThemeColors.fgMutedDark)
                            .lineLimit(1)
                    }
                }
                .frame(maxWidth: .infinity, alignment: .leading)
            }
        }
    }

    // MARK: - Tall (1x2) Vertical Health Tower
    @ViewBuilder
    private var tallContent: some View {
        VStack(alignment: .leading, spacing: 9) {
            HStack {
                Label("Health", systemImage: "heart.fill")
                    .font(.system(size: 13, weight: .semibold))
                    .foregroundColor(ThemeColors.accentPink)
                Spacer()
                readinessHeaderPill(compact: true)
                Image(systemName: "chevron.right")
                    .font(.system(size: 10, weight: .bold))
                    .foregroundColor(ThemeColors.accentPink)
            }

            // Steps Tile with Ring & Calories
            HStack(spacing: 10) {
                let stepProgress = min(Double(healthService.totalStepsToday) / 10000.0, 1.0)
                ZStack {
                    Circle()
                        .stroke(Color.white.opacity(0.12), lineWidth: 3.5)
                    Circle()
                        .trim(from: 0, to: CGFloat(stepProgress))
                        .stroke(
                            LinearGradient(colors: [ThemeColors.accentPink, ThemeColors.accentCyan], startPoint: .topLeading, endPoint: .bottomTrailing),
                            style: StrokeStyle(lineWidth: 3.5, lineCap: .round)
                        )
                        .rotationEffect(.degrees(-90))
                    Image(systemName: "figure.walk")
                        .font(.system(size: 11, weight: .bold))
                        .foregroundColor(ThemeColors.accentPink)
                }
                .frame(width: 34, height: 34)

                VStack(alignment: .leading, spacing: 2) {
                    HStack(spacing: 3) {
                        Image(systemName: "figure.walk")
                            .font(.system(size: 8.5, weight: .bold))
                            .foregroundColor(ThemeColors.accentPink)
                        Text("STEPS")
                            .font(.system(size: 9, weight: .bold))
                            .foregroundColor(ThemeColors.fgMutedDark)
                    }
                    Text("\(healthService.totalStepsToday)")
                        .font(.system(size: 17, weight: .bold, design: .rounded))
                        .foregroundColor(.white)
                    if healthService.totalActiveCalories > 0 {
                        HStack(spacing: 3) {
                            Image(systemName: "flame.fill")
                                .font(.system(size: 8))
                                .foregroundColor(ThemeColors.accentOrange)
                            Text("\(Int(healthService.totalActiveCalories)) kcal")
                                .font(.system(size: 9, weight: .medium))
                                .foregroundColor(ThemeColors.fgMutedDark)
                        }
                    }
                }
            }

            Divider()
                .background(Color.white.opacity(0.12))

            // Heart Rate Section with ECG & Resting Icons
            VStack(alignment: .leading, spacing: 2) {
                HStack {
                    HStack(spacing: 4) {
                        Image(systemName: "waveform.path.ecg")
                            .font(.system(size: 8.5, weight: .bold))
                            .foregroundColor(ThemeColors.accentPink)
                        Text("HEART RATE")
                            .font(.system(size: 9, weight: .bold))
                            .foregroundColor(ThemeColors.fgMutedDark)
                    }
                    Spacer()
                    if healthService.restingBpm > 0 {
                        HStack(spacing: 2) {
                            Image(systemName: "heart.fill")
                                .font(.system(size: 7.5))
                                .foregroundColor(ThemeColors.accentPink.opacity(0.85))
                            Text("Rest \(Int(healthService.restingBpm))")
                                .font(.system(size: 8.5, weight: .semibold))
                                .foregroundColor(ThemeColors.fgMutedDark)
                        }
                    }
                }
                let currentBpm = healthService.latestBpm ?? (healthService.averageBpm > 0 ? healthService.averageBpm : nil)
                Text(currentBpm != nil ? "\(Int(currentBpm!)) bpm" : "--")
                    .font(.system(size: 17, weight: .bold, design: .rounded))
                    .foregroundColor(ThemeColors.accentPink)
            }

            Divider()
                .background(Color.white.opacity(0.12))

            // Sleep Section with Moon & Efficiency Icons
            VStack(alignment: .leading, spacing: 2) {
                HStack {
                    HStack(spacing: 4) {
                        Image(systemName: "moon.fill")
                            .font(.system(size: 8.5, weight: .bold))
                            .foregroundColor(ThemeColors.accentCyan)
                        Text("SLEEP")
                            .font(.system(size: 9, weight: .bold))
                            .foregroundColor(ThemeColors.fgMutedDark)
                    }
                    Spacer()
                    if let session = healthService.primarySleepSession {
                        HStack(spacing: 2) {
                            Image(systemName: "sparkles")
                                .font(.system(size: 7.5))
                                .foregroundColor(ThemeColors.accentCyan.opacity(0.85))
                            Text("\(session.efficiencyPercent)% eff")
                                .font(.system(size: 8.5, weight: .semibold))
                                .foregroundColor(ThemeColors.fgMutedDark)
                        }
                    }
                }
                Text(healthService.primarySleepSession?.totalAsleepFormatted ?? "--")
                    .font(.system(size: 17, weight: .bold, design: .rounded))
                    .foregroundColor(ThemeColors.accentCyan)
            }

            Divider()
                .background(Color.white.opacity(0.12))

            // Stress Section with Mascot & Score
            let stress = healthService.stressAnalysis
            let hasStress = stress != nil
            let mood = stress?.monkeyMood ?? .zen
            let score = stress?.stressScore ?? 0
            let level = stress?.stressLevel ?? .calm
            let stressColor = hasStress ? Color(hex: level.hexColor) : ThemeColors.fgMutedDark

            VStack(alignment: .leading, spacing: 2) {
                HStack {
                    HStack(spacing: 3.5) {
                        Text(mood.emoji)
                            .font(.system(size: 9))
                        Text("STRESS")
                            .font(.system(size: 9, weight: .bold))
                            .foregroundColor(ThemeColors.fgMutedDark)
                    }
                    Spacer()
                    Text(hasStress ? level.displayName : "No Data")
                        .font(.system(size: 8, weight: .bold, design: .rounded))
                        .foregroundColor(stressColor)
                        .padding(.horizontal, 4.5)
                        .padding(.vertical, 1)
                        .background(stressColor.opacity(0.15))
                        .clipShape(Capsule())
                }
                Text(hasStress ? "\(score) pts" : "--")
                    .font(.system(size: 17, weight: .bold, design: .rounded))
                    .foregroundColor(hasStress ? stressColor : .white.opacity(0.5))
                
                if let hrvVal = stress?.currentHrvMs {
                    HStack(spacing: 3) {
                        Image(systemName: "waveform.path")
                            .font(.system(size: 7.5))
                            .foregroundColor(Color(hex: "#00E5FF"))
                        Text("HRV \(Int(hrvVal)) ms")
                            .font(.system(size: 9, weight: .medium))
                            .foregroundColor(ThemeColors.fgMutedDark)
                            .lineLimit(1)
                    }
                } else {
                    Text("Unmeasured")
                        .font(.system(size: 9, weight: .medium))
                        .foregroundColor(ThemeColors.fgMutedDark)
                        .lineLimit(1)
                }
            }

            Spacer(minLength: 0)
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
    }

    // MARK: - Large (2x2) Extended Biometrics Hub
    @ViewBuilder
    private var largeContent: some View {
        VStack(alignment: .leading, spacing: 14) {
            HStack {
                Label("Health & Biometrics", systemImage: "heart.fill")
                    .font(.system(size: 14, weight: .semibold))
                    .foregroundColor(ThemeColors.accentPink)
                Spacer()
                readinessHeaderPill()
                HStack(spacing: 4) {
                    Text("Vitals Hub")
                        .font(.system(size: 11, weight: .semibold))
                        .foregroundColor(ThemeColors.accentPink)
                    Image(systemName: "chevron.right")
                        .font(.system(size: 10, weight: .bold))
                        .foregroundColor(ThemeColors.accentPink)
                }
            }

            // Primary 4-Metric Row with icons & secondary info
            HStack(spacing: 12) {
                VStack(alignment: .leading, spacing: 4) {
                    HStack(spacing: 4) {
                        Image(systemName: "figure.walk")
                            .font(.system(size: 9.5, weight: .bold))
                            .foregroundColor(ThemeColors.accentPink)
                        Text("STEPS")
                            .font(.system(size: 9.5, weight: .bold))
                            .foregroundColor(ThemeColors.fgMutedDark)
                    }
                    Text("\(healthService.totalStepsToday)")
                        .font(.system(size: 20, weight: .bold, design: .rounded))
                        .foregroundColor(.white)
                    if healthService.totalActiveCalories > 0 {
                        HStack(spacing: 3) {
                            Image(systemName: "flame.fill")
                                .font(.system(size: 8))
                                .foregroundColor(ThemeColors.accentOrange)
                            Text("\(Int(healthService.totalActiveCalories)) kcal")
                                .font(.system(size: 9, weight: .medium, design: .rounded))
                                .foregroundColor(ThemeColors.fgMutedDark)
                        }
                    }
                }
                .frame(maxWidth: .infinity, alignment: .leading)
                
                VStack(alignment: .leading, spacing: 4) {
                    let liveBpm = healthService.latestBpm
                    let displayBpm = liveBpm ?? (healthService.averageBpm > 0 ? healthService.averageBpm : nil)
                    HStack(spacing: 4) {
                        Image(systemName: "waveform.path.ecg")
                            .font(.system(size: 9.5, weight: .bold))
                            .foregroundColor(ThemeColors.accentPink)
                        Text(liveBpm != nil ? "BPM" : "AVG BPM")
                            .font(.system(size: 9.5, weight: .bold))
                            .foregroundColor(ThemeColors.fgMutedDark)
                    }
                    Text(displayBpm != nil ? "\(Int(round(displayBpm!)))" : "--")
                        .font(.system(size: 20, weight: .bold, design: .rounded))
                        .foregroundColor(ThemeColors.accentPink)
                    if healthService.restingBpm > 0 {
                        HStack(spacing: 3) {
                            Image(systemName: "heart.fill")
                                .font(.system(size: 7.5))
                                .foregroundColor(ThemeColors.accentPink.opacity(0.85))
                            Text("Rest \(Int(healthService.restingBpm))")
                                .font(.system(size: 9, weight: .medium, design: .rounded))
                                .foregroundColor(ThemeColors.fgMutedDark)
                        }
                    }
                }
                .frame(maxWidth: .infinity, alignment: .leading)
                
                VStack(alignment: .leading, spacing: 4) {
                    HStack(spacing: 4) {
                        Image(systemName: "moon.fill")
                            .font(.system(size: 9.5, weight: .bold))
                            .foregroundColor(ThemeColors.accentCyan)
                        Text("SLEEP")
                            .font(.system(size: 9.5, weight: .bold))
                            .foregroundColor(ThemeColors.fgMutedDark)
                    }
                    Text(healthService.primarySleepSession?.totalAsleepFormatted ?? "--")
                        .font(.system(size: 20, weight: .bold, design: .rounded))
                        .foregroundColor(ThemeColors.accentCyan)
                    if let session = healthService.primarySleepSession {
                        HStack(spacing: 3) {
                            Image(systemName: "sparkles")
                                .font(.system(size: 7.5))
                                .foregroundColor(ThemeColors.accentCyan.opacity(0.85))
                            Text("\(session.efficiencyPercent)% eff")
                                .font(.system(size: 9, weight: .medium, design: .rounded))
                                .foregroundColor(ThemeColors.fgMutedDark)
                        }
                    }
                }
                .frame(maxWidth: .infinity, alignment: .leading)
                
                let stress = healthService.stressAnalysis
                let hasStress = stress != nil
                let mood = stress?.monkeyMood ?? .zen
                let score = stress?.stressScore ?? 0
                let level = stress?.stressLevel ?? .calm
                let stressColor = hasStress ? Color(hex: level.hexColor) : ThemeColors.fgMutedDark
                
                VStack(alignment: .leading, spacing: 4) {
                    HStack(spacing: 3.5) {
                        Text(mood.emoji)
                            .font(.system(size: 9.5))
                        Text("STRESS")
                            .font(.system(size: 9.5, weight: .bold))
                            .foregroundColor(ThemeColors.fgMutedDark)
                    }
                    Text(hasStress ? "\(score)" : "--")
                        .font(.system(size: 20, weight: .bold, design: .rounded))
                        .foregroundColor(hasStress ? stressColor : .white.opacity(0.5))
                    HStack(spacing: 3) {
                        Circle()
                            .fill(stressColor)
                            .frame(width: 4.5, height: 4.5)
                        Text(hasStress ? level.displayName : "No Data")
                            .font(.system(size: 9, weight: .medium, design: .rounded))
                            .foregroundColor(ThemeColors.fgMutedDark)
                            .lineLimit(1)
                    }
                }
                .frame(maxWidth: .infinity, alignment: .leading)
            }

            Divider()
                .background(Color.white.opacity(0.12))

            // Secondary Biometrics Grid (HRV, SpO2, Resting HR, Sleep Score)
            VStack(spacing: 10) {
                HStack(spacing: 12) {
                    let hrvVal = healthService.currentVitals[.hrvSdnn]?.value ?? healthService.currentVitals[.hrvRmssd]?.value
                    vitalsTile(
                        icon: "waveform.path.ecg",
                        title: "HRV",
                        value: hrvVal != nil ? "\(Int(round(hrvVal!))) ms" : "--",
                        color: ThemeColors.accentPurple
                    )
                    
                    let spo2Val = healthService.currentVitals[.oxygenSaturation]?.value
                    vitalsTile(
                        icon: "lungs.fill",
                        title: "BLOOD OXYGEN",
                        value: spo2Val != nil ? "\(Int(round(spo2Val!)))%" : "--",
                        color: ThemeColors.accentBlue
                    )
                }
                
                HStack(spacing: 12) {
                    let rhrVal = healthService.currentVitals[.restingHeartRate]?.value
                    vitalsTile(
                        icon: "heart.circle.fill",
                        title: "RESTING HR",
                        value: rhrVal != nil ? "\(Int(round(rhrVal!))) bpm" : "--",
                        color: ThemeColors.accentPink
                    )
                    
                    let sleepScore = healthService.primarySleepSession?.sleepScore
                    vitalsTile(
                        icon: "bed.double.fill",
                        title: "SLEEP SCORE",
                        value: sleepScore != nil ? "\(sleepScore!)" : "--",
                        color: ThemeColors.accentCyan
                    )
                }
            }

            Spacer(minLength: 0)
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
    }

    private func vitalsTile(icon: String, title: String, value: String, color: Color) -> some View {
        HStack(spacing: 8) {
            Image(systemName: icon)
                .font(.system(size: 13, weight: .semibold))
                .foregroundColor(color)
            
            VStack(alignment: .leading, spacing: 2) {
                Text(title)
                    .font(.system(size: 8, weight: .bold))
                    .foregroundColor(ThemeColors.fgMutedDark)
                Text(value)
                    .font(.system(size: 13, weight: .bold, design: .rounded))
                    .foregroundColor(.white)
            }
            Spacer()
        }
        .padding(.vertical, 8)
        .padding(.horizontal, 10)
        .background(Color.white.opacity(0.05))
        .clipShape(RoundedRectangle(cornerRadius: 12))
    }
}

extension HealthDashboardCard: Equatable {
    public static func == (lhs: HealthDashboardCard, rhs: HealthDashboardCard) -> Bool {
        lhs.size == rhs.size &&
        lhs.uiSkin == rhs.uiSkin &&
        lhs.healthService.totalStepsToday == rhs.healthService.totalStepsToday &&
        lhs.healthService.totalActiveCalories == rhs.healthService.totalActiveCalories &&
        lhs.healthService.latestBpm == rhs.healthService.latestBpm &&
        lhs.healthService.latestBpmSource == rhs.healthService.latestBpmSource &&
        lhs.healthService.averageBpm == rhs.healthService.averageBpm &&
        lhs.healthService.restingBpm == rhs.healthService.restingBpm &&
        lhs.healthService.primarySleepSession?.id == rhs.healthService.primarySleepSession?.id &&
        lhs.healthService.currentStressScore == rhs.healthService.currentStressScore &&
        lhs.healthService.readinessAnalysis?.score == rhs.healthService.readinessAnalysis?.score
    }
}
