import SwiftUI
import DailyCore
import AppKit

public struct PoesisFolioReaderView: View {
    public let entry: PoesisEntry
    public let isPeeking: Bool
    public let isZenMode: Bool
    public let onToggleZen: () -> Void
    public let onEdit: () -> Void
    public let onToggleFavorite: () -> Void
    public let onToggleVeil: () -> Void
    public let onDelete: () -> Void

    @ObservedObject private var settingsService = SettingsService.shared
    @State private var toastMessage: String? = nil

    public init(
        entry: PoesisEntry,
        isPeeking: Bool = false,
        isZenMode: Bool = false,
        onToggleZen: @escaping () -> Void = {},
        onEdit: @escaping () -> Void,
        onToggleFavorite: @escaping () -> Void,
        onToggleVeil: @escaping () -> Void,
        onDelete: @escaping () -> Void
    ) {
        self.entry = entry
        self.isPeeking = isPeeking
        self.isZenMode = isZenMode
        self.onToggleZen = onToggleZen
        self.onEdit = onEdit
        self.onToggleFavorite = onToggleFavorite
        self.onToggleVeil = onToggleVeil
        self.onDelete = onDelete
    }

    private var effectiveVeil: Bool {
        (settingsService.settings.isLoreenVeilActiveForPoesis || entry.isVeiled) && !isPeeking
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
            HStack(spacing: 10) {
                VStack(alignment: .leading, spacing: 1) {
                    Text(isLcars ? "PERSONAL LOG // \(entry.entryKind.lcarsLabel)" : entry.entryKind.displayName)
                        .font(isLcars ? .lcars(size: 12, weight: .bold) : .system(size: 11.5, weight: .semibold, design: .rounded))
                        .foregroundColor(accent)
                    Text(isLcars ? PoesisStardate.displayString(from: entry.writtenAt) : entry.writtenAt.formatted(.dateTime.day().month(.wide).year()))
                        .font(isLcars ? .lcarsNumeric(size: 10.5, weight: .medium) : .system(size: 11))
                        .foregroundColor(muted)
                }

                Spacer()

                Button(action: onToggleZen) {
                    Image(systemName: isZenMode ? "arrow.down.right.and.arrow.up.left" : "arrow.up.left.and.arrow.down.right")
                        .font(.system(size: 12, weight: .semibold))
                        .foregroundColor(muted)
                        .frame(width: 28, height: 28)
                        .background(ink.opacity(0.08), in: Circle())
                }
                .buttonStyle(.plain)
                .help(isZenMode ? "Show list" : "Zen Focus Mode")

                Button(action: onToggleFavorite) {
                    Image(systemName: entry.isFavorite ? "heart.fill" : "heart")
                        .font(.system(size: 13))
                        .foregroundColor(entry.isFavorite ? .pink : muted)
                        .frame(width: 28, height: 28)
                        .background(ink.opacity(0.08), in: Circle())
                }
                .buttonStyle(.plain)

                Button(action: onToggleVeil) {
                    Image(systemName: entry.isVeiled ? "eye.slash.fill" : "eye")
                        .font(.system(size: 13))
                        .foregroundColor(entry.isVeiled ? accent : muted)
                        .frame(width: 28, height: 28)
                        .background(ink.opacity(0.08), in: Circle())
                }
                .buttonStyle(.plain)

                Menu {
                    Button {
                        if PoesisPoemCardRenderer.saveWithPanel(entry: entry, skin: skin) {
                            showToast("Saved Poem Card PNG")
                        }
                    } label: {
                        Label("Export Poem Card (PNG)…", systemImage: "photo.badge.arrow.down")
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
                        .font(.system(size: 14))
                        .foregroundColor(muted)
                        .frame(width: 28, height: 28)
                        .background(ink.opacity(0.08), in: Circle())
                }
                .menuStyle(.borderlessButton)
                .fixedSize()

                Button {
                    if isLcars { LCARSSoundEngine.shared.play(.tap) }
                    onEdit()
                } label: {
                    Text(isLcars ? "EDIT" : "Edit")
                        .font(isLcars ? .lcars(size: 12, weight: .bold) : .system(size: 12.5, weight: .bold))
                        .foregroundColor(isLcars ? p.textOnPill : (paper.isLightPaper ? .white : .black))
                        .padding(.horizontal, 12)
                        .padding(.vertical, 5)
                        .background(accent, in: Capsule())
                }
                .buttonStyle(.plain)
            }
            .padding(.horizontal, 22)
            .padding(.vertical, 12)

            if isLcars {
                Rectangle().fill(accent.opacity(0.45)).frame(height: 2).padding(.horizontal, 22)
            }

            ScrollView(showsIndicators: false) {
                VStack(alignment: entry.style.align.horizontalAlignment, spacing: 20) {
                    VStack(alignment: entry.style.align.horizontalAlignment, spacing: 8) {
                        LoreenVeilText(
                            entry.displayTitle,
                            isVeiled: effectiveVeil,
                            size: 32,
                            weight: .bold,
                            design: entry.style.font == .mono ? .monospaced : .serif
                        )
                        .foregroundColor(ink)
                        .multilineTextAlignment(entry.style.align.textAlignment)

                        if !entry.subtitle.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty {
                            Text(entry.subtitle)
                                .font(entry.style.swiftUIFont(sizeOverride: 15, isVeiled: effectiveVeil).italic())
                                .foregroundColor(muted)
                                .multilineTextAlignment(entry.style.align.textAlignment)
                        }
                    }
                    .frame(maxWidth: .infinity, alignment: entry.style.align.frameAlignment)

                    Rectangle()
                        .fill(accent.opacity(0.42))
                        .frame(width: 60, height: 1.5)
                        .frame(maxWidth: .infinity, alignment: entry.style.align.frameAlignment)

                    if entry.entryKind == .poem {
                        let stanzas = PoesisFormattingEngine.splitStanzas(entry.body)
                        VStack(alignment: entry.style.align.horizontalAlignment, spacing: 22) {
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
                                    Text("✦").font(.system(size: 11)).foregroundColor(accent.opacity(0.65))
                                }
                            }
                        }
                        .frame(maxWidth: .infinity, alignment: entry.style.align.frameAlignment)
                    } else {
                        let paragraphs = entry.body
                            .replacingOccurrences(of: "\r\n", with: "\n")
                            .components(separatedBy: "\n\n")
                            .map { $0.trimmingCharacters(in: .whitespacesAndNewlines) }
                            .filter { !$0.isEmpty }
                        VStack(alignment: entry.style.align.horizontalAlignment, spacing: 16) {
                            ForEach(Array(paragraphs.enumerated()), id: \.offset) { idx, para in
                                if idx == 0 && entry.style.dropCap && !effectiveVeil, let firstChar = para.first {
                                    HStack(alignment: .top, spacing: 6) {
                                        Text(String(firstChar))
                                            .font(.system(size: 48, weight: .bold, design: .serif))
                                            .foregroundColor(accent)
                                            .padding(.top, -6)
                                        Text(PoesisFormattingEngine.inlineAttributed(String(para.dropFirst())))
                                            .font(entry.style.swiftUIFont(isVeiled: false))
                                            .foregroundColor(ink.opacity(0.95))
                                            .lineSpacing(CGFloat(entry.style.fontSize.lineSpacing))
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
                .padding(.horizontal, 36)
                .padding(.vertical, 30)
                .frame(maxWidth: 680)
                .frame(maxWidth: .infinity)
            }
        }
        .background(LinearGradient(colors: [bg, bg2], startPoint: .top, endPoint: .bottom))
        .overlay(alignment: .bottom) {
            if let toastMessage {
                Text(toastMessage)
                    .font(.system(size: 12, weight: .semibold))
                    .foregroundColor(.white)
                    .padding(.horizontal, 14)
                    .padding(.vertical, 8)
                    .background(Color.black.opacity(0.82), in: Capsule())
                    .padding(.bottom, 18)
            }
        }
    }

    private func showToast(_ msg: String) {
        withAnimation { toastMessage = msg }
        DispatchQueue.main.asyncAfter(deadline: .now() + 2.0) {
            withAnimation { toastMessage = nil }
        }
    }
}
