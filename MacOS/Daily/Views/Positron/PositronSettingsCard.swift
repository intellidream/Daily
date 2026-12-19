import SwiftUI
import DailyCore

public struct PositronSettingsCard: View {
    @ObservedObject private var settingsService = SettingsService.shared
    @ObservedObject private var store = PositronStore.shared
    @State private var urlDraft: String = ""
    @State private var tokenDraft: String = ""
    @State private var statusMessage: String? = nil
    @State private var isTesting: Bool = false

    public init() {}

    public var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            HStack(spacing: 8) {
                Image(systemName: "cpu.fill")
                    .foregroundColor(Color(hex: "#38BDF8"))
                Text("Positron Agentic Studio")
                    .font(.system(size: 14, weight: .semibold))
                    .foregroundColor(.white)
                Spacer()
                Toggle("", isOn: Binding(
                    get: { settingsService.settings.positronEnabled },
                    set: { val in settingsService.update { $0.positronEnabled = val } }
                ))
                .toggleStyle(.switch)
                .labelsHidden()
            }

            Text("Minimalist Antigravity-style coding mission control (⌘⇧P). Connects over loopback/LAN to positron-daemon so Orbit stays 100% App Sandbox safe with 0 streaming egress.")
                .font(.system(size: 11))
                .foregroundColor(ThemeColors.fgMutedDark)

            if settingsService.settings.positronEnabled {
                VStack(alignment: .leading, spacing: 8) {
                    HStack(spacing: 8) {
                        Text("Daemon URL")
                            .font(.system(size: 11, weight: .medium))
                            .foregroundColor(.white.opacity(0.75))
                            .frame(width: 84, alignment: .leading)
                        TextField("http://127.0.0.1:19850", text: $urlDraft)
                            .textFieldStyle(.roundedBorder)
                            .font(.system(size: 12, design: .monospaced))
                    }
                    HStack(spacing: 8) {
                        Text("Auth Token")
                            .font(.system(size: 11, weight: .medium))
                            .foregroundColor(.white.opacity(0.75))
                            .frame(width: 84, alignment: .leading)
                        SecureField("Paste auth_token from config.yaml", text: $tokenDraft)
                            .textFieldStyle(.roundedBorder)
                            .font(.system(size: 12, design: .monospaced))
                    }
                    HStack(spacing: 10) {
                        Button {
                            saveAndTest()
                        } label: {
                            HStack(spacing: 6) {
                                if isTesting {
                                    ProgressView().scaleEffect(0.6)
                                } else {
                                    Image(systemName: "bolt.horizontal.circle.fill")
                                }
                                Text("Save, Test & Sync Node")
                                    .font(.system(size: 12, weight: .semibold))
                            }
                            .foregroundColor(.black)
                            .padding(.horizontal, 12)
                            .padding(.vertical, 6)
                            .background(Capsule().fill(ThemeColors.accentCyan))
                        }
                        .buttonStyle(.plain)
                        .disabled(isTesting)

                        connectionBadge

                        if let statusMessage {
                            Text(statusMessage)
                                .font(.system(size: 11))
                                .foregroundColor(.white.opacity(0.8))
                                .lineLimit(1)
                        }
                    }
                }
                .padding(.top, 2)
            }
        }
        .onAppear {
            urlDraft = settingsService.settings.positronDaemonURL
            tokenDraft = settingsService.settings.positronDaemonToken
        }
    }

    private var connectionBadge: some View {
        let label: String
        let color: Color
        switch store.connectionMode {
        case .localDaemon:
            label = "Local Daemon"
            color = .green
        case .cloudControlPlane:
            label = "Cloud Plane"
            color = Color(hex: "#38BDF8")
        case .offline:
            label = "Offline"
            color = .orange
        }
        return Text(label)
            .font(.system(size: 10, weight: .bold))
            .foregroundColor(color)
            .padding(.horizontal, 8)
            .padding(.vertical, 3)
            .background(color.opacity(0.15), in: Capsule())
    }

    private func saveAndTest() {
        isTesting = true
        statusMessage = nil
        let trimmedURL = urlDraft.trimmingCharacters(in: .whitespacesAndNewlines)
        let trimmedToken = tokenDraft.trimmingCharacters(in: .whitespacesAndNewlines)
        settingsService.update {
            $0.positronDaemonURL = trimmedURL.isEmpty ? "http://127.0.0.1:19850" : trimmedURL
            $0.positronDaemonToken = trimmedToken
        }
        Task { @MainActor in
            await store.refresh(forceQuotaRefresh: true)
            isTesting = false
            switch store.connectionMode {
            case .localDaemon:
                statusMessage = "Connected · \(store.projects.count) repo(s)"
            case .cloudControlPlane:
                statusMessage = "Cloud only (local daemon unreachable)"
            case .offline:
                statusMessage = store.lastError ?? "Unreachable"
            }
        }
    }
}
