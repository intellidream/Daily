import SwiftUI
import UIKit
import AVFoundation
import CoreImage
import Photos
import DailyCore

// MARK: - Studio Remote Camera & Live LAN Streamer (iOS)

private final class VideoFrameStreamBridge: NSObject, AVCaptureVideoDataOutputSampleBufferDelegate, @unchecked Sendable {
    private let lock = NSLock()
    private var liveSharing = false
    private var lastFrameNs: UInt64 = 0
    private let minIntervalNs: UInt64 = 45_000_000 // ~22 fps cap
    private let ciContext = CIContext(options: [.useSoftwareRenderer: false])

    func setLiveSharing(_ enabled: Bool) {
        lock.lock()
        liveSharing = enabled
        lastFrameNs = 0
        lock.unlock()
    }

    func captureOutput(
        _ output: AVCaptureOutput,
        didOutput sampleBuffer: CMSampleBuffer,
        from connection: AVCaptureConnection
    ) {
        let now = DispatchTime.now().uptimeNanoseconds
        lock.lock()
        let active = liveSharing
        let elapsed = now &- lastFrameNs
        if !active || elapsed < minIntervalNs {
            lock.unlock()
            return
        }
        lastFrameNs = now
        lock.unlock()

        guard let pixelBuffer = CMSampleBufferGetImageBuffer(sampleBuffer) else { return }
        let ciImage = CIImage(cvPixelBuffer: pixelBuffer)
        let extent = ciImage.extent
        let maxSide = max(extent.width, extent.height)
        let targetImage: CIImage
        if maxSide > 1280.0, maxSide > 0 {
            let scale = 1280.0 / maxSide
            targetImage = ciImage.transformed(by: CGAffineTransform(scaleX: scale, y: scale))
        } else {
            targetImage = ciImage
        }
        guard let colorSpace = CGColorSpace(name: CGColorSpace.sRGB),
              let jpegData = ciContext.jpegRepresentation(
                  of: targetImage,
                  colorSpace: colorSpace,
                  options: [kCGImageDestinationLossyCompressionQuality as CIImageRepresentationOption: 0.68]
              ) else {
            return
        }
        Task { @MainActor in
            OrbitConstellationService.shared.pushOutgoingCameraFrame(jpegData: jpegData)
        }
    }
}

private final class MovieRecordingBridge: NSObject, AVCaptureFileOutputRecordingDelegate, @unchecked Sendable {
    private let completion: @Sendable (Bool, URL?, String) -> Void

    init(completion: @escaping @Sendable (Bool, URL?, String) -> Void) {
        self.completion = completion
    }

    func fileOutput(
        _ output: AVCaptureFileOutput,
        didFinishRecordingTo outputFileURL: URL,
        from connections: [AVCaptureConnection],
        error: Error?
    ) {
        if let error {
            let msg = (error as NSError).localizedDescription
            try? FileManager.default.removeItem(at: outputFileURL)
            completion(false, nil, "Rec error: \(msg)")
            return
        }
        completion(true, outputFileURL, "Saving video...")
    }
}

private final class CameraCaptureBridge: NSObject, AVCapturePhotoCaptureDelegate, @unchecked Sendable {
    private let completion: @Sendable (Bool, String) -> Void

    init(completion: @escaping @Sendable (Bool, String) -> Void) {
        self.completion = completion
    }

    func photoOutput(
        _ output: AVCapturePhotoOutput,
        didFinishProcessingPhoto photo: AVCapturePhoto,
        error: Error?
    ) {
        if let error {
            completion(false, "Capture error: \(error.localizedDescription)")
            return
        }
        guard let data = photo.fileDataRepresentation(),
              let image = UIImage(data: data) else {
            completion(false, "No image data")
            return
        }
        DispatchQueue.main.async {
            UIImageWriteToSavedPhotosAlbum(image, nil, nil, nil)
        }
        completion(true, "Saved to Photos ✓")
    }
}

@MainActor
private final class OrbitCameraController: NSObject, ObservableObject, @unchecked Sendable {
    @Published var isAuthorized = false
    @Published var isUsingFront = false
    @Published var statusLabel = "Ready"
    @Published var flashPulse = false
    @Published var currentZoom: Double = 1.0
    @Published var torchOn = false
    @Published var isRecording = false
    @Published var recStartedAtMs: Int64? = nil
    @Published var availableZooms: [Double] = [1.0, 2.0]
    @Published var sessionGeneration: Int = 0

