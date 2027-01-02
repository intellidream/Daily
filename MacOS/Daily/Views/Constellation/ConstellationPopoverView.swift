import SwiftUI
import AppKit
import DailyCore

public struct ConstellationPopoverView: View {
    @ObservedObject private var constellation = OrbitConstellationService.shared
    @ObservedObject private var settingsService = SettingsService.shared

    @State private var selectedTargetKey: String? = nil
    @State private var quickDropText: String = ""
    @State private var aiPromptText: String = ""
    @State private var shortcutInput: String = ""
    @State private var beamableTab: (url: String, title: String)? = nil
    @State private var recentActionBadge: String? = nil
    @State private var preferredMediaDeviceKey: String? = nil

    public var onSelectModule: ((NavigationTab) -> Void)?

    public init(onSelectModule: ((NavigationTab) -> Void)? = nil) {
        self.onSelectModule = onSelectModule
    }

    public var body: some View {
        let skin = settingsService.settings.uiSkin
        let isLcars = skin.isLcars
        let p = LCARSPalette.forSkin(skin)
        ScrollView(.vertical, showsIndicators: true) {
            VStack(alignment: .leading, spacing: 12) {
                if isLcars {
                    LCARSSegmentedRule(
                        palette: p,
                        height: 12,
                        label: "SUBSPACE MESH · \(LCARSStardate.string())",
                        rightEndCap: true
                    )
                }
                headerSection
                if let invite = constellation.pendingCameraInvite {
                    HStack(spacing: 8) {
                        Image(systemName: "video.fill")
                            .font(.system(size: 12, weight: .bold))
                            .foregroundColor(ThemeColors.accentCyan)
                        Text("\(invite.sourceDeviceName) wants to share camera")
                            .font(.system(size: 11.5, weight: .semibold))
                            .foregroundColor(.white)
                            .lineLimit(2)
                        Spacer(minLength: 4)
                        Button("Accept") {
                            Task { await constellation.acceptCameraShare(invite) }
                        }
                        .font(.system(size: 10.5, weight: .bold))
                        .foregroundColor(.black)
                        .padding(.horizontal, 10)
                        .padding(.vertical, 4)
                        .background(Color.green, in: Capsule())
                        .buttonStyle(.plain)
                        Button("Decline") {
                            Task { await constellation.declineCameraShare(invite) }
                        }
                        .font(.system(size: 10.5, weight: .semibold))
                        .foregroundColor(.white.opacity(0.8))
                        .padding(.horizontal, 8)
                        .padding(.vertical, 4)
                        .background(Color.white.opacity(0.12), in: Capsule())
                        .buttonStyle(.plain)
                    }
                    .padding(10)
                    .background(ThemeColors.accentCyan.opacity(0.14), in: RoundedRectangle(cornerRadius: 10))
                    .overlay(RoundedRectangle(cornerRadius: 10).strokeBorder(ThemeColors.accentCyan.opacity(0.45), lineWidth: 1))
                }
                if let status = constellation.lastAckToast, !status.isEmpty {
                    inlineStatusBanner(status)
                }
                targetIndicatorBar
                globalContinuityBar
                if let mediaDevice = OrbitConstellationEngine.selectActiveMediaDevice(
                    from: constellation.devices,
                    preferredDeviceKey: preferredMediaDeviceKey
                ), let np = mediaDevice.nowPlaying {
                    nowPlayingBanner(device: mediaDevice, nowPlaying: np)
                }
                if let aiResult = constellation.lastAiOffloadResult {
                    aiResultCard(aiResult)
                }
                fleetListSection
                if !constellation.incomingDrops.isEmpty {
                    incomingDropsSection
                }
                quickDropComposer
            }
            .padding(16)
        }
        .frame(width: 420)
        .frame(maxHeight: 590)
        .background {
            if isLcars {
                Color.black
                    .overlay(RoundedRectangle(cornerRadius: 12).strokeBorder(p.borderSubtle, lineWidth: 1))
            } else {
                Color(nsColor: .windowBackgroundColor).opacity(0.65)
                    .background(.ultraThinMaterial)
            }
        }
        .onAppear {
            refreshBeamableTab()
        }
    }

    private func refreshBeamableTab() {
        if let tab = PrismStore.shared.activeTab, !tab.isPrivate, !tab.url.isEmpty, tab.url != "about:blank" {
            beamableTab = (tab.url, tab.title.isEmpty ? tab.domain : tab.title)
        } else {
            beamableTab = nil
        }
    }

    private func flashActionBadge(_ key: String) {
        recentActionBadge = key
        Task { @MainActor in
            try? await Task.sleep(nanoseconds: 1_500_000_000)
            if recentActionBadge == key { recentActionBadge = nil }
        }
    }

