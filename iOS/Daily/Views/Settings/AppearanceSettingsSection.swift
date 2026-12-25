import SwiftUI
import DailyCore

public struct AppearanceSettingsSection: View {
    @ObservedObject private var settingsService = SettingsService.shared
    
    public init() {}
    
    public var body: some View {
        let activeSkin = settingsService.settings.uiSkin
        let isLcars = activeSkin.isLcars
        let lcarsPalette = LCARSPalette.forSkin(activeSkin)
        
        GlassCard(cornerRadius: 18, padding: 18) {
            VStack(alignment: .leading, spacing: 16) {
                HStack(spacing: 8) {
                    Image(systemName: isLcars ? "square.stack.3d.up.fill" : "paintpalette.fill")
                        .foregroundColor(ThemeColors.accentCyan)
                    Text(isLcars ? "APPEARANCE & LCARS ENGINE" : "Appearance")
                        .font(isLcars ? .lcars(size: 18, weight: .bold) : .system(size: 16, weight: .semibold))
                        .foregroundColor(isLcars ? lcarsPalette.textPrimary : .white)
                    Spacer()
                    if isLcars {
                        Text(activeSkin.shortTag)
                            .font(.lcars(size: 11, weight: .bold))
                            .foregroundColor(lcarsPalette.textOnPill)
                            .padding(.horizontal, 8)
                            .padding(.vertical, 3)
                            .background(lcarsPalette.primary, in: Capsule())
                    }
                }
                
                // 0. Interface Skin & Chrome Shell Selector
                VStack(alignment: .leading, spacing: 10) {
                    Text(isLcars ? "INTERFACE ENGINE" : "Interface Skin")
                        .font(isLcars ? .lcars(size: 14, weight: .bold) : .system(size: 14, weight: .medium))
                        .foregroundColor(isLcars ? lcarsPalette.primary : .white)
                    
                    VStack(spacing: 8) {
                        ForEach(AppUISkin.allCases) { skin in
                            skinPresetRow(skin: skin, isSelected: activeSkin == skin)
                        }
                    }
                }
                
                Divider()
                    .background(isLcars ? lcarsPalette.primary.opacity(0.28) : Color.white.opacity(0.15))
                
                if isLcars {
                    // OLED Status Badge (Light/Dark & Glass Intensity overridden by LCARS)
                    HStack(spacing: 8) {
                        Rectangle()
                            .fill(lcarsPalette.primary)
                            .frame(width: 4, height: 28)
                        VStack(alignment: .leading, spacing: 2) {
                            Text("LCARS OLED BLACK MODE ACTIVE")
                                .font(.lcars(size: 12, weight: .bold))
                                .foregroundColor(lcarsPalette.primary)
                            Text("Zero blur · Zero shadow · Pure #000000 canvas · Local-only (0 Egress)")
                                .font(.system(size: 11, weight: .regular))
                                .foregroundColor(lcarsPalette.textMuted)
                        }
                        Spacer()
                    }
                    .padding(.vertical, 4)
                    
                    Divider()
                        .background(lcarsPalette.primary.opacity(0.28))
                    
                    // LCARS Sound Effects (Chirp) Toggle + Preview
                    VStack(alignment: .leading, spacing: 10) {
                        Toggle(isOn: Binding(
                            get: { settingsService.settings.lcarsSoundEffectsEnabled },
                            set: { enabled in
                                settingsService.update { $0.lcarsSoundEffectsEnabled = enabled }
                                if enabled {
                                    LCARSSoundEngine.shared.play(.engage, forcePreview: true)
                                }
                            }
                        )) {
                            VStack(alignment: .leading, spacing: 2) {
                                Text("LCARS SOUND EFFECTS (CHIRP)")
                                    .font(.lcars(size: 14, weight: .bold))
                                    .foregroundColor(lcarsPalette.textPrimary)
                                Text("Subtle synthesized console chirps on taps & navigation (opt-in, mixes with music & podcasts)")
                                    .font(.system(size: 11, weight: .regular))
                                    .foregroundColor(lcarsPalette.textMuted)
                            }
                        }
                        .tint(lcarsPalette.primary)
                        
                        Button {
                            LCARSSoundEngine.shared.play(.engage, forcePreview: true)
                        } label: {
                            HStack(spacing: 6) {
                                Image(systemName: "waveform")
                                    .font(.system(size: 12, weight: .bold))
                                Text("TEST CHIRP")
                                    .font(.lcars(size: 13, weight: .bold))
                            }
                            .foregroundColor(lcarsPalette.textOnPill)
                            .padding(.horizontal, 14)
                            .padding(.vertical, 7)
                            .background(lcarsPalette.secondary, in: Capsule())
                        }
                        .buttonStyle(.plain)
                        
                        ScrollView(.horizontal, showsIndicators: false) {
                            HStack(spacing: 6) {
                                ForEach(LCARSSoundEngine.SoundEffect.allCases, id: \.self) { cue in
                                    Button {
                                        LCARSSoundEngine.shared.play(cue, forcePreview: true)
                                    } label: {
                                        Text(cue.rawValue.uppercased())
                                            .font(.lcars(size: 11, weight: .bold))
                                            .foregroundColor(cue == .alert ? lcarsPalette.textOnPill : lcarsPalette.textPrimary)
                                            .padding(.horizontal, 10)
                                            .padding(.vertical, 5)
                                            .background(
                                                Capsule().fill(cue == .alert ? lcarsPalette.alert : lcarsPalette.surfaceElevated)
                                            )
                                            .overlay(
                                                Capsule().strokeBorder(cue == .alert ? Color.clear : lcarsPalette.primary.opacity(0.45), lineWidth: 1)
                                            )
                                    }
                                    .buttonStyle(.plain)
                                }
                            }
                        }
                        
                        // Granular Volume Slider
                        VStack(alignment: .leading, spacing: 4) {
                            HStack {
                                Text("CONSOLE VOLUME")
                                    .font(.lcars(size: 11, weight: .bold))
                                    .foregroundColor(lcarsPalette.textMuted)
                                Spacer()
                                Text("\(Int(round(settingsService.settings.lcarsSoundVolume * 100)))%")
                                    .font(.lcars(size: 12, weight: .bold))
                                    .foregroundColor(lcarsPalette.primary)
                            }
                            Slider(
                                value: Binding(
                                    get: { settingsService.settings.lcarsSoundVolume },
                                    set: { val in settingsService.update { $0.lcarsSoundVolume = val } }
                                ),
                                in: 0.15...1.0,
                                step: 0.05
                            ) { _ in
                                LCARSSoundEngine.shared.play(.tap, forcePreview: true)
                            }
                            .tint(lcarsPalette.primary)
                        }
                        
                        // Category Filters
                        HStack(spacing: 6) {
                            lcarsCategoryPill(title: "NAV", isOn: settingsService.settings.lcarsSoundNavEnabled, palette: lcarsPalette) {
                                settingsService.update { $0.lcarsSoundNavEnabled.toggle() }
                            }
                            lcarsCategoryPill(title: "ACTIONS", isOn: settingsService.settings.lcarsSoundActionsEnabled, palette: lcarsPalette) {
                                settingsService.update { $0.lcarsSoundActionsEnabled.toggle() }
                            }
                            lcarsCategoryPill(title: "ALERTS", isOn: settingsService.settings.lcarsSoundAlertsEnabled, palette: lcarsPalette) {
                                settingsService.update { $0.lcarsSoundAlertsEnabled.toggle() }
                            }
                        }
                        
                        Divider()
                            .background(lcarsPalette.primary.opacity(0.28))
                        
                        Toggle(isOn: Binding(
                            get: { settingsService.settings.lcarsPanelCodesEnabled },
                            set: { enabled in settingsService.update { $0.lcarsPanelCodesEnabled = enabled } }
                        )) {
                            VStack(alignment: .leading, spacing: 2) {
                                Text("PANEL TELEMETRY CODES")
                                    .font(.lcars(size: 14, weight: .bold))
                                    .foregroundColor(lcarsPalette.textPrimary)
                                Text("Show subtle Starfleet ID tags (01-MET, 04-BIO, etc.) on dashboard cards")
                                    .font(.system(size: 11, weight: .regular))
                                    .foregroundColor(lcarsPalette.textMuted)
                            }
                        }
                        .tint(lcarsPalette.primary)
                        
                        Toggle(isOn: Binding(
                            get: { settingsService.settings.lcarsCommandDeckEnabled },
                            set: { enabled in
                                settingsService.update { $0.lcarsCommandDeckEnabled = enabled }
                                LCARSSoundEngine.shared.play(.tap)
                            }
                        )) {
                            VStack(alignment: .leading, spacing: 2) {
                                Text("LCARS COMMAND DECK")
                                    .font(.lcars(size: 14, weight: .bold))
                                    .foregroundColor(lcarsPalette.textPrimary)
                                Text("Show quick-action pill strip below Dashboard header")
                                    .font(.system(size: 11, weight: .regular))
                                    .foregroundColor(lcarsPalette.textMuted)
                            }
                        }
                        .tint(lcarsPalette.secondary)
                        
                        Toggle(isOn: Binding(
                            get: { settingsService.settings.lcarsDockedRailEnabled },
                            set: { enabled in
                                settingsService.update { $0.lcarsDockedRailEnabled = enabled }
                                LCARSSoundEngine.shared.play(.tab)
                            }
                        )) {
                            VStack(alignment: .leading, spacing: 2) {
                                Text("DOCKED PADD NAV RAIL")
                                    .font(.lcars(size: 14, weight: .bold))
                                    .foregroundColor(lcarsPalette.textPrimary)
                                Text("Edge-to-edge segmented LCARS navigation rail instead of floating capsule")
                                    .font(.system(size: 11, weight: .regular))
                                    .foregroundColor(lcarsPalette.textMuted)
                            }
                        }
                        .tint(lcarsPalette.tertiary)
                        
                        Toggle(isOn: Binding(
                            get: { settingsService.settings.syncAppIconWithSkin },
                            set: { enabled in
                                settingsService.update { $0.syncAppIconWithSkin = enabled }
                                AppIconManager.shared.syncIcon(syncEnabled: enabled)
                                LCARSSoundEngine.shared.play(.tap)
                            }
                        )) {
                            VStack(alignment: .leading, spacing: 2) {
                                Text("SYNC APP ICON WITH LCARS")
                                    .font(.lcars(size: 14, weight: .bold))
                                    .foregroundColor(lcarsPalette.textPrimary)
                                Text("Automatically switch the Home Screen icon between Orbit, TNG, and Picard")
                                    .font(.system(size: 11, weight: .regular))
                                    .foregroundColor(lcarsPalette.textMuted)
                            }
                        }
                        .tint(lcarsPalette.primary)
                    }
                } else {
                    // 1. Theme Picker (Liquid Glass only)
                    VStack(alignment: .leading, spacing: 8) {
                        Text("Application Theme")
                            .font(.system(size: 14, weight: .medium))
                            .foregroundColor(.white)
                        
                        Picker("Theme", selection: Binding(
                            get: { settingsService.settings.theme },
                            set: { newTheme in
                                settingsService.update { $0.theme = newTheme }
                            }
                        )) {
                            ForEach(AppTheme.allCases, id: \.self) { theme in
                                Text(theme.displayName).tag(theme)
                            }
                        }
                        .pickerStyle(.segmented)
                    }
                    
                    Divider()
                        .background(Color.white.opacity(0.15))
                    
                    // 2. Glass Intensity Picker (Liquid Glass only)
                    VStack(alignment: .leading, spacing: 8) {
                        HStack {
                            Text("Liquid Glass Intensity")
                                .font(.system(size: 14, weight: .medium))
                                .foregroundColor(.white)
                            Spacer()
                            Text(settingsService.settings.glassIntensity.displayName)
                                .font(.system(size: 12, weight: .semibold))
                                .foregroundColor(ThemeColors.accentCyan)
                        }
                        
                        Picker("Glass Intensity", selection: Binding(
                            get: { settingsService.settings.glassIntensity },
                            set: { newIntensity in
                                settingsService.update { $0.glassIntensity = newIntensity }
                            }
                        )) {
                            ForEach(GlassIntensity.allCases, id: \.self) { intensity in
                                Text(intensity.displayName).tag(intensity)
                            }
                        }
                        .pickerStyle(.segmented)
                    }
                }
                
                Divider()
                    .background(isLcars ? lcarsPalette.primary.opacity(0.28) : Color.white.opacity(0.15))
                
                // 3. Haptics Toggle
                Toggle(isOn: Binding(
                    get: { settingsService.settings.hapticsEnabled },
                    set: { enabled in
                        settingsService.update { $0.hapticsEnabled = enabled }
                    }
                )) {
                    VStack(alignment: .leading, spacing: 2) {
                        Text(isLcars ? "HAPTIC FEEDBACK" : "Haptic Feedback")
                            .font(isLcars ? .lcars(size: 14, weight: .bold) : .system(size: 14, weight: .medium))
                            .foregroundColor(isLcars ? lcarsPalette.textPrimary : .white)
                        Text("Subtle tactile responses for buttons and switches")
                            .font(.system(size: 11, weight: .regular))
                            .foregroundColor(ThemeColors.fgMutedDark)
                    }
                }
                .tint(ThemeColors.accentBlue)
            }
        }
    }
    