    let session = AVCaptureSession()
    private let photoOutput = AVCapturePhotoOutput()
    private let videoOutput = AVCaptureVideoDataOutput()
    private let movieOutput = AVCaptureMovieFileOutput()
    private let sessionQueue = DispatchQueue(label: "com.intellidream.daily.orbit.camera")
    private let frameQueue = DispatchQueue(label: "com.intellidream.daily.orbit.camframes", qos: .userInitiated)
    private let frameBridge = VideoFrameStreamBridge()
    private var captureDelegate: CameraCaptureBridge?
    private var movieDelegate: MovieRecordingBridge?
    private var isLiveSharing = false
    private var activeVideoDevice: AVCaptureDevice?
    private var hasUltraWideVirtualDevice = false

    func configureAndStart(initialFront: Bool = false) {
        isUsingFront = initialFront
        switch AVCaptureDevice.authorizationStatus(for: .video) {
        case .authorized:
            isAuthorized = true
            requestAudioAndSetup(front: initialFront)
        case .notDetermined:
            AVCaptureDevice.requestAccess(for: .video) { [weak self] granted in
                Task { @MainActor [weak self] in
                    guard let self else { return }
                    self.isAuthorized = granted
                    if granted {
                        self.requestAudioAndSetup(front: self.isUsingFront)
                    } else {
                        self.statusLabel = "Camera permission denied"
                    }
                }
            }
        default:
            isAuthorized = false
            statusLabel = "Enable Camera in Settings"
        }
    }

    private func requestAudioAndSetup(front: Bool) {
        let micStatus = AVCaptureDevice.authorizationStatus(for: .audio)
        if micStatus == .notDetermined {
            AVCaptureDevice.requestAccess(for: .audio) { [weak self] micGranted in
                Task { @MainActor [weak self] in
                    guard let self else { return }
                    self.setupSession(front: front, includeAudio: micGranted)
                }
            }
        } else {
            setupSession(front: front, includeAudio: micStatus == .authorized)
        }
    }

    func setLiveSharing(_ enabled: Bool) {
        isLiveSharing = enabled
        frameBridge.setLiveSharing(enabled)
        updateIdleTimer()
    }

    private func updateIdleTimer() {
        UIApplication.shared.isIdleTimerDisabled = isLiveSharing || isRecording
    }

    func flipCamera() {
        isUsingFront.toggle()
        torchOn = false
        currentZoom = 1.0
        guard isAuthorized else { return }
        let includeAudio = AVCaptureDevice.authorizationStatus(for: .audio) == .authorized
        setupSession(front: isUsingFront, includeAudio: includeAudio)
    }

    func setZoom(_ userFactor: Double) {
        sessionQueue.async { [weak self] in
            guard let self, let device = self.activeVideoDevice else { return }
            let scale = self.hasUltraWideVirtualDevice ? 2.0 : 1.0
            let rawTarget = max(device.minAvailableVideoZoomFactor, userFactor * scale)
            let clamped = min(rawTarget, min(device.maxAvailableVideoZoomFactor, 8.0))
            do {
                try device.lockForConfiguration()
                device.videoZoomFactor = clamped
                device.unlockForConfiguration()
                let reported = self.hasUltraWideVirtualDevice ? (Double(clamped) / 2.0) : Double(clamped)
                Task { @MainActor [weak self] in
                    self?.currentZoom = reported
                }
            } catch { }
        }
    }

    func setTorch(_ mode: String) {
        sessionQueue.async { [weak self] in
            guard let self, let device = self.activeVideoDevice, device.hasTorch else {
                Task { @MainActor [weak self] in self?.torchOn = false }
                return
            }
            let nextOn: Bool
            switch mode.lowercased() {
            case "on", "true": nextOn = true
            case "off", "false": nextOn = false
            default: nextOn = (device.torchMode != .on)
            }
            do {
                try device.lockForConfiguration()
                if nextOn {
                    try device.setTorchModeOn(level: AVCaptureDevice.maxAvailableTorchLevel)
                } else {
                    device.torchMode = .off
                }
                device.unlockForConfiguration()
                Task { @MainActor [weak self] in
                    self?.torchOn = nextOn
                }
            } catch { }
        }
    }

