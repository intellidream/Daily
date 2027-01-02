import SwiftUI
import DailyCore
import AppKit

public enum TagdosEntryMode: String, CaseIterable, Identifiable {
    case note = "Quick Note"
    case tagdo = "TagDo"
    
    public var id: String { rawValue }
    
    public var iconName: String {
        switch self {
        case .note: return "square.and.pencil"
        case .tagdo: return "checklist"
        }
    }
}

public struct MenuBarCompanionView: View {
    @Environment(\.openWindow) private var openWindow
    @Environment(\.dismissWindow) private var dismissWindow
    @ObservedObject private var habitsService = HabitsService.shared
    @ObservedObject private var healthService = HealthDataService.shared
    @ObservedObject private var weatherService = WeatherService.shared
    @ObservedObject private var tagdosStore = TagdosStore.shared
    @ObservedObject private var settingsService = SettingsService.shared
    @ObservedObject private var constellation = OrbitConstellationService.shared
    @State private var isConstellationExpanded: Bool = false
    
    @State private var tagdosMode: TagdosEntryMode = .note
    @State private var quickEntryText: String = ""
    @State private var saveStatusMessage: String? = nil
    @State private var isExitHovered: Bool = false
    
    public static let standardCompanionHeight: CGFloat = 586
    
    @State private var screenAvailableHeight: CGFloat = {
        let screen = NSScreen.main ?? NSScreen.screens.first
        return screen?.visibleFrame.height ?? 800
    }()
    
    private var optimalHeight: CGFloat {
        // Safe headroom: leave margin for menu bar and dock so window never overflows any screen resolution
        let maxAllowed = max(380, screenAvailableHeight - 50)
        return min(Self.standardCompanionHeight, maxAllowed)
    }
    
    public var onOpenFullApp: ((NavigationTab?) -> Void)?
    public var onExitApp: (() -> Void)?
    
    public init(
        onOpenFullApp: ((NavigationTab?) -> Void)? = nil,
        onExitApp: (() -> Void)? = nil
    ) {
        self.onOpenFullApp = onOpenFullApp
        self.onExitApp = onExitApp
    }
    
    private func triggerHaptic() {
        LCARSSoundEngine.shared.play(.tap)
        NSHapticFeedbackManager.defaultPerformer.perform(.generic, performanceTime: .now)
    }
    
    private func openFullApp(_ tab: NavigationTab? = nil) {
        triggerHaptic()
        openWindow(id: "main")
        dismissWindow(id: "glance")
        MacOSWindowManager.shared.closeGlanceWindow()
        onOpenFullApp?(tab)
    }
    
