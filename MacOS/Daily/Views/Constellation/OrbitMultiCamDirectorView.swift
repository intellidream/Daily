import SwiftUI
import AppKit
import DailyCore

@MainActor
public final class OrbitMultiCamFrameStore: ObservableObject {
    public static let shared = OrbitMultiCamFrameStore()

    @Published public private(set) var frames: [String: NSImage] = [:]
    @Published public var focusedSessionId: String? = nil

    private let decodeQueue = DispatchQueue(label: "com.intellidream.daily.orbit.macdec", qos: .userInitiated)
    private let decodingState = DecodingDropGate()

    private init() {
        wireConstellation()
    }

    public func wireConstellation() {
        let obsServer = OrbitLocalObsMjpegServer.shared
        let gate = decodingState
        let queue = decodeQueue
        OrbitConstellationService.shared.onIncomingCameraFrame = { sessionId, jpegData in
            obsServer.pushFrame(sessionId: sessionId, jpegData: jpegData)
            guard gate.tryAcquire(sessionId) else { return }
            queue.async {
                let image = NSImage(data: jpegData)
                gate.release(sessionId)
                guard let image else { return }
                Task { @MainActor in
                    OrbitMultiCamFrameStore.shared.frames[sessionId] = image
                }
            }
        }
        OrbitConstellationService.shared.onCameraSessionRemoved = { sessionId in
            Task { @MainActor in
                OrbitMultiCamFrameStore.shared.frames.removeValue(forKey: sessionId)
                OrbitLocalObsMjpegServer.shared.unregisterSession(sessionId)
                if OrbitMultiCamFrameStore.shared.focusedSessionId == sessionId {
                    let next = OrbitConstellationService.shared.activeIncomingCameras.first?.sessionId
                    OrbitMultiCamFrameStore.shared.setFocus(next)
                }
                if OrbitConstellationService.shared.activeIncomingCameras.isEmpty {
                    OrbitLocalObsMjpegServer.shared.stop()
                }
            }
        }
    }

    public func syncSessions(_ sessions: [OrbitCameraStreamSession]) {
        if sessions.isEmpty {
            focusedSessionId = nil
            frames.removeAll()
            OrbitLocalObsMjpegServer.shared.stop()
            return
        }
        OrbitLocalObsMjpegServer.shared.ensureStarted()
        for s in sessions {
            let slug = OrbitConstellationEngine.cameraFeedSlug(for: s.deviceName)
            OrbitLocalObsMjpegServer.shared.registerSession(sessionId: s.sessionId, slug: slug)
        }
        if let cur = focusedSessionId, sessions.contains(where: { $0.sessionId == cur }) {
            OrbitLocalObsMjpegServer.shared.setFocusedSession(cur)
        } else {
            setFocus(sessions.first?.sessionId)
        }
    }

    public func setFocus(_ sessionId: String?) {
        focusedSessionId = sessionId
        OrbitLocalObsMjpegServer.shared.setFocusedSession(sessionId)
    }
}

private final class DecodingDropGate: @unchecked Sendable {
    private let lock = NSLock()
    private var busy: Set<String> = []

    func tryAcquire(_ sessionId: String) -> Bool {
        lock.lock()
        defer { lock.unlock() }
        if busy.contains(sessionId) { return false }
        busy.insert(sessionId)
        return true
    }

    func release(_ sessionId: String) {
        lock.lock()
        busy.remove(sessionId)
        lock.unlock()
    }
}

public struct OrbitMultiCamDirectorView: View {
    @ObservedObject private var constellation = OrbitConstellationService.shared
    @ObservedObject private var frameStore = OrbitMultiCamFrameStore.shared
    @ObservedObject private var obsServer = OrbitLocalObsMjpegServer.shared

    @State private var nowMs: Int64 = Int64(Date().timeIntervalSince1970 * 1000)
    @State private var showObsHelp: Bool = false
    @State private var copiedTag: String? = nil

    private let timer = Timer.publish(every: 1, on: .main, in: .common).autoconnect()

    public init() {}

    private var anyRecording: Bool {
        constellation.activeIncomingCameras.contains(where: { $0.isRecording })
    }

    private var allRecordingEarliestStartMs: Int64? {
        constellation.activeIncomingCameras.compactMap(\.recStartedAtMs).min()
    }

