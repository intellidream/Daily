import SwiftUI
import DailyCore

/// Signature Liquid Glass User Header banner displaying date, greeting, interactive avatar, and quick access.
public struct HeaderGreetingView: View {
    @ObservedObject private var authService = AuthService.shared
    @ObservedObject private var settingsService = SettingsService.shared
    @ObservedObject private var briefingService = SmartBriefingService.shared
    private let onAvatarTapped: () -> Void
    private let onCustomizeTapped: (() -> Void)?
    private let onBriefingTapped: (() -> Void)?
    
    @State private var isSyncing: Bool = false
    
    public init(
        onAvatarTapped: @escaping () -> Void = {},
        onCustomizeTapped: (() -> Void)? = nil,
        onBriefingTapped: (() -> Void)? = nil
    ) {
        self.onAvatarTapped = onAvatarTapped
        self.onCustomizeTapped = onCustomizeTapped
        self.onBriefingTapped = onBriefingTapped
    }
    
    private static let dateFormatter: DateFormatter = {
        let formatter = DateFormatter()
        formatter.dateFormat = "EEE, MMM d"
        return formatter
    }()
    
    private var formattedDate: String {
        Self.dateFormatter.string(from: Date())
    }
    
    public var body: some View {
        let skin = settingsService.settings.uiSkin
        if skin.isLcars {
            lcarsHeaderBody(skin: skin, palette: LCARSPalette.forSkin(skin))
        } else {
            glassHeaderBody
        }
    }
    
