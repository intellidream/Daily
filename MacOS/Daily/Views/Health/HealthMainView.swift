import SwiftUI
import DailyCore

/// Master Health & Vitals screen integrating multi-device telemetry, clinical sleep studio, and evolution trends.
public struct HealthMainView: View {
    @ObservedObject private var healthService = HealthDataService.shared
    @ObservedObject private var settingsService = SettingsService.shared
    @State private var dragStartSubTab: HealthSubTab? = nil
    @State private var hasSwitchedSubTabInDrag: Bool = false
    @State private var showingDatePicker = false
    @State private var showDeviceMenu = false
    @State private var showDevicePrioritySheet = false
    public var onNavigateBack: (() -> Void)? = nil
    
    private func triggerHaptic() {
        #if canImport(UIKit)
        UIImpactFeedbackGenerator(style: .medium).impactOccurred()
        #endif
    }
    
    public init(onNavigateBack: (() -> Void)? = nil) {
        self.onNavigateBack = onNavigateBack
        let args = ProcessInfo.processInfo.arguments
        if args.contains("-healthSubTabReadiness") {
            healthService.activeSubTab = .readiness
        } else if args.contains("-healthSubTabSleep") || args.contains("-testSleepStudio") {
            healthService.activeSubTab = .sleep
        } else if args.contains("-healthSubTabStress") {
            healthService.activeSubTab = .stress
        } else if args.contains("-healthSubTabTrends") {
            healthService.activeSubTab = .trends
        } else if args.contains("-healthSubTabVitals") {
            healthService.activeSubTab = .vitals
        }
        if args.contains("-healthPrevDay") {
            healthService.prevDay()
        }
        if args.contains("-showDeviceMenu") {
            _showDeviceMenu = State(initialValue: true)
        }
    }
    
    public var body: some View {
        ZStack(alignment: .topTrailing) {
            VStack(spacing: 0) {
                // Top Header Bar: Back Button, Centered Date Navigator & Device Selector Menu
                headerBar
                    .padding(.horizontal, 20)
                    .padding(.top, 8)
                    .padding(.bottom, 12)
            
            ScrollView(.vertical, showsIndicators: false) {
                VStack(spacing: 16) {
                    // Sub-Tab Switcher (Overview, Sleep, Stress, Vitals, Trends)
                    subTabSwitcher
                    
                    // Main Content Based on Active Sub-Tab
                    switch healthService.activeSubTab {
                    case .overview:
                        overviewSection
                    case .readiness:
                        ReadinessStudioView()
                    case .sleep:
                        SleepStudioView()
                    case .stress:
                        StressStudioView()
                    case .vitals:
                        vitalsSection
                    case .trends:
                        HealthTrendsView()
                    }
                }
                .frame(maxWidth: .infinity)
                .padding(.horizontal, 20)
                .padding(.bottom, 110) // Room for FloatingGlassCapsule
            }
                .simultaneousGesture(
                    DragGesture(minimumDistance: 25, coordinateSpace: .local)
                        .onEnded { value in
                            let dx = value.translation.width
                            let dy = value.translation.height
                            let startX = value.startLocation.x
                            guard startX > 60 else { return } // Preserve edge-swipe back to Dashboard
                            guard abs(dx) > abs(dy) * 1.8 && abs(dx) > 55 else { return }
                            
                            let tabs = HealthSubTab.allCases
                            guard let currentIndex = tabs.firstIndex(of: healthService.activeSubTab) else { return }
                            if dx > 0 && currentIndex < tabs.count - 1 {
                                triggerHaptic()
                                withAnimation(.spring(response: 0.38, dampingFraction: 0.82)) {
                                    healthService.activeSubTab = tabs[currentIndex + 1]
                                }
                            } else if dx < 0 && currentIndex > 0 {
                                triggerHaptic()
                                withAnimation(.spring(response: 0.38, dampingFraction: 0.82)) {
                                    healthService.activeSubTab = tabs[currentIndex - 1]
                                }
                            }
                        }
                )
                .refreshable {
                    await healthService.loadDataForSelectedDate(forceRefresh: true)
                }
                .task {
                    await healthService.loadDataForSelectedDate()
                }
                .sheet(isPresented: $showingDatePicker) {
                    NavigationStack {
                        LiquidGlassBackground {
                            VStack {
                                DatePicker("Select Date", selection: Binding(
                                    get: { healthService.selectedDate },
                                    set: { healthService.selectDate($0) }
                                ), displayedComponents: [.date])
                                .datePickerStyle(.graphical)
                                .padding()
                                .background(Color.white.opacity(0.08))
                                .clipShape(RoundedRectangle(cornerRadius: 16))
                                .padding(20)
                                
                                Button("Confirm") {
                                    showingDatePicker = false
                                }
                                .font(.system(size: 15, weight: .bold))
                                .foregroundColor(.white)
                                .padding(.horizontal, 30)
                                .padding(.vertical, 12)
                                .background(ThemeColors.accentCyan)
                                .clipShape(Capsule())
                                
                                Spacer()
                            }
                            .padding(.top, 20)
                            .navigationTitle("Select Date")
                            .navigationBarTitleDisplayMode(.inline)
                            .toolbar {
                                ToolbarItem(placement: .topBarTrailing) {
                                    Button("Done") {
                                        showingDatePicker = false
                                    }
                                    .foregroundColor(.white)
                                }
                            }
                        }
                    }
                    .presentationDetents([.medium])
                }
                .sheet(isPresented: $showDevicePrioritySheet) {
                    DevicePriorityModalView(
                        healthService: healthService,
                        onDismiss: { showDevicePrioritySheet = false }
                    )
                    .frame(minWidth: 440, minHeight: 380)
                }
            }
            
            deviceDropdownOverlay
        }
    }
    
