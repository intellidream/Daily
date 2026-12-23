import SwiftUI
import DailyCore
import AppKit

public enum PoesisExportAspect: String, CaseIterable, Identifiable {
    case autoFit = "Auto"
    case portrait = "4:5"
    case square = "1:1"

    public var id: String { rawValue }
}

/// Styled on-device Poem / Literary Card view for macOS (0 bytes server egress).
/// Respects the chosen Paper Theme by default and frames snugly around the poem's longest line.
public struct PoesisPoemCardView: View {
    public let entry: PoesisEntry
    public let useLcarsStyle: Bool
    public let palette: LCARSPalette
    public let paperOverride: PoesisPaperTheme?
    public let alignOverride: PoesisAlignment?
    public let aspect: PoesisExportAspect
    public let showStardate: Bool
    public let showContextStamp: Bool

    public init(
        entry: PoesisEntry,
        useLcarsStyle: Bool = false,
        palette: LCARSPalette = .classic,
        paperOverride: PoesisPaperTheme? = nil,
        alignOverride: PoesisAlignment? = nil,
        aspect: PoesisExportAspect = .autoFit,
        showStardate: Bool = false,
        showContextStamp: Bool = true
    ) {
        self.entry = entry
        self.useLcarsStyle = useLcarsStyle
        self.palette = palette
        self.paperOverride = paperOverride
        self.alignOverride = alignOverride
        self.aspect = aspect
        self.showStardate = showStardate
        self.showContextStamp = showContextStamp
    }

    private var computedCardWidth: CGFloat {
        switch aspect {
        case .portrait: return 356
        case .square: return 372
        case .autoFit:
            let lines = (entry.body + "\n" + entry.subtitle)
                .components(separatedBy: .newlines)
                .map { $0.trimmingCharacters(in: .whitespaces).count }
            let maxBodyChars = lines.max() ?? 0
            let titleChars = entry.displayTitle.count
            let effectiveChars = max(maxBodyChars, Int(Double(titleChars) * 1.15))
            if effectiveChars <= 20 { return 296 }
            if effectiveChars <= 30 { return 326 }
            if effectiveChars <= 42 { return 358 }
            return 388
        }
    }

    private var computedMinHeight: CGFloat? {
        switch aspect {
        case .autoFit: return nil
        case .portrait: return 445
        case .square: return 372
        }
    }

    private func coloredAttributed(_ raw: String, color: Color) -> AttributedString {
        var attr = PoesisFormattingEngine.inlineAttributed(raw)
        attr.foregroundColor = color
        return attr
    }