    private func nowPlayingBanner(device: OrbitConstellationDevice, nowPlaying np: OrbitNowPlaying) -> some View {
        let skin = settingsService.settings.uiSkin
        let isLcars = skin.isLcars
        let p = LCARSPalette.forSkin(skin)
        let activeList = constellation.devices.filter { $0.isOnline && ($0.nowPlaying?.hasContent == true) }
        return VStack(alignment: .leading, spacing: 7) {
            HStack(spacing: 7) {
                Image(systemName: np.isPlaying ? "music.note" : "pause.fill")
                    .font(.system(size: 12, weight: .bold))
                    .foregroundColor(isLcars ? p.primary : ThemeColors.accentCyan)
                VStack(alignment: .leading, spacing: 1) {
                    Text("\(np.isPlaying ? "NOW PLAYING" : "PAUSED") · \(np.app.map { "\($0) on " } ?? "")\(device.displayName)".uppercased())
                        .font(isLcars ? .lcars(size: 9.5, weight: .bold) : .system(size: 9, weight: .bold))
                        .foregroundColor(isLcars ? p.primary : ThemeColors.accentCyan)
                        .lineLimit(1)
                    Text(np.displayLine)
                        .font(.system(size: 12, weight: .semibold))
                        .foregroundColor(.white)
                        .lineLimit(1)
                }
                Spacer(minLength: 4)
                if activeList.count > 1 {
                    Button {
                        if let idx = activeList.firstIndex(where: { $0.deviceKey == device.deviceKey }) {
                            preferredMediaDeviceKey = activeList[(idx + 1) % activeList.count].deviceKey
                        }
                    } label: {
                        Text("\(activeList.count) ›")
                            .font(.system(size: 10, weight: .bold))
                            .foregroundColor(.white)
                            .padding(.horizontal, 7)
                            .padding(.vertical, 3)
                            .background(Color.white.opacity(0.14), in: Capsule())
                    }
                    .buttonStyle(.plain)
                }
            }

            HStack(spacing: 5) {
                remoteIconChip("backward.fill", help: "Previous Track") {
                    Task { await constellation.sendMedia(op: "previous", targetDeviceKey: device.deviceKey) }
                }
                remoteIconChip(np.isPlaying ? "pause.fill" : "play.fill", tint: isLcars ? p.primary : ThemeColors.accentCyan, help: "Play / Pause") {
                    Task { await constellation.sendMedia(op: "play_pause", targetDeviceKey: device.deviceKey) }
                }
                remoteIconChip("forward.fill", help: "Next Track") {
                    Task { await constellation.sendMedia(op: "next", targetDeviceKey: device.deviceKey) }
                }
                if device.capabilities.canVolume {
                    Divider().frame(height: 14).overlay(Color.white.opacity(0.2))
                    remoteIconChip("speaker.wave.1.fill", help: "Volume -10%") {
                        Task { await constellation.sendVolume(delta: -10, targetDeviceKey: device.deviceKey) }
                    }
                    remoteIconChip(device.capabilities.isMuted == true ? "speaker.slash.fill" : "speaker.wave.2.fill", tint: device.capabilities.isMuted == true ? .red : .white.opacity(0.9), help: "Mute Toggle") {
                        Task { await constellation.sendVolume(muted: "toggle", targetDeviceKey: device.deviceKey) }
                    }
                    remoteIconChip("speaker.wave.3.fill", help: "Volume +10%") {
                        Task { await constellation.sendVolume(delta: 10, targetDeviceKey: device.deviceKey) }
                    }
                }
                Spacer()
            }
        }
        .padding(10)
        .background((isLcars ? p.surfaceElevated : ThemeColors.accentCyan.opacity(0.12)), in: RoundedRectangle(cornerRadius: 12))
        .overlay(
            RoundedRectangle(cornerRadius: 12)
                .strokeBorder(isLcars ? p.primary.opacity(0.8) : ThemeColors.accentCyan.opacity(0.35), lineWidth: 1)
        )
    }

    private func inlineStatusBanner(_ message: String) -> some View {
        let isErr = constellation.lastStatusIsError
        let tint: Color = isErr ? .orange : .green
        return HStack(spacing: 8) {
            Image(systemName: isErr ? "exclamationmark.triangle.fill" : "checkmark.circle.fill")
                .font(.system(size: 11.5, weight: .bold))
                .foregroundColor(tint)
            Text(message)
                .font(.system(size: 11, weight: .semibold))
                .foregroundColor(.white)
                .lineLimit(2)
            Spacer(minLength: 4)
            Button {
                constellation.clearAckToast()
            } label: {
                Image(systemName: "xmark")
                    .font(.system(size: 9.5, weight: .bold))
                    .foregroundColor(.white.opacity(0.6))
            }
            .buttonStyle(.plain)
        }
        .padding(.horizontal, 10)
        .padding(.vertical, 7)
        .background(tint.opacity(0.16), in: RoundedRectangle(cornerRadius: 10))
        .overlay(RoundedRectangle(cornerRadius: 10).strokeBorder(tint.opacity(0.35), lineWidth: 1))
    }

    private var targetIndicatorBar: some View {
        let selected = constellation.devices.first(where: { $0.deviceKey == selectedTargetKey && !$0.isLocalDevice })
        let remoteOnline = constellation.devices.filter { !$0.isLocalDevice && $0.isOnline }.count
        return HStack(spacing: 6) {
            Image(systemName: selected == nil ? "dot.radiowaves.left.and.right" : selected!.platform.sfSymbolName)
                .font(.system(size: 10, weight: .semibold))
                .foregroundColor(ThemeColors.accentCyan)
            if let selected {
                Text("Target: \(selected.displayName)")
                    .font(.system(size: 10.5, weight: .semibold))
                    .foregroundColor(.white)
                Spacer()
                Button("All") {
                    selectedTargetKey = nil
                }
                .font(.system(size: 10, weight: .bold))
                .foregroundColor(ThemeColors.accentCyan)
                .buttonStyle(.plain)
            } else {
                Text(remoteOnline > 0 ? "Target: All Online (\(remoteOnline))" : "Target: 24h Drop Inbox (no other online)")
                    .font(.system(size: 10.5, weight: .medium))
                    .foregroundColor(.white.opacity(0.7))
                Spacer()
            }
        }
        .padding(.horizontal, 10)
        .padding(.vertical, 5)
        .background(Color.white.opacity(0.05), in: Capsule())
    }

    private var headerSection: some View {
        let skin = settingsService.settings.uiSkin
        let isLcars = skin.isLcars
        let p = LCARSPalette.forSkin(skin)
        return HStack(spacing: 8) {
            Image(systemName: "dot.radiowaves.left.and.right")
                .font(.system(size: 14, weight: .bold))
                .foregroundColor(isLcars ? p.primary : ThemeColors.accentCyan)

            VStack(alignment: .leading, spacing: 1) {
                Text(isLcars ? "ORBIT CONSTELLATION // MESH" : "Orbit Constellation")
                    .font(isLcars ? .lcars(size: 15, weight: .bold) : .system(size: 14, weight: .bold, design: .rounded))
                    .foregroundColor(isLcars ? p.textBright : .white)
                Text(constellation.isConnected ? (isLcars ? "MESH LIVE · \(onlineCount) ONLINE" : "Presence Mesh Live · \(onlineCount) online") : (isLcars ? "LINKING TO MESH..." : "Connecting to Mesh..."))
                    .font(isLcars ? .lcarsNumeric(size: 11, weight: .medium) : .system(size: 11, weight: .medium))
                    .foregroundColor(isLcars ? p.secondary : .white.opacity(0.62))
            }

            Spacer()

            if !constellation.activeIncomingCameras.isEmpty {
                Button {
                    OrbitMultiCamWindowController.shared.openOrFocus()
                } label: {
                    HStack(spacing: 4) {
                        Image(systemName: "video.fill")
                            .font(.system(size: 10, weight: .bold))
                        Text("Multi-Cam")
                            .font(.system(size: 10, weight: .bold))
                    }
                    .foregroundColor(.black)
                    .padding(.horizontal, 8)
                    .padding(.vertical, 4)
                    .background(ThemeColors.accentCyan, in: Capsule())
                }
                .buttonStyle(.plain)
            }

            Button {
                NSHapticFeedbackManager.defaultPerformer.perform(.generic, performanceTime: .now)
                let next = !constellation.lanFastLaneEnabled
                Task { await constellation.setLanFastLaneEnabled(next) }
            } label: {
                let lanOn = constellation.lanFastLaneEnabled
                HStack(spacing: 4) {
                    Image(systemName: lanOn ? "bolt.horizontal.fill" : "bolt.horizontal")
                        .font(.system(size: 10, weight: .bold))
                    Text(lanOn ? "LAN · \(constellation.lanPeerCount)" : "LAN Off")
                        .font(.system(size: 10, weight: .bold))
                }
                .foregroundColor(lanOn ? Color.green : .white.opacity(0.65))
                .padding(.horizontal, 8)
                .padding(.vertical, 4)
                .background((lanOn ? Color.green : Color.white).opacity(lanOn ? 0.16 : 0.08), in: Capsule())
            }
            .buttonStyle(.plain)
            .help("Toggle opt-in LAN Fast Lane (_orbit-mesh._tcp) for zero cloud egress")

            Button {
                NSHapticFeedbackManager.defaultPerformer.perform(.generic, performanceTime: .now)
                Task { await constellation.refreshFleetAndDrops() }
            } label: {
                Image(systemName: "arrow.clockwise")
                    .font(.system(size: 11, weight: .semibold))
                    .foregroundColor(.white.opacity(0.75))
                    .frame(width: 26, height: 26)
                    .background(Color.white.opacity(0.08), in: Circle())
            }
            .buttonStyle(.plain)
            .help("Refresh Constellation & Drops")
        }
    }

