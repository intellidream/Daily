import Foundation
import Combine
import AVFoundation
import Speech

public enum FeedbackSpeechLocale: String, CaseIterable, Identifiable, Sendable {
    case romanian = "ro-RO"
    case english = "en-US"

    public var id: String { rawValue }

    public var shortLabel: String {
        switch self {
        case .romanian: return "RO"
        case .english: return "EN"
        }
    }
}

/// Manages On-Device Speech-to-Text dictation (0 bytes audio) and optional compressed
/// AAC-LC mono 16 kHz audio recording (<= 60s, ~150 KB/min, auto-deleted after 30 days).
@MainActor
public final class FeedbackVoiceController: NSObject, ObservableObject, @preconcurrency AVAudioRecorderDelegate, AVAudioPlayerDelegate {
    @Published public var speechLocale: FeedbackSpeechLocale = .romanian
    @Published public private(set) var isRecording: Bool = false
    @Published public private(set) var isTranscribingFile: Bool = false
    @Published public private(set) var elapsedSeconds: Double = 0
    @Published public private(set) var audioLevel: Float = 0
    @Published public private(set) var recordedAudioData: Data?
    @Published public private(set) var recordedDurationSec: Double?
    @Published public private(set) var isPlayingPreview: Bool = false
    @Published public private(set) var statusError: String?
    @Published public private(set) var isUsingOnDeviceStt: Bool = true

    public let maxAudioDurationSec: Double = 60.0

    // Live STT properties
    private var audioEngine: AVAudioEngine?
    private var speechRecognizer: SFSpeechRecognizer?
    private var recognitionRequest: SFSpeechAudioBufferRecognitionRequest?
    private var recognitionTask: SFSpeechRecognitionTask?
    private var onTranscriptUpdate: ((String) -> Void)?
    private var baseTextBeforeDictation: String = ""
    private var appendSeparator: String = " "
    private var transformSpoken: ((String) -> String)?

    // Optional compressed audio recording
    private var audioRecorder: AVAudioRecorder?
    private var audioPlayer: AVAudioPlayer?
    private var recordingTimer: Timer?
    private var tempAudioURL: URL?
    private var currentRecordIncludesAudio: Bool = false

    public override init() {
        super.init()
        let preferred = Locale.preferredLanguages.first?.lowercased() ?? "en"
        self.speechLocale = preferred.hasPrefix("ro") ? .romanian : .english
    }

    public func clearRecordedAudio() {
        stopPlayback()
        recordedAudioData = nil
        recordedDurationSec = nil
        elapsedSeconds = 0
        if let url = tempAudioURL {
            try? FileManager.default.removeItem(at: url)
            tempAudioURL = nil
        }
    }

    public func toggleRecording(
        currentText: String,
        attachOriginalAudio: Bool,
        appendSeparator: String = " ",
        transformSpoken: ((String) -> String)? = nil,
        onTextChanged: @escaping (String) -> Void
    ) async {
        if isRecording {
            stopRecording()
            return
        }

        statusError = nil
        let micOk = await Self.requestMicrophonePermissionAsync()
        guard micOk else {
            statusError = "Microphone permission is required for voice feedback."
            return
        }

        let sttStatus = await Self.requestSpeechPermissionAsync()
        if sttStatus != .authorized && !attachOriginalAudio {
            statusError = "Speech recognition permission denied. Enable it in System Settings or attach audio."
            return
        }

        self.onTranscriptUpdate = onTextChanged
        self.baseTextBeforeDictation = currentText.trimmingCharacters(in: .whitespacesAndNewlines)
        self.appendSeparator = appendSeparator
        self.transformSpoken = transformSpoken
        self.currentRecordIncludesAudio = attachOriginalAudio

        if attachOriginalAudio {
            startCompressedAudioRecording(canTranscribeAfter: sttStatus == .authorized)
        } else {
            startLiveOnDeviceDictation()
        }
    }

    public func stopRecording() {
        recordingTimer?.invalidate()
        recordingTimer = nil

        if currentRecordIncludesAudio {
            let finalDuration = max(1.0, min(maxAudioDurationSec, elapsedSeconds))
            audioRecorder?.stop()
            audioRecorder = nil
            isRecording = false
            audioLevel = 0
            deactivateAudioSessionIfNeeded()

            if let url = tempAudioURL, let data = try? Data(contentsOf: url), !data.isEmpty {
                if data.count <= 524_288 {
                    recordedAudioData = data
                    recordedDurationSec = finalDuration
                    transcribeRecordedAudioFile(url: url)
                } else {
                    statusError = "Recorded audio exceeded 512 KB limit; please record a shorter clip."
                }
            }
        } else {
            audioEngine?.stop()
            audioEngine?.inputNode.removeTap(onBus: 0)
            audioEngine = nil
            recognitionRequest?.endAudio()
            recognitionRequest = nil
            recognitionTask?.cancel()
            recognitionTask = nil
            isRecording = false
            audioLevel = 0
            deactivateAudioSessionIfNeeded()
        }
    }

