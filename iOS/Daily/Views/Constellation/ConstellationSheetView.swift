import SwiftUI
import UIKit
import AVFoundation
import UniformTypeIdentifiers
import DailyCore

public struct ConstellationSheetView: View {
    @Environment(\.dismiss) private var dismiss
    @Environment(\.horizontalSizeClass) private var horizontalSizeClass
    @ObservedObject private var constellation = OrbitConstellationService.shared
    @ObservedObject private var settingsService = SettingsService.shared

    @State private var selectedTargetKey: String? = nil
    @State private var quickDropText: String = ""
    @State private var aiPromptText: String = ""
    @State private var shortcutInput: String = ""
    @State private var showLocalCamera: Bool = false
    @State private var showFileImporter: Bool = false
    @State private var shareFileURL: URL? = nil
    @State private var beamableTab: (url: String, title: String)? = nil
    @State private var recentActionBadge: String? = nil

    public var onSelectModule: ((NavigationTab) -> Void)?

    public init(onSelectModule: ((NavigationTab) -> Void)? = nil) {
        self.onSelectModule = onSelectModule
    }

    private func triggerHaptic() {
        if settingsService.settings.hapticsEnabled {
            UIImpactFeedbackGenerator(style: .medium).impactOccurred()
        }
    }

    private func triggerSuccessHaptic() {
        if settingsService.settings.hapticsEnabled {
            UINotificationFeedbackGenerator().notificationOccurred(.success)
        }
    }

    private func triggerWarningHaptic() {
        if settingsService.settings.hapticsEnabled {
            UINotificationFeedbackGenerator().notificationOccurred(.warning)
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
            try? await Task.sleep(nanoseconds: 1_600_000_000)
            if recentActionBadge == key { recentActionBadge = nil }
        }
    }

