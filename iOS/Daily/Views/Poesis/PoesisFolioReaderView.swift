import SwiftUI
import DailyCore
#if canImport(UIKit)
import UIKit
#endif

public struct PoesisFolioReaderView: View {
    public let entry: PoesisEntry
    public let isPeeking: Bool
    public let onEdit: () -> Void
    public let onToggleFavorite: () -> Void
    public let onToggleVeil: () -> Void
    public let onDelete: () -> Void
    public var onBack: (() -> Void)? = nil

    @ObservedObject private var settingsService = SettingsService.shared
    @State private var shareImageURL: URL? = nil
    @State private var showShareSheet = false
    @State private var toastMessage: String? = nil

    public init(
        entry: PoesisEntry,
        isPeeking: Bool = false,
        onEdit: @escaping () -> Void,
        onToggleFavorite: @escaping () -> Void,
        onToggleVeil: @escaping () -> Void,
        onDelete: @escaping () -> Void,
        onBack: (() -> Void)? = nil
    ) {
        self.entry = entry
        self.isPeeking = isPeeking
        self.onEdit = onEdit
        self.onToggleFavorite = onToggleFavorite
        self.onToggleVeil = onToggleVeil
        self.onDelete = onDelete
        self.onBack = onBack
    }

    private var effectiveVeil: Bool {
        let global = settingsService.settings.isLoreenVeilActiveForPoesis
        return (global || entry.isVeiled) && !isPeeking
    }

