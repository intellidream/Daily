import SwiftUI
import DailyCore
#if canImport(UIKit)
import UIKit
#endif

/// Quick logging grid for Bubbles and Smokes with tactile haptics.
public struct HabitQuickActionGrid: View {
    public let habitType: HabitType
    public let onLogWater: (WaterPreset, Int) -> Void
    public let onLogCustomWater: (Double, String) -> Void
    public let onLogSmoke: (SmokePreset, Int) -> Void
    public let onOpenCravingEmergency: () -> Void
    
    @ObservedObject private var settingsService = SettingsService.shared
    @State private var selectedMultiplier: Int = 1
    @State private var showingCustomWaterSheet = false
    @State private var customAmountText = ""
    @State private var customDrinkName = "Water"
    
    public init(
        habitType: HabitType,
        onLogWater: @escaping (WaterPreset, Int) -> Void,
        onLogCustomWater: @escaping (Double, String) -> Void = { _, _ in },
        onLogSmoke: @escaping (SmokePreset, Int) -> Void,
        onOpenCravingEmergency: @escaping () -> Void
    ) {
        self.habitType = habitType
        self.onLogWater = onLogWater
        self.onLogCustomWater = onLogCustomWater
        self.onLogSmoke = onLogSmoke
        self.onOpenCravingEmergency = onOpenCravingEmergency
    }
    
    public init(
        habitType: HabitType,
        onLogWater: @escaping (WaterPreset) -> Void,
        onLogCustomWater: @escaping (Double, String) -> Void = { _, _ in },
        onLogSmoke: @escaping (SmokePreset) -> Void,
        onOpenCravingEmergency: @escaping () -> Void
    ) {
        self.habitType = habitType
        self.onLogWater = { preset, _ in onLogWater(preset) }
        self.onLogCustomWater = onLogCustomWater
        self.onLogSmoke = { preset, _ in onLogSmoke(preset) }
        self.onOpenCravingEmergency = onOpenCravingEmergency
    }
    
    private func triggerHaptic() {
        if settingsService.settings.hapticsEnabled {
            #if canImport(UIKit)
            UIImpactFeedbackGenerator(style: .medium).impactOccurred()
            #endif
        }
    }
    