    func startLocalRecording(syncDelayMs: Int64 = 0) {
        guard isAuthorized, !isRecording else { return }
        Task { @MainActor [weak self] in
            if syncDelayMs > 0 {
                try? await Task.sleep(nanoseconds: UInt64(syncDelayMs) * 1_000_000)
            }
            guard let self, !self.isRecording else { return }
            let tempURL = FileManager.default.temporaryDirectory
                .appendingPathComponent("orbit_rec_\(Int(Date().timeIntervalSince1970 * 1000)).mov")
            let bridge = MovieRecordingBridge { [weak self] ok, url, msg in
                Task { @MainActor [weak self] in
                    guard let self else { return }
                    self.isRecording = false
                    self.recStartedAtMs = nil
                    self.updateIdleTimer()
                    if ok, let url {
                        self.saveVideoToPhotos(url)
                    } else {
                        self.statusLabel = msg
                    }
                }
            }
            self.movieDelegate = bridge
            self.isRecording = true
            self.recStartedAtMs = Int64(Date().timeIntervalSince1970 * 1000)
            self.statusLabel = "Recording 1080p..."
            self.updateIdleTimer()
            self.sessionQueue.async { [weak self] in
                guard let self, self.session.outputs.contains(self.movieOutput) else {
                    Task { @MainActor [weak self] in
                        self?.isRecording = false
                        self?.recStartedAtMs = nil
                        self?.statusLabel = "Movie output unavailable"
                    }
                    return
                }
                if let conn = self.movieOutput.connection(with: .video) {
                    self.applyPortraitOrientation(to: conn, mirrored: self.isUsingFront)
                }
                self.movieOutput.startRecording(to: tempURL, recordingDelegate: bridge)
            }
        }
    }

    func stopLocalRecording() {
        guard isRecording else { return }
        statusLabel = "Finishing recording..."
        sessionQueue.async { [weak self] in
            if self?.movieOutput.isRecording == true {
                self?.movieOutput.stopRecording()
            }
        }
    }

    private func saveVideoToPhotos(_ fileURL: URL) {
        PHPhotoLibrary.requestAuthorization(for: .addOnly) { [weak self] status in
            guard status == .authorized || status == .limited else {
                try? FileManager.default.removeItem(at: fileURL)
                Task { @MainActor [weak self] in
                    self?.statusLabel = "Photos permission denied"
                }
                return
            }
            PHPhotoLibrary.shared().performChanges({
                PHAssetChangeRequest.creationRequestForAssetFromVideo(atFileURL: fileURL)
            }) { [weak self] saved, err in
                try? FileManager.default.removeItem(at: fileURL)
                Task { @MainActor [weak self] in
                    if saved {
                        UINotificationFeedbackGenerator().notificationOccurred(.success)
                        self?.statusLabel = "Saved 1080p clip to Photos ✓"
                        OrbitConstellationService.shared.reportLocalNotice("Saved 1080p video to Photos")
                    } else {
                        self?.statusLabel = "Save error: \(err?.localizedDescription ?? "unknown")"
                    }
                }
            }
        }
    }

    func snapPhoto() {
        guard isAuthorized else { return }
        flashPulse = true
        UIImpactFeedbackGenerator(style: .medium).impactOccurred()
        Task { @MainActor [weak self] in
            try? await Task.sleep(nanoseconds: 140_000_000)
            self?.flashPulse = false
        }
        let bridge = CameraCaptureBridge { [weak self] ok, msg in
            Task { @MainActor [weak self] in
                self?.statusLabel = msg
                if ok {
                    UINotificationFeedbackGenerator().notificationOccurred(.success)
                    OrbitConstellationService.shared.reportLocalNotice("Photo saved to Library")
                }
            }
        }
        self.captureDelegate = bridge
        sessionQueue.async { [photoOutput] in
            let settings = AVCapturePhotoSettings()
            photoOutput.capturePhoto(with: settings, delegate: bridge)
        }
    }

    func stop() {
        setLiveSharing(false)
        if isRecording {
            isRecording = false
            recStartedAtMs = nil
        }
        updateIdleTimer()
        sessionQueue.async { [weak self] in
            guard let self else { return }
            if self.movieOutput.isRecording {
                self.movieOutput.stopRecording()
            }
            if let dev = self.activeVideoDevice, dev.hasTorch, dev.torchMode == .on {
                try? dev.lockForConfiguration()
                dev.torchMode = .off
                dev.unlockForConfiguration()
            }
            if self.session.isRunning {
                self.session.stopRunning()
            }
        }
    }

