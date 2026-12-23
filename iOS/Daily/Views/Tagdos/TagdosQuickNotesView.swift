import SwiftUI
import DailyCore

/// Dedicated Quick Notes stream featuring rich Markdown editing, live preview toggle,
/// search, pinning, and Supabase cloud synchronization.
public struct TagdosQuickNotesView: View {
    public var isPeeking: Bool = false
    @ObservedObject private var store = TagdosStore.shared
    @ObservedObject private var settingsService = SettingsService.shared
    @State private var searchText: String = ""
    @State private var activeEditingNote: TagDoQuickNote? = nil
    @State private var isCreatingNewNote: Bool = false

    public init(isPeeking: Bool = false) {
        self.isPeeking = isPeeking
    }

    private var isVeiled: Bool {
        settingsService.settings.isLoreenVeilActiveForNotes && !isPeeking
    }

    private var filteredNotes: [TagDoQuickNote] {
        let all = store.quickNotes
        guard !searchText.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty else {
            return all
        }
        let query = searchText.lowercased()
        return all.filter {
            $0.title.lowercased().contains(query) ||
            $0.content.lowercased().contains(query)
        }
    }

    private var pinnedNotes: [TagDoQuickNote] {
        filteredNotes.filter { $0.isPinned }
    }

    private var unpinnedNotes: [TagDoQuickNote] {
        filteredNotes.filter { !$0.isPinned }
    }

    public var body: some View {
        let skin = settingsService.settings.uiSkin
        let isLcars = skin.isLcars
        let p = LCARSPalette.forSkin(skin)

        VStack(spacing: 14) {
            // MARK: - Search & New Note Action Bar
            HStack(spacing: 10) {
                HStack(spacing: 6) {
                    Image(systemName: "magnifyingglass")
                        .font(.system(size: 13))
                        .foregroundColor(isLcars ? p.primary : Color.white.opacity(0.5))
                    TextField("Search notes...", text: $searchText)
                        .font(.system(size: 13))
                        .foregroundColor(isLcars ? p.textPrimary : .white)
                    if !searchText.isEmpty {
                        Button {
                            searchText = ""
                        } label: {
                            Image(systemName: "xmark.circle.fill")
                                .font(.system(size: 12))
                                .foregroundColor(isLcars ? p.textMuted : Color.white.opacity(0.5))
                        }
                    }
                }
                .padding(.horizontal, 10)
                .padding(.vertical, 7)
                .background(isLcars ? Color.black : Color.white.opacity(0.06))
                .cornerRadius(isLcars ? 8 : 10)
                .overlay(
                    RoundedRectangle(cornerRadius: isLcars ? 8 : 10)
                        .strokeBorder(isLcars ? p.primary.opacity(0.35) : Color.clear, lineWidth: 1)
                )

                Button {
                    if isLcars { LCARSSoundEngine.shared.play(.confirm) }
                    let newNote = TagDoQuickNote(
                        title: "",
                        content: ""
                    )
                    activeEditingNote = newNote
                    isCreatingNewNote = true
                } label: {
                    HStack(spacing: 4) {
                        Image(systemName: "plus")
                            .font(.system(size: 12, weight: .bold))
                        Text(isLcars ? "NEW" : "New")
                            .font(isLcars ? .lcars(size: 12.5, weight: .bold) : .system(size: 12, weight: .bold, design: .rounded))
                    }
                    .foregroundColor(isLcars ? p.textOnPill : .black)
                    .padding(.horizontal, 12)
                    .padding(.vertical, 7)
                    .background(isLcars ? p.secondary : ThemeColors.accentCyan)
                    .clipShape(isLcars ? AnyShape(UnevenRoundedRectangle(topLeadingRadius: 12, bottomLeadingRadius: 12, bottomTrailingRadius: 3, topTrailingRadius: 3, style: .continuous)) : AnyShape(Capsule()))
                }
                .buttonStyle(.plain)
            }

            // MARK: - Notes List
            if filteredNotes.isEmpty {
                emptyNotesState
            } else {
                ScrollView(showsIndicators: false) {
                    VStack(alignment: .leading, spacing: 16) {
                        if !pinnedNotes.isEmpty {
                            VStack(alignment: .leading, spacing: 8) {
                                Label(isLcars ? "PINNED" : "Pinned", systemImage: "pin.fill")
                                    .font(isLcars ? .lcars(size: 12, weight: .bold) : .system(size: 10.5, weight: .bold, design: .rounded))
                                    .foregroundColor(isLcars ? p.primary : ThemeColors.accentOrange)

                                ForEach(pinnedNotes) { note in
                                    noteRow(note)
                                }
                            }
                        }

                        if !unpinnedNotes.isEmpty {
                            VStack(alignment: .leading, spacing: 8) {
                                if !pinnedNotes.isEmpty {
                                    Label(isLcars ? "ALL NOTES" : "All Notes", systemImage: "note.text")
                                        .font(isLcars ? .lcars(size: 12, weight: .bold) : .system(size: 10.5, weight: .bold, design: .rounded))
                                        .foregroundColor(isLcars ? p.secondary : Color.white.opacity(0.45))
                                }

                                ForEach(unpinnedNotes) { note in
                                    noteRow(note)
                                }
                            }
                        }
                    }
                    .padding(.bottom, 20)
                }
            }
        }
        .sheet(item: $activeEditingNote) { note in
            MarkdownNoteEditorSheet(
                note: note,
                isNew: isCreatingNewNote,
                isVeiled: isVeiled
            ) { updatedNote in
                if isCreatingNewNote {
                    store.createQuickNote(title: updatedNote.title, content: updatedNote.content)
                } else {
                    store.updateQuickNote(id: updatedNote.id, title: updatedNote.title, content: updatedNote.content)
                }
            }
        }
    }

