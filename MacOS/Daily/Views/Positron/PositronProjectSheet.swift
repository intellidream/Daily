import SwiftUI
import DailyCore
import AppKit

/// Sleek modal sheet for adding an existing Git repo or creating a brand-new
/// Git-initialized project directly from Positron on macOS (zero manual YAML editing).
public struct PositronProjectSheet: View {
    @Environment(\.dismiss) private var dismiss
    @ObservedObject private var store = PositronStore.shared

    let onProjectAdded: (PositronProjectInfo) -> Void

    @State private var mode: Int = 0 // 0 = Create New, 1 = Add Existing
    @State private var newName: String = ""
    @State private var existingPath: String = ""
    @State private var existingDisplayName: String = ""
    @State private var isWorking: Bool = false
    @State private var errorText: String? = nil

    public init(onProjectAdded: @escaping (PositronProjectInfo) -> Void) {
        self.onProjectAdded = onProjectAdded
    }

    public var body: some View {
        VStack(alignment: .leading, spacing: 16) {
            HStack {
                Image(systemName: "folder.badge.plus")
                    .font(.system(size: 18, weight: .semibold))
                    .foregroundColor(ThemeColors.accentCyan)
                Text("Add Positron Project")
                    .font(.system(size: 17, weight: .bold))
                    .foregroundColor(.white)
                Spacer()
                Button { dismiss() } label: {
                    Image(systemName: "xmark.circle.fill")
                        .font(.system(size: 18))
                        .foregroundColor(.white.opacity(0.6))
                }
                .buttonStyle(.plain)
            }

            Picker("", selection: $mode) {
                Text("Create New Repo").tag(0)
                Text("Add Existing Folder").tag(1)
            }
            .pickerStyle(.segmented)

            if mode == 0 {
                VStack(alignment: .leading, spacing: 8) {
                    Text("Project Name")
                        .font(.system(size: 11, weight: .semibold))
                        .foregroundColor(.white.opacity(0.75))
                    TextField("e.g. Orbit Lab", text: $newName)
                        .textFieldStyle(.roundedBorder)
                    Text("Creates a new Git repository (branch main + README + initial commit) in ~/Source/ and syncs it automatically to iPhone & Watch.")
                        .font(.system(size: 11))
                        .foregroundColor(.white.opacity(0.55))
                }
            } else {
                VStack(alignment: .leading, spacing: 8) {
                    HStack {
                        TextField("/Users/mihai/Source/...", text: $existingPath)
                            .textFieldStyle(.roundedBorder)
                            .font(.system(size: 12, design: .monospaced))
                        Button("Browse…") {
                            pickFolder()
                        }
                        .buttonStyle(.bordered)
                    }
                    TextField("Display name (optional)", text: $existingDisplayName)
                        .textFieldStyle(.roundedBorder)
                    Text("Positron does not require projects to be added in Antigravity App first — any allowlisted folder works immediately.")
                        .font(.system(size: 11))
                        .foregroundColor(.white.opacity(0.55))
                }
            }

            if let errorText {
                Text(errorText)
                    .font(.system(size: 11.5))
                    .foregroundColor(.orange)
            }

            HStack {
                Spacer()
                Button("Cancel") { dismiss() }
                    .buttonStyle(.plain)
                    .foregroundColor(.white.opacity(0.7))
                    .padding(.horizontal, 12)
                Button {
                    submit()
                } label: {
                    HStack(spacing: 6) {
                        if isWorking { ProgressView().scaleEffect(0.65) }
                        Text(mode == 0 ? "Create & Register" : "Add to Allowlist")
                            .font(.system(size: 12, weight: .bold))
                    }
                    .foregroundColor(.black)
                    .padding(.horizontal, 15)
                    .padding(.vertical, 8)
                    .background(Capsule().fill(ThemeColors.accentCyan))
                }
                .buttonStyle(.plain)
                .disabled(isWorking || (mode == 0 ? newName.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty : existingPath.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty))
            }
        }
        .padding(20)
        .frame(width: 480)
        .background(Color(hex: "#0A1424"))
    }

    private func pickFolder() {
        let panel = NSOpenPanel()
        panel.canChooseDirectories = true
        panel.canChooseFiles = false
        panel.allowsMultipleSelection = false
        panel.prompt = "Select Project Folder"
        if panel.runModal() == .OK, let url = panel.url {
            existingPath = url.path
            if existingDisplayName.isEmpty {
                existingDisplayName = url.lastPathComponent
            }
        }
    }

    private func submit() {
        isWorking = true
        errorText = nil
        Task { @MainActor in
            let result: PositronProjectInfo?
            if mode == 0 {
                result = await store.createLocalProject(name: newName.trimmingCharacters(in: .whitespacesAndNewlines))
            } else {
                let disp = existingDisplayName.trimmingCharacters(in: .whitespacesAndNewlines)
                result = await store.addLocalProject(
                    path: existingPath.trimmingCharacters(in: .whitespacesAndNewlines),
                    displayName: disp.isEmpty ? nil : disp
                )
            }
            isWorking = false
            if let result {
                onProjectAdded(result)
                dismiss()
            } else {
                errorText = store.lastError ?? "Could not add project."
            }
        }
    }
}