    // MARK: - Header Bar
    
    private var headerBar: some View {
        let skin = settingsService.settings.uiSkin
        let isLcars = skin.isLcars
        let p = LCARSPalette.forSkin(skin)
        return VStack(spacing: isLcars ? 6 : 0) {
            HStack(alignment: .center, spacing: isLcars ? 6 : 10) {
                // Back Button
                Button {
                    if isLcars { LCARSSoundEngine.shared.play(.back) }
                    onNavigateBack?()
                } label: {
                    if isLcars {
                        HStack(spacing: 4) {
                            Image(systemName: "chevron.left")
                                .font(.system(size: 11, weight: .black))
                            Text("BACK")
                                .font(.lcars(size: 11.5, weight: .bold))
                        }
                        .foregroundColor(p.textOnPill)
                        .padding(.horizontal, 11)
                        .frame(height: 32)
                        .background(
                            UnevenRoundedRectangle(topLeadingRadius: 15, bottomLeadingRadius: 15, bottomTrailingRadius: 3, topTrailingRadius: 3, style: .continuous)
                                .fill(p.primary)
                        )
                    } else {
                        Image(systemName: "chevron.left")
                            .font(.system(size: 14, weight: .bold))
                            .foregroundColor(.white)
                            .frame(width: 36, height: 36)
                            .background(
                                Circle().fill(Color.white.opacity(0.08))
                                    .overlay(Circle().strokeBorder(Color.white.opacity(0.12), lineWidth: 1))
                            )
                    }
                }
                .buttonStyle(.plain)
                
                Spacer()
                
                // Centered Date Navigator
                dayNavigatorBar
                
                Spacer()
                
                // Top Right Device/Source Selector Button with Dropdown Menu
                deviceSelectorMenu
            }
            if isLcars {
                LCARSSegmentedRule(palette: p, height: 3, label: "BIOMETRICS // SICKBAY", rightEndCap: true)
            }
        }
    }
    
    // MARK: - Device Selector Menu & Dropdown
    
    private var deviceSelectorMenu: some View {
        let skin = settingsService.settings.uiSkin
        let isLcars = skin.isLcars
        let p = LCARSPalette.forSkin(skin)
        return Button {
            if isLcars { LCARSSoundEngine.shared.play(.tap) } else { triggerHaptic() }
            withAnimation(.spring(response: 0.28, dampingFraction: 0.8)) {
                showDeviceMenu.toggle()
            }
        } label: {
            let isFiltered = healthService.selectedDeviceSource != nil
            let activeColor = Color(hex: healthService.selectedDeviceSource?.colorHex ?? "#00E5FF")
            let iconName = healthService.selectedDeviceSource?.systemImage ?? "applewatch.radiowaves.left.and.right"
            if isLcars {
                HStack(spacing: 4) {
                    Image(systemName: iconName)
                        .font(.system(size: 12, weight: .bold))
                    Text(isFiltered ? "SRC" : "ALL")
                        .font(.lcars(size: 11, weight: .bold))
                }
                .foregroundColor(p.textOnPill)
                .padding(.horizontal, 10)
                .frame(height: 32)
                .background(
                    UnevenRoundedRectangle(topLeadingRadius: 3, bottomLeadingRadius: 3, bottomTrailingRadius: 15, topTrailingRadius: 15, style: .continuous)
                        .fill(isFiltered ? p.tertiary : p.secondary)
                )
            } else {
                Image(systemName: iconName)
                    .font(.system(size: 14, weight: .semibold))
                    .foregroundColor(isFiltered ? activeColor : .white.opacity(0.85))
                    .frame(width: 36, height: 36)
                    .background(
                        Circle().fill(isFiltered ? activeColor.opacity(0.2) : Color.white.opacity(0.08))
                            .overlay(Circle().strokeBorder(isFiltered ? activeColor.opacity(0.6) : Color.white.opacity(0.12), lineWidth: 1))
                    )
                    .shadow(color: isFiltered ? activeColor.opacity(0.3) : .clear, radius: 4)
            }
        }
        .buttonStyle(.plain)
    }
    
