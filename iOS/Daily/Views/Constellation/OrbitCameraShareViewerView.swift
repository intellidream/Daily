import SwiftUI
import UIKit
import DailyCore

@MainActor
private final class MobileCameraFrameStore: ObservableObject {
    static let shared = MobileCameraFrameStore()

    @Published var frames: [String: UIImage] = [:]

    private let decodeQueue = DispatchQueue(label: "com.intellidream.daily.orbit.iosdec", qos: .userInitiated)
    private let gate = MobileDecodeDropGate()

    private init() {
        wire()
    }

    func wire() {
        let queue = decodeQueue
        let dropGate = gate
        OrbitConstellationService.shared.onIncomingCameraFrame = { sessionId, jpegData in
            guard dropGate.tryAcquire(sessionId) else { return }
            queue.async {
                let image = UIImage(data: jpegData)
                dropGate.release(sessionId)
                guard let image else { return }
                Task { @MainActor in
                    MobileCameraFrameStore.shared.frames[sessionId] = image
                }
            }
        }
        OrbitConstellationService.shared.onCameraSessionRemoved = { sessionId in
            Task { @MainActor in
                MobileCameraFrameStore.shared.frames.removeValue(forKey: sessionId)
            }
        }
    }
}

private final class MobileDecodeDropGate: @unchecked Sendable {
    private let lock = NSLock()
    private var busy: Set<String> = []

    func tryAcquire(_ sid: String) -> Bool {
        lock.lock()
        defer { lock.unlock() }
        if busy.contains(sid) { return false }
        busy.insert(sid)
        return true
    }

    func release(_ sid: String) {
        lock.lock()
        busy.remove(sid)
        lock.unlock()
    }
}

public struct OrbitCameraShareViewerView: View {
    @ObservedObject private var constellation = OrbitConstellationService.shared
    @ObservedObject private var frameStore = MobileCameraFrameStore.shared
    @Environment(\.horizontalSizeClass) private var horizontalSizeClass

    @State private var nowMs: Int64 = Int64(Date().timeIntervalSince1970 * 1000)
    private let ticker = Timer.publish(every: 1, on: .main, in: .common).autoconnect()

    public init() {}

    public var body: some View {
        ZStack {
            Color.black.ignoresSafeArea()

            let cams = constellation.activeIncomingCameras
            if cams.isEmpty {
                VStack(spacing: 12) {
                    ProgressView().tint(ThemeColors.accentCyan)
                    Text("Waiting for camera stream...")
                        .font(.system(size: 13, weight: .semibold))
                        .foregroundColor(.white.opacity(0.75))
                    Button("Close") {
                        Task { await constellation.stopAllIncomingCameras() }
                    }
                    .font(.system(size: 13, weight: .bold))
                    .foregroundColor(.black)
                    .padding(.horizontal, 18)
                    .padding(.vertical, 8)
                    .background(ThemeColors.accentCyan, in: Capsule())
                }
            } else if cams.count >= 2 && horizontalSizeClass == .regular {
                HStack(spacing: 8) {
                    ForEach(cams.prefix(2)) { cam in
                        cameraCard(cam)
                    }
                }
                .padding(8)
            } else if let cam = cams.first {
                cameraCard(cam)
            }
        }
        .onAppear {
            UIApplication.shared.isIdleTimerDisabled = true
            frameStore.wire()
        }
        .onDisappear {
            UIApplication.shared.isIdleTimerDisabled = false
        }
        .onReceive(ticker) { _ in
            nowMs = Int64(Date().timeIntervalSince1970 * 1000)
        }
    }