    @ViewBuilder
    private func lcarsHeaderBody(skin: AppUISkin, palette p: LCARSPalette) -> some View {
        let firstName = authService.currentUser?.firstName ?? "Friend"
        VStack(spacing: 3) {
            HStack(alignment: .top, spacing: 3) {
                LCARSElbowShape(corner: .topLeft, armWidth: 16, barHeight: 20, outerRadius: 18, innerRadius: 10)
                    .fill(p.primary)
                    .frame(width: 44, height: 30)
                
                LCARSSegmentedRule(
                    palette: p,
                    height: 20,
                    label: "\(LCARSStardate.string()) · \(skin.shortTag)",
                    rightEndCap: true
                )
            }
            
            HStack(alignment: .center, spacing: 0) {
                VStack(spacing: 3) {
                    Rectangle().fill(p.tertiary)
                    Rectangle().fill(p.quaternary).frame(height: 14)
                }
                .frame(width: 16)
                
                HStack(alignment: .center, spacing: 12) {
                Button {
                    triggerHaptic()
                    onAvatarTapped()
                } label: {
                    ZStack(alignment: .bottomTrailing) {
                        ZStack {
                            Circle()
                                .strokeBorder(p.primary, lineWidth: 2)
                                .frame(width: 46, height: 46)
                            
                            if let avatarUrl = authService.currentUser?.avatarUrl, let url = URL(string: avatarUrl) {
                                CachedAsyncImage(url: url) { image in
                                    image.resizable()
                                        .scaledToFill()
                                        .frame(width: 40, height: 40)
                                        .clipShape(Circle())
                                } placeholder: {
                                    defaultAvatarGlyph
                                }
                            } else {
                                defaultAvatarGlyph
                            }
                        }
                        
                        Circle()
                            .fill(p.success)
                            .frame(width: 10, height: 10)
                            .overlay(Circle().stroke(Color.black, lineWidth: 2))
                            .offset(x: 1, y: 1)
                    }
                }
                .buttonStyle(.plain)
                
                VStack(alignment: .leading, spacing: 2) {
                    HStack(spacing: 6) {
                        Text(formattedDate.uppercased())
                            .font(.lcarsNumeric(size: 11, weight: .bold))
                            .foregroundColor(p.primary)
                            .lineLimit(1)
                            .fixedSize()
                        
                        if onBriefingTapped != nil && briefingService.hasBriefingAvailable {
                            Button {
                                triggerHaptic()
                                briefingService.markBriefingAsRead()
                                onBriefingTapped?()
                            } label: {
                                HStack(spacing: 3) {
                                    Image(systemName: "sparkles")
                                        .font(.system(size: 9, weight: .bold))
                                    Text("BRIEF")
                                        .font(.lcars(size: 10, weight: .bold))
                                }
                                .foregroundColor(p.textOnPill)
                                .padding(.horizontal, 6)
                                .padding(.vertical, 2)
                                .background(p.accentInfo, in: Capsule())
                            }
                            .buttonStyle(.plain)
                        }
                    }
                    
                    Text("HI, \(firstName.uppercased())")
                        .font(.lcars(size: 26, weight: .bold))
                        .foregroundColor(p.textPrimary)
                        .lineLimit(1)
                }
                .contentShape(Rectangle())
                .onTapGesture {
                    if let onBriefing = onBriefingTapped {
                        triggerHaptic()
                        briefingService.markBriefingAsRead()
                        onBriefing()
                    }
                }
                
                Spacer(minLength: 4)
                
                HStack(spacing: 5) {
                    // Quick Sync Action Pill (matches glassHeaderBody)
                    Button {
                        guard !isSyncing else { return }
                        triggerHaptic()
                        withAnimation(.easeInOut(duration: 0.2)) {
                            isSyncing = true
                        }
                        Task { @MainActor in
                            HabitsService.shared.reloadFromLocalStorage()
                            Task { @MainActor in
                                await NewsService.shared.loadFeed(NewsService.shared.selectedFeed, forceRefresh: true)
                            }
                            async let w: () = WeatherService.shared.refreshWeather(force: true)
                            async let h: () = HealthDataService.shared.loadDataForSelectedDate(forceRefresh: true)
                            async let hab: () = HabitsService.shared.loadDataForSelectedDate(forceRefresh: true)
                            async let f: () = FinanceService.shared.loadFinanceData(forceRefresh: true)
                            async let s: () = SavedArticlesService.shared.syncWithSupabase()
                            _ = await (w, h, hab, f, s)
                            TagdosStore.shared.syncWithWidgets()
                            SmartBriefingService.shared.refreshLocalWidgetBriefingIfNeeded()
                            
                            try? await Task.sleep(nanoseconds: 350_000_000)
                            withAnimation(.easeInOut(duration: 0.25)) {
                                isSyncing = false
                            }
                        }
                    } label: {
                        Image(systemName: "arrow.triangle.2.circlepath")
                            .font(.system(size: 13, weight: .bold))
                            .foregroundColor(p.textOnPill)
                            .rotationEffect(.degrees(isSyncing ? 360 : 0))
                            .animation(isSyncing ? .linear(duration: 0.9).repeatForever(autoreverses: false) : .default, value: isSyncing)
                            .frame(width: 36, height: 34)
                            .background(isSyncing ? p.primary : p.accentInfo, in: Capsule())
                    }
                    .buttonStyle(.plain)
                    .help("Sync All Data with Supabase (⌘R)")
                    
                    if let onCustomize = onCustomizeTapped {
                        Button {
                            triggerHaptic()
                            onCustomize()
                        } label: {
                            Image(systemName: "slider.horizontal.2.square")
                                .font(.system(size: 13, weight: .bold))
                                .foregroundColor(p.textOnPill)
                                .frame(width: 36, height: 34)
                                .background(p.tertiary, in: Capsule())
                        }
                        .buttonStyle(.plain)
                    }
                    
                    Button {
                        triggerHaptic()
                        onAvatarTapped()
                    } label: {
                        Image(systemName: "gearshape.fill")
                            .font(.system(size: 13, weight: .bold))
                            .foregroundColor(p.textOnPill)
                            .frame(width: 36, height: 34)
                            .background(p.secondary, in: Capsule())
                    }
                    .buttonStyle(.plain)
                }
                }
                .padding(.leading, 10)
                .padding(.trailing, 8)
                .padding(.vertical, 6)
            }
            .fixedSize(horizontal: false, vertical: true)
            
            HStack(alignment: .bottom, spacing: 3) {
                LCARSElbowShape(corner: .bottomLeft, armWidth: 16, barHeight: 4, outerRadius: 10, innerRadius: 5)
                    .fill(p.primary)
                    .frame(width: 30, height: 10)
                Rectangle()
                    .fill(p.quaternary.opacity(0.65))
                    .frame(maxWidth: .infinity)
                    .frame(height: 4)
                Rectangle()
                    .fill(p.secondary)
                    .frame(width: 32, height: 4)
            }
        }
        .background(Color.black)
        .contentShape(Rectangle())
        .onTapGesture {
            if let onBriefing = onBriefingTapped {
                triggerHaptic()
                briefingService.markBriefingAsRead()
                onBriefing()
            }
        }
    }
    