    // MARK: - Note Row Card
    @ViewBuilder
    private func noteRow(_ note: TagDoQuickNote) -> some View {
        let skin = settingsService.settings.uiSkin
        let isLcars = skin.isLcars
        let p = LCARSPalette.forSkin(skin)

        Button {
            if isLcars { LCARSSoundEngine.shared.play(.tap) }
            isCreatingNewNote = false
            activeEditingNote = note
        } label: {
            VStack(alignment: .leading, spacing: 6) {
                HStack(alignment: .top) {
                    LoreenVeilText(note.displayTitle, isVeiled: isVeiled, size: 14, weight: .bold, design: .rounded)
                        .foregroundColor(isLcars ? p.textPrimary : .white)
                        .lineLimit(1)

                    Spacer()

                    if note.isPinned {
                        Image(systemName: "pin.fill")
                            .font(.system(size: 11))
                            .foregroundColor(isLcars ? p.primary : ThemeColors.accentOrange)
                    }

                    Text(formattedDate(note.updatedAt))
                        .font(isLcars ? .lcarsNumeric(size: 10, weight: .medium) : .system(size: 10, weight: .medium))
                        .foregroundColor(isLcars ? p.textMuted : Color.white.opacity(0.45))
                }

                if !note.previewSnippet.isEmpty {
                    LoreenVeilText(note.previewSnippet, isVeiled: isVeiled, size: 12)
                        .foregroundColor(isLcars ? p.textMuted : Color.white.opacity(0.65))
                        .lineLimit(2)
                        .multilineTextAlignment(.leading)
                }
            }
            .padding(12)
            .padding(.leading, isLcars ? 3 : 0)
            .frame(maxWidth: .infinity, alignment: .leading)
            .background {
                if isLcars {
                    RoundedRectangle(cornerRadius: 10, style: .continuous)
                        .fill(p.surfaceElevated)
                        .overlay(alignment: .leading) {
                            RoundedRectangle(cornerRadius: 10, style: .continuous).fill(note.isPinned ? p.primary : p.secondary).frame(width: 3)
                        }
                } else {
                    RoundedRectangle(cornerRadius: 14)
                        .fill(Color.white.opacity(0.04))
                        .overlay(RoundedRectangle(cornerRadius: 14).strokeBorder(Color.white.opacity(0.08), lineWidth: 1))
                }
            }
        }
        .buttonStyle(.plain)
        .contextMenu {
            Button {
                store.togglePinQuickNote(id: note.id)
            } label: {
                Label(note.isPinned ? "Unpin" : "Pin to Top", systemImage: note.isPinned ? "pin.slash" : "pin")
            }

            Button {
                let entry = PoesisStore.shared.promoteTagdosNote(note, kind: .poem)
                PoesisStore.shared.pendingOpenEntryId = entry.id
                NotificationCenter.default.post(name: .dailySelectTab, object: NavigationTab.poesis)
            } label: {
                Label("Promote to Poesis (Poem)", systemImage: "text.book.closed.fill")
            }

            Button {
                let entry = PoesisStore.shared.promoteTagdosNote(note, kind: .journal)
                PoesisStore.shared.pendingOpenEntryId = entry.id
                NotificationCenter.default.post(name: .dailySelectTab, object: NavigationTab.poesis)
            } label: {
                Label("Promote to Poesis (Journal)", systemImage: "book.pages.fill")
            }

            Button(role: .destructive) {
                store.deleteQuickNote(id: note.id)
            } label: {
                Label("Delete Note", systemImage: "trash")
            }
        }
    }