    @ViewBuilder
    private var deviceDropdownOverlay: some View {
        if showDeviceMenu {
            ZStack(alignment: .topTrailing) {
                Color.black.opacity(0.4)
                    .ignoresSafeArea()
                    .onTapGesture {
                        withAnimation(.spring(response: 0.25, dampingFraction: 0.85)) {
                            showDeviceMenu = false
                        }
                    }
                
                VStack(alignment: .leading, spacing: 4) {
                    // All Devices Option
                    Button {
                        triggerHaptic()
                        withAnimation(.spring(response: 0.3, dampingFraction: 0.75)) {
                            healthService.setDeviceFilter(nil as DeviceSource?)
                            showDeviceMenu = false
                        }
                    } label: {
                        HStack(spacing: 10) {
                            Image(systemName: "square.grid.2x2.fill")
                                .font(.system(size: 13, weight: .bold))
                                .foregroundColor(ThemeColors.accentCyan)
                                .frame(width: 20)
                            
                            Text("All Devices")
                                .font(.system(size: 13, weight: .bold, design: .rounded))
                                .foregroundColor(.white)
                            
                            Spacer()
                            
                            if healthService.selectedDeviceSource == nil {
                                Image(systemName: "checkmark")
                                    .font(.system(size: 12, weight: .bold))
                                    .foregroundColor(ThemeColors.accentCyan)
                            }
                        }
                        .padding(.horizontal, 12)
                        .padding(.vertical, 8)
                        .contentShape(Rectangle())
                    }
                    .buttonStyle(.plain)
                    
                    Divider()
                        .background(Color.white.opacity(0.12))
                        .padding(.horizontal, 8)
                    
                    ForEach(healthService.availableSources) { source in
                        let sColor = Color(hex: source.colorHex)
                        Button {
                            triggerHaptic()
                            withAnimation(.spring(response: 0.3, dampingFraction: 0.75)) {
                                healthService.setDeviceFilter(source)
                                showDeviceMenu = false
                            }
                        } label: {
                            HStack(spacing: 8) {
                                // 1. Solid color circle
                                Circle()
                                    .fill(sColor)
                                    .frame(width: 8, height: 8)
                                    .shadow(color: sColor.opacity(0.8), radius: 3)
                                
                                // 2. Hardware icon in color
                                Image(systemName: source.systemImage)
                                    .font(.system(size: 13, weight: .bold))
                                    .foregroundColor(sColor)
                                    .frame(width: 18)
                                
                                // 3. Name in color
                                Text(source.displayName)
                                    .font(.system(size: 12.5, weight: .bold, design: .rounded))
                                    .foregroundColor(sColor)
                                    .lineLimit(1)
                                
                                Spacer(minLength: 8)
                                
                                if healthService.selectedDeviceSource == source {
                                    Image(systemName: "checkmark")
                                        .font(.system(size: 12, weight: .bold))
                                        .foregroundColor(sColor)
                                }
                            }
                            .padding(.horizontal, 12)
                            .padding(.vertical, 8)
                            .contentShape(Rectangle())
                        }
                        .buttonStyle(.plain)
                    }
                    
                    if !healthService.configurableSources.isEmpty {
                        Divider()
                            .background(Color.white.opacity(0.12))
                            .padding(.horizontal, 8)
                        
                        Button {
                            triggerHaptic()
                            withAnimation(.spring(response: 0.25, dampingFraction: 0.85)) {
                                showDeviceMenu = false
                            }
                            showDevicePrioritySheet = true
                        } label: {
                            HStack(spacing: 10) {
                                Image(systemName: "slider.horizontal.3")
                                    .font(.system(size: 13, weight: .bold))
                                    .foregroundColor(ThemeColors.accentCyan)
                                    .frame(width: 20)
                                
                                Text("Device Priority...")
                                    .font(.system(size: 12.5, weight: .semibold, design: .rounded))
                                    .foregroundColor(.white.opacity(0.9))
                                
                                Spacer()
                                
                                Image(systemName: "chevron.right")
                                    .font(.system(size: 10, weight: .bold))
                                    .foregroundColor(ThemeColors.fgMutedDark)
                            }
                            .padding(.horizontal, 12)
                            .padding(.vertical, 8)
                            .contentShape(Rectangle())
                        }
                        .buttonStyle(.plain)
                    }
                }
                .padding(.vertical, 8)
                .frame(width: 260)
                .background(
                    RoundedRectangle(cornerRadius: 18)
                        .fill(ThemeColors.panelElevated.opacity(0.96))
                        .overlay(
                            RoundedRectangle(cornerRadius: 18)
                                .strokeBorder(Color.white.opacity(0.18), lineWidth: 1)
                        )
                )
                .shadow(color: Color.black.opacity(0.6), radius: 24, y: 10)
                .padding(.top, 54)
                .padding(.trailing, 20)
                .transition(.asymmetric(
                    insertion: .opacity.combined(with: .scale(scale: 0.92, anchor: .topTrailing)),
                    removal: .opacity.combined(with: .scale(scale: 0.95, anchor: .topTrailing))
                ))
            }
        }
    }
    
    // MARK: - Day Navigator Bar
    