    private var glassHeaderBody: some View {
        HStack(alignment: .center, spacing: 12) {
            // Interactive Glass Avatar Button with glow and live status dot
            Button {
                triggerHaptic()
                onAvatarTapped()
            } label: {
                ZStack(alignment: .bottomTrailing) {
                    ZStack {
                        Circle()
                            .strokeBorder(
                                LinearGradient(
                                    colors: [ThemeColors.accentCyan, ThemeColors.accentBlue, ThemeColors.accentPurple],
                                    startPoint: .topLeading,
                                    endPoint: .bottomTrailing
                                ),
                                lineWidth: 2
                            )
                            .frame(width: 48, height: 48)
                        
                        if let avatarUrl = authService.currentUser?.avatarUrl, let url = URL(string: avatarUrl) {
                            CachedAsyncImage(url: url) { image in
                                image.resizable()
                                    .scaledToFill()
                                    .frame(width: 44, height: 44)
                                    .clipShape(Circle())
                            } placeholder: {
                                defaultAvatarGlyph
                            }
                        } else {
                            defaultAvatarGlyph
                        }
                    }
                    .shadow(color: ThemeColors.accentCyan.opacity(0.4), radius: 10, x: 0, y: 2)
                    
                    // Live Sync Status Dot
                    Circle()
                        .fill(ThemeColors.success)
                        .frame(width: 11, height: 11)
                        .overlay(Circle().stroke(Color(hex: "030609"), lineWidth: 2))
                        .shadow(color: ThemeColors.success.opacity(0.8), radius: 3)
                        .offset(x: 1, y: 1)
                }
            }
            .buttonStyle(.plain)

            // Greeting & Calendar Context (Tapping triggers Smart Briefing)
            VStack(alignment: .leading, spacing: 5) {
                HStack(spacing: 6) {
                    // Micro date badge pill
                    HStack(spacing: 4) {
                        Circle()
                            .fill(ThemeColors.accentCyan)
                            .frame(width: 4.5, height: 4.5)
                            .shadow(color: ThemeColors.accentCyan, radius: 2)
                        
                        Text(formattedDate.uppercased())
                            .font(.system(size: 10, weight: .bold, design: .rounded))
                            .foregroundColor(ThemeColors.accentCyan)
                            .lineLimit(1)
                            .fixedSize()
                    }
                    .padding(.horizontal, 7)
                    .padding(.vertical, 3)
                    .background(
                        Capsule()
                            .fill(ThemeColors.accentCyan.opacity(0.12))
                    )
                    .overlay(
                        Capsule()
                            .strokeBorder(ThemeColors.accentCyan.opacity(0.25), lineWidth: 0.8)
                    )

                    // Ambient Briefing Sparkle Indicator (Pulsing when unread)
                    if onBriefingTapped != nil && briefingService.hasBriefingAvailable {
                        Button {
                            triggerHaptic()
                            briefingService.markBriefingAsRead()
                            onBriefingTapped?()
                        } label: {
                            Image(systemName: "sparkles")
                                .font(.system(size: 11, weight: .bold))
                                .foregroundColor(ThemeColors.accentCyan)
                                .shadow(
                                    color: ThemeColors.accentCyan.opacity(briefingService.hasUnreadBrief ? 0.8 : 0.2),
                                    radius: briefingService.hasUnreadBrief ? 6 : 2
                                )
                                .scaleEffect(briefingService.hasUnreadBrief ? 1.12 : 1.0)
                                .opacity(briefingService.hasUnreadBrief ? 1.0 : 0.8)
                        }
                        .buttonStyle(.plain)
                    }
                }
                
                let firstName = authService.currentUser?.firstName ?? "Friend"
                Text("Hi, \(firstName)!")
                    .font(.system(size: 24, weight: .bold, design: .rounded))
                    .foregroundColor(.white)
                    .shadow(color: Color.black.opacity(0.3), radius: 4, x: 0, y: 1)
            }
            .contentShape(Rectangle())
            .onTapGesture {
                if let onBriefing = onBriefingTapped {
                    triggerHaptic()
                    briefingService.markBriefingAsRead()
                    onBriefing()
                }
            }
            
            Spacer()
                .contentShape(Rectangle())
                .onTapGesture {
                    if let onBriefing = onBriefingTapped {
                        triggerHaptic()
                        briefingService.markBriefingAsRead()
                        onBriefing()
                    }
                }

            HStack(spacing: 8) {
                // Quick Sync Action Button with spinning animation & haptic
                Button {
                    guard !isSyncing else { return }
                    triggerHaptic()
                    withAnimation(.easeInOut(duration: 0.2)) {
                        isSyncing = true
                    }
                    Task { @MainActor in
                        HabitsService.shared.reloadFromLocalStorage()
                        Task { @MainActor in
                            await NewsService.shared.loadFeed(NewsService.shared.selectedFeed, forceRefresh: true)
                        }
                        async let w: () = WeatherService.shared.refreshWeather(force: true)
                        async let h: () = HealthDataService.shared.loadDataForSelectedDate(forceRefresh: true)
                        async let hab: () = HabitsService.shared.loadDataForSelectedDate(forceRefresh: true)
                        async let f: () = FinanceService.shared.loadFinanceData(forceRefresh: true)
                        async let s: () = SavedArticlesService.shared.syncWithSupabase()
                        _ = await (w, h, hab, f, s)
                        TagdosStore.shared.syncWithWidgets()
                        SmartBriefingService.shared.refreshLocalWidgetBriefingIfNeeded()
                        
                        try? await Task.sleep(nanoseconds: 350_000_000)
                        withAnimation(.easeInOut(duration: 0.25)) {
                            isSyncing = false
                        }
                    }
                } label: {
                    Image(systemName: "arrow.triangle.2.circlepath")
                        .font(.system(size: 15, weight: .semibold))
                        .foregroundColor(isSyncing ? ThemeColors.accentCyan : .white.opacity(0.85))
                        .rotationEffect(.degrees(isSyncing ? 360 : 0))
                        .animation(isSyncing ? .linear(duration: 0.9).repeatForever(autoreverses: false) : .default, value: isSyncing)
                        .frame(width: 40, height: 40)
                        .background(
                            Circle()
                                .fill(ThemeColors.panelSurface.opacity(0.72))
                                .overlay(Circle().fill(Color.white.opacity(0.08)))
                        )
                        .overlay(
                            Circle()
                                .strokeBorder(
                                    LinearGradient(
                                        colors: isSyncing
                                            ? [ThemeColors.accentCyan.opacity(0.8), ThemeColors.accentBlue.opacity(0.4)]
                                            : [Color.white.opacity(0.4), Color.white.opacity(0.1)],
                                        startPoint: .topLeading,
                                        endPoint: .bottomTrailing
                                    ),
                                    lineWidth: 1
                                )
                        )
                        .shadow(color: isSyncing ? ThemeColors.accentCyan.opacity(0.35) : Color.black.opacity(0.15), radius: 4, x: 0, y: 2)
                }
                .buttonStyle(.plain)
                .help("Sync All Data with Supabase (⌘R)")

                // Customize Dashboard Action Button
                if let onCustomize = onCustomizeTapped {
                    Button {
                        triggerHaptic()
                        onCustomize()
                    } label: {
                        Image(systemName: "slider.horizontal.2.square")
                            .font(.system(size: 15, weight: .semibold))
                            .foregroundColor(.white.opacity(0.85))
                            .frame(width: 40, height: 40)
                            .background(
                                Circle()
                                    .fill(ThemeColors.panelSurface.opacity(0.72))
                                    .overlay(Circle().fill(Color.white.opacity(0.08)))
                            )
                            .overlay(
                                Circle()
                                    .strokeBorder(
                                        LinearGradient(
                                            colors: [Color.white.opacity(0.4), Color.white.opacity(0.1)],
                                            startPoint: .topLeading,
                                            endPoint: .bottomTrailing
                                        ),
                                        lineWidth: 1
                                    )
                            )
                            .shadow(color: Color.black.opacity(0.15), radius: 4, x: 0, y: 2)
                    }
                    .buttonStyle(.plain)
                }

                // Quick Settings Action Button with Glass styling
                Button {
                    triggerHaptic()
                    onAvatarTapped()
                } label: {
                    Image(systemName: "gearshape.fill")
                        .font(.system(size: 16, weight: .semibold))
                        .foregroundColor(.white.opacity(0.85))
                        .frame(width: 40, height: 40)
                        .background(
                            Circle()
                                .fill(ThemeColors.panelSurface.opacity(0.72))
                                .overlay(Circle().fill(Color.white.opacity(0.08)))
                        )
                        .overlay(
                            Circle()
                                .strokeBorder(
                                    LinearGradient(
                                        colors: [Color.white.opacity(0.4), Color.white.opacity(0.1)],
                                        startPoint: .topLeading,
                                        endPoint: .bottomTrailing
                                    ),
                                    lineWidth: 1
                                )
                        )
                        .shadow(color: Color.black.opacity(0.15), radius: 4, x: 0, y: 2)
                }
                .buttonStyle(.plain)
            }
        }
        .padding(.horizontal, 18)
        .padding(.vertical, 16)
        .background {
            heroGlassBackdrop
        }
        .contentShape(RoundedRectangle(cornerRadius: 24, style: .continuous))
        .onTapGesture {
            if let onBriefing = onBriefingTapped {
                triggerHaptic()
                briefingService.markBriefingAsRead()
                onBriefing()
            }
        }
    }
    
