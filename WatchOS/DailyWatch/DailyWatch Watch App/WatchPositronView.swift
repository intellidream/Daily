import SwiftUI
import WatchKit

/// Circular-watch-optimized Positron view for Apple Watch Ultra 2:
/// - Zero background WebSocket (instant local cache hydration)
/// - Native OS Voice Dictation -> 1-Tap Confirm -> Isolated Worktree on Mac
/// - Single-line `.fixedSize()` action chips to prevent circular clipping
struct WatchPositronView: View {
    @ObservedObject private var store = WatchPositronStore.shared
    @ObservedObject private var theme = WatchThemeManager.shared
    @State private var draftPrompt: String = ""
    @State private var showConfirm: Bool = false

    var body: some View {
        ScrollView {
            VStack(spacing: 8) {
                // Header
                if theme.isLCARS {
                    WatchLcarsHeaderBar(title: "Positron", accent: theme.palette.primary)
                } else {
                    HStack(spacing: 5) {
                        Image(systemName: "cpu.fill")
                            .font(.system(size: 12, weight: .bold))
                            .foregroundColor(.cyan)
                        Text("Positron")
                            .font(.system(size: 14, weight: .bold, design: .rounded))
                            .foregroundColor(.white)
                        Spacer()
                        Button {
                            Task { await store.fetchSnapshot(force: true) }
                        } label: {
                            Image(systemName: "arrow.clockwise")
                                .font(.system(size: 11, weight: .semibold))
                                .foregroundColor(.cyan)
                        }
                        .buttonStyle(.plain)
                        .fixedSize()
                    }
                    .padding(.horizontal, 4)
                }

                // Pending approval banner (Human-in-the-Loop)
                if let ms = store.pendingApprovalMission, let appr = ms.pendingApproval {
                    VStack(alignment: .leading, spacing: 5) {
                        Text(appr.title)
                            .font(.system(size: 11, weight: .bold))
                            .foregroundColor(.orange)
                            .lineLimit(2)
                        HStack(spacing: 6) {
                            Button {
                                Task { await store.submitApproval(missionId: ms.id, requestId: appr.requestId, decision: "allow") }
                            } label: {
                                Text("Approve")
                                    .font(.system(size: 11, weight: .bold))
                                    .foregroundColor(.black)
                                    .lineLimit(1)
                                    .fixedSize()
                                    .padding(.horizontal, 10)
                                    .padding(.vertical, 5)
                                    .background(Capsule().fill(Color.green))
                            }
                            .buttonStyle(.plain)

                            Button {
                                Task { await store.submitApproval(missionId: ms.id, requestId: appr.requestId, decision: "deny") }
                            } label: {
                                Text("Deny")
                                    .font(.system(size: 11, weight: .semibold))
                                    .foregroundColor(.red)
                                    .lineLimit(1)
                                    .fixedSize()
                                    .padding(.horizontal, 10)
                                    .padding(.vertical, 5)
                                    .background(Capsule().fill(Color.red.opacity(0.22)))
                            }
                            .buttonStyle(.plain)
                        }
                    }
                    .padding(8)
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .background(Color.orange.opacity(0.16), in: RoundedRectangle(cornerRadius: 12))
                }

                // Voice-to-Code dictation trigger
                TextField("Speak coding prompt…", text: $draftPrompt)
                    .font(.system(size: 12))
                    .onSubmit {
                        if !draftPrompt.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty {
                            showConfirm = true
                        }
                    }

                if showConfirm && !draftPrompt.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty {
                    VStack(alignment: .leading, spacing: 5) {
                        Text(draftPrompt)
                            .font(.system(size: 11))
                            .foregroundColor(.white)
                            .lineLimit(3)
                        Text("\(store.primaryNode?.primaryProjectSlug ?? "daily") · AGY · \(store.primaryNode?.displayName ?? "Mac")")
                            .font(.system(size: 9, design: .monospaced))
                            .foregroundColor(.cyan)
                            .lineLimit(1)
                        HStack(spacing: 6) {
                            Button {
                                let text = draftPrompt
                                draftPrompt = ""
                                showConfirm = false
                                Task { _ = await store.dispatchVoicePrompt(text) }
                            } label: {
                                Text("Send")
                                    .font(.system(size: 11, weight: .bold))
                                    .foregroundColor(.black)
                                    .lineLimit(1)
                                    .fixedSize()
                                    .padding(.horizontal, 12)
                                    .padding(.vertical, 5)
                                    .background(Capsule().fill(Color.cyan))
                            }
                            .buttonStyle(.plain)
                            .disabled(store.isSending)

                            Button {
                                showConfirm = false
                                draftPrompt = ""
                            } label: {
                                Text("Clear")
                                    .font(.system(size: 10, weight: .semibold))
                                    .foregroundColor(.white.opacity(0.7))
                                    .lineLimit(1)
                                    .fixedSize()
                            }
                            .buttonStyle(.plain)
                        }
                    }
                    .padding(8)
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .background(Color.cyan.opacity(0.14), in: RoundedRectangle(cornerRadius: 12))
                }

                // Compact Quota Mini-Card
                if let node = store.primaryNode {
                    HStack(spacing: 8) {
                        VStack(alignment: .leading, spacing: 2) {
                            Text(node.displayName)
                                .font(.system(size: 10, weight: .bold))
                                .foregroundColor(.white)
                                .lineLimit(1)
                            Text(node.status.capitalized)
                                .font(.system(size: 9))
                                .foregroundColor(node.status == "offline" ? .orange : .green)
                                .lineLimit(1)
                        }
                        Spacer()
                        if let g5 = node.geminiFiveHourPct {
                            VStack(alignment: .trailing, spacing: 1) {
                                Text("\(g5)%")
                                    .font(.system(size: 12, weight: .bold, design: .monospaced))
                                    .foregroundColor(.cyan)
                                Text("5h")
                                    .font(.system(size: 8))
                                    .foregroundColor(.secondary)
                            }
                        }
                        if let gw = node.geminiWeeklyPct {
                            VStack(alignment: .trailing, spacing: 1) {
                                Text("\(gw)%")
                                    .font(.system(size: 12, weight: .bold, design: .monospaced))
                                    .foregroundColor(.purple)
                                Text("Wk")
                                    .font(.system(size: 8))
                                    .foregroundColor(.secondary)
                            }
                        }
                    }
                    .padding(8)
                    .background(Color.white.opacity(0.08), in: RoundedRectangle(cornerRadius: 12))
                }

                if let msg = store.statusMessage, !msg.isEmpty {
                    Text(msg)
                        .font(.system(size: 10, weight: .semibold))
                        .foregroundColor(.cyan)
                        .lineLimit(2)
                }

                // Recent missions (max 3)
                ForEach(store.missions.prefix(3)) { ms in
                    VStack(alignment: .leading, spacing: 2) {
                        HStack(spacing: 4) {
                            Circle()
                                .fill(statusColor(ms.status))
                                .frame(width: 6, height: 6)
                            Text(ms.title)
                                .font(.system(size: 11, weight: .semibold))
                                .foregroundColor(.white)
                                .lineLimit(1)
                        }
                        if let sum = ms.summaryMarkdown, !sum.isEmpty {
                            Text(sum)
                                .font(.system(size: 10))
                                .foregroundColor(.white.opacity(0.65))
                                .lineLimit(2)
                        } else {
                            Text("\(ms.projectSlug) · \(ms.status)")
                                .font(.system(size: 9, design: .monospaced))
                                .foregroundColor(.white.opacity(0.5))
                                .lineLimit(1)
                        }
                    }
                    .padding(8)
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .background(Color.white.opacity(0.06), in: RoundedRectangle(cornerRadius: 10))
                }
            }
            .padding(.horizontal, 4)
        }
    }

    private func statusColor(_ status: String) -> Color {
        switch status {
        case "completed": return .green
        case "running": return .cyan
        case "awaiting_approval": return .orange
        case "failed": return .red
        default: return .gray
        }
    }
}