    private var dayNavigatorBar: some View {
        let skin = settingsService.settings.uiSkin
        let isLcars = skin.isLcars
        let p = LCARSPalette.forSkin(skin)
        return HStack(spacing: isLcars ? 6 : 8) {
            // Previous Day Button
            Button {
                if isLcars { LCARSSoundEngine.shared.play(.tap) }
                healthService.goToPreviousDay()
            } label: {
                Image(systemName: "chevron.left")
                    .font(.system(size: 11, weight: .bold))
                    .foregroundColor(isLcars ? p.textOnPill : .white)
                    .frame(width: 24, height: 24)
                    .background(isLcars ? AnyShape(RoundedRectangle(cornerRadius: 4, style: .continuous)).fill(p.secondary) : AnyShape(Circle()).fill(Color.white.opacity(0.08)))
            }
            .buttonStyle(.plain)
            
            // Calendar Button with Icon and Date Title
            Button {
                if isLcars { LCARSSoundEngine.shared.play(.tap) }
                showingDatePicker = true
            } label: {
                HStack(spacing: 6) {
                    Image(systemName: "calendar")
                        .font(.system(size: 12, weight: .semibold))
                        .foregroundColor(isLcars ? p.primary : ThemeColors.accentCyan)
                    
                    Text(isLcars ? healthService.formattedDateTitle.uppercased() : healthService.formattedDateTitle)
                        .font(isLcars ? .lcars(size: 13.5, weight: .bold) : .system(size: 14, weight: .bold, design: .rounded))
                        .foregroundColor(isLcars ? p.textPrimary : .white)
                }
            }
            .buttonStyle(.plain)
            
            // Jump to Today or Next Day Button
            if !healthService.isToday {
                Button {
                    if isLcars { LCARSSoundEngine.shared.play(.confirm) }
                    healthService.goToToday()
                } label: {
                    Text(isLcars ? "TODAY" : "Today")
                        .font(isLcars ? .lcars(size: 10.5, weight: .bold) : .system(size: 10, weight: .bold))
                        .foregroundColor(isLcars ? p.textOnPill : ThemeColors.accentCyan)
                        .padding(.horizontal, 7)
                        .padding(.vertical, 3)
                        .background(isLcars ? AnyShape(RoundedRectangle(cornerRadius: 4, style: .continuous)).fill(p.primary) : AnyShape(Capsule()).fill(ThemeColors.accentCyan.opacity(0.18)))
                }
                .buttonStyle(.plain)
                
                Button {
                    if isLcars { LCARSSoundEngine.shared.play(.tap) }
                    healthService.goToNextDay()
                } label: {
                    Image(systemName: "chevron.right")
                        .font(.system(size: 11, weight: .bold))
                        .foregroundColor(isLcars ? p.textOnPill : .white)
                        .frame(width: 24, height: 24)
                        .background(isLcars ? AnyShape(RoundedRectangle(cornerRadius: 4, style: .continuous)).fill(p.secondary) : AnyShape(Circle()).fill(Color.white.opacity(0.08)))
                }
                .buttonStyle(.plain)
            } else {
                Image(systemName: "chevron.right")
                    .font(.system(size: 11, weight: .bold))
                    .foregroundColor(isLcars ? p.textMuted.opacity(0.35) : .white.opacity(0.2))
                    .frame(width: 24, height: 24)
            }
        }
        .padding(.horizontal, isLcars ? 6 : 10)
        .padding(.vertical, isLcars ? 3 : 5)
        .background {
            if isLcars {
                RoundedRectangle(cornerRadius: 6, style: .continuous)
                    .fill(p.surfaceElevated)
                    .overlay(RoundedRectangle(cornerRadius: 6, style: .continuous).strokeBorder(p.secondary.opacity(0.4), lineWidth: 1))
            } else {
                Capsule()
                    .fill(Color.white.opacity(0.06))
                    .overlay(Capsule().strokeBorder(Color.white.opacity(0.1), lineWidth: 1))
            }
        }
    }
    
    // MARK: - Sub-Tab Switcher
    
