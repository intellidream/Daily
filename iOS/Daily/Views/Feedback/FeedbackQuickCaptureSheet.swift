import SwiftUI
import UIKit
import PhotosUI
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
    @State private var selectedPhotoItems: [PhotosPickerItem] = []
    @State private var suggestedSnapshot: Data? = nil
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
        NavigationStack {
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
                    formContent
                }
            }
            .navigationTitle("Feedback Hub")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .cancellationAction) {
                    Button("Cancel") { dismiss() }
                        .foregroundColor(ThemeColors.fgMutedDark)
                }
                if ingestResult == nil {
                    ToolbarItem(placement: .confirmationAction) {
                        Button {
                            submit()
                        } label: {
                            if isSubmitting {
                                ProgressView().tint(ThemeColors.accentCyan)
                            } else {
                                Text("Send")
                                    .fontWeight(.bold)
                                    .foregroundColor(ThemeColors.accentCyan)
                            }
                        }
                        .disabled(isSubmitting || !authService.isAuthenticated || bodyText.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty)
                    }
                }
            }
            .onDisappear {
                if voice.isRecording { voice.stopRecording() }
                voice.stopPlayback()
            }
            .onChange(of: selectedPhotoItems) { _, newItems in
                guard !newItems.isEmpty else { return }
                Task {
                    for item in newItems {
                        if attachments.count >= 3 { break }
                        if let data = try? await item.loadTransferable(type: Data.self) {
                            addImageData(data, kind: .image)
                        }
                    }
                    selectedPhotoItems = []
                }
            }
            .sheet(item: Binding(
                get: { redactingTargetId.flatMap { id in attachments.first(where: { $0.id == id }) } },
                set: { val in redactingTargetId = val?.id }
            )) { target in
                IOSFeedbackRedactionSheet(attachment: target) { updatedData in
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
                IOSFeedbackDiagnosticsPreviewSheet(
                    jsonString: FeedbackDiagnosticsBuffer.shared.buildPrettyPreviewJSON(
                        module: module,
                        includeBasicContext: includeBasicContext,
                        includeLogs: includeDiagnostics
                    )
                )
            }
        }
    }

    private var formContent: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 14) {
                if !authService.isAuthenticated {
                    HStack(spacing: 8) {
                        Image(systemName: "person.crop.circle.badge.exclamationmark")
                            .foregroundColor(ThemeColors.warning)
                        Text("Sign in to DayOne to submit feedback (Anonymous mode is still available once signed in).")
                            .font(.system(size: 12))
                            .foregroundColor(.white.opacity(0.9))
                    }
                    .padding(12)
                    .background(ThemeColors.warning.opacity(0.14), in: RoundedRectangle(cornerRadius: 12))
                }

                if let err = errorMessage ?? voice.statusError {
                    Text(err)
                        .font(.system(size: 12.5, weight: .medium))
                        .foregroundColor(Color.red.opacity(0.95))
                        .padding(10)
                        .frame(maxWidth: .infinity, alignment: .leading)
                        .background(Color.red.opacity(0.14), in: RoundedRectangle(cornerRadius: 10))
                }

                // Type & Module
                GlassCard(cornerRadius: 16, padding: 14) {
                    VStack(alignment: .leading, spacing: 10) {
                        ScrollView(.horizontal, showsIndicators: false) {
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
                                            Capsule().fill(kind == k ? ThemeColors.accentCyan.opacity(0.3) : Color.white.opacity(0.07))
                                        )
                                    }
                                    .buttonStyle(.plain)
                                }
                            }
                        }

                        HStack {
                            Text("Area")
                                .font(.system(size: 12.5, weight: .medium))
                                .foregroundColor(ThemeColors.fgMutedDark)
                            Spacer()
                            Picker("Area", selection: $module) {
                                ForEach(FeedbackModule.allCases) { m in
                                    Text(m.displayName).tag(m)
                                }
                            }
                            .tint(ThemeColors.accentCyan)
                        }

                        TextField("Optional short title", text: $title)
                            .font(.system(size: 13.5))
                            .foregroundColor(.white)
                            .padding(10)
                            .background(Color.white.opacity(0.06), in: RoundedRectangle(cornerRadius: 10))
                    }
                }

                // Voice + Text
                GlassCard(cornerRadius: 16, padding: 14) {
                    VStack(alignment: .leading, spacing: 10) {
                        HStack(spacing: 8) {
                            Text("Details")
                                .font(.system(size: 13, weight: .semibold))
                                .foregroundColor(.white)
                            Spacer()

                            Picker("Lang", selection: $voice.speechLocale) {
                                ForEach(FeedbackSpeechLocale.allCases) { loc in
                                    Text(loc.shortLabel).tag(loc)
                                }
                            }
                            .pickerStyle(.segmented)
                            .frame(width: 82)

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
                                HStack(spacing: 5) {
                                    Image(systemName: voice.isRecording ? "stop.circle.fill" : "mic.fill")
                                    Text(voice.isRecording ? String(format: "%.0fs", voice.elapsedSeconds) : "Speak")
                                }
                                .font(.system(size: 12, weight: .semibold))
                                .foregroundColor(.white)
                                .padding(.horizontal, 11)
                                .padding(.vertical, 6)
                                .background(Capsule().fill(voice.isRecording ? Color.red : ThemeColors.accentBlue))
                            }
                            .buttonStyle(.plain)
                        }

                        ZStack(alignment: .topLeading) {
                            if bodyText.isEmpty {
                                Text("Describe the bug, idea, or tap Speak for on-device dictation...")
                                    .font(.system(size: 13.5))
                                    .foregroundColor(ThemeColors.fgMutedDark.opacity(0.7))
                                    .padding(.top, 10)
                                    .padding(.leading, 8)
                            }
                            TextEditor(text: $bodyText)
                                .font(.system(size: 13.5))
                                .foregroundColor(.white)
                                .scrollContentBackground(.hidden)
                                .frame(minHeight: 110, maxHeight: 160)
                                .padding(4)
                        }
                        .background(Color.black.opacity(0.25), in: RoundedRectangle(cornerRadius: 10))

                        Toggle(isOn: $attachOriginalAudio) {
                            Text("Attach original audio (max 60s · auto-deleted after 30d)")
                                .font(.system(size: 11.5))
                                .foregroundColor(ThemeColors.fgMutedDark)
                        }
                        .tint(ThemeColors.accentCyan)
                        .disabled(voice.isRecording)

                        if voice.isTranscribingFile {
                            HStack(spacing: 6) {
                                ProgressView().scaleEffect(0.75).tint(ThemeColors.accentCyan)
                                Text("Transcribing locally...")
                                    .font(.system(size: 11.5))
                                    .foregroundColor(ThemeColors.accentCyan)
                            }
                        } else if let audioData = voice.recordedAudioData {
                            HStack(spacing: 10) {
                                Button {
                                    voice.togglePlayback()
                                } label: {
                                    Label(
                                        voice.isPlayingPreview ? "Pause" : "Audio \(Int(voice.recordedDurationSec ?? 0))s (\(audioData.count / 1024) KB)",
                                        systemImage: voice.isPlayingPreview ? "pause.fill" : "play.fill"
                                    )
                                    .font(.system(size: 11.5, weight: .semibold))
                                    .foregroundColor(ThemeColors.accentCyan)
                                }
                                .buttonStyle(.plain)
                                Spacer()
                                Button {
                                    voice.clearRecordedAudio()
                                } label: {
                                    Image(systemName: "trash")
                                        .font(.system(size: 12))
                                        .foregroundColor(.red)
                                }
                                .buttonStyle(.plain)
                            }
                            .padding(8)
                            .background(ThemeColors.accentCyan.opacity(0.12), in: RoundedRectangle(cornerRadius: 8))
                        }
                    }
                }

                // Screenshots
                GlassCard(cornerRadius: 16, padding: 14) {
                    VStack(alignment: .leading, spacing: 10) {
                        HStack {
                            Text("Screenshots (\(attachments.count)/3)")
                                .font(.system(size: 13, weight: .semibold))
                                .foregroundColor(.white)
                            Spacer()

                            Button {
                                captureCurrentWindowSnapshot()
                            } label: {
                                HStack(spacing: 5) {
                                    Image(systemName: "camera.viewfinder")
                                    Text("Snap")
                                        .lineLimit(1)
                                }
                                .font(.system(size: 12, weight: .semibold))
                                .foregroundColor(.white)
                                .padding(.horizontal, 10)
                                .padding(.vertical, 6)
                                .background(
                                    RoundedRectangle(cornerRadius: 8, style: .continuous)
                                        .fill(Color.white.opacity(0.09))
                                        .overlay(RoundedRectangle(cornerRadius: 8, style: .continuous).strokeBorder(Color.white.opacity(0.16), lineWidth: 1))
                                )
                            }
                            .buttonStyle(.plain)
                            .disabled(attachments.count >= 3)

                            PhotosPicker(selection: $selectedPhotoItems, maxSelectionCount: max(1, 3 - attachments.count), matching: .images) {
                                HStack(spacing: 5) {
                                    Image(systemName: "photo.on.rectangle")
                                    Text("Photos")
                                        .lineLimit(1)
                                }
                                .font(.system(size: 12, weight: .semibold))
                                .foregroundColor(ThemeColors.accentCyan)
                                .padding(.horizontal, 10)
                                .padding(.vertical, 6)
                                .background(
                                    RoundedRectangle(cornerRadius: 8, style: .continuous)
                                        .fill(ThemeColors.accentCyan.opacity(0.12))
                                        .overlay(RoundedRectangle(cornerRadius: 8, style: .continuous).strokeBorder(ThemeColors.accentCyan.opacity(0.32), lineWidth: 1))
                                )
                            }
                            .disabled(attachments.count >= 3)
                        }

                        if let snap = suggestedSnapshot, attachments.count < 3 {
                            HStack(spacing: 8) {
                                Button {
                                    addImageData(snap, kind: .screenshot)
                                    suggestedSnapshot = nil
                                } label: {
                                    HStack(spacing: 6) {
                                        Image(systemName: "sparkles.rectangle.stack")
                                            .font(.system(size: 12, weight: .semibold))
                                        Text("Attach screenshot of \(module.displayName)")
                                            .font(.system(size: 12, weight: .semibold))
                                            .lineLimit(1)
                                    }
                                    .foregroundColor(ThemeColors.accentCyan)
                                }
                                .buttonStyle(.plain)

                                Spacer()

                                Button {
                                    suggestedSnapshot = nil
                                } label: {
                                    Image(systemName: "xmark.circle.fill")
                                        .font(.system(size: 14))
                                        .foregroundColor(ThemeColors.fgMutedDark)
                                }
                                .buttonStyle(.plain)
                            }
                            .padding(.horizontal, 10)
                            .padding(.vertical, 8)
                            .background(
                                RoundedRectangle(cornerRadius: 10)
                                    .fill(ThemeColors.accentCyan.opacity(0.12))
                                    .overlay(RoundedRectangle(cornerRadius: 10).strokeBorder(ThemeColors.accentCyan.opacity(0.32), lineWidth: 1))
                            )
                        }

                        if !attachments.isEmpty {
                            ScrollView(.horizontal, showsIndicators: false) {
                                HStack(spacing: 12) {
                                    ForEach(attachments) { att in
                                        if let uiImg = UIImage(data: att.thumbnailData ?? att.data) {
                                            ZStack(alignment: .topTrailing) {
                                                Button {
                                                    redactingTargetId = att.id
                                                } label: {
                                                    VStack(spacing: 4) {
                                                        Image(uiImage: uiImg)
                                                            .resizable()
                                                            .scaledToFill()
                                                            .frame(width: 108, height: 74)
                                                            .clipped()
                                                            .cornerRadius(8)
                                                        Text(att.isRedacted ? "Redacted · \(att.data.count / 1024) KB" : "Tap to Blur")
                                                            .font(.system(size: 10))
                                                            .foregroundColor(att.isRedacted ? ThemeColors.success : ThemeColors.fgMutedDark)
                                                    }
                                                }
                                                .buttonStyle(.plain)

                                                Button {
                                                    attachments.removeAll { $0.id == att.id }
                                                } label: {
                                                    Image(systemName: "xmark.circle.fill")
                                                        .font(.system(size: 16))
                                                        .foregroundColor(.white)
                                                        .background(Circle().fill(Color.black.opacity(0.6)))
                                                }
                                                .buttonStyle(.plain)
                                                .offset(x: 4, y: -4)
                                            }
                                        }
                                    }
                                }
                            }
                        }
                    }
                }

                // Privacy & Telemetry
                GlassCard(cornerRadius: 16, padding: 14) {
                    VStack(alignment: .leading, spacing: 10) {
                        HStack {
                            Label("Privacy & Telemetry", systemImage: "hand.raised.fill")
                                .font(.system(size: 13, weight: .semibold))
                                .foregroundColor(ThemeColors.accentCyan)
                            Spacer()
                            Button("Preview JSON") {
                                showDiagnosticsPreview = true
                            }
                            .font(.system(size: 12, weight: .semibold))
                            .foregroundColor(ThemeColors.accentCyan)
                        }

                        Toggle("Submit Anonymously (no user ID)", isOn: $isAnonymous)
                            .font(.system(size: 12.5))
                            .tint(ThemeColors.accentCyan)
                        Toggle("App version & current module", isOn: $includeBasicContext)
                            .font(.system(size: 12.5))
                            .tint(ThemeColors.accentCyan)
                        Toggle("Sanitized error log (<=16 KB · no PII)", isOn: $includeDiagnostics)
                            .font(.system(size: 12.5))
                            .tint(ThemeColors.accentCyan)
                        Toggle("AI categorization (no PII, no training)", isOn: $allowAiTriage)
                            .font(.system(size: 12.5))
                            .tint(ThemeColors.accentCyan)
                        if kind == .idea {
                            Toggle("Allow public Feature Board promotion", isOn: $allowPublicPromotion)
                                .font(.system(size: 12.5))
                                .tint(ThemeColors.accentCyan)
                        }
                    }
                }

                Text("GDPR Notice: Stored in EU (eu-west-1). Voice clips auto-delete after 30 days; resolved screenshots after 90 days. Identified submissions can be permanently deleted anytime in Settings → Feedback Hub.")
                    .font(.system(size: 11))
                    .foregroundColor(ThemeColors.fgMutedDark)
            }
            .padding(16)
        }
    }

    private func successView(_ res: FeedbackIngestResponse) -> some View {
        VStack(spacing: 16) {
            Image(systemName: "checkmark.seal.fill")
                .font(.system(size: 46))
                .foregroundColor(ThemeColors.success)
            Text("Feedback Sent")
                .font(.system(size: 20, weight: .bold, design: .rounded))
                .foregroundColor(.white)
            Text(res.title)
                .font(.system(size: 14, weight: .semibold))
                .foregroundColor(ThemeColors.accentCyan)
                .multilineTextAlignment(.center)
            if let summary = res.aiSummary, !summary.isEmpty {
                Text(summary)
                    .font(.system(size: 12.5))
                    .foregroundColor(ThemeColors.fgMutedDark)
                    .multilineTextAlignment(.center)
            }
            Button {
                dismiss()
            } label: {
                Text("Done")
                    .font(.system(size: 15, weight: .semibold))
                    .foregroundColor(.white)
                    .frame(maxWidth: .infinity)
                    .padding(.vertical, 13)
                    .background(
                        RoundedRectangle(cornerRadius: 12, style: .continuous)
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
        .padding(28)
    }

    // MARK: - Helpers

    private func captureCurrentWindowSnapshot() {
        guard attachments.count < 3 else { return }
        if let raw = Self.captureKeyWindowJPEG() {
            addImageData(raw, kind: .screenshot)
            suggestedSnapshot = nil
        } else {
            errorMessage = "Could not capture current screen."
        }
    }

    public static func captureKeyWindowJPEG() -> Data? {
        let scenes = UIApplication.shared.connectedScenes.compactMap { $0 as? UIWindowScene }
        let window = scenes.flatMap(\.windows).first(where: \.isKeyWindow) ?? scenes.flatMap(\.windows).first
        guard let window else { return nil }
        let renderer = UIGraphicsImageRenderer(bounds: window.bounds)
        let img = renderer.image { _ in
            window.drawHierarchy(in: window.bounds, afterScreenUpdates: false)
        }
        return img.jpegData(compressionQuality: 0.85)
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
        if voice.isRecording { voice.stopRecording() }
        isSubmitting = true
        errorMessage = nil

        var finalAtts = attachments
        let hasAudio = voice.recordedAudioData != nil
        if let audioData = voice.recordedAudioData {
            finalAtts.append(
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
            attachments: finalAtts
        )

        Task {
            do {
                ingestResult = try await feedbackService.submitFeedback(draft: draft)
            } catch {
                errorMessage = error.localizedDescription
            }
            isSubmitting = false
        }
    }
}

private struct IOSFeedbackRedactionSheet: View {
    @Environment(\.dismiss) private var dismiss
    let attachment: FeedbackAttachmentDraft
    let onSave: (Data) -> Void

    @State private var rects: [CGRect] = []
    @State private var activeDragRect: CGRect? = nil

    var body: some View {
        NavigationStack {
            ZStack {
                ThemeColors.bgStop0.ignoresSafeArea()
                if let uiImg = UIImage(data: attachment.data) {
                    GeometryReader { geo in
                        let aspect = CGFloat(attachment.width ?? 9) / CGFloat(max(1, attachment.height ?? 16))
                        let fitted = fitSize(aspect: aspect, in: geo.size)

                        ZStack {
                            Image(uiImage: uiImg)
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
                                .onChanged { val in
                                    activeDragRect = normalizedRect(from: val.startLocation, to: val.location, in: fitted)
                                }
                                .onEnded { val in
                                    let r = normalizedRect(from: val.startLocation, to: val.location, in: fitted)
                                    if r.width > 0.01 && r.height > 0.01 { rects.append(r) }
                                    activeDragRect = nil
                                }
                        )
                        .frame(maxWidth: .infinity, maxHeight: .infinity)
                    }
                    .padding(16)
                }
            }
            .navigationTitle("Blur / Redact")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .cancellationAction) {
                    Button("Cancel") { dismiss() }
                }
                ToolbarItemGroup(placement: .confirmationAction) {
                    Button("Undo") {
                        if !rects.isEmpty { rects.removeLast() }
                    }
                    .disabled(rects.isEmpty)
                    Button("Apply") {
                        let out = FeedbackMediaProcessor.applyRedactionRects(attachment.data, normalizedRects: rects) ?? attachment.data
                        onSave(out)
                        dismiss()
                    }
                    .disabled(rects.isEmpty)
                }
            }
        }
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

private struct IOSFeedbackDiagnosticsPreviewSheet: View {
    @Environment(\.dismiss) private var dismiss
    let jsonString: String

    var body: some View {
        NavigationStack {
            ScrollView {
                Text(jsonString)
                    .font(.system(size: 11.5, design: .monospaced))
                    .foregroundColor(ThemeColors.accentCyan)
                    .textSelection(.enabled)
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .padding(14)
            }
            .background(ThemeColors.bgStop0.ignoresSafeArea())
            .navigationTitle("Exact Telemetry JSON")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .confirmationAction) {
                    Button("Done") { dismiss() }
                }
            }
        }
    }
}
