import SwiftUI
import WatchKit

struct WatchConstellationView: View {
    var isActive: Bool = true
    @ObservedObject private var store = WatchConstellationStore.shared
    @State private var selectedTarget: WatchOrbitDevice? = nil
    @State private var quickDropText: String = ""
    @State private var showQuickDropField: Bool = false
    @State private var crownVolume: Double = 50
    @State private var crownVolumeMode: Bool = false
    @State private var crownDebounceTask: Task<Void, Never>? = nil
    @FocusState private var isCrownFocused: Bool

    var body: some View {
        ScrollView {
            VStack(spacing: 8) {
                // Header (matches WatchTagdosView / Wear OS ConstellationScreen)
                HStack(spacing: 5) {
                    Circle()
                        .fill(store.isConnected ? Color(hex: "#00E676") : Color(hex: "#FF9F0A"))
                        .frame(width: 6, height: 6)
                    Text("CONSTELLATION")
                        .font(.system(size: 11, weight: .bold))
                        .foregroundColor(Color(hex: "#00E5FF"))
                        .tracking(0.6)
                        .lineLimit(1)
                }
                .frame(maxWidth: .infinity, alignment: .center)
                .padding(.top, 4)

                // Top Action Bar
                HStack(spacing: 6) {
                    Button {
                        Task { await store.broadcastLoreenVeilAll(enabled: !store.globalLoreenVeilOn) }
                    } label: {
                        HStack(spacing: 4) {
                            Image(systemName: store.globalLoreenVeilOn ? "eye.slash.fill" : "eye.fill")
                                .font(.system(size: 12, weight: .semibold))
                            Text(store.globalLoreenVeilOn ? "Unveil" : "Veil All")
                                .font(.system(size: 11, weight: .semibold))
                                .lineLimit(1)
                                .fixedSize(horizontal: true, vertical: false)
                        }
                        .foregroundColor(Color(hex: "#00E5FF"))
                        .padding(.horizontal, 12)
                        .frame(height: 34)
                        .background(Color(hex: "#00E5FF").opacity(0.16), in: Capsule())
                        .overlay(
                            Capsule().stroke(Color(hex: "#00E5FF").opacity(0.28), lineWidth: 1)
                        )
                    }
                    .buttonStyle(.plain)

                    Button {
                        WKInterfaceDevice.current().play(.click)
                        let next = store.activeBreathingPhase == nil
                        Task { await store.sendSyncedBreathing(active: next) }
                    } label: {
                        let breathing = store.activeBreathingPhase != nil
                        Image(systemName: "wind")
                            .font(.system(size: 13, weight: .bold))
                            .foregroundColor(breathing ? .black : Color(hex: "#00E5FF"))
                            .frame(width: 34, height: 34)
                            .background(breathing ? Color(hex: "#00E5FF") : Color(hex: "#1A2234"), in: Circle())
                            .overlay(
                                Circle().stroke(Color(hex: "#00E5FF").opacity(breathing ? 0.8 : 0.25), lineWidth: 1)
                            )
                    }
                    .buttonStyle(.plain)

                    Button {
                        WKInterfaceDevice.current().play(.click)
                        store.refreshNow()
                    } label: {
                        Image(systemName: "arrow.clockwise")
                            .font(.system(size: 13, weight: .bold))
                            .foregroundColor(.white)
                            .frame(width: 34, height: 34)
                            .background(Color(hex: "#1A2234"), in: Circle())
                            .overlay(
                                Circle().stroke(Color.white.opacity(0.08), lineWidth: 1)
                            )
                    }
                    .buttonStyle(.plain)
                }

                if let phase = store.activeBreathingPhase {
                    Button {
                        WKInterfaceDevice.current().play(.click)
                        Task { await store.sendSyncedBreathing(active: false) }
                    } label: {
                        HStack(spacing: 5) {
                            Image(systemName: "wind")
                                .font(.system(size: 11, weight: .semibold))
                            Text("\(phase) · Stop")
                                .font(.system(size: 10.5, weight: .bold))
                                .lineLimit(1)
                                .minimumScaleFactor(0.75)
                        }
                        .foregroundColor(Color(hex: "#00E5FF"))
                        .frame(maxWidth: .infinity)
                        .frame(height: 30)
                        .padding(.horizontal, 10)
                        .background(Color(hex: "#00E5FF").opacity(0.16), in: Capsule())
                        .overlay(
                            Capsule().stroke(Color(hex: "#00E5FF").opacity(0.40), lineWidth: 1)
                        )
                    }
                    .buttonStyle(.plain)
                }

                if let ringSource = store.activeRingSource {
                    Button {
                        WKInterfaceDevice.current().play(.click)
                        store.stopWristRingAlert()
                    } label: {
                        HStack(spacing: 5) {
                            Image(systemName: "bell.slash.fill")
                                .font(.system(size: 12, weight: .semibold))
                            Text("Ringing from \(ringSource) · Stop")
                                .font(.system(size: 10.5, weight: .semibold))
                                .lineLimit(1)
                                .minimumScaleFactor(0.75)
                        }
                        .foregroundColor(Color(hex: "#FF9F0A"))
                        .frame(maxWidth: .infinity)
                        .frame(height: 34)
                        .padding(.horizontal, 10)
                        .background(Color(hex: "#FF9F0A").opacity(0.22), in: Capsule())
                        .overlay(
                            Capsule().stroke(Color(hex: "#FF9F0A").opacity(0.45), lineWidth: 1)
                        )
                    }
                    .buttonStyle(.plain)
                }

                if let status = store.statusBanner {
                    Text(status)
                        .font(.system(size: 10, weight: .medium))
                        .foregroundColor(Color(hex: "#00E5FF"))
                        .multilineTextAlignment(.center)
                        .lineLimit(2)
                        .padding(.horizontal, 6)
                }

                // Fleet Glass Cards
                if store.devices.isEmpty {
                    Text(store.isConnected || store.statusBanner == nil ? "Connecting to Mesh..." : "Tap ↻ to connect")
                        .font(.system(size: 11))
                        .foregroundColor(.white.opacity(0.6))
                        .padding(.vertical, 12)
                } else {
                    VStack(spacing: 6) {
                        ForEach(store.devices) { device in
                            fleetCard(device)
                        }
                    }
                }
            }
            .padding(.horizontal, 4)
            .padding(.bottom, 12)
        }
        .background(Color.black)
        .onAppear {
            if isActive {
                store.onViewAppear()
            }
        }
        .onDisappear {
            store.onViewDisappear()
        }
        .sheet(item: $selectedTarget) { target in
            targetControlSheet(target)
        }
    }