    private var subTabSwitcher: some View {
        let skin = settingsService.settings.uiSkin
        let isLcars = skin.isLcars
        let p = LCARSPalette.forSkin(skin)
        let lcarsTabShape = UnevenRoundedRectangle(topLeadingRadius: 12, bottomLeadingRadius: 12, bottomTrailingRadius: 3, topTrailingRadius: 3, style: .continuous)
        return HStack(spacing: isLcars ? 4 : 6) {
            ForEach(Array(HealthSubTab.allCases.enumerated()), id: \.element.id) { idx, tab in
                let isSelected = healthService.activeSubTab == tab
                let tabColor = p.pillColor(forIndex: idx)
                Button {
                    if isLcars { LCARSSoundEngine.shared.play(.tab) }
                    withAnimation(.spring(response: 0.38, dampingFraction: 0.82)) {
                        healthService.activeSubTab = tab
                    }
                } label: {
                    Text(isLcars ? tab.shortTitle.uppercased() : tab.shortTitle)
                        .font(isLcars ? .lcars(size: 11.5, weight: .bold) : .system(size: 11.5, weight: .semibold))
                        .lineLimit(1)
                        .minimumScaleFactor(0.75)
                        .foregroundColor(isLcars ? (isSelected ? p.textOnPill : p.textPrimary) : (isSelected ? .white : .white.opacity(0.6)))
                        .frame(maxWidth: .infinity)
                        .padding(.vertical, 8)
                        .background {
                            if isLcars {
                                lcarsTabShape
                                    .fill(isSelected ? tabColor : p.surfaceElevated)
                                    .overlay(alignment: .leading) {
                                        if !isSelected {
                                            lcarsTabShape.fill(tabColor).frame(width: 4)
                                        }
                                    }
                            } else {
                                Capsule()
                                    .fill(isSelected ? Color.white.opacity(0.12) : Color.clear)
                            }
                        }
                        .contentShape(Rectangle())
                }
                .buttonStyle(.plain)
            }
        }
        .padding(isLcars ? 0 : 4)
        .background {
            if !isLcars {
                Capsule()
                    .fill(Color.white.opacity(0.05))
                    .overlay(Capsule().strokeBorder(Color.white.opacity(0.08), lineWidth: 1))
            }
        }
        .simultaneousGesture(
            DragGesture(minimumDistance: 30)
                .onChanged { value in
                    if dragStartSubTab == nil {
                        dragStartSubTab = healthService.activeSubTab
                        hasSwitchedSubTabInDrag = false
                    }
                    guard !hasSwitchedSubTabInDrag else { return }
                    
                    let tabs = HealthSubTab.allCases
                    guard let start = dragStartSubTab, let startIdx = tabs.firstIndex(of: start) else { return }
                    
                    let dx = value.translation.width
                    // Dragging right -> moves to tab on the right (+1)
                    if dx > 35 && startIdx < tabs.count - 1 {
                        hasSwitchedSubTabInDrag = true
                        triggerHaptic()
                        withAnimation(.spring(response: 0.38, dampingFraction: 0.82)) {
                            healthService.activeSubTab = tabs[startIdx + 1]
                        }
                    // Dragging left -> moves to tab on the left (-1)
                    } else if dx < -35 && startIdx > 0 {
                        hasSwitchedSubTabInDrag = true
                        triggerHaptic()
                        withAnimation(.spring(response: 0.38, dampingFraction: 0.82)) {
                            healthService.activeSubTab = tabs[startIdx - 1]
                        }
                    }
                }
                .onEnded { _ in
                    dragStartSubTab = nil
                    hasSwitchedSubTabInDrag = false
                }
        )
    }
    
    // MARK: - Overview Section
    
    private var overviewSection: some View {
        VStack(spacing: 16) {
            // Activity Hero Rings & Live Pulse
            activityHeroCard
            
            // Hourly Step Cadence
            HourlyStepsHistogramView()
            
            // Clinical Readiness Preview Card (Tap opens Readiness Studio)
            readinessOverviewPreviewCard
            
            // Sleep Summary Preview Card (Tap opens Sleep Studio)
            if let sleep = healthService.primarySleepSession {
                sleepOverviewPreviewCard(session: sleep)
            }
            
            // Stress & Autonomic Tone Preview Card (Tap opens Stress Studio)
            stressOverviewPreviewCard
            
            // Primary Vitals Tiles Grid
            vitalsGrid
        }
    }
    
    private var activityHeroCard: some View {
        GlassCard(cornerRadius: 22, padding: 20) {
            HStack(spacing: 20) {
                // Dual Activity Rings
                ZStack {
                    // Steps Ring
                    Circle()
                        .stroke(Color.white.opacity(0.08), lineWidth: 10)
                        .frame(width: 90, height: 90)
                    Circle()
                        .trim(from: 0, to: min(1.0, CGFloat(healthService.totalStepsToday) / 10_000.0))
                        .stroke(ThemeColors.accentCyan, style: StrokeStyle(lineWidth: 10, lineCap: .round))
                        .rotationEffect(.degrees(-90))
                        .frame(width: 90, height: 90)
                    
                    // Calories Ring
                    Circle()
                        .stroke(Color.white.opacity(0.05), lineWidth: 8)
                        .frame(width: 66, height: 66)
                    Circle()
                        .trim(from: 0, to: min(1.0, CGFloat(healthService.totalActiveCalories) / 550.0))
                        .stroke(Color(red: 1.0, green: 0.45, blue: 0.2), style: StrokeStyle(lineWidth: 8, lineCap: .round))
                        .rotationEffect(.degrees(-90))
                        .frame(width: 66, height: 66)
                    
                    // Pulsing Heart Icon
                    Image(systemName: "heart.fill")
                        .font(.system(size: 16))
                        .foregroundColor(ThemeColors.accentPink)
                }
                
                VStack(alignment: .leading, spacing: 10) {
                    VStack(alignment: .leading, spacing: 3) {
                        HStack(alignment: .firstTextBaseline, spacing: 4) {
                            Text("\(healthService.totalStepsToday)")
                                .font(.system(size: 26, weight: .bold, design: .rounded))
                                .foregroundColor(.white)
                            Text("/ 10,000 steps")
                                .font(.system(size: 12, weight: .semibold))
                                .foregroundColor(ThemeColors.fgMutedDark)
                        }
                        
                        if let dev = healthService.stepsSourceDevice {
                            DeviceOriginBadge(device: dev, compact: true)
                        }
                    }
                    
                    HStack(spacing: 16) {
                        VStack(alignment: .leading, spacing: 1) {
                            Text("Active Calories")
                                .font(.system(size: 10, weight: .medium))
                                .foregroundColor(ThemeColors.fgMutedDark)
                            Text("\(Int(healthService.totalActiveCalories)) kcal")
                                .font(.system(size: 14, weight: .bold, design: .rounded))
                                .foregroundColor(Color(red: 1.0, green: 0.5, blue: 0.2))
                        }
                        
                        VStack(alignment: .leading, spacing: 1) {
                            Text("Current BPM")
                                .font(.system(size: 10, weight: .medium))
                                .foregroundColor(ThemeColors.fgMutedDark)
                            Text(healthService.latestBpm != nil ? "\(Int(healthService.latestBpm!)) bpm" : (healthService.averageBpm > 0 ? "\(Int(healthService.averageBpm)) bpm" : "--"))
                                .font(.system(size: 14, weight: .bold, design: .rounded))
                                .foregroundColor(ThemeColors.accentPink)
                        }
                    }
                }
                
                Spacer()
            }
        }
    }
    