    public var body: some View {
        LiquidGlassBackground {
            VStack(spacing: 10) {
                // Top Header Bar
                let skin = settingsService.settings.uiSkin
                let isLcars = skin.isLcars
                let p = LCARSPalette.forSkin(skin)
                if isLcars {
                    VStack(spacing: 4) {
                        LCARSSegmentedRule(
                            palette: p,
                            height: 10,
                            label: "\(LCARSStardate.string()) · \(skin.shortTag)",
                            rightEndCap: true
                        )
                        HStack(spacing: 8) {
                            Text("DAYONE GLANCE")
                                .font(.lcars(size: 16, weight: .bold))
                                .foregroundColor(p.primary)
                            Spacer()
                            if settingsService.settings.loreenVeilUnlocked {
                                let isVeiled = settingsService.settings.loreenVeilEnabled
                                Button {
                                    triggerHaptic()
                                    settingsService.update { $0.loreenVeilEnabled.toggle() }
                                } label: {
                                    Image(systemName: isVeiled ? "eye.slash.fill" : "eye.fill")
                                        .font(.system(size: 11, weight: .bold))
                                        .foregroundColor(p.textOnPill)
                                        .frame(width: 24, height: 22)
                                        .background(isVeiled ? p.primary : p.tertiary, in: Capsule())
                                }
                                .buttonStyle(.plain)
                            }
                            Button {
                                openFullApp(nil)
                            } label: {
                                Text("FULL APP")
                                    .font(.lcars(size: 11, weight: .bold))
                                    .foregroundColor(p.textOnPill)
                                    .padding(.horizontal, 8)
                                    .padding(.vertical, 3)
                                    .background(p.primary, in: Capsule())
                            }
                            .buttonStyle(.plain)
                        }
                    }
                    .padding(.horizontal, 14)
                    .padding(.top, 12)
                } else {
                HStack(spacing: 8) {
                    Image(systemName: "sparkles")
                        .font(.system(size: 15, weight: .bold))
                        .foregroundStyle(
                            LinearGradient(
                                colors: [ThemeColors.accentCyan, ThemeColors.accentBlue],
                                startPoint: .topLeading,
                                endPoint: .bottomTrailing
                            )
                        )
                    
                    Text("DayOne Glance")
                        .font(.system(size: 15, weight: .bold, design: .rounded))
                        .foregroundColor(.white)
                    
                    Spacer()

                    if settingsService.settings.loreenVeilUnlocked {
                        let isVeiled = settingsService.settings.loreenVeilEnabled
                        Button {
                            triggerHaptic()
                            settingsService.update { $0.loreenVeilEnabled.toggle() }
                        } label: {
                            Image(systemName: isVeiled ? "eye.slash.fill" : "eye.fill")
                                .font(.system(size: 11, weight: .bold))
                                .foregroundColor(isVeiled ? ThemeColors.accentCyan : Color.white.opacity(0.65))
                                .frame(width: 24, height: 24)
                                .background((isVeiled ? ThemeColors.accentCyan : Color.white).opacity(0.12), in: Circle())
                                .overlay {
                                    Circle().strokeBorder((isVeiled ? ThemeColors.accentCyan : Color.white).opacity(0.28), lineWidth: 1)
                                }
                                .contentShape(Circle())
                        }
                        .buttonStyle(.plain)
                        .help("Toggle Loreen Veil (⌘⇧L)")
                    }

                    Button {
                        openFullApp(nil)
                        DispatchQueue.main.asyncAfter(deadline: .now() + 0.2) {
                            NotificationCenter.default.post(name: .dailyOpenFeedbackCapture, object: FeedbackModule.dashboard)
                        }
                    } label: {
                        Image(systemName: "exclamationmark.bubble")
                            .font(.system(size: 11, weight: .bold))
                            .foregroundColor(Color.white.opacity(0.75))
                            .frame(width: 24, height: 24)
                            .background(Color.white.opacity(0.1), in: Circle())
                            .overlay {
                                Circle().strokeBorder(Color.white.opacity(0.2), lineWidth: 1)
                            }
                            .contentShape(Circle())
                    }
                    .buttonStyle(.plain)
                    .help("Send Feedback (⌘⇧F)")
                    
                    Button {
                        openFullApp(nil)
                    } label: {
                        HStack(spacing: 4) {
                            Text("Full App")
                                .font(.system(size: 11, weight: .semibold))
                            Image(systemName: "arrow.up.left.and.arrow.down.right")
                                .font(.system(size: 10, weight: .bold))
                        }
                        .foregroundColor(ThemeColors.accentCyan)
                        .padding(.horizontal, 8)
                        .padding(.vertical, 4)
                        .background(ThemeColors.accentCyan.opacity(0.12), in: Capsule())
                        .overlay {
                            Capsule().strokeBorder(ThemeColors.accentCyan.opacity(0.3), lineWidth: 1)
                        }
                        .contentShape(Capsule())
                    }
                    .buttonStyle(.plain)
                    .help("Open Full DayOne Window (⌘1)")
                }
                .padding(.horizontal, 16)
                .padding(.top, 14)
                }
                
                ScrollView(.vertical, showsIndicators: false) {
                    VStack(spacing: 10) {
                        // 1. Weather & Vitals Quick Row
                        weatherAndVitalsRow
                        
                        // 1b. Cosmos Night Sky Quick Glance
                        cosmosGlanceRow

                        // 1c. Orbit Constellation Quick Mesh Row
                        constellationQuickRow
                        
                        // 2. Hydration Tracker Quick Log (Bubbles)
                        waterIntakeCard
                        
                        // 3. Smokes & Tobacco Tracker (Smokes)
                        smokesIntakeCard
                        
                        // 4. TagDoS Quick Entry (Notes & Tasks)
                        tagdosQuickEntryCard
                        
                        // 5. Quick Jump Navigation Grid
                        quickNavigationGrid
                        
                        // Subtle Divider (matching WinUI Taskbar Glance)
                        Rectangle()
                            .fill(Color.white.opacity(0.1))
                            .frame(height: 1)
                            .padding(.top, 3)
                            .padding(.bottom, 2)
                        
                        // 6. Exit App Button (matching WinUI Taskbar Glance)
                        exitAppButton
                    }
                    .padding(.horizontal, 16)
                    .padding(.bottom, 16)
                }
            }
        }
        .frame(width: 360, height: optimalHeight)
        .onAppear {
            updateScreenMetrics()
            MacOSWindowManager.shared.openWindowAction = openWindow
            MacOSWindowManager.shared.dismissWindowAction = dismissWindow
        }
        .onReceive(NotificationCenter.default.publisher(for: NSApplication.didChangeScreenParametersNotification)) { _ in
            updateScreenMetrics()
        }
    }
    
    private func updateScreenMetrics() {
        let screen = NSApp.keyWindow?.screen ?? NSScreen.main ?? NSScreen.screens.first
        if let vf = screen?.visibleFrame {
            screenAvailableHeight = vf.height
        }
    }
    
