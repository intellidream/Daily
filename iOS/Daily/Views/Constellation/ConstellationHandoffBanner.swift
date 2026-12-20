import SwiftUI
import UIKit
import DailyCore

public struct ConstellationHandoffBanner: View {
    @ObservedObject private var constellation = OrbitConstellationService.shared
    @ObservedObject private var settingsService = SettingsService.shared
    @State private var dragOffsetY: CGFloat = 0
    public var onOpenPrismUrl: (String, String?) -> Void

    public init(onOpenPrismUrl: @escaping (String, String?) -> Void) {
        self.onOpenPrismUrl = onOpenPrismUrl
    }

    public var body: some View {
        let skin = settingsService.settings.uiSkin
        let isLcars = skin.isLcars
        let p = LCARSPalette.forSkin(skin)
        VStack(spacing: 6) {
            if let ring = constellation.activeFindRingAlert {
                HStack(spacing: 10) {
                    Image(systemName: "bell.and.waves.left.and.right.fill")
                        .font(.system(size: 13, weight: .bold))
                        .foregroundColor(isLcars ? p.alert : .orange)
                    Text(isLcars ? "RINGING · \(ring.sourceDeviceName.uppercased())" : "Ringing from \(ring.sourceDeviceName)")
                        .font(isLcars ? .lcars(size: 13, weight: .bold) : .system(size: 12.5, weight: .semibold))
                        .foregroundColor(isLcars ? p.textBright : .white)
                        .lineLimit(1)
                    Button(isLcars ? "STOP" : "Stop") {
                        LCARSSoundEngine.shared.play(.back)
                        UIImpactFeedbackGenerator(style: .medium).impactOccurred()
                        constellation.stopFindRing()
                    }
                    .font(isLcars ? .lcars(size: 12, weight: .bold) : .system(size: 12, weight: .bold))
                    .foregroundColor(isLcars ? p.textOnPill : .black)
                    .padding(.horizontal, 14)
                    .padding(.vertical, 6)
                    .background(isLcars ? p.alert : Color.orange, in: Capsule())
                }
                .padding(.leading, 14)
                .padding(.trailing, 8)
                .padding(.vertical, 6)
                .frame(minHeight: 44)
                .background {
                    if isLcars {
                        Capsule()
                            .fill(Color.black)
                            .overlay(Capsule().strokeBorder(p.alert, lineWidth: 2))
                    } else {
                        Capsule()
                            .fill(Color.black.opacity(0.86))
                            .background(.ultraThinMaterial, in: Capsule())
                            .overlay(Capsule().strokeBorder(Color.orange.opacity(0.75), lineWidth: 1.5))
                    }
                }
                .shadow(color: isLcars ? .clear : .black.opacity(0.35), radius: isLcars ? 0 : 12, y: isLcars ? 0 : 4)
                .transition(.move(edge: .top).combined(with: .opacity))
            } else if let camInvite = constellation.pendingCameraInvite {
                HStack(spacing: 8) {
                    Image(systemName: "video.fill")
                        .font(.system(size: 12, weight: .bold))
                        .foregroundColor(isLcars ? p.primary : ThemeColors.accentCyan)
                    Text(isLcars ? "CAMERA UPLINK · \(camInvite.sourceDeviceName.uppercased())" : "\(camInvite.sourceDeviceName) wants to share camera")
                        .font(isLcars ? .lcars(size: 12.5, weight: .bold) : .system(size: 12, weight: .semibold))
                        .foregroundColor(isLcars ? p.textBright : .white)
                        .lineLimit(1)
                    Button(isLcars ? "ACCEPT" : "Accept") {
                        LCARSSoundEngine.shared.play(.confirm)
                        UIImpactFeedbackGenerator(style: .medium).impactOccurred()
                        Task { await constellation.acceptCameraShare(camInvite) }
                    }
                    .font(isLcars ? .lcars(size: 12, weight: .bold) : .system(size: 11.5, weight: .bold))
                    .foregroundColor(isLcars ? p.textOnPill : .black)
                    .padding(.horizontal, 12)
                    .padding(.vertical, 6)
                    .background(isLcars ? p.success : Color.green, in: Capsule())

                    Button {
                        LCARSSoundEngine.shared.play(.back)
                        UIImpactFeedbackGenerator(style: .light).impactOccurred()
                        Task { await constellation.declineCameraShare(camInvite) }
                    } label: {
                        Image(systemName: "xmark")
                            .font(.system(size: 11, weight: .bold))
                            .foregroundColor(isLcars ? p.textOnPill : .white.opacity(0.88))
                            .frame(width: 30, height: 30)
                            .background(isLcars ? p.alert : Color.white.opacity(0.14), in: Circle())
                    }
                }
                .padding(.leading, 14)
                .padding(.trailing, 8)
                .padding(.vertical, 6)
                .frame(minHeight: 44)
                .background {
                    if isLcars {
                        Capsule()
                            .fill(Color.black)
                            .overlay(Capsule().strokeBorder(p.primary, lineWidth: 2))
                    } else {
                        Capsule()
                            .fill(Color.black.opacity(0.86))
                            .background(.ultraThinMaterial, in: Capsule())
                            .overlay(Capsule().strokeBorder(ThemeColors.accentCyan.opacity(0.72), lineWidth: 1.5))
                    }
                }
                .shadow(color: isLcars ? .clear : .black.opacity(0.35), radius: isLcars ? 0 : 12, y: isLcars ? 0 : 4)
                .transition(.move(edge: .top).combined(with: .opacity))
            } else if let toast = constellation.lastAckToast {
                HStack(spacing: 6) {
                    Image(systemName: "dot.radiowaves.left.and.right")
                        .font(.system(size: 12, weight: .bold))
                        .foregroundColor(isLcars ? p.primary : ThemeColors.accentCyan)
                    Text(isLcars ? toast.uppercased() : toast)
                        .font(isLcars ? .lcars(size: 12.5, weight: .bold) : .system(size: 12.5, weight: .semibold))
                        .foregroundColor(isLcars ? p.textBright : .white)
                        .lineLimit(1)
                        .truncationMode(.tail)
                    Button {
                        LCARSSoundEngine.shared.play(.back)
                        UIImpactFeedbackGenerator(style: .light).impactOccurred()
                        constellation.clearAckToast()
                    } label: {
                        Image(systemName: "xmark")
                            .font(.system(size: 11, weight: .bold))
                            .foregroundColor(isLcars ? p.textOnPill : .white.opacity(0.88))
                            .frame(width: 30, height: 30)
                            .background(isLcars ? p.secondary : Color.white.opacity(0.14), in: Circle())
                            .frame(width: 44, height: 44)
                            .contentShape(Rectangle())
                    }
                    .buttonStyle(.plain)
                }
                .padding(.leading, 14)
                .padding(.trailing, 2)
                .frame(minHeight: 44)
                .background {
                    if isLcars {
                        Capsule()
                            .fill(Color.black)
                            .overlay(Capsule().strokeBorder(p.primary, lineWidth: 2))
                    } else {
                        Capsule()
                            .fill(Color.black.opacity(0.78))
                            .background(.ultraThinMaterial, in: Capsule())
                            .overlay(Capsule().strokeBorder(ThemeColors.accentCyan.opacity(0.38), lineWidth: 1))
                    }
                }
                .shadow(color: isLcars ? .clear : .black.opacity(0.30), radius: isLcars ? 0 : 10, y: isLcars ? 0 : 4)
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
                        LCARSSoundEngine.shared.play(.scan)
                        UIImpactFeedbackGenerator(style: .light).impactOccurred()
                        onOpenPrismUrl(url, handoff.title)
                    } label: {
                        HStack(spacing: 7) {
                            Image(systemName: candidate.platform.sfSymbolName)
                                .font(.system(size: 12, weight: .bold))
                                .foregroundColor(isLcars ? p.secondary : ThemeColors.accentBlue)
                            Text(isLcars ? "DROP · \(candidate.displayName.uppercased()):" : "\(candidate.displayName):")
                                .font(isLcars ? .lcars(size: 11.5, weight: .bold) : .system(size: 12, weight: .medium))
                                .foregroundColor(isLcars ? p.secondary : .white.opacity(0.76))
                            Text(isLcars ? handoff.title.uppercased() : handoff.title)
                                .font(isLcars ? .lcars(size: 12, weight: .bold) : .system(size: 12.5, weight: .semibold))
                                .foregroundColor(isLcars ? p.textBright : .white)
                                .lineLimit(1)
                            Image(systemName: "arrow.up.right")
                                .font(.system(size: 11, weight: .bold))
                                .foregroundColor(isLcars ? p.primary : ThemeColors.accentCyan)
                        }
                        .padding(.leading, 14)
                        .frame(minHeight: 44)
                        .contentShape(Rectangle())
                    }
                    .buttonStyle(.plain)

                    Button {
                        LCARSSoundEngine.shared.play(.back)
                        UIImpactFeedbackGenerator(style: .light).impactOccurred()
                        constellation.dismissActiveHandoff()
                    } label: {
                        Image(systemName: "xmark")
                            .font(.system(size: 11, weight: .bold))
                            .foregroundColor(isLcars ? p.textOnPill : .white.opacity(0.88))
                            .frame(width: 30, height: 30)
                            .background(isLcars ? p.secondary : Color.white.opacity(0.14), in: Circle())
                            .frame(width: 44, height: 44)
                            .contentShape(Rectangle())
                    }
                    .buttonStyle(.plain)
                }
                .padding(.trailing, 2)
                .frame(minHeight: 44)
                .background {
                    if isLcars {
                        Capsule()
                            .fill(Color.black)
                            .overlay(Capsule().strokeBorder(p.secondary, lineWidth: 2))
                    } else {
                        Capsule()
                            .fill(Color.black.opacity(0.74))
                            .background(.ultraThinMaterial, in: Capsule())
                            .overlay(Capsule().strokeBorder(ThemeColors.accentBlue.opacity(0.40), lineWidth: 1))
                    }
                }
                .shadow(color: isLcars ? .clear : .black.opacity(0.30), radius: isLcars ? 0 : 10, y: isLcars ? 0 : 4)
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