    private var readinessOverviewPreviewCard: some View {
        let analysis = healthService.readinessAnalysis
        let hasData = analysis?.hasData == true
        let score = analysis?.score ?? 0
        let statusColor = hasData ? Color(hex: analysis!.statusEnum.colorHex) : ThemeColors.fgMutedDark

        return Button {
            withAnimation(.spring(response: 0.3, dampingFraction: 0.75)) {
                healthService.activeSubTab = .readiness
            }
        } label: {
            GlassCard(cornerRadius: 18, padding: 16) {
                HStack(spacing: 14) {
                    ZStack {
                        Circle()
                            .stroke(Color.white.opacity(0.08), lineWidth: 5)
                            .frame(width: 46, height: 46)
                        if hasData {
                            Circle()
                                .trim(from: 0, to: min(1.0, CGFloat(score) / 100.0))
                                .stroke(statusColor, style: StrokeStyle(lineWidth: 5, lineCap: .round))
                                .rotationEffect(.degrees(-90))
                                .frame(width: 46, height: 46)
                        }
                        Text(hasData ? "\(score)" : "--")
                            .font(.system(size: 14, weight: .bold, design: .rounded))
                            .foregroundColor(hasData ? .white : ThemeColors.fgMutedDark)
                    }

                    VStack(alignment: .leading, spacing: 3) {
                        HStack(spacing: 6) {
                            Text("CLINICAL READINESS")
                                .font(.system(size: 10, weight: .bold, design: .rounded))
                                .foregroundColor(hasData ? statusColor : ThemeColors.fgMutedDark)
                            if let dev = analysis?.primarySourceDevice, !dev.isEmpty, hasData {
                                DeviceOriginBadge(device: dev, compact: true)
                            }
                        }
                        if let analysis, hasData {
                            Text("\(analysis.status) • \(analysis.headline)")
                                .font(.system(size: 15, weight: .bold, design: .rounded))
                                .foregroundColor(.white)
                                .lineLimit(1)
                            HStack(spacing: 8) {
                                Text("Rec \(analysis.pillars.recovery.hasData ? "\(analysis.pillars.recovery.score)" : "--")")
                                Text("•")
                                Text("Slp \(analysis.pillars.sleep.hasData ? "\(analysis.pillars.sleep.score)" : "--")")
                                Text("•")
                                Text("Body \(analysis.pillars.bodyBalance.hasData ? "\(analysis.pillars.bodyBalance.score)" : "--")")
                            }
                            .font(.system(size: 11.5, weight: .semibold, design: .rounded))
                            .foregroundColor(ThemeColors.fgMutedDark)
                        } else {
                            Text("Calibrating")
                                .font(.system(size: 16, weight: .bold, design: .rounded))
                                .foregroundColor(.white)
                            Text("Tap to inspect Recovery, Sleep & Body Balance")
                                .font(.system(size: 11.5))
                                .foregroundColor(ThemeColors.fgMutedDark)
                        }
                    }

                    Spacer()

                    Image(systemName: "chevron.right")
                        .font(.system(size: 14, weight: .bold))
                        .foregroundColor(ThemeColors.fgMutedDark)
                }
            }
        }
        .buttonStyle(.plain)
    }

    private func sleepOverviewPreviewCard(session: SleepSession) -> some View {
        Button {
            withAnimation(.spring(response: 0.3, dampingFraction: 0.75)) {
                healthService.activeSubTab = .sleep
            }
        } label: {
            GlassCard(cornerRadius: 18, padding: 16) {
                HStack {
                    ZStack {
                        Circle()
                            .fill(ThemeColors.accentPurple.opacity(0.18))
                            .frame(width: 42, height: 42)
                        Image(systemName: "bed.double.fill")
                            .font(.system(size: 18))
                            .foregroundColor(ThemeColors.accentPurple)
                    }
                    
                    VStack(alignment: .leading, spacing: 2) {
                        HStack(spacing: 8) {
                            Text("LAST NIGHT'S SLEEP")
                                .font(.system(size: 10, weight: .bold, design: .rounded))
                                .foregroundColor(ThemeColors.accentPurple)
                            
                            DeviceOriginBadge(device: session.sourceDevice, compact: true)
                        }
                        Text(session.totalAsleepFormatted)
                            .font(.system(size: 20, weight: .bold, design: .rounded))
                            .foregroundColor(.white)
                        Text("\(session.sleepScore) Score • \(session.sleepQualityRating)")
                            .font(.system(size: 12, weight: .medium))
                            .foregroundColor(ThemeColors.fgMutedDark)
                    }
                    
                    Spacer()
                    
                    Image(systemName: "chevron.right")
                        .font(.system(size: 14, weight: .bold))
                        .foregroundColor(ThemeColors.fgMutedDark)
                }
            }
        }
        .buttonStyle(.plain)
    }
    