    public var body: some View {
        let paper = paperOverride ?? entry.style.paper
        let align = alignOverride ?? entry.style.align
        let isDarkCard = useLcarsStyle || !paper.isLightPaper
        let bgPrimary = useLcarsStyle ? Color.black : Color(hex: paper.backgroundHex)
        let bgSecondary = useLcarsStyle ? palette.surfaceElevated : Color(hex: paper.secondaryBackgroundHex)
        let ink = useLcarsStyle ? Color.white : Color(hex: paper.inkHex)
        let muted = useLcarsStyle ? palette.textMuted : Color(hex: paper.mutedInkHex)
        let accent = useLcarsStyle ? palette.primary : Color(hex: paper.accentHex)

        VStack(alignment: align.horizontalAlignment, spacing: 16) {
            HStack(spacing: 6) {
                HStack(spacing: 5) {
                    Image(systemName: entry.entryKind.iconName)
                        .font(.system(size: 10.5, weight: .semibold))
                    Text(useLcarsStyle ? "PERSONAL LOG // \(entry.entryKind.lcarsLabel)" : "Poesis · \(entry.entryKind.displayName)")
                        .font(useLcarsStyle ? .lcars(size: 11, weight: .bold) : .system(size: 10.5, weight: .semibold, design: .serif))
                }
                .foregroundColor(accent)
                Spacer(minLength: 8)
                if showStardate || useLcarsStyle {
                    Text(PoesisStardate.displayString(from: entry.writtenAt))
                        .font(.system(size: 10, weight: .bold, design: .monospaced))
                        .foregroundColor(muted)
                } else {
                    Text(entry.writtenAt.formatted(.dateTime.day().month(.abbreviated).year()))
                        .font(.system(size: 10, weight: .medium, design: .serif))
                        .foregroundColor(muted)
                }
            }

            Rectangle()
                .fill(accent.opacity(useLcarsStyle ? 0.7 : 0.35))
                .frame(width: useLcarsStyle ? nil : 46, height: useLcarsStyle ? 2 : 1)
                .frame(maxWidth: .infinity, alignment: align.frameAlignment)

            VStack(alignment: align.horizontalAlignment, spacing: 6) {
                Text(entry.displayTitle)
                    .font(.system(size: 25, weight: .bold, design: entry.style.font == .mono ? .monospaced : .serif))
                    .foregroundColor(ink)
                    .multilineTextAlignment(align.textAlignment)

                if !entry.subtitle.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty {
                    Text(entry.subtitle)
                        .font(.system(size: 13, design: .serif).italic())
                        .foregroundColor(muted)
                        .lineSpacing(3.5)
                        .multilineTextAlignment(align.textAlignment)
                }
            }
            .frame(maxWidth: .infinity, alignment: align.frameAlignment)

            if entry.entryKind == .poem {
                let stanzas = PoesisFormattingEngine.splitStanzas(entry.body)
                VStack(alignment: align.horizontalAlignment, spacing: 14) {
                    ForEach(Array(stanzas.enumerated()), id: \.offset) { idx, lines in
                        VStack(alignment: align.horizontalAlignment, spacing: 5.5) {
                            ForEach(Array(lines.enumerated()), id: \.offset) { _, line in
                                Text(coloredAttributed(line, color: ink))
                                    .font(entry.style.swiftUIFont(sizeOverride: 16.5))
                                    .foregroundStyle(ink)
                                    .multilineTextAlignment(align.textAlignment)
                                    .fixedSize(horizontal: false, vertical: true)
                            }
                        }
                        if entry.style.stanzaDivider && idx < stanzas.count - 1 {
                            Text("✦")
                                .font(.system(size: 10))
                                .foregroundColor(accent.opacity(0.65))
                        }
                    }
                }
                .frame(maxWidth: .infinity, alignment: align.frameAlignment)
            } else {
                Text(coloredAttributed(String(entry.body.prefix(1200)), color: ink))
                    .font(entry.style.swiftUIFont(sizeOverride: 15))
                    .foregroundStyle(ink)
                    .lineSpacing(5.5)
                    .multilineTextAlignment(align.textAlignment)
                    .fixedSize(horizontal: false, vertical: true)
                    .frame(maxWidth: .infinity, alignment: align.frameAlignment)
            }

            if showContextStamp, let ctx = entry.contextMeta, !ctx.summaryParts.isEmpty {
                Rectangle()
                    .fill(ink.opacity(0.12))
                    .frame(height: 1)
                Text(ctx.summaryParts.joined(separator: " · "))
                    .font(.system(size: 9.5, weight: .medium, design: .serif))
                    .foregroundColor(muted)
                    .frame(maxWidth: .infinity, alignment: align.frameAlignment)
            }
        }
        .padding(.horizontal, 26)
        .padding(.vertical, 28)
        .frame(width: computedCardWidth, alignment: .center)
        .frame(minHeight: computedMinHeight)
        .background {
            ZStack {
                bgPrimary
                LinearGradient(colors: [bgPrimary, bgSecondary], startPoint: .topLeading, endPoint: .bottomTrailing)
            }
        }
        .overlay(
            RoundedRectangle(cornerRadius: useLcarsStyle ? 12 : 18, style: .continuous)
                .strokeBorder(accent.opacity(useLcarsStyle ? 0.72 : 0.28), lineWidth: useLcarsStyle ? 2 : 1)
                .padding(8)
        )
        .clipShape(RoundedRectangle(cornerRadius: useLcarsStyle ? 14 : 20, style: .continuous))
        .environment(\.colorScheme, isDarkCard ? .dark : .light)
    }
}

public struct PoesisExportPreviewSheet: View {
    public let entry: PoesisEntry
    public let skin: AppUISkin
    public let onSaved: (Bool) -> Void