    private func setupSession(front: Bool, includeAudio: Bool) {
        let pos: AVCaptureDevice.Position = front ? .front : .back
        sessionQueue.async { [weak self] in
            guard let self else { return }
            let wasRecording = self.movieOutput.isRecording
            if wasRecording {
                self.movieOutput.stopRecording()
            }

            self.session.beginConfiguration()
            if self.session.canSetSessionPreset(.hd1920x1080) {
                self.session.sessionPreset = .hd1920x1080
            } else {
                self.session.sessionPreset = .high
            }

            for input in self.session.inputs {
                self.session.removeInput(input)
            }

            let discoveryTypes: [AVCaptureDevice.DeviceType] = front
                ? [.builtInWideAngleCamera]
                : [.builtInTripleCamera, .builtInDualWideCamera, .builtInWideAngleCamera]
            let discovery = AVCaptureDevice.DiscoverySession(
                deviceTypes: discoveryTypes,
                mediaType: .video,
                position: pos
            )
            let chosen = discovery.devices.first ?? AVCaptureDevice.default(.builtInWideAngleCamera, for: .video, position: pos)
            var ultraWideCap = false
            var computedZooms: [Double] = front ? [1.0] : [1.0, 2.0]
            if let device = chosen, let input = try? AVCaptureDeviceInput(device: device), self.session.canAddInput(input) {
                self.session.addInput(input)
                self.activeVideoDevice = device
                ultraWideCap = !front && !device.virtualDeviceSwitchOverVideoZoomFactors.isEmpty && (device.virtualDeviceSwitchOverVideoZoomFactors[0].doubleValue >= 1.9)
                self.hasUltraWideVirtualDevice = ultraWideCap
                if front {
                    var fZooms: [Double] = [1.0]
                    let maxFront = min(Double(device.maxAvailableVideoZoomFactor), 4.0)
                    if maxFront >= 1.5 { fZooms.append(1.5) }
                    if maxFront >= 1.95 { fZooms.append(2.0) }
                    computedZooms = fZooms
                } else {
                    var zooms: [Double] = ultraWideCap ? [0.5, 1.0] : [1.0]
                    let scale = ultraWideCap ? 2.0 : 1.0
                    let maxUserZoom = min(Double(device.maxAvailableVideoZoomFactor) / scale, 6.0)
                    for factorNum in device.virtualDeviceSwitchOverVideoZoomFactors {
                        let z = Double(factorNum.doubleValue) / scale
                        if z >= 1.8 && z <= maxUserZoom {
                            let rounded = (z * 10.0).rounded() / 10.0
                            if !zooms.contains(where: { abs($0 - rounded) < 0.15 }) {
                                zooms.append(rounded)
                            }
                        }
                    }
                    if maxUserZoom >= 1.95 && !zooms.contains(where: { abs($0 - 2.0) < 0.15 }) {
                        zooms.append(2.0)
                    }
                    computedZooms = zooms.sorted()
                }
                if ultraWideCap {
                    do {
                        try device.lockForConfiguration()
                        device.videoZoomFactor = min(2.0, device.maxAvailableVideoZoomFactor)
                        device.unlockForConfiguration()
                    } catch { }
                }
            } else {
                self.activeVideoDevice = nil
                self.hasUltraWideVirtualDevice = false
                computedZooms = [1.0]
            }

            if includeAudio,
               let audioDev = AVCaptureDevice.default(for: .audio),
               let audioInput = try? AVCaptureDeviceInput(device: audioDev),
               self.session.canAddInput(audioInput) {
                self.session.addInput(audioInput)
            }

            if !self.session.outputs.contains(self.photoOutput), self.session.canAddOutput(self.photoOutput) {
                self.session.addOutput(self.photoOutput)
            }
            if !self.session.outputs.contains(self.videoOutput) {
                self.videoOutput.videoSettings = [kCVPixelBufferPixelFormatTypeKey as String: Int(kCVPixelFormatType_32BGRA)]
                self.videoOutput.alwaysDiscardsLateVideoFrames = true
                self.videoOutput.setSampleBufferDelegate(self.frameBridge, queue: self.frameQueue)
                if self.session.canAddOutput(self.videoOutput) {
                    self.session.addOutput(self.videoOutput)
                }
            }
            if !self.session.outputs.contains(self.movieOutput), self.session.canAddOutput(self.movieOutput) {
                self.session.addOutput(self.movieOutput)
            }

            if let conn = self.videoOutput.connection(with: .video) {
                self.applyPortraitOrientation(to: conn, mirrored: front)
            }
            self.session.commitConfiguration()
            if !self.session.isRunning {
                self.session.startRunning()
            }
            Task { @MainActor [weak self] in
                self?.availableZooms = computedZooms
                self?.currentZoom = 1.0
                self?.torchOn = false
                self?.isRecording = wasRecording ? false : (self?.isRecording ?? false)
                if wasRecording { self?.recStartedAtMs = nil }
                self?.sessionGeneration += 1
            }
        }
    }