    public var body: some View {
        let skin = settingsService.settings.uiSkin
        let isLcars = skin.isLcars
        let p = LCARSPalette.forSkin(skin)
        let activeTint = isLcars ? (habitType == .water ? p.primary : p.alert) : (habitType == .water ? ThemeColors.accentCyan : Color(hex: "#FF4D4D"))

        VStack(alignment: .leading, spacing: 12) {
            HStack {
                Text(habitType == .water ? "QUICK INTAKE" : "QUICK LOG")
                    .font(isLcars ? .lcars(size: 12.5, weight: .bold) : .system(size: 11, weight: .bold))
                    .foregroundColor(isLcars ? activeTint : ThemeColors.fgMutedDark)
                Spacer()
                
                // Multiplier Selector Pill Bar: 1x, 2x, 3x, 5x
                HStack(spacing: 4) {
                    ForEach([1, 2, 3, 5], id: \.self) { mult in
                        let selected = selectedMultiplier == mult
                        Button {
                            if isLcars { LCARSSoundEngine.shared.play(.tap) }
                            triggerHaptic()
                            withAnimation(.spring(response: 0.25, dampingFraction: 0.7)) {
                                selectedMultiplier = mult
                            }
                        } label: {
                            Text("\(mult)x")
                                .font(isLcars ? .lcarsNumeric(size: 11, weight: .bold) : .system(size: 11, weight: .bold, design: .rounded))
                                .foregroundColor(isLcars ? (selected ? p.textOnPill : p.textPrimary) : (selected ? .white : ThemeColors.fgMutedDark))
                                .padding(.horizontal, 8)
                                .padding(.vertical, 4)
                                .background(
                                    isLcars
                                        ? AnyShape(RoundedRectangle(cornerRadius: 4, style: .continuous)).fill(selected ? activeTint : p.surfaceElevated)
                                        : AnyShape(Capsule()).fill(selected ? activeTint.opacity(0.35) : Color.white.opacity(0.06))
                                )
                                .overlay {
                                    if !isLcars && selected {
                                        Capsule().strokeBorder(activeTint, lineWidth: 1)
                                    }
                                }
                        }
                        .buttonStyle(.plain)
                    }
                }
                
                if habitType == .water {
                    Button {
                        if isLcars { LCARSSoundEngine.shared.play(.tap) }
                        showingCustomWaterSheet = true
                    } label: {
                        HStack(spacing: 4) {
                            Image(systemName: "plus.circle.fill")
                                .font(.system(size: 11))
                            Text(isLcars ? "CUSTOM" : "Custom")
                                .font(isLcars ? .lcars(size: 11, weight: .bold) : .system(size: 11, weight: .semibold))
                        }
                        .foregroundColor(isLcars ? p.textOnPill : ThemeColors.accentCyan)
                        .padding(.horizontal, isLcars ? 8 : 0)
                        .padding(.vertical, isLcars ? 4 : 0)
                        .background {
                            if isLcars {
                                UnevenRoundedRectangle(topLeadingRadius: 4, bottomLeadingRadius: 4, bottomTrailingRadius: 12, topTrailingRadius: 12, style: .continuous).fill(p.secondary)
                            }
                        }
                    }
                    .buttonStyle(.plain)
                    .padding(.leading, 4)
                }
            }
            .padding(.horizontal, 4)
            
            if habitType == .water {
                // Water Presets 2x3 Grid
                LazyVGrid(columns: [GridItem(.flexible(), spacing: 10), GridItem(.flexible(), spacing: 10), GridItem(.flexible(), spacing: 10)], spacing: 10) {
                    ForEach(Array(WaterPreset.defaults.enumerated()), id: \.element.id) { idx, preset in
                        let railColor = isLcars ? p.pillColor(forIndex: idx) : Color(hex: preset.colorHex)
                        Button {
                            if isLcars { LCARSSoundEngine.shared.play(.confirm) }
                            triggerHaptic()
                            onLogWater(preset, selectedMultiplier)
                        } label: {
                            VStack(spacing: 6) {
                                Image(systemName: preset.iconName)
                                    .font(.system(size: 18, weight: .semibold))
                                    .foregroundColor(railColor)
                                
                                Text(isLcars ? preset.name.uppercased() : preset.name)
                                    .font(isLcars ? .lcars(size: 11.5, weight: .bold) : .system(size: 12, weight: .semibold))
                                    .foregroundColor(isLcars ? p.textPrimary : .white)
                                    .lineLimit(1)
                                
                                Text("+\(Int(preset.amountMl * Double(selectedMultiplier))) ml")
                                    .font(isLcars ? .lcarsNumeric(size: 11, weight: .bold) : .system(size: 11, weight: .bold, design: .rounded))
                                    .foregroundColor(isLcars ? railColor : ThemeColors.accentCyan)
                            }
                            .frame(maxWidth: .infinity)
                            .padding(.vertical, 12)
                            .padding(.leading, isLcars ? 3 : 0)
                            .background {
                                if isLcars {
                                    RoundedRectangle(cornerRadius: 10, style: .continuous)
                                        .fill(p.surfaceElevated)
                                        .overlay(alignment: .leading) {
                                            RoundedRectangle(cornerRadius: 10, style: .continuous).fill(railColor).frame(width: 4)
                                        }
                                } else {
                                    RoundedRectangle(cornerRadius: 14, style: .continuous)
                                        .fill(Color.white.opacity(0.06))
                                        .overlay(RoundedRectangle(cornerRadius: 14, style: .continuous).strokeBorder(Color.white.opacity(0.12), lineWidth: 1))
                                }
                            }
                        }
                        .buttonStyle(.plain)
                    }
                }
            } else {
                // Smokes Presets 2x2 Grid + Emergency Craving Button
                VStack(spacing: 10) {
                    LazyVGrid(columns: [GridItem(.flexible(), spacing: 10), GridItem(.flexible(), spacing: 10)], spacing: 10) {
                        ForEach(SmokePreset.defaults) { preset in
                            let railColor = isLcars ? p.alert : Color(hex: preset.colorHex)
                            Button {
                                if isLcars { LCARSSoundEngine.shared.play(.alert) }
                                triggerHaptic()
                                onLogSmoke(preset, selectedMultiplier)
                            } label: {
                                HStack(spacing: 10) {
                                    Image(systemName: preset.iconName)
                                        .font(.system(size: 16, weight: .semibold))
                                        .foregroundColor(railColor)
                                    
                                    VStack(alignment: .leading, spacing: 2) {
                                        Text(isLcars ? preset.name.uppercased() : preset.name)
                                            .font(isLcars ? .lcars(size: 12, weight: .bold) : .system(size: 12, weight: .semibold))
                                            .foregroundColor(isLcars ? p.textPrimary : .white)
                                        Text(selectedMultiplier > 1 ? "+\(selectedMultiplier) Logs" : "+1 Log")
                                            .font(isLcars ? .lcarsNumeric(size: 10, weight: .medium) : .system(size: 10, weight: .medium))
                                            .foregroundColor(isLcars ? p.textMuted : ThemeColors.fgMutedDark)
                                    }
                                    Spacer()
                                }
                                .padding(.horizontal, 12)
                                .padding(.vertical, 12)
                                .padding(.leading, isLcars ? 3 : 0)
                                .background {
                                    if isLcars {
                                        RoundedRectangle(cornerRadius: 10, style: .continuous)
                                            .fill(p.surfaceElevated)
                                            .overlay(alignment: .leading) {
                                                RoundedRectangle(cornerRadius: 10, style: .continuous).fill(railColor).frame(width: 4)
                                            }
                                    } else {
                                        RoundedRectangle(cornerRadius: 14, style: .continuous)
                                            .fill(Color.white.opacity(0.06))
                                            .overlay(RoundedRectangle(cornerRadius: 14, style: .continuous).strokeBorder(Color.white.opacity(0.12), lineWidth: 1))
                                    }
                                }
                            }
                            .buttonStyle(.plain)
                        }
                    }
                    
                    // Craving Emergency 4D Button
                    Button {
                        if isLcars { LCARSSoundEngine.shared.play(.scan) }
                        triggerHaptic()
                        onOpenCravingEmergency()
                    } label: {
                        HStack(spacing: 10) {
                            Image(systemName: "shield.lefthalf.filled.badge.checkmark")
                                .font(.system(size: 16, weight: .bold))
                                .foregroundColor(isLcars ? p.textOnPill : Color(hex: "#00FFB2"))
                            
                            VStack(alignment: .leading, spacing: 2) {
                                Text(isLcars ? "CRAVING EMERGENCY PROTOCOL (4D)" : "Craving Emergency Protocol (4D)")
                                    .font(isLcars ? .lcars(size: 13.5, weight: .bold) : .system(size: 13, weight: .bold, design: .rounded))
                                    .foregroundColor(isLcars ? p.textOnPill : .white)
                                Text("Delay • Deep Breathe • Drink Water • Distract")
                                    .font(.system(size: 10, weight: isLcars ? .semibold : .medium))
                                    .foregroundColor(isLcars ? p.textOnPill.opacity(0.8) : Color.white.opacity(0.7))
                            }
                            Spacer()
                            Image(systemName: "timer")
                                .font(.system(size: 14, weight: .semibold))
                                .foregroundColor(isLcars ? p.textOnPill : Color(hex: "#00FFB2"))
                        }
                        .padding(.horizontal, 14)
                        .padding(.vertical, 12)
                        .background {
                            if isLcars {
                                UnevenRoundedRectangle(topLeadingRadius: 16, bottomLeadingRadius: 16, bottomTrailingRadius: 4, topTrailingRadius: 4, style: .continuous)
                                    .fill(p.alert)
                            } else {
                                RoundedRectangle(cornerRadius: 14, style: .continuous)
                                    .fill(LinearGradient(colors: [Color(hex: "#00FFB2").opacity(0.2), ThemeColors.accentBlue.opacity(0.25)], startPoint: .leading, endPoint: .trailing))
                                    .overlay(RoundedRectangle(cornerRadius: 14, style: .continuous).strokeBorder(Color(hex: "#00FFB2").opacity(0.4), lineWidth: 1))
                            }
                        }
                    }
                    .buttonStyle(.plain)
                }
            }
        }
        .sheet(isPresented: $showingCustomWaterSheet) {
            NavigationStack {
                LiquidGlassBackground {
                    VStack(spacing: 20) {
                        Text("Log Custom Hydration")
                            .font(.system(size: 18, weight: .bold, design: .rounded))
                            .foregroundColor(.white)
                            .padding(.top, 20)
                        
                        GlassCard(cornerRadius: 16, padding: 16) {
                            VStack(spacing: 14) {
                                TextField("Amount in ml (e.g. 400)", text: $customAmountText)
                                    .keyboardType(.numberPad)
                                    .font(.system(size: 16, weight: .medium))
                                    .foregroundColor(.white)
                                    .padding(12)
                                    .background(Color.white.opacity(0.08))
                                    .clipShape(RoundedRectangle(cornerRadius: 10))
                                
                                TextField("Beverage (e.g. Sparkling Water, Juice)", text: $customDrinkName)
                                    .font(.system(size: 16, weight: .medium))
                                    .foregroundColor(.white)
                                    .padding(12)
                                    .background(Color.white.opacity(0.08))
                                    .clipShape(RoundedRectangle(cornerRadius: 10))
                            }
                        }
                        .padding(.horizontal, 20)
                        
                        Button {
                            if let amount = Double(customAmountText), amount > 0 {
                                triggerHaptic()
                                onLogCustomWater(amount, customDrinkName.isEmpty ? "Water" : customDrinkName)
                                showingCustomWaterSheet = false
                                customAmountText = ""
                            }
                        } label: {
                            Text("Confirm Intake")
                                .font(.system(size: 15, weight: .bold))
                                .foregroundColor(.white)
                                .frame(maxWidth: .infinity)
                                .padding(.vertical, 14)
                                .background(ThemeColors.accentCyan)
                                .clipShape(RoundedRectangle(cornerRadius: 14))
                        }
                        .padding(.horizontal, 20)
                        
                        Spacer()
                    }
                }
                .toolbar {
                    ToolbarItem(placement: .cancellationAction) {
                        Button("Cancel") {
                            showingCustomWaterSheet = false
                        }
                        .foregroundColor(.white.opacity(0.8))
                    }
                }
            }
            .presentationDetents([.fraction(0.45)])
        }
    }
}