    public var body: some View {
        let skin = settingsService.settings.uiSkin
        let isLcars = skin.isLcars
        let p = LCARSPalette.forSkin(skin)
        let paper = entry.style.paper

        let bg = isLcars ? Color.black : Color(hex: paper.backgroundHex)
        let bg2 = isLcars ? p.surfaceElevated : Color(hex: paper.secondaryBackgroundHex)
        let ink = isLcars ? Color.white : Color(hex: paper.inkHex)
        let muted = isLcars ? p.textMuted : Color(hex: paper.mutedInkHex)
        let accent = isLcars ? p.primary : Color(hex: paper.accentHex)

        VStack(spacing: 0) {
            // Compact reader toolbar
            HStack(spacing: 8) {
                if let onBack {
                    Button {
                        if isLcars { LCARSSoundEngine.shared.play(.back) }
                        onBack()
                    } label: {
                        Image(systemName: "chevron.left")
                            .font(.system(size: 13, weight: .bold))
                            .foregroundColor(isLcars ? p.textOnPill : ink)
                            .frame(width: 30, height: 30)
                            .background(isLcars ? p.primary : ink.opacity(0.1), in: Circle())
                    }
                    .buttonStyle(.plain)
                }

                VStack(alignment: .leading, spacing: 1) {
                    Text(isLcars ? "PERSONAL LOG // \(entry.entryKind.lcarsLabel)" : entry.entryKind.displayName)
                        .font(isLcars ? .lcars(size: 11.5, weight: .bold) : .system(size: 11, weight: .semibold, design: .rounded))
                        .foregroundColor(accent)
                    Text(isLcars ? PoesisStardate.displayString(from: entry.writtenAt) : entry.writtenAt.formatted(.dateTime.day().month(.wide).year()))
                        .font(isLcars ? .lcarsNumeric(size: 10, weight: .medium) : .system(size: 10.5))
                        .foregroundColor(muted)
                }

                Spacer()

                Button(action: onToggleFavorite) {
                    Image(systemName: entry.isFavorite ? "heart.fill" : "heart")
                        .font(.system(size: 14, weight: .semibold))
                        .foregroundColor(entry.isFavorite ? .pink : muted)
                        .frame(width: 30, height: 30)
                        .background(ink.opacity(0.08), in: Circle())
                }
                .buttonStyle(.plain)

                Button(action: onToggleVeil) {
                    Image(systemName: entry.isVeiled ? "eye.slash.fill" : "eye")
                        .font(.system(size: 13.5, weight: .semibold))
                        .foregroundColor(entry.isVeiled ? accent : muted)
                        .frame(width: 30, height: 30)
                        .background(ink.opacity(0.08), in: Circle())
                }
                .buttonStyle(.plain)

                Menu {
                    Button {
                        exportPoemCard(skin: skin)
                    } label: {
                        Label("Export Poem Card (PNG)", systemImage: "photo.badge.arrow.down")
                    }
                    Button {
                        PoesisStore.shared.sendToTagdosQuickNote(entry)
                        showToast("Sent to TagDoS Quick Notes")
                    } label: {
                        Label("Send to TagDoS Notes", systemImage: "note.text.badge.plus")
                    }
                    Button {
                        PoesisStore.shared.sendLineToTagdosStream(entry.displayTitle)
                        showToast("Added tag to TagDoS Stream 1")
                    } label: {
                        Label("Add Title as TagDoS Pill", systemImage: "checklist")
                    }
                    Divider()
                    Button(role: .destructive, action: onDelete) {
                        Label("Move to Trash", systemImage: "trash")
                    }
                } label: {
                    Image(systemName: "ellipsis.circle")
                        .font(.system(size: 15, weight: .semibold))
                        .foregroundColor(muted)
                        .frame(width: 30, height: 30)
                        .background(ink.opacity(0.08), in: Circle())
                }

                Button {
                    if isLcars { LCARSSoundEngine.shared.play(.tap) }
                    onEdit()
                } label: {
                    Text(isLcars ? "EDIT" : "Edit")
                        .font(isLcars ? .lcars(size: 12, weight: .bold) : .system(size: 12.5, weight: .bold))
                        .foregroundColor(isLcars ? p.textOnPill : (paper.isLightPaper ? .white : .black))
                        .padding(.horizontal, 12)
                        .padding(.vertical, 6)
                        .background(accent, in: Capsule())
                }
                .buttonStyle(.plain)
            }
            .padding(.horizontal, 16)
            .padding(.vertical, 10)

            if isLcars {
                Rectangle().fill(accent.opacity(0.45)).frame(height: 2).padding(.horizontal, 16)
            }

            // Literary Reading Canvas
            ScrollView(showsIndicators: false) {
                VStack(alignment: entry.style.align.horizontalAlignment, spacing: 18) {
                    // Mood & Draft Badges
                    if entry.mood != nil || entry.isDraft || entry.isVeiled {
                        HStack(spacing: 8) {
                            if let mood = entry.mood {
                                Label(mood.displayName, systemImage: mood.symbol)
                                    .font(.system(size: 10.5, weight: .semibold))
                                    .foregroundColor(Color(hex: mood.accentHex))
                                    .padding(.horizontal, 8)
                                    .padding(.vertical, 3)
                                    .background(Color(hex: mood.accentHex).opacity(0.16), in: Capsule())
                            }
                            if entry.isDraft {
                                Text("Voice Draft")
                                    .font(.system(size: 10.5, weight: .bold))
                                    .foregroundColor(.orange)
                                    .padding(.horizontal, 8)
                                    .padding(.vertical, 3)
                                    .background(Color.orange.opacity(0.16), in: Capsule())
                            }
                            if effectiveVeil {
                                Label("Loreen Veiled", systemImage: "eye.slash.fill")
                                    .font(.system(size: 10.5, weight: .semibold))
                                    .foregroundColor(accent)
                            }
                        }
                        .frame(maxWidth: .infinity, alignment: entry.style.align.frameAlignment)
                    }

                    // Title & Epigraph (preserves original casing!)
                    VStack(alignment: entry.style.align.horizontalAlignment, spacing: 8) {
                        LoreenVeilText(
                            entry.displayTitle,
                            isVeiled: effectiveVeil,
                            size: 28,
                            weight: .bold,
                            design: entry.style.font == .mono ? .monospaced : .serif
                        )
                        .foregroundColor(ink)
                        .multilineTextAlignment(entry.style.align.textAlignment)

                        if !entry.subtitle.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty {
                            Text(entry.subtitle)
                                .font(entry.style.swiftUIFont(sizeOverride: 14.5, isVeiled: effectiveVeil).italic())
                                .foregroundColor(muted)
                                .multilineTextAlignment(entry.style.align.textAlignment)
                                .padding(.top, 2)
                        }
                    }
                    .frame(maxWidth: .infinity, alignment: entry.style.align.frameAlignment)

                    // Ornamental rule
                    Rectangle()
                        .fill(accent.opacity(0.4))
                        .frame(width: 56, height: 1.5)
                        .frame(maxWidth: .infinity, alignment: entry.style.align.frameAlignment)

                    // Body — ALWAYS preserves original casing & chosen literary font
                    if entry.entryKind == .poem {
                        poemBodyView(ink: ink, accent: accent, effectiveVeil: effectiveVeil)
                    } else {
                        proseOrJournalBodyView(ink: ink, accent: accent, effectiveVeil: effectiveVeil)
                    }

                    // Tags
                    if !entry.tags.isEmpty {
                        ScrollView(.horizontal, showsIndicators: false) {
                            HStack(spacing: 6) {
                                ForEach(entry.tags, id: \.self) { tag in
                                    Text("#\(tag)")
                                        .font(.system(size: 11, weight: .medium))
                                        .foregroundColor(muted)
                                        .padding(.horizontal, 8)
                                        .padding(.vertical, 3)
                                        .background(ink.opacity(0.08), in: Capsule())
                                }
                            }
                        }
                        .padding(.top, 8)
                    }

                    // Metrics & Context Stamp Footer
                    VStack(alignment: .leading, spacing: 6) {
                        Divider().background(ink.opacity(0.12))
                        HStack(spacing: 10) {
                            if entry.entryKind == .poem {
                                Text("\(PoesisFormattingEngine.countVerses(body: entry.body)) verses · \(entry.stanzaCount) stanzas")
                            } else {
                                Text("\(entry.wordCount) words")
                            }
                            Text("· \(entry.language.shortLabel)")
                            Spacer()
                            Text("SD \(entry.stardate)")
                        }
                        .font(.system(size: 11, weight: .medium, design: isLcars ? .monospaced : .serif))
                        .foregroundColor(muted)

                        if let ctx = entry.contextMeta, !ctx.summaryParts.isEmpty {
                            HStack(spacing: 5) {
                                Image(systemName: "sparkles")
                                    .font(.system(size: 10))
                                    .foregroundColor(accent.opacity(0.8))
                                Text(ctx.summaryParts.joined(separator: " · "))
                                    .font(.system(size: 11, design: .serif).italic())
                                    .foregroundColor(muted.opacity(0.9))
                            }
                        }
                    }
                    .padding(.top, 18)
                }
                .padding(.horizontal, 24)
                .padding(.vertical, 22)
                .frame(maxWidth: 660) // Ideal editorial measure on large screens
                .frame(maxWidth: .infinity)
            }
        }
        .background(
            LinearGradient(colors: [bg, bg2], startPoint: .top, endPoint: .bottom)
        )
        .overlay(alignment: .bottom) {
            if let toastMessage {
                Text(toastMessage)
                    .font(.system(size: 12, weight: .semibold))
                    .foregroundColor(.white)
                    .padding(.horizontal, 14)
                    .padding(.vertical, 8)
                    .background(Color.black.opacity(0.82), in: Capsule())
                    .padding(.bottom, 18)
                    .transition(.move(edge: .bottom).combined(with: .opacity))
            }
        }
        .sheet(isPresented: $showShareSheet) {
            if let url = shareImageURL {
                #if canImport(UIKit)
                PoesisShareSheet(items: [url])
                #endif
            }
        }
    }