    private nonisolated func applyPortraitOrientation(to conn: AVCaptureConnection, mirrored: Bool) {
        if #available(iOS 17.0, *) {
            if conn.isVideoRotationAngleSupported(90) {
                conn.videoRotationAngle = 90
            }
        } else if conn.isVideoOrientationSupported {
            conn.videoOrientation = .portrait
        }
        if conn.isVideoMirroringSupported {
            conn.automaticallyAdjustsVideoMirroring = false
            conn.isVideoMirrored = mirrored
        }
    }
}

private struct CameraPreviewLayerView: UIViewRepresentable {
    let session: AVCaptureSession

    final class PreviewUIView: UIView {
        override class var layerClass: AnyClass { AVCaptureVideoPreviewLayer.self }
        var previewLayer: AVCaptureVideoPreviewLayer { layer as! AVCaptureVideoPreviewLayer }
    }

    func makeUIView(context: Context) -> PreviewUIView {
        let v = PreviewUIView()
        v.previewLayer.session = session
        v.previewLayer.videoGravity = .resizeAspectFill
        return v
    }

    func updateUIView(_ uiView: PreviewUIView, context: Context) {
        uiView.previewLayer.session = session
    }
}

public struct OrbitRemoteCameraView: View {
    public let request: OrbitCameraShutterRequest?
    public let initialShareTargetKey: String?
    public let onDismiss: () -> Void

    @ObservedObject private var constellation = OrbitConstellationService.shared
    @StateObject private var controller = OrbitCameraController()
    @State private var countdownRemaining: Int = 0
    @State private var handledRequestId: String? = nil
    @State private var handledControlId: String? = nil
    @State private var handledSenderEventId: String? = nil
    @State private var countdownTask: Task<Void, Never>? = nil
    @State private var startedInitialTarget = false
    @State private var recElapsedSec: Int = 0

    private let recTicker = Timer.publish(every: 1, on: .main, in: .common).autoconnect()

    public init(
        request: OrbitCameraShutterRequest?,
        initialShareTargetKey: String? = nil,
        onDismiss: @escaping () -> Void
    ) {
        self.request = request
        self.initialShareTargetKey = initialShareTargetKey
        self.onDismiss = onDismiss
    }

    private var shareTargetCandidates: [OrbitConstellationDevice] {
        constellation.devices.filter {
            !$0.isLocalDevice && $0.isOnline && $0.platform != .watchos && $0.platform != .wearos
        }
    }

    private var isLiveSharing: Bool {
        constellation.activeOutgoingCameraSessionId != nil
    }

    private var liveTargetLabel: String {
        guard let key = constellation.outgoingCameraTargetKey else { return "Peer" }
        return constellation.devices.first(where: { $0.deviceKey == key })?.displayName ?? "Receiver"
    }