    public var body: some View {
        NavigationStack {
            ZStack {
                LinearGradient(
                    stops: [
                        .init(color: ThemeColors.bgStop0, location: 0.0),
                        .init(color: ThemeColors.bgStop2, location: 0.55),
                        .init(color: ThemeColors.bgStop3, location: 1.0)
                    ],
                    startPoint: .top,
                    endPoint: .bottom
                )
                .ignoresSafeArea()

                if horizontalSizeClass == .regular {
                    HStack(spacing: 16) {
                        ScrollView(.vertical, showsIndicators: false) {
                            VStack(alignment: .leading, spacing: 14) {
                                if let status = constellation.lastAckToast, !status.isEmpty {
                                    inlineStatusBanner(status)
                                }
                                targetIndicatorBar
                                globalContinuityBar
                                if let aiResult = constellation.lastAiOffloadResult {
                                    aiResultCard(aiResult)
                                }
                                fleetListSection
                            }
                            .padding(18)
                        }
                        .frame(maxWidth: .infinity)

                        Divider().overlay(Color.white.opacity(0.1))

                        ScrollView(.vertical, showsIndicators: false) {
                            VStack(alignment: .leading, spacing: 14) {
                                targetControlDeck
                                incomingDropsSection
                                quickDropComposer
                            }
                            .padding(18)
                        }
                        .frame(maxWidth: .infinity)
                    }
                } else {
                    ScrollView(.vertical, showsIndicators: false) {
                        VStack(alignment: .leading, spacing: 14) {
                            if let status = constellation.lastAckToast, !status.isEmpty {
                                inlineStatusBanner(status)
                            }
                            targetIndicatorBar
                            globalContinuityBar
                            if let aiResult = constellation.lastAiOffloadResult {
                                aiResultCard(aiResult)
                            }
                            fleetListSection
                            if selectedTargetDevice != nil {
                                targetControlDeck
                            }
                            if !constellation.incomingDrops.isEmpty {
                                incomingDropsSection
                            }
                            quickDropComposer
                        }
                        .padding(18)
                    }
                }
            }
            .onAppear {
                refreshBeamableTab()
                Task { await constellation.refreshFleetAndDrops() }
            }
            .fullScreenCover(isPresented: $showLocalCamera) {
                OrbitRemoteCameraView(request: nil) {
                    showLocalCamera = false
                }
            }
            .fileImporter(
                isPresented: $showFileImporter,
                allowedContentTypes: [.item],
                allowsMultipleSelection: false
            ) { result in
                if case .success(let urls) = result, let picked = urls.first {
                    Task {
                        await constellation.sendFileDrop(fileURL: picked, targetDeviceKey: selectedTargetKey)
                    }
                }
            }
            .sheet(isPresented: Binding(
                get: { shareFileURL != nil },
                set: { if !$0 { shareFileURL = nil } }
            )) {
                if let url = shareFileURL {
                    OrbitShareActivitySheet(activityItems: [url])
                }
            }
            .navigationTitle("Orbit Constellation")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .topBarLeading) {
                    HStack(spacing: 10) {
                        Button {
                            triggerHaptic()
                            Task { await constellation.refreshFleetAndDrops() }
                        } label: {
                            Image(systemName: "arrow.clockwise")
                                .foregroundColor(ThemeColors.accentCyan)
                        }
                        Button {
                            triggerHaptic()
                            let next = !constellation.lanFastLaneEnabled
                            Task { await constellation.setLanFastLaneEnabled(next) }
                        } label: {
                            let lanOn = constellation.lanFastLaneEnabled
                            HStack(spacing: 4) {
                                Image(systemName: lanOn ? "bolt.horizontal.fill" : "bolt.horizontal")
                                    .font(.system(size: 11, weight: .bold))
                                Text(lanOn ? "LAN \(constellation.lanPeerCount)" : "LAN")
                                    .font(.system(size: 11, weight: .bold))
                            }
                            .foregroundColor(lanOn ? .green : .white.opacity(0.65))
                        }
                    }
                }
                ToolbarItem(placement: .topBarTrailing) {
                    Button("Done") { dismiss() }
                        .fontWeight(.semibold)
                        .foregroundColor(ThemeColors.accentCyan)
                }
            }
        }
    }

    private func inlineStatusBanner(_ message: String) -> some View {
        let isErr = constellation.lastStatusIsError
        let tint: Color = isErr ? .orange : .green
        return HStack(spacing: 10) {
            Image(systemName: isErr ? "exclamationmark.triangle.fill" : "checkmark.circle.fill")
                .font(.system(size: 14, weight: .bold))
                .foregroundColor(tint)
            Text(message)
                .font(.system(size: 12.5, weight: .semibold))
                .foregroundColor(.white)
                .fixedSize(horizontal: false, vertical: true)
            Spacer(minLength: 4)
            Button {
                constellation.clearAckToast()
            } label: {
                Image(systemName: "xmark.circle.fill")
                    .font(.system(size: 14))
                    .foregroundColor(.white.opacity(0.55))
            }
            .buttonStyle(.plain)
        }
        .padding(.horizontal, 12)
        .padding(.vertical, 10)
        .background(tint.opacity(0.16), in: RoundedRectangle(cornerRadius: 12))
        .overlay(RoundedRectangle(cornerRadius: 12).strokeBorder(tint.opacity(0.38), lineWidth: 1))
    }

    private var targetIndicatorBar: some View {
        let remoteOnline = constellation.devices.filter { !$0.isLocalDevice && $0.isOnline }.count
        return HStack(spacing: 8) {
            Image(systemName: selectedTargetDevice?.platform.sfSymbolName ?? "dot.radiowaves.left.and.right")
                .font(.system(size: 11.5, weight: .semibold))
                .foregroundColor(ThemeColors.accentCyan)
            if let target = selectedTargetDevice {
                Text("Target: \(target.displayName)")
                    .font(.system(size: 12, weight: .semibold))
                    .foregroundColor(.white)
                Spacer()
                Button("All Fleet") {
                    triggerHaptic()
                    withAnimation(.easeInOut(duration: 0.18)) { selectedTargetKey = nil }
                }
                .font(.system(size: 11, weight: .bold))
                .foregroundColor(ThemeColors.accentCyan)
            } else {
                Text(remoteOnline > 0 ? "Target: All Fleet (\(remoteOnline) online)" : "Target: 24h Drop Inbox (no remote device online)")
                    .font(.system(size: 12, weight: .medium))
                    .foregroundColor(.white.opacity(0.75))
                Spacer()
            }
        }
        .padding(.horizontal, 12)
        .padding(.vertical, 8)
        .background(Color.white.opacity(0.06), in: RoundedRectangle(cornerRadius: 10))
    }

    private var selectedTargetDevice: OrbitConstellationDevice? {
        guard let key = selectedTargetKey else { return nil }
        return constellation.devices.first(where: { $0.deviceKey == key && !$0.isLocalDevice })
    }

    private var globalContinuityBar: some View {
        ScrollView(.horizontal, showsIndicators: false) {
            HStack(spacing: 8) {
                let isVeiled = settingsService.settings.loreenVeilEnabled
                Button {
                    triggerHaptic()
                    Task { await constellation.broadcastLoreenVeilAll(enabled: !isVeiled) }
                } label: {
                    Label(isVeiled ? "Veil Active (All)" : "Loreen Veil All", systemImage: isVeiled ? "eye.slash.fill" : "eye.fill")
                        .font(.system(size: 12, weight: .semibold))
                        .foregroundColor(isVeiled ? ThemeColors.accentCyan : .white)
                        .padding(.horizontal, 12)
                        .padding(.vertical, 8)
                        .background((isVeiled ? ThemeColors.accentCyan : Color.white).opacity(0.14), in: Capsule())
                        .overlay(Capsule().strokeBorder((isVeiled ? ThemeColors.accentCyan : Color.white).opacity(0.28), lineWidth: 1))
                }
                .buttonStyle(.plain)

                Button {
                    let textClip = UIPasteboard.general.string?.trimmingCharacters(in: .whitespacesAndNewlines) ?? ""
                    let urlClip = UIPasteboard.general.url?.absoluteString.trimmingCharacters(in: .whitespacesAndNewlines) ?? ""
                    let clip = !textClip.isEmpty ? textClip : urlClip
                    guard !clip.isEmpty else {
                        triggerWarningHaptic()
                        constellation.reportLocalNotice("Clipboard is empty — copy text or a link first", isError: true)
                        return
                    }
                    triggerSuccessHaptic()
                    flashActionBadge("clip")
                    let isUrl = clip.lowercased().hasPrefix("http://") || clip.lowercased().hasPrefix("https://")
                    Task {
                        await constellation.sendDrop(
                            text: isUrl ? nil : clip,
                            url: isUrl ? clip : nil,
                            title: nil,
                            type: isUrl ? .link : .clipboardText,
                            targetDeviceKey: selectedTargetKey
                        )
                    }
                } label: {
                    let isDone = recentActionBadge == "clip"
                    Label(isDone ? "Dropped" : "Drop Clipboard", systemImage: isDone ? "checkmark.circle.fill" : "doc.on.clipboard")
                        .font(.system(size: 12, weight: .semibold))
                        .foregroundColor(isDone ? .green : .white)
                        .padding(.horizontal, 12)
                        .padding(.vertical, 8)
                        .background((isDone ? Color.green : Color.white).opacity(isDone ? 0.22 : 0.11), in: Capsule())
                }
                .buttonStyle(.plain)

                Button {
                    guard let tab = beamableTab else {
                        triggerWarningHaptic()
                        constellation.reportLocalNotice("Open a non-private page in Prism to beam it", isError: true)
                        return
                    }
                    triggerSuccessHaptic()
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
                    Label(isDone ? "Beamed" : "Beam Tab", systemImage: isDone ? "checkmark.circle.fill" : "paperplane.fill")
                        .font(.system(size: 12, weight: .semibold))
                        .foregroundColor(isDone ? .green : (beamableTab != nil ? ThemeColors.accentBlue : .white.opacity(0.45)))
                        .padding(.horizontal, 12)
                        .padding(.vertical, 8)
                        .background((isDone ? Color.green : ThemeColors.accentBlue).opacity(beamableTab != nil ? 0.18 : 0.07), in: Capsule())
                }
                .buttonStyle(.plain)

                Button {
                    triggerHaptic()
                    let nextActive = constellation.activeBreathingSession == nil
                    Task { await constellation.sendSyncedBreathing(active: nextActive) }
                } label: {
                    let breathing = constellation.activeBreathingSession != nil
                    Label(breathing ? "Stop Breath" : "Breathe Live", systemImage: "wind")
                        .font(.system(size: 12, weight: .semibold))
                        .foregroundColor(breathing ? .orange : ThemeColors.accentCyan)
                        .padding(.horizontal, 12)
                        .padding(.vertical, 8)
                        .background((breathing ? Color.orange : ThemeColors.accentCyan).opacity(0.16), in: Capsule())
                }
                .buttonStyle(.plain)

                Button {
                    triggerHaptic()
                    let next = !constellation.lanFastLaneEnabled
                    Task { await constellation.setLanFastLaneEnabled(next) }
                } label: {
                    let lanOn = constellation.lanFastLaneEnabled
                    Label(lanOn ? "LAN · \(constellation.lanPeerCount)" : "LAN Off", systemImage: lanOn ? "bolt.horizontal.fill" : "bolt.horizontal")
                        .font(.system(size: 12, weight: .semibold))
                        .foregroundColor(lanOn ? .green : .white.opacity(0.75))
                        .padding(.horizontal, 12)
                        .padding(.vertical, 8)
                        .background((lanOn ? Color.green : Color.white).opacity(lanOn ? 0.18 : 0.09), in: Capsule())
                }
                .buttonStyle(.plain)

                Button {
                    triggerHaptic()
                    showLocalCamera = true
                } label: {
                    Label("Camera", systemImage: "camera.fill")
                        .font(.system(size: 12, weight: .semibold))
                        .foregroundColor(.white)
                        .padding(.horizontal, 12)
                        .padding(.vertical, 8)
                        .background(Color.white.opacity(0.11), in: Capsule())
                }
                .buttonStyle(.plain)
            }
        }
    }

    private var fleetListSection: some View {
        VStack(alignment: .leading, spacing: 8) {
            HStack {
                Text("FLEET PRESENCE")
                    .font(.system(size: 11, weight: .bold))
                    .foregroundColor(.white.opacity(0.55))
                Spacer()
                Text(constellation.isConnected ? "Mesh Live" : "Connecting...")
                    .font(.system(size: 11, weight: .semibold))
                    .foregroundColor(constellation.isConnected ? .green : .orange)
            }

            ForEach(constellation.devices) { device in
                let isSelected = selectedTargetKey == device.deviceKey
                HStack(spacing: 12) {
                    ZStack(alignment: .bottomTrailing) {
                        Image(systemName: device.platform.sfSymbolName)
                            .font(.system(size: 16, weight: .semibold))
                            .foregroundColor(device.isOnline ? .white : .white.opacity(0.45))
                            .frame(width: 36, height: 36)
                            .background(Color.white.opacity(0.09), in: RoundedRectangle(cornerRadius: 10))

                        Circle()
                            .fill(stateColor(device.state, online: device.isOnline))
                            .frame(width: 9, height: 9)
                            .overlay(Circle().stroke(Color.black.opacity(0.85), lineWidth: 1.5))
                            .offset(x: 2, y: 2)
                    }

                    VStack(alignment: .leading, spacing: 3) {
                        HStack(spacing: 6) {
                            Text(device.displayName)
                                .font(.system(size: 14, weight: .semibold))
                                .foregroundColor(.white)
                                .lineLimit(1)
                            if device.isLocalDevice {
                                Text("THIS")
                                    .font(.system(size: 9, weight: .bold))
                                    .foregroundColor(ThemeColors.accentCyan)
                                    .padding(.horizontal, 6)
                                    .padding(.vertical, 2)
                                    .background(ThemeColors.accentCyan.opacity(0.16), in: Capsule())
                            }
                            if device.loreenVeil {
                                Image(systemName: "eye.slash.fill")
                                    .font(.system(size: 10))
                                    .foregroundColor(ThemeColors.accentCyan)
                            }
                        }

                        HStack(spacing: 6) {
                            Text(device.isOnline ? device.state.displayLabel : "Offline")
                                .foregroundColor(stateColor(device.state, online: device.isOnline))
                            if let mod = device.activeModule, device.isOnline {
                                Text("· \(mod.capitalized)")
                                    .foregroundColor(.white.opacity(0.65))
                            }
                            if let handoff = device.handoff {
                                Text("· \(handoff.title)")
                                    .foregroundColor(ThemeColors.accentBlue)
                                    .lineLimit(1)
                            }
                        }
                        .font(.system(size: 11.5, weight: .medium))
                    }

                    Spacer()

                    if let bat = device.batteryPct {
                        HStack(spacing: 3) {
                            if device.batteryState == .charging {
                                Image(systemName: "bolt.fill")
                                    .font(.system(size: 10))
                                    .foregroundColor(.green)
                            }
                            Text("\(bat)%")
                                .font(.system(size: 12, weight: .bold, design: .rounded))
                                .foregroundColor(bat <= 15 ? .red : .white.opacity(0.8))
                        }
                    }
                }
                .padding(12)
                .background(
                    RoundedRectangle(cornerRadius: 14)
                        .fill(isSelected ? Color.white.opacity(0.12) : Color.white.opacity(0.06))
                        .overlay(
                            RoundedRectangle(cornerRadius: 14)
                                .strokeBorder(isSelected ? ThemeColors.accentCyan.opacity(0.5) : Color.white.opacity(0.08), lineWidth: 1)
                        )
                )
                .contentShape(Rectangle())
                .onTapGesture {
                    guard !device.isLocalDevice else { return }
                    triggerHaptic()
                    withAnimation(.easeInOut(duration: 0.18)) {
                        selectedTargetKey = (selectedTargetKey == device.deviceKey) ? nil : device.deviceKey
                    }
                }
            }
        }
    }

    @ViewBuilder
    private var targetControlDeck: some View {
        if let device = selectedTargetDevice {
            let isWatch = (device.platform == .watchos || device.platform == .wearos)
            VStack(alignment: .leading, spacing: 10) {
                Text("DIRECT \(device.displayName.uppercased())")
                    .font(.system(size: 11, weight: .bold))
                    .foregroundColor(.white.opacity(0.55))

                LazyVGrid(columns: [GridItem(.flexible()), GridItem(.flexible()), GridItem(.flexible())], spacing: 8) {
                    if device.capabilities.canFindRing {
                        Button {
                            triggerSuccessHaptic()
                            Task { await constellation.sendFindPing(targetDeviceKey: device.deviceKey) }
                        } label: {
                            Label("Ring", systemImage: "bell.and.waves.left.and.right.fill")
                                .font(.system(size: 11.5, weight: .semibold))
                                .foregroundColor(.orange)
                                .frame(maxWidth: .infinity)
                                .padding(.vertical, 8)
                                .background(Color.orange.opacity(0.18), in: RoundedRectangle(cornerRadius: 10))
                        }
                        .buttonStyle(.plain)
                    }

                    if device.capabilities.canNudge {
                        Button {
                            triggerHaptic()
                            Task { await constellation.sendHapticNudge(targetDeviceKey: device.deviceKey) }
                        } label: {
                            Label("Nudge", systemImage: "waveform.path")
                                .font(.system(size: 11.5, weight: .semibold))
                                .foregroundColor(ThemeColors.accentBlue)
                                .frame(maxWidth: .infinity)
                                .padding(.vertical, 8)
                                .background(ThemeColors.accentBlue.opacity(0.16), in: RoundedRectangle(cornerRadius: 10))
                        }
                        .buttonStyle(.plain)
                    }

                    if !isWatch && device.capabilities.canScreenDirector {
                        directorChip(device: device, title: "Home", module: "dashboard", icon: "square.grid.2x2.fill")
                        directorChip(device: device, title: "Habits", module: "habits", icon: "sparkles")
                        directorChip(device: device, title: "Health", module: "health", icon: "heart.fill")
                        directorChip(device: device, title: "TagDoS", module: "tagdos", icon: "checklist")
                        directorChip(device: device, title: "Finances", module: "finances", icon: "dollarsign.circle.fill")
                        directorChip(device: device, title: "Weather", module: "weather", icon: "cloud.sun.fill")
                        directorChip(device: device, title: "Cosmos", module: "cosmos", icon: "moon.stars.fill")
                        directorChip(device: device, title: "News", module: "news", icon: "newspaper.fill")
                        directorChip(device: device, title: "Prism", module: "prism", icon: "safari.fill")
                        if device.platform == .windows {
                            directorChip(device: device, title: "Calendar", module: "calendar", icon: "calendar")
                        }
                    } else if isWatch {
                        directorChip(device: device, title: "Home", module: "dashboard", icon: "square.grid.2x2.fill")
                        directorChip(device: device, title: "Bubbles", module: "bubbles", icon: "drop.fill")
                        directorChip(device: device, title: "Smokes", module: "smokes", icon: "flame.fill")
                        directorChip(device: device, title: "TagDoS", module: "tagdos", icon: "checklist")
                        directorChip(device: device, title: "Pulse", module: "pulse", icon: "heart.fill")
                        directorChip(device: device, title: "Orbit", module: "orbit", icon: "chart.pie.fill")
                        directorChip(device: device, title: "Mesh", module: "constellation", icon: "dot.radiowaves.left.and.right")
                    }

                    if !isWatch && device.capabilities.canLoreenVeil {
                        Button {
                            triggerHaptic()
                            Task { await constellation.toggleLoreenVeilOnDevice(device.deviceKey, enabled: !device.loreenVeil) }
                        } label: {
                            Label(device.loreenVeil ? "Unveil" : "Veil", systemImage: device.loreenVeil ? "eye.fill" : "eye.slash")
                                .font(.system(size: 11.5, weight: .semibold))
                                .foregroundColor(ThemeColors.accentCyan)
                                .frame(maxWidth: .infinity)
                                .padding(.vertical, 8)
                                .background(ThemeColors.accentCyan.opacity(0.15), in: RoundedRectangle(cornerRadius: 10))
                        }
                        .buttonStyle(.plain)
                    }
                }

                if !isWatch && (device.capabilities.canVolume || device.capabilities.canMedia || device.capabilities.canSlides || device.capabilities.canLock) {
                    Text("SYSTEM REMOTE")
                        .font(.system(size: 10, weight: .bold))
                        .foregroundColor(.white.opacity(0.5))
                        .padding(.top, 4)

                    LazyVGrid(columns: [GridItem(.flexible()), GridItem(.flexible()), GridItem(.flexible())], spacing: 8) {
                        if device.capabilities.canVolume {
                            remoteChip(title: "Vol -10%", icon: "speaker.wave.1.fill") {
                                Task { await constellation.sendVolume(delta: -10, targetDeviceKey: device.deviceKey) }
                            }
                            remoteChip(title: "Mute", icon: "speaker.slash.fill") {
                                Task { await constellation.sendVolume(muted: "toggle", targetDeviceKey: device.deviceKey) }
                            }
                            remoteChip(title: "Vol +10%", icon: "speaker.wave.3.fill") {
                                Task { await constellation.sendVolume(delta: 10, targetDeviceKey: device.deviceKey) }
                            }
                        }
                        if device.capabilities.canMedia {
                            remoteChip(title: "Prev", icon: "backward.fill") {
                                Task { await constellation.sendMedia(op: "previous", targetDeviceKey: device.deviceKey) }
                            }
                            remoteChip(title: "Play/Pause", icon: "playpause.fill") {
                                Task { await constellation.sendMedia(op: "play_pause", targetDeviceKey: device.deviceKey) }
                            }
                            remoteChip(title: "Next", icon: "forward.fill") {
                                Task { await constellation.sendMedia(op: "next", targetDeviceKey: device.deviceKey) }
                            }
                        }
                        if device.capabilities.canSlides {
                            remoteChip(title: "Slide ◀", icon: "arrow.left.square.fill") {
                                Task { await constellation.sendSlide(direction: "prev", targetDeviceKey: device.deviceKey) }
                            }
                            remoteChip(title: "Slide ▶", icon: "arrow.right.square.fill") {
                                Task { await constellation.sendSlide(direction: "next", targetDeviceKey: device.deviceKey) }
                            }
                        }
                        if device.capabilities.canLock {
                            Button {
                                triggerWarningHaptic()
                                Task { await constellation.sendLockDevice(targetDeviceKey: device.deviceKey) }
                            } label: {
                                Label("Lock PC", systemImage: "lock.fill")
                                    .font(.system(size: 11.5, weight: .bold))
                                    .foregroundColor(.red)
                                    .frame(maxWidth: .infinity)
                                    .padding(.vertical, 8)
                                    .background(Color.red.opacity(0.18), in: RoundedRectangle(cornerRadius: 10))
                            }
                            .buttonStyle(.plain)
                        }
                    }
                }

                let supportsTorch = !isWatch && (device.capabilities.canTorch || device.platform == .ios || device.platform == .android)
                let supportsShutter = !isWatch && (device.capabilities.canCameraShutter || device.platform == .ios || device.platform == .android)
                if supportsShutter || supportsTorch {
                    Text("CAMERA & TORCH")
                        .font(.system(size: 10, weight: .bold))
                        .foregroundColor(.white.opacity(0.5))
                        .padding(.top, 4)

                    LazyVGrid(columns: [GridItem(.flexible()), GridItem(.flexible()), GridItem(.flexible())], spacing: 8) {
                        if supportsShutter {
                            remoteChip(title: "Snap Now", icon: "camera.fill") {
                                Task { await constellation.sendCameraShutter(op: "snap", delaySec: 0, targetDeviceKey: device.deviceKey) }
                            }
                            remoteChip(title: "Timer 3s", icon: "timer") {
                                Task { await constellation.sendCameraShutter(op: "snap", delaySec: 3, targetDeviceKey: device.deviceKey) }
                            }
                            remoteChip(title: "Flip Cam", icon: "arrow.triangle.2.circlepath.camera.fill") {
                                Task { await constellation.sendCameraShutter(op: "flip", delaySec: 0, targetDeviceKey: device.deviceKey) }
                            }
                        }
                        if supportsTorch {
                            let torchLit = device.capabilities.torchOn == true
                            Button {
                                triggerHaptic()
                                Task { await constellation.sendTorchToggle(mode: "toggle", targetDeviceKey: device.deviceKey) }
                            } label: {
                                Label(torchLit ? "Torch ON" : "Torch", systemImage: torchLit ? "flashlight.on.fill" : "flashlight.off.fill")
                                    .font(.system(size: 11, weight: .bold))
                                    .foregroundColor(torchLit ? Color.yellow : .white)
                                    .frame(maxWidth: .infinity)
                                    .padding(.vertical, 8)
                                    .background((torchLit ? Color.yellow.opacity(0.24) : Color.white.opacity(0.10)), in: RoundedRectangle(cornerRadius: 10))
                            }
                            .buttonStyle(.plain)
                        }
                    }
                }

                if !isWatch && (device.capabilities.canShortcuts || device.platform == .macos || device.platform == .ios) {
                    let presets = device.platform == .macos ? ["Lock Mac", "Play Pause", "Focus"] : ["Focus", "Low Power", "Home"]
                    VStack(alignment: .leading, spacing: 8) {
                        Label("APPLE SHORTCUTS", systemImage: "bolt.square.fill")
                            .font(.system(size: 10, weight: .bold))
                            .foregroundColor(ThemeColors.accentCyan)
                        HStack(spacing: 6) {
                            ForEach(presets, id: \.self) { name in
                                remoteChip(title: name, icon: "play.fill") {
                                    Task { await constellation.sendShortcut(name: name, targetDeviceKey: device.deviceKey) }
                                }
                            }
                        }
                        HStack(spacing: 8) {
                            TextField("Custom Shortcut name...", text: $shortcutInput)
                                .font(.system(size: 12.5))
                                .foregroundColor(.white)
                                .padding(.horizontal, 10)
                                .padding(.vertical, 7)
                                .background(Color.white.opacity(0.08), in: RoundedRectangle(cornerRadius: 10))
                                .submitLabel(.go)
                                .onSubmit {
                                    let s = shortcutInput
                                    shortcutInput = ""
                                    Task { await constellation.sendShortcut(name: s, targetDeviceKey: device.deviceKey) }
                                }
                            Button {
                                triggerHaptic()
                                let s = shortcutInput
                                shortcutInput = ""
                                Task { await constellation.sendShortcut(name: s, targetDeviceKey: device.deviceKey) }
                            } label: {
                                Image(systemName: "play.circle.fill")
                                    .font(.system(size: 20, weight: .semibold))
                                    .foregroundColor(ThemeColors.accentCyan)
                            }
                            .buttonStyle(.plain)
                        }
                    }
                    .padding(.top, 4)
                }

                if device.platform == .windows || device.capabilities.canAiOffload {
                    VStack(alignment: .leading, spacing: 8) {
                        HStack {
                            Label("Ask Win11 AI (NPU)", systemImage: "cpu")
                                .font(.system(size: 11, weight: .bold))
                                .foregroundColor(.purple)
                            Spacer()
                            if constellation.isAiOffloadPending {
                                ProgressView()
                                    .tint(.purple)
                                    .scaleEffect(0.8)
                            } else {
                                Button("Summarize Clip") {
                                    let textClip = UIPasteboard.general.string?.trimmingCharacters(in: .whitespacesAndNewlines) ?? ""
                                    guard !textClip.isEmpty else {
                                        triggerWarningHaptic()
                                        constellation.reportLocalNotice("Clipboard is empty", isError: true)
                                        return
                                    }
                                    triggerHaptic()
                                    Task {
                                        await constellation.sendAiOffload(
                                            prompt: "Summarize concisely:\n\(textClip)",
                                            mode: "summarize",
                                            targetDeviceKey: device.deviceKey
                                        )
                                    }
                                }
                                .font(.system(size: 10.5, weight: .bold))
                                .foregroundColor(.white)
                                .padding(.horizontal, 9)
                                .padding(.vertical, 5)
                                .background(Color.purple.opacity(0.28), in: Capsule())
                            }
                        }

                        HStack(spacing: 8) {
                            TextField("Ask Windows 11 Phi-Silica...", text: $aiPromptText)
                                .font(.system(size: 13))
                                .foregroundColor(.white)
                                .padding(.horizontal, 10)
                                .padding(.vertical, 8)
                                .background(Color.white.opacity(0.08), in: RoundedRectangle(cornerRadius: 10))
                                .submitLabel(.send)
                                .onSubmit {
                                    let q = aiPromptText
                                    aiPromptText = ""
                                    Task { await constellation.sendAiOffload(prompt: q, mode: "brief", targetDeviceKey: device.deviceKey) }
                                }

                            Button {
                                triggerHaptic()
                                let q = aiPromptText
                                aiPromptText = ""
                                Task { await constellation.sendAiOffload(prompt: q, mode: "brief", targetDeviceKey: device.deviceKey) }
                            } label: {
                                Image(systemName: "sparkles")
                                    .font(.system(size: 14, weight: .bold))
                                    .foregroundColor(.white)
                                    .frame(width: 34, height: 34)
                                    .background(Color.purple.opacity(0.45), in: Circle())
                            }
                            .buttonStyle(.plain)
                        }
                    }
                    .padding(10)
                    .background(Color.purple.opacity(0.11), in: RoundedRectangle(cornerRadius: 12))
                }
            }
            .padding(12)
            .background(Color.white.opacity(0.05), in: RoundedRectangle(cornerRadius: 14))
        } else {
            VStack(alignment: .leading, spacing: 6) {
                Text("CONTINUITY DECK")
                    .font(.system(size: 11, weight: .bold))
                    .foregroundColor(.white.opacity(0.55))
                Text("Tap any remote device to direct its screen, toggle Loreen Veil, or target a Prism Beam.")
                    .font(.system(size: 12.5))
                    .foregroundColor(.white.opacity(0.65))
            }
            .frame(maxWidth: .infinity, alignment: .leading)
            .padding(12)
            .background(Color.white.opacity(0.05), in: RoundedRectangle(cornerRadius: 14))
        }
    }

    private func directorChip(device: OrbitConstellationDevice, title: String, module: String, icon: String) -> some View {
        Button {
            triggerHaptic()
            Task { await constellation.sendScreenDirector(module: module, targetDeviceKey: device.deviceKey) }
        } label: {
            Label(title, systemImage: icon)
                .font(.system(size: 11, weight: .semibold))
                .foregroundColor(.white)
                .lineLimit(1)
                .minimumScaleFactor(0.8)
                .frame(maxWidth: .infinity)
                .padding(.horizontal, 6)
                .padding(.vertical, 8)
                .background(Color.white.opacity(0.10), in: RoundedRectangle(cornerRadius: 10))
        }
        .buttonStyle(.plain)
    }

    private func remoteChip(title: String, icon: String, action: @escaping () -> Void) -> some View {
        Button {
            triggerHaptic()
            action()
        } label: {
            Label(title, systemImage: icon)
                .font(.system(size: 11, weight: .semibold))
                .foregroundColor(.white)
                .lineLimit(1)
                .minimumScaleFactor(0.85)
                .frame(maxWidth: .infinity)
                .padding(.vertical, 8)
                .background(Color.white.opacity(0.10), in: RoundedRectangle(cornerRadius: 10))
        }
        .buttonStyle(.plain)
    }

    private func aiResultCard(_ res: OrbitAiOffloadResult) -> some View {
        VStack(alignment: .leading, spacing: 6) {
            HStack(spacing: 6) {
                Image(systemName: "cpu.fill")
                    .font(.system(size: 12, weight: .bold))
                    .foregroundColor(.purple)
                Text("\(res.sourceDeviceName) · \(res.engine)")
                    .font(.system(size: 12, weight: .bold))
                    .foregroundColor(.white)
                if res.latencyMs > 0 {
                    Text("\(res.latencyMs)ms")
                        .font(.system(size: 10.5))
                        .foregroundColor(.white.opacity(0.55))
                }
                Spacer()
                Button("Copy") {
                    UIPasteboard.general.string = res.text
                    constellation.reportLocalNotice("Copied AI response")
                }
                .font(.system(size: 11, weight: .bold))
                .foregroundColor(ThemeColors.accentCyan)
                Button {
                    constellation.clearAiOffloadResult()
                } label: {
                    Image(systemName: "xmark.circle.fill")
                        .font(.system(size: 13))
                        .foregroundColor(.white.opacity(0.55))
                }
                .buttonStyle(.plain)
            }
            Text(res.text)
                .font(.system(size: 12.5))
                .foregroundColor(.white.opacity(0.92))
                .textSelection(.enabled)
        }
        .padding(12)
        .background(Color.purple.opacity(0.16), in: RoundedRectangle(cornerRadius: 12))
        .overlay(RoundedRectangle(cornerRadius: 12).strokeBorder(Color.purple.opacity(0.38), lineWidth: 1))
    }

    private var incomingDropsSection: some View {
        VStack(alignment: .leading, spacing: 8) {
            Text("INCOMING DROPS")
                .font(.system(size: 11, weight: .bold))
                .foregroundColor(.white.opacity(0.55))

            if constellation.incomingDrops.isEmpty {
                Text("No pending drops.")
                    .font(.system(size: 12))
                    .foregroundColor(.white.opacity(0.5))
            } else {
                ForEach(constellation.incomingDrops.prefix(5)) { drop in
                    let isBusy = constellation.downloadingDropIds.contains(drop.id)
                    HStack(spacing: 10) {
                        VStack(alignment: .leading, spacing: 3) {
                            HStack(spacing: 5) {
                                Text("\(drop.dropType.displayLabel) · \(drop.sourceDeviceName)")
                                    .font(.system(size: 10.5, weight: .bold))
                                    .foregroundColor(ThemeColors.accentCyan)
                                if drop.dropType == .file, let tr = drop.transport {
                                    Text(tr.uppercased())
                                        .font(.system(size: 9, weight: .bold))
                                        .foregroundColor(tr == "lan" ? .green : .white.opacity(0.75))
                                        .padding(.horizontal, 5)
                                        .padding(.vertical, 1)
                                        .background((tr == "lan" ? Color.green : Color.white).opacity(0.14), in: Capsule())
                                }
                            }
                            Text(drop.displayPreview)
                                .font(.system(size: 12.5, weight: .medium))
                                .foregroundColor(.white)
                                .lineLimit(3)
                        }
                        Spacer()
                        if drop.dropType == .file {
                            if isBusy {
                                ProgressView().tint(ThemeColors.accentCyan)
                            } else {
                                Button("Save / Open") {
                                    triggerHaptic()
                                    Task {
                                        do {
                                            let url = try await constellation.downloadFileDrop(drop)
                                            shareFileURL = url
                                            await constellation.consumeDrop(drop)
                                        } catch {
                                            constellation.reportLocalNotice(error.localizedDescription, isError: true)
                                        }
                                    }
                                }
                                .font(.system(size: 12, weight: .bold))
                                .foregroundColor(ThemeColors.accentBlue)
                            }
                        } else if let url = drop.url, !url.isEmpty {
                            Button("Open") {
                                triggerHaptic()
                                PrismStore.shared.requestOpenInPrism(url: url, title: drop.title, openInNewTab: true)
                                onSelectModule?(.prism)
                                Task { await constellation.consumeDrop(drop) }
                                dismiss()
                            }
                            .font(.system(size: 12, weight: .bold))
                            .foregroundColor(ThemeColors.accentBlue)
                        } else if let text = drop.contentText, !text.isEmpty {
                            Button("Copy") {
                                triggerHaptic()
                                UIPasteboard.general.string = text
                                Task { await constellation.consumeDrop(drop) }
                            }
                            .font(.system(size: 12, weight: .bold))
                            .foregroundColor(ThemeColors.accentCyan)
                        }
                        Button {
                            Task { await constellation.consumeDrop(drop) }
                        } label: {
                            Image(systemName: "xmark.circle.fill")
                                .foregroundColor(.white.opacity(0.45))
                        }
                    }
                    .padding(10)
                    .background(Color.white.opacity(0.07), in: RoundedRectangle(cornerRadius: 12))
                }
            }
        }
    }

    private var isSelectedTargetWatch: Bool {
        guard let dev = selectedTargetDevice else { return false }
        return dev.platform == .watchos || dev.platform == .wearos
    }

    private var quickDropComposer: some View {
        VStack(alignment: .leading, spacing: 6) {
            if let pct = constellation.uploadingFileProgress {
                HStack(spacing: 8) {
                    ProgressView(value: pct).tint(ThemeColors.accentCyan)
                    Text("Sending file...")
                        .font(.system(size: 11, weight: .medium))
                        .foregroundColor(.white.opacity(0.75))
                }
            }
            HStack(spacing: 8) {
                Button {
                    triggerHaptic()
                    showFileImporter = true
                } label: {
                    Image(systemName: "paperclip.circle.fill")
                        .font(.system(size: 28))
                        .foregroundColor(isSelectedTargetWatch ? .white.opacity(0.25) : ThemeColors.accentCyan)
                }
                .disabled(isSelectedTargetWatch || constellation.uploadingFileProgress != nil)

                TextField("Send quick note or URL to fleet...", text: $quickDropText)
                    .font(.system(size: 13))
                    .foregroundColor(.white)
                    .padding(.horizontal, 12)
                    .padding(.vertical, 9)
                    .background(Color.white.opacity(0.08), in: Capsule())

                Button {
                    let trimmed = quickDropText.trimmingCharacters(in: .whitespacesAndNewlines)
                    guard !trimmed.isEmpty else { return }
                    triggerHaptic()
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
                } label: {
                    Image(systemName: "arrow.up.circle.fill")
                        .font(.system(size: 28))
                        .foregroundColor(quickDropText.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty ? .white.opacity(0.3) : ThemeColors.accentCyan)
                }
                .disabled(quickDropText.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty)
            }
        }
    }

    private func stateColor(_ state: OrbitActivityState, online: Bool) -> Color {
        guard online else { return .gray }
        switch state {
        case .active: return .green
        case .idle: return .orange
        case .locked: return .yellow
        case .background: return .cyan
        case .offline: return .gray
        }
    }
}

