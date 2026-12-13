import SwiftUI
import AppKit
import DailyCore

public struct ConstellationPopoverView: View {
    @ObservedObject private var constellation = OrbitConstellationService.shared
    @ObservedObject private var settingsService = SettingsService.shared
    @ObservedObject private var prismStore = PrismStore.shared

    @State private var selectedTargetKey: String? = nil
    @State private var quickDropText: String = ""

    public var onSelectModule: ((NavigationTab) -> Void)?

    public init(onSelectModule: ((NavigationTab) -> Void)? = nil) {
        self.onSelectModule = onSelectModule
    }

    public var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            headerSection
            globalContinuityBar
            fleetListSection
            if !constellation.incomingDrops.isEmpty {
                incomingDropsSection
            }
            quickDropComposer
        }
        .padding(16)
        .frame(width: 390)
        .background(Color(nsColor: .windowBackgroundColor).opacity(0.65))
        .background(.ultraThinMaterial)
    }

    private var headerSection: some View {
        HStack(spacing: 8) {
            Image(systemName: "dot.radiowaves.left.and.right")
                .font(.system(size: 14, weight: .bold))
                .foregroundColor(ThemeColors.accentCyan)

            VStack(alignment: .leading, spacing: 1) {
                Text("Orbit Constellation")
                    .font(.system(size: 14, weight: .bold, design: .rounded))
                    .foregroundColor(.white)
                Text(constellation.isConnected ? "Presence Mesh Live · \(onlineCount) online" : "Connecting to Mesh...")
                    .font(.system(size: 11, weight: .medium))
                    .foregroundColor(.white.opacity(0.62))
            }

            Spacer()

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
                if let clip = NSPasteboard.general.string(forType: .string), !clip.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty {
                    NSHapticFeedbackManager.defaultPerformer.perform(.generic, performanceTime: .now)
                    let trimmed = clip.trimmingCharacters(in: .whitespacesAndNewlines)
                    let isUrl = trimmed.lowercased().hasPrefix("http://") || trimmed.lowercased().hasPrefix("https://")
                    Task {
                        await constellation.sendDrop(
                            text: trimmed,
                            url: isUrl ? trimmed : nil,
                            title: isUrl ? "Clipboard Link" : "Clipboard Text",
                            type: isUrl ? .link : .clipboardText,
                            targetDeviceKey: selectedTargetKey
                        )
                    }
                }
            } label: {
                HStack(spacing: 5) {
                    Image(systemName: "doc.on.clipboard")
                        .font(.system(size: 11, weight: .semibold))
                    Text("Drop Clipboard")
                        .font(.system(size: 11, weight: .semibold))
                        .lineLimit(1)
                }
                .foregroundColor(.white.opacity(0.9))
                .padding(.horizontal, 10)
                .padding(.vertical, 6)
                .background(Color.white.opacity(0.10), in: Capsule())
            }
            .buttonStyle(.plain)

            if let tab = prismStore.activeTab, !tab.isPrivate, !tab.url.isEmpty, tab.url != "about:blank" {
                Button {
                    NSHapticFeedbackManager.defaultPerformer.perform(.generic, performanceTime: .now)
                    Task {
                        await constellation.beamPrism(
                            url: tab.url,
                            title: tab.title.isEmpty ? tab.domain : tab.title,
                            targetDeviceKey: selectedTargetKey
                        )
                    }
                } label: {
                    HStack(spacing: 4) {
                        Image(systemName: "paperplane.fill")
                            .font(.system(size: 10, weight: .bold))
                        Text("Beam Tab")
                            .font(.system(size: 11, weight: .semibold))
                            .lineLimit(1)
                    }
                    .foregroundColor(ThemeColors.accentBlue)
                    .padding(.horizontal, 10)
                    .padding(.vertical, 6)
                    .background(ThemeColors.accentBlue.opacity(0.16), in: Capsule())
                }
                .buttonStyle(.plain)
            }
        }
    }

    private var fleetListSection: some View {
        VStack(alignment: .leading, spacing: 6) {
            Text("FLEET PRESENCE")
                .font(.system(size: 10, weight: .bold))
                .foregroundColor(.white.opacity(0.5))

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
        return VStack(alignment: .leading, spacing: 6) {
            HStack(spacing: 10) {
                ZStack(alignment: .bottomTrailing) {
                    Image(systemName: device.platform.sfSymbolName)
                        .font(.system(size: 15, weight: .semibold))
                        .foregroundColor(device.isOnline ? .white : .white.opacity(0.45))
                        .frame(width: 28, height: 28)
                        .background(Color.white.opacity(0.08), in: RoundedRectangle(cornerRadius: 8))

                    Circle()
                        .fill(stateColor(device.state, online: device.isOnline))
                        .frame(width: 8, height: 8)
                        .overlay(Circle().stroke(Color.black.opacity(0.8), lineWidth: 1.5))
                        .offset(x: 2, y: 2)
                }

                VStack(alignment: .leading, spacing: 2) {
                    HStack(spacing: 5) {
                        Text(device.displayName)
                            .font(.system(size: 12.5, weight: .semibold))
                            .foregroundColor(.white)
                            .lineLimit(1)
                        if device.isLocalDevice {
                            Text("THIS")
                                .font(.system(size: 9, weight: .bold))
                                .foregroundColor(ThemeColors.accentCyan)
                                .padding(.horizontal, 5)
                                .padding(.vertical, 1)
                                .background(ThemeColors.accentCyan.opacity(0.16), in: Capsule())
                        }
                        if device.loreenVeil {
                            Image(systemName: "eye.slash.fill")
                                .font(.system(size: 9))
                                .foregroundColor(ThemeColors.accentCyan)
                        }
                    }

                    HStack(spacing: 6) {
                        Text(device.isOnline ? device.state.displayLabel : "Offline")
                            .foregroundColor(stateColor(device.state, online: device.isOnline))
                        if let mod = device.activeModule, device.isOnline {
                            Text("· \(mod.capitalized)")
                                .foregroundColor(.white.opacity(0.6))
                        }
                        if let handoff = device.handoff {
                            Text("· \(handoff.title)")
                                .foregroundColor(ThemeColors.accentBlue.opacity(0.9))
                                .lineLimit(1)
                        }
                    }
                    .font(.system(size: 10.5, weight: .medium))
                }

                Spacer()

                if let bat = device.batteryPct {
                    HStack(spacing: 3) {
                        if device.batteryState == .charging {
                            Image(systemName: "bolt.fill")
                                .font(.system(size: 9))
                                .foregroundColor(.green)
                        }
                        Text("\(bat)%")
                            .font(.system(size: 11, weight: .semibold, design: .rounded))
                            .foregroundColor(bat <= 15 ? .red : .white.opacity(0.75))
                    }
                }
            }

            if isSelected && !device.isLocalDevice {
                HStack(spacing: 6) {
                    screenDirectorButton(device: device, title: "Prism", module: "prism")
                    screenDirectorButton(device: device, title: "Cosmos", module: "cosmos")
                    screenDirectorButton(device: device, title: "TagDoS", module: "tagdos")
                    screenDirectorButton(device: device, title: "Health", module: "health")
                    Spacer()
                    Button {
                        Task { await constellation.toggleLoreenVeilOnDevice(device.deviceKey, enabled: !device.loreenVeil) }
                    } label: {
                        Image(systemName: device.loreenVeil ? "eye.fill" : "eye.slash")
                            .font(.system(size: 10, weight: .bold))
                            .foregroundColor(ThemeColors.accentCyan)
                            .padding(.horizontal, 8)
                            .padding(.vertical, 4)
                            .background(ThemeColors.accentCyan.opacity(0.15), in: Capsule())
                    }
                    .buttonStyle(.plain)
                    .help("Toggle Loreen Veil on \(device.displayName)")
                }
                .padding(.top, 2)
            }
        }
        .padding(9)
        .background(
            RoundedRectangle(cornerRadius: 11)
                .fill(isSelected ? Color.white.opacity(0.11) : Color.white.opacity(0.05))
                .overlay(
                    RoundedRectangle(cornerRadius: 11)
                        .strokeBorder(isSelected ? ThemeColors.accentCyan.opacity(0.45) : Color.white.opacity(0.08), lineWidth: 1)
                )
        )
        .contentShape(Rectangle())
        .onTapGesture {
            guard !device.isLocalDevice else { return }
            withAnimation(.easeInOut(duration: 0.18)) {
                selectedTargetKey = (selectedTargetKey == device.deviceKey) ? nil : device.deviceKey
            }
        }
    }

    private func screenDirectorButton(device: OrbitConstellationDevice, title: String, module: String) -> some View {
        Button {
            NSHapticFeedbackManager.defaultPerformer.perform(.generic, performanceTime: .now)
            Task { await constellation.sendScreenDirector(module: module, targetDeviceKey: device.deviceKey) }
        } label: {
            Text(title)
                .font(.system(size: 10, weight: .semibold))
                .foregroundColor(.white.opacity(0.88))
                .padding(.horizontal, 7)
                .padding(.vertical, 4)
                .background(Color.white.opacity(0.10), in: Capsule())
        }
        .buttonStyle(.plain)
    }

    private var incomingDropsSection: some View {
        VStack(alignment: .leading, spacing: 6) {
            Text("INCOMING DROPS")
                .font(.system(size: 10, weight: .bold))
                .foregroundColor(.white.opacity(0.5))

            ForEach(constellation.incomingDrops.prefix(3)) { drop in
                HStack(spacing: 8) {
                    VStack(alignment: .leading, spacing: 2) {
                        Text("\(drop.dropType.displayLabel) · \(drop.sourceDeviceName)")
                            .font(.system(size: 10, weight: .bold))
                            .foregroundColor(ThemeColors.accentCyan)
                        Text(drop.title ?? drop.contentText ?? drop.url ?? "")
                            .font(.system(size: 11.5, weight: .medium))
                            .foregroundColor(.white)
                            .lineLimit(1)
                    }

                    Spacer()

                    if let url = drop.url, !url.isEmpty {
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

    private var quickDropComposer: some View {
        HStack(spacing: 6) {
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

    private func sendComposerDrop() {
        let trimmed = quickDropText.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmed.isEmpty else { return }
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
