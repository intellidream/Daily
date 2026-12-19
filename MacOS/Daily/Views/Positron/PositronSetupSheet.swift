import SwiftUI
import DailyCore

public struct PositronSetupSheet: View {
    @Environment(\.dismiss) private var dismiss
    @ObservedObject private var settingsService = SettingsService.shared
    @ObservedObject private var store = PositronStore.shared
    @State private var urlDraft: String = "http://127.0.0.1:19850"
    @State private var tokenDraft: String = ""
    @State private var isTesting: Bool = false
    @State private var feedback: String? = nil

    public init() {}

    public var body: some View {
        VStack(alignment: .leading, spacing: 16) {
            HStack {
                Image(systemName: "cpu.fill")
                    .font(.system(size: 20, weight: .semibold))
                    .foregroundColor(ThemeColors.accentCyan)
                Text("Pair Positron Daemon")
                    .font(.system(size: 18, weight: .bold))
                    .foregroundColor(.white)
                Spacer()
                Button { dismiss() } label: {
                    Image(systemName: "xmark.circle.fill")
                        .font(.system(size: 18))
                        .foregroundColor(.white.opacity(0.6))
                }
                .buttonStyle(.plain)
            }

            VStack(alignment: .leading, spacing: 8) {
                stepRow("1", "Initialize config once in Terminal:", "./PositronDaemon/bin/positron-daemon --init-config")
                stepRow("2", "Start the local runner:", "./PositronDaemon/bin/positron-daemon")
                stepRow("3", "Paste the auth_token from ~/.config/orbit-positron/config.yaml below:", nil)
            }

            VStack(alignment: .leading, spacing: 8) {
                Text("Daemon URL")
                    .font(.system(size: 11, weight: .semibold))
                    .foregroundColor(.white.opacity(0.7))
                TextField("http://127.0.0.1:19850", text: $urlDraft)
                    .textFieldStyle(.roundedBorder)
                    .font(.system(size: 12, design: .monospaced))

                Text("Auth Token (stored silently in App Group)")
                    .font(.system(size: 11, weight: .semibold))
                    .foregroundColor(.white.opacity(0.7))
                SecureField("64-char hex token", text: $tokenDraft)
                    .textFieldStyle(.roundedBorder)
                    .font(.system(size: 12, design: .monospaced))
            }

            if let feedback {
                Text(feedback)
                    .font(.system(size: 12))
                    .foregroundColor(store.connectionMode == .localDaemon ? .green : .orange)
            }

            HStack {
                Spacer()
                Button("Cancel") { dismiss() }
                    .buttonStyle(.plain)
                    .foregroundColor(.white.opacity(0.7))
                    .padding(.horizontal, 12)
                Button {
                    pairNow()
                } label: {
                    HStack(spacing: 6) {
                        if isTesting { ProgressView().scaleEffect(0.65) }
                        Text("Connect & Sync")
                            .font(.system(size: 13, weight: .bold))
                    }
                    .foregroundColor(.black)
                    .padding(.horizontal, 16)
                    .padding(.vertical, 8)
                    .background(Capsule().fill(ThemeColors.accentCyan))
                }
                .buttonStyle(.plain)
                .disabled(isTesting)
            }
        }
        .padding(22)
        .frame(width: 500)
        .background(Color(hex: "#0A1424"))
        .onAppear {
            urlDraft = settingsService.settings.positronDaemonURL
            tokenDraft = settingsService.settings.positronDaemonToken
        }
    }

    private func stepRow(_ num: String, _ text: String, _ code: String?) -> some View {
        VStack(alignment: .leading, spacing: 4) {
            HStack(spacing: 8) {
                Text(num)
                    .font(.system(size: 11, weight: .bold))
                    .foregroundColor(.black)
                    .frame(width: 18, height: 18)
                    .background(Circle().fill(ThemeColors.accentCyan))
                Text(text)
                    .font(.system(size: 12, weight: .medium))
                    .foregroundColor(.white.opacity(0.9))
            }
            if let code {
                Text(code)
                    .font(.system(size: 11, design: .monospaced))
                    .foregroundColor(ThemeColors.accentCyan)
                    .textSelection(.enabled)
                    .padding(.horizontal, 10)
                    .padding(.vertical, 6)
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .background(Color.white.opacity(0.06), in: RoundedRectangle(cornerRadius: 8))
                    .padding(.leading, 26)
            }
        }
    }

    private func pairNow() {
        isTesting = true
        feedback = nil
        settingsService.update {
            $0.positronDaemonURL = urlDraft.trimmingCharacters(in: .whitespacesAndNewlines)
            $0.positronDaemonToken = tokenDraft.trimmingCharacters(in: .whitespacesAndNewlines)
        }
        Task { @MainActor in
            await store.refresh(forceQuotaRefresh: true)
            isTesting = false
            if store.connectionMode == .localDaemon {
                feedback = "Paired with \(store.health?.displayName ?? "node")!"
                try? await Task.sleep(nanoseconds: 500_000_000)
                dismiss()
            } else {
                feedback = store.lastError ?? "Could not reach daemon at \(urlDraft)."
            }
        }
    }
}
