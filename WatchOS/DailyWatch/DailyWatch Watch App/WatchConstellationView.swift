import SwiftUI
import WatchKit

struct WatchConstellationView: View {
    var isActive: Bool = true
    @ObservedObject private var store = WatchConstellationStore.shared
    @State private var selectedTarget: WatchOrbitDevice? = nil
    @State private var quickDropText: String = ""
    @State private var crownVolume: Double = 50
    @State private var crownVolumeMode: Bool = false
    @State private var crownDebounceTask: Task<Void, Never>? = nil

    var body: some View {
        NavigationStack {
            List {
                Section {
                    HStack(spacing: 6) {
                        Button {
                            Task { await store.broadcastLoreenVeilAll(enabled: !store.globalLoreenVeilOn) }
                        } label: {
                            HStack(spacing: 4) {
                                Image(systemName: store.globalLoreenVeilOn ? "eye.slash.fill" : "eye.fill")
                                Text(store.globalLoreenVeilOn ? "Unveil" : "Veil All")
                                    .lineLimit(1)
                                    .fixedSize(horizontal: true, vertical: false)
                            }
                            .font(.system(size: 11.5, weight: .semibold))
                            .foregroundColor(.cyan)
                        }
                        .buttonStyle(.bordered)

                        Button {
                            store.refreshNow()
                        } label: {
                            Image(systemName: "arrow.clockwise")
                                .font(.system(size: 12, weight: .bold))
                                .foregroundColor(.white)
                        }
                        .buttonStyle(.bordered)
                    }

                    if let status = store.statusBanner {
                        Text(status)
                            .font(.system(size: 10.5, weight: .medium))
                            .foregroundColor(.cyan)
                            .lineLimit(2)
                    }
                } header: {
                    HStack(spacing: 4) {
                        Circle()
                            .fill(store.isConnected ? Color.green : Color.orange)
                            .frame(width: 6, height: 6)
                        Text("CONSTELLATION")
                    }
                }

                Section("FLEET") {
                    if store.devices.isEmpty {
                        Text(store.isConnected || store.statusBanner == nil ? "Connecting to Mesh..." : "Tap ↻ to connect")
                            .font(.system(size: 11.5))
                            .foregroundColor(.secondary)
                    } else {
                        ForEach(store.devices) { device in
                            Button {
                                guard !device.isLocal else { return }
                                selectedTarget = device
                            } label: {
                                HStack(spacing: 8) {
                                    Image(systemName: device.sfSymbol)
                                        .font(.system(size: 14))
                                        .foregroundColor(device.isOnline ? .cyan : .gray)
                                    VStack(alignment: .leading, spacing: 2) {
                                        Text(device.isLocal ? "\(device.displayName) (This)" : device.displayName)
                                            .font(.system(size: 12.5, weight: .semibold))
                                            .lineLimit(1)
                                        Text(device.isOnline ? "\(device.state.capitalized)\(device.activeModule.map { " · \($0.capitalized)" } ?? "")" : "Offline")
                                            .font(.system(size: 10.5))
                                            .foregroundColor(device.isOnline ? .green : .gray)
                                            .lineLimit(2)
                                    }
                                    Spacer()
                                    if let bat = device.batteryPct {
                                        Text("\(bat)%")
                                            .font(.system(size: 11, weight: .bold, design: .rounded))
                                            .foregroundColor(bat <= 15 ? .red : .secondary)
                                    }
                                }
                            }
                        }
                    }
                }
            }
            .navigationTitle("Mesh")
            .onAppear {
                if isActive {
                    store.onViewAppear()
                }
            }
            .onDisappear {
                store.onViewDisappear()
            }
            .sheet(item: $selectedTarget) { target in
                ScrollView {
                    VStack(spacing: 8) {
                        Text(target.displayName)
                            .font(.system(size: 14, weight: .bold))
                            .foregroundColor(.cyan)
                            .lineLimit(1)

                        if let status = store.statusBanner {
                            Text(status)
                                .font(.system(size: 10, weight: .medium))
                                .foregroundColor(.cyan)
                                .lineLimit(2)
                        }

                        Button {
                            Task { await store.sendFindPing(targetKey: target.deviceKey) }
                        } label: {
                            Label("Ring Device", systemImage: "bell.and.waves.left.and.right.fill")
                                .font(.system(size: 12, weight: .bold))
                                .foregroundColor(.orange)
                                .lineLimit(1)
                                .minimumScaleFactor(0.85)
                        }
                        .buttonStyle(.borderedProminent)
                        .tint(.orange.opacity(0.22))

                        Button {
                            Task { await store.toggleLoreenVeilOnDevice(target.deviceKey, enabled: !target.loreenVeil) }
                        } label: {
                            Label(target.loreenVeil ? "Lift Veil" : "Enable Veil", systemImage: target.loreenVeil ? "eye.fill" : "eye.slash")
                                .font(.system(size: 12, weight: .semibold))
                                .lineLimit(1)
                                .minimumScaleFactor(0.85)
                        }

                        LazyVGrid(columns: [GridItem(.flexible(), spacing: 6), GridItem(.flexible(), spacing: 6)], spacing: 6) {
                            directorBtn("Prism", icon: "safari.fill", module: "prism", target: target)
                            directorBtn("Cosmos", icon: "moon.stars.fill", module: "cosmos", target: target)
                            directorBtn("TagDoS", icon: "checklist", module: "tagdos", target: target)
                            directorBtn("Health", icon: "heart.fill", module: "health", target: target)
                        }

                        TextField("Voice / Scribble Drop", text: $quickDropText)
                            .font(.system(size: 12))
                            .onSubmit {
                                let txt = quickDropText
                                quickDropText = ""
                                Task { await store.sendQuickDrop(text: txt, targetKey: target.deviceKey) }
                            }

                        Divider()

                        VStack(spacing: 6) {
                            Button {
                                crownVolumeMode.toggle()
                                WKInterfaceDevice.current().play(.click)
                            } label: {
                                HStack(spacing: 4) {
                                    Image(systemName: crownVolumeMode ? "digitalcrown.arrow.clockwise.fill" : "speaker.wave.2.fill")
                                    Text(crownVolumeMode ? "Crown Vol · \(Int(crownVolume))% (Active)" : "Crown Vol · \(Int(crownVolume))%")
                                }
                                .font(.system(size: 10.5, weight: .bold))
                                .foregroundColor(crownVolumeMode ? .black : .cyan)
                                .lineLimit(1)
                                .minimumScaleFactor(0.75)
                                .frame(maxWidth: .infinity)
                                .padding(.vertical, 5)
                                .padding(.horizontal, 8)
                                .background(crownVolumeMode ? Color.cyan : Color.cyan.opacity(0.16), in: Capsule())
                            }
                            .buttonStyle(.plain)
                            .focusable(crownVolumeMode)
                            .digitalCrownRotation(
                                $crownVolume,
                                from: 0,
                                through: 100,
                                by: 5,
                                sensitivity: .medium,
                                isContinuous: false,
                                isHapticFeedbackEnabled: true
                            )
                            .onChange(of: crownVolume) { _, newVal in
                                guard crownVolumeMode else { return }
                                crownDebounceTask?.cancel()
                                let targetKey = target.deviceKey
                                let level = Int(newVal.rounded())
                                crownDebounceTask = Task {
                                    try? await Task.sleep(nanoseconds: 220_000_000)
                                    guard !Task.isCancelled else { return }
                                    await store.sendVolume(level: level, targetKey: targetKey)
                                }
                            }

                            HStack(spacing: 5) {
                                Button {
                                    crownVolume = max(0, crownVolume - 10)
                                    Task { await store.sendVolume(delta: -10, targetKey: target.deviceKey) }
                                } label: {
                                    Text("Vol -")
                                        .lineLimit(1)
                                        .minimumScaleFactor(0.8)
                                }
                                Button {
                                    Task { await store.sendVolume(muted: "toggle", targetKey: target.deviceKey) }
                                } label: {
                                    Text("Mute")
                                        .lineLimit(1)
                                        .minimumScaleFactor(0.8)
                                }
                                Button {
                                    crownVolume = min(100, crownVolume + 10)
                                    Task { await store.sendVolume(delta: 10, targetKey: target.deviceKey) }
                                } label: {
                                    Text("Vol +")
                                        .lineLimit(1)
                                        .minimumScaleFactor(0.8)
                                }
                            }
                            .buttonStyle(.bordered)
                            .font(.system(size: 10.5, weight: .semibold))
                        }

                        HStack(spacing: 5) {
                            Button { Task { await store.sendMedia(op: "previous", targetKey: target.deviceKey) } } label: {
                                Image(systemName: "backward.fill")
                            }
                            Button { Task { await store.sendMedia(op: "play_pause", targetKey: target.deviceKey) } } label: {
                                Image(systemName: "playpause.fill")
                            }
                            Button { Task { await store.sendMedia(op: "next", targetKey: target.deviceKey) } } label: {
                                Image(systemName: "forward.fill")
                            }
                        }
                        .buttonStyle(.bordered)
                        .font(.system(size: 12))

                        HStack(spacing: 6) {
                            Button {
                                Task { await store.sendSlide(direction: "prev", targetKey: target.deviceKey) }
                            } label: {
                                Label("Prev", systemImage: "chevron.left")
                                    .font(.system(size: 10.5, weight: .semibold))
                                    .lineLimit(1)
                                    .minimumScaleFactor(0.8)
                                    .frame(maxWidth: .infinity)
                            }
                            Button {
                                Task { await store.sendSlide(direction: "next", targetKey: target.deviceKey) }
                            } label: {
                                HStack(spacing: 3) {
                                    Text("Next")
                                    Image(systemName: "chevron.right")
                                }
                                .font(.system(size: 10.5, weight: .semibold))
                                .lineLimit(1)
                                .minimumScaleFactor(0.8)
                                .frame(maxWidth: .infinity)
                            }
                        }
                        .buttonStyle(.bordered)

                        if target.platform == "windows" || target.capabilities.canLock {
                            Button {
                                Task { await store.sendLockDevice(targetKey: target.deviceKey) }
                            } label: {
                                Label("Lock PC", systemImage: "lock.fill")
                                    .font(.system(size: 11.5, weight: .bold))
                                    .foregroundColor(.red)
                                    .lineLimit(1)
                                    .minimumScaleFactor(0.85)
                            }
                            .buttonStyle(.bordered)
                            .tint(.red.opacity(0.22))
                        }
                    }
                    .padding(.horizontal, 4)
                }
                .onDisappear {
                    crownVolumeMode = false
                    crownDebounceTask?.cancel()
                }
            }
        }
    }

    private func directorBtn(_ title: String, icon: String, module: String, target: WatchOrbitDevice) -> some View {
        Button {
            Task { await store.sendScreenDirector(module: module, targetKey: target.deviceKey) }
        } label: {
            Label(title, systemImage: icon)
                .font(.system(size: 10.5, weight: .semibold))
                .foregroundColor(.white)
                .lineLimit(1)
                .minimumScaleFactor(0.75)
                .frame(maxWidth: .infinity)
                .padding(.vertical, 7)
                .padding(.horizontal, 4)
                .background(Color.white.opacity(0.12), in: Capsule())
        }
        .buttonStyle(.plain)
    }
}