// MARK: - Remote Camera Shutter View (M4)

@MainActor
private final class OrbitCameraController: NSObject, ObservableObject, @unchecked Sendable {
    @Published var isAuthorized = false
    @Published var isUsingFront = false
    @Published var statusLabel = "Ready"
    @Published var flashPulse = false

    let session = AVCaptureSession()
    private let output = AVCapturePhotoOutput()
    private let sessionQueue = DispatchQueue(label: "com.intellidream.daily.orbit.camera")
    private var captureDelegate: CameraCaptureBridge?

    func configureAndStart() {
        switch AVCaptureDevice.authorizationStatus(for: .video) {
        case .authorized:
            isAuthorized = true
            setupSession(front: isUsingFront)
        case .notDetermined:
            AVCaptureDevice.requestAccess(for: .video) { [weak self] granted in
                Task { @MainActor [weak self] in
                    self?.isAuthorized = granted
                    if granted {
                        self?.setupSession(front: self?.isUsingFront ?? false)
                    } else {
                        self?.statusLabel = "Camera permission denied"
                    }
                }
            }
        default:
            isAuthorized = false
            statusLabel = "Enable Camera in Settings"
        }
    }

    func flipCamera() {
        isUsingFront.toggle()
        guard isAuthorized else { return }
        setupSession(front: isUsingFront)
    }