    public var body: some View {
        ZStack {
            Color.black.ignoresSafeArea()

            if controller.isAuthorized {
                CameraPreviewLayerView(session: controller.session)
                    .ignoresSafeArea()
            } else {
                VStack(spacing: 10) {
                    Image(systemName: "camera.fill")
                        .font(.system(size: 38))
                        .foregroundColor(.white.opacity(0.6))
                    Text(controller.statusLabel)
                        .font(.system(size: 14, weight: .semibold))
                        .foregroundColor(.white)
                }
            }

            if controller.flashPulse {
                Color.white.opacity(0.8).ignoresSafeArea()
            }

            if countdownRemaining > 0 {
                Text("\(countdownRemaining)")
                    .font(.system(size: 76, weight: .heavy, design: .rounded))
                    .foregroundColor(ThemeColors.accentCyan)
                    .shadow(color: .black.opacity(0.6), radius: 12)
            }

            VStack(spacing: 10) {
                HStack {
                    Button {
                        closeAndCleanup()
                    } label: {
                        Image(systemName: "xmark")
                            .font(.system(size: 15, weight: .bold))
                            .foregroundColor(.white)
                            .frame(width: 38, height: 38)
                            .background(.ultraThinMaterial, in: Circle())
                    }
                    Spacer()

                    if isLiveSharing {
                        HStack(spacing: 6) {
                            Circle()
                                .fill(Color.red)
                                .frame(width: 8, height: 8)
                            Text("LIVE → \(liveTargetLabel) · LAN")
                                .font(.system(size: 12, weight: .bold))
                                .foregroundColor(.white)
                                .lineLimit(1)
                        }
                        .padding(.horizontal, 12)
                        .padding(.vertical, 6)
                        .background(Color.black.opacity(0.68), in: Capsule())
                        .overlay(Capsule().strokeBorder(Color.red.opacity(0.6), lineWidth: 1))
                    } else {
                        Text(request.map { "Shutter · \($0.sourceDeviceName)" } ?? "Orbit Studio Camera")
                            .font(.system(size: 12, weight: .bold))
                            .foregroundColor(.white)
                            .padding(.horizontal, 12)
                            .padding(.vertical, 6)
                            .background(.ultraThinMaterial, in: Capsule())
                    }

                    Spacer()

                    Button {
                        controller.flipCamera()
                        syncRemoteStatus()
                    } label: {
                        Image(systemName: "arrow.triangle.2.circlepath.camera")
                            .font(.system(size: 15, weight: .bold))
                            .foregroundColor(.white)
                            .frame(width: 38, height: 38)
                            .background(.ultraThinMaterial, in: Circle())
                    }
                }
                .padding(.horizontal, 18)
                .padding(.top, 12)

                if controller.isRecording {
                    HStack(spacing: 6) {
                        Circle().fill(Color.red).frame(width: 7, height: 7)
                        Text(String(format: "REC %02d:%02d · 1080p", recElapsedSec / 60, recElapsedSec % 60))
                            .font(.system(size: 11.5, weight: .bold, design: .monospaced))
                            .foregroundColor(.white)
                    }
                    .padding(.horizontal, 12)
                    .padding(.vertical, 5)
                    .background(Color.red.opacity(0.32), in: Capsule())
                }

                Spacer()

                // Live Share Target Bar (when idle & online non-watch peers exist)
                if !isLiveSharing && !shareTargetCandidates.isEmpty {
                    ScrollView(.horizontal, showsIndicators: false) {
                        HStack(spacing: 8) {
                            Image(systemName: "video.badge.waveform.fill")
                                .font(.system(size: 12, weight: .bold))
                                .foregroundColor(ThemeColors.accentCyan)
                                .padding(.leading, 4)
                            ForEach(shareTargetCandidates) { peer in
                                Button {
                                    startSharing(to: peer.deviceKey)
                                } label: {
                                    HStack(spacing: 5) {
                                        Image(systemName: peer.platform.sfSymbolName)
                                            .font(.system(size: 11, weight: .bold))
                                        Text("Share → \(peer.displayName)")
                                            .font(.system(size: 11.5, weight: .bold))
                                    }
                                    .foregroundColor(.white)
                                    .padding(.horizontal, 12)
                                    .padding(.vertical, 7)
                                    .background(ThemeColors.accentBlue.opacity(0.28), in: Capsule())
                                    .overlay(Capsule().strokeBorder(ThemeColors.accentCyan.opacity(0.45), lineWidth: 1))
                                }
                                .buttonStyle(.plain)
                            }
                        }
                        .padding(.horizontal, 16)
                    }
                }

                // Controls Bar: Zoom + Torch + Rec + Stop Share
                HStack(spacing: 8) {
                    if controller.availableZooms.count > 1 {
                        ForEach(controller.availableZooms, id: \.self) { factor in
                            zoomPill(factor, label: OrbitConstellationEngine.formatZoomLabel(factor))
                        }
                    }

                    if !controller.isUsingFront {
                        Button {
                            controller.setTorch("toggle")
                            Task {
                                try? await Task.sleep(nanoseconds: 120_000_000)
                                syncRemoteStatus()
                            }
                        } label: {
                            Image(systemName: controller.torchOn ? "flashlight.on.fill" : "flashlight.off.fill")
                                .font(.system(size: 13, weight: .bold))
                                .foregroundColor(controller.torchOn ? .yellow : .white)
                                .frame(width: 34, height: 34)
                                .background((controller.torchOn ? Color.yellow.opacity(0.28) : Color.black.opacity(0.55)), in: Circle())
                        }
                    }

                    Button {
                        if controller.isRecording {
                            controller.stopLocalRecording()
                        } else {
                            controller.startLocalRecording()
                        }
                        Task {
                            try? await Task.sleep(nanoseconds: 150_000_000)
                            syncRemoteStatus()
                        }
                    } label: {
                        HStack(spacing: 4) {
                            Image(systemName: controller.isRecording ? "stop.fill" : "record.circle")
                                .font(.system(size: 12, weight: .bold))
                            Text(controller.isRecording ? "Stop" : "REC")
                                .font(.system(size: 11.5, weight: .bold))
                        }
                        .foregroundColor(controller.isRecording ? .white : .red)
                        .padding(.horizontal, 11)
                        .padding(.vertical, 7)
                        .background((controller.isRecording ? Color.red : Color.black.opacity(0.62)), in: Capsule())
                    }

                    if isLiveSharing {
                        Button {
                            controller.setLiveSharing(false)
                            Task { await constellation.stopOutgoingCameraShare() }
                        } label: {
                            Text("Stop Live")
                                .font(.system(size: 11.5, weight: .bold))
                                .foregroundColor(.white)
                                .padding(.horizontal, 11)
                                .padding(.vertical, 7)
                                .background(Color.red.opacity(0.75), in: Capsule())
                        }
                    }
                }
                .padding(.horizontal, 16)

                Text(controller.statusLabel)
                    .font(.system(size: 12, weight: .semibold))
                    .foregroundColor(.white)
                    .padding(.horizontal, 12)
                    .padding(.vertical, 5)
                    .background(Color.black.opacity(0.55), in: Capsule())

                Button {
                    controller.snapPhoto()
                } label: {
                    ZStack {
                        Circle()
                            .stroke(Color.white, lineWidth: 4)
                            .frame(width: 70, height: 70)
                        Circle()
                            .fill(Color.white)
                            .frame(width: 56, height: 56)
                    }
                }
                .padding(.bottom, 22)
            }
        }
        .onAppear {
            controller.configureAndStart()
            processRequest(request)
            if !startedInitialTarget, let targetKey = initialShareTargetKey, !targetKey.isEmpty {
                startedInitialTarget = true
                startSharing(to: targetKey)
            }
        }
        .onChange(of: request?.id) { _, _ in
            processRequest(request)
        }
        .onChange(of: constellation.incomingCameraControl?.id) { _, _ in
            if let ctrl = constellation.incomingCameraControl, ctrl.id != handledControlId {
                handledControlId = ctrl.id
                handleRemoteControl(ctrl)
            }
        }
        .onChange(of: controller.sessionGeneration) { _, _ in
            syncRemoteStatus()
        }
        .onChange(of: constellation.latestCameraSenderEvent?.id) { _, _ in
            if let ev = constellation.latestCameraSenderEvent, ev.id != handledSenderEventId {
                handledSenderEventId = ev.id
                if ev.op == "accept" {
                    controller.statusLabel = "Streaming to \(ev.peerDeviceName)"
                    syncRemoteStatus()
                } else if ev.op == "stop" {
                    controller.setLiveSharing(false)
                    let wasRec = controller.isRecording
                    if wasRec {
                        controller.stopLocalRecording()
                    }
                    controller.statusLabel = "\(ev.peerDeviceName) ended stream"
                    if let targetKey = initialShareTargetKey, !targetKey.isEmpty {
                        if wasRec {
                            Task {
                                for _ in 0..<15 {
                                    try? await Task.sleep(nanoseconds: 120_000_000)
                                    if !controller.isRecording { break }
                                }
                                closeAndCleanup()
                            }
                        } else {
                            closeAndCleanup()
                        }
                    }
                } else if ev.op == "decline" {
                    controller.setLiveSharing(false)
                    controller.statusLabel = "\(ev.peerDeviceName) declined"
                }
            }
        }
        .onReceive(recTicker) { _ in
            if controller.isRecording, let startMs = controller.recStartedAtMs {
                recElapsedSec = max(0, Int((Int64(Date().timeIntervalSince1970 * 1000) - startMs) / 1000))
            } else {
                recElapsedSec = 0
            }
        }
        .onDisappear {
            countdownTask?.cancel()
            controller.stop()
            if constellation.activeOutgoingCameraSessionId != nil {
                Task { await constellation.stopOutgoingCameraShare() }
            }
        }
    }

