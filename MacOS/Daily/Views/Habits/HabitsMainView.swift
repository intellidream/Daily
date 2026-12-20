import SwiftUI
import DailyCore

public struct HabitsMainView: View {
    @ObservedObject private var habitsService = HabitsService.shared
    @State private var showingGuidanceSheet = false
    @State private var showingDatePicker = false
    @State private var isLogsExpanded = false
    @State private var dragStartHabit: HabitType? = nil
    @State private var hasSwitchedHabitInDrag: Bool = false
    public var onNavigateBack: (() -> Void)? = nil
    
    public init(onNavigateBack: (() -> Void)? = nil) {
        self.onNavigateBack = onNavigateBack
    }
    
    private func triggerHaptic() {
        #if canImport(UIKit)
        UIImpactFeedbackGenerator(style: .medium).impactOccurred()
        #endif
    }
    
    public var body: some View {
        VStack(spacing: 0) {
            // Pinned Top Day Navigator & Guidance Header
            headerDayNavigator
                .padding(.horizontal, 20)
                .padding(.top, 8)
                .padding(.bottom, 12)
            
            ScrollViewReader { scrollProxy in
                ScrollView {
                    VStack(spacing: 20) {
                        // Habit Switcher: Bubbles vs Smokes
                        habitTypeSwitcher
                    
                    // Hero Visual Gauge
                    if habitsService.activeHabit == .water {
                        WaterProgressWaveView(
                            currentMl: habitsService.totalWaterMlToday,
                            goalMl: habitsService.waterGoalMl,
                            progressPercent: habitsService.waterProgressPercent,
                            drinkBreakdown: habitsService.waterDrinkBreakdown
                        )
                        .padding(.vertical, 8)
                    } else {
                        SmokesLungsGaugeView(
                            countToday: habitsService.totalSmokesToday,
                            baselineCount: habitsService.smokesBaselineCount,
                            lastSmokeDate: habitsService.lastSmokeTimestamp,
                            lastSmokeType: habitsService.lastSmokeType,
                            isToday: habitsService.isToday,
                            smokeBreakdown: habitsService.smokesTypeBreakdown
                        )
                        .padding(.vertical, 8)
                    }
                    
                    // Quick Logging Grid
                    HabitQuickActionGrid(
                        habitType: habitsService.activeHabit,
                        onLogWater: { preset, multiplier in
                            habitsService.logWater(preset: preset, multiplier: multiplier)
                        },
                        onLogCustomWater: { amount, drink in
                            habitsService.logWater(amountMl: amount, drink: drink)
                        },
                        onLogSmoke: { preset, multiplier in
                            habitsService.logSmoke(preset: preset, multiplier: multiplier)
                        },
                        onOpenCravingEmergency: {
                            showingGuidanceSheet = true
                        }
                    )
                    
                    // Daily Logs Timeline (Collapsible, placed immediately below quick actions)
                    dailyLogsTimeline
                    
                    // Analytics: 7-Day Performance & 112-Day Heatmap
                    HabitHistoryAndHeatmapView(
                        habitType: habitsService.activeHabit,
                        trendDays: habitsService.trendDays,
                        heatmapCells: habitsService.consistencyHeatmap,
                        goalValue: habitsService.activeHabit == .water ? habitsService.waterGoalMl : Double(habitsService.smokesBaselineCount),
                        financialMetrics: habitsService.smokesFinancialMetrics,
                        drinkBreakdown: habitsService.drinkBreakdown
                    )
                    .id("analyticsBottom")
                }
                .frame(maxWidth: .infinity)
                .padding(.horizontal, 20)
                .padding(.top, 8)
                .padding(.bottom, 110) // Leave space for FloatingGlassCapsule
            }
            .simultaneousGesture(
                DragGesture(minimumDistance: 25, coordinateSpace: .local)
                    .onEnded { value in
                        let dx = value.translation.width
                        let dy = value.translation.height
                        let startX = value.startLocation.x
                        guard startX > 60 else { return } // Preserve edge-swipe back to Dashboard
                        guard abs(dx) > abs(dy) * 1.8 && abs(dx) > 55 else { return }
                        if dx > 0 && habitsService.activeHabit == .water {
                            triggerHaptic()
                            withAnimation(.spring(response: 0.38, dampingFraction: 0.82)) {
                                habitsService.activeHabit = .smokes
                            }
                        } else if dx < 0 && habitsService.activeHabit == .smokes {
                            triggerHaptic()
                            withAnimation(.spring(response: 0.38, dampingFraction: 0.82)) {
                                habitsService.activeHabit = .water
                            }
                        }
                    }
            )
            .task {
                await habitsService.loadDataForSelectedDate()
            }
            .onAppear {
                if ProcessInfo.processInfo.arguments.contains("-habitsSmokes") {
                    habitsService.activeHabit = .smokes
                }
                if ProcessInfo.processInfo.arguments.contains("-habitsYesterday") {
                    if let yest = Calendar.current.date(byAdding: .day, value: -1, to: Date()) {
                        habitsService.selectDate(yest)
                    }
                }
                if ProcessInfo.processInfo.arguments.contains("-habitsScrollAnalytics") {
                    DispatchQueue.main.asyncAfter(deadline: .now() + 0.3) {
                        withAnimation {
                            scrollProxy.scrollTo("analyticsBottom", anchor: .bottom)
                        }
                    }
                }
            }
        }
        }
        .refreshable {
            await habitsService.loadDataForSelectedDate(forceRefresh: true)
        }
        .sheet(isPresented: $showingGuidanceSheet) {
            HabitGuidanceSheet(initialHabit: habitsService.activeHabit)
        }
        .sheet(isPresented: $showingDatePicker) {
            NavigationStack {
                LiquidGlassBackground {
                    VStack {
                        DatePicker("Select Date", selection: Binding(
                            get: { habitsService.selectedDate },
                            set: { habitsService.selectDate($0) }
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
                }
                .navigationTitle("Calendar")
                .navigationBarTitleDisplayMode(.inline)
                .toolbar {
                    ToolbarItem(placement: .cancellationAction) {
                        Button("Close") {
                            showingDatePicker = false
                        }
                        .foregroundColor(.white)
                    }
                }
            }
            .presentationDetents([.medium])
        }
    }
    
    // MARK: - Header & Day Navigator
    
    private var headerDayNavigator: some View {
        let skin = SettingsService.shared.settings.uiSkin
        let isLcars = skin.isLcars
        let p = LCARSPalette.forSkin(skin)
        return VStack(spacing: isLcars ? 6 : 0) {
            HStack(alignment: .center, spacing: isLcars ? 6 : 10) {
                // Left Back Button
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
                
                // Centered Date Navigator Capsule
                HStack(spacing: isLcars ? 6 : 8) {
                    Button {
                        if isLcars { LCARSSoundEngine.shared.play(.tap) }
                        habitsService.goToPreviousDay()
                    } label: {
                        Image(systemName: "chevron.left")
                            .font(.system(size: 11, weight: .bold))
                            .foregroundColor(isLcars ? p.textOnPill : .white)
                            .frame(width: 24, height: 24)
                            .background(isLcars ? AnyShape(RoundedRectangle(cornerRadius: 4, style: .continuous)).fill(p.secondary) : AnyShape(Circle()).fill(Color.white.opacity(0.08)))
                    }
                    .buttonStyle(.plain)
                    
                    Button {
                        if isLcars { LCARSSoundEngine.shared.play(.tap) }
                        showingDatePicker = true
                    } label: {
                        HStack(spacing: 6) {
                            Image(systemName: "calendar")
                                .font(.system(size: 12, weight: .semibold))
                                .foregroundColor(isLcars ? p.primary : ThemeColors.accentCyan)
                            
                            Text(isLcars ? habitsService.formattedDateTitle.uppercased() : habitsService.formattedDateTitle)
                                .font(isLcars ? .lcars(size: 13.5, weight: .bold) : .system(size: 14, weight: .bold, design: .rounded))
                                .foregroundColor(isLcars ? p.textPrimary : .white)
                        }
                    }
                    .buttonStyle(.plain)
                    
                    if !habitsService.isToday {
                        Button {
                            if isLcars { LCARSSoundEngine.shared.play(.confirm) }
                            habitsService.goToToday()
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
                            habitsService.goToNextDay()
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
                
                Spacer()
                
                // Right Sparkles Button
                Button {
                    if isLcars { LCARSSoundEngine.shared.play(.tap) }
                    showingGuidanceSheet = true
                } label: {
                    if isLcars {
                        HStack(spacing: 4) {
                            Image(systemName: "sparkles")
                                .font(.system(size: 11, weight: .bold))
                            Text("LOG")
                                .font(.lcars(size: 11, weight: .bold))
                        }
                        .foregroundColor(p.textOnPill)
                        .padding(.horizontal, 10)
                        .frame(height: 32)
                        .background(
                            UnevenRoundedRectangle(topLeadingRadius: 3, bottomLeadingRadius: 3, bottomTrailingRadius: 15, topTrailingRadius: 15, style: .continuous)
                                .fill(p.tertiary)
                        )
                    } else {
                        Image(systemName: "sparkles")
                            .font(.system(size: 14, weight: .bold))
                            .foregroundColor(ThemeColors.accentCyan)
                            .frame(width: 36, height: 36)
                            .background(
                                Circle().fill(Color.white.opacity(0.08))
                                    .overlay(Circle().strokeBorder(Color.white.opacity(0.12), lineWidth: 1))
                            )
                    }
                }
                .buttonStyle(.plain)
            }
            if isLcars {
                LCARSSegmentedRule(palette: p, height: 3, label: "LIFE SUPPORT // BIO", rightEndCap: true)
            }
        }
    }
    
    // MARK: - Habit Switcher: Bubbles vs Smokes
    
    private var habitTypeSwitcher: some View {
        let skin = SettingsService.shared.settings.uiSkin
        let isLcars = skin.isLcars
        let p = LCARSPalette.forSkin(skin)
        return HStack(spacing: isLcars ? 4 : 8) {
            Button {
                LCARSSoundEngine.shared.play(.tab)
                withAnimation(.spring(response: 0.35, dampingFraction: 0.75)) {
                    habitsService.activeHabit = .water
                }
            } label: {
                let active = habitsService.activeHabit == .water
                HStack(spacing: 6) {
                    Image(systemName: "drop.fill")
                        .font(.system(size: isLcars ? 13 : 14, weight: .semibold))
                    Text(isLcars ? "BUBBLES" : "Bubbles")
                        .font(isLcars ? .lcars(size: 13.5, weight: .bold) : .system(size: 13, weight: .bold, design: .rounded))
                }
                .foregroundColor(isLcars ? (active ? p.textOnPill : p.primary) : (active ? .white : Color.white.opacity(0.6)))
                .frame(maxWidth: .infinity)
                .padding(.vertical, 10)
                .background {
                    if isLcars {
                        UnevenRoundedRectangle(topLeadingRadius: 16, bottomLeadingRadius: 16, bottomTrailingRadius: 3, topTrailingRadius: 3, style: .continuous)
                            .fill(active ? p.primary : p.surfaceElevated)
                            .overlay(
                                UnevenRoundedRectangle(topLeadingRadius: 16, bottomLeadingRadius: 16, bottomTrailingRadius: 3, topTrailingRadius: 3, style: .continuous)
                                    .strokeBorder(active ? Color.clear : p.borderSubtle, lineWidth: 1)
                            )
                    } else if active {
                        Capsule()
                            .fill(
                                LinearGradient(
                                    colors: [ThemeColors.accentBlue, ThemeColors.accentCyan],
                                    startPoint: .leading,
                                    endPoint: .trailing
                                )
                            )
                            .overlay {
                                Capsule().strokeBorder(Color.white.opacity(0.3), lineWidth: 1)
                            }
                            .shadow(color: ThemeColors.accentCyan.opacity(0.4), radius: 8)
                    }
                }
                .contentShape(Rectangle())
            }
            .buttonStyle(.plain)
            
            Button {
                LCARSSoundEngine.shared.play(.tab)
                withAnimation(.spring(response: 0.35, dampingFraction: 0.75)) {
                    habitsService.activeHabit = .smokes
                }
            } label: {
                let active = habitsService.activeHabit == .smokes
                HStack(spacing: 6) {
                    Image(systemName: "flame.fill")
                        .font(.system(size: isLcars ? 13 : 14, weight: .semibold))
                    Text(isLcars ? "SMOKES" : "Smokes")
                        .font(isLcars ? .lcars(size: 13.5, weight: .bold) : .system(size: 13, weight: .bold, design: .rounded))
                }
                .foregroundColor(isLcars ? (active ? p.textOnPill : p.alert) : (active ? .white : Color.white.opacity(0.6)))
                .frame(maxWidth: .infinity)
                .padding(.vertical, 10)
                .background {
                    if isLcars {
                        UnevenRoundedRectangle(topLeadingRadius: 3, bottomLeadingRadius: 3, bottomTrailingRadius: 16, topTrailingRadius: 16, style: .continuous)
                            .fill(active ? p.alert : p.surfaceElevated)
                            .overlay(
                                UnevenRoundedRectangle(topLeadingRadius: 3, bottomLeadingRadius: 3, bottomTrailingRadius: 16, topTrailingRadius: 16, style: .continuous)
                                    .strokeBorder(active ? Color.clear : p.borderSubtle, lineWidth: 1)
                            )
                    } else if active {
                        Capsule()
                            .fill(
                                LinearGradient(
                                    colors: [Color(hex: "#00FFB2").opacity(0.8), ThemeColors.accentBlue],
                                    startPoint: .leading,
                                    endPoint: .trailing
                                )
                            )
                            .overlay {
                                Capsule().strokeBorder(Color.white.opacity(0.3), lineWidth: 1)
                            }
                            .shadow(color: Color(hex: "#00FFB2").opacity(0.4), radius: 8)
                    }
                }
                .contentShape(Rectangle())
            }
            .buttonStyle(.plain)
        }
        .padding(4)
        .background(Color.white.opacity(0.06))
        .clipShape(Capsule())
        .overlay {
            Capsule().strokeBorder(Color.white.opacity(0.1), lineWidth: 1)
        }
        .simultaneousGesture(
            DragGesture(minimumDistance: 30)
                .onChanged { value in
                    if dragStartHabit == nil {
                        dragStartHabit = habitsService.activeHabit
                        hasSwitchedHabitInDrag = false
                    }
                    guard !hasSwitchedHabitInDrag else { return }
                    
                    let habits = HabitType.allCases
                    guard let start = dragStartHabit, let startIdx = habits.firstIndex(of: start) else { return }
                    
                    let dx = value.translation.width
                    // Dragging right -> moves to Smokes (+1)
                    if dx > 35 && startIdx < habits.count - 1 {
                        hasSwitchedHabitInDrag = true
                        triggerHaptic()
                        withAnimation(.spring(response: 0.38, dampingFraction: 0.82)) {
                            habitsService.activeHabit = habits[startIdx + 1]
                        }
                    // Dragging left -> moves to Bubbles (-1)
                    } else if dx < -35 && startIdx > 0 {
                        hasSwitchedHabitInDrag = true
                        triggerHaptic()
                        withAnimation(.spring(response: 0.38, dampingFraction: 0.82)) {
                            habitsService.activeHabit = habits[startIdx - 1]
                        }
                    }
                }
                .onEnded { _ in
                    dragStartHabit = nil
                    hasSwitchedHabitInDrag = false
                }
        )
    }
    
    // MARK: - Daily Logs Timeline (Collapsible)
    
    private var logsSectionTitle: String {
        let cal = Calendar.current
        if cal.isDateInToday(habitsService.selectedDate) {
            return "TODAY'S LOGS"
        } else if cal.isDateInYesterday(habitsService.selectedDate) {
            return "YESTERDAY'S LOGS"
        } else {
            let df = DateFormatter()
            df.dateFormat = "d MMM"
            return "\(df.string(from: habitsService.selectedDate).uppercased()) LOGS"
        }
    }
    
    private var dailyLogsTimeline: some View {
        GlassCard(cornerRadius: 18, padding: 16) {
            VStack(alignment: .leading, spacing: isLogsExpanded ? 12 : 0) {
                Button {
                    withAnimation(.spring(response: 0.35, dampingFraction: 0.8)) {
                        isLogsExpanded.toggle()
                    }
                } label: {
                    HStack {
                        Text(logsSectionTitle)
                            .font(.system(size: 11, weight: .bold))
                            .foregroundColor(ThemeColors.fgMutedDark)
                        Spacer()
                        Text("\(habitsService.dailyLogs.count) entries")
                            .font(.system(size: 11, weight: .semibold, design: .rounded))
                            .foregroundColor(ThemeColors.fgMutedDark)
                        Image(systemName: isLogsExpanded ? "chevron.up" : "chevron.down")
                            .font(.system(size: 10, weight: .bold))
                            .foregroundColor(ThemeColors.fgMutedDark)
                    }
                    .contentShape(Rectangle())
                }
                .buttonStyle(.plain)
                
                if isLogsExpanded {
                    VStack(alignment: .leading, spacing: 10) {
                        Divider()
                            .background(Color.white.opacity(0.08))
                            .padding(.top, 4)
                        
                        if habitsService.dailyLogs.isEmpty {
                            HStack {
                                Spacer()
                                VStack(spacing: 6) {
                                    Image(systemName: "tray")
                                        .font(.system(size: 24))
                                        .foregroundColor(ThemeColors.fgMutedDark)
                                    Text("No entries logged for this date")
                                        .font(.system(size: 13))
                                        .foregroundColor(ThemeColors.fgMutedDark)
                                }
                                .padding(.vertical, 14)
                                Spacer()
                            }
                        } else {
                            VStack(spacing: 10) {
                                ForEach(habitsService.dailyLogs) { log in
                                    HabitLogRow(log: log) {
                                        habitsService.deleteLog(log)
                                    }
                                    if log.id != habitsService.dailyLogs.last?.id {
                                        Divider().background(Color.white.opacity(0.08))
                                    }
                                }
                            }
                        }
                    }
                    .transition(.opacity.combined(with: .move(edge: .top)))
                }
            }
        }
    }
}

/// Single row item in the Today's Logs timeline
private struct HabitLogRow: View {
    let log: HabitLogRecord
    let onDelete: () -> Void
    
    var body: some View {
        HStack(spacing: 12) {
            Image(systemName: log.specificIconName)
                .font(.system(size: 14))
                .foregroundColor(Color(hex: log.specificIconColorHex))
                .frame(width: 28, height: 28)
                .background(Color.white.opacity(0.08))
                .clipShape(Circle())
            
            VStack(alignment: .leading, spacing: 2) {
                Text(log.displayTitleWithMultiplier)
                    .font(.system(size: 13, weight: .semibold))
                    .foregroundColor(.white)
                Text(log.formattedTime)
                    .font(.system(size: 11))
                    .foregroundColor(ThemeColors.fgMutedDark)
            }
            
            Spacer()
            
            Text(log.habitType == "water" ? "+\(Int(log.amount)) ml" : "+\(Int(log.amount))")
                .font(.system(size: 14, weight: .bold, design: .rounded))
                .foregroundColor(.white)
            
            Button {
                onDelete()
            } label: {
                Image(systemName: "trash")
                    .font(.system(size: 12))
                    .foregroundColor(ThemeColors.fgMutedDark)
                    .padding(6)
            }
            .buttonStyle(.plain)
        }
    }
}