    private var globalContinuityBar: some View {
        HStack(spacing: 8) {
            let isVeiled = settingsService.settings.loreenVeilEnabled
            Button {
                NSHapticFeedbackManager.defaultPerformer.perform(.generic, performanceTime: .now)
                Task { await constellation.broadcastLoreenVeilAll(enabled: !isVeiled) }
            } label: {
                HStack(spacing: 5) {
                    Image(systemName: isVeiled ? "eye.slash.fill" : "eye.fill")
                        .font(.system(size: 11, weight: .bold))
                    Text(isVeiled ? "Veil Active (All)" : "Loreen Veil All")
                        .font(.system(size: 11, weight: .semibold))
                        .lineLimit(1)
                }
                .foregroundColor(isVeiled ? ThemeColors.accentCyan : .white.opacity(0.85))
                .padding(.horizontal, 10)
                .padding(.vertical, 6)
                .background((isVeiled ? ThemeColors.accentCyan : Color.white).opacity(0.14), in: Capsule())
                .overlay(Capsule().strokeBorder((isVeiled ? ThemeColors.accentCyan : Color.white).opacity(0.26), lineWidth: 1))
            }
            .buttonStyle(.plain)

            Button {
                let rawClip = (NSPasteboard.general.string(forType: .string) ?? "").trimmingCharacters(in: .whitespacesAndNewlines)
                guard !rawClip.isEmpty else {
                    NSHapticFeedbackManager.defaultPerformer.perform(.levelChange, performanceTime: .now)
                    constellation.reportLocalNotice("Clipboard is empty — copy text or a link first", isError: true)
                    return
                }
                NSHapticFeedbackManager.defaultPerformer.perform(.generic, performanceTime: .now)
                flashActionBadge("clip")
                let isUrl = rawClip.lowercased().hasPrefix("http://") || rawClip.lowercased().hasPrefix("https://")
                Task {
                    await constellation.sendDrop(
                        text: isUrl ? nil : rawClip,
                        url: isUrl ? rawClip : nil,
                        title: nil,
                        type: isUrl ? .link : .clipboardText,
                        targetDeviceKey: selectedTargetKey
                    )
                }
            } label: {
                let isDone = recentActionBadge == "clip"
                HStack(spacing: 5) {
                    Image(systemName: isDone ? "checkmark" : "doc.on.clipboard")
                        .font(.system(size: 11, weight: .semibold))
                    Text(isDone ? "Dropped" : "Drop Clipboard")
                        .font(.system(size: 11, weight: .semibold))
                        .lineLimit(1)
                }
                .foregroundColor(isDone ? .green : .white.opacity(0.9))
                .padding(.horizontal, 10)
                .padding(.vertical, 6)
                .background((isDone ? Color.green : Color.white).opacity(isDone ? 0.18 : 0.10), in: Capsule())
            }
            .buttonStyle(.plain)

            Button {
                guard let tab = beamableTab else {
                    NSHapticFeedbackManager.defaultPerformer.perform(.levelChange, performanceTime: .now)
                    constellation.reportLocalNotice("Open a non-private page in Prism to beam", isError: true)
                    return
                }
                NSHapticFeedbackManager.defaultPerformer.perform(.generic, performanceTime: .now)
                flashActionBadge("beam")
                Task {
                    await constellation.beamPrism(
                        url: tab.url,
                        title: tab.title,
                        targetDeviceKey: selectedTargetKey
                    )
                }
            } label: {
                let isDone = recentActionBadge == "beam"
                HStack(spacing: 4) {
                    Image(systemName: isDone ? "checkmark" : "paperplane.fill")
                        .font(.system(size: 10, weight: .bold))
                    Text(isDone ? "Beamed" : "Beam Tab")
                        .font(.system(size: 11, weight: .semibold))
                        .lineLimit(1)
                }
                .foregroundColor(isDone ? .green : (beamableTab != nil ? ThemeColors.accentBlue : .white.opacity(0.45)))
                .padding(.horizontal, 10)
                .padding(.vertical, 6)
                .background((isDone ? Color.green : ThemeColors.accentBlue).opacity(beamableTab != nil ? 0.16 : 0.06), in: Capsule())
            }
            .buttonStyle(.plain)

            Button {
                NSHapticFeedbackManager.defaultPerformer.perform(.generic, performanceTime: .now)
                let nextActive = constellation.activeBreathingSession == nil
                Task { await constellation.sendSyncedBreathing(active: nextActive) }
            } label: {
                let breathing = constellation.activeBreathingSession != nil
                HStack(spacing: 4) {
                    Image(systemName: "wind")
                        .font(.system(size: 10, weight: .bold))
                    Text(breathing ? "Stop" : "Breath")
                        .font(.system(size: 11, weight: .semibold))
                        .lineLimit(1)
                }
                .foregroundColor(breathing ? .orange : ThemeColors.accentCyan)
                .padding(.horizontal, 9)
                .padding(.vertical, 6)
                .background((breathing ? Color.orange : ThemeColors.accentCyan).opacity(0.15), in: Capsule())
            }
            .buttonStyle(.plain)
        }
    }

