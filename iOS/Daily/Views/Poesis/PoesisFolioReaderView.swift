import SwiftUI
import DailyCore
#if canImport(UIKit)
import UIKit
#endif

public struct PoesisFolioReaderView: View {
    public let entry: PoesisEntry
    public let isPeeking: Bool
    public let isFullStudioMode: Bool
    public let onToggleFullStudio: (() -> Void)?
    public let onTogglePeek: (() -> Void)?
    public let onEdit: () -> Void
    public let onToggleFavorite: () -> Void
    public let onToggleVeil: () -> Void
    public let onDelete: () -> Void
    public let onStyleChange: ((PoesisStyle) -> Void)?
    public var onBack: (() -> Void)? = nil

    @ObservedObject private var settingsService = SettingsService.shared
    @ObservedObject private var scriptStore = LoreenCustomScriptStore.shared
    @State private var shareImageURL: URL? = nil
    @State private var showShareSheet = false
    @State private var showExportSheet = false
    @State private var toastMessage: String? = nil

    public init(
        entry: PoesisEntry,
        isPeeking: Bool = false,
        isFullStudioMode: Bool = false,
        onToggleFullStudio: (() -> Void)? = nil,
        onTogglePeek: (() -> Void)? = nil,
        onEdit: @escaping () -> Void,
        onToggleFavorite: @escaping () -> Void,
        onToggleVeil: @escaping () -> Void,
        onDelete: @escaping () -> Void,
        onStyleChange: ((PoesisStyle) -> Void)? = nil,
        onBack: (() -> Void)? = nil
    ) {
        self.entry = entry
        self.isPeeking = isPeeking
        self.isFullStudioMode = isFullStudioMode
        self.onToggleFullStudio = onToggleFullStudio
        self.onTogglePeek = onTogglePeek
        self.onEdit = onEdit
        self.onToggleFavorite = onToggleFavorite
        self.onToggleVeil = onToggleVeil
        self.onDelete = onDelete
        self.onStyleChange = onStyleChange
        self.onBack = onBack
    }

    private var hasAnyVeil: Bool {
        settingsService.settings.isLoreenVeilActiveForPoesis || entry.isVeiled
    }

    private var effectiveVeil: Bool {
        hasAnyVeil && !isPeeking
    }