    func snapPhoto() {
        guard isAuthorized else { return }
        flashPulse = true
        UIImpactFeedbackGenerator(style: .medium).impactOccurred()
        Task { @MainActor [weak self] in
            try? await Task.sleep(nanoseconds: 140_000_000)
            self?.flashPulse = false
        }
        let bridge = CameraCaptureBridge { [weak self] ok, msg in
            Task { @MainActor [weak self] in
                self?.statusLabel = msg
                if ok {
                    UINotificationFeedbackGenerator().notificationOccurred(.success)
                    OrbitConstellationService.shared.reportLocalNotice("Photo saved to Library")
                }
            }
        }
        self.captureDelegate = bridge
        sessionQueue.async { [output] in
            let settings = AVCapturePhotoSettings()
            output.capturePhoto(with: settings, delegate: bridge)
        }
    }

    func stop() {
        sessionQueue.async { [session] in
            if session.isRunning {
                session.stopRunning()
            }
        }
    }

    private func setupSession(front: Bool) {
        let pos: AVCaptureDevice.Position = front ? .front : .back
        sessionQueue.async { [session, output] in
            session.beginConfiguration()
            session.sessionPreset = .photo
            for input in session.inputs {
                session.removeInput(input)
            }
            if let device = AVCaptureDevice.default(.builtInWideAngleCamera, for: .video, position: pos),
               let input = try? AVCaptureDeviceInput(device: device),
               session.canAddInput(input) {
                session.addInput(input)
            }
            if !session.outputs.contains(output), session.canAddOutput(output) {
                session.addOutput(output)
            }
            session.commitConfiguration()
            if !session.isRunning {
                session.startRunning()
            }
        }
    }
}

