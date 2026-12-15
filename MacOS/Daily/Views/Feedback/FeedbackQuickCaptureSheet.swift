import SwiftUI
import AppKit
import UniformTypeIdentifiers
import DailyCore

public struct FeedbackQuickCaptureSheet: View {
    @Environment(\.dismiss) private var dismiss
    @ObservedObject private var feedbackService = FeedbackService.shared
    @ObservedObject private var authService = AuthService.shared
    @StateObject private var voice = FeedbackVoiceController()

    @State private var kind: FeedbackKind
    @State private var module: FeedbackModule
    @State private var title: String = ""
    @State private var bodyText: String = ""
    @State private var attachOriginalAudio: Bool = false
    @State private var usedVoiceStt: Bool = false

    @State private var attachments: [FeedbackAttachmentDraft] = []
    @State private var suggestedSnapshot: Data? = nil
    @State private var showSuggestedCaptureChip: Bool
    @State private var isCapturingWindow: Bool = false
    @State private var redactingTargetId: UUID? = nil

    // Privacy & Telemetry
    @State private var isAnonymous: Bool = false
    @State private var includeBasicContext: Bool = true
    @State private var includeDiagnostics: Bool = false
    @State private var allowAiTriage: Bool = true
    @State private var allowPublicPromotion: Bool = false
    @State private var showDiagnosticsPreview: Bool = false

    // Submission state
    @State private var isSubmitting: Bool = false
    @State private var errorMessage: String? = nil
    @State private var ingestResult: FeedbackIngestResponse? = nil

    public init(
        initialModule: FeedbackModule = .dashboard,
        initialKind: FeedbackKind = .bug,
        preattachedImageData: Data? = nil,
        suggestedSnapshotData: Data? = nil
    ) {
        self._module = State(initialValue: initialModule)
        self._kind = State(initialValue: initialKind)
        self._suggestedSnapshot = State(initialValue: preattachedImageData == nil ? suggestedSnapshotData : nil)
        self._showSuggestedCaptureChip = State(initialValue: preattachedImageData == nil)
        if let raw = preattachedImageData, let compressed = FeedbackMediaProcessor.compressImage(raw) {
            let att = FeedbackAttachmentDraft(
                kind: .screenshot,
                data: compressed.imageData,
                thumbnailData: compressed.thumbnailData,
                mimeType: compressed.mimeType,
                width: compressed.width,
                height: compressed.height,
                isRedacted: false
            )
            self._attachments = State(initialValue: [att])
        }
    }

    public var body: some View {
        ZStack {
            LinearGradient(
                colors: [ThemeColors.bgStop0, ThemeColors.bgStop1, ThemeColors.bgStop2],
                startPoint: .topLeading,
                endPoint: .bottomTrailing
            )
            .ignoresSafeArea()

            if let result = ingestResult {
                successView(result)
            } else {
                captureFormView
            }
        }
        .frame(minWidth: 660, idealWidth: 720, minHeight: 620, idealHeight: 740)
        .onDisappear {
            if voice.isRecording {
                voice.stopRecording()
            }
            voice.stopPlayback()
        }
        .sheet(item: Binding(
            get: { redactingTargetId.flatMap { id in attachments.first(where: { $0.id == id }) } },
            set: { val in redactingTargetId = val?.id }
        )) { target in
            MacFeedbackRedactionSheet(attachment: target) { updatedData in
                if let idx = attachments.firstIndex(where: { $0.id == target.id }),
                   let compressed = FeedbackMediaProcessor.compressImage(updatedData) {
                    attachments[idx] = FeedbackAttachmentDraft(
                        id: target.id,
                        kind: target.kind,
                        data: compressed.imageData,
                        thumbnailData: compressed.thumbnailData,
                        mimeType: compressed.mimeType,
                        width: compressed.width,
                        height: compressed.height,
                        isRedacted: true
                    )
                }
                redactingTargetId = nil
            }
        }
        .sheet(isPresented: $showDiagnosticsPreview) {
            MacFeedbackDiagnosticsPreviewSheet(
                jsonString: FeedbackDiagnosticsBuffer.shared.buildPrettyPreviewJSON(
                    module: module,
                    includeBasicContext: includeBasicContext,
                    includeLogs: includeDiagnostics
                )
            )
        }
    }

    // MARK: - Form View