    private var fleetListSection: some View {
        let isLcars = settingsService.settings.uiSkin.isLcars
        let p = ThemeColors.lcarsPalette
        return VStack(alignment: .leading, spacing: 6) {
            Text(isLcars ? "SUBSPACE FLEET NODES" : "FLEET PRESENCE")
                .font(isLcars ? .lcars(size: 11, weight: .bold) : .system(size: 10, weight: .bold))
                .foregroundColor(isLcars ? p.secondary : .white.opacity(0.5))

            ScrollView(.vertical, showsIndicators: false) {
                VStack(spacing: 6) {
                    ForEach(constellation.devices) { device in
                        deviceRow(device)
                    }
                }
            }
            .frame(maxHeight: 220)
        }
    }

    private func deviceRow(_ device: OrbitConstellationDevice) -> some View {
        let isSelected = selectedTargetKey == device.deviceKey
        let isLcars = settingsService.settings.uiSkin.isLcars
        let p = ThemeColors.lcarsPalette
        let statusCol = stateColor(device.state, online: device.isOnline)
        return VStack(alignment: .leading, spacing: 6) {
            HStack(spacing: 10) {
                if isLcars {
                    RoundedRectangle(cornerRadius: 2)
                        .fill(isSelected ? p.primary : statusCol)
                        .frame(width: 4, height: 28)
                }
                ZStack(alignment: .bottomTrailing) {
                    Image(systemName: device.platform.sfSymbolName)
                        .font(.system(size: 15, weight: .semibold))
                        .foregroundColor(device.isOnline ? (isLcars ? p.textBright : .white) : .white.opacity(0.45))
                        .frame(width: 28, height: 28)
                        .background(isLcars ? p.surfaceElevated : Color.white.opacity(0.08), in: RoundedRectangle(cornerRadius: isLcars ? 6 : 8))

                    Circle()
                        .fill(statusCol)
                        .frame(width: 8, height: 8)
                        .overlay(Circle().stroke(Color.black.opacity(0.8), lineWidth: 1.5))
                        .offset(x: 2, y: 2)
                }

                VStack(alignment: .leading, spacing: 2) {
                    HStack(spacing: 5) {
                        Text(isLcars ? device.displayName.uppercased() : device.displayName)
                            .font(isLcars ? .lcars(size: 13.5, weight: .bold) : .system(size: 12.5, weight: .semibold))
                            .foregroundColor(isLcars ? p.textBright : .white)
                            .lineLimit(1)
                        if device.isLocalDevice {
                            Text("THIS")
                                .font(isLcars ? .lcars(size: 9, weight: .bold) : .system(size: 9, weight: .bold))
                                .foregroundColor(isLcars ? p.textOnPill : ThemeColors.accentCyan)
                                .padding(.horizontal, 5)
                                .padding(.vertical, 1)
                                .background(isLcars ? p.primary : ThemeColors.accentCyan.opacity(0.16), in: Capsule())
                        }
                        if device.loreenVeil {
                            Image(systemName: "eye.slash.fill")
                                .font(.system(size: 9))
                                .foregroundColor(ThemeColors.accentCyan)
                        }
                    }

                    HStack(spacing: 6) {
                        Text(device.isOnline ? device.state.displayLabel : "Offline")
                            .foregroundColor(statusCol)
                        if let mod = device.activeModule, device.isOnline {
                            Text("· \(mod.capitalized)")
                                .foregroundColor(isLcars ? p.textMuted : .white.opacity(0.6))
                        }
                        if let handoff = device.handoff {
                            Text("· \(handoff.title)")
                                .foregroundColor(ThemeColors.accentBlue.opacity(0.9))
                                .lineLimit(1)
                        }
                    }
                    .font(isLcars ? .lcarsNumeric(size: 10.5, weight: .medium) : .system(size: 10.5, weight: .medium))

                    if let np = device.nowPlaying, np.hasContent, device.isOnline {
                        HStack(spacing: 4) {
                            Image(systemName: np.isPlaying ? "music.note" : "pause.fill")
                                .font(.system(size: 8.5, weight: .bold))
                            Text(np.app.map { "\(np.displayLine) · \($0)" } ?? np.displayLine)
                                .lineLimit(1)
                        }
                        .font(.system(size: 10, weight: .semibold))
                        .foregroundColor(np.isPlaying ? (isLcars ? p.accentInfo : ThemeColors.accentCyan) : .white.opacity(0.6))
                    }
                }

                Spacer()

                if let bat = device.batteryPct {
                    HStack(spacing: 3) {
                        if device.batteryState == .charging {
                            Image(systemName: "bolt.fill")
                                .font(.system(size: 9))
                                .foregroundColor(isLcars ? p.success : .green)
                        }
                        Text("\(bat)%")
                            .font(isLcars ? .lcarsNumeric(size: 11.5, weight: .bold) : .system(size: 11, weight: .semibold, design: .rounded))
                            .foregroundColor(bat <= 15 ? (isLcars ? p.alert : .red) : (isLcars ? p.textPrimary : .white.opacity(0.75)))
                    }
                }
            }

            if isSelected && !device.isLocalDevice {
                let isWatch = (device.platform == .watchos || device.platform == .wearos)
                let desktopModules: [(title: String, mod: String, icon: String)] = {
                    var list: [(String, String, String)] = [
                        ("Home", "dashboard", "square.grid.2x2.fill"),
                        ("Habits", "habits", "sparkles"),
                        ("Health", "health", "heart.fill"),
                        ("TagDoS", "tagdos", "checklist"),
                        ("Finances", "finances", "dollarsign.circle.fill"),
                        ("Weather", "weather", "cloud.sun.fill"),
                        ("Cosmos", "cosmos", "moon.stars.fill"),
                        ("News", "news", "newspaper.fill"),
                        ("Prism", "prism", "safari.fill")
                    ]
                    if device.platform == .windows {
                        list.append(("Calendar", "calendar", "calendar"))
                    }
                    return list
                }()
                let watchModules: [(title: String, mod: String, icon: String)] = [
                    ("Home", "dashboard", "square.grid.2x2.fill"),
                    ("Bubbles", "bubbles", "drop.fill"),
                    ("Smokes", "smokes", "flame.fill"),
                    ("TagDoS", "tagdos", "checklist"),
                    ("Pulse", "pulse", "heart.fill"),
                    ("Orbit", "orbit", "chart.pie.fill"),
                    ("Mesh", "constellation", "dot.radiowaves.left.and.right")
                ]

                VStack(alignment: .leading, spacing: 8) {
                    // Row 1: Primary quick actions (clean single-line capsules, zero vertical wrap)
                    HStack(spacing: 6) {
                        if device.capabilities.canFindRing {
                            Button {
                                NSHapticFeedbackManager.defaultPerformer.perform(.generic, performanceTime: .now)
                                Task { await constellation.sendFindPing(targetDeviceKey: device.deviceKey) }
                            } label: {
                                Label("Ring", systemImage: "bell.and.waves.left.and.right.fill")
                                    .font(.system(size: 10.5, weight: .bold))
                                    .lineLimit(1)
                                    .foregroundColor(.orange)
                                    .padding(.horizontal, 9)
                                    .padding(.vertical, 5)
                                    .background(Color.orange.opacity(0.18), in: Capsule())
                            }
                            .buttonStyle(.plain)
                            .fixedSize(horizontal: true, vertical: false)
                            .help("Ring \(device.displayName)")
                        }

                        if device.capabilities.canNudge {
                            Button {
                                NSHapticFeedbackManager.defaultPerformer.perform(.generic, performanceTime: .now)
                                Task { await constellation.sendHapticNudge(targetDeviceKey: device.deviceKey) }
                            } label: {
                                Label("Nudge", systemImage: "waveform.path")
                                    .font(.system(size: 10.5, weight: .bold))
                                    .lineLimit(1)
                                    .foregroundColor(ThemeColors.accentBlue)
                                    .padding(.horizontal, 9)
                                    .padding(.vertical, 5)
                                    .background(ThemeColors.accentBlue.opacity(0.18), in: Capsule())
                            }
                            .buttonStyle(.plain)
                            .fixedSize(horizontal: true, vertical: false)
                            .help("Subtle Haptic Nudge")
                        }

                        if !isWatch && device.capabilities.canLoreenVeil {
                            Button {
                                NSHapticFeedbackManager.defaultPerformer.perform(.generic, performanceTime: .now)
                                Task { await constellation.toggleLoreenVeilOnDevice(device.deviceKey, enabled: !device.loreenVeil) }
                            } label: {
                                Label(device.loreenVeil ? "Unveil" : "Veil", systemImage: device.loreenVeil ? "eye.fill" : "eye.slash")
                                    .font(.system(size: 10.5, weight: .semibold))
                                    .lineLimit(1)
                                    .foregroundColor(ThemeColors.accentCyan)
                                    .padding(.horizontal, 9)
                                    .padding(.vertical, 5)
                                    .background(ThemeColors.accentCyan.opacity(0.15), in: Capsule())
                            }
                            .buttonStyle(.plain)
                            .fixedSize(horizontal: true, vertical: false)
                            .help("Toggle Loreen Veil on \(device.displayName)")
                        }

                        Spacer(minLength: 4)

                        if device.capabilities.canLock {
                            Button {
                                NSHapticFeedbackManager.defaultPerformer.perform(.generic, performanceTime: .now)
                                Task { await constellation.sendLockDevice(targetDeviceKey: device.deviceKey) }
                            } label: {
                                Label("Lock", systemImage: "lock.fill")
                                    .font(.system(size: 10.5, weight: .bold))
                                    .lineLimit(1)
                                    .foregroundColor(.red)
                                    .padding(.horizontal, 9)
                                    .padding(.vertical, 5)
                                    .background(Color.red.opacity(0.18), in: Capsule())
                            }
                            .buttonStyle(.plain)
                            .fixedSize(horizontal: true, vertical: false)
                            .help("Lock \(device.displayName)")
                        }
                    }

                    // Row 2: Complete 3-column Screen Director grid
                    if !isWatch && device.capabilities.canScreenDirector {
                        LazyVGrid(columns: [GridItem(.flexible(), spacing: 5), GridItem(.flexible(), spacing: 5), GridItem(.flexible(), spacing: 5)], spacing: 5) {
                            ForEach(desktopModules, id: \.mod) { item in
                                screenDirectorButton(device: device, title: item.title, module: item.mod, icon: item.icon)
                            }
                        }
                    } else if isWatch {
                        LazyVGrid(columns: [GridItem(.flexible(), spacing: 5), GridItem(.flexible(), spacing: 5), GridItem(.flexible(), spacing: 5)], spacing: 5) {
                            ForEach(watchModules, id: \.mod) { item in
                                screenDirectorButton(device: device, title: item.title, module: item.mod, icon: item.icon)
                            }
                        }
                    }

                    // Row 3: Compact icon-only System Remote (Volume / Media / Slides)
                    if !isWatch && (device.capabilities.canVolume || device.capabilities.canMedia || device.capabilities.canSlides) {
                        HStack(spacing: 5) {
                            if device.capabilities.canVolume {
                                remoteIconChip("speaker.wave.1.fill", help: "Volume -10%") {
                                    Task { await constellation.sendVolume(delta: -10, targetDeviceKey: device.deviceKey) }
                                }
                                remoteIconChip(device.capabilities.isMuted == true ? "speaker.slash.fill" : "speaker.wave.2.fill", tint: device.capabilities.isMuted == true ? .red : .white.opacity(0.9), help: "Mute Toggle") {
                                    Task { await constellation.sendVolume(muted: "toggle", targetDeviceKey: device.deviceKey) }
                                }
                                remoteIconChip("speaker.wave.3.fill", help: "Volume +10%") {
                                    Task { await constellation.sendVolume(delta: 10, targetDeviceKey: device.deviceKey) }
                                }
                            }
                            if device.capabilities.canMedia {
                                remoteIconChip("backward.fill", help: "Previous Track") {
                                    Task { await constellation.sendMedia(op: "previous", targetDeviceKey: device.deviceKey) }
                                }
                                remoteIconChip("playpause.fill", help: "Play / Pause") {
                                    Task { await constellation.sendMedia(op: "play_pause", targetDeviceKey: device.deviceKey) }
                                }
                                remoteIconChip("forward.fill", help: "Next Track") {
                                    Task { await constellation.sendMedia(op: "next", targetDeviceKey: device.deviceKey) }
                                }
                            }
                            if device.capabilities.canSlides {
                                remoteIconChip("chevron.left.square.fill", help: "Previous Slide") {
                                    Task { await constellation.sendSlide(direction: "prev", targetDeviceKey: device.deviceKey) }
                                }
                                remoteIconChip("chevron.right.square.fill", help: "Next Slide") {
                                    Task { await constellation.sendSlide(direction: "next", targetDeviceKey: device.deviceKey) }
                                }
                            }
                            Spacer()
                        }
                    }

                    let supportsTorch = !isWatch && (device.capabilities.canTorch || device.platform == .ios || device.platform == .android)
                    let supportsShutter = !isWatch && (device.platform == .ios || device.platform == .android || device.capabilities.canCameraShutter)
                    if supportsShutter || supportsTorch {
                        HStack(spacing: 5) {
                            if supportsShutter {
                                remoteActionChip("Snap", icon: "camera.fill") {
                                    Task { await constellation.sendCameraShutter(op: "snap", delaySec: 0, targetDeviceKey: device.deviceKey) }
                                }
                                remoteActionChip("3s", icon: "timer") {
                                    Task { await constellation.sendCameraShutter(op: "snap", delaySec: 3, targetDeviceKey: device.deviceKey) }
                                }
                                remoteActionChip("Flip", icon: "arrow.triangle.2.circlepath.camera.fill") {
                                    Task { await constellation.sendCameraShutter(op: "flip", delaySec: 0, targetDeviceKey: device.deviceKey) }
                                }
                            }
                            if supportsTorch {
                                let lit = device.capabilities.torchOn == true
                                Button {
                                    NSHapticFeedbackManager.defaultPerformer.perform(.generic, performanceTime: .now)
                                    Task { await constellation.sendTorchToggle(mode: "toggle", targetDeviceKey: device.deviceKey) }
                                } label: {
                                    Label(lit ? "Torch ON" : "Torch", systemImage: lit ? "flashlight.on.fill" : "flashlight.off.fill")
                                        .font(.system(size: 10, weight: .bold))
                                        .lineLimit(1)
                                        .foregroundColor(lit ? .yellow : .white.opacity(0.88))
                                        .padding(.horizontal, 8)
                                        .padding(.vertical, 4)
                                        .background((lit ? Color.yellow.opacity(0.24) : Color.white.opacity(0.10)), in: Capsule())
                                }
                                .buttonStyle(.plain)
                                .fixedSize(horizontal: true, vertical: false)
                            }
                            Spacer()
                        }
                    }

                    if !isWatch && (device.capabilities.canShortcuts || device.platform == .macos || device.platform == .ios) {
                        let presets = device.platform == .macos ? ["Lock Mac", "Play Pause", "Focus"] : ["Focus", "Low Power", "Home"]
                        VStack(alignment: .leading, spacing: 5) {
                            HStack(spacing: 5) {
                                Image(systemName: "bolt.square.fill")
                                    .font(.system(size: 10, weight: .bold))
                                    .foregroundColor(ThemeColors.accentCyan)
                                ForEach(presets, id: \.self) { name in
                                    remoteActionChip(name) {
                                        Task { await constellation.sendShortcut(name: name, targetDeviceKey: device.deviceKey) }
                                    }
                                }
                                Spacer()
                            }
                            HStack(spacing: 5) {
                                TextField("Shortcut name...", text: $shortcutInput)
                                    .textFieldStyle(.plain)
                                    .font(.system(size: 10.5))
                                    .foregroundColor(.white)
                                    .padding(.horizontal, 7)
                                    .padding(.vertical, 4)
                                    .background(Color.white.opacity(0.08), in: RoundedRectangle(cornerRadius: 7))
                                    .onSubmit {
                                        let s = shortcutInput
                                        shortcutInput = ""
                                        Task { await constellation.sendShortcut(name: s, targetDeviceKey: device.deviceKey) }
                                    }
                                Button("Run") {
                                    let s = shortcutInput
                                    shortcutInput = ""
                                    NSHapticFeedbackManager.defaultPerformer.perform(.generic, performanceTime: .now)
                                    Task { await constellation.sendShortcut(name: s, targetDeviceKey: device.deviceKey) }
                                }
                                .font(.system(size: 10, weight: .bold))
                                .lineLimit(1)
                                .foregroundColor(ThemeColors.accentCyan)
                                .padding(.horizontal, 8)
                                .padding(.vertical, 4)
                                .background(ThemeColors.accentCyan.opacity(0.16), in: Capsule())
                                .buttonStyle(.plain)
                                .fixedSize(horizontal: true, vertical: false)
                            }
                        }
                    }

                    if device.platform == .windows || device.capabilities.canAiOffload {
                        VStack(alignment: .leading, spacing: 5) {
                            HStack(spacing: 5) {
                                Image(systemName: "cpu")
                                    .font(.system(size: 10, weight: .bold))
                                    .foregroundColor(.purple)
                                Text("Ask Win11 AI (NPU)")
                                    .font(.system(size: 10, weight: .bold))
                                    .foregroundColor(.white.opacity(0.82))
                                Spacer()
                                if constellation.isAiOffloadPending {
                                    ProgressView()
                                        .controlSize(.mini)
                                } else {
                                    remoteActionChip("Summarize Clip") {
                                        let clip = (NSPasteboard.general.string(forType: .string) ?? "").trimmingCharacters(in: .whitespacesAndNewlines)
                                        guard !clip.isEmpty else {
                                            constellation.reportLocalNotice("Clipboard is empty", isError: true)
                                            return
                                        }
                                        Task {
                                            await constellation.sendAiOffload(
                                                prompt: "Summarize concisely:\n\(clip)",
                                                mode: "summarize",
                                                targetDeviceKey: device.deviceKey
                                            )
                                        }
                                    }
                                }
                            }
                            HStack(spacing: 5) {
                                TextField("Prompt Windows 11 Phi-Silica...", text: $aiPromptText)
                                    .textFieldStyle(.plain)
                                    .font(.system(size: 11))
                                    .foregroundColor(.white)
                                    .padding(.horizontal, 8)
                                    .padding(.vertical, 5)
                                    .background(Color.white.opacity(0.08), in: RoundedRectangle(cornerRadius: 8))
                                    .onSubmit {
                                        let q = aiPromptText
                                        aiPromptText = ""
                                        Task { await constellation.sendAiOffload(prompt: q, mode: "brief", targetDeviceKey: device.deviceKey) }
                                    }

                                Button("Ask") {
                                    let q = aiPromptText
                                    aiPromptText = ""
                                    NSHapticFeedbackManager.defaultPerformer.perform(.generic, performanceTime: .now)
                                    Task { await constellation.sendAiOffload(prompt: q, mode: "brief", targetDeviceKey: device.deviceKey) }
                                }
                                .font(.system(size: 10, weight: .bold))
                                .foregroundColor(.white)
                                .padding(.horizontal, 9)
                                .padding(.vertical, 5)
                                .background(Color.purple.opacity(0.35), in: Capsule())
                                .buttonStyle(.plain)
                            }
                        }
                        .padding(7)
                        .background(Color.purple.opacity(0.10), in: RoundedRectangle(cornerRadius: 9))
                    }
                }
                .padding(.top, 2)
            }
        }
        .padding(9)
        .background {
            if isLcars {
                UnevenRoundedRectangle(topLeadingRadius: 14, bottomLeadingRadius: 14, bottomTrailingRadius: 4, topTrailingRadius: 4)
                    .fill(isSelected ? p.surfaceElevated : p.surface)
                    .overlay(
                        UnevenRoundedRectangle(topLeadingRadius: 14, bottomLeadingRadius: 14, bottomTrailingRadius: 4, topTrailingRadius: 4)
                            .strokeBorder(isSelected ? p.primary : p.borderSubtle, lineWidth: isSelected ? 1.5 : 1)
                    )
            } else {
                RoundedRectangle(cornerRadius: 11)
                    .fill(isSelected ? Color.white.opacity(0.11) : Color.white.opacity(0.05))
                    .overlay(
                        RoundedRectangle(cornerRadius: 11)
                            .strokeBorder(isSelected ? ThemeColors.accentCyan.opacity(0.45) : Color.white.opacity(0.08), lineWidth: 1)
                    )
            }
        }
        .contentShape(Rectangle())
        .onTapGesture {
            guard !device.isLocalDevice else { return }
            LCARSSoundEngine.shared.play(.scan)
            withAnimation(.easeInOut(duration: 0.18)) {
                selectedTargetKey = (selectedTargetKey == device.deviceKey) ? nil : device.deviceKey
            }
        }
    }