private final class CameraCaptureBridge: NSObject, AVCapturePhotoCaptureDelegate, @unchecked Sendable {
    private let completion: @Sendable (Bool, String) -> Void

    init(completion: @escaping @Sendable (Bool, String) -> Void) {
        self.completion = completion
    }

    func photoOutput(
        _ output: AVCapturePhotoOutput,
        didFinishProcessingPhoto photo: AVCapturePhoto,
        error: Error?
    ) {
        if let error {
            completion(false, "Capture error: \(error.localizedDescription)")
            return
        }
        guard let data = photo.fileDataRepresentation(),
              let image = UIImage(data: data) else {
            completion(false, "No image data")
            return
        }
        DispatchQueue.main.async {
            UIImageWriteToSavedPhotosAlbum(image, nil, nil, nil)
        }
        completion(true, "Saved to Photos ✓")
    }
}

private struct CameraPreviewLayerView: UIViewRepresentable {
    let session: AVCaptureSession

    final class PreviewUIView: UIView {
        override class var layerClass: AnyClass { AVCaptureVideoPreviewLayer.self }
        var previewLayer: AVCaptureVideoPreviewLayer { layer as! AVCaptureVideoPreviewLayer }
    }

    func makeUIView(context: Context) -> PreviewUIView {
        let v = PreviewUIView()
        v.previewLayer.session = session
        v.previewLayer.videoGravity = .resizeAspectFill
        return v
    }