    @ViewBuilder
    private func poemBodyView(ink: Color, accent: Color, effectiveVeil: Bool) -> some View {
        let stanzas = PoesisFormattingEngine.splitStanzas(entry.body)
        if stanzas.isEmpty {
            Text("Empty folio — tap Edit or dictate your first verse.")
                .font(.system(size: 15, design: .serif).italic())
                .foregroundColor(ink.opacity(0.45))
                .frame(maxWidth: .infinity, alignment: entry.style.align.frameAlignment)
        } else {
            VStack(alignment: entry.style.align.horizontalAlignment, spacing: 20) {
                ForEach(Array(stanzas.enumerated()), id: \.offset) { idx, lines in
                    VStack(alignment: entry.style.align.horizontalAlignment, spacing: CGFloat(entry.style.fontSize.lineSpacing)) {
                        ForEach(Array(lines.enumerated()), id: \.offset) { _, line in
                            Text(effectiveVeil ? AttributedString(line) : PoesisFormattingEngine.inlineAttributed(line))
                                .font(entry.style.swiftUIFont(isVeiled: effectiveVeil))
                                .foregroundColor(ink.opacity(0.95))
                                .multilineTextAlignment(entry.style.align.textAlignment)
                                .textSelection(.enabled)
                        }
                    }
                    if entry.style.stanzaDivider && idx < stanzas.count - 1 {
                        Text("✦")
                            .font(.system(size: 11))
                            .foregroundColor(accent.opacity(0.65))
                            .padding(.vertical, 2)
                    }
                }
            }
            .frame(maxWidth: .infinity, alignment: entry.style.align.frameAlignment)
        }
    }