    private var captureFormView: some View {
        VStack(spacing: 0) {
            headerBar
            Divider().background(Color.white.opacity(0.12))

            ScrollView {
                VStack(alignment: .leading, spacing: 16) {
                    if !authService.isAuthenticated {
                        guestWarningBanner
                    }

                    if let err = errorMessage ?? voice.statusError {
                        Text(err)
                            .font(.system(size: 12.5, weight: .medium))
                            .foregroundColor(Color.red.opacity(0.95))
                            .padding(10)
                            .frame(maxWidth: .infinity, alignment: .leading)
                            .background(Color.red.opacity(0.12), in: RoundedRectangle(cornerRadius: 10))
                    }

                    kindAndModuleSection
                    textAndVoiceSection
                    attachmentsSection
                    privacyAndTelemetrySection
                    gdprFooterNote
                }
                .padding(20)
            }

            Divider().background(Color.white.opacity(0.12))
            bottomSubmitBar
        }
    }

    private var headerBar: some View {
        HStack {
            HStack(spacing: 10) {
                ZStack {
                    RoundedRectangle(cornerRadius: 10)
                        .fill(ThemeColors.accentCyan.opacity(0.15))
                        .frame(width: 34, height: 34)
                    Image(systemName: "exclamationmark.bubble.fill")
                        .font(.system(size: 15, weight: .semibold))
                        .foregroundColor(ThemeColors.accentCyan)
                }
                VStack(alignment: .leading, spacing: 2) {
                    Text("Feedback Hub")
                        .font(.system(size: 16, weight: .bold, design: .rounded))
                        .foregroundColor(.white)
                    Text("Fast text, on-device voice & redacted screenshots")
                        .font(.system(size: 11.5))
                        .foregroundColor(ThemeColors.fgMutedDark)
                }
            }
            Spacer()
            Button("Cancel") { dismiss() }
                .buttonStyle(.plain)
                .foregroundColor(ThemeColors.fgMutedDark)
        }
        .padding(.horizontal, 20)
        .padding(.vertical, 14)
    }

    private var guestWarningBanner: some View {
        HStack(spacing: 10) {
            Image(systemName: "person.crop.circle.badge.exclamationmark")
                .foregroundColor(ThemeColors.warning)
            Text("Sign in with your DayOne account to send feedback (you can still choose Anonymous mode before sending).")
                .font(.system(size: 12))
                .foregroundColor(.white.opacity(0.9))
        }
        .padding(12)
        .background(ThemeColors.warning.opacity(0.12), in: RoundedRectangle(cornerRadius: 12))
    }

    private var kindAndModuleSection: some View {
        GlassCard(cornerRadius: 14, padding: 14) {
            VStack(alignment: .leading, spacing: 12) {
                Text("Type & Area")
                    .font(.system(size: 12.5, weight: .semibold))
                    .foregroundColor(ThemeColors.fgMutedDark)

                HStack(spacing: 8) {
                    ForEach(FeedbackKind.allCases) { k in
                        Button {
                            kind = k
                        } label: {
                            HStack(spacing: 5) {
                                Image(systemName: k.iconName)
                                    .font(.system(size: 11, weight: .semibold))
                                Text(k.displayName)
                                    .font(.system(size: 12, weight: .semibold))
                            }
                            .foregroundColor(kind == k ? .white : ThemeColors.fgMutedDark)
                            .padding(.horizontal, 10)
                            .padding(.vertical, 6)
                            .background(
                                Capsule()
                                    .fill(kind == k ? ThemeColors.accentCyan.opacity(0.28) : Color.white.opacity(0.06))
                                    .overlay(
                                        Capsule().strokeBorder(
                                            kind == k ? ThemeColors.accentCyan.opacity(0.6) : Color.white.opacity(0.1),
                                            lineWidth: 1
                                        )
                                    )
                            )
                        }
                        .buttonStyle(.plain)
                    }
                }

                HStack {
                    Text("Module:")
                        .font(.system(size: 12.5, weight: .medium))
                        .foregroundColor(ThemeColors.fgMutedDark)
                    Picker("Module", selection: $module) {
                        ForEach(FeedbackModule.allCases) { m in
                            Text(m.displayName).tag(m)
                        }
                    }
                    .labelsHidden()
                    .frame(width: 190)

                    Spacer()

                    TextField("Optional short title", text: $title)
                        .textFieldStyle(.plain)
                        .font(.system(size: 13))
                        .padding(.horizontal, 10)
                        .padding(.vertical, 6)
                        .background(Color.white.opacity(0.06), in: RoundedRectangle(cornerRadius: 8))
                }
            }
        }
    }

