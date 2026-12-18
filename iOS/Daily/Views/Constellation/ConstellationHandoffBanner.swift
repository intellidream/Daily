import SwiftUI
import UIKit
import DailyCore

public struct ConstellationHandoffBanner: View {
    @ObservedObject private var constellation = OrbitConstellationService.shared
    @State private var dragOffsetY: CGFloat = 0
    public var onOpenPrismUrl: (String, String?) -> Void

    public init(onOpenPrismUrl: @escaping (String, String?) -> Void) {
        self.onOpenPrismUrl = onOpenPrismUrl
    }

    public var body: some View {
        VStack(spacing: 6) {
            if let ring = constellation.activeFindRingAlert {
                HStack(spacing: 10) {
                    Image(systemName: "bell.and.waves.left.and.right.fill")
                        .font(.system(size: 13, weight: .bold))
                        .foregroundColor(.orange)
                    Text("Ringing from \(ring.sourceDeviceName)")
                        .font(.system(size: 12.5, weight: .semibold))
                        .foregroundColor(.white)
                        .lineLimit(1)
                    Button("Stop") {
                        UIImpactFeedbackGenerator(style: .medium).impactOccurred()
                        constellation.stopFindRing()
                    }
                    .font(.system(size: 12, weight: .bold))
                    .foregroundColor(.black)
                    .padding(.horizontal, 14)
                    .padding(.vertical, 6)
                    .background(Color.orange, in: Capsule())
                }
                .padding(.leading, 14)
                .padding(.trailing, 8)
                .padding(.vertical, 6)
                .frame(minHeight: 44)
                .background(
                    Capsule()
                        .fill(Color.black.opacity(0.86))
                        .background(.ultraThinMaterial, in: Capsule())
                        .overlay(Capsule().strokeBorder(Color.orange.opacity(0.75), lineWidth: 1.5))
                )
                .shadow(color: .black.opacity(0.35), radius: 12, y: 4)
                .transition(.move(edge: .top).combined(with: .opacity))
            } else if let camInvite = constellation.pendingCameraInvite {
                HStack(spacing: 8) {
                    Image(systemName: "video.fill")
                        .font(.system(size: 12, weight: .bold))
                        .foregroundColor(ThemeColors.accentCyan)
                    Text("\(camInvite.sourceDeviceName) wants to share camera")
                        .font(.system(size: 12, weight: .semibold))
                        .foregroundColor(.white)
                        .lineLimit(1)
                    Button("Accept") {
                        UIImpactFeedbackGenerator(style: .medium).impactOccurred()
                        Task { await constellation.acceptCameraShare(camInvite) }
                    }
                    .font(.system(size: 11.5, weight: .bold))
                    .foregroundColor(.black)
                    .padding(.horizontal, 12)
                    .padding(.vertical, 6)
                    .background(Color.green, in: Capsule())

                    Button {
                        UIImpactFeedbackGenerator(style: .light).impactOccurred()
                        Task { await constellation.declineCameraShare(camInvite) }
                    } label: {
                        Image(systemName: "xmark")
                            .font(.system(size: 11, weight: .bold))
                            .foregroundColor(.white.opacity(0.88))
                            .frame(width: 30, height: 30)
                            .background(Color.white.opacity(0.14), in: Circle())
                    }
                }
                .padding(.leading, 14)
                .padding(.trailing, 8)
                .padding(.vertical, 6)
                .frame(minHeight: 44)
                .background(
                    Capsule()
                        .fill(Color.black.opacity(0.86))
                        .background(.ultraThinMaterial, in: Capsule())
                        .overlay(Capsule().strokeBorder(ThemeColors.accentCyan.opacity(0.72), lineWidth: 1.5))
                )
                .shadow(color: .black.opacity(0.35), radius: 12, y: 4)
                .transition(.move(edge: .top).combined(with: .opacity))
            } else if let toast = constellation.lastAckToast {
                HStack(spacing: 6) {
                    Image(systemName: "dot.radiowaves.left.and.right")
                        .font(.system(size: 12, weight: .bold))
                        .foregroundColor(ThemeColors.accentCyan)
                    Text(toast)
                        .font(.system(size: 12.5, weight: .semibold))
                        .foregroundColor(.white)
                        .lineLimit(1)
                        .truncationMode(.tail)
                    Button {
                        UIImpactFeedbackGenerator(style: .light).impactOccurred()
                        constellation.clearAckToast()
                    } label: {
                        Image(systemName: "xmark")
                            .font(.system(size: 11, weight: .bold))
                            .foregroundColor(.white.opacity(0.88))
                            .frame(width: 30, height: 30)
                            .background(Color.white.opacity(0.14), in: Circle())
                            .frame(width: 44, height: 44)
                            .contentShape(Rectangle())
                    }
                    .buttonStyle(.plain)
                }
                .padding(.leading, 14)
                .padding(.trailing, 2)
                .frame(minHeight: 44)
                .background(
                    Capsule()
                        .fill(Color.black.opacity(0.78))
                        .background(.ultraThinMaterial, in: Capsule())
                        .overlay(Capsule().strokeBorder(ThemeColors.accentCyan.opacity(0.38), lineWidth: 1))
                )
                .shadow(color: .black.opacity(0.30), radius: 10, y: 4)
                .offset(y: min(0, dragOffsetY))
                .gesture(
                    DragGesture(minimumDistance: 8)
                        .onChanged { value in
                            dragOffsetY = value.translation.height
                        }
                        .onEnded { value in
                            if value.translation.height < -22 {
                                UIImpactFeedbackGenerator(style: .light).impactOccurred()
                                constellation.clearAckToast()
                            }
                            withAnimation(.spring(response: 0.28, dampingFraction: 0.8)) {
                                dragOffsetY = 0
                            }
                        }
                )
                .transition(.move(edge: .top).combined(with: .opacity))
            } else if let candidate = constellation.activeHandoffCandidate,
                      let handoff = candidate.handoff,
                      let url = handoff.url,
                      !url.isEmpty,
                      constellation.dismissedHandoffKey != "\(candidate.deviceKey)|\(url)",
                      PrismStore.shared.activeTab?.url != url {
                HStack(spacing: 4) {
                    Button {
                        UIImpactFeedbackGenerator(style: .light).impactOccurred()
                        onOpenPrismUrl(url, handoff.title)
                    } label: {
                        HStack(spacing: 7) {
                            Image(systemName: candidate.platform.sfSymbolName)
                                .font(.system(size: 12, weight: .bold))
                                .foregroundColor(ThemeColors.accentBlue)
                            Text("\(candidate.displayName):")
                                .font(.system(size: 12, weight: .medium))
                                .foregroundColor(.white.opacity(0.76))
                            Text(handoff.title)
                                .font(.system(size: 12.5, weight: .semibold))
                                .foregroundColor(.white)
                                .lineLimit(1)
                            Image(systemName: "arrow.up.right")
                                .font(.system(size: 11, weight: .bold))
                                .foregroundColor(ThemeColors.accentCyan)
                        }
                        .padding(.leading, 14)
                        .frame(minHeight: 44)
                        .contentShape(Rectangle())
                    }
                    .buttonStyle(.plain)

                    Button {
                        UIImpactFeedbackGenerator(style: .light).impactOccurred()
                        constellation.dismissActiveHandoff()
                    } label: {
                        Image(systemName: "xmark")
                            .font(.system(size: 11, weight: .bold))
                            .foregroundColor(.white.opacity(0.88))
                            .frame(width: 30, height: 30)
                            .background(Color.white.opacity(0.14), in: Circle())
                            .frame(width: 44, height: 44)
                            .contentShape(Rectangle())
                    }
                    .buttonStyle(.plain)
                }
                .padding(.trailing, 2)
                .frame(minHeight: 44)
                .background(
                    Capsule()
                        .fill(Color.black.opacity(0.74))
                        .background(.ultraThinMaterial, in: Capsule())
                        .overlay(Capsule().strokeBorder(ThemeColors.accentBlue.opacity(0.40), lineWidth: 1))
                )
                .shadow(color: .black.opacity(0.30), radius: 10, y: 4)
                .offset(y: min(0, dragOffsetY))
                .gesture(
                    DragGesture(minimumDistance: 8)
                        .onChanged { value in
                            dragOffsetY = value.translation.height
                        }
                        .onEnded { value in
                            if value.translation.height < -22 {
                                UIImpactFeedbackGenerator(style: .light).impactOccurred()
                                constellation.dismissActiveHandoff()
                            }
                            withAnimation(.spring(response: 0.28, dampingFraction: 0.8)) {
                                dragOffsetY = 0
                            }
                        }
                )
                .transition(.move(edge: .top).combined(with: .opacity))
            }
        }
        .padding(.horizontal, 12)
        .animation(.spring(response: 0.32, dampingFraction: 0.8), value: constellation.lastAckToast)
        .animation(.spring(response: 0.32, dampingFraction: 0.8), value: constellation.activeHandoffCandidate?.deviceKey)
        .animation(.spring(response: 0.32, dampingFraction: 0.8), value: constellation.dismissedHandoffKey)
    }
}