    // MARK: - 1. Weather & Vitals Row
    @ViewBuilder
    private var weatherAndVitalsRow: some View {
        HStack(spacing: 10) {
            // Weather Card
            Button {
                openFullApp(.weather)
            } label: {
                GlassCard(cornerRadius: 14, padding: 10, panelCode: "01-MET") {
                    HStack(spacing: 8) {
                        let icon = WeatherConditionHelper.sfSymbol(for: weatherService.currentWeather?.weather.first?.icon ?? "")
                        Image(systemName: icon)
                            .font(.system(size: 22, weight: .medium))
                            .symbolRenderingMode(.multicolor)
                        
                        VStack(alignment: .leading, spacing: 2) {
                            Text(weatherService.currentWeather != nil ? "\(Int(round(weatherService.currentWeather!.main.temp)))°" : "--°")
                                .font(settingsService.settings.uiSkin.isLcars ? .lcarsNumeric(size: 20, weight: .bold) : .system(size: 18, weight: .bold, design: .rounded))
                                .foregroundColor(settingsService.settings.uiSkin.isLcars ? ThemeColors.lcarsPalette.textBright : .white)
                            
                            Text(weatherService.currentLocationName.isEmpty ? "Weather" : weatherService.currentLocationName)
                                .font(.system(size: 11, weight: .medium))
                                .foregroundColor(ThemeColors.fgMutedDark)
                                .lineLimit(1)
                        }
                        Spacer(minLength: 0)
                    }
                }
                .contentShape(RoundedRectangle(cornerRadius: 14))
            }
            .buttonStyle(.plain)
            
            // Health Vitals Card (Consumer Mode)
            Button {
                openFullApp(.health)
            } label: {
                GlassCard(cornerRadius: 14, padding: 10, panelCode: "04-BIO") {
                    HStack(spacing: 8) {
                        Image(systemName: "heart.fill")
                            .font(.system(size: 20))
                            .foregroundColor(ThemeColors.accentPink)
                        
                        VStack(alignment: .leading, spacing: 2) {
                            HStack(spacing: 3) {
                                Text(healthService.latestBpm != nil ? "\(Int(round(healthService.latestBpm!)))" : (healthService.restingBpm > 0 ? "\(Int(round(healthService.restingBpm)))" : "--"))
                                    .font(settingsService.settings.uiSkin.isLcars ? .lcarsNumeric(size: 20, weight: .bold) : .system(size: 18, weight: .bold, design: .rounded))
                                    .foregroundColor(settingsService.settings.uiSkin.isLcars ? ThemeColors.lcarsPalette.textBright : .white)
                                Text("bpm")
                                    .font(.system(size: 10, weight: .medium))
                                    .foregroundColor(ThemeColors.fgMutedDark)
                            }
                            
                            HStack(spacing: 2) {
                                Image(systemName: "figure.walk")
                                    .font(.system(size: 9))
                                Text("\(healthService.totalStepsToday)")
                                    .font(.system(size: 11, weight: .medium))
                            }
                            .foregroundColor(ThemeColors.accentCyan)
                        }
                        Spacer(minLength: 0)
                    }
                }
                .contentShape(RoundedRectangle(cornerRadius: 14))
            }
            .buttonStyle(.plain)
        }
    }