    func updateUIView(_ uiView: PreviewUIView, context: Context) {
        uiView.previewLayer.session = session
    }
}

public struct OrbitRemoteCameraView: View {
    public let request: OrbitCameraShutterRequest?
    public let onDismiss: () -> Void

    @StateObject private var controller = OrbitCameraController()
    @State private var countdownRemaining: Int = 0
    @State private var handledRequestId: String? = nil
    @State private var countdownTask: Task<Void, Never>? = nil

    public init(request: OrbitCameraShutterRequest?, onDismiss: @escaping () -> Void) {
        self.request = request
        self.onDismiss = onDismiss
    }

    public var body: some View {
        ZStack {
            Color.black.ignoresSafeArea()

            if controller.isAuthorized {
                CameraPreviewLayerView(session: controller.session)
                    .ignoresSafeArea()
            } else {
                VStack(spacing: 10) {
                    Image(systemName: "camera.fill")
                        .font(.system(size: 38))
                        .foregroundColor(.white.opacity(0.6))
                    Text(controller.statusLabel)
                        .font(.system(size: 14, weight: .semibold))
                        .foregroundColor(.white)
                }
            }

            if controller.flashPulse {
                Color.white.opacity(0.8).ignoresSafeArea()
            }

            if countdownRemaining > 0 {
                Text("\(countdownRemaining)")
                    .font(.system(size: 76, weight: .heavy, design: .rounded))
                    .foregroundColor(ThemeColors.accentCyan)
                    .shadow(color: .black.opacity(0.6), radius: 12)
            }

            VStack {
                HStack {
                    Button {
                        countdownTask?.cancel()
                        controller.stop()
                        onDismiss()
                    } label: {
                        Image(systemName: "xmark")
                            .font(.system(size: 15, weight: .bold))
                            .foregroundColor(.white)
                            .frame(width: 38, height: 38)
                            .background(.ultraThinMaterial, in: Circle())
                    }
                    Spacer()
                    Text(request.map { "Shutter · \($0.sourceDeviceName)" } ?? "Orbit Remote Camera")
                        .font(.system(size: 12, weight: .bold))
                        .foregroundColor(.white)
                        .padding(.horizontal, 12)
                        .padding(.vertical, 6)
                        .background(.ultraThinMaterial, in: Capsule())
                    Spacer()
                    Button {
                        controller.flipCamera()
                    } label: {
                        Image(systemName: "arrow.triangle.2.circlepath.camera")
                            .font(.system(size: 15, weight: .bold))
                            .foregroundColor(.white)
                            .frame(width: 38, height: 38)
                            .background(.ultraThinMaterial, in: Circle())
                    }
                }
                .padding(.horizontal, 18)
                .padding(.top, 12)

                Spacer()

                Text(controller.statusLabel)
                    .font(.system(size: 12, weight: .semibold))
                    .foregroundColor(.white)
                    .padding(.horizontal, 12)
                    .padding(.vertical, 5)
                    .background(Color.black.opacity(0.55), in: Capsule())

                Button {
                    controller.snapPhoto()
                } label: {
                    ZStack {
                        Circle()
                            .stroke(Color.white, lineWidth: 4)
                            .frame(width: 72, height: 72)
                        Circle()
                            .fill(Color.white)
                            .frame(width: 58, height: 58)
                    }
                }
                .padding(.top, 10)
                .padding(.bottom, 26)
            }
        }
        .onAppear {
            controller.configureAndStart()
            processRequest(request)
        }
        .onChange(of: request?.id) { _, _ in
            processRequest(request)
        }
        .onDisappear {
            countdownTask?.cancel()
            controller.stop()
        }
    }

    private func processRequest(_ req: OrbitCameraShutterRequest?) {
        guard let req, req.id != handledRequestId else { return }
        handledRequestId = req.id
        countdownTask?.cancel()
        if req.op == "flip" {
            controller.flipCamera()
            return
        }
        guard req.op == "snap" else { return }
        countdownTask = Task { @MainActor in
            if req.delaySec > 0 {
                for sec in stride(from: req.delaySec, through: 1, by: -1) {
                    if Task.isCancelled { return }
                    countdownRemaining = sec
                    UIImpactFeedbackGenerator(style: .light).impactOccurred()
                    try? await Task.sleep(nanoseconds: 1_000_000_000)
                }
                countdownRemaining = 0
            } else {
                try? await Task.sleep(nanoseconds: 650_000_000)
            }
            if !Task.isCancelled {
                controller.snapPhoto()
            }
        }
    }
}

private struct OrbitShareActivitySheet: UIViewControllerRepresentable {
    let activityItems: [Any]

    func makeUIViewController(context: Context) -> UIActivityViewController {
        UIActivityViewController(activityItems: activityItems, applicationActivities: nil)
    }

    func updateUIViewController(_ uiViewController: UIActivityViewController, context: Context) {}
}