    private func screenDirectorButton(device: OrbitConstellationDevice, title: String, module: String, icon: String) -> some View {
        Button {
            NSHapticFeedbackManager.defaultPerformer.perform(.generic, performanceTime: .now)
            Task { await constellation.sendScreenDirector(module: module, targetDeviceKey: device.deviceKey) }
        } label: {
            HStack(spacing: 4) {
                Image(systemName: icon)
                    .font(.system(size: 9.5, weight: .semibold))
                Text(title)
                    .font(.system(size: 10, weight: .semibold))
                    .lineLimit(1)
            }
            .foregroundColor(.white.opacity(0.9))
            .frame(maxWidth: .infinity)
            .padding(.horizontal, 6)
            .padding(.vertical, 5)
            .background(Color.white.opacity(0.09), in: RoundedRectangle(cornerRadius: 8))
        }
        .buttonStyle(.plain)
    }

    private func remoteIconChip(_ systemImage: String, tint: Color = .white.opacity(0.9), help: String, action: @escaping () -> Void) -> some View {
        let isLcars = settingsService.settings.uiSkin.isLcars
        let p = ThemeColors.lcarsPalette
        return Button {
            LCARSSoundEngine.shared.play(.tap)
            NSHapticFeedbackManager.defaultPerformer.perform(.generic, performanceTime: .now)
            action()
        } label: {
            Image(systemName: systemImage)
                .font(.system(size: 11, weight: .semibold))
                .foregroundColor(isLcars ? p.primary : tint)
                .frame(width: 28, height: 24)
                .background(isLcars ? p.surfaceElevated : Color.white.opacity(0.10), in: Capsule())
                .overlay(Capsule().strokeBorder(isLcars ? p.primary.opacity(0.45) : Color.clear, lineWidth: 1))
        }
        .buttonStyle(.plain)
        .help(help)
    }

