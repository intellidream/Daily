import SwiftUI
import WatchKit
import Supabase

struct ContentView: View {
    @StateObject private var sessionManager = WatchSessionManager.shared
    @ObservedObject private var theme = WatchThemeManager.shared
    @Environment(\.scenePhase) private var scenePhase
    @State private var selectedTab: Int = UserDefaults.standard.object(forKey: "initialWatchTab") as? Int ?? 0
    
    var body: some View {
        Group {
            if sessionManager.isCheckingSession {
                VStack(spacing: 12) {
                    ProgressView()
                    Text("Connecting to Orbit...")
                        .font(.system(size: 13, weight: .medium))
                        .foregroundColor(.secondary)
                }
            } else if sessionManager.isAuthenticated {
                // Horizontal Core Pager
                TabView(selection: $selectedTab) {
                    WatchDashboardView(
                        onNavigate: { dest in
                            selectedTab = dest
                        },
                        onOpenConstellationTarget: { device in
                            WatchConstellationStore.shared.pendingAutoOpenDevice = device
                            selectedTab = 6
                        }
                    )
                    .tag(0)

                    BubblesView()
                        .tag(1)
                    
                    SmokesView()
                        .tag(2)
                    
                    WatchTagdosView()
                        .tag(3)
                    
                    WatchPulseView()
                        .tag(4)

                    WatchOrbitHubView()
                        .tag(5)

                    WatchConstellationView(isActive: selectedTab == 6)
                        .tag(6)

                    WatchPositronView()
                        .tag(7)

                    WatchPoesisView()
                        .tag(8)
                    
                    AboutView()
                        .tag(9)
                }
                .tabViewStyle(.page(indexDisplayMode: .automatic))
                .background(theme.isLCARS ? Color.black : Color.clear)
                .onChange(of: WatchConstellationStore.shared.pendingNavigateTab) { _, tab in
                    if let tab {
                        selectedTab = tab
                        WatchConstellationStore.shared.pendingNavigateTab = nil
                    }
                }
                .onAppear {
                    WatchConstellationStore.shared.onAppActive(isConstellationTab: selectedTab == 6)
                }
                .onChange(of: selectedTab) { _, newTab in
                    theme.playFeedback(newTab == 0 ? .directionDown : .directionUp)
                    WatchConstellationStore.shared.onAppActive(isConstellationTab: newTab == 6)
                    if newTab == 3 {
                        Task {
                            await WatchTagdosStore.shared.fetchTagdosData()
                        }
                    } else if newTab == 4 {
                        Task {
                            await WatchPulseStore.shared.fetchPulseData()
                        }
                    } else if newTab == 5 {
                        Task {
                            await WatchSmartLedgerStore.shared.fetchLedgerData()
                        }
                    } else if newTab == 7 {
                        Task {
                            await WatchPositronStore.shared.fetchSnapshot()
                        }
                    } else if newTab == 8 {
                        Task {
                            await WatchPoesisStore.shared.fetchPoesisList()
                        }
                    }
                }
                .onChange(of: scenePhase) { _, newPhase in
                    if newPhase != .active {
                        WatchConstellationStore.shared.onViewDisappear()
                    } else {
                        WatchConstellationStore.shared.onAppActive(isConstellationTab: selectedTab == 6)
                        if selectedTab == 3 {
                            Task { await WatchTagdosStore.shared.fetchTagdosData() }
                        } else if selectedTab == 4 {
                            Task { await WatchPulseStore.shared.fetchPulseData() }
                        } else if selectedTab == 5 {
                            Task { await WatchSmartLedgerStore.shared.fetchLedgerData() }
                        } else if selectedTab == 7 {
                            Task { await WatchPositronStore.shared.fetchSnapshot() }
                        } else if selectedTab == 8 {
                            Task { await WatchPoesisStore.shared.fetchPoesisList() }
                        }
                    }
                }
            } else {
                // Watch-Driven PIN Pairing Screen (Zepp OS Parity)
                ScrollView {
                    VStack(spacing: 8) {
                        Text("DayOne Orbit")
                            .font(.system(size: 16, weight: .bold))
                            .foregroundColor(.cyan)
                        
                        Text("Pairing PIN")
                            .font(.system(size: 12, weight: .semibold))
                            .foregroundColor(.secondary)
                        
                        if !sessionManager.pairingPin.isEmpty {
                            Text(sessionManager.pairingPin)
                                .font(.system(size: 32, weight: .bold, design: .monospaced))
                                .foregroundColor(.green)
                                .tracking(3)
                                .padding(.vertical, 4)
                        } else {
                            ProgressView()
                                .padding(.vertical, 8)
                        }
                        
                        Text("Enter this PIN in DayOne to link.")
                            .font(.system(size: 11))
                            .foregroundColor(.secondary)
                            .multilineTextAlignment(.center)
                            .padding(.horizontal, 4)
                        
                        HStack(spacing: 5) {
                            ProgressView()
                                .scaleEffect(0.7)
                            Text(sessionManager.pairingStatus)
                                .font(.system(size: 10))
                                .foregroundColor(.gray)
                        }
                        .padding(.top, 4)
                        
                        if !sessionManager.errorMessage.isEmpty {
                            Text(sessionManager.errorMessage)
                                .font(.system(size: 10))
                                .foregroundColor(.red)
                                .multilineTextAlignment(.center)
                        }
                        
                        Button(action: {
                            WKInterfaceDevice.current().play(.click)
                            sessionManager.startWatchPinPairing()
                        }) {
                            Text("New PIN")
                                .font(.system(size: 11, weight: .medium))
                                .foregroundColor(.cyan)
                                .frame(maxWidth: .infinity, minHeight: 28)
                                .background(Color.white.opacity(0.1))
                                .cornerRadius(6)
                        }
                        .buttonStyle(.plain)
                        .padding(.top, 6)
                        .padding(.horizontal, 16)
                    }
                    .padding(.horizontal, 8)
                    .padding(.vertical, 4)
                }
            }
        }
    }
}