    @ViewBuilder
    private func proseOrJournalBodyView(ink: Color, accent: Color, effectiveVeil: Bool) -> some View {
        let paragraphs = entry.body
            .replacingOccurrences(of: "\r\n", with: "\n")
            .components(separatedBy: "\n\n")
            .map { $0.trimmingCharacters(in: .whitespacesAndNewlines) }
            .filter { !$0.isEmpty }

        if paragraphs.isEmpty {
            Text("Begin writing your page…")
                .font(.system(size: 15, design: .serif).italic())
                .foregroundColor(ink.opacity(0.45))
                .frame(maxWidth: .infinity, alignment: .leading)
        } else {
            VStack(alignment: entry.style.align.horizontalAlignment, spacing: 16) {
                ForEach(Array(paragraphs.enumerated()), id: \.offset) { idx, para in
                    if para.hasPrefix("> ") {
                        HStack(alignment: .top, spacing: 12) {
                            Rectangle().fill(accent.opacity(0.75)).frame(width: 3)
                            Text(effectiveVeil ? AttributedString(String(para.dropFirst(2))) : PoesisFormattingEngine.inlineAttributed(String(para.dropFirst(2))))
                                .font(entry.style.swiftUIFont(isVeiled: effectiveVeil).italic())
                                .foregroundColor(ink.opacity(0.86))
                                .lineSpacing(CGFloat(entry.style.fontSize.lineSpacing))
                                .textSelection(.enabled)
                        }
                    } else if idx == 0 && entry.style.dropCap && !effectiveVeil, let firstChar = para.first {
                        let rest = String(para.dropFirst())
                        HStack(alignment: .top, spacing: 6) {
                            Text(String(firstChar))
                                .font(.system(size: 46, weight: .bold, design: .serif))
                                .foregroundColor(accent)
                                .padding(.top, -6)
                            Text(PoesisFormattingEngine.inlineAttributed(rest))
                                .font(entry.style.swiftUIFont(isVeiled: false))
                                .foregroundColor(ink.opacity(0.95))
                                .lineSpacing(CGFloat(entry.style.fontSize.lineSpacing))
                                .multilineTextAlignment(entry.style.align.textAlignment)
                                .textSelection(.enabled)
                        }
                    } else {
                        Text(effectiveVeil ? AttributedString(para) : PoesisFormattingEngine.inlineAttributed(para))
                            .font(entry.style.swiftUIFont(isVeiled: effectiveVeil))
                            .foregroundColor(ink.opacity(0.95))
                            .lineSpacing(CGFloat(entry.style.fontSize.lineSpacing))
                            .multilineTextAlignment(entry.style.align.textAlignment)
                            .textSelection(.enabled)
                    }
                }
            }
            .frame(maxWidth: .infinity, alignment: entry.style.align.frameAlignment)
        }
    }

    private func exportPoemCard(skin: AppUISkin) {
        guard let png = PoesisPoemCardRenderer.renderPNG(entry: entry, skin: skin) else {
            showToast("Could not render Poem Card")
            return
        }
        let safeTitle = entry.displayTitle
            .replacingOccurrences(of: "/", with: "-")
            .prefix(40)
        let url = FileManager.default.temporaryDirectory.appendingPathComponent("Poesis_\(safeTitle).png")
        try? png.write(to: url)
        self.shareImageURL = url
        self.showShareSheet = true
    }

    private func showToast(_ msg: String) {
        withAnimation { toastMessage = msg }
        DispatchQueue.main.asyncAfter(deadline: .now() + 2.0) {
            withAnimation { toastMessage = nil }
        }
    }
}