    @ViewBuilder
    private func fleetCard(_ device: WatchOrbitDevice) -> some View {
        let cardContent = HStack(spacing: 8) {
            Image(systemName: device.sfSymbol)
                .font(.system(size: 15, weight: .medium))
                .foregroundColor(device.isOnline ? Color(hex: "#00E5FF") : .gray)
                .frame(width: 20)

            VStack(alignment: .leading, spacing: 2) {
                Text(device.isLocal ? "\(device.displayName) (This)" : device.displayName)
                    .font(.system(size: 12, weight: .semibold))
                    .foregroundColor(.white)
                    .lineLimit(1)
                Text(device.isOnline ? "\(device.state.capitalized)\(device.activeModule.map { " · \($0.capitalized)" } ?? "")" : "Offline")
                    .font(.system(size: 10))
                    .foregroundColor(device.isOnline ? Color(hex: "#00E676") : .gray)
                    .lineLimit(2)
            }

            Spacer(minLength: 4)

            if let bat = device.batteryPct {
                Text("\(bat)%")
                    .font(.system(size: 10.5, weight: .bold, design: .rounded))
                    .foregroundColor(bat <= 15 ? Color(hex: "#FF453A") : .white.opacity(0.75))
                    .lineLimit(1)
            }
        }
        .padding(.horizontal, 10)
        .padding(.vertical, 8)
        .frame(maxWidth: .infinity, alignment: .leading)
        .background(Color(hex: "#141B2B"), in: RoundedRectangle(cornerRadius: 14))
        .overlay(
            RoundedRectangle(cornerRadius: 14)
                .stroke(
                    device.isOnline ? Color(hex: "#00E5FF").opacity(0.28) : Color.white.opacity(0.08),
                    lineWidth: 1
                )
        )

        if device.isLocal {
            cardContent
        } else {
            Button {
                WKInterfaceDevice.current().play(.click)
                selectedTarget = device
            } label: {
                cardContent
            }
            .buttonStyle(.plain)
        }
    }