    private var textAndVoiceSection: some View {
        GlassCard(cornerRadius: 14, padding: 14) {
            VStack(alignment: .leading, spacing: 10) {
                HStack(alignment: .center, spacing: 10) {
                    Text("What happened or what would you improve?")
                        .font(.system(size: 12.5, weight: .semibold))
                        .foregroundColor(ThemeColors.fgMutedDark)
                        .lineLimit(1)
                        .fixedSize(horizontal: false, vertical: true)
                    Spacer()

                    Picker("", selection: $voice.speechLocale) {
                        ForEach(FeedbackSpeechLocale.allCases) { loc in
                            Text(loc.shortLabel).tag(loc)
                        }
                    }
                    .labelsHidden()
                    .pickerStyle(.segmented)
                    .frame(width: 92)

                    Button {
                        usedVoiceStt = true
                        Task {
                            await voice.toggleRecording(
                                currentText: bodyText,
                                attachOriginalAudio: attachOriginalAudio
                            ) { updated in
                                bodyText = updated
                            }
                        }
                    } label: {
                        HStack(spacing: 6) {
                            Image(systemName: voice.isRecording ? "stop.circle.fill" : "mic.fill")
                                .font(.system(size: 12, weight: .bold))
                            Text(voice.isRecording ? String(format: "Stop %.0fs", voice.elapsedSeconds) : "Dictate")
                                .font(.system(size: 12, weight: .semibold))
                        }
                        .foregroundColor(.white)
                        .padding(.horizontal, 11)
                        .padding(.vertical, 6)
                        .background(
                            Capsule().fill(voice.isRecording ? Color.red.opacity(0.8) : ThemeColors.accentBlue.opacity(0.75))
                        )
                    }
                    .buttonStyle(.plain)
                }

                TextEditor(text: $bodyText)
                    .font(.system(size: 13.5))
                    .foregroundColor(.white)
                    .scrollContentBackground(.hidden)
                    .frame(height: 120)
                    .padding(8)
                    .background(Color.black.opacity(0.25), in: RoundedRectangle(cornerRadius: 10))
                    .overlay(RoundedRectangle(cornerRadius: 10).strokeBorder(Color.white.opacity(0.1), lineWidth: 1))

                HStack(spacing: 12) {
                    Toggle(isOn: $attachOriginalAudio) {
                        Text("Attach original audio (max 60s · ~150 KB/min · auto-deleted after 30 days)")
                            .font(.system(size: 11.5))
                            .foregroundColor(ThemeColors.fgMutedDark)
                    }
                    .toggleStyle(.checkbox)
                    .disabled(voice.isRecording)

                    Spacer()

                    if voice.isTranscribingFile {
                        ProgressView().scaleEffect(0.65)
                        Text("Transcribing...")
                            .font(.system(size: 11))
                            .foregroundColor(ThemeColors.accentCyan)
                    } else if let audioData = voice.recordedAudioData {
                        HStack(spacing: 8) {
                            Button {
                                voice.togglePlayback()
                            } label: {
                                Label(
                                    voice.isPlayingPreview ? "Pause" : "Play \(Int(voice.recordedDurationSec ?? 0))s (\(audioData.count / 1024) KB)",
                                    systemImage: voice.isPlayingPreview ? "pause.fill" : "play.fill"
                                )
                                .font(.system(size: 11, weight: .semibold))
                                .foregroundColor(ThemeColors.accentCyan)
                            }
                            .buttonStyle(.plain)

                            Button {
                                voice.clearRecordedAudio()
                            } label: {
                                Image(systemName: "xmark.circle.fill")
                                    .foregroundColor(ThemeColors.fgMutedDark)
                            }
                            .buttonStyle(.plain)
                        }
                        .padding(.horizontal, 8)
                        .padding(.vertical, 4)
                        .background(ThemeColors.accentCyan.opacity(0.12), in: Capsule())
                    }
                }
            }
        }
    }