    private func fontFor(size: CGFloat, veiled: Bool) -> Font {
        if veiled {
            return .custom(scriptStore.activePostScriptName, size: size)
        }
        return entry.style.swiftUIFont(sizeOverride: size, isVeiled: false)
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
            HStack(spacing: 7) {
                if let onBack {
                    Button {
                        if isLcars { LCARSSoundEngine.shared.play(.back) }
                        onBack()
                    } label: {
                        HStack(spacing: 3) {
                            Image(systemName: "chevron.left").font(.system(size: 12, weight: .bold))
                            if isLcars { Text("LIST").font(.lcars(size: 10.5, weight: .bold)) }
                        }
                        .foregroundColor(isLcars ? p.textOnPill : ink)
                        .padding(.horizontal, isLcars ? 10 : 8)
                        .frame(height: 30)
                        .background(
                            isLcars ? p.secondary : ink.opacity(0.1),
                            in: isLcars
                                ? AnyShape(UnevenRoundedRectangle(topLeadingRadius: 14, bottomLeadingRadius: 14, bottomTrailingRadius: 3, topTrailingRadius: 3))
                                : AnyShape(Circle())
                        )
                    }
                    .buttonStyle(.plain)
                }

                VStack(alignment: .leading, spacing: 1) {
                    Text(isLcars ? "PERSONAL LOG // \(entry.entryKind.lcarsLabel)" : entry.entryKind.displayName)
                        .font(isLcars ? .lcars(size: 11, weight: .bold) : .system(size: 11, weight: .semibold, design: .rounded))
                        .foregroundColor(accent)
                        .lineLimit(1)
                    Text(isLcars ? PoesisStardate.displayString(from: entry.writtenAt) : entry.writtenAt.formatted(.dateTime.day().month(.abbreviated).year()))
                        .font(isLcars ? .lcarsNumeric(size: 9.5, weight: .medium) : .system(size: 10))
                        .foregroundColor(muted)
                        .lineLimit(1)
                }

                Spacer(minLength: 2)

                if hasAnyVeil, let onTogglePeek {
                    Button(action: onTogglePeek) {
                        Image(systemName: isPeeking ? "eye.fill" : "eye.slash.fill")
                            .font(.system(size: 12.5, weight: .semibold))
                            .foregroundColor(isPeeking ? .green : accent)
                            .frame(width: 28, height: 28)
                            .background(ink.opacity(0.08), in: Circle())
                    }
                    .buttonStyle(.plain)
                }

                if let onToggleFullStudio {
                    Button(action: onToggleFullStudio) {
                        Image(systemName: isFullStudioMode ? "rectangle.split.2x1" : "arrow.up.left.and.arrow.down.right")
                            .font(.system(size: 12, weight: .semibold))
                            .foregroundColor(isFullStudioMode ? accent : muted)
                            .frame(width: 28, height: 28)
                            .background(ink.opacity(0.08), in: Circle())
                    }
                    .buttonStyle(.plain)
                }

                Button(action: onToggleFavorite) {
                    Image(systemName: entry.isFavorite ? "heart.fill" : "heart")
                        .font(.system(size: 13, weight: .semibold))
                        .foregroundColor(entry.isFavorite ? .pink : muted)
                        .frame(width: 28, height: 28)
                        .background(ink.opacity(0.08), in: Circle())
                }
                .buttonStyle(.plain)

                // Visible Trash button
                Button {
                    if isLcars { LCARSSoundEngine.shared.play(.alert) }
                    onDelete()
                } label: {
                    Image(systemName: "trash")
                        .font(.system(size: 12.5, weight: .semibold))
                        .foregroundColor(.red.opacity(0.88))
                        .frame(width: 28, height: 28)
                        .background(Color.red.opacity(0.12), in: Circle())
                }
                .buttonStyle(.plain)

                Menu {
                    Button {
                        showExportSheet = true
                    } label: {
                        Label("Export Poem Card (PNG)…", systemImage: "photo.badge.arrow.down")
                    }
                    Button(action: onToggleVeil) {
                        Label(entry.isVeiled ? "Unveil This Entry" : "Veil This Entry (Loreen)", systemImage: entry.isVeiled ? "eye" : "eye.slash")
                    }
                    if let onStyleChange {
                        Menu("Paper Theme") {
                            ForEach(PoesisPaperTheme.allCases) { pTheme in
                                Button {
                                    var s = entry.style; s.paper = pTheme; onStyleChange(s)
                                } label: {
                                    Label(pTheme.displayName, systemImage: entry.style.paper == pTheme ? "checkmark" : "paintpalette")
                                }
                            }
                        }
                        Menu("Font") {
                            ForEach(PoesisFontFamily.allCases) { f in
                                Button {
                                    var s = entry.style; s.font = f; onStyleChange(s)
                                } label: {
                                    Label(f.displayName, systemImage: entry.style.font == f ? "checkmark" : "textformat")
                                }
                            }
                        }
                        Menu("Text Size") {
                            ForEach(PoesisFontSize.allCases) { sz in
                                Button {
                                    var s = entry.style; s.fontSize = sz; onStyleChange(s)
                                } label: {
                                    Label(sz.displayName, systemImage: entry.style.fontSize == sz ? "checkmark" : "textformat.size")
                                }
                            }
                        }
                    }
                    Divider()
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
                } label: {
                    Image(systemName: "ellipsis.circle")
                        .font(.system(size: 14, weight: .semibold))
                        .foregroundColor(muted)
                        .frame(width: 28, height: 28)
                        .background(ink.opacity(0.08), in: Circle())
                }

                Button {
                    if isLcars { LCARSSoundEngine.shared.play(.tap) }
                    onEdit()
                } label: {
                    Text(isLcars ? "EDIT" : "Edit")
                        .font(isLcars ? .lcars(size: 11.5, weight: .bold) : .system(size: 12, weight: .bold))
                        .foregroundColor(isLcars ? p.textOnPill : (paper.isLightPaper ? .white : .black))
                        .padding(.horizontal, 11)
                        .padding(.vertical, 5)
                        .background(accent, in: Capsule())
                }
                .buttonStyle(.plain)
            }
            .padding(.horizontal, 14)
            .padding(.vertical, 9)

            // Direct Alignment & Quick Style Strip
            if let onStyleChange {
                HStack(spacing: 8) {
                    HStack(spacing: 2) {
                        ForEach(PoesisAlignment.allCases) { align in
                            let icon = align == .leading ? "text.alignleft" : (align == .center ? "text.aligncenter" : "text.alignright")
                            let active = entry.style.align == align
                            Button {
                                var updated = entry.style
                                updated.align = align
                                onStyleChange(updated)
                            } label: {
                                Image(systemName: icon)
                                    .font(.system(size: 11.5, weight: .semibold))
                                    .foregroundColor(active ? (paper.isLightPaper && !isLcars ? .white : .black) : muted)
                                    .frame(width: 28, height: 24)
                                    .background(active ? accent : Color.clear, in: RoundedRectangle(cornerRadius: 6))
                            }
                            .buttonStyle(.plain)
                        }
                    }
                    .padding(2)
                    .background(ink.opacity(0.08), in: RoundedRectangle(cornerRadius: 8))

                    Spacer()

                    if !isLcars {
                        HStack(spacing: 5) {
                            ForEach(PoesisPaperTheme.allCases) { pTheme in
                                Button {
                                    var updated = entry.style; updated.paper = pTheme; onStyleChange(updated)
                                } label: {
                                    Circle()
                                        .fill(Color(hex: pTheme.backgroundHex))
                                        .frame(width: 17, height: 17)
                                        .overlay(
                                            Circle().strokeBorder(entry.style.paper == pTheme ? accent : ink.opacity(0.28), lineWidth: entry.style.paper == pTheme ? 2 : 1)
                                        )
                                }
                                .buttonStyle(.plain)
                            }
                        }
                    }
                }
                .padding(.horizontal, 14)
                .padding(.bottom, 8)
            }

            if isLcars {
                Rectangle().fill(accent.opacity(0.45)).frame(height: 2).padding(.horizontal, 14)
            }

            // Literary Reading Canvas
            ScrollView(showsIndicators: false) {
                VStack(alignment: entry.style.align.horizontalAlignment, spacing: 18) {
                    if entry.mood != nil || entry.isDraft || effectiveVeil {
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
                            LoreenVeilText(
                                entry.subtitle,
                                isVeiled: effectiveVeil,
                                size: 14.5,
                                weight: .regular,
                                design: .serif
                            )
                            .foregroundColor(muted)
                            .lineSpacing(4)
                            .multilineTextAlignment(entry.style.align.textAlignment)
                            .padding(.top, 2)
                        }
                    }
                    .frame(maxWidth: .infinity, alignment: entry.style.align.frameAlignment)

                    Rectangle()
                        .fill(accent.opacity(0.4))
                        .frame(width: 56, height: 1.5)
                        .frame(maxWidth: .infinity, alignment: entry.style.align.frameAlignment)

                    if entry.entryKind == .poem {
                        poemBodyView(ink: ink, accent: accent, effectiveVeil: effectiveVeil)
                    } else {
                        proseOrJournalBodyView(ink: ink, accent: accent, effectiveVeil: effectiveVeil)
                    }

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
                                Image(systemName: "sparkles").font(.system(size: 10)).foregroundColor(accent.opacity(0.8))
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
                .frame(maxWidth: 660)
                .frame(maxWidth: .infinity)
            }
        }
        .background(LinearGradient(colors: [bg, bg2], startPoint: .top, endPoint: .bottom))
        .onAppear { LoreenFontRegistry.registerIfNeeded() }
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
        .sheet(isPresented: $showExportSheet) {
            PoesisExportPreviewSheet(entry: entry, skin: skin) { url in
                self.shareImageURL = url
                self.showShareSheet = true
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
                            if effectiveVeil {
                                Text(line)
                                    .font(fontFor(size: CGFloat(entry.style.fontSize.bodyPointSize), veiled: true))
                                    .foregroundColor(ink.opacity(0.95))
                                    .multilineTextAlignment(entry.style.align.textAlignment)
                                    .textSelection(.enabled)
                            } else {
                                Text(PoesisFormattingEngine.inlineAttributed(line))
                                    .font(entry.style.swiftUIFont(isVeiled: false))
                                    .foregroundColor(ink.opacity(0.95))
                                    .multilineTextAlignment(entry.style.align.textAlignment)
                                    .textSelection(.enabled)
                            }
                        }
                    }
                    if entry.style.stanzaDivider && idx < stanzas.count - 1 {
                        Text("✦").font(.system(size: 11)).foregroundColor(accent.opacity(0.65)).padding(.vertical, 2)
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
                            if effectiveVeil {
                                Text(String(para.dropFirst(2)))
                                    .font(fontFor(size: CGFloat(entry.style.fontSize.bodyPointSize), veiled: true))
                                    .foregroundColor(ink.opacity(0.86))
                                    .lineSpacing(CGFloat(entry.style.fontSize.lineSpacing))
                                    .textSelection(.enabled)
                            } else {
                                Text(PoesisFormattingEngine.inlineAttributed(String(para.dropFirst(2))))
                                    .font(entry.style.swiftUIFont(isVeiled: false).italic())
                                    .foregroundColor(ink.opacity(0.86))
                                    .lineSpacing(CGFloat(entry.style.fontSize.lineSpacing))
                                    .textSelection(.enabled)
                            }
                        }
                    } else if idx == 0 && entry.style.dropCap && !effectiveVeil, let firstChar = para.first {
                        HStack(alignment: .top, spacing: 6) {
                            Text(String(firstChar))
                                .font(.system(size: 46, weight: .bold, design: .serif))
                                .foregroundColor(accent)
                                .padding(.top, -6)
                            Text(PoesisFormattingEngine.inlineAttributed(String(para.dropFirst())))
                                .font(entry.style.swiftUIFont(isVeiled: false))
                                .foregroundColor(ink.opacity(0.95))
                                .lineSpacing(CGFloat(entry.style.fontSize.lineSpacing))
                                .multilineTextAlignment(entry.style.align.textAlignment)
                                .textSelection(.enabled)
                        }
                    } else if effectiveVeil {
                        Text(para)
                            .font(fontFor(size: CGFloat(entry.style.fontSize.bodyPointSize), veiled: true))
                            .foregroundColor(ink.opacity(0.95))
                            .lineSpacing(CGFloat(entry.style.fontSize.lineSpacing))
                            .multilineTextAlignment(entry.style.align.textAlignment)
                            .textSelection(.enabled)
                    } else {
                        Text(PoesisFormattingEngine.inlineAttributed(para))
                            .font(entry.style.swiftUIFont(isVeiled: false))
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

    private func showToast(_ msg: String) {
        withAnimation { toastMessage = msg }
        DispatchQueue.main.asyncAfter(deadline: .now() + 2.0) {
            withAnimation { toastMessage = nil }
        }
    }
}
