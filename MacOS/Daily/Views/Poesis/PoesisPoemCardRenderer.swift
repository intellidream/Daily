import SwiftUI
import DailyCore
import AppKit

/// On-device styled Poem / Literary Card renderer for macOS (0 bytes server egress).
public struct PoesisPoemCardView: View {
    public let entry: PoesisEntry
    public let isLcars: Bool
    public let palette: LCARSPalette
    public let showStardate: Bool

    public init(
        entry: PoesisEntry,
        isLcars: Bool = false,
        palette: LCARSPalette = .classic,
        showStardate: Bool = false
    ) {
        self.entry = entry
        self.isLcars = isLcars
        self.palette = palette
        self.showStardate = showStardate
    }

    public var body: some View {
        let paper = entry.style.paper
        let bgPrimary = isLcars ? Color.black : Color(hex: paper.backgroundHex)
        let bgSecondary = isLcars ? palette.surfaceElevated : Color(hex: paper.secondaryBackgroundHex)
        let ink = isLcars ? Color.white : Color(hex: paper.inkHex)
        let muted = isLcars ? palette.textMuted : Color(hex: paper.mutedInkHex)
        let accent = isLcars ? palette.primary : Color(hex: paper.accentHex)

        VStack(alignment: entry.style.align.horizontalAlignment, spacing: 18) {
            HStack {
                HStack(spacing: 6) {
                    Image(systemName: entry.entryKind.iconName)
                        .font(.system(size: 11, weight: .semibold))
                    Text(isLcars ? "PERSONAL LOG // \(entry.entryKind.lcarsLabel)" : "Poesis · \(entry.entryKind.displayName)")
                        .font(isLcars ? .lcars(size: 11.5, weight: .bold) : .system(size: 10.5, weight: .semibold, design: .serif))
                }
                .foregroundColor(accent)
                Spacer()
                if showStardate || isLcars {
                    Text(PoesisStardate.displayString(from: entry.writtenAt))
                        .font(.lcarsNumeric(size: 10.5, weight: .bold))
                        .foregroundColor(muted)
                } else {
                    Text(entry.writtenAt.formatted(.dateTime.day().month(.abbreviated).year()))
                        .font(.system(size: 10.5, weight: .medium, design: .serif))
                        .foregroundColor(muted)
                }
            }

            Rectangle()
                .fill(accent.opacity(isLcars ? 0.65 : 0.28))
                .frame(width: isLcars ? nil : 48, height: isLcars ? 2 : 1)
                .frame(maxWidth: .infinity, alignment: entry.style.align.frameAlignment)

            VStack(alignment: entry.style.align.horizontalAlignment, spacing: 6) {
                Text(entry.displayTitle)
                    .font(.system(size: 26, weight: .bold, design: entry.style.font == .mono ? .monospaced : .serif))
                    .foregroundColor(ink)
                    .multilineTextAlignment(entry.style.align.textAlignment)

                if !entry.subtitle.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty {
                    Text(entry.subtitle)
                        .font(.system(size: 13.5, design: .serif).italic())
                        .foregroundColor(muted)
                        .multilineTextAlignment(entry.style.align.textAlignment)
                }
            }
            .frame(maxWidth: .infinity, alignment: entry.style.align.frameAlignment)

            if entry.entryKind == .poem {
                let stanzas = PoesisFormattingEngine.splitStanzas(entry.body)
                VStack(alignment: entry.style.align.horizontalAlignment, spacing: 14) {
                    ForEach(Array(stanzas.enumerated()), id: \.offset) { idx, lines in
                        VStack(alignment: entry.style.align.horizontalAlignment, spacing: 5) {
                            ForEach(Array(lines.enumerated()), id: \.offset) { _, line in
                                Text(PoesisFormattingEngine.inlineAttributed(line))
                                    .font(entry.style.swiftUIFont(sizeOverride: 17))
                                    .foregroundColor(ink.opacity(0.95))
                                    .multilineTextAlignment(entry.style.align.textAlignment)
                            }
                        }
                        if entry.style.stanzaDivider && idx < stanzas.count - 1 {
                            Text("✦")
                                .font(.system(size: 10))
                                .foregroundColor(accent.opacity(0.6))
                        }
                    }
                }
                .frame(maxWidth: .infinity, alignment: entry.style.align.frameAlignment)
            } else {
                Text(PoesisFormattingEngine.inlineAttributed(String(entry.body.prefix(900))))
                    .font(entry.style.swiftUIFont(sizeOverride: 15.5))
                    .foregroundColor(ink.opacity(0.95))
                    .lineSpacing(6)
                    .multilineTextAlignment(entry.style.align.textAlignment)
                    .frame(maxWidth: .infinity, alignment: entry.style.align.frameAlignment)
            }

            if let ctx = entry.contextMeta, !ctx.summaryParts.isEmpty {
                Text(ctx.summaryParts.joined(separator: " · "))
                    .font(.system(size: 10, weight: .medium, design: .serif))
                    .foregroundColor(muted.opacity(0.85))
                    .frame(maxWidth: .infinity, alignment: entry.style.align.frameAlignment)
            }
        }
        .padding(32)
        .frame(width: 440)
        .background(LinearGradient(colors: [bgPrimary, bgSecondary], startPoint: .topLeading, endPoint: .bottomTrailing))
        .overlay(
            RoundedRectangle(cornerRadius: isLcars ? 14 : 22, style: .continuous)
                .strokeBorder(accent.opacity(isLcars ? 0.65 : 0.25), lineWidth: isLcars ? 2 : 1)
                .padding(10)
        )
        .clipShape(RoundedRectangle(cornerRadius: isLcars ? 16 : 24, style: .continuous))
    }
}

@MainActor
public enum PoesisPoemCardRenderer {
    public static func renderPNG(entry: PoesisEntry, skin: AppUISkin) -> Data? {
        let view = PoesisPoemCardView(
            entry: entry,
            isLcars: skin.isLcars,
            palette: LCARSPalette.forSkin(skin),
            showStardate: skin.isLcars
        )
        let renderer = ImageRenderer(content: view)
        renderer.scale = 3.0
        guard let nsImage = renderer.nsImage,
              let tiff = nsImage.tiffRepresentation,
              let bitmap = NSBitmapImageRep(data: tiff) else {
            return nil
        }
        return bitmap.representation(using: .png, properties: [:])
    }

    public static func saveWithPanel(entry: PoesisEntry, skin: AppUISkin) -> Bool {
        guard let png = renderPNG(entry: entry, skin: skin) else { return false }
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