    public var body: some View {
        ZStack {
            LinearGradient(
                colors: [Color(red: 0.04, green: 0.06, blue: 0.12), Color(red: 0.02, green: 0.03, blue: 0.07)],
                startPoint: .topLeading,
                endPoint: .bottomTrailing
            )
            .ignoresSafeArea()

            VStack(spacing: 12) {
                directorTopBar

                if constellation.activeIncomingCameras.isEmpty {
                    emptyStateView
                } else {
                    cameraGridView
                }
            }
            .padding(14)
        }
        .onAppear {
            frameStore.wireConstellation()
            frameStore.syncSessions(constellation.activeIncomingCameras)
        }
        .onChange(of: constellation.activeIncomingCameras.map(\.sessionId)) { _, _ in
            frameStore.syncSessions(constellation.activeIncomingCameras)
        }
        .onReceive(timer) { _ in
            nowMs = Int64(Date().timeIntervalSince1970 * 1000)
        }
    }

    private var directorTopBar: some View {
        HStack(spacing: 10) {
            HStack(spacing: 7) {
                Circle()
                    .fill(constellation.activeIncomingCameras.contains(where: { $0.isConnected }) ? Color.green : Color.orange)
                    .frame(width: 8, height: 8)
                Text("Multi-Cam Director")
                    .font(.system(size: 13.5, weight: .bold, design: .rounded))
                    .foregroundColor(.white)
                Text("\(constellation.activeIncomingCameras.count)/3 · LAN Direct · 0 B Egress")
                    .font(.system(size: 11, weight: .semibold))
                    .foregroundColor(ThemeColors.accentCyan)
            }

            Spacer()

            if let url = obsServer.activeStreamUrl() {
                HStack(spacing: 6) {
                    Image(systemName: "video.badge.checkmark")
                        .font(.system(size: 11, weight: .bold))
                        .foregroundColor(.green)
                    Text(url)
                        .font(.system(size: 10.5, weight: .medium, design: .monospaced))
                        .foregroundColor(.white.opacity(0.85))
                        .lineLimit(1)
                    Button(copiedTag == "active" ? "Copied" : "Copy OBS") {
                        copyToClipboard(url, tag: "active")
                    }
                    .font(.system(size: 10.5, weight: .bold))
                    .foregroundColor(.black)
                    .padding(.horizontal, 9)
                    .padding(.vertical, 4)
                    .background(copiedTag == "active" ? Color.green : ThemeColors.accentCyan, in: Capsule())
                    .buttonStyle(.plain)

                    Button {
                        showObsHelp.toggle()
                    } label: {
                        Image(systemName: "questionmark.circle.fill")
                            .font(.system(size: 13))
                            .foregroundColor(.white.opacity(0.75))
                    }
                    .buttonStyle(.plain)
                    .popover(isPresented: $showObsHelp) {
                        obsHelpPopover
                    }
                }
                .padding(.horizontal, 10)
                .padding(.vertical, 5)
                .background(Color.white.opacity(0.08), in: Capsule())
            }

            if !constellation.activeIncomingCameras.isEmpty {
                Button {
                    NSHapticFeedbackManager.defaultPerformer.perform(.generic, performanceTime: .now)
                    let nextStart = !anyRecording
                    Task { await constellation.sendRecordAllCameras(start: nextStart) }
                } label: {
                    HStack(spacing: 5) {
                        Image(systemName: anyRecording ? "stop.fill" : "record.circle")
                            .font(.system(size: 11, weight: .bold))
                        if anyRecording, let startMs = allRecordingEarliestStartMs {
                            let sec = max(0, Int((nowMs - startMs) / 1000))
                            Text(String(format: "Stop All (%02d:%02d)", sec / 60, sec % 60))
                                .font(.system(size: 11.5, weight: .bold, design: .monospaced))
                        } else {
                            Text("Record All")
                                .font(.system(size: 11.5, weight: .bold))
                        }
                    }
                    .foregroundColor(.white)
                    .padding(.horizontal, 12)
                    .padding(.vertical, 6)
                    .background(anyRecording ? Color.red : Color.red.opacity(0.32), in: Capsule())
                    .overlay(Capsule().strokeBorder(Color.red.opacity(0.65), lineWidth: 1))
                }
                .buttonStyle(.plain)

                Button("End All") {
                    Task {
                        await constellation.stopAllIncomingCameras()
                        OrbitMultiCamWindowController.shared.close()
                    }
                }
                .font(.system(size: 11.5, weight: .semibold))
                .foregroundColor(.white.opacity(0.85))
                .padding(.horizontal, 10)
                .padding(.vertical, 6)
                .background(Color.white.opacity(0.10), in: Capsule())
                .buttonStyle(.plain)
            }
        }
        .padding(.horizontal, 12)
        .padding(.vertical, 8)
        .background(Color.white.opacity(0.06), in: RoundedRectangle(cornerRadius: 12))
    }

