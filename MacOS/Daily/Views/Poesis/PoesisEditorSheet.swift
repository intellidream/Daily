import SwiftUI
import DailyCore

public struct PoesisEditorSheet: View {
    @State var entry: PoesisEntry
    public var autoStartDictation: Bool = false
    public let onSave: (PoesisEntry) -> Void

    @ObservedObject private var store = PoesisStore.shared
    @ObservedObject private var settingsService = SettingsService.shared
    @ObservedObject private var scriptStore = LoreenCustomScriptStore.shared
    @StateObject private var voice = FeedbackVoiceController()
    @Environment(\.dismiss) private var dismiss

    @State private var isPreviewMode: Bool = false
    @State private var voiceCommandsEnabled: Bool = true
    @State private var tagsText: String = ""
    @State private var didAutoStart: Bool = false

    public init(
        entry: PoesisEntry,
        autoStartDictation: Bool = false,
        onSave: @escaping (PoesisEntry) -> Void
    ) {
        self._entry = State(initialValue: entry)
        self.autoStartDictation = autoStartDictation
        self.onSave = onSave
        self._tagsText = State(initialValue: entry.tags.joined(separator: ", "))
    }

    public var body: some View {
        let skin = settingsService.settings.uiSkin
        let isLcars = skin.isLcars
        let p = LCARSPalette.forSkin(skin)
        let accent = isLcars ? p.primary : Color(hex: "#C4B5FD")

        VStack(spacing: 0) {
            // Header
            HStack(spacing: 10) {
                ForEach(PoesisEntryKind.allCases) { kind in
                    let selected = entry.entryKind == kind
                    Button {
                        if isLcars { LCARSSoundEngine.shared.play(.tab) }
                        entry.entryKind = kind
                    } label: {
                        HStack(spacing: 4) {
                            Image(systemName: kind.iconName).font(.system(size: 11, weight: .semibold))
                            Text(isLcars ? kind.lcarsLabel : kind.displayName)
                                .font(isLcars ? .lcars(size: 11.5, weight: .bold) : .system(size: 12, weight: .semibold))
                        }
                        .foregroundColor(selected ? (isLcars ? p.textOnPill : .black) : .white.opacity(0.75))
                        .padding(.horizontal, 11)
                        .padding(.vertical, 6)
                        .background(selected ? accent : Color.white.opacity(0.08), in: Capsule())
                    }
                    .buttonStyle(.plain)
                }

                Spacer()

                Button(isPreviewMode ? "Edit" : "Folio Preview") {
                    isPreviewMode.toggle()
                }
                .buttonStyle(.bordered)

                Button("Cancel") {
                    if voice.isRecording { voice.stopRecording() }
                    dismiss()
                }
                .buttonStyle(.bordered)

                Button("Save") {
                    if voice.isRecording { voice.stopRecording() }
                    entry.isDraft = false
                    saveAndPersist()
                    dismiss()
                }
                .buttonStyle(.borderedProminent)
                .tint(accent)
            }
            .padding(14)
            .background(Color.black.opacity(0.45))

            if isPreviewMode {
                PoesisFolioReaderView(
                    entry: finalizedEntry(),
                    isPeeking: true,
                    onEdit: { isPreviewMode = false },
                    onToggleFavorite: { entry.isFavorite.toggle() },
                    onToggleVeil: { entry.isVeiled.toggle() },
                    onDelete: {}
                )
            } else {
                VStack(spacing: 0) {
                    VStack(spacing: 6) {
                        TextField("Title (optional for poems)", text: $entry.title)
                            .textFieldStyle(.plain)
                            .font(.system(size: 22, weight: .bold, design: .serif))
                            .foregroundColor(.white)
                        TextField("Epigraph or dedication…", text: $entry.subtitle)
                            .textFieldStyle(.plain)
                            .font(.system(size: 13.5, design: .serif).italic())
                            .foregroundColor(.white.opacity(0.65))
                    }
                    .padding(.horizontal, 18)
                    .padding(.vertical, 12)

                    Divider().background(Color.white.opacity(0.1))

                    HStack(spacing: 8) {
                        Button {
                            Task { await toggleDictation() }
                        } label: {
                            HStack(spacing: 5) {
                                Image(systemName: voice.isRecording ? "stop.circle.fill" : "mic.fill")
                                Text(voice.isRecording ? "Stop" : "Dictate")
                            }
                            .font(.system(size: 11.5, weight: .bold))
                            .foregroundColor(voice.isRecording ? .white : .black)
                            .padding(.horizontal, 11)
                            .padding(.vertical, 6)
                            .background(voice.isRecording ? Color.red : accent, in: Capsule())
                        }
                        .buttonStyle(.plain)

                        Button {
                            let next: FeedbackSpeechLocale = voice.speechLocale == .romanian ? .english : .romanian
                            voice.speechLocale = next
                            entry.language = next == .romanian ? .ro : .en
                        } label: {
                            Text(voice.speechLocale.shortLabel)
                                .font(.system(size: 11, weight: .bold, design: .monospaced))
                                .foregroundColor(.white)
                                .padding(.horizontal, 8)
                                .padding(.vertical, 6)
                                .background(Color.white.opacity(0.12), in: Capsule())
                        }
                        .buttonStyle(.plain)

                        Button {
                            voiceCommandsEnabled.toggle()
                        } label: {
                            Text(voiceCommandsEnabled ? "Cmds ON" : "Cmds OFF")
                                .font(.system(size: 10.5, weight: .semibold))
                                .foregroundColor(voiceCommandsEnabled ? .green : .white.opacity(0.55))
                                .padding(.horizontal, 8)
                                .padding(.vertical, 6)
                                .background(Color.white.opacity(0.08), in: Capsule())
                        }
                        .buttonStyle(.plain)

                        Button("+ Line") { entry.body.append("\n") }
                            .buttonStyle(.bordered)
                            .controlSize(.small)
                        Button("+ Stanza") { entry.body.append("\n\n") }
                            .buttonStyle(.bordered)
                            .controlSize(.small)

                        HStack(spacing: 2) {
                            ForEach(PoesisAlignment.allCases) { align in
                                let icon = align == .leading ? "text.alignleft" : (align == .center ? "text.aligncenter" : "text.alignright")
                                Button {
                                    entry.style.align = align
                                } label: {
                                    Image(systemName: icon)
                                        .font(.system(size: 11, weight: .semibold))
                                        .foregroundColor(entry.style.align == align ? .black : .white.opacity(0.75))
                                        .frame(width: 24, height: 22)
                                        .background(entry.style.align == align ? accent : Color.clear, in: RoundedRectangle(cornerRadius: 5))
                                }
                                .buttonStyle(.plain)
                                .help("Align \(align.rawValue.capitalized)")
                            }
                        }
                        .padding(2)
                        .background(Color.white.opacity(0.08), in: RoundedRectangle(cornerRadius: 7))

                        Spacer()

                        Picker("Size", selection: $entry.style.fontSize) {
                            ForEach(PoesisFontSize.allCases) { sz in
                                Text(sz.displayName).tag(sz)
                            }
                        }
                        .frame(width: 72)

                        Picker("Paper", selection: $entry.style.paper) {
                            ForEach(PoesisPaperTheme.allCases) { paper in
                                Text(paper.displayName).tag(paper)
                            }
                        }
                        .frame(width: 120)

                        Picker("Font", selection: $entry.style.font) {
                            ForEach(PoesisFontFamily.allCases) { f in
                                Text(f.displayName).tag(f)
                            }
                        }
                        .frame(width: 85)
                    }
                    .padding(.horizontal, 16)
                    .padding(.vertical, 8)
                    .background(Color.white.opacity(0.03))

                    if let err = voice.statusError {
                        Text(err).font(.system(size: 11)).foregroundColor(.orange).padding(.horizontal, 18).padding(.vertical, 4)
                    }

                    TextEditor(text: $entry.body)
                        .font((settingsService.settings.isLoreenVeilActiveForPoesis || entry.isVeiled)
                              ? .custom(scriptStore.activePostScriptName, size: CGFloat(entry.style.fontSize.bodyPointSize))
                              : entry.style.swiftUIFont())
                        .multilineTextAlignment(entry.style.align.textAlignment)
                        .foregroundColor(.white)
                        .scrollContentBackground(.hidden)
                        .padding(14)

                    Divider().background(Color.white.opacity(0.1))

                    HStack(spacing: 10) {
                        Picker("Mood", selection: $entry.mood) {
                            Text("No mood").tag(Optional<PoesisMood>.none)
                            ForEach(PoesisMood.allCases) { m in
                                Text(m.displayName).tag(Optional(m))
                            }
                        }
                        .frame(width: 130)

                        Toggle("Loreen Veil", isOn: $entry.isVeiled)
                            .toggleStyle(.checkbox)
                            .font(.system(size: 11.5))

                        Toggle("Drop Cap", isOn: $entry.style.dropCap)
                            .toggleStyle(.checkbox)
                            .font(.system(size: 11.5))

                        Toggle("Divider ✦", isOn: $entry.style.stanzaDivider)
                            .toggleStyle(.checkbox)
                            .font(.system(size: 11.5))

                        TextField("tags, comma separated", text: $tagsText)
                            .textFieldStyle(.roundedBorder)
                            .font(.system(size: 11.5))
                    }
                    .padding(.horizontal, 16)
                    .padding(.vertical, 10)
                }
            }
        }
        .frame(minWidth: 740, minHeight: 560)
        .background(isLcars ? Color.black : Color(hex: "#0A0D16"))
        .onAppear {
            LoreenFontRegistry.registerIfNeeded()
            voice.speechLocale = entry.language == .en ? .english : .romanian
            if autoStartDictation && !didAutoStart {
                didAutoStart = true
                Task { await toggleDictation() }
            }
        }
        .onDisappear {
            if voice.isRecording { voice.stopRecording() }
        }
    }

    private func toggleDictation() async {
        let sep = entry.entryKind == .poem ? "\n" : " "
        await voice.toggleRecording(
            currentText: entry.body,
            attachOriginalAudio: false,
            appendSeparator: sep,
            transformSpoken: { spoken in
                PoesisFormattingEngine.processVoiceTranscript(spoken, commandsEnabled: voiceCommandsEnabled)
            },
            onTextChanged: { combined in
                entry.body = combined
            }
        )
    }

    private func finalizedEntry() -> PoesisEntry {
        var copy = entry
        copy.tags = tagsText
            .split(separator: ",")
            .map { $0.trimmingCharacters(in: .whitespacesAndNewlines) }
            .filter { !$0.isEmpty }
        copy.recomputeDerivedFields()
        return copy
    }

    private func saveAndPersist() {
        onSave(finalizedEntry())
    }
}