    @ViewBuilder
    private func targetControlSheet(_ target: WatchOrbitDevice) -> some View {
        let isMuted = store.isMuted(target.deviceKey)
        Group {
            if crownVolumeMode {
                crownVolumeOverlay(target)
            } else {
                ScrollView {
                    VStack(spacing: 6) {
                        Text(target.displayName)
                            .font(.system(size: 13.5, weight: .bold))
                            .foregroundColor(Color(hex: "#00E5FF"))
                            .lineLimit(1)
                            .padding(.top, 2)

                        if let status = store.statusBanner {
                            Text(status)
                                .font(.system(size: 10, weight: .medium))
                                .foregroundColor(Color(hex: "#00E5FF"))
                                .multilineTextAlignment(.center)
                                .lineLimit(2)
                        }

                        pillActionButton(
                            icon: "bell.and.waves.left.and.right.fill",
                            label: "Ring Device",
                            tint: Color(hex: "#FF9F0A"),
                            bgColor: Color(hex: "#FF9F0A").opacity(0.20)
                        ) {
                            Task { await store.sendFindPing(targetKey: target.deviceKey) }
                        }

                        pillActionButton(
                            icon: target.loreenVeil ? "eye.fill" : "eye.slash.fill",
                            label: target.loreenVeil ? "Lift Veil" : "Enable Veil",
                            tint: Color(hex: "#00E5FF"),
                            bgColor: Color(hex: "#00E5FF").opacity(0.16)
                        ) {
                            Task { await store.toggleLoreenVeilOnDevice(target.deviceKey, enabled: !target.loreenVeil) }
                        }

                        LazyVGrid(columns: [GridItem(.flexible(), spacing: 6), GridItem(.flexible(), spacing: 6)], spacing: 6) {
                            pillActionButton(icon: "globe", label: "Prism") {
                                Task { await store.sendScreenDirector(module: "prism", targetKey: target.deviceKey) }
                            }
                            pillActionButton(icon: "moon.stars.fill", label: "Cosmos") {
                                Task { await store.sendScreenDirector(module: "cosmos", targetKey: target.deviceKey) }
                            }
                            pillActionButton(icon: "checklist", label: "TagDoS") {
                                Task { await store.sendScreenDirector(module: "tagdos", targetKey: target.deviceKey) }
                            }
                            pillActionButton(icon: "heart.fill", label: "Health") {
                                Task { await store.sendScreenDirector(module: "health", targetKey: target.deviceKey) }
                            }
                        }

                        Button {
                            WKInterfaceDevice.current().play(.click)
                            crownVolumeMode = true
                        } label: {
                            HStack(spacing: 4) {
                                Image(systemName: "slider.horizontal.3")
                                    .font(.system(size: 12, weight: .semibold))
                                Text("Crown Vol · \(Int(crownVolume.rounded()))%")
                                    .font(.system(size: 10.5, weight: .bold))
                                    .lineLimit(1)
                                    .minimumScaleFactor(0.75)
                            }
                            .foregroundColor(Color(hex: "#00E5FF"))
                            .frame(maxWidth: .infinity)
                            .frame(height: 34)
                            .padding(.horizontal, 8)
                            .background(Color(hex: "#00E5FF").opacity(0.14), in: Capsule())
                            .overlay(
                                Capsule().stroke(Color(hex: "#00E5FF").opacity(0.24), lineWidth: 1)
                            )
                        }
                        .buttonStyle(.plain)

                        // 3-Column Volume Row with Dynamic Mute/Unmute State Icon
                        HStack(spacing: 6) {
                            iconPillButton(icon: "minus") {
                                crownVolume = max(0, crownVolume - 10)
                                Task { await store.sendVolume(delta: -10, targetKey: target.deviceKey) }
                            }
                            iconPillButton(
                                icon: isMuted ? "speaker.slash.fill" : "speaker.wave.2.fill",
                                tint: isMuted ? Color(hex: "#FF453A") : Color(hex: "#00E5FF"),
                                bgColor: isMuted ? Color(hex: "#FF453A").opacity(0.20) : Color(hex: "#1A2234"),
                                borderColor: isMuted ? Color(hex: "#FF453A").opacity(0.45) : Color.white.opacity(0.08)
                            ) {
                                Task { await store.toggleMute(targetKey: target.deviceKey) }
                            }
                            iconPillButton(icon: "plus") {
                                crownVolume = min(100, crownVolume + 10)
                                Task { await store.sendVolume(delta: 10, targetKey: target.deviceKey) }
                            }
                        }

                        // 3-Column Media Row
                        HStack(spacing: 6) {
                            iconPillButton(icon: "backward.fill") {
                                Task { await store.sendMedia(op: "previous", targetKey: target.deviceKey) }
                            }
                            iconPillButton(icon: "playpause.fill") {
                                Task { await store.sendMedia(op: "play_pause", targetKey: target.deviceKey) }
                            }
                            iconPillButton(icon: "forward.fill") {
                                Task { await store.sendMedia(op: "next", targetKey: target.deviceKey) }
                            }
                        }

                        // 2-Column Slide Row
                        HStack(spacing: 6) {
                            pillActionButton(icon: "chevron.left", label: "Prev") {
                                Task { await store.sendSlide(direction: "prev", targetKey: target.deviceKey) }
                            }
                            pillActionButton(icon: "chevron.right", label: "Next") {
                                Task { await store.sendSlide(direction: "next", targetKey: target.deviceKey) }
                            }
                        }

                        if target.platform == "ios" || target.platform == "android" || target.capabilities.canCameraShutter {
                            HStack(spacing: 6) {
                                pillActionButton(icon: "camera.fill", label: "Snap") {
                                    Task { await store.sendCameraShutter(op: "snap", delaySec: 0, targetKey: target.deviceKey) }
                                }
                                pillActionButton(icon: "timer", label: "3s") {
                                    Task { await store.sendCameraShutter(op: "snap", delaySec: 3, targetKey: target.deviceKey) }
                                }
                            }
                        }

                        if target.platform == "windows" || target.capabilities.canLock {
                            pillActionButton(
                                icon: "lock.fill",
                                label: "Lock PC",
                                tint: Color(hex: "#FF453A"),
                                bgColor: Color(hex: "#FF453A").opacity(0.20)
                            ) {
                                Task { await store.sendLockDevice(targetKey: target.deviceKey) }
                            }
                        }

                        if showQuickDropField {
                            TextField("Voice / Scribble Drop", text: $quickDropText)
                                .font(.system(size: 11.5))
                                .padding(.horizontal, 8)
                                .padding(.vertical, 6)
                                .background(Color(hex: "#141B2B"), in: RoundedRectangle(cornerRadius: 12))
                                .onSubmit {
                                    let txt = quickDropText
                                    quickDropText = ""
                                    showQuickDropField = false
                                    Task { await store.sendQuickDrop(text: txt, targetKey: target.deviceKey) }
                                }
                        } else {
                            pillActionButton(
                                icon: "paperplane.fill",
                                label: "Quick Drop",
                                tint: .white.opacity(0.85),
                                bgColor: Color(hex: "#141B2B")
                            ) {
                                WKInterfaceDevice.current().play(.click)
                                showQuickDropField = true
                            }
                        }
                    }
                    .padding(.horizontal, 4)
                    .padding(.bottom, 12)
                }
                .background(Color.black)
            }
        }
        .onDisappear {
            crownVolumeMode = false
            isCrownFocused = false
            showQuickDropField = false
            crownDebounceTask?.cancel()
        }
    }