    private var emptyNotesState: some View {
        VStack(spacing: 12) {
            Image(systemName: "note.text.badge.plus")
                .font(.system(size: 40))
                .foregroundColor(ThemeColors.accentCyan.opacity(0.5))
            Text("No Quick Notes Yet")
                .font(.system(size: 15, weight: .bold, design: .rounded))
                .foregroundColor(.white)
            Text("Create standalone markdown notes, research logs, checklists, or quick thoughts.")
                .font(.system(size: 12))
                .foregroundColor(Color.white.opacity(0.5))
                .multilineTextAlignment(.center)
                .padding(.horizontal, 20)
        }
        .padding(.vertical, 40)
    }

    private func formattedDate(_ date: Date) -> String {
        let cal = Calendar.current
        if cal.isDateInToday(date) {
            let f = DateFormatter()
            f.dateFormat = "HH:mm"
            return "Today \(f.string(from: date))"
        }
        let f = DateFormatter()
        f.dateFormat = "MMM d"
        return f.string(from: date)
    }
}

// MARK: - Markdown Note Editor Sheet
struct MarkdownNoteEditorSheet: View {
    @State var note: TagDoQuickNote
    let isNew: Bool
    var isVeiled: Bool = false
    let onSave: (TagDoQuickNote) -> Void
    @Environment(\.dismiss) private var dismiss

    @State private var isPreviewMode: Bool = false

    var body: some View {
        NavigationStack {
            VStack(spacing: 0) {
                // Header Title Input
                TextField("Note Title", text: $note.title)
                    .font(.system(size: 18, weight: .bold, design: .rounded))
                    .foregroundColor(.white)
                    .padding(.horizontal, 16)
                    .padding(.vertical, 12)
                    .background(Color.white.opacity(0.04))

                Divider().background(Color.white.opacity(0.1))

                // Toolbar: Mode Switcher + Formatting Tools
                HStack(spacing: 10) {
                    // Preview Toggle
                    Picker("Mode", selection: $isPreviewMode) {
                        Text("Edit").tag(false)
                        Text("Preview").tag(true)
                    }
                    .pickerStyle(.segmented)
                    .frame(width: 150)

                    Spacer()

                    if !isPreviewMode {
                        HStack(spacing: 8) {
                            Button { insertText("# ") } label: {
                                Text("H1").bold().font(.system(size: 11))
                            }
                            Button { insertText("**bold**") } label: {
                                Text("B").bold().font(.system(size: 11))
                            }
                            Button { insertText("*italic*") } label: {
                                Text("I").italic().font(.system(size: 11))
                            }
                            Button { insertText("\n- [ ] ") } label: {
                                Image(systemName: "checkmark.square").font(.system(size: 11))
                            }
                            Button { insertText("\n- ") } label: {
                                Image(systemName: "list.bullet").font(.system(size: 11))
                            }
                            Button { insertText("[Link](url)") } label: {
                                Image(systemName: "link").font(.system(size: 11))
                            }
                        }
                        .foregroundColor(ThemeColors.accentCyan)
                    }
                }
                .padding(.horizontal, 16)
                .padding(.vertical, 8)
                .background(Color.black.opacity(0.3))

                Divider().background(Color.white.opacity(0.1))

                // Content: Editor or Rendered Markdown
                if isPreviewMode {
                    ScrollView {
                        VStack(alignment: .leading, spacing: 10) {
                            if !note.title.isEmpty {
                                LoreenVeilText(note.title, isVeiled: isVeiled, size: 20, weight: .bold, design: .rounded)
                                    .foregroundColor(.white)
                            }

                            LoreenVeilMarkdownText(note.content, isVeiled: isVeiled, size: 14)
                                .foregroundColor(Color.white.opacity(0.9))
                                .tint(ThemeColors.accentCyan)
                                .lineSpacing(5)
                                .textSelection(.enabled)
                        }
                        .padding(16)
                        .frame(maxWidth: .infinity, alignment: .leading)
                    }
                } else {
                    TextEditor(text: $note.content)
                        .font(.system(size: 14, design: .monospaced))
                        .foregroundColor(.white)
                        .scrollContentBackground(.hidden)
                        .padding(16)
                        .background(Color.black)
                }
            }
            .background(Color.black.ignoresSafeArea())
            .navigationTitle(isNew ? "New Note" : "Edit Note")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .cancellationAction) {
                    Button("Cancel") { dismiss() }
                        .foregroundColor(Color.white.opacity(0.7))
                }
                ToolbarItem(placement: .confirmationAction) {
                    Button("Save") {
                        onSave(note)
                        dismiss()
                    }
                    .font(.system(size: 14, weight: .bold, design: .rounded))
                    .foregroundColor(ThemeColors.accentCyan)
                }
            }
        }
    }

    private func insertText(_ text: String) {
        note.content += text
    }
}
