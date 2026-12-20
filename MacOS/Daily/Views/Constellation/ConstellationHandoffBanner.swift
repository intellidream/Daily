import SwiftUI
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
                        .font(.system(size: 12, weight: .bold))
                        .foregroundColor(isLcars ? p.alert : .orange)
                    Text(isLcars ? "RINGING · \(ring.sourceDeviceName.uppercased())" : "Ringing from \(ring.sourceDeviceName)")
                        .font(isLcars ? .lcars(size: 12.5, weight: .bold) : .system(size: 12, weight: .semibold))
                        .foregroundColor(isLcars ? p.textBright : .white)
                        .lineLimit(1)
                    Button(isLcars ? "STOP" : "Stop") {
                        LCARSSoundEngine.shared.play(.back)
                        NSHapticFeedbackManager.defaultPerformer.perform(.generic, performanceTime: .now)
                        constellation.stopFindRing()
                    }
                    .font(isLcars ? .lcars(size: 11.5, weight: .bold) : .system(size: 11, weight: .bold))
                    .foregroundColor(isLcars ? p.textOnPill : .black)
                    .padding(.horizontal, 12)
                    .padding(.vertical, 5)
                    .background(isLcars ? p.alert : Color.orange, in: Capsule())
                    .buttonStyle(.plain)
                }
                .padding(.leading, 14)
                .padding(.trailing, 8)
                .padding(.vertical, 8)
                .frame(minHeight: 40)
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
                        .font(isLcars ? .lcars(size: 12, weight: .bold) : .system(size: 12, weight: .semibold))
                        .foregroundColor(isLcars ? p.textBright : .white)
                        .lineLimit(1)
                    Button(isLcars ? "ACCEPT" : "Accept") {
                        LCARSSoundEngine.shared.play(.confirm)
                        NSHapticFeedbackManager.defaultPerformer.perform(.generic, performanceTime: .now)
                        Task { await constellation.acceptCameraShare(camInvite) }
                    }
                    .font(isLcars ? .lcars(size: 11.5, weight: .bold) : .system(size: 11, weight: .bold))
                    .foregroundColor(isLcars ? p.textOnPill : .black)
                    .padding(.horizontal, 12)
                    .padding(.vertical, 5)
                    .background(isLcars ? p.success : Color.green, in: Capsule())
                    .buttonStyle(.plain)

                    Button {
                        LCARSSoundEngine.shared.play(.back)
                        NSHapticFeedbackManager.defaultPerformer.perform(.generic, performanceTime: .now)
                        Task { await constellation.declineCameraShare(camInvite) }
                    } label: {
                        Image(systemName: "xmark")
                            .font(.system(size: 10.5, weight: .bold))
                            .foregroundColor(isLcars ? p.textOnPill : .white.opacity(0.85))
                            .frame(width: 26, height: 26)
                            .background(isLcars ? p.alert : Color.white.opacity(0.14), in: Circle())
                    }
                    .buttonStyle(.plain)
                }
                .padding(.leading, 14)
                .padding(.trailing, 8)
                .padding(.vertical, 6)
                .frame(minHeight: 40)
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
                HStack(spacing: 8) {
                    Image(systemName: "dot.radiowaves.left.and.right")
                        .font(.system(size: 11.5, weight: .bold))
                        .foregroundColor(isLcars ? p.primary : ThemeColors.accentCyan)
                    Text(isLcars ? toast.uppercased() : toast)
                        .font(isLcars ? .lcars(size: 12, weight: .bold) : .system(size: 12, weight: .semibold))
                        .foregroundColor(isLcars ? p.textBright : .white)
                        .lineLimit(1)
                    Button {
                        LCARSSoundEngine.shared.play(.back)
                        NSHapticFeedbackManager.defaultPerformer.perform(.generic, performanceTime: .now)
                        constellation.clearAckToast()
                    } label: {
                        Image(systemName: "xmark")
                            .font(.system(size: 10.5, weight: .bold))
                            .foregroundColor(isLcars ? p.textOnPill : .white.opacity(0.85))
                            .frame(width: 28, height: 28)
                            .background(isLcars ? p.secondary : Color.white.opacity(0.12), in: Circle())
                            .contentShape(Circle())
                    }
                    .buttonStyle(.plain)
                }
                .padding(.leading, 14)
                .padding(.trailing, 6)
                .padding(.vertical, 5)
                .frame(minHeight: 40)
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
                .shadow(color: isLcars ? .clear : .black.opacity(0.3), radius: isLcars ? 0 : 10, y: isLcars ? 0 : 4)
                .offset(y: min(0, dragOffsetY))
                .gesture(
                    DragGesture(minimumDistance: 6)
                        .onChanged { value in
                            dragOffsetY = value.translation.height
                        }
                        .onEnded { value in
                            if value.translation.height < -20 {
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
                HStack(spacing: 6) {
                    Button {
                        LCARSSoundEngine.shared.play(.scan)
                        NSHapticFeedbackManager.defaultPerformer.perform(.generic, performanceTime: .now)
                        onOpenPrismUrl(url, handoff.title)
                    } label: {
                        HStack(spacing: 7) {
                            Image(systemName: candidate.platform.sfSymbolName)
                                .font(.system(size: 11.5, weight: .bold))
                                .foregroundColor(isLcars ? p.secondary : ThemeColors.accentBlue)
                            Text(isLcars ? "DROP · \(candidate.displayName.uppercased()):" : "\(candidate.displayName):")
                                .font(isLcars ? .lcars(size: 11, weight: .bold) : .system(size: 11.5, weight: .medium))
                                .foregroundColor(isLcars ? p.secondary : .white.opacity(0.75))
                            Text(isLcars ? handoff.title.uppercased() : handoff.title)
                                .font(isLcars ? .lcars(size: 12, weight: .bold) : .system(size: 12, weight: .semibold))
                                .foregroundColor(isLcars ? p.textBright : .white)
                                .lineLimit(1)
                                .frame(maxWidth: 200, alignment: .leading)
                            Image(systemName: "arrow.up.right")
                                .font(.system(size: 10.5, weight: .bold))
                                .foregroundColor(isLcars ? p.primary : ThemeColors.accentCyan)
                        }
                        .padding(.leading, 14)
                        .padding(.vertical, 8)
                        .contentShape(Rectangle())
                    }
                    .buttonStyle(.plain)

                    Button {
                        LCARSSoundEngine.shared.play(.back)
                        NSHapticFeedbackManager.defaultPerformer.perform(.generic, performanceTime: .now)
                        constellation.dismissActiveHandoff()
                    } label: {
                        Image(systemName: "xmark")
                            .font(.system(size: 10.5, weight: .bold))
                            .foregroundColor(isLcars ? p.textOnPill : .white.opacity(0.85))
                            .frame(width: 28, height: 28)
                            .background(isLcars ? p.secondary : Color.white.opacity(0.12), in: Circle())
                            .contentShape(Circle())
                    }
                    .buttonStyle(.plain)
                    .padding(.trailing, 6)
                }
                .frame(minHeight: 40)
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
                .shadow(color: isLcars ? .clear : .black.opacity(0.3), radius: isLcars ? 0 : 10, y: isLcars ? 0 : 4)
                .offset(y: min(0, dragOffsetY))
                .gesture(
                    DragGesture(minimumDistance: 6)
                        .onChanged { value in
                            dragOffsetY = value.translation.height
                        }
                        .onEnded { value in
                            if value.translation.height < -20 {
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
        .animation(.spring(response: 0.32, dampingFraction: 0.8), value: constellation.lastAckToast)
        .animation(.spring(response: 0.32, dampingFraction: 0.8), value: constellation.activeHandoffCandidate?.deviceKey)
        .animation(.spring(response: 0.32, dampingFraction: 0.8), value: constellation.dismissedHandoffKey)
    }
}