    private var attachmentsSection: some View {
        GlassCard(cornerRadius: 14, padding: 14) {
            VStack(alignment: .leading, spacing: 10) {
                HStack {
                    Text("Screenshots (max 3 · tap thumbnail to blur/redact)")
                        .font(.system(size: 12.5, weight: .semibold))
                        .foregroundColor(ThemeColors.fgMutedDark)
                    Spacer()

                    Button {
                        captureMainWindowScreenshot()
                    } label: {
                        HStack(spacing: 5) {
                            Image(systemName: "camera.viewfinder")
                            Text("Capture Window")
                                .lineLimit(1)
                        }
                        .font(.system(size: 11.5, weight: .semibold))
                        .foregroundColor(.white)
                        .padding(.horizontal, 10)
                        .padding(.vertical, 6)
                        .background(
                            RoundedRectangle(cornerRadius: 8, style: .continuous)
                                .fill(Color.white.opacity(0.08))
                                .overlay(RoundedRectangle(cornerRadius: 8, style: .continuous).strokeBorder(Color.white.opacity(0.16), lineWidth: 1))
                        )
                    }
                    .buttonStyle(.plain)
                    .disabled(attachments.count >= 3)

                    Button {
                        pasteImageFromClipboard()
                    } label: {
                        HStack(spacing: 5) {
                            Image(systemName: "doc.on.clipboard")
                            Text("Paste")
                                .lineLimit(1)
                        }
                        .font(.system(size: 11.5, weight: .semibold))
                        .foregroundColor(.white)
                        .padding(.horizontal, 10)
                        .padding(.vertical, 6)
                        .background(
                            RoundedRectangle(cornerRadius: 8, style: .continuous)
                                .fill(Color.white.opacity(0.08))
                                .overlay(RoundedRectangle(cornerRadius: 8, style: .continuous).strokeBorder(Color.white.opacity(0.16), lineWidth: 1))
                        )
                    }
                    .buttonStyle(.plain)
                    .disabled(attachments.count >= 3)

                    Button {
                        pickImageFromDisk()
                    } label: {
                        HStack(spacing: 5) {
                            Image(systemName: "photo")
                            Text("Browse")
                                .lineLimit(1)
                        }
                        .font(.system(size: 11.5, weight: .semibold))
                        .foregroundColor(.white)
                        .padding(.horizontal, 10)
                        .padding(.vertical, 6)
                        .background(
                            RoundedRectangle(cornerRadius: 8, style: .continuous)
                                .fill(Color.white.opacity(0.08))
                                .overlay(RoundedRectangle(cornerRadius: 8, style: .continuous).strokeBorder(Color.white.opacity(0.16), lineWidth: 1))
                        )
                    }
                    .buttonStyle(.plain)
                    .disabled(attachments.count >= 3)
                }

                if showSuggestedCaptureChip, attachments.count < 3 {
                    HStack(spacing: 8) {
                        Button {
                            if let snap = suggestedSnapshot {
                                addImageDataAsync(snap, kind: .screenshot)
                                suggestedSnapshot = nil
                                showSuggestedCaptureChip = false
                            } else {
                                captureMainWindowScreenshot()
                            }
                        } label: {
                            HStack(spacing: 6) {
                                Image(systemName: "sparkles.rectangle.stack")
                                    .font(.system(size: 12, weight: .semibold))
                                Text("Attach screenshot of \(module.displayName)")
                                    .font(.system(size: 11.5, weight: .semibold))
                            }
                            .foregroundColor(ThemeColors.accentCyan)
                        }
                        .buttonStyle(.plain)
                        .disabled(isCapturingWindow)

                        Spacer()

                        Button {
                            suggestedSnapshot = nil
                            showSuggestedCaptureChip = false
                        } label: {
                            Image(systemName: "xmark.circle.fill")
                                .font(.system(size: 13))
                                .foregroundColor(ThemeColors.fgMutedDark)
                        }
                        .buttonStyle(.plain)
                        .help("Dismiss screenshot suggestion")
                    }
                    .padding(.horizontal, 10)
                    .padding(.vertical, 7)
                    .background(
                        RoundedRectangle(cornerRadius: 9)
                            .fill(ThemeColors.accentCyan.opacity(0.12))
                            .overlay(RoundedRectangle(cornerRadius: 9).strokeBorder(ThemeColors.accentCyan.opacity(0.32), lineWidth: 1))
                    )
                }

                if !attachments.isEmpty {
                    HStack(spacing: 12) {
                        ForEach(attachments) { att in
                            if let nsImg = NSImage(data: att.thumbnailData ?? att.data) {
                                ZStack(alignment: .topTrailing) {
                                    Button {
                                        redactingTargetId = att.id
                                    } label: {
                                        VStack(spacing: 4) {
                                            Image(nsImage: nsImg)
                                                .resizable()
                                                .scaledToFill()
                                                .frame(width: 120, height: 78)
                                                .clipped()
                                                .cornerRadius(8)
                                                .overlay(
                                                    RoundedRectangle(cornerRadius: 8)
                                                        .strokeBorder(att.isRedacted ? ThemeColors.success : Color.white.opacity(0.2), lineWidth: 1.5)
                                                )
                                            Text(att.isRedacted ? "Redacted · \(att.data.count / 1024) KB" : "Tap to Blur · \(att.data.count / 1024) KB")
                                                .font(.system(size: 10, weight: .medium))
                                                .foregroundColor(att.isRedacted ? ThemeColors.success : ThemeColors.fgMutedDark)
                                        }
                                    }
                                    .buttonStyle(.plain)

                                    Button {
                                        attachments.removeAll { $0.id == att.id }
                                    } label: {
                                        Image(systemName: "xmark.circle.fill")
                                            .font(.system(size: 15))
                                            .foregroundColor(.white)
                                            .background(Circle().fill(Color.black.opacity(0.6)))
                                    }
                                    .buttonStyle(.plain)
                                    .offset(x: 5, y: -5)
                                }
                            }
                        }
                    }
                }
            }
        }
    }