    private func cameraCard(_ session: OrbitCameraStreamSession) -> some View {
        ZStack {
            Color.black

            if let image = frameStore.frames[session.sessionId] {
                Image(uiImage: image)
                    .resizable()
                    .aspectRatio(contentMode: .fit)
                    .frame(maxWidth: .infinity, maxHeight: .infinity)
            } else {
                VStack(spacing: 10) {
                    ProgressView().tint(ThemeColors.accentCyan)
                    Text(session.statusText)
                        .font(.system(size: 12.5, weight: .medium))
                        .foregroundColor(.white.opacity(0.78))
                    Button("Retry") {
                        constellation.retryIncomingCamera(sessionId: session.sessionId)
                    }
                    .font(.system(size: 12, weight: .bold))
                    .foregroundColor(.black)
                    .padding(.horizontal, 14)
                    .padding(.vertical, 6)
                    .background(ThemeColors.accentCyan, in: Capsule())
                }
            }

            VStack {
                HStack {
                    Button {
                        Task { await constellation.disconnectIncomingCamera(sessionId: session.sessionId) }
                    } label: {
                        Image(systemName: "xmark")
                            .font(.system(size: 14, weight: .bold))
                            .foregroundColor(.white)
                            .frame(width: 38, height: 38)
                            .background(Color.black.opacity(0.62), in: Circle())
                    }

                    Spacer()

                    HStack(spacing: 6) {
                        Circle()
                            .fill(session.isConnected ? Color.green : Color.orange)
                            .frame(width: 7, height: 7)
                        Text(session.deviceName)
                            .font(.system(size: 12, weight: .bold))
                            .foregroundColor(.white)
                        Text("\(session.fps) fps · LAN")
                            .font(.system(size: 11, weight: .semibold, design: .monospaced))
                            .foregroundColor(ThemeColors.accentCyan)
                    }
                    .padding(.horizontal, 12)
                    .padding(.vertical, 6)
                    .background(Color.black.opacity(0.65), in: Capsule())

                    Spacer()

                    if session.isRecording, let startMs = session.recStartedAtMs {
                        let sec = max(0, Int((nowMs - startMs) / 1000))
                        HStack(spacing: 4) {
                            Circle().fill(Color.red).frame(width: 7, height: 7)
                            Text(String(format: "%02d:%02d", sec / 60, sec % 60))
                                .font(.system(size: 11, weight: .bold, design: .monospaced))
                                .foregroundColor(.white)
                        }
                        .padding(.horizontal, 9)
                        .padding(.vertical, 5)
                        .background(Color.red.opacity(0.8), in: Capsule())
                    } else {
                        Color.clear.frame(width: 38, height: 38)
                    }
                }
                .padding(.horizontal, 16)
                .padding(.top, 14)

                Spacer()

                HStack(spacing: 8) {
                    Button {
                        Task { await constellation.sendCameraControl(sessionId: session.sessionId, targetDeviceKey: session.deviceKey, cmd: "flip") }
                    } label: {
                        Image(systemName: "arrow.triangle.2.circlepath.camera")
                            .font(.system(size: 13, weight: .bold))
                            .foregroundColor(.white)
                            .frame(width: 36, height: 36)
                            .background(Color.black.opacity(0.65), in: Circle())
                    }

                    if session.availableZooms.count > 1 {
                        ForEach(session.availableZooms, id: \.self) { factor in
                            let selected = abs(session.zoom - factor) < 0.18
                            let valStr = String(format: "%.2f", factor)
                            Button(OrbitConstellationEngine.formatZoomLabel(factor)) {
                                Task { await constellation.sendCameraControl(sessionId: session.sessionId, targetDeviceKey: session.deviceKey, cmd: "zoom", value: valStr) }
                            }
                            .font(.system(size: 11.5, weight: .bold))
                            .foregroundColor(selected ? .black : .white)
                            .padding(.horizontal, 10)
                            .padding(.vertical, 7)
                            .background((selected ? ThemeColors.accentCyan : Color.black.opacity(0.65)), in: Capsule())
                        }
                    }

                    if session.facing == "back" {
                        Button {
                            Task { await constellation.sendCameraControl(sessionId: session.sessionId, targetDeviceKey: session.deviceKey, cmd: "torch", value: "toggle") }
                        } label: {
                            Image(systemName: session.torchOn ? "flashlight.on.fill" : "flashlight.off.fill")
                                .font(.system(size: 13, weight: .bold))
                                .foregroundColor(session.torchOn ? .yellow : .white)
                                .frame(width: 36, height: 36)
                                .background((session.torchOn ? Color.yellow.opacity(0.32) : Color.black.opacity(0.65)), in: Circle())
                        }
                    }

                    Button {
                        let cmd = session.isRecording ? "rec_stop" : "rec_start"
                        Task { await constellation.sendCameraControl(sessionId: session.sessionId, targetDeviceKey: session.deviceKey, cmd: cmd) }
                    } label: {
                        HStack(spacing: 4) {
                            Image(systemName: session.isRecording ? "stop.fill" : "record.circle")
                                .font(.system(size: 12, weight: .bold))
                            Text(session.isRecording ? "Stop" : "REC")
                                .font(.system(size: 11.5, weight: .bold))
                        }
                        .foregroundColor(.white)
                        .padding(.horizontal, 11)
                        .padding(.vertical, 7)
                        .background((session.isRecording ? Color.red : Color.red.opacity(0.45)), in: Capsule())
                    }
                }
                .padding(.bottom, 26)
            }
        }
        .clipShape(RoundedRectangle(cornerRadius: 16))
    }
}