    private var stressOverviewPreviewCard: some View {
        let analysis = healthService.stressAnalysis
        let hasData = analysis != nil
        let score = analysis?.stressScore ?? 0
        let level = analysis?.stressLevel ?? .calm
        let mood = analysis?.monkeyMood ?? .zen
        let levelColor = hasData ? Color(hex: level.hexColor) : ThemeColors.fgMutedDark
        let sourceName = healthService.currentVitals[.stress]?.sourceDevice
        
        return Button {
            withAnimation(.spring(response: 0.38, dampingFraction: 0.82)) {
                healthService.activeSubTab = .stress
            }
        } label: {
            GlassCard(cornerRadius: 18, padding: 16) {
                HStack(spacing: 14) {
                    MonkeyMascotView(mood: mood, size: .mini, animated: false)
                        .frame(width: 42, height: 42)
                    
                    VStack(alignment: .leading, spacing: 2) {
                        HStack(spacing: 6) {
                            Text("STRESS & AUTONOMIC BALANCE")
                                .font(.system(size: 10, weight: .bold, design: .rounded))
                                .foregroundColor(hasData ? levelColor : ThemeColors.fgMutedDark)
                            
                            if let source = sourceName, !source.isEmpty {
                                DeviceOriginBadge(device: source, compact: true)
                            }
                        }
                        
                        if hasData {
                            HStack(alignment: .firstTextBaseline, spacing: 6) {
                                Text("\(score)")
                                    .font(.system(size: 20, weight: .bold, design: .rounded))
                                    .foregroundColor(.white)
                                Text("• \(level.displayName)")
                                    .font(.system(size: 13, weight: .semibold, design: .rounded))
                                    .foregroundColor(levelColor)
                                Text("(\(mood.displayName))")
                                    .font(.system(size: 11, weight: .medium))
                                    .foregroundColor(ThemeColors.fgMutedDark)
                            }
                            
                            Text(mood.adviceQuote)
                                .font(.system(size: 11, weight: .medium))
                                .foregroundColor(Color.white.opacity(0.75))
                                .lineLimit(1)
                        } else {
                            HStack(alignment: .firstTextBaseline, spacing: 6) {
                                Text("--")
                                    .font(.system(size: 20, weight: .bold, design: .rounded))
                                    .foregroundColor(.white.opacity(0.5))
                                Text("No Telemetry")
                                    .font(.system(size: 13, weight: .semibold, design: .rounded))
                                    .foregroundColor(ThemeColors.fgMutedDark)
                            }
                            
                            Text("Wear your smartwatch to track autonomic stress and HRV")
                                .font(.system(size: 11, weight: .medium))
                                .foregroundColor(ThemeColors.fgMutedDark)
                                .lineLimit(1)
                        }
                    }
                    
                    Spacer()
                    
                    Image(systemName: "chevron.right")
                        .font(.system(size: 14, weight: .bold))
                        .foregroundColor(ThemeColors.fgMutedDark)
                }
            }
        }
        .buttonStyle(.plain)
    }
    
    private var vitalsGrid: some View {
        LazyVGrid(columns: [GridItem(.flexible()), GridItem(.flexible())], spacing: 12) {
            VitalMetricTile(metricType: .heartRate, record: healthService.currentVitals[.heartRate], tint: ThemeColors.accentPink)
            VitalMetricTile(metricType: .restingHeartRate, record: healthService.currentVitals[.restingHeartRate], tint: ThemeColors.accentPink)
            VitalMetricTile(metricType: .hrvSdnn, record: healthService.currentVitals[.hrvSdnn] ?? healthService.currentVitals[.hrvRmssd], tint: ThemeColors.accentCyan)
            VitalMetricTile(metricType: .oxygenSaturation, record: healthService.currentVitals[.oxygenSaturation], tint: ThemeColors.accentBlue)
            VitalMetricTile(metricType: .respiratoryRate, record: healthService.currentVitals[.respiratoryRate], tint: ThemeColors.accentCyan)
            VitalMetricTile(metricType: .bloodPressureSystolic, record: healthService.currentVitals[.bloodPressureSystolic], tint: Color(red: 1.0, green: 0.4, blue: 0.4))
            VitalMetricTile(metricType: .stress, record: healthService.currentVitals[.stress], tint: Color(red: 1.0, green: 0.7, blue: 0.2))
            VitalMetricTile(metricType: .hydration, record: healthService.currentVitals[.hydration], tint: ThemeColors.accentCyan)
            VitalMetricTile(metricType: .weight, record: healthService.currentVitals[.weight], tint: ThemeColors.accentPurple)
        }
    }
    
    // MARK: - Vitals Section
    
    private var vitalsSection: some View {
        VStack(spacing: 16) {
            HeartRateCurveView()
            
            Text("ALL SENSOR VITALS")
                .font(.system(size: 11, weight: .bold, design: .rounded))
                .foregroundColor(ThemeColors.accentCyan)
                .frame(maxWidth: .infinity, alignment: .leading)
                .padding(.leading, 4)
            
            vitalsGrid
        }
    }
}