    private var privacyAndTelemetrySection: some View {
        GlassCard(cornerRadius: 14, padding: 14) {
            VStack(alignment: .leading, spacing: 10) {
                HStack {
                    Label("Privacy, GDPR & Telemetry", systemImage: "hand.raised.fill")
                        .font(.system(size: 12.5, weight: .semibold))
                        .foregroundColor(ThemeColors.accentCyan)
                    Spacer()
                    Button("Preview Exact JSON") {
                        showDiagnosticsPreview = true
                    }
                    .font(.system(size: 11.5, weight: .semibold))
                    .foregroundColor(ThemeColors.accentCyan)
                    .buttonStyle(.plain)
                }

                Toggle(isOn: $isAnonymous) {
                    VStack(alignment: .leading, spacing: 1) {
                        Text("Submit Anonymously (no user ID stored)")
                            .font(.system(size: 12.5, weight: .medium))
                            .foregroundColor(.white)
                        Text(isAnonymous ? "Fully anonymous — cannot receive admin replies or appear in My Feedback." : "Identified — allows admin replies & GDPR deletion in Settings.")
                            .font(.system(size: 11))
                            .foregroundColor(ThemeColors.fgMutedDark)
                    }
                }
                .toggleStyle(.switch)

                Toggle(isOn: $includeBasicContext) {
                    Text("Include minimal app context (version, OS, module)")
                        .font(.system(size: 12))
                        .foregroundColor(.white.opacity(0.92))
                }
                .toggleStyle(.checkbox)

                Toggle(isOn: $includeDiagnostics) {
                    Text("Include sanitized error log ring-buffer (<=16 KB · PII/health/finance scrubbed)")
                        .font(.system(size: 12))
                        .foregroundColor(.white.opacity(0.92))
                }
                .toggleStyle(.checkbox)

                Toggle(isOn: $allowAiTriage) {
                    Text("Allow server-side AI categorization (no PII sent, no model training)")
                        .font(.system(size: 12))
                        .foregroundColor(.white.opacity(0.92))
                }
                .toggleStyle(.checkbox)

                if kind == .idea {
                    Toggle(isOn: $allowPublicPromotion) {
                        Text("Allow anonymized promotion to the public Feature Board (no attachments)")
                            .font(.system(size: 12))
                            .foregroundColor(.white.opacity(0.92))
                    }
                    .toggleStyle(.checkbox)
                }
            }
        }
    }

    private var gdprFooterNote: some View {
        Text("GDPR Notice: Stored securely in EU (eu-west-1). Voice clips auto-delete after 30 days; resolved screenshots after 90 days. Identified items can be permanently deleted anytime in Settings → Feedback Hub.")
            .font(.system(size: 11))
            .foregroundColor(ThemeColors.fgMutedDark)
            .fixedSize(horizontal: false, vertical: true)
    }

