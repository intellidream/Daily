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
    private let onNavigateToPoesis: () -> Void
    private let onNavigateToPrism: () -> Void
    private let onNavigateToPositron: () -> Void
    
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
        onNavigateToPoesis: @escaping () -> Void = {},
        onNavigateToPrism: @escaping () -> Void = {},
        onNavigateToPositron: @escaping () -> Void = {}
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
        self.onNavigateToPoesis = onNavigateToPoesis
        self.onNavigateToPrism = onNavigateToPrism
        self.onNavigateToPositron = onNavigateToPositron
    }

    private func triggerHaptic() {
        if settingsService.settings.hapticsEnabled {
            #if canImport(UIKit)
            UIImpactFeedbackGenerator(style: .medium).impactOccurred()
            #endif
        }
    }
    
    private var lcarsCommandDeckView: some View {
        let p = LCARSPalette.forSkin(settingsService.settings.uiSkin)
        return ScrollView(.horizontal, showsIndicators: false) {
            HStack(spacing: 6) {
                lcarsDeckPill("+150 ML", icon: "drop.fill", color: p.primary, textColor: p.textOnPill) {
                    LCARSSoundEngine.shared.play(.confirm)
                    triggerHaptic()
                    HabitsService.shared.logWater(amountMl: 150, drink: "Small Water")
                }
                lcarsDeckPill("+1 SMOKE", icon: "flame.fill", color: p.alert, textColor: p.textOnPill) {
                    LCARSSoundEngine.shared.play(.alert)
                    triggerHaptic()
                    HabitsService.shared.logSmoke(type: "Cigarette")
                }
                lcarsDeckPill("HEALTH", icon: "heart.fill", color: p.secondary, textColor: p.textOnPill) {
                    LCARSSoundEngine.shared.play(.tab)
                    triggerHaptic()
                    onNavigateToHealth()
                }
                lcarsDeckPill("MONEY", icon: "wallet.bifold.fill", color: p.tertiary, textColor: p.textOnPill) {
                    LCARSSoundEngine.shared.play(.tab)
                    triggerHaptic()
                    onNavigateToFinances()
                }
                lcarsDeckPill("TAGDOS", icon: "checklist", color: p.quaternary, textColor: p.textOnPill) {
                    LCARSSoundEngine.shared.play(.tab)
                    triggerHaptic()
                    onNavigateToTagdos()
                }
            }
        }
    }
    
    private func lcarsDeckPill(_ label: String, icon: String, color: Color, textColor: Color, action: @escaping () -> Void) -> some View {
        Button(action: action) {
            HStack(spacing: 5) {
                Image(systemName: icon)
                    .font(.system(size: 10.5, weight: .bold))
                Text(label)
                    .font(.lcars(size: 12, weight: .bold))
                    .fixedSize(horizontal: true, vertical: false)
                    .lineLimit(1)
            }
            .foregroundColor(textColor)
            .padding(.horizontal, 11)
            .padding(.vertical, 7)
            .background(
                UnevenRoundedRectangle(
                    topLeadingRadius: 14,
                    bottomLeadingRadius: 14,
                    bottomTrailingRadius: 3,
                    topTrailingRadius: 3,
                    style: .continuous
                )
                .fill(color)
            )
        }
        .buttonStyle(.plain)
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
                
                if settingsService.settings.uiSkin.isLcars && settingsService.settings.lcarsCommandDeckEnabled {
                    lcarsCommandDeckView
                }
                
                // Native Coalesced Row-Grid Architecture (100% 120 FPS ProMotion stability)
                let visibleWidgets = settingsService.settings.dashboardWidgets.filter {
                    $0.isVisible && ($0.id != DashboardWidgetType.positron.rawValue || settingsService.settings.positronEnabled)
                }
                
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
                case .positron: onNavigateToPositron()
                case .cosmos: onNavigateToCosmos()
                case .tagdos: onNavigateToTagdos()
                case .poesis: onNavigateToPoesis()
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
        case DashboardWidgetType.poesis.rawValue:
            PoesisDashboardCard(
                size: config.size,
                onTap: onNavigateToPoesis,
                onDictate: {
                    PoesisStore.shared.pendingStartDictation = true
                    onNavigateToPoesis()
                }
            )
            .equatable()
        case DashboardWidgetType.prism.rawValue:
            PrismDashboardCard(size: config.size, onTap: onNavigateToPrism)
                .equatable()
        case DashboardWidgetType.positron.rawValue:
            PositronDashboardCard(size: config.size, onTap: onNavigateToPositron)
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