private struct DevicePriorityModalView: View {
    @ObservedObject var healthService: HealthDataService
    let onDismiss: () -> Void
    
    var body: some View {
        LiquidGlassBackground {
            VStack(alignment: .leading, spacing: 16) {
                HStack {
                    VStack(alignment: .leading, spacing: 3) {
                        Text("Device Priority")
                            .font(.system(size: 18, weight: .bold, design: .rounded))
                            .foregroundColor(.white)
                        Text("Used for Sleep, Resting HR & simultaneous wear. Live Vitals always prefer the newest active sensor.")
                            .font(.system(size: 11.5, weight: .regular))
                            .foregroundColor(ThemeColors.fgMutedDark)
                    }
                    
                    Spacer()
                    
                    Button("Done") {
                        onDismiss()
                    }
                    .font(.system(size: 13, weight: .bold, design: .rounded))
                    .foregroundColor(ThemeColors.accentCyan)
                    .padding(.horizontal, 14)
                    .padding(.vertical, 7)
                    .background(ThemeColors.accentCyan.opacity(0.16))
                    .clipShape(Capsule())
                    .buttonStyle(.plain)
                }
                
                ScrollView(.vertical, showsIndicators: false) {
                    VStack(spacing: 8) {
                        ForEach(Array(healthService.configurableSources.enumerated()), id: \.element.id) { index, record in
                            let src = DeviceSource.from(name: record.displayName)
                            let sColor = Color(hex: record.color ?? src.colorHex)
                            HStack(spacing: 10) {
                                Text("#\(index + 1)")
                                    .font(.system(size: 11, weight: .bold, design: .monospaced))
                                    .foregroundColor(index == 0 ? ThemeColors.accentCyan : ThemeColors.fgMutedDark)
                                    .frame(width: 24, alignment: .leading)
                                
                                Image(systemName: src.systemImage)
                                    .font(.system(size: 14, weight: .semibold))
                                    .foregroundColor(sColor)
                                    .frame(width: 20)
                                
                                VStack(alignment: .leading, spacing: 1) {
                                    Text(record.displayName)
                                        .font(.system(size: 13.5, weight: .semibold, design: .rounded))
                                        .foregroundColor(.white)
                                    Text(src.isWearable ? "Wearable Sensor" : "Companion Phone")
                                        .font(.system(size: 10, weight: .medium))
                                        .foregroundColor(ThemeColors.fgMutedDark)
                                }
                                
                                Spacer()
                                
                                HStack(spacing: 6) {
                                    Button {
                                        Task { await healthService.moveDevicePriority(from: index, direction: -1) }
                                    } label: {
                                        Image(systemName: "chevron.up")
                                            .font(.system(size: 11, weight: .bold))
                                            .foregroundColor(index > 0 ? .white : .white.opacity(0.22))
                                            .frame(width: 28, height: 28)
                                            .background(Color.white.opacity(index > 0 ? 0.1 : 0.04))
                                            .clipShape(Circle())
                                    }
                                    .buttonStyle(.plain)
                                    .disabled(index == 0 || healthService.isSavingPriorityOrder)
                                    
                                    Button {
                                        Task { await healthService.moveDevicePriority(from: index, direction: 1) }
                                    } label: {
                                        Image(systemName: "chevron.down")
                                            .font(.system(size: 11, weight: .bold))
                                            .foregroundColor(index < healthService.configurableSources.count - 1 ? .white : .white.opacity(0.22))
                                            .frame(width: 28, height: 28)
                                            .background(Color.white.opacity(index < healthService.configurableSources.count - 1 ? 0.1 : 0.04))
                                            .clipShape(Circle())
                                    }
                                    .buttonStyle(.plain)
                                    .disabled(index >= healthService.configurableSources.count - 1 || healthService.isSavingPriorityOrder)
                                }
                            }
                            .padding(.horizontal, 12)
                            .padding(.vertical, 10)
                            .background(
                                RoundedRectangle(cornerRadius: 12)
                                    .fill(Color.white.opacity(0.06))
                                    .overlay(
                                        RoundedRectangle(cornerRadius: 12)
                                            .strokeBorder(sColor.opacity(0.28), lineWidth: 1)
                                    )
                            )
                        }
                    }
                }
                
                if healthService.hasCustomDevicePriority {
                    HStack {
                        Spacer()
                        Button {
                            Task { await healthService.resetDevicePriorityOrder() }
                        } label: {
                            HStack(spacing: 6) {
                                Image(systemName: "arrow.counterclockwise")
                                    .font(.system(size: 11, weight: .bold))
                                Text("Reset to Default Order")
                                    .font(.system(size: 12, weight: .semibold, design: .rounded))
                            }
                            .foregroundColor(ThemeColors.fgMutedDark)
                            .padding(.horizontal, 14)
                            .padding(.vertical, 8)
                            .background(Color.white.opacity(0.06))
                            .clipShape(Capsule())
                        }
                        .buttonStyle(.plain)
                        .disabled(healthService.isSavingPriorityOrder)
                        Spacer()
                    }
                }
            }
            .padding(20)
        }
    }
}

