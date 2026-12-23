import SwiftUI
import DailyCore
#if canImport(UIKit)
import UIKit
#endif

public enum PoesisExportAspect: String, CaseIterable, Identifiable {
    case autoFit = "Auto"
    case portrait = "4:5"
    case square = "1:1"

    public var id: String { rawValue }
}

/// Styled on-device Poem / Literary Card view (0 bytes server egress).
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
        case .portrait: return 344
        case .square: return 360
        case .autoFit:
            let lines = (entry.body + "\n" + entry.subtitle)
                .components(separatedBy: .newlines)
                .map { $0.trimmingCharacters(in: .whitespaces).count }
            let maxBodyChars = lines.max() ?? 0
            let titleChars = entry.displayTitle.count
            let effectiveChars = max(maxBodyChars, Int(Double(titleChars) * 1.15))
            if effectiveChars <= 20 { return 284 }
            if effectiveChars <= 30 { return 314 }
            if effectiveChars <= 42 { return 346 }
            return 372
        }
    }

    private var computedMinHeight: CGFloat? {
        switch aspect {
        case .autoFit: return nil
        case .portrait: return 430
        case .square: return 360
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
            HStack {
                HStack(spacing: 5) {
                    Image(systemName: entry.entryKind.iconName)
                        .font(.system(size: 10.5, weight: .semibold))
                    Text(useLcarsStyle ? "PERSONAL LOG // \(entry.entryKind.lcarsLabel)" : "Poesis · \(entry.entryKind.displayName)")
                        .font(useLcarsStyle ? .lcars(size: 11, weight: .bold) : .system(size: 10.5, weight: .semibold, design: .serif))
                        .tracking(useLcarsStyle ? 1.1 : 0.5)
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
                    .font(.system(size: 24, weight: .bold, design: entry.style.font == .mono ? .monospaced : .serif))
                    .foregroundColor(ink)
                    .multilineTextAlignment(align.textAlignment)

                if !entry.subtitle.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty {
                    Text(entry.subtitle)
                        .font(.system(size: 13, weight: .regular, design: .serif).italic())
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
                Rectangle().fill(ink.opacity(0.12)).frame(height: 1)
                Text(ctx.summaryParts.joined(separator: " · "))
                    .font(.system(size: 9.5, weight: .medium, design: .serif))
                    .foregroundColor(muted)
                    .frame(maxWidth: .infinity, alignment: align.frameAlignment)
            }
        }
        .padding(.horizontal, 24)
        .padding(.vertical, 26)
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
    public let onShareURL: (URL) -> Void

    @Environment(\.dismiss) private var dismiss
    @State private var selectedPaper: PoesisPaperTheme
    @State private var selectedAlign: PoesisAlignment
    @State private var selectedAspect: PoesisExportAspect = .autoFit
    @State private var useLcarsStyle: Bool = false
    @State private var showStardate: Bool
    @State private var showContextStamp: Bool = true

    public init(entry: PoesisEntry, skin: AppUISkin, onShareURL: @escaping (URL) -> Void) {
        self.entry = entry
        self.skin = skin
        self.onShareURL = onShareURL
        self._selectedPaper = State(initialValue: entry.style.paper)
        self._selectedAlign = State(initialValue: entry.style.align)
        self._showStardate = State(initialValue: skin.isLcars)
    }

    public var body: some View {
        let palette = LCARSPalette.forSkin(skin)
        NavigationStack {
            VStack(spacing: 0) {
                ScrollView([.vertical, .horizontal], showsIndicators: false) {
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
                    .shadow(color: .black.opacity(0.4), radius: 18, y: 8)
                    .padding(22)
                    .frame(maxWidth: .infinity)
                }
                .background(Color(hex: "#11151E"))

                VStack(spacing: 12) {
                    HStack(spacing: 8) {
                        Button { useLcarsStyle = false } label: {
                            Text("Paper")
                                .font(.system(size: 11.5, weight: .bold))
                                .foregroundColor(!useLcarsStyle ? .black : .white.opacity(0.8))
                                .padding(.horizontal, 11).padding(.vertical, 6)
                                .background(!useLcarsStyle ? Color.white : Color.white.opacity(0.1), in: Capsule())
                        }
                        .buttonStyle(.plain)

                        Button { useLcarsStyle = true } label: {
                            Text("LCARS")
                                .font(.system(size: 11.5, weight: .bold))
                                .foregroundColor(useLcarsStyle ? palette.textOnPill : .white.opacity(0.8))
                                .padding(.horizontal, 11).padding(.vertical, 6)
                                .background(useLcarsStyle ? palette.primary : Color.white.opacity(0.1), in: Capsule())
                        }
                        .buttonStyle(.plain)

                        HStack(spacing: 3) {
                            ForEach(PoesisExportAspect.allCases) { asp in
                                Button { selectedAspect = asp } label: {
                                    Text(asp.rawValue)
                                        .font(.system(size: 10.5, weight: .bold))
                                        .foregroundColor(selectedAspect == asp ? .black : .white.opacity(0.8))
                                        .padding(.horizontal, 8).padding(.vertical, 5)
                                        .background(selectedAspect == asp ? Color.white : Color.white.opacity(0.08), in: RoundedRectangle(cornerRadius: 6))
                                }
                                .buttonStyle(.plain)
                            }
                        }

                        Spacer()

                        HStack(spacing: 3) {
                            ForEach(PoesisAlignment.allCases) { align in
                                let icon = align == .leading ? "text.alignleft" : (align == .center ? "text.aligncenter" : "text.alignright")
                                Button { selectedAlign = align } label: {
                                    Image(systemName: icon)
                                        .font(.system(size: 11.5, weight: .semibold))
                                        .foregroundColor(selectedAlign == align ? .black : .white.opacity(0.8))
                                        .frame(width: 28, height: 26)
                                        .background(selectedAlign == align ? Color.white : Color.white.opacity(0.08), in: RoundedRectangle(cornerRadius: 6))
                                }
                                .buttonStyle(.plain)
                            }
                        }
                    }

                    if !useLcarsStyle {
                        ScrollView(.horizontal, showsIndicators: false) {
                            HStack(spacing: 8) {
                                ForEach(PoesisPaperTheme.allCases) { paper in
                                    Button { selectedPaper = paper } label: {
                                        HStack(spacing: 5) {
                                            Circle().fill(Color(hex: paper.backgroundHex)).frame(width: 14, height: 14)
                                                .overlay(Circle().strokeBorder(Color.white.opacity(0.4), lineWidth: 1))
                                            Text(paper.displayName).font(.system(size: 11, weight: .semibold))
                                        }
                                        .foregroundColor(selectedPaper == paper ? .black : .white.opacity(0.8))
                                        .padding(.horizontal, 10).padding(.vertical, 5)
                                        .background(selectedPaper == paper ? Color.white : Color.white.opacity(0.08), in: Capsule())
                                    }
                                    .buttonStyle(.plain)
                                }
                            }
                        }
                    }

                    HStack(spacing: 16) {
                        Toggle("Stardate", isOn: $showStardate).font(.system(size: 12)).foregroundColor(.white)
                        Toggle("Context stamp", isOn: $showContextStamp).font(.system(size: 12)).foregroundColor(.white)
                    }
                }
                .padding(14)
                .background(Color.black.opacity(0.85))
            }
            .navigationTitle("Export Poem Card")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .cancellationAction) {
                    Button("Cancel") { dismiss() }
                }
                ToolbarItem(placement: .confirmationAction) {
                    Button("Share PNG") {
                        if let png = PoesisPoemCardRenderer.renderPNG(
                            entry: entry,
                            useLcarsStyle: useLcarsStyle,
                            palette: palette,
                            paperOverride: selectedPaper,
                            alignOverride: selectedAlign,
                            aspect: selectedAspect,
                            showStardate: showStardate,
                            showContextStamp: showContextStamp
                        ) {
                            let safeTitle = entry.displayTitle.replacingOccurrences(of: "/", with: "-").prefix(40)
                            let url = FileManager.default.temporaryDirectory.appendingPathComponent("Poesis_\(safeTitle).png")
                            try? png.write(to: url)
                            dismiss()
                            onShareURL(url)
                        }
                    }
                    .bold()
                }
            }
        }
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
        #if canImport(UIKit)
        guard let cg = renderer.cgImage else { return nil }
        return UIImage(cgImage: cg, scale: 3.0, orientation: .up).pngData()
        #else
        return nil
        #endif
    }
}

#if canImport(UIKit)
public struct PoesisShareSheet: UIViewControllerRepresentable {
    public let items: [Any]
    public init(items: [Any]) { self.items = items }
    public func makeUIViewController(context: Context) -> UIActivityViewController {
        UIActivityViewController(activityItems: items, applicationActivities: nil)
    }
    public func updateUIViewController(_ uiViewController: UIActivityViewController, context: Context) {}
}
#endif