    private var bottomSubmitBar: some View {
        HStack {
            Text("\(attachments.count)/3 images\(voice.recordedAudioData != nil ? " · 1 audio" : "")")
                .font(.system(size: 11.5, design: .monospaced))
                .foregroundColor(ThemeColors.fgMutedDark)
            Spacer()
            Button {
                submit()
            } label: {
                HStack(spacing: 8) {
                    if isSubmitting {
                        ProgressView().scaleEffect(0.7).tint(.white)
                    } else {
                        Image(systemName: "paperplane.fill")
                    }
                    Text(isSubmitting ? "Sending..." : "Send Feedback")
                        .font(.system(size: 13, weight: .semibold))
                }
                .foregroundColor(.white)
                .padding(.horizontal, 18)
                .padding(.vertical, 8)
                .background(
                    Capsule().fill(
                        LinearGradient(
                            colors: [ThemeColors.accentCyan, ThemeColors.accentBlue],
                            startPoint: .leading,
                            endPoint: .trailing
                        )
                    )
                )
            }
            .buttonStyle(.plain)
            .disabled(isSubmitting || !authService.isAuthenticated || bodyText.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty)
        }
        .padding(.horizontal, 20)
        .padding(.vertical, 12)
    }

    private func successView(_ res: FeedbackIngestResponse) -> some View {
        VStack(spacing: 18) {
            Image(systemName: "checkmark.seal.fill")
                .font(.system(size: 48))
                .foregroundColor(ThemeColors.success)

            Text("Feedback Received")
                .font(.system(size: 20, weight: .bold, design: .rounded))
                .foregroundColor(.white)

            Text(res.title)
                .font(.system(size: 14, weight: .semibold))
                .foregroundColor(ThemeColors.accentCyan)

            if let summary = res.aiSummary, !summary.isEmpty {
                Text(summary)
                    .font(.system(size: 12.5))
                    .foregroundColor(ThemeColors.fgMutedDark)
                    .multilineTextAlignment(.center)
                    .frame(maxWidth: 460)
            }

            HStack(spacing: 8) {
                ForEach(res.aiTags, id: \.self) { tag in
                    Text("#\(tag)")
                        .font(.system(size: 11, weight: .medium, design: .monospaced))
                        .foregroundColor(.white.opacity(0.9))
                        .padding(.horizontal, 8)
                        .padding(.vertical, 4)
                        .background(Color.white.opacity(0.1), in: Capsule())
                }
            }

            Button {
                dismiss()
            } label: {
                Text("Done")
                    .font(.system(size: 13.5, weight: .semibold))
                    .foregroundColor(.white)
                    .padding(.horizontal, 24)
                    .padding(.vertical, 9)
                    .background(
                        RoundedRectangle(cornerRadius: 10, style: .continuous)
                            .fill(
                                LinearGradient(
                                    colors: [ThemeColors.accentCyan, ThemeColors.accentBlue],
                                    startPoint: .leading,
                                    endPoint: .trailing
                                )
                            )
                    )
            }
            .buttonStyle(.plain)
            .padding(.top, 8)
        }
        .padding(36)
        .frame(maxWidth: .infinity, maxHeight: .infinity)
    }

    // MARK: - Actions

    private func captureMainWindowScreenshot() {
        guard attachments.count < 3, !isCapturingWindow else { return }
        if let jpeg = Self.captureMainWindowJPEG() {
            suggestedSnapshot = nil
            showSuggestedCaptureChip = false
            addImageDataAsync(jpeg, kind: .screenshot)
        } else {
            errorMessage = "Could not capture main DayOne window."
        }
    }

    public static func captureMainWindowJPEG() -> Data? {
        let targetWindow = NSApp.windows.first(where: { $0.isVisible && !$0.isSheet && $0.contentView != nil }) ?? NSApp.keyWindow
        guard let view = targetWindow?.contentView,
              let rep = view.bitmapImageRepForCachingDisplay(in: view.bounds) else {
            return nil
        }
        view.cacheDisplay(in: view.bounds, to: rep)
        return rep.representation(using: .jpeg, properties: [.compressionFactor: 0.85])
    }