    public func togglePlayback() {
        if isPlayingPreview {
            stopPlayback()
            return
        }
        guard let data = recordedAudioData else { return }
        do {
            #if os(iOS)
            try AVAudioSession.sharedInstance().setCategory(.playback, mode: .default)
            try AVAudioSession.sharedInstance().setActive(true)
            #endif
            let player = try AVAudioPlayer(data: data)
            player.delegate = self
            player.play()
            audioPlayer = player
            isPlayingPreview = true
        } catch {
            statusError = "Unable to play audio preview."
        }
    }

    public func stopPlayback() {
        audioPlayer?.stop()
        audioPlayer = nil
        isPlayingPreview = false
    }

    // MARK: - Live On-Device Dictation (0 bytes audio)

    private func startLiveOnDeviceDictation() {
        let locale = Locale(identifier: speechLocale.rawValue)
        guard let recognizer = SFSpeechRecognizer(locale: locale), recognizer.isAvailable else {
            statusError = "Speech recognizer unavailable for \(speechLocale.shortLabel)."
            return
        }
        self.speechRecognizer = recognizer

        #if os(iOS)
        do {
            let session = AVAudioSession.sharedInstance()
            try session.setCategory(.record, mode: .measurement, options: .duckOthers)
            try session.setActive(true, options: .notifyOthersOnDeactivation)
        } catch {
            statusError = "Could not start audio session: \(error.localizedDescription)"
            return
        }
        #endif

        let engine = AVAudioEngine()
        let request = SFSpeechAudioBufferRecognitionRequest()
        request.shouldReportPartialResults = true
        if recognizer.supportsOnDeviceRecognition {
            request.requiresOnDeviceRecognition = true
            isUsingOnDeviceStt = true
        } else {
            isUsingOnDeviceStt = false
        }

        let inputNode = engine.inputNode
        let format = inputNode.outputFormat(forBus: 0)
        guard format.sampleRate > 0, format.channelCount > 0 else {
            statusError = "Microphone input format unavailable."
            deactivateAudioSessionIfNeeded()
            return
        }
        Self.installAudioTap(on: inputNode, format: format, request: request)

        do {
            engine.prepare()
            try engine.start()
        } catch {
            inputNode.removeTap(onBus: 0)
            deactivateAudioSessionIfNeeded()
            statusError = "Microphone engine failed: \(error.localizedDescription)"
            return
        }

        self.audioEngine = engine
        self.recognitionRequest = request
        self.elapsedSeconds = 0
        self.isRecording = true

        self.recognitionTask = Self.startRecognitionTask(recognizer: recognizer, request: request) { [weak self] spoken, isFinal, errorMsg in
            Task { @MainActor [weak self] in
                guard let self else { return }
                if let spoken {
                    let processed = self.transformSpoken?(spoken) ?? spoken
                    let combined: String
                    if self.baseTextBeforeDictation.isEmpty {
                        combined = processed
                    } else if processed.isEmpty {
                        combined = self.baseTextBeforeDictation
                    } else if processed.hasPrefix("\n") || self.baseTextBeforeDictation.hasSuffix("\n") {
                        combined = "\(self.baseTextBeforeDictation)\(processed)"
                    } else {
                        combined = "\(self.baseTextBeforeDictation)\(self.appendSeparator)\(processed)"
                    }
                    self.onTranscriptUpdate?(combined)
                    if isFinal {
                        self.baseTextBeforeDictation = combined
                    }
                }
                if (errorMsg != nil || isFinal), self.isRecording {
                    self.stopRecording()
                }
            }
        }

        startTimer(autoStopAtLimit: false)
    }

    // MARK: - Compressed AAC-LC Audio Recording (<= 60s)

    private func startCompressedAudioRecording(canTranscribeAfter: Bool) {
        clearRecordedAudio()
        let url = FileManager.default.temporaryDirectory.appendingPathComponent("daily_feedback_\(UUID().uuidString).m4a")
        self.tempAudioURL = url

        #if os(iOS)
        do {
            let session = AVAudioSession.sharedInstance()
            try session.setCategory(.playAndRecord, mode: .default, options: [.defaultToSpeaker])
            try session.setActive(true)
        } catch {
            statusError = "Audio session failed: \(error.localizedDescription)"
            return
        }
        #endif

        let settings: [String: Any] = [
            AVFormatIDKey: Int(kAudioFormatMPEG4AAC),
            AVSampleRateKey: 16_000,
            AVNumberOfChannelsKey: 1,
            AVEncoderBitRateKey: 20_000,
            AVEncoderAudioQualityKey: AVAudioQuality.medium.rawValue
        ]

        do {
            let recorder = try AVAudioRecorder(url: url, settings: settings)
            recorder.delegate = self
            recorder.isMeteringEnabled = true
            recorder.record(forDuration: maxAudioDurationSec)
            self.audioRecorder = recorder
            self.elapsedSeconds = 0
            self.isRecording = true
            self.isUsingOnDeviceStt = canTranscribeAfter
            startTimer(autoStopAtLimit: true)
        } catch {
            statusError = "Audio recorder failed: \(error.localizedDescription)"
        }
    }