    // MARK: - 1c. Orbit Constellation Quick Mesh Row
    @ViewBuilder
    private var constellationQuickRow: some View {
        let onlineDevices = constellation.devices.filter(\.isOnline)
        let isLcars = settingsService.settings.uiSkin.isLcars
        let p = ThemeColors.lcarsPalette
        GlassCard(cornerRadius: 14, padding: 11, panelCode: "00-MSH") {
            VStack(spacing: 8) {
                HStack(spacing: 8) {
                    Image(systemName: "dot.radiowaves.left.and.right")
                        .font(.system(size: 13, weight: .bold))
                        .foregroundColor(constellation.isConnected ? (isLcars ? p.primary : ThemeColors.accentCyan) : .white.opacity(0.6))

                    Text(isLcars ? "SUBSPACE MESH · \(onlineDevices.count) LIVE" : "Constellation · \(onlineDevices.count) live")
                        .font(isLcars ? .lcars(size: 13, weight: .bold) : .system(size: 12, weight: .semibold))
                        .foregroundColor(isLcars ? p.textBright : .white)

                    Spacer()

                    Button {
                        LCARSSoundEngine.shared.play(.scan)
                        triggerHaptic()
                        let nextVeil = !settingsService.settings.loreenVeilEnabled
                        Task { await constellation.broadcastLoreenVeilAll(enabled: nextVeil) }
                    } label: {
                        Text(isLcars ? (settingsService.settings.loreenVeilEnabled ? "UNVEIL" : "VEIL ALL") : (settingsService.settings.loreenVeilEnabled ? "Unveil All" : "Veil All"))
                            .font(isLcars ? .lcars(size: 10.5, weight: .bold) : .system(size: 10.5, weight: .semibold))
                            .foregroundColor(isLcars ? p.textOnPill : ThemeColors.accentCyan)
                            .padding(.horizontal, 8)
                            .padding(.vertical, 3)
                            .background(isLcars ? p.primary : ThemeColors.accentCyan.opacity(0.14), in: Capsule())
                    }
                    .buttonStyle(.plain)

                    Button {
                        triggerHaptic()
                        withAnimation(.easeInOut(duration: 0.2)) {
                            isConstellationExpanded.toggle()
                        }
                    } label: {
                        Image(systemName: isConstellationExpanded ? "chevron.up" : "chevron.down")
                            .font(.system(size: 10, weight: .bold))
                            .foregroundColor(.white.opacity(0.65))
                    }
                    .buttonStyle(.plain)
                }

                // Dynamic Auto-Hide Now Playing Strip (renders only when a live Orbit peer has active media)
                if let mediaDevice = OrbitConstellationEngine.selectActiveMediaDevice(from: constellation.devices),
                   let np = mediaDevice.nowPlaying {
                    HStack(spacing: 6) {
                        Image(systemName: np.isPlaying ? "music.note" : "pause.fill")
                            .font(.system(size: 10, weight: .bold))
                            .foregroundColor(isLcars ? p.primary : ThemeColors.accentCyan)
                        VStack(alignment: .leading, spacing: 1) {
                            Text(np.displayLine)
                                .font(.system(size: 10.5, weight: .semibold))
                                .foregroundColor(.white)
                                .lineLimit(1)
                            Text("\(np.app.map { "\($0) · " } ?? "")\(mediaDevice.displayName)")
                                .font(.system(size: 9, weight: .medium))
                                .foregroundColor(isLcars ? p.accentInfo : ThemeColors.accentCyan.opacity(0.85))
                                .lineLimit(1)
                        }
                        Spacer(minLength: 2)
                        HStack(spacing: 3) {
                            Button {
                                triggerHaptic()
                                Task { await constellation.sendMedia(op: "previous", targetDeviceKey: mediaDevice.deviceKey) }
                            } label: {
                                Image(systemName: "backward.fill")
                                    .font(.system(size: 9))
                                    .foregroundColor(.white)
                                    .frame(width: 20, height: 20)
                                    .background(Color.white.opacity(0.12), in: Circle())
                            }
                            .buttonStyle(.plain)
                            Button {
                                triggerHaptic()
                                Task { await constellation.sendMedia(op: "play_pause", targetDeviceKey: mediaDevice.deviceKey) }
                            } label: {
                                Image(systemName: np.isPlaying ? "pause.fill" : "play.fill")
                                    .font(.system(size: 9.5, weight: .bold))
                                    .foregroundColor(isLcars ? p.textOnPill : ThemeColors.accentCyan)
                                    .frame(width: 22, height: 22)
                                    .background(isLcars ? p.primary : ThemeColors.accentCyan.opacity(0.22), in: Circle())
                            }
                            .buttonStyle(.plain)
                            Button {
                                triggerHaptic()
                                Task { await constellation.sendMedia(op: "next", targetDeviceKey: mediaDevice.deviceKey) }
                            } label: {
                                Image(systemName: "forward.fill")
                                    .font(.system(size: 9))
                                    .foregroundColor(.white)
                                    .frame(width: 20, height: 20)
                                    .background(Color.white.opacity(0.12), in: Circle())
                            }
                            .buttonStyle(.plain)
                            if mediaDevice.capabilities.canVolume {
                                Button {
                                    triggerHaptic()
                                    Task { await constellation.sendVolume(muted: "toggle", targetDeviceKey: mediaDevice.deviceKey) }
                                } label: {
                                    Image(systemName: mediaDevice.capabilities.isMuted == true ? "speaker.slash.fill" : "speaker.wave.2.fill")
                                        .font(.system(size: 9))
                                        .foregroundColor(mediaDevice.capabilities.isMuted == true ? .red : .white)
                                        .frame(width: 20, height: 20)
                                        .background(Color.white.opacity(0.12), in: Circle())
                                }
                                .buttonStyle(.plain)
                            }
                        }
                    }
                    .padding(.horizontal, 8)
                    .padding(.vertical, 6)
                    .background(isLcars ? p.surface : ThemeColors.accentCyan.opacity(0.10), in: RoundedRectangle(cornerRadius: 10))
                    .overlay(
                        RoundedRectangle(cornerRadius: 10)
                            .strokeBorder(isLcars ? p.primary.opacity(0.55) : ThemeColors.accentCyan.opacity(0.28), lineWidth: 1)
                    )
                }

                if isConstellationExpanded {
                    VStack(spacing: 5) {
                        ForEach(constellation.devices.prefix(5)) { dev in
                            HStack(spacing: 6) {
                                Image(systemName: dev.platform.sfSymbolName)
                                    .font(.system(size: 11))
                                    .foregroundColor(dev.isOnline ? .white : .white.opacity(0.45))
                                Text(dev.displayName)
                                    .font(.system(size: 11, weight: .medium))
                                    .foregroundColor(.white.opacity(0.9))
                                    .lineLimit(1)
                                Spacer()
                                if let bat = dev.batteryPct {
                                    Text("\(bat)%")
                                        .font(.system(size: 10.5, weight: .semibold, design: .rounded))
                                        .foregroundColor(bat <= 15 ? .red : .white.opacity(0.65))
                                }
                                Text(dev.isOnline ? dev.state.displayLabel : "Offline")
                                    .font(.system(size: 10, weight: .semibold))
                                    .foregroundColor(dev.isOnline ? Color.green : Color.gray)
                            }
                        }

                        Button {
                            triggerHaptic()
                            let rawClip = NSPasteboard.general.string(forType: .string)?.trimmingCharacters(in: .whitespacesAndNewlines) ?? ""
                            guard !rawClip.isEmpty else {
                                constellation.reportLocalNotice("Clipboard is empty", isError: true)
                                return
                            }
                            let isUrl = rawClip.lowercased().hasPrefix("http://") || rawClip.lowercased().hasPrefix("https://")
                            Task {
                                await constellation.sendDrop(
                                    text: rawClip,
                                    url: isUrl ? rawClip : nil,
                                    title: isUrl ? "Clipboard Link" : "Clipboard Text",
                                    type: isUrl ? .link : .clipboardText
                                )
                            }
                        } label: {
                            Label("Drop Clipboard to Fleet", systemImage: "doc.on.clipboard")
                                .font(.system(size: 10.5, weight: .semibold))
                                .foregroundColor(.white)
                                .frame(maxWidth: .infinity)
                                .padding(.vertical, 5)
                                .background(Color.white.opacity(0.10), in: Capsule())
                        }
                        .buttonStyle(.plain)
                        .padding(.top, 2)

                        if let status = constellation.lastAckToast, !status.isEmpty {
                            Text(status)
                                .font(.system(size: 10, weight: .medium))
                                .foregroundColor(constellation.lastStatusIsError ? Color.orange : ThemeColors.accentCyan)
                                .lineLimit(2)
                                .frame(maxWidth: .infinity, alignment: .leading)
                        }
                    }
                }
            }
        }
    }
    
