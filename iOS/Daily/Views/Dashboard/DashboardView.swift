import SwiftUI
import DailyCore
#if canImport(UIKit)
import UIKit
#endif

public struct DashboardView: View {
    @ObservedObject private var settingsService = SettingsService.shared
    @ObservedObject private var briefingService = SmartBriefingService.shared
    
    @State private var showingCustomizeSheet = false
    @State private var showingBriefingSheet = false
    @State private var showingConstellationSheet = false
    
    private let forceSingleColumn: Bool
    private let onNavigateToWeather: () -> Void
    private let onNavigateToCosmos: () -> Void
    private let onNavigateToNews: () -> Void
    private let onNavigateToHealth: () -> Void
    private let onNavigateToHabits: () -> Void
    private let onNavigateToFinances: () -> Void
    private let onNavigateToSettings: () -> Void
    private let onNavigateToTagdos: () -> Void
    private let onNavigateToPrism: () -> Void
    
    public init(
        forceSingleColumn: Bool = false,
        onNavigateToWeather: @escaping () -> Void = {},
        onNavigateToCosmos: @escaping () -> Void = {},
        onNavigateToNews: @escaping () -> Void = {},
        onNavigateToHealth: @escaping () -> Void = {},
        onNavigateToHabits: @escaping () -> Void = {},
        onNavigateToFinances: @escaping () -> Void = {},
        onNavigateToSettings: @escaping () -> Void = {},
        onNavigateToTagdos: @escaping () -> Void = {},
        onNavigateToPrism: @escaping () -> Void = {}
    ) {
        self.forceSingleColumn = forceSingleColumn
        self.onNavigateToWeather = onNavigateToWeather
        self.onNavigateToCosmos = onNavigateToCosmos
        self.onNavigateToNews = onNavigateToNews
        self.onNavigateToHealth = onNavigateToHealth
        self.onNavigateToHabits = onNavigateToHabits
        self.onNavigateToFinances = onNavigateToFinances
        self.onNavigateToSettings = onNavigateToSettings
        self.onNavigateToTagdos = onNavigateToTagdos
        self.onNavigateToPrism = onNavigateToPrism
    }

    private func triggerHaptic() {
        if settingsService.settings.hapticsEnabled {
            #if canImport(UIKit)
            UIImpactFeedbackGenerator(style: .medium).impactOccurred()
            #endif
        }
    }
    