    private func remoteActionChip(_ title: String, icon: String? = nil, action: @escaping () -> Void) -> some View {
        let isLcars = settingsService.settings.uiSkin.isLcars
        let p = ThemeColors.lcarsPalette
        return Button {
            LCARSSoundEngine.shared.play(.engage)
            NSHapticFeedbackManager.defaultPerformer.perform(.generic, performanceTime: .now)
            action()
        } label: {
            HStack(spacing: 3) {
                if let icon {
                    Image(systemName: icon)
                        .font(.system(size: 9.5, weight: .semibold))
                }
                Text(isLcars ? title.uppercased() : title)
                    .font(isLcars ? .lcars(size: 10.5, weight: .bold) : .system(size: 10, weight: .semibold))
                    .lineLimit(1)
            }
            .foregroundColor(isLcars ? p.textOnPill : .white.opacity(0.9))
            .padding(.horizontal, 8)
            .padding(.vertical, 4)
            .background(isLcars ? p.secondary : Color.white.opacity(0.10), in: Capsule())
        }
        .buttonStyle(.plain)
        .fixedSize(horizontal: true, vertical: false)
    }

    private func aiResultCard(_ res: OrbitAiOffloadResult) -> some View {
        VStack(alignment: .leading, spacing: 5) {
            HStack(spacing: 6) {
                Image(systemName: "cpu.fill")
                    .font(.system(size: 10, weight: .bold))
                    .foregroundColor(.purple)
                Text("\(res.sourceDeviceName) · \(res.engine)")
                    .font(.system(size: 10, weight: .bold))
                    .foregroundColor(.white)
                if res.latencyMs > 0 {
                    Text("\(res.latencyMs)ms")
                        .font(.system(size: 9.5, weight: .medium))
                        .foregroundColor(.white.opacity(0.55))
                }
                Spacer()
                Button("Copy") {
                    NSPasteboard.general.clearContents()
                    NSPasteboard.general.setString(res.text, forType: .string)
                    constellation.reportLocalNotice("Copied AI response")
                }
                .font(.system(size: 9.5, weight: .bold))
                .foregroundColor(ThemeColors.accentCyan)
                .buttonStyle(.plain)

                Button {
                    constellation.clearAiOffloadResult()
                } label: {
                    Image(systemName: "xmark")
                        .font(.system(size: 9, weight: .bold))
                        .foregroundColor(.white.opacity(0.55))
                }
                .buttonStyle(.plain)
            }
            ScrollView(.vertical, showsIndicators: true) {
                Text(res.text)
                    .font(.system(size: 11))
                    .foregroundColor(.white.opacity(0.92))
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .textSelection(.enabled)
            }
            .frame(maxHeight: 90)
        }
        .padding(9)
        .background(Color.purple.opacity(0.16), in: RoundedRectangle(cornerRadius: 10))
        .overlay(RoundedRectangle(cornerRadius: 10).strokeBorder(Color.purple.opacity(0.38), lineWidth: 1))
    }