    // MARK: - 2. Hydration Card (Bubbles: 100 Coffee, 150 Water, 300 Water)
    @ViewBuilder
    private var waterIntakeCard: some View {
        let isLcars = settingsService.settings.uiSkin.isLcars
        let p = ThemeColors.lcarsPalette
        GlassCard(cornerRadius: 14, padding: 12, panelCode: "06-H2O") {
            VStack(spacing: 10) {
                HStack {
                    HStack(spacing: 6) {
                        Image(systemName: "drop.fill")
                            .foregroundColor(ThemeColors.accentCyan)
                        Text(isLcars ? "WATER & HYDRATION" : "Water & Hydration")
                            .font(isLcars ? .lcars(size: 13.5, weight: .bold) : .system(size: 13, weight: .semibold))
                            .foregroundColor(isLcars ? p.textBright : .white)
                    }
                    
                    Spacer()
                    
                    Text("\(Int(round(habitsService.waterTotalToday))) / \(Int(round(habitsService.waterGoal))) ml")
                        .font(isLcars ? .lcarsNumeric(size: 12.5, weight: .bold) : .system(size: 12, weight: .bold, design: .rounded))
                        .foregroundColor(ThemeColors.accentCyan)
                }
                
                // Progress Bar
                GeometryReader { geo in
                    let progress = min(1.0, habitsService.waterProgressPercent)
                    ZStack(alignment: .leading) {
                        Capsule()
                            .fill(Color.white.opacity(0.12))
                            .frame(height: 7)
                        
                        Capsule()
                            .fill(
                                LinearGradient(
                                    colors: [ThemeColors.accentBlue, ThemeColors.accentCyan],
                                    startPoint: .leading,
                                    endPoint: .trailing
                                )
                            )
                            .frame(width: max(4, geo.size.width * CGFloat(progress)), height: 7)
                    }
                }
                .frame(height: 7)
                
                // Quick Log Buttons (Parity with iOS & Widgets: 100 Coffee, 150 Water, 300 Water)
                HStack(spacing: 8) {
                    // +100 Coffee
                    Button {
                        triggerHaptic()
                        habitsService.logWater(amountMl: 100, drink: "Coffee")
                    } label: {
                        HStack(spacing: 4) {
                            Image(systemName: "cup.and.saucer.fill")
                                .font(.system(size: 10))
                            Text("100")
                                .font(.system(size: 11, weight: .bold, design: .rounded))
                        }
                        .foregroundColor(Color(hex: "#F59E0B"))
                        .frame(maxWidth: .infinity)
                        .frame(height: 28)
                        .background(Color(hex: "#F59E0B").opacity(0.15), in: Capsule())
                        .overlay(Capsule().strokeBorder(Color(hex: "#F59E0B").opacity(0.3), lineWidth: 1))
                        .contentShape(Capsule())
                    }
                    .buttonStyle(.plain)
                    
                    // +150 Water
                    Button {
                        triggerHaptic()
                        habitsService.logWater(amountMl: 150, drink: "Water")
                    } label: {
                        HStack(spacing: 4) {
                            Image(systemName: "drop")
                                .font(.system(size: 11))
                            Text("150")
                                .font(.system(size: 11, weight: .bold, design: .rounded))
                        }
                        .foregroundColor(ThemeColors.accentCyan)
                        .frame(maxWidth: .infinity)
                        .frame(height: 28)
                        .background(ThemeColors.accentCyan.opacity(0.14), in: Capsule())
                        .overlay(Capsule().strokeBorder(ThemeColors.accentCyan.opacity(0.28), lineWidth: 1))
                        .contentShape(Capsule())
                    }
                    .buttonStyle(.plain)
                    
                    // +300 Water
                    Button {
                        triggerHaptic()
                        habitsService.logWater(amountMl: 300, drink: "Water")
                    } label: {
                        HStack(spacing: 4) {
                            Image(systemName: "drop.fill")
                                .font(.system(size: 11))
                            Text("300")
                                .font(.system(size: 11, weight: .bold, design: .rounded))
                        }
                        .foregroundColor(ThemeColors.accentCyan)
                        .frame(maxWidth: .infinity)
                        .frame(height: 28)
                        .background(ThemeColors.accentCyan.opacity(0.14), in: Capsule())
                        .overlay(Capsule().strokeBorder(ThemeColors.accentCyan.opacity(0.28), lineWidth: 1))
                        .contentShape(Capsule())
                    }
                    .buttonStyle(.plain)
                }
            }
        }
    }
    
