import SwiftUI
import WatchKit

struct WatchConstellationView: View {
    var isActive: Bool = true
    @ObservedObject private var store = WatchConstellationStore.shared
    @ObservedObject private var theme = WatchThemeManager.shared
    @State private var selectedTarget: WatchOrbitDevice? = nil
    @State private var preferredMediaKey: String? = nil

    var body: some View {
        ScrollView {
            VStack(spacing: 8) {
                // Header (matches WatchTagdosView / Wear OS ConstellationScreen)
                if theme.isLCARS {
                    WatchLcarsHeaderBar(title: "Mesh", code: store.isRealtimeLive ? "LIVE" : "MESH", accent: theme.palette.highlight)
                } else {
                    HStack(spacing: 5) {
                        Circle()
                            .fill(store.isConnected ? Color(hex: "#00E676") : Color(hex: "#FF9F0A"))
                            .frame(width: 6, height: 6)
                        Text(store.isRealtimeLive ? "CONSTELLATION · LIVE" : "CONSTELLATION")
                            .font(.system(size: 11, weight: .bold))
                            .foregroundColor(Color(hex: "#00E5FF"))
                            .tracking(0.6)
                            .lineLimit(1)
                    }
                    .frame(maxWidth: .infinity, alignment: .center)
                    .padding(.top, 4)
                }

                // Top Action Bar
                HStack(spacing: 6) {
                    Button {
                        theme.playFeedback(.click)
                        Task { await store.broadcastLoreenVeilAll(enabled: !store.globalLoreenVeilOn) }
                    } label: {
                        HStack(spacing: 4) {
                            Image(systemName: store.globalLoreenVeilOn ? "eye.slash.fill" : "eye.fill")
                                .font(.system(size: 12, weight: .semibold))
                            Text(theme.isLCARS ? (store.globalLoreenVeilOn ? "UNVEIL" : "VEIL") : (store.globalLoreenVeilOn ? "Unveil" : "Veil All"))
                                .font(theme.isLCARS ? WatchLCARSFontRegistry.condensed(size: 12, weight: .bold) : .system(size: 11, weight: .semibold))
                                .lineLimit(1)
                                .fixedSize(horizontal: true, vertical: false)
                        }
                        .foregroundColor(theme.isLCARS ? theme.palette.textOnBar : Color(hex: "#00E5FF"))
                        .padding(.horizontal, 12)
                        .frame(height: 34)
                        .background(theme.isLCARS ? theme.palette.primary : Color(hex: "#00E5FF").opacity(0.16), in: Capsule())
                        .overlay(
                            Capsule().stroke(theme.isLCARS ? Color.clear : Color(hex: "#00E5FF").opacity(0.28), lineWidth: 1)
                        )
                    }
                    .buttonStyle(.plain)

                    Button {
                        theme.playFeedback(.start)
                        WKInterfaceDevice.current().play(.click)
                        let next = store.activeBreathingPhase == nil
                        Task { await store.sendSyncedBreathing(active: next) }
                    } label: {
                        let breathing = store.activeBreathingPhase != nil
                        Image(systemName: "wind")
                            .font(.system(size: 13, weight: .bold))
                            .foregroundColor(theme.isLCARS ? theme.palette.textOnBar : (breathing ? .black : Color(hex: "#00E5FF")))
                            .frame(width: 34, height: 34)
                            .background(
                                theme.isLCARS
                                    ? (breathing ? theme.palette.highlight : theme.palette.secondary)
                                    : (breathing ? Color(hex: "#00E5FF") : Color(hex: "#1A2234")),
                                in: Circle()
                            )
                            .overlay(
                                Circle().stroke(theme.isLCARS ? Color.clear : Color(hex: "#00E5FF").opacity(breathing ? 0.8 : 0.25), lineWidth: 1)
                            )
                    }
                    .buttonStyle(.plain)

                    Button {
                        theme.playFeedback(.click)
                        WKInterfaceDevice.current().play(.click)
                        store.refreshNow()
                    } label: {
                        Image(systemName: "arrow.clockwise")
                            .font(.system(size: 13, weight: .bold))
                            .foregroundColor(theme.isLCARS ? theme.palette.textOnBar : .white)
                            .frame(width: 34, height: 34)
                            .background(theme.isLCARS ? theme.palette.accent : Color(hex: "#1A2234"), in: Circle())
                            .overlay(
                                Circle().stroke(theme.isLCARS ? Color.clear : Color.white.opacity(0.08), lineWidth: 1)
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

                if let mediaDevice = store.selectActiveMediaDevice(preferredDeviceKey: preferredMediaKey),
                   let np = mediaDevice.nowPlaying {
                    let activeMediaList = store.devices.filter { $0.isOnline && ($0.nowPlaying?.hasContent == true) }
                    let accent = theme.isLCARS ? theme.palette.primary : Color(hex: "#00E5FF")
                    VStack(alignment: .leading, spacing: 6) {
                        HStack(spacing: 5) {
                            Image(systemName: np.isPlaying ? "music.note" : "pause.fill")
                                .font(.system(size: 10, weight: .bold))
                                .foregroundColor(accent)
                            VStack(alignment: .leading, spacing: 1) {
                                Text(np.displayLine)
                                    .font(.system(size: 11, weight: .semibold))
                                    .foregroundColor(.white)
                                    .lineLimit(1)
                                Text("\(np.app.map { "\($0) · " } ?? "")\(mediaDevice.displayName)")
                                    .font(.system(size: 9, weight: .medium))
                                    .foregroundColor(theme.isLCARS ? theme.palette.accent : Color(hex: "#00E5FF").opacity(0.85))
                                    .lineLimit(1)
                            }
                            Spacer(minLength: 2)
                            if activeMediaList.count > 1 {
                                Button {
                                    WKInterfaceDevice.current().play(.click)
                                    if let idx = activeMediaList.firstIndex(where: { $0.deviceKey == mediaDevice.deviceKey }) {
                                        preferredMediaKey = activeMediaList[(idx + 1) % activeMediaList.count].deviceKey
                                    }
                                } label: {
                                    Text("\(activeMediaList.count)›")
                                        .font(.system(size: 9, weight: .bold))
                                        .foregroundColor(.white)
                                        .padding(.horizontal, 5)
                                        .padding(.vertical, 2)
                                        .background(Color.white.opacity(0.16), in: Capsule())
                                        .fixedSize()
                                }
                                .buttonStyle(.plain)
                            }
                        }
                        HStack(spacing: 5) {
                            Button {
                                Task { await store.sendMedia(op: "previous", targetKey: mediaDevice.deviceKey) }
                            } label: {
                                Image(systemName: "backward.fill")
                                    .font(.system(size: 10))
                                    .foregroundColor(.white)
                                    .frame(width: 28, height: 26)
                                    .background(Color.white.opacity(0.14), in: Circle())
                            }
                            .buttonStyle(.plain)
                            Button {
                                Task { await store.sendMedia(op: "play_pause", targetKey: mediaDevice.deviceKey) }
                            } label: {
                                Image(systemName: np.isPlaying ? "pause.fill" : "play.fill")
                                    .font(.system(size: 11, weight: .bold))
                                    .foregroundColor(theme.isLCARS ? theme.palette.textOnBar : accent)
                                    .frame(width: 32, height: 26)
                                    .background(theme.isLCARS ? theme.palette.primary : accent.opacity(0.24), in: Capsule())
                            }
                            .buttonStyle(.plain)
                            Button {
                                Task { await store.sendMedia(op: "next", targetKey: mediaDevice.deviceKey) }
                            } label: {
                                Image(systemName: "forward.fill")
                                    .font(.system(size: 10))
                                    .foregroundColor(.white)
                                    .frame(width: 28, height: 26)
                                    .background(Color.white.opacity(0.14), in: Circle())
                            }
                            .buttonStyle(.plain)
                            if mediaDevice.capabilities.canVolume {
                                Button {
                                    Task { await store.sendVolume(delta: -10, targetKey: mediaDevice.deviceKey) }
                                } label: {
                                    Image(systemName: "speaker.wave.1.fill")
                                        .font(.system(size: 9.5))
                                        .foregroundColor(.white)
                                        .frame(width: 26, height: 26)
                                        .background(Color.white.opacity(0.12), in: Circle())
                                }
                                .buttonStyle(.plain)
                                Button {
                                    Task { await store.sendVolume(delta: 10, targetKey: mediaDevice.deviceKey) }
                                } label: {
                                    Image(systemName: "speaker.wave.3.fill")
                                        .font(.system(size: 9.5))
                                        .foregroundColor(.white)
                                        .frame(width: 26, height: 26)
                                        .background(Color.white.opacity(0.12), in: Circle())
                                }
                                .buttonStyle(.plain)
                            }
                        }
                    }
                    .padding(.horizontal, 9)
                    .padding(.vertical, 7)
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .background(theme.isLCARS ? theme.palette.surface : Color(hex: "#101E2E"), in: RoundedRectangle(cornerRadius: 12))
                    .overlay(
                        RoundedRectangle(cornerRadius: 12)
                            .stroke(theme.isLCARS ? theme.palette.primary.opacity(0.7) : accent.opacity(0.32), lineWidth: 1)
                    )
                }

                if !store.incomingDrops.isEmpty {
                    VStack(alignment: .leading, spacing: 5) {
                        Text("INCOMING DROPS")
                            .font(.system(size: 9.5, weight: .bold))
                            .foregroundColor(.white.opacity(0.55))
                            .padding(.leading, 4)

                        ForEach(store.incomingDrops.prefix(4)) { drop in
                            HStack(alignment: .top, spacing: 6) {
                                VStack(alignment: .leading, spacing: 2) {
                                    Text(drop.sourceDeviceName)
                                        .font(.system(size: 9.5, weight: .bold))
                                        .foregroundColor(Color(hex: "#00E5FF"))
                                    Text(drop.displayPreview)
                                        .font(.system(size: 11, weight: .medium))
                                        .foregroundColor(.white)
                                        .lineLimit(3)
                                }
                                Spacer(minLength: 4)
                                Button {
                                    WKInterfaceDevice.current().play(.click)
                                    Task { await store.consumeDrop(drop) }
                                } label: {
                                    Image(systemName: "xmark")
                                        .font(.system(size: 9.5, weight: .bold))
                                        .foregroundColor(.white.opacity(0.75))
                                        .frame(width: 24, height: 24)
                                        .background(Color.white.opacity(0.12), in: Circle())
                                }
                                .buttonStyle(.plain)
                            }
                            .padding(.horizontal, 9)
                            .padding(.vertical, 7)
                            .background(Color(hex: "#141B2B"), in: RoundedRectangle(cornerRadius: 12))
                        }
                    }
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
                if let pending = store.consumePendingAutoOpenDevice() {
                    selectedTarget = pending
                }
            }
        }
        .onChange(of: isActive) { _, active in
            if active, let pending = store.consumePendingAutoOpenDevice() {
                selectedTarget = pending
            }
        }
        .onChange(of: store.pendingAutoOpenDevice) { _, _ in
            if isActive, let pending = store.consumePendingAutoOpenDevice() {
                selectedTarget = pending
            }
        }
        .onDisappear {
            if selectedTarget == nil {
                store.onViewDisappear()
            }
        }
        .sheet(item: $selectedTarget) { target in
            WatchTargetControlSheet(initialTarget: target)
        }
    }

    @ViewBuilder
    private func fleetCard(_ device: WatchOrbitDevice) -> some View {
        let p = theme.palette
        let isLcars = theme.isLCARS
        let cardContent = HStack(spacing: 8) {
            if isLcars {
                RoundedRectangle(cornerRadius: 2)
                    .fill(device.isOnline ? p.primary : p.alert)
                    .frame(width: 4, height: 28)
            }
            Image(systemName: device.sfSymbol)
                .font(.system(size: 15, weight: .medium))
                .foregroundColor(device.isOnline ? (isLcars ? p.highlight : Color(hex: "#00E5FF")) : .gray)
                .frame(width: 20)

            VStack(alignment: .leading, spacing: 2) {
                Text(isLcars ? (device.isLocal ? "\(device.displayName.uppercased()) *" : device.displayName.uppercased()) : (device.isLocal ? "\(device.displayName) (This)" : device.displayName))
                    .font(isLcars ? WatchLCARSFontRegistry.condensed(size: 13, weight: .bold) : .system(size: 12, weight: .semibold))
                    .foregroundColor(isLcars ? p.textPrimary : .white)
                    .lineLimit(1)
                Text(device.isOnline ? "\(device.state.capitalized)\(device.activeModule.map { " · \($0.capitalized)" } ?? "")" : "Offline")
                    .font(.system(size: 10))
                    .foregroundColor(device.isOnline ? (isLcars ? p.secondary : Color(hex: "#00E676")) : .gray)
                    .lineLimit(2)
            }

            Spacer(minLength: 4)

            if device.loreenVeil {
                Image(systemName: "eye.slash.fill")
                    .font(.system(size: 10, weight: .semibold))
                    .foregroundColor(isLcars ? p.primary : Color(hex: "#00E5FF"))
            }

            if let bat = device.batteryPct {
                let batLabel = device.batteryState == "charging" ? "⚡\(bat)%" : "\(bat)%"
                Text(batLabel)
                    .font(isLcars ? WatchLCARSFontRegistry.condensed(size: 12, weight: .bold) : .system(size: 10.5, weight: .bold, design: .rounded))
                    .foregroundColor(bat <= 15 ? (isLcars ? p.alert : Color(hex: "#FF453A")) : (isLcars ? p.textPrimary : .white.opacity(0.75)))
                    .lineLimit(1)
            }
        }
        .padding(.horizontal, 10)
        .padding(.vertical, 8)
        .frame(maxWidth: .infinity, alignment: .leading)
        .background(isLcars ? p.surface : Color(hex: "#141B2B"), in: RoundedRectangle(cornerRadius: isLcars ? 10 : 14))
        .overlay(
            RoundedRectangle(cornerRadius: isLcars ? 10 : 14)
                .stroke(
                    isLcars
                        ? (device.isOnline ? p.primary.opacity(0.45) : p.textMuted.opacity(0.25))
                        : (device.isOnline ? Color(hex: "#00E5FF").opacity(0.28) : Color.white.opacity(0.08)),
                    lineWidth: 1
                )
        )

        if device.isLocal {
            cardContent
        } else {
            Button {
                theme.playFeedback(.click)
                WKInterfaceDevice.current().play(.click)
                store.recordLastControlledDevice(device)
                selectedTarget = device
            } label: {
                cardContent
            }
            .buttonStyle(.plain)
        }
    }
}

private struct WatchTargetControlSheet: View {
    let initialTarget: WatchOrbitDevice
    @ObservedObject private var store = WatchConstellationStore.shared
    @ObservedObject private var theme = WatchThemeManager.shared
    @State private var quickDropText: String = ""
    @State private var showQuickDropField: Bool = false
    @State private var crownVolume: Double
    @State private var showCrownVolumeSheet: Bool = false

    init(initialTarget: WatchOrbitDevice) {
        self.initialTarget = initialTarget
        self._crownVolume = State(initialValue: Double(initialTarget.volumePct ?? 50))
    }

    private var target: WatchOrbitDevice {
        store.devices.first(where: { $0.deviceKey == initialTarget.deviceKey }) ?? initialTarget
    }

    var body: some View {
        let isMuted = store.isMuted(target.deviceKey)
        let isWatch = (target.platform == "watchos" || target.platform == "wearos")
        ScrollView {
            VStack(spacing: 6) {
                Text(target.displayName)
                    .font(.system(size: 13.5, weight: .bold))
                    .foregroundColor(Color(hex: "#00E5FF"))
                    .lineLimit(1)
                    .padding(.top, 2)

                Text(store.statusBanner ?? " ")
                    .font(.system(size: 10, weight: .medium))
                    .foregroundColor(Color(hex: "#00E5FF"))
                    .lineLimit(1)
                    .truncationMode(.tail)
                    .frame(height: 13)
                    .opacity(store.statusBanner == nil ? 0 : 1)

                HStack(spacing: 6) {
                    watchPillActionButton(
                        icon: "bell.and.waves.left.and.right.fill",
                        label: "Ring",
                        tint: Color(hex: "#FF9F0A"),
                        bgColor: Color(hex: "#FF9F0A").opacity(0.20)
                    ) {
                        Task { await store.sendFindPing(targetKey: target.deviceKey) }
                    }
                    watchPillActionButton(
                        icon: "waveform.path",
                        label: "Nudge",
                        tint: Color(hex: "#60A5FA"),
                        bgColor: Color(hex: "#3A82F6").opacity(0.20)
                    ) {
                        Task { await store.sendHapticNudge(targetKey: target.deviceKey) }
                    }
                }

                if !isWatch && target.capabilities.canLoreenVeil {
                    watchPillActionButton(
                        icon: target.loreenVeil ? "eye.fill" : "eye.slash.fill",
                        label: target.loreenVeil ? "Lift Veil" : "Enable Veil",
                        tint: Color(hex: "#00E5FF"),
                        bgColor: Color(hex: "#00E5FF").opacity(0.16)
                    ) {
                        Task { await store.toggleLoreenVeilOnDevice(target.deviceKey, enabled: !target.loreenVeil) }
                    }
                }

                if !isWatch && target.capabilities.canScreenDirector {
                    LazyVGrid(columns: [GridItem(.flexible(), spacing: 6), GridItem(.flexible(), spacing: 6)], spacing: 6) {
                        watchPillActionButton(icon: "square.grid.2x2.fill", label: "Home") {
                            Task { await store.sendScreenDirector(module: "dashboard", targetKey: target.deviceKey) }
                        }
                        watchPillActionButton(icon: "sparkles", label: "Habits") {
                            Task { await store.sendScreenDirector(module: "habits", targetKey: target.deviceKey) }
                        }
                        watchPillActionButton(icon: "heart.fill", label: "Health") {
                            Task { await store.sendScreenDirector(module: "health", targetKey: target.deviceKey) }
                        }
                        watchPillActionButton(icon: "checklist", label: "TagDoS") {
                            Task { await store.sendScreenDirector(module: "tagdos", targetKey: target.deviceKey) }
                        }
                        watchPillActionButton(icon: "dollarsign.circle.fill", label: "Finances") {
                            Task { await store.sendScreenDirector(module: "finances", targetKey: target.deviceKey) }
                        }
                        watchPillActionButton(icon: "cloud.sun.fill", label: "Weather") {
                            Task { await store.sendScreenDirector(module: "weather", targetKey: target.deviceKey) }
                        }
                        watchPillActionButton(icon: "moon.stars.fill", label: "Cosmos") {
                            Task { await store.sendScreenDirector(module: "cosmos", targetKey: target.deviceKey) }
                        }
                        watchPillActionButton(icon: "newspaper.fill", label: "News") {
                            Task { await store.sendScreenDirector(module: "news", targetKey: target.deviceKey) }
                        }
                        watchPillActionButton(icon: "globe", label: "Prism") {
                            Task { await store.sendScreenDirector(module: "prism", targetKey: target.deviceKey) }
                        }
                        if target.platform == "windows" {
                            watchPillActionButton(icon: "calendar", label: "Calendar") {
                                Task { await store.sendScreenDirector(module: "calendar", targetKey: target.deviceKey) }
                            }
                        }
                    }
                } else if isWatch {
                    LazyVGrid(columns: [GridItem(.flexible(), spacing: 6), GridItem(.flexible(), spacing: 6)], spacing: 6) {
                        watchPillActionButton(icon: "square.grid.2x2.fill", label: "Home") {
                            Task { await store.sendScreenDirector(module: "dashboard", targetKey: target.deviceKey) }
                        }
                        watchPillActionButton(icon: "drop.fill", label: "Bubbles") {
                            Task { await store.sendScreenDirector(module: "bubbles", targetKey: target.deviceKey) }
                        }
                        watchPillActionButton(icon: "flame.fill", label: "Smokes") {
                            Task { await store.sendScreenDirector(module: "smokes", targetKey: target.deviceKey) }
                        }
                        watchPillActionButton(icon: "checklist", label: "TagDoS") {
                            Task { await store.sendScreenDirector(module: "tagdos", targetKey: target.deviceKey) }
                        }
                        watchPillActionButton(icon: "heart.fill", label: "Pulse") {
                            Task { await store.sendScreenDirector(module: "pulse", targetKey: target.deviceKey) }
                        }
                        watchPillActionButton(icon: "chart.pie.fill", label: "Orbit") {
                            Task { await store.sendScreenDirector(module: "orbit", targetKey: target.deviceKey) }
                        }
                        watchPillActionButton(icon: "dot.radiowaves.left.and.right", label: "Mesh") {
                            Task { await store.sendScreenDirector(module: "constellation", targetKey: target.deviceKey) }
                        }
                    }
                }

                if !isWatch && target.capabilities.canVolume {
                    Button {
                        WKInterfaceDevice.current().play(.click)
                        showCrownVolumeSheet = true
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
                        watchIconPillButton(icon: "minus") {
                            crownVolume = max(0, crownVolume - 10)
                            Task { await store.sendVolume(delta: -10, targetKey: target.deviceKey) }
                        }
                        watchIconPillButton(
                            icon: isMuted ? "speaker.slash.fill" : "speaker.wave.2.fill",
                            tint: isMuted ? Color(hex: "#FF453A") : Color(hex: "#00E5FF"),
                            bgColor: isMuted ? Color(hex: "#FF453A").opacity(0.20) : Color(hex: "#1A2234"),
                            borderColor: isMuted ? Color(hex: "#FF453A").opacity(0.45) : Color.white.opacity(0.08)
                        ) {
                            Task { await store.toggleMute(targetKey: target.deviceKey) }
                        }
                        watchIconPillButton(icon: "plus") {
                            crownVolume = min(100, crownVolume + 10)
                            Task { await store.sendVolume(delta: 10, targetKey: target.deviceKey) }
                        }
                    }
                }

                if !isWatch && target.capabilities.canMedia {
                    // 3-Column Media Row
                    HStack(spacing: 6) {
                        watchIconPillButton(icon: "backward.fill") {
                            Task { await store.sendMedia(op: "previous", targetKey: target.deviceKey) }
                        }
                        watchIconPillButton(icon: "playpause.fill") {
                            Task { await store.sendMedia(op: "play_pause", targetKey: target.deviceKey) }
                        }
                        watchIconPillButton(icon: "forward.fill") {
                            Task { await store.sendMedia(op: "next", targetKey: target.deviceKey) }
                        }
                    }
                }

                if !isWatch && target.capabilities.canSlides {
                    // 2-Column Slide Row
                    HStack(spacing: 6) {
                        watchPillActionButton(icon: "chevron.left", label: "Prev") {
                            Task { await store.sendSlide(direction: "prev", targetKey: target.deviceKey) }
                        }
                        watchPillActionButton(icon: "chevron.right", label: "Next") {
                            Task { await store.sendSlide(direction: "next", targetKey: target.deviceKey) }
                        }
                    }
                }

                if !isWatch && (target.platform == "ios" || target.platform == "android" || target.capabilities.canCameraShutter) {
                    HStack(spacing: 6) {
                        watchPillActionButton(icon: "camera.fill", label: "Snap") {
                            Task { await store.sendCameraShutter(op: "snap", delaySec: 0, targetKey: target.deviceKey) }
                        }
                        watchPillActionButton(icon: "timer", label: "3s") {
                            Task { await store.sendCameraShutter(op: "snap", delaySec: 3, targetKey: target.deviceKey) }
                        }
                    }
                }

                if !isWatch && (target.platform == "ios" || target.platform == "android" || target.capabilities.canTorch) {
                    let torchLit = target.torchOn == true
                    watchPillActionButton(
                        icon: torchLit ? "flashlight.on.fill" : "flashlight.off.fill",
                        label: torchLit ? "Torch ON" : "Torch",
                        tint: torchLit ? Color(hex: "#FFD60A") : .white,
                        bgColor: torchLit ? Color(hex: "#FFD60A").opacity(0.22) : Color(hex: "#1A2234")
                    ) {
                        Task { await store.sendTorchToggle(targetKey: target.deviceKey) }
                    }
                }

                if !isWatch && (target.platform == "macos" || target.platform == "ios" || target.capabilities.canShortcuts) {
                    let presets = target.platform == "macos" ? ["Lock Mac", "Focus"] : ["Focus", "Low Power"]
                    HStack(spacing: 6) {
                        ForEach(presets, id: \.self) { name in
                            watchPillActionButton(icon: "bolt.fill", label: name, tint: Color(hex: "#00E5FF"), bgColor: Color(hex: "#00E5FF").opacity(0.14)) {
                                Task { await store.sendShortcutRun(name: name, targetKey: target.deviceKey) }
                            }
                        }
                    }
                }

                if target.platform == "windows" || target.platform == "linux" || target.capabilities.canLock {
                    watchPillActionButton(
                        icon: "lock.fill",
                        label: "Lock PC",
                        tint: Color(hex: "#FF453A"),
                        bgColor: Color(hex: "#FF453A").opacity(0.20)
                    ) {
                        Task { await store.sendLockDevice(targetKey: target.deviceKey) }
                    }
                }

                if true {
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
                        watchPillActionButton(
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
            }
            .padding(.horizontal, 4)
            .padding(.bottom, 12)
        }
        .background(Color.black)
        .sheet(isPresented: $showCrownVolumeSheet) {
            WatchCrownVolumeSheet(target: target, crownVolume: $crownVolume)
        }
        .onAppear {
            store.keepControlSessionAlive()
            if let livePct = target.volumePct {
                crownVolume = Double(livePct)
            }
        }
        .onChange(of: target.volumePct) { _, newPct in
            if !showCrownVolumeSheet, let pct = newPct {
                crownVolume = Double(pct)
            }
        }
        .onDisappear {
            showQuickDropField = false
        }
    }
}

private struct WatchCrownVolumeSheet: View {
    private enum CrownFocus: Hashable {
        case dial
    }

    let target: WatchOrbitDevice
    @Binding var crownVolume: Double
    @ObservedObject private var store = WatchConstellationStore.shared
    @ObservedObject private var theme = WatchThemeManager.shared
    @Environment(\.dismiss) private var dismiss
    @FocusState private var crownFocus: CrownFocus?
    @State private var crownDebounceTask: Task<Void, Never>? = nil
    @State private var lastSentLevel: Int? = nil

    var body: some View {
        let isMuted = store.isMuted(target.deviceKey)
        let accent: Color = isMuted ? Color(hex: "#FF453A") : Color(hex: "#00E5FF")
        let clamped = max(0.0, min(1.0, crownVolume / 100.0))
        let isIosNoVol = target.platform == "ios" && !target.capabilities.canVolume
        let statusColor: Color = isMuted ? Color(hex: "#FF453A") : (isIosNoVol ? Color(hex: "#FF9F0A") : accent.opacity(0.9))
        let speakerIcon: String = {
            if isMuted { return "speaker.slash.fill" }
            if crownVolume <= 0 { return "speaker.fill" }
            if crownVolume < 35 { return "speaker.wave.1.fill" }
            if crownVolume < 70 { return "speaker.wave.2.fill" }
            return "speaker.wave.3.fill"
        }()
        let statusLabel: String = isMuted ? "MUTED" : (isIosNoVol ? "iOS NO VOL" : "CROWN")

        ZStack {
            ZStack {
                Color.black
                RadialGradient(
                    colors: [
                        accent.opacity(isMuted ? 0.22 : (0.10 + 0.16 * clamped)),
                        Color.clear
                    ],
                    center: UnitPoint(x: 0.5, y: 0.40),
                    startRadius: 8,
                    endRadius: 120
                )
            }
            .ignoresSafeArea()

            GeometryReader { geo in
                let arcSpan: Double = 240.0 / 360.0
                let arcSize = min(geo.size.width - 14, geo.size.height - 12)

                ZStack(alignment: .top) {
                    ZStack {
                        Circle()
                            .trim(from: 0, to: arcSpan)
                            .stroke(
                                Color.white.opacity(0.14),
                                style: StrokeStyle(lineWidth: 9, lineCap: .round)
                            )
                            .rotationEffect(.degrees(150))

                        Circle()
                            .trim(from: 0, to: arcSpan)
                            .stroke(
                                Color.white.opacity(0.16),
                                style: StrokeStyle(lineWidth: 2, lineCap: .round, dash: [2, 9])
                            )
                            .rotationEffect(.degrees(150))
                            .padding(13)

                        if clamped > 0 {
                            Circle()
                                .trim(from: 0, to: clamped * arcSpan)
                                .stroke(
                                    accent,
                                    style: StrokeStyle(lineWidth: 9, lineCap: .round)
                                )
                                .rotationEffect(.degrees(150))
                                .shadow(color: accent.opacity(0.45), radius: 7)
                                .animation(.easeOut(duration: 0.12), value: crownVolume)
                        }

                        VStack(spacing: 2) {
                            Text(target.displayName)
                                .font(.system(size: 11.5, weight: .semibold))
                                .foregroundColor(.white.opacity(0.76))
                                .lineLimit(1)
                                .truncationMode(.tail)

                            HStack(alignment: .firstTextBaseline, spacing: 2) {
                                Text("\(Int(crownVolume.rounded()))")
                                    .font(.system(size: 44, weight: .bold, design: .rounded))
                                    .monospacedDigit()
                                    .foregroundColor(.white)
                                    .minimumScaleFactor(0.7)
                                    .lineLimit(1)
                                Text("%")
                                    .font(.system(size: 16, weight: .bold, design: .rounded))
                                    .foregroundColor(accent)
                            }

                            HStack(spacing: 4) {
                                Image(systemName: speakerIcon)
                                    .font(.system(size: 10, weight: .bold))
                                    .foregroundColor(statusColor)
                                Text(statusLabel)
                                    .font(.system(size: 9, weight: .bold))
                                    .tracking(0.8)
                                    .foregroundColor(statusColor)
                                    .lineLimit(1)
                            }
                        }
                        .frame(maxWidth: arcSize * 0.68)
                        .offset(y: -8)
                    }
                    .frame(width: arcSize, height: arcSize)
                    .padding(.top, 2)

                    VStack {
                        Spacer(minLength: 0)
                        HStack(spacing: 10) {
                            watchIconPillButton(
                                icon: isMuted ? "speaker.slash.fill" : "speaker.wave.2.fill",
                                tint: isMuted ? Color(hex: "#FF453A") : Color(hex: "#00E5FF"),
                                bgColor: isMuted ? Color(hex: "#FF453A").opacity(0.20) : Color(hex: "#1A2234"),
                                borderColor: isMuted ? Color(hex: "#FF453A").opacity(0.45) : Color.white.opacity(0.08)
                            ) {
                                crownFocus = .dial
                                Task { await store.toggleMute(targetKey: target.deviceKey) }
                            }
                            .frame(width: 48, height: 34)

                            Button {
                                WKInterfaceDevice.current().play(.click)
                                let finalLevel = max(0, min(100, Int(crownVolume.rounded())))
                                if crownDebounceTask != nil, lastSentLevel != finalLevel {
                                    crownDebounceTask?.cancel()
                                    lastSentLevel = finalLevel
                                    let targetKey = target.deviceKey
                                    Task { await store.sendVolume(level: finalLevel, targetKey: targetKey) }
                                } else {
                                    crownDebounceTask?.cancel()
                                }
                                crownFocus = nil
                                dismiss()
                            } label: {
                                Text("Done")
                                    .font(.system(size: 12, weight: .bold))
                                    .foregroundColor(.black)
                                    .padding(.horizontal, 20)
                                    .frame(height: 34)
                                    .background(Color(hex: "#00E5FF"), in: Capsule())
                            }
                            .buttonStyle(.plain)
                        }
                        .padding(.bottom, 10)
                    }
                }
                .frame(width: geo.size.width, height: geo.size.height)
            }
            .ignoresSafeArea(edges: .bottom)
        }
        .contentShape(Rectangle())
        .onTapGesture {
            crownFocus = .dial
        }
        .focusable(true)
        .focused($crownFocus, equals: .dial)
        .defaultFocus($crownFocus, .dial)
        .digitalCrownRotation(
            $crownVolume,
            from: 0.0,
            through: 100.0,
            by: 5.0,
            sensitivity: .medium,
            isContinuous: false,
            isHapticFeedbackEnabled: true
        )
        .digitalCrownAccessory(.hidden)
        .onAppear {
            crownFocus = .dial
        }
        .task {
            try? await Task.sleep(nanoseconds: 120_000_000)
            crownFocus = .dial
        }
        .onDisappear {
            crownDebounceTask?.cancel()
            crownFocus = nil
        }
        .onChange(of: crownVolume) { _, newVal in
            let level = max(0, min(100, Int(newVal.rounded())))
            guard level != lastSentLevel else { return }
            crownDebounceTask?.cancel()
            let targetKey = target.deviceKey
            crownDebounceTask = Task {
                try? await Task.sleep(nanoseconds: 140_000_000)
                guard !Task.isCancelled else { return }
                await MainActor.run {
                    lastSentLevel = level
                }
                await store.sendVolume(level: level, targetKey: targetKey)
            }
        }
    }
}

private func watchPillActionButton(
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

private func watchIconPillButton(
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