    public var body: some View {
        ScrollView(.vertical, showsIndicators: false) {
            VStack(spacing: 16) {
                // Header Greeting with Customize & Settings shortcuts & Briefing trigger
                HeaderGreetingView(
                    onAvatarTapped: onNavigateToSettings,
                    onCustomizeTapped: { showingCustomizeSheet = true },
                    onBriefingTapped: { showingBriefingSheet = true },
                    onConstellationTapped: { showingConstellationSheet = true }
                )
                
                // Native Coalesced Row-Grid Architecture (100% 120 FPS ProMotion stability)
                let visibleWidgets = settingsService.settings.dashboardWidgets.filter(\.isVisible)
                
                if forceSingleColumn {
                    VStack(spacing: 14) {
                        ForEach(visibleWidgets) { config in
                            widgetItemView(config: config, allWidgets: visibleWidgets)
                        }
                    }
                } else {
                    let rows = DashboardRowBuilder.buildRows(from: visibleWidgets)
                    VStack(spacing: 14) {
                        ForEach(rows) { row in
                            dashboardRowView(row: row, allWidgets: visibleWidgets)
                        }
                    }
                }

                if settingsService.settings.positronEnabled {
                    Button {
                        NotificationCenter.default.post(name: .dailySelectTab, object: NavigationTab.positron)
                    } label: {
                        HStack(spacing: 10) {
                            Image(systemName: "cpu.fill")
                                .font(.system(size: 16, weight: .semibold))
                                .foregroundColor(Color(hex: "#38BDF8"))
                            VStack(alignment: .leading, spacing: 2) {
                                Text("Positron Studio")
                                    .font(.system(size: 14, weight: .bold))
                                    .foregroundColor(.white)
                                Text("Voice coding, approvals & model quotas")
                                    .font(.system(size: 11))
                                    .foregroundColor(.white.opacity(0.65))
                            }
                            Spacer()
                            if let pct = PositronStore.shared.quotas?.geminiFiveHourPct {
                                Text("\(pct)%")
                                    .font(.system(size: 11, weight: .bold, design: .monospaced))
                                    .foregroundColor(ThemeColors.accentCyan)
                                    .padding(.horizontal, 8)
                                    .padding(.vertical, 3)
                                    .background(ThemeColors.accentCyan.opacity(0.15), in: Capsule())
                            }
                            Image(systemName: "chevron.right")
                                .font(.system(size: 12, weight: .semibold))
                                .foregroundColor(.white.opacity(0.4))
                        }
                        .padding(14)
                        .background(Color.white.opacity(0.08), in: RoundedRectangle(cornerRadius: 16))
                        .overlay(RoundedRectangle(cornerRadius: 16).strokeBorder(Color(hex: "#38BDF8").opacity(0.28), lineWidth: 1))
                    }
                    .buttonStyle(.plain)
                }
            }
            .padding(.top, 10) // Clean top alignment across master & foldable companion
            .padding(.horizontal, 20)
            .padding(.bottom, 110) // Leave room for FloatingGlassCapsule
        }
        .scrollBounceBehavior(.always, axes: .vertical)
        .refreshable {
            if !HealthDataService.shared.isToday {
                HealthDataService.shared.selectedDate = Date()
            }
            if !HabitsService.shared.isToday {
                HabitsService.shared.selectedDate = Date()
            }
            async let w: () = WeatherService.shared.refreshWeather(force: true)
            async let h: () = HealthDataService.shared.loadDataForSelectedDate(forceRefresh: true)
            async let hab: () = HabitsService.shared.loadDataForSelectedDate(forceRefresh: true)
            async let n: () = NewsService.shared.loadFeed(NewsService.shared.selectedFeed, forceRefresh: true)
            async let f: () = FinanceService.shared.loadFinanceData(forceRefresh: true)
            _ = await (w, h, hab, n, f)
            TagdosStore.shared.syncWithWidgets()
            SmartBriefingService.shared.refreshLocalWidgetBriefingIfNeeded()
        }
        .task {
            async let w: () = WeatherService.shared.currentWeather == nil ? WeatherService.shared.refreshWeather() : ()
            async let h: () = HealthDataService.shared.loadDataForSelectedDate()
            async let hab: () = HabitsService.shared.loadDataForSelectedDate()
            async let n: () = NewsService.shared.refreshIfStale()
            async let f: () = FinanceService.shared.loadFinanceData()
            _ = await (w, h, hab, n, f)
            
            // Strictly after all 6 hub data sources finish loading, evaluate automatic morning presentation
            if await SmartBriefingService.shared.checkAutomaticMorningPresentation() {
                try? await Task.sleep(nanoseconds: 600_000_000)
                showingBriefingSheet = true
            }
        }
        .sheet(isPresented: $showingCustomizeSheet) {
            CustomizeDashboardSheet()
        }
        .sheet(isPresented: $showingBriefingSheet) {
            SmartBriefingOverlayView()
        }
        .sheet(isPresented: $showingConstellationSheet) {
            ConstellationSheetView { tab in
                switch tab {
                case .prism: onNavigateToPrism()
                case .cosmos: onNavigateToCosmos()
                case .tagdos: onNavigateToTagdos()
                case .health: onNavigateToHealth()
                case .weather: onNavigateToWeather()
                default: break
                }
            }
        }
        .onChange(of: briefingService.isBriefingPresented) { _, presented in
            if presented != showingBriefingSheet {
                showingBriefingSheet = presented
            }
        }
        .onChange(of: showingBriefingSheet) { _, showing in
            if briefingService.isBriefingPresented != showing {
                briefingService.isBriefingPresented = showing
            }
        }
        .onAppear {
            if briefingService.isBriefingPresented && !showingBriefingSheet {
                showingBriefingSheet = true
            }
            if ProcessInfo.processInfo.arguments.contains("-openBriefingOnLaunch") {
                DispatchQueue.main.asyncAfter(deadline: .now() + 1.8) {
                    showingBriefingSheet = true
                }
            }
        }
    }

    // MARK: - Row Rendering
    @ViewBuilder
    private func dashboardRowView(row: DashboardRow, allWidgets: [DashboardWidgetConfig]) -> some View {
        switch row {
        case .full(let config):
            widgetItemView(config: config, allWidgets: allWidgets)
            
        case .pair(let left, let right):
            HStack(spacing: 14) {
                widgetItemView(config: left, allWidgets: allWidgets)
                    .frame(maxWidth: .infinity)
                widgetItemView(config: right, allWidgets: allWidgets)
                    .frame(maxWidth: .infinity)
            }
            
        case .tallWithSmalls(let tall, let smalls):
            HStack(alignment: .top, spacing: 14) {
                widgetItemView(config: tall, allWidgets: allWidgets)
                    .frame(maxWidth: .infinity)
                
                VStack(spacing: 14) {
                    ForEach(smalls, id: \.id) { small in
                        widgetItemView(config: small, allWidgets: allWidgets)
                            .frame(maxWidth: .infinity)
                    }
                }
                .frame(maxWidth: .infinity)
            }
            
        case .singleSmall(let config):
            HStack(spacing: 14) {
                widgetItemView(config: config, allWidgets: allWidgets)
                    .frame(maxWidth: .infinity)
                Spacer()
                    .frame(maxWidth: .infinity)
            }
        }
    }
    