    // MARK: - 3. Smokes & Tobacco Card (Dedicated Tile: Cig & Heat)
    @ViewBuilder
    private var smokesIntakeCard: some View {
        GlassCard(cornerRadius: 14, padding: 12, panelCode: "06-SMK") {
            VStack(spacing: 10) {
                HStack {
                    HStack(spacing: 6) {
                        Image(systemName: "flame.fill")
                            .foregroundColor(Color(hex: "#EF4444"))
                        Text(settingsService.settings.uiSkin.isLcars ? "SMOKES" : "Smokes")
                            .font(settingsService.settings.uiSkin.isLcars ? .lcars(size: 13.5, weight: .bold) : .system(size: 13, weight: .semibold))
                            .foregroundColor(settingsService.settings.uiSkin.isLcars ? ThemeColors.lcarsPalette.textBright : .white)
                    }
                    
                    Spacer()
                    
                    let total = habitsService.smokesTotalToday
                    let base = habitsService.smokesBaselineCount
                    HStack(spacing: 2) {
                        Text("\(total)")
                            .font(.system(size: 12, weight: .bold, design: .rounded))
                            .foregroundColor(total > base && base > 0 ? Color(hex: "#FF3B30") : Color(hex: "#EF4444"))
                        Text("/ \(base)")
                            .font(.system(size: 10, weight: .semibold, design: .rounded))
                            .foregroundColor(Color.white.opacity(0.6))
                    }
                }
                
                // Progress Bar
                GeometryReader { geo in
                    let base = max(1, habitsService.smokesBaselineCount)
                    let progress = min(1.0, Double(habitsService.smokesTotalToday) / Double(base))
                    ZStack(alignment: .leading) {
                        Capsule()
                            .fill(Color.white.opacity(0.12))
                            .frame(height: 7)
                        
                        Capsule()
                            .fill(
                                LinearGradient(
                                    colors: [Color(hex: "#3B82F6"), Color(hex: "#EF4444")],
                                    startPoint: .leading,
                                    endPoint: .trailing
                                )
                            )
                            .frame(width: max(4, geo.size.width * CGFloat(progress)), height: 7)
                    }
                }
                .frame(height: 7)
                
                // Quick Action Buttons (Parity with iOS & Widgets: Cig & Heat)
                HStack(spacing: 8) {
                    // +1 Cig (Combustible Cigarette)
                    Button {
                        triggerHaptic()
                        habitsService.logSmoke(preset: .cigarette)
                    } label: {
                        HStack(spacing: 5) {
                            Image(systemName: "flame.fill")
                                .font(.system(size: 10))
                            Text("Cig")
                                .font(.system(size: 11, weight: .bold, design: .rounded))
                        }
                        .foregroundColor(Color(hex: "#EF4444"))
                        .frame(maxWidth: .infinity)
                        .frame(height: 28)
                        .background(Color(hex: "#EF4444").opacity(0.16), in: Capsule())
                        .overlay(Capsule().strokeBorder(Color(hex: "#EF4444").opacity(0.32), lineWidth: 1))
                        .contentShape(Capsule())
                    }
                    .buttonStyle(.plain)
                    .help("Log 1 Cigarette")
                    
                    // +1 Heat (Heated Tobacco)
                    Button {
                        triggerHaptic()
                        habitsService.logSmoke(preset: .heated)
                    } label: {
                        HStack(spacing: 5) {
                            Image(systemName: "bolt.fill")
                                .font(.system(size: 10))
                            Text("Heat")
                                .font(.system(size: 11, weight: .bold, design: .rounded))
                        }
                        .foregroundColor(Color(hex: "#3B82F6"))
                        .frame(maxWidth: .infinity)
                        .frame(height: 28)
                        .background(Color(hex: "#3B82F6").opacity(0.16), in: Capsule())
                        .overlay(Capsule().strokeBorder(Color(hex: "#3B82F6").opacity(0.32), lineWidth: 1))
                        .contentShape(Capsule())
                    }
                    .buttonStyle(.plain)
                    .help("Log 1 Heated Tobacco Stick")
                }
            }
        }
    }
    