    private func zoomPill(_ factor: Double, label: String) -> some View {
        let selected = abs(controller.currentZoom - factor) < 0.18
        return Button {
            UIImpactFeedbackGenerator(style: .light).impactOccurred()
            controller.setZoom(factor)
            Task {
                try? await Task.sleep(nanoseconds: 120_000_000)
                syncRemoteStatus()
            }
        } label: {
            Text(label)
                .font(.system(size: 11.5, weight: .bold))
                .foregroundColor(selected ? .black : .white)
                .padding(.horizontal, 10)
                .padding(.vertical, 6)
                .background((selected ? ThemeColors.accentCyan : Color.black.opacity(0.55)), in: Capsule())
        }
    }

    private func startSharing(to targetDeviceKey: String) {
        UIImpactFeedbackGenerator(style: .medium).impactOccurred()
        controller.setLiveSharing(true)
        controller.statusLabel = "Inviting receiver..."
        let facing = controller.isUsingFront ? "front" : "back"
        let zooms = controller.availableZooms
        Task {
            _ = await constellation.startCameraShare(
                targetDeviceKey: targetDeviceKey,
                facing: facing,
                availableZooms: zooms
            )
        }
    }

    private func syncRemoteStatus() {
        guard let sid = constellation.activeOutgoingCameraSessionId,
              let target = constellation.outgoingCameraTargetKey else { return }
        Task {
            await constellation.publishCameraStatus(
                sessionId: sid,
                targetDeviceKey: target,
                facing: controller.isUsingFront ? "front" : "back",
                zoom: controller.currentZoom,
                torchOn: controller.torchOn,
                isRecording: controller.isRecording,
                recStartedAtMs: controller.recStartedAtMs,
                availableZooms: controller.availableZooms
            )
        }
    }