    @ViewBuilder
    private func crownVolumeOverlay(_ target: WatchOrbitDevice) -> some View {
        let isMuted = store.isMuted(target.deviceKey)
        let accent: Color = isMuted ? Color(hex: "#FF453A") : Color(hex: "#00E5FF")
        ZStack {
            Color.black.ignoresSafeArea()

            Circle()
                .stroke(Color.white.opacity(0.10), lineWidth: 6)
                .padding(14)

            Circle()
                .trim(from: 0, to: max(0.0, min(1.0, crownVolume / 100.0)))
                .stroke(accent, style: StrokeStyle(lineWidth: 6, lineCap: .round))
                .rotationEffect(.degrees(-90))
                .padding(14)
                .animation(.easeOut(duration: 0.12), value: crownVolume)

            VStack(spacing: 6) {
                Spacer(minLength: 10)
                Text(target.displayName)
                    .font(.system(size: 11, weight: .semibold))
                    .foregroundColor(.white.opacity(0.78))
                    .lineLimit(1)
                    .padding(.horizontal, 18)

                Text("\(Int(crownVolume.rounded()))%")
                    .font(.system(size: 32, weight: .bold, design: .rounded))
                    .monospacedDigit()
                    .foregroundColor(accent)

                Text("TURN CROWN")
                    .font(.system(size: 9.5, weight: .bold))
                    .tracking(0.8)
                    .foregroundColor(.white.opacity(0.55))

                Spacer(minLength: 4)

                HStack(spacing: 8) {
                    iconPillButton(
                        icon: isMuted ? "speaker.slash.fill" : "speaker.wave.2.fill",
                        tint: isMuted ? Color(hex: "#FF453A") : Color(hex: "#00E5FF"),
                        bgColor: isMuted ? Color(hex: "#FF453A").opacity(0.20) : Color(hex: "#1A2234"),
                        borderColor: isMuted ? Color(hex: "#FF453A").opacity(0.45) : Color.white.opacity(0.08)
                    ) {
                        Task { await store.toggleMute(targetKey: target.deviceKey) }
                    }
                    .frame(width: 48)

                    Button {
                        WKInterfaceDevice.current().play(.click)
                        isCrownFocused = false
                        crownVolumeMode = false
                    } label: {
                        Text("Done")
                            .font(.system(size: 11.5, weight: .bold))
                            .foregroundColor(.black)
                            .padding(.horizontal, 16)
                            .frame(height: 34)
                            .background(Color(hex: "#00E5FF"), in: Capsule())
                    }
                    .buttonStyle(.plain)
                }
                .padding(.bottom, 12)
            }
        }
        .focusable(true)
        .focused($isCrownFocused)
        .digitalCrownRotation(
            $crownVolume,
            from: 0,
            through: 100,
            by: 5,
            sensitivity: .medium,
            isContinuous: false,
            isHapticFeedbackEnabled: true
        )
        .onAppear {
            isCrownFocused = true
        }
        .onDisappear {
            isCrownFocused = false
        }
        .onChange(of: crownVolume) { _, newVal in
            guard crownVolumeMode else { return }
            crownDebounceTask?.cancel()
            let targetKey = target.deviceKey
            let level = Int(newVal.rounded())
            crownDebounceTask = Task {
                try? await Task.sleep(nanoseconds: 180_000_000)
                guard !Task.isCancelled else { return }
                await store.sendVolume(level: level, targetKey: targetKey)
            }
        }
    }