    // MARK: - 4. TagDoS Quick Entry (Dual Mode: Note vs TagDo)
    @ViewBuilder
    private var tagdosQuickEntryCard: some View {
        GlassCard(cornerRadius: 14, padding: 12, panelCode: "08-OPS") {
            VStack(alignment: .leading, spacing: 8) {
                HStack {
                    Image(systemName: "checklist")
                        .foregroundColor(ThemeColors.accentGreen)
                    Text(settingsService.settings.uiSkin.isLcars ? "TAGDOS QUICK ENTRY" : "TagDoS Quick Entry")
                        .font(settingsService.settings.uiSkin.isLcars ? .lcars(size: 13.5, weight: .bold) : .system(size: 13, weight: .semibold))
                        .foregroundColor(settingsService.settings.uiSkin.isLcars ? ThemeColors.lcarsPalette.textBright : .white)
                    
                    Spacer()
                    
                    if let status = saveStatusMessage {
                        Text(status)
                            .font(.system(size: 10.5, weight: .bold))
                            .foregroundColor(ThemeColors.accentGreen)
                            .transition(.opacity)
                    }
                }
                
                // Mode Toggle: Note vs TagDo
                HStack(spacing: 6) {
                    ForEach(TagdosEntryMode.allCases) { mode in
                        Button {
                            triggerHaptic()
                            withAnimation(.easeInOut(duration: 0.15)) {
                                tagdosMode = mode
                            }
                        } label: {
                            HStack(spacing: 4) {
                                Image(systemName: mode.iconName)
                                    .font(.system(size: 10))
                                Text(mode.rawValue)
                                    .font(.system(size: 11, weight: tagdosMode == mode ? .bold : .medium))
                            }
                            .foregroundColor(tagdosMode == mode ? .white : Color.white.opacity(0.6))
                            .padding(.horizontal, 8)
                            .padding(.vertical, 4)
                            .background(
                                Capsule()
                                    .fill(tagdosMode == mode ? ThemeColors.accentGreen.opacity(0.25) : Color.white.opacity(0.06))
                            )
                            .overlay(
                                Capsule()
                                    .strokeBorder(tagdosMode == mode ? ThemeColors.accentGreen.opacity(0.5) : Color.clear, lineWidth: 1)
                            )
                            .contentShape(Capsule())
                        }
                        .buttonStyle(.plain)
                    }
                    
                    Spacer()
                    
                    Button {
                        triggerHaptic()
                        onOpenFullApp?(.tagdos)
                    } label: {
                        HStack(spacing: 2) {
                            Text("Hub (⌘3)")
                                .font(.system(size: 10, weight: .medium))
                            Image(systemName: "arrow.up.right")
                                .font(.system(size: 8))
                        }
                        .foregroundColor(ThemeColors.accentGreen)
                    }
                    .buttonStyle(.plain)
                    .help("Open TagDoS in full window")
                }
                
                // Input TextField + Submit Button
                HStack(spacing: 8) {
                    TextField(
                        tagdosMode == .note ? "Add note (saved to TagDoS Notes tab)..." : "Add mental tag (e.g. BUY/GROC, CALL/MOM)...",
                        text: $quickEntryText
                    )
                    .textFieldStyle(.plain)
                    .font(.system(size: 11.5))
                    .foregroundColor(.white)
                    .padding(8)
                    .background(Color.white.opacity(0.08), in: RoundedRectangle(cornerRadius: 8))
                    .onSubmit {
                        submitTagdosEntry()
                    }
                    
                    Button {
                        submitTagdosEntry()
                    } label: {
                        Image(systemName: "arrow.up.circle.fill")
                            .font(.system(size: 22))
                            .foregroundColor(quickEntryText.trimmingCharacters(in: .whitespaces).isEmpty ? Color.white.opacity(0.2) : ThemeColors.accentGreen)
                    }
                    .buttonStyle(.plain)
                    .disabled(quickEntryText.trimmingCharacters(in: .whitespaces).isEmpty)
                }
                
                // Context helper text explaining target destination
                HStack(spacing: 4) {
                    Image(systemName: "info.circle")
                        .font(.system(size: 9))
                    Text(tagdosMode == .note ? "Saves to TagDoS Notes tab (accessible in ⌘3 -> Notes)" : "Adds as an active task pill to TagDoS Stream 1 (⌘3)")
                        .font(.system(size: 9.5))
                }
                .foregroundColor(ThemeColors.fgMutedDark)
            }
        }
    }
    
    // MARK: - 1b. Cosmos Night Sky Glance Row
    @ViewBuilder
    private var cosmosGlanceRow: some View {
        let lat = weatherService.currentWeather?.coord?.lat ?? 44.4323
        let lon = weatherService.currentWeather?.coord?.lon ?? 26.1063
        let moon = AstronomyService.shared.moonPhase(observer: (lat, lon))
        let bortle = CosmosCatalogService.shared.bortleClass(latitude: lat, longitude: lon)
        let cond = AstronomyService.shared.evaluateStargazingConditions(
            observer: (lat, lon),
            cloudCoverTotal: weatherService.currentWeather?.clouds?.all,
            cloudCoverLow: nil,
            cloudCoverMid: nil,
            cloudCoverHigh: nil,
            bortleClass: bortle
        )
        let visibleCount = [CelestialBody.mercury, .venus, .mars, .jupiter, .saturn].filter {
            AstronomyService.shared.coordinates(of: $0, for: (lat, lon, 0.0)).isVisible
        }.count

        Button {
            openFullApp(.cosmos)
        } label: {
            GlassCard(cornerRadius: 14, padding: 10, panelCode: "02-AST") {
                HStack(spacing: 10) {
                    Image(systemName: moon.quarter.sfSymbol)
                        .font(.system(size: 18, weight: .semibold))
                        .foregroundColor(ThemeColors.accentCyan)

                    VStack(alignment: .leading, spacing: 2) {
                        Text(settingsService.settings.uiSkin.isLcars ? "COSMOS • NIGHT SKY" : "Cosmos • Night Sky")
                            .font(settingsService.settings.uiSkin.isLcars ? .lcars(size: 13, weight: .bold) : .system(size: 12.5, weight: .semibold))
                            .foregroundColor(.white)
                        Text("\(moon.quarter.displayName) (\(moon.illuminationPercent)%) • \(visibleCount) planets up")
                            .font(.system(size: 10.5, weight: .medium))
                            .foregroundColor(ThemeColors.fgMutedDark)
                            .lineLimit(1)
                    }

                    Spacer(minLength: 4)

                    Text("\(cond.score)/100")
                        .font(.system(size: 11, weight: .bold, design: .rounded))
                        .foregroundColor(ThemeColors.accentCyan)
                        .padding(.horizontal, 8)
                        .padding(.vertical, 3)
                        .background(ThemeColors.accentCyan.opacity(0.14), in: Capsule())
                }
            }
            .contentShape(RoundedRectangle(cornerRadius: 14))
        }
        .buttonStyle(.plain)
        .help("Open Cosmos Observatory (⌘8)")
    }