    @Environment(\.dismiss) private var dismiss
    @State private var selectedPaper: PoesisPaperTheme
    @State private var selectedAlign: PoesisAlignment
    @State private var selectedAspect: PoesisExportAspect = .autoFit
    @State private var useLcarsStyle: Bool = false
    @State private var showStardate: Bool
    @State private var showContextStamp: Bool = true

    public init(entry: PoesisEntry, skin: AppUISkin, onSaved: @escaping (Bool) -> Void) {
        self.entry = entry
        self.skin = skin
        self.onSaved = onSaved
        self._selectedPaper = State(initialValue: entry.style.paper)
        self._selectedAlign = State(initialValue: entry.style.align)
        self._showStardate = State(initialValue: skin.isLcars)
    }

    public var body: some View {
        let palette = LCARSPalette.forSkin(skin)
        VStack(spacing: 0) {
            HStack {
                Text("Export Poem Card")
                    .font(.system(size: 16, weight: .bold, design: .rounded))
                    .foregroundColor(.white)
                Spacer()
                Button("Cancel") { dismiss() }
                    .buttonStyle(.bordered)
                Button("Save PNG…") {
                    let ok = PoesisPoemCardRenderer.saveWithPanel(
                        entry: entry,
                        useLcarsStyle: useLcarsStyle,
                        palette: palette,
                        paperOverride: selectedPaper,
                        alignOverride: selectedAlign,
                        aspect: selectedAspect,
                        showStardate: showStardate,
                        showContextStamp: showContextStamp
                    )
                    onSaved(ok)
                    if ok { dismiss() }
                }
                .buttonStyle(.borderedProminent)
                .tint(useLcarsStyle ? palette.primary : Color(hex: selectedPaper.accentHex))
            }
            .padding(14)
            .background(Color.black.opacity(0.45))

            ScrollView([.vertical, .horizontal], showsIndicators: true) {
                PoesisPoemCardView(
                    entry: entry,
                    useLcarsStyle: useLcarsStyle,
                    palette: palette,
                    paperOverride: selectedPaper,
                    alignOverride: selectedAlign,
                    aspect: selectedAspect,
                    showStardate: showStardate,
                    showContextStamp: showContextStamp
                )
                .shadow(color: .black.opacity(0.45), radius: 22, y: 10)
                .padding(28)
                .frame(maxWidth: .infinity)
            }
            .background(Color(hex: "#11151E"))

            VStack(spacing: 10) {
                HStack(spacing: 10) {
                    Button { useLcarsStyle = false } label: {
                        Text("Paper")
                            .font(.system(size: 11, weight: .bold))
                            .foregroundColor(!useLcarsStyle ? .black : .white.opacity(0.8))
                            .padding(.horizontal, 10).padding(.vertical, 4)
                            .background(!useLcarsStyle ? Color.white : Color.white.opacity(0.1), in: Capsule())
                    }
                    .buttonStyle(.plain)

                    Button { useLcarsStyle = true } label: {
                        Text("LCARS PADD")
                            .font(.system(size: 11, weight: .bold))
                            .foregroundColor(useLcarsStyle ? palette.textOnPill : .white.opacity(0.8))
                            .padding(.horizontal, 10).padding(.vertical, 4)
                            .background(useLcarsStyle ? palette.primary : Color.white.opacity(0.1), in: Capsule())
                    }
                    .buttonStyle(.plain)

                    Divider().frame(height: 16)

                    // Aspect selector: Auto / 4:5 / 1:1
                    HStack(spacing: 3) {
                        ForEach(PoesisExportAspect.allCases) { asp in
                            Button { selectedAspect = asp } label: {
                                Text(asp.rawValue)
                                    .font(.system(size: 10.5, weight: .bold))
                                    .foregroundColor(selectedAspect == asp ? .black : .white.opacity(0.8))
                                    .padding(.horizontal, 8).padding(.vertical, 4)
                                    .background(selectedAspect == asp ? Color.white : Color.white.opacity(0.08), in: RoundedRectangle(cornerRadius: 6))
                            }
                            .buttonStyle(.plain)
                        }
                    }

                    Spacer()

                    HStack(spacing: 4) {
                        ForEach(PoesisAlignment.allCases) { align in
                            let icon = align == .leading ? "text.alignleft" : (align == .center ? "text.aligncenter" : "text.alignright")
                            Button { selectedAlign = align } label: {
                                Image(systemName: icon)
                                    .font(.system(size: 11.5, weight: .semibold))
                                    .foregroundColor(selectedAlign == align ? .black : .white.opacity(0.75))
                                    .frame(width: 26, height: 24)
                                    .background(selectedAlign == align ? Color.white : Color.white.opacity(0.08), in: RoundedRectangle(cornerRadius: 6))
                            }
                            .buttonStyle(.plain)
                        }
                    }
                }

                HStack(spacing: 12) {
                    if !useLcarsStyle {
                        ForEach(PoesisPaperTheme.allCases) { paper in
                            Button { selectedPaper = paper } label: {
                                Circle()
                                    .fill(Color(hex: paper.backgroundHex))
                                    .frame(width: 19, height: 19)
                                    .overlay(
                                        Circle().strokeBorder(selectedPaper == paper ? Color.white : Color.white.opacity(0.28), lineWidth: selectedPaper == paper ? 2 : 1)
                                    )
                            }
                            .buttonStyle(.plain)
                            .help(paper.displayName)
                        }
                    }
                    Toggle("Stardate", isOn: $showStardate).toggleStyle(.checkbox).font(.system(size: 11.5)).foregroundColor(.white.opacity(0.85))
                    Toggle("Context stamp", isOn: $showContextStamp).toggleStyle(.checkbox).font(.system(size: 11.5)).foregroundColor(.white.opacity(0.85))
                    Spacer()
                }
            }
            .padding(14)
            .background(Color.black.opacity(0.55))
        }
        .frame(minWidth: 520, minHeight: 540)
        .background(Color(hex: "#0A0E16"))
    }
}