    private func addImageDataAsync(_ raw: Data, kind: FeedbackAttachmentKind) {
        isCapturingWindow = true
        Task.detached(priority: .userInitiated) {
            let compressed = FeedbackMediaProcessor.compressImage(raw)
            await MainActor.run {
                isCapturingWindow = false
                guard let compressed else {
                    errorMessage = "Image could not be compressed under 512 KB."
                    return
                }
                attachments.append(
                    FeedbackAttachmentDraft(
                        kind: kind,
                        data: compressed.imageData,
                        thumbnailData: compressed.thumbnailData,
                        mimeType: compressed.mimeType,
                        width: compressed.width,
                        height: compressed.height,
                        isRedacted: false
                    )
                )
            }
        }
    }

    private func pasteImageFromClipboard() {
        guard attachments.count < 3 else { return }
        let pb = NSPasteboard.general
        if let img = NSImage(pasteboard: pb),
           let tiff = img.tiffRepresentation,
           let rep = NSBitmapImageRep(data: tiff),
           let jpeg = rep.representation(using: .jpeg, properties: [.compressionFactor: 0.85]) {
            addImageData(jpeg, kind: .image)
        } else {
            errorMessage = "No image found in clipboard."
        }
    }

    private func pickImageFromDisk() {
        guard attachments.count < 3 else { return }
        let panel = NSOpenPanel()
        panel.allowedContentTypes = [.image]
        panel.allowsMultipleSelection = false
        panel.canChooseDirectories = false
        if panel.runModal() == .OK, let url = panel.url, let data = try? Data(contentsOf: url) {
            addImageData(data, kind: .image)
        }
    }

    private func addImageData(_ raw: Data, kind: FeedbackAttachmentKind) {
        errorMessage = nil
        guard let compressed = FeedbackMediaProcessor.compressImage(raw) else {
            errorMessage = "Image could not be compressed under 512 KB."
            return
        }
        attachments.append(
            FeedbackAttachmentDraft(
                kind: kind,
                data: compressed.imageData,
                thumbnailData: compressed.thumbnailData,
                mimeType: compressed.mimeType,
                width: compressed.width,
                height: compressed.height,
                isRedacted: false
            )
        )
    }

    private func submit() {
        if voice.isRecording {
            voice.stopRecording()
        }
        isSubmitting = true
        errorMessage = nil

        var finalAttachments = attachments
        let hasAudio = voice.recordedAudioData != nil
        if let audioData = voice.recordedAudioData {
            finalAttachments.append(
                FeedbackAttachmentDraft(
                    kind: .audio,
                    data: audioData,
                    mimeType: "audio/mp4",
                    durationSec: voice.recordedDurationSec ?? 1.0
                )
            )
        }

        let inputMethod: FeedbackInputMethod = hasAudio ? .voiceHybrid : (usedVoiceStt ? .voiceStt : .text)
        let draft = FeedbackSubmissionDraft(
            kind: kind,
            module: module,
            title: title,
            body: bodyText,
            inputMethod: inputMethod,
            isAnonymous: isAnonymous,
            allowFollowup: !isAnonymous,
            allowPublicPromotion: kind == .idea ? allowPublicPromotion : false,
            aiConsent: allowAiTriage,
            includeBasicContext: includeBasicContext,
            includeDiagnostics: includeDiagnostics,
            attachments: finalAttachments
        )

        Task {
            do {
                let res = try await feedbackService.submitFeedback(draft: draft)
                ingestResult = res
            } catch {
                errorMessage = error.localizedDescription
            }
            isSubmitting = false
        }
    }
}

// MARK: - Local Redaction (Blur/Mask) Sheet

private struct MacFeedbackRedactionSheet: View {
    @Environment(\.dismiss) private var dismiss
    let attachment: FeedbackAttachmentDraft
    let onSave: (Data) -> Void

    @State private var rects: [CGRect] = []
    @State private var activeDragRect: CGRect? = nil