    private func transcribeRecordedAudioFile(url: URL) {
        let locale = Locale(identifier: speechLocale.rawValue)
        guard let recognizer = SFSpeechRecognizer(locale: locale), recognizer.isAvailable else { return }

        isTranscribingFile = true
        let req = SFSpeechURLRecognitionRequest(url: url)
        if recognizer.supportsOnDeviceRecognition {
            req.requiresOnDeviceRecognition = true
        }
        _ = Self.startRecognitionTask(recognizer: recognizer, request: req) { [weak self] spoken, isFinal, errorMsg in
            Task { @MainActor [weak self] in
                guard let self else { return }
                if isFinal {
                    if let spoken, !spoken.isEmpty {
                        let processed = self.transformSpoken?(spoken) ?? spoken
                        let combined = self.baseTextBeforeDictation.isEmpty
                            ? processed
                            : "\(self.baseTextBeforeDictation)\(self.appendSeparator)\(processed)"
                        self.onTranscriptUpdate?(combined)
                    }
                    self.isTranscribingFile = false
                } else if errorMsg != nil {
                    self.isTranscribingFile = false
                }
            }
        }
    }

    private func startTimer(autoStopAtLimit: Bool) {
        recordingTimer?.invalidate()
        recordingTimer = Timer.scheduledTimer(withTimeInterval: 0.2, repeats: true) { [weak self] _ in
            guard let self else { return }
            Task { @MainActor in
                guard self.isRecording else { return }
                self.elapsedSeconds += 0.2
                if let rec = self.audioRecorder {
                    rec.updateMeters()
                    let db = rec.averagePower(forChannel: 0)
                    self.audioLevel = max(0, min(1, (db + 50) / 50))
                } else {
                    self.audioLevel = Float.random(in: 0.25...0.75)
                }
                if autoStopAtLimit && self.elapsedSeconds >= self.maxAudioDurationSec {
                    self.stopRecording()
                }
            }
        }
    }

    private func deactivateAudioSessionIfNeeded() {
        #if os(iOS)
        try? AVAudioSession.sharedInstance().setActive(false, options: .notifyOthersOnDeactivation)
        #endif
    }

    // MARK: - Nonisolated Audio / Speech Helpers (Prevent Swift 6 @MainActor Queue Crashes)

    private nonisolated static func installAudioTap(
        on inputNode: AVAudioInputNode,
        format: AVAudioFormat,
        request: SFSpeechAudioBufferRecognitionRequest
    ) {
        inputNode.removeTap(onBus: 0)
        inputNode.installTap(onBus: 0, bufferSize: 1024, format: format) { buffer, _ in
            request.append(buffer)
        }
    }

    private nonisolated static func startRecognitionTask(
        recognizer: SFSpeechRecognizer,
        request: SFSpeechRecognitionRequest,
        onEvent: @escaping @Sendable (String?, Bool, String?) -> Void
    ) -> SFSpeechRecognitionTask {
        recognizer.recognitionTask(with: request) { result, error in
            let spoken = result?.bestTranscription.formattedString.trimmingCharacters(in: .whitespacesAndNewlines)
            let isFinal = result?.isFinal ?? false
            let errorMsg = error?.localizedDescription
            onEvent(spoken, isFinal, errorMsg)
        }
    }

    private nonisolated static func requestMicrophonePermissionAsync() async -> Bool {
        #if os(iOS)
        return await withCheckedContinuation { cont in
            AVAudioApplication.requestRecordPermission { granted in
                cont.resume(returning: granted)
            }
        }
        #else
        switch AVCaptureDevice.authorizationStatus(for: .audio) {
        case .authorized:
            return true
        case .notDetermined:
            return await AVCaptureDevice.requestAccess(for: .audio)
        default:
            return false
        }
        #endif
    }

    private nonisolated static func requestSpeechPermissionAsync() async -> SFSpeechRecognizerAuthorizationStatus {
        await withCheckedContinuation { cont in
            SFSpeechRecognizer.requestAuthorization { status in
                cont.resume(returning: status)
            }
        }
    }

    // MARK: - Delegates

    public func audioRecorderDidFinishRecording(_ recorder: AVAudioRecorder, successfully flag: Bool) {
        if isRecording {
            stopRecording()
        }
    }

    public func audioPlayerDidFinishPlaying(_ player: AVAudioPlayer, successfully flag: Bool) {
        isPlayingPreview = false
    }
}