    private func pillActionButton(
        icon: String,
        label: String,
        tint: Color = .white,
        bgColor: Color = Color(hex: "#1A2234"),
        action: @escaping () -> Void
    ) -> some View {
        Button(action: action) {
            HStack(spacing: 4) {
                Image(systemName: icon)
                    .font(.system(size: 12, weight: .semibold))
                Text(label)
                    .font(.system(size: 10.5, weight: .semibold))
                    .lineLimit(1)
                    .minimumScaleFactor(0.8)
            }
            .foregroundColor(tint)
            .frame(maxWidth: .infinity)
            .frame(height: 34)
            .padding(.horizontal, 8)
            .background(bgColor, in: Capsule())
            .overlay(
                Capsule().stroke(Color.white.opacity(0.08), lineWidth: 1)
            )
        }
        .buttonStyle(.plain)
    }

    private func iconPillButton(
        icon: String,
        tint: Color = .white,
        bgColor: Color = Color(hex: "#1A2234"),
        borderColor: Color = Color.white.opacity(0.08),
        action: @escaping () -> Void
    ) -> some View {
        Button(action: action) {
            Image(systemName: icon)
                .font(.system(size: 14, weight: .semibold))
                .foregroundColor(tint)
                .frame(maxWidth: .infinity)
                .frame(height: 34)
                .background(bgColor, in: Capsule())
                .overlay(
                    Capsule().stroke(borderColor, lineWidth: 1)
                )
        }
        .buttonStyle(.plain)
    }
}
