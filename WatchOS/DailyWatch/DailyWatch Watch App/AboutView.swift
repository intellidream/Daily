import SwiftUI
import WatchKit
struct AboutView: View {
    @StateObject private var sessionManager = WatchSessionManager.shared
    @ObservedObject private var theme = WatchThemeManager.shared
    @State private var showUnpairConfirmation: Bool = false
    @State private var lastHealthSyncTime: Double = UserDefaults.standard.double(forKey: "last_health_sync_time")
    @State private var lastHealthSyncStatus: String = UserDefaults.standard.string(forKey: "last_health_sync_status") ?? ""
    
    private var activeLogoName: String {
        switch theme.skin {
        case .lcarsClassic: return "OrbitLogoLcarsClassic"
        case .lcarsPicard: return "OrbitLogoLcarsPicard"
        case .orbit: return "OrbitLogo"
        }
    }

    private var healthSyncStatusText: (text: String, color: Color) {
        if lastHealthSyncStatus == "no_new_data" {
            return ("No New Data", .yellow)
        }
        guard lastHealthSyncTime > 0 else {
            return ("Not Synced", .red)
        }
        
        let date = Date(timeIntervalSince1970: lastHealthSyncTime)
        let formatter = DateFormatter()
        formatter.dateFormat = "d MMM, HH:mm:ss"
        return ("Synced at \(formatter.string(from: date))", .yellow)
    }
    
    var body: some View {
        ScrollView {
            VStack(spacing: 8) {
                // Dynamic Skin-Aware Orbit / LCARS Logo
                Image(activeLogoName)
                    .resizable()
                    .aspectRatio(contentMode: .fit)
                    .frame(width: 46, height: 46)
                    .cornerRadius(11)
                    .shadow(color: (theme.isLCARS ? theme.palette.primary : .cyan).opacity(0.35), radius: theme.isLCARS ? 0 : 5)
                    .padding(.top, 4)
                
                VStack(spacing: 2) {
                    Text("DayOne Orbit")
                        .font(.system(size: 15, weight: .bold))
                        .foregroundColor(.primary)
                    Text("v1.0")
                        .font(.system(size: 12))
                        .foregroundColor(.secondary)
                }
                
                Divider()
                    .padding(.horizontal, 10)
                    .padding(.vertical, 2)
                
                VStack(spacing: 5) {
                    HStack {
                        Text("Status:")
                            .font(.system(size: 11))
                            .foregroundColor(.secondary)
                        Spacer()
                        Text("Connected")
                            .font(.system(size: 11, weight: .medium))
                            .foregroundColor(.green)
                    }
                    
                    HStack {
                        Text("Health:")
                            .font(.system(size: 11))
                            .foregroundColor(.secondary)
                        Spacer()
                        let status = healthSyncStatusText
                        Text(status.text)
                            .font(.system(size: 10, weight: .medium))
                            .foregroundColor(status.color)
                            .lineLimit(1)
                            .minimumScaleFactor(0.8)
                    }
                }
                .padding(.horizontal, 10)
                
                Divider()
                    .padding(.horizontal, 10)
                    .padding(.vertical, 2)

                // Interface Skin Selector (strictly local App Group — zero egress)
                VStack(alignment: .leading, spacing: 5) {
                    Text(theme.isLCARS ? "INTERFACE SKIN" : "Interface Skin")
                        .font(theme.isLCARS ? WatchLCARSFontRegistry.condensed(size: 12, weight: .bold) : .system(size: 11, weight: .semibold))
                        .foregroundColor(theme.isLCARS ? theme.palette.primary : .secondary)
                        .padding(.horizontal, 4)

                    HStack(spacing: 4) {
                        ForEach(WatchUISkin.allCases) { option in
                            let selected = (theme.skin == option)
                            let accent: Color = {
                                switch option {
                                case .orbit: return .cyan
                                case .lcarsClassic: return WatchLCARSPalette.classic.primary
                                case .lcarsPicard: return WatchLCARSPalette.picard.primary
                                }
                            }()
                            Button {
                                theme.skin = option
                                theme.playFeedback(option.isLCARS ? .start : .click, force: true)
                            } label: {
                                Text(option.shortName)
                                    .font(option.isLCARS ? WatchLCARSFontRegistry.condensed(size: 12, weight: .bold) : .system(size: 10, weight: .semibold))
                                    .lineLimit(1)
                                    .fixedSize(horizontal: true, vertical: false)
                                    .foregroundColor(selected ? .black : accent)
                                    .frame(maxWidth: .infinity, minHeight: 34)
                                    .background(selected ? accent : accent.opacity(0.16))
                                    .clipShape(Capsule())
                            }
                            .buttonStyle(.plain)
                        }
                    }

                    if theme.isLCARS {
                        Toggle(isOn: $theme.soundEnabled) {
                            Text("LCARS Chirp")
                                .font(WatchLCARSFontRegistry.condensed(size: 12, weight: .semibold))
                                .foregroundColor(theme.palette.secondary)
                        }
                        .tint(theme.palette.primary)
                        .padding(.horizontal, 4)

                        Button {
                            theme.playFeedback(.start, force: true)
                        } label: {
                            Text("Test Chirp")
                                .font(WatchLCARSFontRegistry.condensed(size: 11, weight: .bold))
                                .foregroundColor(.black)
                                .frame(maxWidth: .infinity, minHeight: 28)
                                .background(theme.palette.secondary, in: Capsule())
                        }
                        .buttonStyle(.plain)
                        .padding(.horizontal, 4)
                    }
                }
                .padding(.horizontal, 6)
                .padding(.vertical, 4)
                .watchLcarsCard(accent: theme.palette.accent)

                Divider()
                    .padding(.horizontal, 10)
                    .padding(.vertical, 2)
                
                // Unpair Button
                Button(role: .destructive, action: {
                    theme.playFeedback(.notification)
                    showUnpairConfirmation = true
                }) {
                    HStack {
                        Image(systemName: "link.badge.minus")
                            .font(.system(size: 13))
                        Text("Unpair Watch")
                            .font(.system(size: 13, weight: .semibold))
                    }
                    .foregroundColor(.red)
                    .frame(maxWidth: .infinity, minHeight: 34)
                    .background(Color.red.opacity(0.15))
                    .cornerRadius(8)
                }
                .buttonStyle(.plain)
                .padding(.horizontal, 10)
                .padding(.top, 2)
            }
            .padding(.horizontal, 6)
            .padding(.bottom, 12)
        }
        .onAppear {
            lastHealthSyncTime = UserDefaults.standard.double(forKey: "last_health_sync_time")
            lastHealthSyncStatus = UserDefaults.standard.string(forKey: "last_health_sync_status") ?? ""
        }
        .confirmationDialog(
            "Are you sure you want to unpair this Apple Watch? You will need to pair it again with a PIN.",
            isPresented: $showUnpairConfirmation,
            titleVisibility: .visible
        ) {
            Button("Unpair", role: .destructive) {
                WKInterfaceDevice.current().play(.notification)
                sessionManager.logout()
            }
            Button("Cancel", role: .cancel) {}
        }
    }
}
