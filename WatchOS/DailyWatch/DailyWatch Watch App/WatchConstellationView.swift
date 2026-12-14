import SwiftUI
import WatchKit

struct WatchConstellationView: View {
    var isActive: Bool = true
    @ObservedObject private var store = WatchConstellationStore.shared
    @State private var selectedTarget: WatchOrbitDevice? = nil
    @State private var quickDropText: String = ""
    @State private var crownVolume: Double = 50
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

                        Button {
                            Task { await store.sendFindPing(targetKey: target.deviceKey) }
                        } label: {
                            Label("Ring Device", systemImage: "bell.and.waves.left.and.right.fill")
                                .font(.system(size: 12, weight: .bold))
                                .foregroundColor(.orange)
                                .lineLimit(1)
                                .fixedSize(horizontal: true, vertical: false)
                        }
                        .buttonStyle(.borderedProminent)
                        .tint(.orange.opacity(0.22))

                        Button {
                            Task { await store.toggleLoreenVeilOnDevice(target.deviceKey, enabled: !target.loreenVeil) }
                        } label: {
                            Label(target.loreenVeil ? "Lift Veil" : "Enable Veil", systemImage: target.loreenVeil ? "eye.fill" : "eye.slash")
                                .font(.system(size: 12, weight: .semibold))
                                .lineLimit(1)
                                .fixedSize(horizontal: true, vertical: false)
                        }

                        HStack(spacing: 6) {
                            directorBtn("Prism", module: "prism", target: target)
                            directorBtn("Cosmos", module: "cosmos", target: target)
                        }
                        HStack(spacing: 6) {
                            directorBtn("TagDoS", module: "tagdos", target: target)
                            directorBtn("Health", module: "health", target: target)
                        }

                        TextField("Voice / Scribble Drop", text: $quickDropText)
                            .font(.system(size: 12))
                            .onSubmit {
                                let txt = quickDropText
                                quickDropText = ""
                                Task { await store.sendQuickDrop(text: txt, targetKey: target.deviceKey) }
                            }

                        Divider()

                        VStack(spacing: 5) {
                            Text("Crown Volume · \(Int(crownVolume))%")
                                .font(.system(size: 11, weight: .bold))
                                .foregroundColor(.cyan)
                                .lineLimit(1)
                            HStack(spacing: 5) {
                                Button("Vol -") {
                                    crownVolume = max(0, crownVolume - 10)
                                    Task { await store.sendVolume(delta: -10, targetKey: target.deviceKey) }
                                }
                                .buttonStyle(.bordered)
                                Button("Mute") {
                                    Task { await store.sendVolume(muted: "toggle", targetKey: target.deviceKey) }
                                }
                                .buttonStyle(.bordered)
                                Button("Vol +") {
                                    crownVolume = min(100, crownVolume + 10)
                                    Task { await store.sendVolume(delta: 10, targetKey: target.deviceKey) }
                                }
                                .buttonStyle(.bordered)
                            }
                            .font(.system(size: 10.5, weight: .semibold))
                            .lineLimit(1)
                        }
                        .focusable(true)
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
                            Button("⏮") { Task { await store.sendMedia(op: "previous", targetKey: target.deviceKey) } }
                            Button("⏯") { Task { await store.sendMedia(op: "play_pause", targetKey: target.deviceKey) } }
                            Button("⏭") { Task { await store.sendMedia(op: "next", targetKey: target.deviceKey) } }
                        }
                        .buttonStyle(.bordered)
                        .font(.system(size: 12))

                        HStack(spacing: 5) {
                            Button("Slide ◀") { Task { await store.sendSlide(direction: "prev", targetKey: target.deviceKey) } }
                                .lineLimit(1)
                                .fixedSize(horizontal: true, vertical: false)
                            Button("Slide ▶") { Task { await store.sendSlide(direction: "next", targetKey: target.deviceKey) } }
                                .lineLimit(1)
                                .fixedSize(horizontal: true, vertical: false)
                        }
                        .buttonStyle(.bordered)
                        .font(.system(size: 10.5, weight: .semibold))

                        if target.platform == "windows" {
                            Button {
                                Task { await store.sendLockDevice(targetKey: target.deviceKey) }
                            } label: {
                                Label("Lock PC", systemImage: "lock.fill")
                                    .font(.system(size: 11.5, weight: .bold))
                                    .foregroundColor(.red)
                                    .lineLimit(1)
                                    .fixedSize(horizontal: true, vertical: false)
                            }
                            .buttonStyle(.bordered)
                            .tint(.red.opacity(0.22))
                        }
                    }
                    .padding(.horizontal, 4)
                }
            }
        }
    }

    private func directorBtn(_ title: String, module: String, target: WatchOrbitDevice) -> some View {
        Button {
            Task { await store.sendScreenDirector(module: module, targetKey: target.deviceKey) }
        } label: {
            Text(title)
                .font(.system(size: 11, weight: .semibold))
                .lineLimit(1)
                .fixedSize(horizontal: true, vertical: false)
        }
        .buttonStyle(.bordered)
    }
}