    private var incomingDropsSection: some View {
        VStack(alignment: .leading, spacing: 6) {
            Text("INCOMING DROPS")
                .font(.system(size: 10, weight: .bold))
                .foregroundColor(.white.opacity(0.5))

            ForEach(constellation.incomingDrops.prefix(4)) { drop in
                let isBusy = constellation.downloadingDropIds.contains(drop.id)
                HStack(alignment: .center, spacing: 8) {
                    VStack(alignment: .leading, spacing: 2) {
                        HStack(spacing: 4) {
                            Text("\(drop.dropType.displayLabel) · \(drop.sourceDeviceName)")
                                .font(.system(size: 10, weight: .bold))
                                .foregroundColor(ThemeColors.accentCyan)
                            if drop.dropType == .file, let tr = drop.transport {
                                Text(tr.uppercased())
                                    .font(.system(size: 8.5, weight: .bold))
                                    .foregroundColor(tr == "lan" ? .green : .white.opacity(0.75))
                                    .padding(.horizontal, 4)
                                    .padding(.vertical, 1)
                                    .background((tr == "lan" ? Color.green : Color.white).opacity(0.14), in: Capsule())
                            }
                        }
                        Text(drop.displayPreview)
                            .font(.system(size: 11.5, weight: .medium))
                            .foregroundColor(.white)
                            .lineLimit(3)
                            .textSelection(.enabled)
                    }

                    Spacer(minLength: 4)

                    if drop.dropType == .file {
                        if isBusy {
                            ProgressView().controlSize(.small)
                        } else {
                            Button("Save") {
                                Task { await saveDownloadedFile(drop, openAfter: false) }
                            }
                            .font(.system(size: 10.5, weight: .semibold))
                            .buttonStyle(.plain)
                            .foregroundColor(ThemeColors.accentCyan)

                            Button("Open") {
                                Task { await saveDownloadedFile(drop, openAfter: true) }
                            }
                            .font(.system(size: 10.5, weight: .semibold))
                            .buttonStyle(.plain)
                            .foregroundColor(ThemeColors.accentBlue)
                        }
                    } else if let url = drop.url, !url.isEmpty {
                        Button("Open") {
                            PrismStore.shared.requestOpenInPrism(url: url, title: drop.title, openInNewTab: true)
                            onSelectModule?(.prism)
                            Task { await constellation.consumeDrop(drop) }
                        }
                        .font(.system(size: 10.5, weight: .semibold))
                        .buttonStyle(.plain)
                        .foregroundColor(ThemeColors.accentBlue)
                    } else if let text = drop.contentText, !text.isEmpty {
                        Button("Copy") {
                            NSPasteboard.general.clearContents()
                            NSPasteboard.general.setString(text, forType: .string)
                            Task { await constellation.consumeDrop(drop) }
                        }
                        .font(.system(size: 10.5, weight: .semibold))
                        .buttonStyle(.plain)
                        .foregroundColor(ThemeColors.accentCyan)
                    }

                    Button {
                        Task { await constellation.consumeDrop(drop) }
                    } label: {
                        Image(systemName: "xmark")
                            .font(.system(size: 10, weight: .bold))
                            .foregroundColor(.white.opacity(0.5))
                    }
                    .buttonStyle(.plain)
                }
                .padding(8)
                .background(Color.white.opacity(0.06), in: RoundedRectangle(cornerRadius: 9))
            }
        }
    }