    @ViewBuilder
    private func skinPresetRow(skin: AppUISkin, isSelected: Bool) -> some View {
        let activePalette = LCARSPalette.forSkin(settingsService.settings.uiSkin)
        let rowColors: [Color] = {
            if skin.isLcars {
                return LCARSPalette.forSkin(skin).swatchHexes.map { Color(hex: $0) }
            }
            return [Color(hex: "00E5FF"), Color(hex: "4A9EFF"), Color(hex: "AF52DE")]
        }()
        let borderColor: Color = isSelected
            ? (skin.isLcars ? LCARSPalette.forSkin(skin).primary : ThemeColors.accentCyan)
            : Color.white.opacity(0.12)
        
        Button {
            withAnimation(.easeInOut(duration: 0.22)) {
                settingsService.update { $0.uiSkin = skin }
            }
            AppIconManager.shared.syncIcon(for: skin)
            if skin.isLcars && settingsService.settings.lcarsSoundEffectsEnabled {
                LCARSSoundEngine.shared.play(.engage)
            }
        } label: {
            HStack(spacing: 12) {
                // Mini 3-bar palette swatch
                HStack(spacing: 3) {
                    ForEach(0..<3, id: \.self) { idx in
                        Capsule(style: .continuous)
                            .fill(rowColors[idx])
                            .frame(width: 6, height: 24)
                    }
                }
                
                VStack(alignment: .leading, spacing: 2) {
                    Text(skin.displayName)
                        .font(skin.isLcars ? .lcars(size: 15, weight: .bold) : .system(size: 14, weight: .semibold))
                        .foregroundColor(.white)
                    Text(skin.subtitle)
                        .font(.system(size: 11, weight: .regular))
                        .foregroundColor(settingsService.settings.uiSkin.isLcars ? activePalette.textMuted : ThemeColors.fgMutedDark)
                        .lineLimit(1)
                }
                
                Spacer()
                
                if isSelected {
                    Image(systemName: "checkmark.circle.fill")
                        .font(.system(size: 18, weight: .bold))
                        .foregroundColor(skin.isLcars ? LCARSPalette.forSkin(skin).primary : ThemeColors.accentCyan)
                } else {
                    Circle()
                        .strokeBorder(Color.white.opacity(0.25), lineWidth: 1.5)
                        .frame(width: 18, height: 18)
                }
            }
            .padding(.horizontal, 12)
            .padding(.vertical, 10)
            .background {
                RoundedRectangle(cornerRadius: skin.isLcars ? 8 : 12, style: .continuous)
                    .fill(isSelected ? borderColor.opacity(0.14) : Color.white.opacity(0.04))
            }
            .overlay {
                RoundedRectangle(cornerRadius: skin.isLcars ? 8 : 12, style: .continuous)
                    .strokeBorder(borderColor, lineWidth: isSelected ? 1.5 : 1)
            }
        }
        .buttonStyle(.plain)
    }
    
    @ViewBuilder
    private func lcarsCategoryPill(title: String, isOn: Bool, palette: LCARSPalette, action: @escaping () -> Void) -> some View {
        Button {
            action()
        } label: {
            Text(title)
                .font(.lcars(size: 11, weight: .bold))
                .foregroundColor(isOn ? palette.textOnPill : palette.textMuted)
                .frame(maxWidth: .infinity)
                .padding(.vertical, 6)
                .background(Capsule().fill(isOn ? palette.primary : palette.surfaceElevated))
                .overlay(Capsule().strokeBorder(isOn ? Color.clear : palette.primary.opacity(0.35), lineWidth: 1))
        }
        .buttonStyle(.plain)
    }
}