    private func handleRemoteControl(_ ctrl: OrbitCameraShareControlRequest) {
        switch ctrl.cmd {
        case "flip":
            controller.flipCamera()
        case "zoom":
            if let v = ctrl.value.flatMap(Double.init) {
                controller.setZoom(v)
            }
        case "torch":
            controller.setTorch(ctrl.value ?? "toggle")
        case "rec_start":
            let nowMs = Int64(Date().timeIntervalSince1970 * 1000)
            let delay = max(0, min(1500, (ctrl.syncTsMs ?? nowMs) - nowMs))
            controller.startLocalRecording(syncDelayMs: delay)
        case "rec_stop":
            controller.stopLocalRecording()
        case "snap":
            controller.snapPhoto()
        default:
            break
        }
        Task {
            try? await Task.sleep(nanoseconds: 250_000_000)
            syncRemoteStatus()
        }
    }

    private func closeAndCleanup() {
        countdownTask?.cancel()
        controller.stop()
        if constellation.activeOutgoingCameraSessionId != nil {
            Task { await constellation.stopOutgoingCameraShare() }
        }
        onDismiss()
    }

    private func processRequest(_ req: OrbitCameraShutterRequest?) {
        guard let req, req.id != handledRequestId else { return }
        handledRequestId = req.id
        countdownTask?.cancel()
        if req.op == "flip" {
            controller.flipCamera()
            return
        }
        guard req.op == "snap" else { return }
        countdownTask = Task { @MainActor in
            if req.delaySec > 0 {
                for sec in stride(from: req.delaySec, through: 1, by: -1) {
                    if Task.isCancelled { return }
                    countdownRemaining = sec
                    UIImpactFeedbackGenerator(style: .light).impactOccurred()
                    try? await Task.sleep(nanoseconds: 1_000_000_000)
                }
                countdownRemaining = 0
            } else {
                try? await Task.sleep(nanoseconds: 650_000_000)
            }
            if !Task.isCancelled {
                controller.snapPhoto()
            }
        }
    }
}
