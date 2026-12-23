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

        NavigationStack {
            VStack(spacing: 0) {
                // Kind & Preview Mode bar
                HStack(spacing: 8) {
                    ForEach(PoesisEntryKind.allCases) { kind in
                        let selected = entry.entryKind == kind
                        Button {
                            if isLcars { LCARSSoundEngine.shared.play(.tab) }
                            entry.entryKind = kind
                            if entry.body.isEmpty {
                                entry.style = PoesisStyle.defaultFor(kind: kind)
                            }
                        } label: {
                            HStack(spacing: 4) {
                                Image(systemName: kind.iconName)
                                    .font(.system(size: 11, weight: .semibold))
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

                    Button {
                        isPreviewMode.toggle()
                    } label: {
                        Label(isPreviewMode ? "Edit" : "Folio", systemImage: isPreviewMode ? "pencil" : "book.pages")
                            .font(.system(size: 11.5, weight: .semibold))
                            .foregroundColor(accent)
                            .padding(.horizontal, 10)
                            .padding(.vertical, 5)
                            .background(accent.opacity(0.15), in: Capsule())
                    }
                    .buttonStyle(.plain)
                }
                .padding(.horizontal, 14)
                .padding(.vertical, 10)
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
                    editorContent(isLcars: isLcars, p: p, accent: accent)
                }
            }
            .background(isLcars ? Color.black : Color(hex: "#0A0D16"))
            .navigationTitle(isLcars ? "SD \(entry.stardate)" : "Studio")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .cancellationAction) {
                    Button("Close") {
                        if voice.isRecording { voice.stopRecording() }
                        saveAndPersist()
                        dismiss()
                    }
                }
                ToolbarItem(placement: .confirmationAction) {
                    Button("Save") {
                        if voice.isRecording { voice.stopRecording() }
                        entry.isDraft = false
                        saveAndPersist()
                        dismiss()
                    }
                    .bold()
                }
            }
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
    }

    @ViewBuilder
    private func editorContent(isLcars: Bool, p: LCARSPalette, accent: Color) -> some View {
        VStack(spacing: 0) {
            // Title & Epigraph
            VStack(spacing: 6) {
                TextField("Title (optional for poems)", text: $entry.title)
                    .font(.system(size: 20, weight: .bold, design: .serif))
                    .foregroundColor(.white)
                TextField(entry.entryKind == .poem ? "Epigraph or dedication…" : "Subtitle or opening quote…", text: $entry.subtitle)
                    .font(.system(size: 13.5, design: .serif).italic())
                    .foregroundColor(.white.opacity(0.65))
            }
            .padding(.horizontal, 16)
            .padding(.vertical, 10)

            Divider().background(Color.white.opacity(0.1))

            // Voice Dictation & Poetry Toolbar
            ScrollView(.horizontal, showsIndicators: false) {
                HStack(spacing: 8) {
                    // Mic button
                    Button {
                        Task { await toggleDictation() }
                    } label: {
                        HStack(spacing: 5) {
                            Image(systemName: voice.isRecording ? "stop.circle.fill" : "mic.fill")
                                .font(.system(size: 12, weight: .bold))
                            Text(voice.isRecording ? "Stop" : "Dictate")
                                .font(.system(size: 11.5, weight: .bold))
                        }
                        .foregroundColor(voice.isRecording ? .white : .black)
                        .padding(.horizontal, 11)
                        .padding(.vertical, 6)
                        .background(voice.isRecording ? Color.red : accent, in: Capsule())
                    }
                    .buttonStyle(.plain)

                    // RO / EN Locale Switcher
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

                    // Direct 3-button Verse Alignment control
                    HStack(spacing: 2) {
                        ForEach(PoesisAlignment.allCases) { align in
                            let icon = align == .leading ? "text.alignleft" : (align == .center ? "text.aligncenter" : "text.alignright")
                            Button {
                                entry.style.align = align
                            } label: {
                                Image(systemName: icon)
                                    .font(.system(size: 11.5, weight: .semibold))
                                    .foregroundColor(entry.style.align == align ? .black : .white.opacity(0.8))
                                    .frame(width: 26, height: 24)
                                    .background(entry.style.align == align ? accent : Color.clear, in: RoundedRectangle(cornerRadius: 6))
                            }
                            .buttonStyle(.plain)
                        }
                    }
                    .padding(2)
                    .background(Color.white.opacity(0.1), in: RoundedRectangle(cornerRadius: 8))

                    // Voice Commands Toggle
                    Button {
                        voiceCommandsEnabled.toggle()
                    } label: {
                        Label(voiceCommandsEnabled ? "Cmds ON" : "Cmds OFF", systemImage: "text.badge.plus")
                            .font(.system(size: 10.5, weight: .semibold))
                            .foregroundColor(voiceCommandsEnabled ? .green : .white.opacity(0.55))
                            .padding(.horizontal, 8)
                            .padding(.vertical, 6)
                            .background(Color.white.opacity(0.08), in: Capsule())
                    }
                    .buttonStyle(.plain)

                    Button {
                        appendText("\n")
                    } label: {
                        Text("+ Line")
                            .font(.system(size: 11, weight: .semibold))
                            .foregroundColor(accent)
                            .padding(.horizontal, 9)
                            .padding(.vertical, 6)
                            .background(accent.opacity(0.14), in: Capsule())
                    }
                    .buttonStyle(.plain)

                    Button {
                        appendText("\n\n")
                    } label: {
                        Text("+ Stanza")
                            .font(.system(size: 11, weight: .semibold))
                            .foregroundColor(accent)
                            .padding(.horizontal, 9)
                            .padding(.vertical, 6)
                            .background(accent.opacity(0.14), in: Capsule())
                    }
                    .buttonStyle(.plain)

                    // Paper selector menu
                    Menu {
                        ForEach(PoesisPaperTheme.allCases) { paper in
                            Button {
                                entry.style.paper = paper
                            } label: {
                                Label(paper.displayName, systemImage: entry.style.paper == paper ? "checkmark" : "paintpalette")
                            }
                        }
                    } label: {
                        Label(entry.style.paper.displayName, systemImage: "paintpalette.fill")
                            .font(.system(size: 11, weight: .semibold))
                            .foregroundColor(.white.opacity(0.85))
                            .padding(.horizontal, 9)
                            .padding(.vertical, 6)
                            .background(Color.white.opacity(0.1), in: Capsule())
                    }

                    // Font selector menu
                    Menu {
                        ForEach(PoesisFontFamily.allCases) { f in
                            Button {
                                entry.style.font = f
                            } label: {
                                Label(f.displayName, systemImage: entry.style.font == f ? "checkmark" : "textformat")
                            }
                        }
                        Divider()
                        ForEach(PoesisAlignment.allCases) { a in
                            Button {
                                entry.style.align = a
                            } label: {
                                Label(a.rawValue.capitalized, systemImage: a.iconName)
                            }
                        }
                        Divider()
                        Toggle("Drop Cap (Prose)", isOn: $entry.style.dropCap)
                        Toggle("Stanza Divider (✦)", isOn: $entry.style.stanzaDivider)
                    } label: {
                        Image(systemName: "textformat.size")
                            .font(.system(size: 12, weight: .semibold))
                            .foregroundColor(.white.opacity(0.85))
                            .padding(.horizontal, 9)
                            .padding(.vertical, 6)
                            .background(Color.white.opacity(0.1), in: Capsule())
                    }
                }
                .padding(.horizontal, 14)
                .padding(.vertical, 8)
            }
            .background(Color.white.opacity(0.03))

            if voice.isRecording {
                HStack(spacing: 6) {
                    Circle().fill(Color.red).frame(width: 7, height: 7)
                    Text("Listening (\(voice.speechLocale.shortLabel)) · \(voiceCommandsEnabled ? "Say “vers nou” / “strofă nouă” / “new stanza”" : "Direct dictation")")
                        .font(.system(size: 10.5, weight: .medium))
                        .foregroundColor(.white.opacity(0.8))
                        .lineLimit(1)
                    Spacer()
                }
                .padding(.horizontal, 16)
                .padding(.vertical, 5)
                .background(Color.red.opacity(0.18))
            }

            if let err = voice.statusError {
                Text(err)
                    .font(.system(size: 11))
                    .foregroundColor(.orange)
                    .padding(.horizontal, 16)
                    .padding(.vertical, 4)
            }

            // Main literary editor — preserves exact casing & line breaks
            TextEditor(text: $entry.body)
                .font((settingsService.settings.isLoreenVeilActiveForPoesis || entry.isVeiled)
                      ? .custom(scriptStore.activePostScriptName, size: CGFloat(entry.style.fontSize.bodyPointSize))
                      : entry.style.swiftUIFont())
                .foregroundColor(.white)
                .scrollContentBackground(.hidden)
                .padding(.horizontal, 12)
                .padding(.top, 8)
                .multilineTextAlignment(entry.style.align.textAlignment)

            Divider().background(Color.white.opacity(0.1))

            // Compact Metadata Bar (Mood, Collection, Tags, Veil Lock)
            ScrollView(.horizontal, showsIndicators: false) {
                HStack(spacing: 8) {
                    Menu {
                        Button("None") { entry.mood = nil }
                        ForEach(PoesisMood.allCases) { m in
                            Button {
                                entry.mood = m
                            } label: {
                                Label(m.displayName, systemImage: m.symbol)
                            }
                        }
                    } label: {
                        Label(entry.mood?.displayName ?? "Mood", systemImage: entry.mood?.symbol ?? "face.smiling")
                            .font(.system(size: 11, weight: .semibold))
                            .foregroundColor(entry.mood.map { Color(hex: $0.accentHex) } ?? .white.opacity(0.7))
                            .padding(.horizontal, 9)
                            .padding(.vertical, 5)
                            .background(Color.white.opacity(0.08), in: Capsule())
                    }

                    Menu {
                        Button("Unfiled") { entry.collectionId = nil }
                        ForEach(store.collections) { col in
                            Button(col.title) { entry.collectionId = col.id }
                        }
                    } label: {
                        let colName = store.collections.first(where: { $0.id == entry.collectionId })?.title ?? "Folio"
                        Label(colName, systemImage: "folder")
                            .font(.system(size: 11, weight: .semibold))
                            .foregroundColor(.white.opacity(0.75))
                            .padding(.horizontal, 9)
                            .padding(.vertical, 5)
                            .background(Color.white.opacity(0.08), in: Capsule())
                    }

                    Button {
                        entry.isVeiled.toggle()
                    } label: {
                        Label(entry.isVeiled ? "Veiled" : "Public", systemImage: entry.isVeiled ? "eye.slash.fill" : "eye")
                            .font(.system(size: 11, weight: .semibold))
                            .foregroundColor(entry.isVeiled ? accent : .white.opacity(0.7))
                            .padding(.horizontal, 9)
                            .padding(.vertical, 5)
                            .background(Color.white.opacity(0.08), in: Capsule())
                    }
                    .buttonStyle(.plain)

                    TextField("tags, comma separated", text: $tagsText)
                        .font(.system(size: 11))
                        .foregroundColor(.white.opacity(0.85))
                        .frame(width: 150)
                        .padding(.horizontal, 8)
                        .padding(.vertical, 5)
                        .background(Color.white.opacity(0.06), in: Capsule())
                }
                .padding(.horizontal, 14)
                .padding(.vertical, 8)
            }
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

    private func appendText(_ str: String) {
        entry.body.append(str)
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
        let final = finalizedEntry()
        onSave(final)
    }
}