@MainActor
public enum PoesisPoemCardRenderer {
    public static func renderPNG(
        entry: PoesisEntry,
        useLcarsStyle: Bool = false,
        palette: LCARSPalette = .classic,
        paperOverride: PoesisPaperTheme? = nil,
        alignOverride: PoesisAlignment? = nil,
        aspect: PoesisExportAspect = .autoFit,
        showStardate: Bool = false,
        showContextStamp: Bool = true
    ) -> Data? {
        let view = PoesisPoemCardView(
            entry: entry,
            useLcarsStyle: useLcarsStyle,
            palette: palette,
            paperOverride: paperOverride,
            alignOverride: alignOverride,
            aspect: aspect,
            showStardate: showStardate,
            showContextStamp: showContextStamp
        )
        let renderer = ImageRenderer(content: view)
        renderer.scale = 3.0
        renderer.isOpaque = true
        guard let cgImage = renderer.cgImage else { return nil }
        let bitmap = NSBitmapImageRep(cgImage: cgImage)
        return bitmap.representation(using: .png, properties: [:])
    }

    public static func saveWithPanel(
        entry: PoesisEntry,
        useLcarsStyle: Bool = false,
        palette: LCARSPalette = .classic,
        paperOverride: PoesisPaperTheme? = nil,
        alignOverride: PoesisAlignment? = nil,
        aspect: PoesisExportAspect = .autoFit,
        showStardate: Bool = false,
        showContextStamp: Bool = true
    ) -> Bool {
        guard let png = renderPNG(
            entry: entry,
            useLcarsStyle: useLcarsStyle,
            palette: palette,
            paperOverride: paperOverride,
            alignOverride: alignOverride,
            aspect: aspect,
            showStardate: showStardate,
            showContextStamp: showContextStamp
        ) else { return false }
        let panel = NSSavePanel()
        let safeTitle = entry.displayTitle.replacingOccurrences(of: "/", with: "-").prefix(40)
        panel.nameFieldStringValue = "Poesis_\(safeTitle).png"
        panel.allowedContentTypes = [.png]
        if panel.runModal() == .OK, let url = panel.url {
            do {
                try png.write(to: url)
                return true
            } catch {
                return false
            }
        }
        return false
    }
}
