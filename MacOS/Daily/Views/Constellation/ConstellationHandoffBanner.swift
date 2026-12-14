import SwiftUI
import DailyCore

public struct ConstellationHandoffBanner: View {
    @ObservedObject private var constellation = OrbitConstellationService.shared
    public var onOpenPrismUrl: (String, String?) -> Void

    public init(onOpenPrismUrl: @escaping (String, String?) -> Void) {
        self.onOpenPrismUrl = onOpenPrismUrl
    }

    public var body: some View {
        VStack(spacing: 6) {
            if let ring = constellation.activeFindRingAlert {
                HStack(spacing: 10) {
                    Image(systemName: "bell.and.waves.left.and.right.fill")
                        .font(.system(size: 11.5, weight: .bold))
                        .foregroundColor(.orange)
                    Text("Ringing from \(ring.sourceDeviceName)")
                        .font(.system(size: 11.5, weight: .semibold))
                        .foregroundColor(.white)
                        .lineLimit(1)
                    Button("Stop") {
                        NSHapticFeedbackManager.defaultPerformer.perform(.generic, performanceTime: .now)
                        constellation.stopFindRing()
                    }
                    .font(.system(size: 10.5, weight: .bold))
                    .foregroundColor(.black)
                    .padding(.horizontal, 9)
                    .padding(.vertical, 3)
                    .background(Color.orange, in: Capsule())
                    .buttonStyle(.plain)
                }
                .padding(.horizontal, 12)
                .padding(.vertical, 6)
                .background(
                    Capsule()
                        .fill(Color.black.opacity(0.84))
                        .background(.ultraThinMaterial, in: Capsule())
                        .overlay(Capsule().strokeBorder(Color.orange.opacity(0.75), lineWidth: 1.5))
                )
                .transition(.move(edge: .top).combined(with: .opacity))
            } else if let toast = constellation.lastAckToast {
                HStack(spacing: 8) {
                    Image(systemName: "dot.radiowaves.left.and.right")
                        .font(.system(size: 11, weight: .bold))
                        .foregroundColor(ThemeColors.accentCyan)
                    Text(toast)
                        .font(.system(size: 11.5, weight: .semibold))
                        .foregroundColor(.white)
                        .lineLimit(1)
                    Button {
                        constellation.clearAckToast()
                    } label: {
                        Image(systemName: "xmark")
                            .font(.system(size: 9.5, weight: .bold))
                            .foregroundColor(.white.opacity(0.6))
                    }
                    .buttonStyle(.plain)
                }
                .padding(.horizontal, 12)
                .padding(.vertical, 6)
                .background(
                    Capsule()
                        .fill(Color.black.opacity(0.72))
                        .background(.ultraThinMaterial, in: Capsule())
                        .overlay(Capsule().strokeBorder(ThemeColors.accentCyan.opacity(0.35), lineWidth: 1))
                )
                .transition(.move(edge: .top).combined(with: .opacity))
            } else if let candidate = constellation.activeHandoffCandidate,
                      let handoff = candidate.handoff,
                      let url = handoff.url,
                      !url.isEmpty,
                      PrismStore.shared.activeTab?.url != url {
                Button {
                    NSHapticFeedbackManager.defaultPerformer.perform(.generic, performanceTime: .now)
                    onOpenPrismUrl(url, handoff.title)
                } label: {
                    HStack(spacing: 7) {
                        Image(systemName: candidate.platform.sfSymbolName)
                            .font(.system(size: 11, weight: .bold))
                            .foregroundColor(ThemeColors.accentBlue)
                        Text("Continue from \(candidate.displayName):")
                            .font(.system(size: 11, weight: .medium))
                            .foregroundColor(.white.opacity(0.72))
                        Text(handoff.title)
                            .font(.system(size: 11.5, weight: .semibold))
                            .foregroundColor(.white)
                            .lineLimit(1)
                            .frame(maxWidth: 180, alignment: .leading)
                        Image(systemName: "arrow.up.right")
                            .font(.system(size: 10, weight: .bold))
                            .foregroundColor(ThemeColors.accentCyan)
                    }
                    .padding(.horizontal, 12)
                    .padding(.vertical, 6)
                    .background(
                        Capsule()
                            .fill(Color.black.opacity(0.65))
                            .background(.ultraThinMaterial, in: Capsule())
                            .overlay(Capsule().strokeBorder(ThemeColors.accentBlue.opacity(0.35), lineWidth: 1))
                    )
                }
                .buttonStyle(.plain)
                .transition(.move(edge: .top).combined(with: .opacity))
            }
        }
        .animation(.spring(response: 0.32, dampingFraction: 0.8), value: constellation.lastAckToast)
        .animation(.spring(response: 0.32, dampingFraction: 0.8), value: constellation.activeHandoffCandidate?.deviceKey)
    }
}