    private var heroGlassBackdrop: some View {
        ZStack {
            // 1. Acrylic dark glass base
            RoundedRectangle(cornerRadius: 24, style: .continuous)
                .fill(ThemeColors.panelSurface.opacity(0.75))
            
            // 2. Translucent aurora mesh wash (cyan to indigo to violet aura)
            RoundedRectangle(cornerRadius: 24, style: .continuous)
                .fill(
                    LinearGradient(
                        stops: [
                            .init(color: ThemeColors.accentCyan.opacity(0.14), location: 0.0),
                            .init(color: ThemeColors.accentBlue.opacity(0.08), location: 0.45),
                            .init(color: ThemeColors.glowPurple.opacity(0.07), location: 0.85),
                            .init(color: Color.white.opacity(0.03), location: 1.0)
                        ],
                        startPoint: .topLeading,
                        endPoint: .bottomTrailing
                    )
                )
            
            // 3. Subtle radial specular glow centered near avatar
            RoundedRectangle(cornerRadius: 24, style: .continuous)
                .fill(
                    RadialGradient(
                        colors: [
                            ThemeColors.accentCyan.opacity(briefingService.hasUnreadBrief ? 0.28 : 0.18),
                            ThemeColors.accentBlue.opacity(briefingService.hasUnreadBrief ? 0.12 : 0.06),
                            Color.clear
                        ],
                        center: .init(x: 0.15, y: 0.35),
                        startRadius: 10,
                        endRadius: 150
                    )
                )
        }
        .overlay {
            // 4. Specular multi-stop glowing glass border
            RoundedRectangle(cornerRadius: 24, style: .continuous)
                .strokeBorder(
                    LinearGradient(
                        stops: [
                            .init(color: briefingService.hasUnreadBrief ? ThemeColors.accentCyan.opacity(0.85) : Color.white.opacity(0.55), location: 0.0),
                            .init(color: ThemeColors.accentCyan.opacity(briefingService.hasUnreadBrief ? 0.75 : 0.45), location: 0.3),
                            .init(color: ThemeColors.accentBlue.opacity(0.25), location: 0.6),
                            .init(color: Color.white.opacity(0.12), location: 1.0)
                        ],
                        startPoint: .topLeading,
                        endPoint: .bottomTrailing
                    ),
                    lineWidth: briefingService.hasUnreadBrief ? 1.4 : 1.2
                )
        }
        .shadow(color: Color.black.opacity(0.28), radius: 10, x: 0, y: 5)
        .shadow(color: ThemeColors.accentCyan.opacity(0.10), radius: 16, x: 0, y: 6)
    }
    
    private func triggerHaptic() {
        LCARSSoundEngine.shared.play(.tap)
        if settingsService.settings.hapticsEnabled {
            #if canImport(UIKit)
            UIImpactFeedbackGenerator(style: .medium).impactOccurred()
            #endif
        }
    }
    
    private var defaultAvatarGlyph: some View {
        Circle()
            .fill(
                LinearGradient(
                    colors: [ThemeColors.accentBlue.opacity(0.5), ThemeColors.accentCyan.opacity(0.3)],
                    startPoint: .topLeading,
                    endPoint: .bottomTrailing
                )
            )
            .frame(width: 44, height: 44)
            .overlay {
                let initial = String(authService.currentUser?.firstName.prefix(1) ?? "G").uppercased()
                Text(initial)
                    .font(.system(size: 19, weight: .bold, design: .rounded))
                    .foregroundColor(.white)
            }
    }
}