    @ViewBuilder
    private func widgetItemView(config: DashboardWidgetConfig, allWidgets: [DashboardWidgetConfig]) -> some View {
        let index = allWidgets.firstIndex(where: { $0.id == config.id }) ?? 0
        widgetView(for: config)
            .contextMenu {
                widgetContextMenu(config: config, index: index, totalCount: allWidgets.count)
            }
    }

    // MARK: - Modular Widget Router
    @ViewBuilder
    private func widgetView(for config: DashboardWidgetConfig) -> some View {
        switch config.id {
        case DashboardWidgetType.weather.rawValue:
            WeatherDashboardCard(size: config.size, onTap: onNavigateToWeather)
                .equatable()
        case DashboardWidgetType.cosmos.rawValue:
            CosmosDashboardCard(size: config.size, onTap: onNavigateToCosmos)
                .equatable()
        case DashboardWidgetType.news.rawValue:
            NewsDashboardCard(size: config.size, onTap: onNavigateToNews)
                .equatable()
        case DashboardWidgetType.health.rawValue:
            HealthDashboardCard(size: config.size, onTap: onNavigateToHealth)
                .equatable()
        case DashboardWidgetType.stress.rawValue:
            StressDashboardCard(size: config.size) {
                HealthDataService.shared.activeSubTab = .stress
                onNavigateToHealth()
            }
            .equatable()
        case DashboardWidgetType.habits.rawValue:
            HabitsDashboardCard(size: config.size, onTap: onNavigateToHabits)
                .equatable()
        case DashboardWidgetType.finances.rawValue:
            FinancesDashboardCard(size: config.size, onTap: onNavigateToFinances)
                .equatable()
        case DashboardWidgetType.tagdosNotes.rawValue:
            TagdosNotesDashboardCard(size: config.size, onTap: onNavigateToTagdos)
                .equatable()
        case DashboardWidgetType.prism.rawValue:
            PrismDashboardCard(size: config.size, onTap: onNavigateToPrism)
                .equatable()
        default:
            EmptyView()
        }
    }

    // MARK: - Instant Context Menu (Resize & Reorder)
    @ViewBuilder
    private func widgetContextMenu(config: DashboardWidgetConfig, index: Int, totalCount: Int) -> some View {
        Section("Widget Size") {
            ForEach(DashboardWidgetSize.allCases, id: \.self) { size in
                Button {
                    triggerHaptic()
                    withAnimation(.spring(response: 0.35, dampingFraction: 0.8)) {
                        updateWidgetSize(id: config.id, newSize: size)
                    }
                } label: {
                    HStack {
                        Text(size.displayName)
                        if config.size == size {
                            Image(systemName: "checkmark")
                        }
                    }
                }
            }
        }
        
        Section("Order") {
            if index > 0 {
                Button {
                    triggerHaptic()
                    withAnimation(.spring(response: 0.35, dampingFraction: 0.8)) {
                        moveWidget(fromIndex: index, toIndex: index - 1)
                    }
                } label: {
                    Label("Move Up", systemImage: "arrow.up")
                }
            }
            
            if index < totalCount - 1 {
                Button {
                    triggerHaptic()
                    withAnimation(.spring(response: 0.35, dampingFraction: 0.8)) {
                        moveWidget(fromIndex: index, toIndex: index + 1)
                    }
                } label: {
                    Label("Move Down", systemImage: "arrow.down")
                }
            }
        }
        
        Section {
            Button {
                showingCustomizeSheet = true
            } label: {
                Label("Customize Dashboard...", systemImage: "slider.horizontal.2.square")
            }
        }
    }

    private func updateWidgetSize(id: String, newSize: DashboardWidgetSize) {
        settingsService.update { settings in
            if let idx = settings.dashboardWidgets.firstIndex(where: { $0.id == id }) {
                settings.dashboardWidgets[idx].size = newSize
            }
        }
    }

    private func moveWidget(fromIndex: Int, toIndex: Int) {
        settingsService.update { settings in
            guard fromIndex >= 0 && fromIndex < settings.dashboardWidgets.count,
                  toIndex >= 0 && toIndex < settings.dashboardWidgets.count else { return }
            settings.dashboardWidgets.swapAt(fromIndex, toIndex)
        }
    }
}
