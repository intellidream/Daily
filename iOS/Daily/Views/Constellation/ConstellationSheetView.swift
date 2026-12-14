import SwiftUI
import UIKit
import DailyCore

public struct ConstellationSheetView: View {
    @Environment(\.dismiss) private var dismiss
    @Environment(\.horizontalSizeClass) private var horizontalSizeClass
    @ObservedObject private var constellation = OrbitConstellationService.shared
    @ObservedObject private var settingsService = SettingsService.shared

    @State private var selectedTargetKey: String? = nil
    @State private var quickDropText: String = ""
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
            }
            .navigationTitle("Orbit Constellation")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .topBarLeading) {
                    Button {
                        triggerHaptic()
                        Task { await constellation.refreshFleetAndDrops() }
                    } label: {
                        Image(systemName: "arrow.clockwise")
                            .foregroundColor(ThemeColors.accentCyan)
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
                            text: clip,
                            url: isUrl ? clip : nil,
                            title: isUrl ? "Clipboard Link" : "Clipboard Text",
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
            VStack(alignment: .leading, spacing: 10) {
                Text("DIRECT \(device.displayName.uppercased())")
                    .font(.system(size: 11, weight: .bold))
                    .foregroundColor(.white.opacity(0.55))

                LazyVGrid(columns: [GridItem(.flexible()), GridItem(.flexible()), GridItem(.flexible())], spacing: 8) {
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

                    directorChip(device: device, title: "Prism", module: "prism", icon: "safari.fill")
                    directorChip(device: device, title: "Cosmos", module: "cosmos", icon: "moon.stars.fill")
                    directorChip(device: device, title: "TagDoS", module: "tagdos", icon: "checklist")
                    directorChip(device: device, title: "Health", module: "health", icon: "heart.fill")
                    directorChip(device: device, title: "Weather", module: "weather", icon: "cloud.sun.fill")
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

                if device.capabilities.canVolume || device.capabilities.canMedia || device.capabilities.canSlides || device.capabilities.canLock {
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
                .font(.system(size: 11.5, weight: .semibold))
                .foregroundColor(.white)
                .frame(maxWidth: .infinity)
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
                    HStack(spacing: 10) {
                        VStack(alignment: .leading, spacing: 3) {
                            Text("\(drop.dropType.displayLabel) · \(drop.sourceDeviceName)")
                                .font(.system(size: 10.5, weight: .bold))
                                .foregroundColor(ThemeColors.accentCyan)
                            Text(drop.title ?? drop.contentText ?? drop.url ?? "")
                                .font(.system(size: 12.5, weight: .medium))
                                .foregroundColor(.white)
                                .lineLimit(2)
                        }
                        Spacer()
                        if let url = drop.url, !url.isEmpty {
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

    private var quickDropComposer: some View {
        HStack(spacing: 8) {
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
                        text: trimmed,
                        url: isUrl ? trimmed : nil,
                        title: isUrl ? "Shared Link" : "Quick Drop",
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