    var body: some View {
        VStack(spacing: 12) {
            HStack {
                Text("Draw rectangles over sensitive info to burn a privacy mask locally")
                    .font(.system(size: 13, weight: .semibold))
                    .foregroundColor(.white)
                Spacer()
                Button("Undo") {
                    if !rects.isEmpty { rects.removeLast() }
                }
                .disabled(rects.isEmpty)
                Button("Cancel") { dismiss() }
                Button("Apply Redaction") {
                    let out = FeedbackMediaProcessor.applyRedactionRects(attachment.data, normalizedRects: rects) ?? attachment.data
                    onSave(out)
                    dismiss()
                }
                .buttonStyle(.borderedProminent)
                .disabled(rects.isEmpty)
            }
            .padding(.horizontal, 16)
            .padding(.top, 14)

            if let img = NSImage(data: attachment.data) {
                GeometryReader { geo in
                    let aspect = CGFloat(attachment.width ?? 16) / CGFloat(max(1, attachment.height ?? 9))
                    let fitted = fitSize(aspect: aspect, in: geo.size)

                    ZStack {
                        Image(nsImage: img)
                            .resizable()
                            .frame(width: fitted.width, height: fitted.height)

                        ForEach(Array(rects.enumerated()), id: \.offset) { _, r in
                            Rectangle()
                                .fill(Color.black.opacity(0.92))
                                .overlay(Rectangle().stroke(ThemeColors.accentCyan, lineWidth: 1.5))
                                .frame(width: r.width * fitted.width, height: r.height * fitted.height)
                                .position(
                                    x: (r.origin.x + r.width / 2) * fitted.width,
                                    y: (r.origin.y + r.height / 2) * fitted.height
                                )
                        }

                        if let drag = activeDragRect {
                            Rectangle()
                                .fill(Color.black.opacity(0.75))
                                .overlay(Rectangle().stroke(ThemeColors.accentCyan, style: StrokeStyle(lineWidth: 2, dash: [4])))
                                .frame(width: drag.width * fitted.width, height: drag.height * fitted.height)
                                .position(
                                    x: (drag.origin.x + drag.width / 2) * fitted.width,
                                    y: (drag.origin.y + drag.height / 2) * fitted.height
                                )
                        }
                    }
                    .frame(width: fitted.width, height: fitted.height)
                    .contentShape(Rectangle())
                    .gesture(
                        DragGesture(minimumDistance: 4)
                            .onChanged { value in
                                activeDragRect = normalizedRect(from: value.startLocation, to: value.location, in: fitted)
                            }
                            .onEnded { value in
                                let r = normalizedRect(from: value.startLocation, to: value.location, in: fitted)
                                if r.width > 0.01 && r.height > 0.01 {
                                    rects.append(r)
                                }
                                activeDragRect = nil
                            }
                    )
                    .frame(maxWidth: .infinity, maxHeight: .infinity)
                }
                .padding(16)
            }
        }
        .frame(minWidth: 660, minHeight: 500)
        .background(ThemeColors.bgStop0)
    }

    private func fitSize(aspect: CGFloat, in container: CGSize) -> CGSize {
        let w = container.width
        let h = w / max(0.1, aspect)
        if h <= container.height { return CGSize(width: w, height: h) }
        return CGSize(width: container.height * aspect, height: container.height)
    }

    private func normalizedRect(from a: CGPoint, to b: CGPoint, in size: CGSize) -> CGRect {
        let minX = max(0, min(a.x, b.x) / max(1, size.width))
        let minY = max(0, min(a.y, b.y) / max(1, size.height))
        let maxX = min(1, max(a.x, b.x) / max(1, size.width))
        let maxY = min(1, max(a.y, b.y) / max(1, size.height))
        return CGRect(x: minX, y: minY, width: maxX - minX, height: maxY - minY)
    }
}

private struct MacFeedbackDiagnosticsPreviewSheet: View {
    @Environment(\.dismiss) private var dismiss
    let jsonString: String

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            HStack {
                Label("Exact Telemetry Payload Preview", systemImage: "doc.text.magnifyingglass")
                    .font(.system(size: 14, weight: .bold))
                    .foregroundColor(.white)
                Spacer()
                Button("Close") { dismiss() }
            }
            ScrollView {
                Text(jsonString)
                    .font(.system(size: 11.5, design: .monospaced))
                    .foregroundColor(ThemeColors.accentCyan)
                    .textSelection(.enabled)
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .padding(12)
            }
            .background(Color.black.opacity(0.35), in: RoundedRectangle(cornerRadius: 10))
        }
        .padding(18)
        .frame(minWidth: 520, minHeight: 400)
        .background(ThemeColors.bgStop0)
    }
}