    private var obsHelpPopover: some View {
        let portStr = obsServer.activePort.map(String.init) ?? "19847"
        return VStack(alignment: .leading, spacing: 8) {
            Text("OBS Studio & Zoom / Meet")
                .font(.system(size: 13, weight: .bold))
            Text("1. In OBS Studio, add a Media Source (uncheck Local File, Input = active.mjpeg) OR a Browser Source (URL = http://127.0.0.1:\(portStr)/cam/active).")
                .font(.system(size: 11.5))
            Text("2. Click any camera tile below to switch the live OBS /cam/active feed seamlessly.")
                .font(.system(size: 11.5))
            Text("3. Start OBS Virtual Camera and choose \"OBS Virtual Camera\" in Zoom, Google Meet, or Teams.")
                .font(.system(size: 11.5))
        }
        .padding(14)
        .frame(width: 320)
    }

    private var emptyStateView: some View {
        VStack(spacing: 10) {
            Spacer()
            Image(systemName: "video.slash")
                .font(.system(size: 36))
                .foregroundColor(.white.opacity(0.4))
            Text("No active camera streams")
                .font(.system(size: 14, weight: .semibold))
                .foregroundColor(.white.opacity(0.75))
            Text("Tap \"Share Cam\" from a phone or Accept an incoming camera invite.")
                .font(.system(size: 12))
                .foregroundColor(.white.opacity(0.5))
            Spacer()
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity)
    }

    @ViewBuilder
    private var cameraGridView: some View {
        let cams = constellation.activeIncomingCameras
        if cams.count == 1, let first = cams.first {
            cameraTile(first)
        } else if cams.count == 2 {
            HStack(spacing: 12) {
                ForEach(cams) { cam in
                    cameraTile(cam)
                }
            }
        } else {
            VStack(spacing: 12) {
                HStack(spacing: 12) {
                    ForEach(cams.prefix(2)) { cam in
                        cameraTile(cam)
                    }
                }
                if cams.count > 2 {
                    cameraTile(cams[2])
                }
            }
        }
    }