    private var isSelectedTargetWatch: Bool {
        guard let key = selectedTargetKey,
              let dev = constellation.devices.first(where: { $0.deviceKey == key }) else { return false }
        return dev.platform == .watchos || dev.platform == .wearos
    }

    private var quickDropComposer: some View {
        VStack(alignment: .leading, spacing: 6) {
            if let pct = constellation.uploadingFileProgress {
                HStack(spacing: 6) {
                    ProgressView(value: pct).tint(ThemeColors.accentCyan)
                    Text("Sending file...")
                        .font(.system(size: 10, weight: .medium))
                        .foregroundColor(.white.opacity(0.7))
                }
            }
            HStack(spacing: 6) {
                Button {
                    pickAndSendFile()
                } label: {
                    Image(systemName: "paperclip.circle.fill")
                        .font(.system(size: 18))
                        .foregroundColor(isSelectedTargetWatch ? .white.opacity(0.25) : ThemeColors.accentCyan)
                }
                .buttonStyle(.plain)
                .disabled(isSelectedTargetWatch || constellation.uploadingFileProgress != nil)
                .help(isSelectedTargetWatch ? "Watches accept text/URL drops only" : "Send file (LAN 0-egress up to 250 MB / Cloud 25 MB)")

                TextField("Send quick drop or URL...", text: $quickDropText)
                    .textFieldStyle(.plain)
                    .font(.system(size: 11.5))
                    .padding(.horizontal, 10)
                    .padding(.vertical, 6)
                    .background(Color.white.opacity(0.07), in: Capsule())
                    .onSubmit { sendComposerDrop() }

                Button {
                    sendComposerDrop()
                } label: {
                    Image(systemName: "arrow.up.circle.fill")
                        .font(.system(size: 18))
                        .foregroundColor(quickDropText.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty ? .white.opacity(0.3) : ThemeColors.accentCyan)
                }
                .buttonStyle(.plain)
                .disabled(quickDropText.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty)
            }
        }
    }

    private func pickAndSendFile() {
        let panel = NSOpenPanel()
        panel.canChooseFiles = true
        panel.canChooseDirectories = false
        panel.allowsMultipleSelection = false
        panel.prompt = "Send via Orbit"
        if panel.runModal() == .OK, let url = panel.url {
            Task {
                await constellation.sendFileDrop(fileURL: url, targetDeviceKey: selectedTargetKey)
            }
        }
    }

    private func saveDownloadedFile(_ drop: OrbitDropItem, openAfter: Bool) async {
        do {
            let localTemp = try await constellation.downloadFileDrop(drop)
            if openAfter {
                NSWorkspace.shared.open(localTemp)
                await constellation.consumeDrop(drop)
            } else {
                let save = NSSavePanel()
                save.nameFieldStringValue = drop.fileName ?? localTemp.lastPathComponent
                if save.runModal() == .OK, let dest = save.url {
                    if FileManager.default.fileExists(atPath: dest.path) {
                        try? FileManager.default.removeItem(at: dest)
                    }
                    try FileManager.default.copyItem(at: localTemp, to: dest)
                    constellation.reportLocalNotice("Saved \(dest.lastPathComponent)")
                    await constellation.consumeDrop(drop)
                }
            }
        } catch {
            constellation.reportLocalNotice(error.localizedDescription, isError: true)
        }
    }

    private func sendComposerDrop() {
        let trimmed = quickDropText.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmed.isEmpty else { return }
        quickDropText = ""
        let isUrl = trimmed.lowercased().hasPrefix("http://") || trimmed.lowercased().hasPrefix("https://")
        Task {
            await constellation.sendDrop(
                text: isUrl ? nil : trimmed,
                url: isUrl ? trimmed : nil,
                title: nil,
                type: isUrl ? .link : .quickNote,
                targetDeviceKey: selectedTargetKey
            )
        }
    }

    private var onlineCount: Int {
        constellation.devices.filter(\.isOnline).count
    }

    private func stateColor(_ state: OrbitActivityState, online: Bool) -> Color {
        guard online else { return Color.gray }
        switch state {
        case .active: return Color.green
        case .idle: return Color.orange
        case .locked: return Color.yellow
        case .background: return Color.cyan
        case .offline: return Color.gray
        }
    }
}