    // MARK: - 5. Quick Jump Navigation Grid
    @ViewBuilder
    private var quickNavigationGrid: some View {
        HStack(spacing: 6) {
            quickNavButton(title: "Money", icon: "wallet.bifold.fill", color: ThemeColors.accentGreen, tab: .finances)
            quickNavButton(title: "Health", icon: "heart.fill", color: ThemeColors.accentPink, tab: .health)
            quickNavButton(title: "Habits", icon: "drop.fill", color: ThemeColors.accentCyan, tab: .habits)
            quickNavButton(title: "TagDoS", icon: "checklist", color: ThemeColors.accentOrange, tab: .tagdos)
            quickNavButton(title: "News", icon: "newspaper.fill", color: ThemeColors.accentBlue, tab: .news)
            quickNavButton(title: "Cosmos", icon: "moon.stars.fill", color: Color(hex: "#B388FF"), tab: .cosmos)
            quickNavButton(title: "Prism", icon: "safari.fill", color: ThemeColors.accentCyan, tab: .prism)
            if SettingsService.shared.settings.positronEnabled {
                quickNavButton(title: "Positron", icon: "cpu.fill", color: Color(hex: "#38BDF8"), tab: .positron)
            }
        }
        .padding(.top, 4)
    }
    
    @ViewBuilder
    private func quickNavButton(title: String, icon: String, color: Color, tab: NavigationTab) -> some View {
        Button {
            openFullApp(tab)
        } label: {
            VStack(spacing: 4) {
                Image(systemName: icon)
                    .font(.system(size: 15))
                    .foregroundColor(color)
                Text(title)
                    .font(.system(size: 10, weight: .medium))
                    .foregroundColor(Color.white.opacity(0.8))
            }
            .frame(maxWidth: .infinity)
            .padding(.vertical, 8)
            .background(Color.white.opacity(0.08), in: RoundedRectangle(cornerRadius: 10))
            .contentShape(RoundedRectangle(cornerRadius: 10))
        }
        .buttonStyle(.plain)
    }
    
    // MARK: - 6. Exit App Button
    @ViewBuilder
    private var exitAppButton: some View {
        let isLcars = settingsService.settings.uiSkin.isLcars
        let p = ThemeColors.lcarsPalette
        Button {
            LCARSSoundEngine.shared.play(.alert)
            if let onExitApp = onExitApp {
                onExitApp()
            } else {
                NSApplication.shared.terminate(nil)
                DispatchQueue.main.asyncAfter(deadline: .now() + 0.15) {
                    exit(0)
                }
            }
        } label: {
            HStack(spacing: 6) {
                Image(systemName: "power")
                    .font(.system(size: 11, weight: .semibold))
                Text(isLcars ? "EXIT DAYONE" : "Exit DayOne")
                    .font(isLcars ? .lcars(size: 12, weight: .bold) : .system(size: 11, weight: .medium))
            }
            .foregroundColor(isLcars ? p.textOnPill : (isExitHovered ? Color.red.opacity(0.95) : ThemeColors.fgMutedDark))
            .frame(maxWidth: .infinity)
            .padding(.vertical, 7)
            .background(
                RoundedRectangle(cornerRadius: isLcars ? 16 : 8)
                    .fill(isLcars ? (isExitHovered ? p.alert : p.alert.opacity(0.88)) : (isExitHovered ? Color.red.opacity(0.12) : Color.white.opacity(0.04)))
            )
            .overlay {
                if isExitHovered && !isLcars {
                    RoundedRectangle(cornerRadius: 8)
                        .strokeBorder(Color.red.opacity(0.25), lineWidth: 1)
                }
            }
            .contentShape(RoundedRectangle(cornerRadius: isLcars ? 16 : 8))
        }
        .buttonStyle(.plain)
        .onHover { hovering in
            isExitHovered = hovering
        }
        .help("Completely quit DayOne (⌘Q)")
    }
    
    // MARK: - TagDoS Submission Logic
    private func submitTagdosEntry() {
        let trimmed = quickEntryText.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmed.isEmpty else { return }
        LCARSSoundEngine.shared.play(.confirm)
        NSHapticFeedbackManager.defaultPerformer.perform(.generic, performanceTime: .now)
        
        switch tagdosMode {
        case .note:
            tagdosStore.createQuickNote(title: "Quick Memo", content: trimmed)
            withAnimation {
                saveStatusMessage = "✓ Saved to Notes!"
            }
        case .tagdo:
            if let firstStream = tagdosStore.streams.first {
                tagdosStore.addPill(streamId: firstStream.id, clusterIndex: 0, text: trimmed)
                withAnimation {
                    saveStatusMessage = "✓ Added to Stream 1!"
                }
            } else {
                tagdosStore.createQuickNote(title: "Quick Memo", content: trimmed)
                withAnimation {
                    saveStatusMessage = "✓ Saved to Notes!"
                }
            }
        }
        
        quickEntryText = ""
        DispatchQueue.main.asyncAfter(deadline: .now() + 2.5) {
            withAnimation {
                saveStatusMessage = nil
            }
        }
    }
}