    private func cameraTile(_ session: OrbitCameraStreamSession) -> some View {
        let isFocused = frameStore.focusedSessionId == session.sessionId
        let slug = OrbitConstellationEngine.cameraFeedSlug(for: session.deviceName)
        let perCamUrl = obsServer.streamUrl(forSlug: slug)

        return ZStack {
            Color.black

            if let image = frameStore.frames[session.sessionId] {
                Image(nsImage: image)
                    .resizable()
                    .aspectRatio(contentMode: .fit)
                    .frame(maxWidth: .infinity, maxHeight: .infinity)
            } else {
                VStack(spacing: 8) {
                    ProgressView()
                        .tint(ThemeColors.accentCyan)
                    Text(session.statusText)
                        .font(.system(size: 12, weight: .medium))
                        .foregroundColor(.white.opacity(0.75))
                    Button("Retry") {
                        constellation.retryIncomingCamera(sessionId: session.sessionId)
                    }
                    .font(.system(size: 11, weight: .bold))
                    .foregroundColor(.black)
                    .padding(.horizontal, 12)
                    .padding(.vertical, 5)
                    .background(ThemeColors.accentCyan, in: Capsule())
                    .buttonStyle(.plain)
                }
            }

            VStack {
                // Top Overlay
                HStack(spacing: 6) {
                    HStack(spacing: 5) {
                        Image(systemName: session.platform.sfSymbolName)
                            .font(.system(size: 11, weight: .bold))
                            .foregroundColor(ThemeColors.accentCyan)
                        Text(session.deviceName)
                            .font(.system(size: 12, weight: .bold))
                            .foregroundColor(.white)
                        Text("\(session.fps) fps")
                            .font(.system(size: 10.5, weight: .semibold, design: .monospaced))
                            .foregroundColor(session.isConnected ? .green : .orange)
                    }
                    .padding(.horizontal, 9)
                    .padding(.vertical, 4)
                    .background(Color.black.opacity(0.65), in: Capsule())

                    if isFocused {
                        Text("OBS ACTIVE")
                            .font(.system(size: 9.5, weight: .heavy))
                            .foregroundColor(.black)
                            .padding(.horizontal, 7)
                            .padding(.vertical, 3)
                            .background(ThemeColors.accentCyan, in: Capsule())
                    }

                    if session.isRecording, let startMs = session.recStartedAtMs {
                        let sec = max(0, Int((nowMs - startMs) / 1000))
                        HStack(spacing: 4) {
                            Circle().fill(Color.red).frame(width: 6, height: 6)
                            Text(String(format: "REC %02d:%02d", sec / 60, sec % 60))
                                .font(.system(size: 10, weight: .bold, design: .monospaced))
                                .foregroundColor(.white)
                        }
                        .padding(.horizontal, 7)
                        .padding(.vertical, 3)
                        .background(Color.red.opacity(0.75), in: Capsule())
                    }

                    Spacer()

                    if let perCamUrl {
                        Button(copiedTag == session.sessionId ? "URL Copied" : "OBS URL") {
                            copyToClipboard(perCamUrl, tag: session.sessionId)
                        }
                        .font(.system(size: 10, weight: .semibold))
                        .foregroundColor(.white)
                        .padding(.horizontal, 8)
                        .padding(.vertical, 4)
                        .background(Color.black.opacity(0.65), in: Capsule())
                        .buttonStyle(.plain)
                    }

                    Button {
                        Task { await constellation.disconnectIncomingCamera(sessionId: session.sessionId) }
                    } label: {
                        Image(systemName: "xmark")
                            .font(.system(size: 10.5, weight: .bold))
                            .foregroundColor(.white)
                            .frame(width: 24, height: 24)
                            .background(Color.black.opacity(0.72), in: Circle())
                    }
                    .buttonStyle(.plain)
                }
                .padding(10)

                Spacer()

                // Bottom Control Strip
                HStack(spacing: 6) {
                    tileControlButton("Flip", icon: "arrow.triangle.2.circlepath.camera") {
                        Task { await constellation.sendCameraControl(sessionId: session.sessionId, targetDeviceKey: session.deviceKey, cmd: "flip") }
                    }
                    if session.availableZooms.count > 1 {
                        ForEach(session.availableZooms, id: \.self) { factor in
                            let selected = abs(session.zoom - factor) < 0.18
                            let valStr = String(format: "%.2f", factor)
                            Button(OrbitConstellationEngine.formatZoomLabel(factor)) {
                                Task { await constellation.sendCameraControl(sessionId: session.sessionId, targetDeviceKey: session.deviceKey, cmd: "zoom", value: valStr) }
                            }
                            .font(.system(size: 10.5, weight: .bold))
                            .foregroundColor(selected ? .black : .white)
                            .padding(.horizontal, 8)
                            .padding(.vertical, 5)
                            .background((selected ? ThemeColors.accentCyan : Color.black.opacity(0.65)), in: Capsule())
                            .buttonStyle(.plain)
                        }
                    }
                    if session.facing == "back" {
                        Button {
                            Task { await constellation.sendCameraControl(sessionId: session.sessionId, targetDeviceKey: session.deviceKey, cmd: "torch", value: "toggle") }
                        } label: {
                            Image(systemName: session.torchOn ? "flashlight.on.fill" : "flashlight.off.fill")
                                .font(.system(size: 11, weight: .bold))
                                .foregroundColor(session.torchOn ? .yellow : .white)
                                .padding(.horizontal, 9)
                                .padding(.vertical, 5)
                                .background((session.torchOn ? Color.yellow.opacity(0.32) : Color.black.opacity(0.65)), in: Capsule())
                        }
                        .buttonStyle(.plain)
                    }
                    Button {
                        let cmd = session.isRecording ? "rec_stop" : "rec_start"
                        Task { await constellation.sendCameraControl(sessionId: session.sessionId, targetDeviceKey: session.deviceKey, cmd: cmd) }
                    } label: {
                        Label(session.isRecording ? "Stop Rec" : "Rec", systemImage: session.isRecording ? "stop.fill" : "record.circle")
                            .font(.system(size: 10.5, weight: .bold))
                            .foregroundColor(.white)
                            .padding(.horizontal, 9)
                            .padding(.vertical, 5)
                            .background((session.isRecording ? Color.red : Color.red.opacity(0.42)), in: Capsule())
                    }
                    .buttonStyle(.plain)
                }
                .padding(10)
            }
        }
        .clipShape(RoundedRectangle(cornerRadius: 14))
        .overlay(
            RoundedRectangle(cornerRadius: 14)
                .strokeBorder(isFocused ? ThemeColors.accentCyan : Color.white.opacity(0.14), lineWidth: isFocused ? 2.5 : 1)
        )
        .contentShape(Rectangle())
        .onTapGesture {
            frameStore.setFocus(session.sessionId)
        }
    }

    private func tileControlButton(_ title: String, icon: String, action: @escaping () -> Void) -> some View {
        Button {
            NSHapticFeedbackManager.defaultPerformer.perform(.generic, performanceTime: .now)
            action()
        } label: {
            Label(title, systemImage: icon)
                .font(.system(size: 10.5, weight: .semibold))
                .foregroundColor(.white)
                .padding(.horizontal, 9)
                .padding(.vertical, 5)
                .background(Color.black.opacity(0.65), in: Capsule())
        }
        .buttonStyle(.plain)
    }

    private func copyToClipboard(_ value: String, tag: String) {
        NSPasteboard.general.clearContents()
        NSPasteboard.general.setString(value, forType: .string)
        copiedTag = tag
        Task { @MainActor in
            try? await Task.sleep(nanoseconds: 1_800_000_000)
            if copiedTag == tag { copiedTag = nil }
        }
    }
}
