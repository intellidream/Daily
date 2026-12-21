import SwiftUI
import AppKit
import ImageIO
import UniformTypeIdentifiers
import DailyCore

// MARK: - Shared CGImage Ephemeral Editing Helpers (macOS)

public enum PrismCGImageTransforms {
    public static func rotate(_ cg: CGImage, clockwise: Bool) -> CGImage? {
        let newW = cg.height
        let newH = cg.width
        let colorSpace = cg.colorSpace ?? CGColorSpaceCreateDeviceRGB()
        guard let ctx = CGContext(
            data: nil,
            width: newW,
            height: newH,
            bitsPerComponent: 8,
            bytesPerRow: 0,
            space: colorSpace,
            bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue
        ) else { return nil }
        ctx.translateBy(x: CGFloat(newW) / 2, y: CGFloat(newH) / 2)
        ctx.rotate(by: clockwise ? -.pi / 2 : .pi / 2)
        ctx.draw(cg, in: CGRect(x: -CGFloat(cg.width) / 2, y: -CGFloat(cg.height) / 2, width: CGFloat(cg.width), height: CGFloat(cg.height)))
        return ctx.makeImage()
    }

    public static func flip(_ cg: CGImage, horizontal: Bool) -> CGImage? {
        let w = cg.width
        let h = cg.height
        let colorSpace = cg.colorSpace ?? CGColorSpaceCreateDeviceRGB()
        guard let ctx = CGContext(
            data: nil,
            width: w,
            height: h,
            bitsPerComponent: 8,
            bytesPerRow: 0,
            space: colorSpace,
            bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue
        ) else { return nil }
        if horizontal {
            ctx.translateBy(x: CGFloat(w), y: 0)
            ctx.scaleBy(x: -1, y: 1)
        } else {
            ctx.translateBy(x: 0, y: CGFloat(h))
            ctx.scaleBy(x: 1, y: -1)
        }
        ctx.draw(cg, in: CGRect(x: 0, y: 0, width: w, height: h))
        return ctx.makeImage()
    }

    public static func crop(_ cg: CGImage, normalizedRect rect: CGRect) -> CGImage? {
        let pxRect = CGRect(
            x: rect.minX * CGFloat(cg.width),
            y: rect.minY * CGFloat(cg.height),
            width: max(8, rect.width * CGFloat(cg.width)),
            height: max(8, rect.height * CGFloat(cg.height))
        ).integral
        return cg.cropping(to: pxRect)
    }

    @MainActor
    public static func saveCopyWithPanel(cg: CGImage, suggestedName: String) -> String? {
        let panel = NSSavePanel()
        panel.allowedContentTypes = [.png, .jpeg]
        let cleanName = suggestedName
            .replacingOccurrences(of: "/", with: "-")
            .replacingOccurrences(of: ":", with: "-")
            .trimmingCharacters(in: .whitespacesAndNewlines)
            .prefix(48)
        let base = cleanName.isEmpty ? "prism-image" : String(cleanName)
        let hasImgExt = ["png", "jpg", "jpeg"].contains((base as NSString).pathExtension.lowercased())
        panel.nameFieldStringValue = hasImgExt ? base : "\(base).png"
        panel.canCreateDirectories = true
        guard panel.runModal() == .OK, let destUrl = panel.url else { return nil }
        let rep = NSBitmapImageRep(cgImage: cg)
        let isJpeg = ["jpg", "jpeg"].contains(destUrl.pathExtension.lowercased())
        guard let fileData = rep.representation(
            using: isJpeg ? .jpeg : .png,
            properties: isJpeg ? [.compressionFactor: 0.92] : [:]
        ) else { return nil }
        do {
            try fileData.write(to: destUrl, options: .atomic)
            return destUrl.lastPathComponent
        } catch {
            return nil
        }
    }

    @MainActor
    public static func saveRawDataCopyWithPanel(data: Data, suggestedName: String) -> String? {
        let panel = NSSavePanel()
        panel.allowedContentTypes = [.png, .jpeg, .webP, .gif, .heic]
        let cleanName = suggestedName
            .replacingOccurrences(of: "/", with: "-")
            .replacingOccurrences(of: ":", with: "-")
            .trimmingCharacters(in: .whitespacesAndNewlines)
            .prefix(48)
        let base = cleanName.isEmpty ? "prism-image" : String(cleanName)
        let ext = (base as NSString).pathExtension.lowercased()
        let hasKnown = PrismPhotoFileSupport.isSupportedImageExtension(ext)
        panel.nameFieldStringValue = hasKnown ? base : "\(base).png"
        panel.canCreateDirectories = true
        guard panel.runModal() == .OK, let destUrl = panel.url else { return nil }
        let destExt = destUrl.pathExtension.lowercased()
        if ["png", "jpg", "jpeg"].contains(destExt),
           let nsImg = NSImage(data: data),
           let cg = nsImg.cgImage(forProposedRect: nil, context: nil, hints: nil) {
            let rep = NSBitmapImageRep(cgImage: cg)
            let isJpeg = (destExt == "jpg" || destExt == "jpeg")
            if let encoded = rep.representation(
                using: isJpeg ? .jpeg : .png,
                properties: isJpeg ? [.compressionFactor: 0.92] : [:]
            ) {
                do {
                    try encoded.write(to: destUrl, options: .atomic)
                    return destUrl.lastPathComponent
                } catch {
                    return nil
                }
            }
        }
        do {
            try data.write(to: destUrl, options: .atomic)
            return destUrl.lastPathComponent
        } catch {
            return nil
        }
    }
}

// MARK: - Memory-Bounded Thumbnail Cache (max 120 images / 40 MB)

public final class PrismThumbnailCacheMac: @unchecked Sendable {
    public static let shared = PrismThumbnailCacheMac()
    private let cache = NSCache<NSString, NSImage>()

    private init() {
        cache.countLimit = 120
        cache.totalCostLimit = 40 * 1024 * 1024
    }

    public func image(forKey key: String) -> NSImage? {
        cache.object(forKey: key as NSString)
    }

    public func set(_ image: NSImage, forKey key: String) {
        let estBytes = Int(image.size.width * image.size.height * 4)
        cache.setObject(image, forKey: key as NSString, cost: max(1024, estBytes))
    }

    public func clear() {
        cache.removeAllObjects()
    }

    public static func decodeDownsampled(url: URL, maxPixel: Int = 360) -> NSImage? {
        guard let source = CGImageSourceCreateWithURL(url as CFURL, nil) else { return nil }
        return decodeThumbnail(from: source, maxPixel: maxPixel)
    }

    public static func decodeDownsampled(data: Data, maxPixel: Int = 360) -> NSImage? {
        guard let source = CGImageSourceCreateWithData(data as CFData, nil) else { return nil }
        return decodeThumbnail(from: source, maxPixel: maxPixel)
    }

    private static func decodeThumbnail(from source: CGImageSource, maxPixel: Int) -> NSImage? {
        let opts: [CFString: Any] = [
            kCGImageSourceCreateThumbnailFromImageAlways: true,
            kCGImageSourceCreateThumbnailWithTransform: true,
            kCGImageSourceShouldCacheImmediately: true,
            kCGImageSourceThumbnailMaxPixelSize: maxPixel
        ]
        guard let cg = CGImageSourceCreateThumbnailAtIndex(source, 0, opts as CFDictionary) else { return nil }
        return NSImage(cgImage: cg, size: NSSize(width: cg.width, height: cg.height))
    }

    public static func readImageDimensions(url: URL) -> CGSize? {
        guard let source = CGImageSourceCreateWithURL(url as CFURL, nil),
              let props = CGImageSourceCopyPropertiesAtIndex(source, 0, nil) as? [CFString: Any],
              let w = props[kCGImagePropertyPixelWidth] as? CGFloat,
              let h = props[kCGImagePropertyPixelHeight] as? CGFloat,
              w > 0, h > 0 else { return nil }
        return CGSize(width: w, height: h)
    }
}

// MARK: - Unified Photo Item

public struct PrismPhotoItemMac: Identifiable, Hashable, Sendable {
    public let id: String
    public let title: String
    public let sourceLabel: String
    public let modifiedAt: Date
    public let fileSizeBytes: Int64?
    public let width: Int?
    public let height: Int?
    public let localURL: URL?
    public let remoteURL: String?
    public let vaultClip: PrismClip?

    public var dimensionsText: String {
        if let w = width, let h = height, w > 0, h > 0 {
            return "\(w) × \(h)"
        }
        return "—"
    }

    public var sizeText: String {
        guard let fileSizeBytes else { return "—" }
        return PrismPhotoFileSupport.formatByteCount(fileSizeBytes)
    }

    public static func == (lhs: PrismPhotoItemMac, rhs: PrismPhotoItemMac) -> Bool {
        lhs.id == rhs.id && lhs.modifiedAt == rhs.modifiedAt && lhs.title == rhs.title
    }

    public func hash(into hasher: inout Hasher) {
        hasher.combine(id)
    }
}

// MARK: - Thumbnail View

private struct PrismPhotoThumbMac: View {
    let item: PrismPhotoItemMac
    let contentMode: ContentMode
    @State private var image: NSImage? = nil

    var body: some View {
        ZStack {
            Color.white.opacity(0.04)
            if let image {
                Image(nsImage: image)
                    .resizable()
                    .aspectRatio(contentMode: contentMode)
            } else {
                Image(systemName: "photo")
                    .font(.system(size: 18, weight: .light))
                    .foregroundColor(.white.opacity(0.28))
            }
        }
        .clipped()
        .task(id: item.id) {
            if let cached = PrismThumbnailCacheMac.shared.image(forKey: item.id) {
                image = cached
                return
            }
            let loaded = await Task.detached(priority: .utility) { () -> NSImage? in
                if let url = item.localURL {
                    return PrismThumbnailCacheMac.decodeDownsampled(url: url, maxPixel: 360)
                }
                if let clip = item.vaultClip,
                   let cachedFile = PrismAttachmentManager.shared.existingLocalFileURL(for: clip) {
                    return PrismThumbnailCacheMac.decodeDownsampled(url: cachedFile, maxPixel: 360)
                }
                if let remoteStr = item.remoteURL, let url = URL(string: remoteStr),
                   ["http", "https"].contains((url.scheme ?? "").lowercased()) {
                    var req = URLRequest(url: url, cachePolicy: .returnCacheDataElseLoad, timeoutInterval: 12)
                    req.setValue("Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7)", forHTTPHeaderField: "User-Agent")
                    if let (data, _) = try? await URLSession.shared.data(for: req) {
                        return PrismThumbnailCacheMac.decodeDownsampled(data: data, maxPixel: 360)
                    }
                }
                return nil
            }.value
            if let loaded {
                PrismThumbnailCacheMac.shared.set(loaded, forKey: item.id)
                await MainActor.run {
                    self.image = loaded
                }
            }
        }
    }
}

// MARK: - Main Photo Viewer Module (macOS)

public struct PrismPhotoViewerView: View {
    public let isStandaloneWindow: Bool
    public let onPopOutWindow: (() -> Void)?

    @ObservedObject private var prismStore = PrismStore.shared

    @State private var sourceMode: PrismPhotoSourceMode
    @State private var selectedVaultFolderScope: String = "all" // "all", "unfiled", or folder UUID string
    @State private var localFolderURL: URL? = nil
    @State private var isSecurityScopedAccessActive: Bool = false
    @State private var localItems: [PrismPhotoItemMac] = []
    @State private var isScanningLocal: Bool = false

    @State private var viewMode: PrismPhotoViewMode = .thumbnails
    @State private var sortOption: PrismPhotoSortOption = .dateNewest
    @State private var searchQuery: String = ""
    @State private var showInfoBar: Bool = true

    // Full-Window Lightbox State
    @State private var activeLightboxIndex: Int? = nil
    @State private var baseCGImage: CGImage? = nil
    @State private var workingCGImage: CGImage? = nil
    @State private var activeLoadedByteSize: Int64? = nil
    @State private var isLoadingFullImage: Bool = false
    @State private var zoomScale: CGFloat = 1.0
    @State private var isCroppingMode: Bool = false
    @State private var cropStartNorm: CGPoint? = nil
    @State private var cropEndNorm: CGPoint? = nil
    @State private var statusBanner: String? = nil
    @State private var keyMonitor: Any? = nil

    public init(
        isStandaloneWindow: Bool = false,
        initialSource: PrismPhotoSourceMode = .vault,
        initialFolderId: UUID? = nil,
        onPopOutWindow: (() -> Void)? = nil
    ) {
        self.isStandaloneWindow = isStandaloneWindow
        self.onPopOutWindow = onPopOutWindow
        self._sourceMode = State(initialValue: initialSource)
        if let initialFolderId {
            self._selectedVaultFolderScope = State(initialValue: initialFolderId.uuidString)
        }
    }

    private var vaultPhotoItems: [PrismPhotoItemMac] {
        let filteredClips = prismStore.clips.filter { clip in
            let isPhoto = (clip.clipType == .image) || (clip.resolvedLinkThumbnailUrl != nil)
            guard isPhoto else { return false }
            switch selectedVaultFolderScope {
            case "all": return true
            case "unfiled": return clip.folderId == nil
            default:
                return clip.folderId?.uuidString == selectedVaultFolderScope
            }
        }
        return filteredClips.map { clip in
            let cachedUrl = PrismAttachmentManager.shared.existingLocalFileURL(for: clip)
            var fileSize: Int64? = nil
            if let cachedUrl, let attrs = try? FileManager.default.attributesOfItem(atPath: cachedUrl.path),
               let sz = attrs[.size] as? Int64 {
                fileSize = sz
            }
            let folderName: String
            if let fid = clip.folderId, let f = prismStore.folder(by: fid) {
                folderName = f.name
            } else {
                folderName = "Unfiled"
            }
            return PrismPhotoItemMac(
                id: "vault:\(clip.id.uuidString)",
                title: clip.title.isEmpty ? clip.domain : clip.title,
                sourceLabel: "Vault · \(folderName)",
                modifiedAt: clip.createdAt,
                fileSizeBytes: fileSize,
                width: clip.imageWidth,
                height: clip.imageHeight,
                localURL: cachedUrl,
                remoteURL: clip.resolvedLinkThumbnailUrl ?? clip.previewImageUrl ?? (clip.clipType == .image ? nil : clip.sourceUrl),
                vaultClip: clip
            )
        }
    }

    private var displayedItems: [PrismPhotoItemMac] {
        let raw = (sourceMode == .vault) ? vaultPhotoItems : localItems
        let q = searchQuery.trimmingCharacters(in: .whitespacesAndNewlines).lowercased()
        let filtered = q.isEmpty ? raw : raw.filter {
            $0.title.lowercased().contains(q) || $0.sourceLabel.lowercased().contains(q)
        }
        switch sortOption {
        case .dateNewest:
            return filtered.sorted { $0.modifiedAt > $1.modifiedAt }
        case .dateOldest:
            return filtered.sorted { $0.modifiedAt < $1.modifiedAt }
        case .nameAsc:
            return filtered.sorted { $0.title.localizedCaseInsensitiveCompare($1.title) == .orderedAscending }
        case .nameDesc:
            return filtered.sorted { $0.title.localizedCaseInsensitiveCompare($1.title) == .orderedDescending }
        case .sizeLargest:
            return filtered.sorted { ($0.fileSizeBytes ?? -1) > ($1.fileSizeBytes ?? -1) }
        }
    }

    public var body: some View {
        ZStack {
            ThemeColors.panelCanvas.ignoresSafeArea()

            if let idx = activeLightboxIndex, displayedItems.indices.contains(idx) {
                fullWindowLightbox(index: idx, items: displayedItems)
            } else {
                VStack(spacing: 0) {
                    browseToolbar
                    Divider().background(Color.white.opacity(0.08))
                    browseBody
                }
            }
        }
        .onAppear {
            installKeyMonitor()
        }
        .onDisappear {
            removeKeyMonitor()
            releaseLocalFolderSecurityScope()
            baseCGImage = nil
            workingCGImage = nil
        }
    }

    // MARK: - Browse Toolbar

    private var browseToolbar: some View {
        VStack(spacing: 8) {
            HStack(spacing: 8) {
                // Source switcher
                Picker("Source", selection: $sourceMode) {
                    ForEach(PrismPhotoSourceMode.allCases) { mode in
                        Text(mode.rawValue).tag(mode)
                    }
                }
                .pickerStyle(.segmented)
                .frame(width: 196)

                if sourceMode == .vault {
                    Picker("Folder", selection: $selectedVaultFolderScope) {
                        Text("All Photos").tag("all")
                        Text("Unfiled").tag("unfiled")
                        ForEach(prismStore.folders) { folder in
                            Text(folder.name).tag(folder.id.uuidString)
                        }
                    }
                    .frame(maxWidth: 200)
                } else {
                    Button {
                        pickLocalFolder()
                    } label: {
                        Label(localFolderURL?.lastPathComponent ?? "Choose Folder…", systemImage: "folder.badge.plus")
                            .lineLimit(1)
                    }
                    .buttonStyle(.bordered)
                }

                Spacer(minLength: 8)

                // Search filter
                HStack(spacing: 6) {
                    Image(systemName: "magnifyingglass")
                        .font(.system(size: 11))
                        .foregroundColor(.white.opacity(0.5))
                    TextField("Filter photos…", text: $searchQuery)
                        .textFieldStyle(.plain)
                        .font(.system(size: 12))
                        .foregroundColor(.white)
                        .frame(width: 150)
                    if !searchQuery.isEmpty {
                        Button { searchQuery = "" } label: {
                            Image(systemName: "xmark.circle.fill")
                                .font(.system(size: 11))
                                .foregroundColor(.white.opacity(0.45))
                        }
                        .buttonStyle(.plain)
                    }
                }
                .padding(.horizontal, 9)
                .padding(.vertical, 5)
                .background(Color.white.opacity(0.07), in: Capsule())

                // Sort menu
                Menu {
                    ForEach(PrismPhotoSortOption.allCases) { option in
                        Button {
                            sortOption = option
                        } label: {
                            HStack {
                                Text(option.rawValue)
                                if sortOption == option {
                                    Image(systemName: "checkmark")
                                }
                            }
                        }
                    }
                } label: {
                    Label("Sort", systemImage: "arrow.up.arrow.down")
                        .font(.system(size: 11.5, weight: .semibold))
                }
                .menuStyle(.borderlessButton)
                .padding(.horizontal, 8)
                .padding(.vertical, 5)
                .background(Color.white.opacity(0.07), in: Capsule())

                // View mode selector
                HStack(spacing: 2) {
                    ForEach(PrismPhotoViewMode.allCases) { mode in
                        Button {
                            viewMode = mode
                        } label: {
                            Image(systemName: mode.iconName)
                                .font(.system(size: 11.5, weight: .semibold))
                                .foregroundColor(viewMode == mode ? .black : .white.opacity(0.8))
                                .frame(width: 28, height: 24)
                                .background(
                                    viewMode == mode ? ThemeColors.accentCyan : Color.clear,
                                    in: RoundedRectangle(cornerRadius: 6)
                                )
                        }
                        .buttonStyle(.plain)
                        .help(mode.rawValue)
                    }
                }
                .padding(2)
                .background(Color.white.opacity(0.07), in: RoundedRectangle(cornerRadius: 8))

                if !isStandaloneWindow, let onPopOutWindow {
                    Button(action: onPopOutWindow) {
                        Image(systemName: "macwindow.badge.plus")
                            .font(.system(size: 12, weight: .semibold))
                            .foregroundColor(.white.opacity(0.85))
                            .frame(width: 28, height: 26)
                            .background(Color.white.opacity(0.08), in: Circle())
                    }
                    .buttonStyle(.plain)
                    .help("Open Photo Viewer in Separate Window")
                }
            }

            HStack(spacing: 8) {
                Text("\(displayedItems.count) photo\(displayedItems.count == 1 ? "" : "s")")
                    .font(.system(size: 11, weight: .medium))
                    .foregroundColor(ThemeColors.fgMutedDark)

                if sourceMode == .localFolder, let url = localFolderURL {
                    Text(url.path)
                        .font(.system(size: 10.5))
                        .foregroundColor(.white.opacity(0.42))
                        .lineLimit(1)
                        .truncationMode(.middle)
                }

                Spacer()

                if isScanningLocal {
                    ProgressView().controlSize(.mini)
                    Text("Scanning folder…")
                        .font(.system(size: 10.5))
                        .foregroundColor(ThemeColors.accentCyan)
                }
            }
        }
        .padding(.horizontal, 14)
        .padding(.top, isStandaloneWindow ? 36 : 10)
        .padding(.bottom, 10)
        .background(ThemeColors.panelElevated.opacity(0.85))
    }

    // MARK: - Browse Body (Thumbnails / List / Details)

    @ViewBuilder
    private var browseBody: some View {
        let items = displayedItems
        if sourceMode == .localFolder && localFolderURL == nil {
            VStack(spacing: 12) {
                Image(systemName: "folder.badge.questionmark")
                    .font(.system(size: 36))
                    .foregroundColor(ThemeColors.accentCyan)
                Text("Select a Local Folder")
                    .font(.system(size: 16, weight: .semibold))
                    .foregroundColor(.white)
                Text("Browse, inspect, edit, and save copies of local photos with zero cloud egress.")
                    .font(.system(size: 12.5))
                    .foregroundColor(ThemeColors.fgMutedDark)
                Button {
                    pickLocalFolder()
                } label: {
                    Label("Choose Folder…", systemImage: "folder.badge.plus")
                }
                .buttonStyle(.borderedProminent)
                .tint(ThemeColors.accentCyan)
            }
            .frame(maxWidth: .infinity, maxHeight: .infinity)
        } else if items.isEmpty {
            VStack(spacing: 10) {
                Image(systemName: "photo.on.rectangle.angled")
                    .font(.system(size: 34))
                    .foregroundColor(.white.opacity(0.32))
                Text("No Photos Found")
                    .font(.system(size: 15, weight: .semibold))
                    .foregroundColor(.white)
                Text(sourceMode == .vault ? "Save images to Prism Vault or switch to a Local Folder." : "Try another folder or clear the search filter.")
                    .font(.system(size: 12))
                    .foregroundColor(ThemeColors.fgMutedDark)
            }
            .frame(maxWidth: .infinity, maxHeight: .infinity)
        } else {
            switch viewMode {
            case .thumbnails:
                ScrollView(.vertical, showsIndicators: true) {
                    LazyVGrid(
                        columns: [GridItem(.adaptive(minimum: 148, maximum: 192), spacing: 12)],
                        spacing: 12
                    ) {
                        ForEach(Array(items.enumerated()), id: \.element.id) { index, item in
                            Button {
                                openLightbox(at: index, in: items)
                            } label: {
                                VStack(alignment: .leading, spacing: 6) {
                                    PrismPhotoThumbMac(item: item, contentMode: .fill)
                                        .frame(height: 126)
                                        .frame(maxWidth: .infinity)
                                        .clipShape(RoundedRectangle(cornerRadius: 10, style: .continuous))
                                    Text(item.title)
                                        .font(.system(size: 11.5, weight: .semibold))
                                        .foregroundColor(.white)
                                        .lineLimit(1)
                                    HStack {
                                        Text(item.dimensionsText)
                                        Spacer()
                                        Text(item.sizeText)
                                    }
                                    .font(.system(size: 10))
                                    .foregroundColor(.white.opacity(0.48))
                                }
                                .padding(8)
                                .background(Color.white.opacity(0.05), in: RoundedRectangle(cornerRadius: 12, style: .continuous))
                                .overlay(
                                    RoundedRectangle(cornerRadius: 12, style: .continuous)
                                        .strokeBorder(Color.white.opacity(0.08), lineWidth: 1)
                                )
                            }
                            .buttonStyle(.plain)
                        }
                    }
                    .padding(14)
                }

            case .list:
                ScrollView(.vertical, showsIndicators: true) {
                    LazyVStack(spacing: 6) {
                        ForEach(Array(items.enumerated()), id: \.element.id) { index, item in
                            Button {
                                openLightbox(at: index, in: items)
                            } label: {
                                HStack(spacing: 12) {
                                    PrismPhotoThumbMac(item: item, contentMode: .fill)
                                        .frame(width: 48, height: 48)
                                        .clipShape(RoundedRectangle(cornerRadius: 8))
                                    VStack(alignment: .leading, spacing: 2) {
                                        Text(item.title)
                                            .font(.system(size: 12.5, weight: .semibold))
                                            .foregroundColor(.white)
                                            .lineLimit(1)
                                        Text(item.sourceLabel)
                                            .font(.system(size: 10.5))
                                            .foregroundColor(ThemeColors.fgMutedDark)
                                            .lineLimit(1)
                                    }
                                    Spacer()
                                    Text(item.dimensionsText)
                                        .font(.system(size: 11))
                                        .foregroundColor(.white.opacity(0.65))
                                    Text(item.sizeText)
                                        .font(.system(size: 11))
                                        .foregroundColor(.white.opacity(0.55))
                                        .frame(width: 68, alignment: .trailing)
                                    Text(item.modifiedAt, style: .date)
                                        .font(.system(size: 11))
                                        .foregroundColor(.white.opacity(0.48))
                                        .frame(width: 100, alignment: .trailing)
                                }
                                .padding(.horizontal, 10)
                                .padding(.vertical, 7)
                                .background(Color.white.opacity(0.045), in: RoundedRectangle(cornerRadius: 10))
                            }
                            .buttonStyle(.plain)
                        }
                    }
                    .padding(12)
                }

            case .details:
                VStack(spacing: 0) {
                    HStack(spacing: 10) {
                        Text("Preview").frame(width: 46, alignment: .leading)
                        Text("Name").frame(maxWidth: .infinity, alignment: .leading)
                        Text("Source").frame(width: 160, alignment: .leading)
                        Text("Dimensions").frame(width: 96, alignment: .trailing)
                        Text("Size").frame(width: 72, alignment: .trailing)
                        Text("Modified").frame(width: 110, alignment: .trailing)
                    }
                    .font(.system(size: 10.5, weight: .bold))
                    .foregroundColor(.white.opacity(0.55))
                    .padding(.horizontal, 16)
                    .padding(.vertical, 8)
                    .background(Color.white.opacity(0.05))

                    Divider().background(Color.white.opacity(0.08))

                    ScrollView(.vertical, showsIndicators: true) {
                        LazyVStack(spacing: 2) {
                            ForEach(Array(items.enumerated()), id: \.element.id) { index, item in
                                Button {
                                    openLightbox(at: index, in: items)
                                } label: {
                                    HStack(spacing: 10) {
                                        PrismPhotoThumbMac(item: item, contentMode: .fill)
                                            .frame(width: 36, height: 28)
                                            .clipShape(RoundedRectangle(cornerRadius: 5))
                                            .frame(width: 46, alignment: .leading)
                                        Text(item.title)
                                            .font(.system(size: 11.5, weight: .medium))
                                            .foregroundColor(.white)
                                            .lineLimit(1)
                                            .frame(maxWidth: .infinity, alignment: .leading)
                                        Text(item.sourceLabel)
                                            .font(.system(size: 11))
                                            .foregroundColor(ThemeColors.fgMutedDark)
                                            .lineLimit(1)
                                            .frame(width: 160, alignment: .leading)
                                        Text(item.dimensionsText)
                                            .font(.system(size: 11).monospacedDigit())
                                            .foregroundColor(.white.opacity(0.7))
                                            .frame(width: 96, alignment: .trailing)
                                        Text(item.sizeText)
                                            .font(.system(size: 11).monospacedDigit())
                                            .foregroundColor(.white.opacity(0.6))
                                            .frame(width: 72, alignment: .trailing)
                                        Text(item.modifiedAt, style: .date)
                                            .font(.system(size: 11))
                                            .foregroundColor(.white.opacity(0.5))
                                            .frame(width: 110, alignment: .trailing)
                                    }
                                    .padding(.horizontal, 16)
                                    .padding(.vertical, 6)
                                    .background(index.isMultiple(of: 2) ? Color.white.opacity(0.025) : Color.clear)
                                }
                                .buttonStyle(.plain)
                            }
                        }
                    }
                }
            }
        }
    }

    // MARK: - Full-Window Single-Photo Lightbox & Editor

    private func fullWindowLightbox(index: Int, items: [PrismPhotoItemMac]) -> some View {
        let item = items[index]
        let canPrev = index > 0
        let canNext = index + 1 < items.count

        return VStack(spacing: 0) {
            // Editor & Navigation Bar
            HStack(spacing: 8) {
                Button {
                    closeLightbox()
                } label: {
                    Label("Grid", systemImage: "square.grid.2x2")
                        .font(.system(size: 11.5, weight: .semibold))
                }
                .buttonStyle(.bordered)
                .help("Back to Grid (Esc)")

                Text("\(index + 1) / \(items.count)")
                    .font(.system(size: 11.5, weight: .semibold).monospacedDigit())
                    .foregroundColor(.white.opacity(0.72))

                Spacer(minLength: 4)

                // Zoom
                HStack(spacing: 3) {
                    Button { zoomScale = max(0.25, zoomScale - 0.25) } label: {
                        Image(systemName: "minus.magnifyingglass")
                    }
                    .help("Zoom Out (-)")
                    Button("\(Int(round(zoomScale * 100)))%") { zoomScale = 1.0 }
                        .help("Reset Zoom (0)")
                    Button { zoomScale = min(5.0, zoomScale + 0.25) } label: {
                        Image(systemName: "plus.magnifyingglass")
                    }
                    .help("Zoom In (+)")
                }
                .buttonStyle(.bordered)

                Divider().frame(height: 18)

                // Rotate / Flip / Crop
                HStack(spacing: 3) {
                    Button { applyRotate(clockwise: false) } label: {
                        Image(systemName: "rotate.left")
                    }
                    .disabled(workingCGImage == nil)
                    .help("Rotate Left 90° (L)")

                    Button { applyRotate(clockwise: true) } label: {
                        Image(systemName: "rotate.right")
                    }
                    .disabled(workingCGImage == nil)
                    .help("Rotate Right 90° (R)")

                    Button { applyFlip(horizontal: true) } label: {
                        Image(systemName: "arrow.left.and.right.righttriangle.left.righttriangle.right")
                    }
                    .disabled(workingCGImage == nil)
                    .help("Flip Horizontal (H)")

                    Button { applyFlip(horizontal: false) } label: {
                        Image(systemName: "arrow.up.and.down.righttriangle.up.righttriangle.down")
                    }
                    .disabled(workingCGImage == nil)
                    .help("Flip Vertical (V)")

                    Button {
                        isCroppingMode.toggle()
                        cropStartNorm = nil
                        cropEndNorm = nil
                    } label: {
                        Image(systemName: "crop")
                    }
                    .tint(isCroppingMode ? ThemeColors.accentCyan : nil)
                    .disabled(workingCGImage == nil)
                    .help("Toggle Crop Mode")

                    if let rect = currentNormalizedCropRect, rect.width > 0.03, rect.height > 0.03 {
                        Button("Apply") { applyCrop(rect) }
                            .buttonStyle(.borderedProminent)
                            .tint(Color(hex: "#10B981"))
                    }

                    Button("Reset") {
                        workingCGImage = baseCGImage
                        zoomScale = 1.0
                        isCroppingMode = false
                        cropStartNorm = nil
                        cropEndNorm = nil
                        statusBanner = "Restored original"
                    }
                    .disabled(baseCGImage == nil)
                }
                .buttonStyle(.bordered)

                Divider().frame(height: 18)

                Button {
                    saveCopy(suggestedName: item.title)
                } label: {
                    Label("Save Copy", systemImage: "square.and.arrow.down")
                }
                .buttonStyle(.borderedProminent)
                .tint(ThemeColors.accentCyan)
                .disabled(workingCGImage == nil)

                Button {
                    showInfoBar.toggle()
                } label: {
                    Image(systemName: showInfoBar ? "info.circle.fill" : "info.circle")
                }
                .buttonStyle(.bordered)
                .help("Toggle Info Bar (I)")
            }
            .padding(.horizontal, 12)
            .padding(.top, isStandaloneWindow ? 36 : 10)
            .padding(.bottom, 10)
            .background(ThemeColors.panelElevated)

            Divider().background(Color.white.opacity(0.08))

            // Canvas with Prev/Next floating buttons
            ZStack {
                Color.black.opacity(0.88)

                if let cg = workingCGImage {
                    let nsImg = NSImage(cgImage: cg, size: NSSize(width: cg.width, height: cg.height))
                    ScrollView([.horizontal, .vertical], showsIndicators: true) {
                        GeometryReader { geo in
                            ZStack {
                                Image(nsImage: nsImg)
                                    .resizable()
                                    .scaledToFit()
                                    .frame(width: geo.size.width, height: geo.size.height)

                                if let rect = currentNormalizedCropRect {
                                    Rectangle()
                                        .fill(ThemeColors.accentCyan.opacity(0.18))
                                        .overlay(Rectangle().stroke(ThemeColors.accentCyan, lineWidth: 2))
                                        .frame(width: rect.width * geo.size.width, height: rect.height * geo.size.height)
                                        .position(
                                            x: (rect.minX + rect.width / 2) * geo.size.width,
                                            y: (rect.minY + rect.height / 2) * geo.size.height
                                        )
                                }
                            }
                            .contentShape(Rectangle())
                            .gesture(
                                DragGesture(minimumDistance: 2)
                                    .onChanged { val in
                                        guard isCroppingMode, geo.size.width > 0, geo.size.height > 0 else { return }
                                        if cropStartNorm == nil {
                                            cropStartNorm = CGPoint(
                                                x: max(0, min(1, val.startLocation.x / geo.size.width)),
                                                y: max(0, min(1, val.startLocation.y / geo.size.height))
                                            )
                                        }
                                        cropEndNorm = CGPoint(
                                            x: max(0, min(1, val.location.x / geo.size.width)),
                                            y: max(0, min(1, val.location.y / geo.size.height))
                                        )
                                    }
                            )
                        }
                        .frame(width: max(320, 760 * zoomScale), height: max(240, 520 * zoomScale))
                        .padding(16)
                    }
                    .gesture(
                        MagnificationGesture().onChanged { val in
                            zoomScale = max(0.25, min(5.0, val))
                        }
                    )
                } else if isLoadingFullImage {
                    ProgressView("Loading photo…")
                        .tint(ThemeColors.accentCyan)
                } else {
                    Text("Unable to load full-resolution photo")
                        .foregroundColor(ThemeColors.fgMutedDark)
                }

                // Floating Left / Right navigation
                HStack {
                    Button {
                        if canPrev { openLightbox(at: index - 1, in: items) }
                    } label: {
                        Image(systemName: "chevron.left")
                            .font(.system(size: 18, weight: .bold))
                            .foregroundColor(.white.opacity(canPrev ? 0.92 : 0.25))
                            .frame(width: 42, height: 64)
                            .background(Color.black.opacity(0.45), in: RoundedRectangle(cornerRadius: 12))
                    }
                    .buttonStyle(.plain)
                    .disabled(!canPrev)
                    .padding(.leading, 12)

                    Spacer()

                    Button {
                        if canNext { openLightbox(at: index + 1, in: items) }
                    } label: {
                        Image(systemName: "chevron.right")
                            .font(.system(size: 18, weight: .bold))
                            .foregroundColor(.white.opacity(canNext ? 0.92 : 0.25))
                            .frame(width: 42, height: 64)
                            .background(Color.black.opacity(0.45), in: RoundedRectangle(cornerRadius: 12))
                    }
                    .buttonStyle(.plain)
                    .disabled(!canNext)
                    .padding(.trailing, 12)
                }
            }
            .frame(maxWidth: .infinity, maxHeight: .infinity)

            if showInfoBar {
                HStack(spacing: 14) {
                    Text(item.title)
                        .font(.system(size: 11.5, weight: .semibold))
                        .foregroundColor(.white)
                        .lineLimit(1)
                    if let cg = workingCGImage {
                        Text("\(cg.width) × \(cg.height) px")
                            .font(.system(size: 11).monospacedDigit())
                            .foregroundColor(.white.opacity(0.72))
                    }
                    if let bytes = activeLoadedByteSize ?? item.fileSizeBytes {
                        Text(PrismPhotoFileSupport.formatByteCount(bytes))
                            .font(.system(size: 11).monospacedDigit())
                            .foregroundColor(.white.opacity(0.65))
                    }
                    Text(item.modifiedAt, style: .date)
                        .font(.system(size: 11))
                        .foregroundColor(.white.opacity(0.55))
                    Text(item.sourceLabel)
                        .font(.system(size: 11))
                        .foregroundColor(ThemeColors.fgMutedDark)
                        .lineLimit(1)
                    Spacer()
                    if let statusBanner {
                        Text(statusBanner)
                            .font(.system(size: 11, weight: .semibold))
                            .foregroundColor(ThemeColors.accentCyan)
                    }
                }
                .padding(.horizontal, 14)
                .padding(.vertical, 8)
                .background(ThemeColors.panelElevated)
            }
        }
    }

    // MARK: - Actions

    private var currentNormalizedCropRect: CGRect? {
        guard isCroppingMode, let s = cropStartNorm, let e = cropEndNorm else { return nil }
        return CGRect(x: min(s.x, e.x), y: min(s.y, e.y), width: abs(e.x - s.x), height: abs(e.y - s.y))
    }

    private func openLightbox(at index: Int, in items: [PrismPhotoItemMac]) {
        guard items.indices.contains(index) else { return }
        let target = items[index]
        baseCGImage = nil
        workingCGImage = nil
        activeLoadedByteSize = target.fileSizeBytes
        zoomScale = 1.0
        isCroppingMode = false
        cropStartNorm = nil
        cropEndNorm = nil
        statusBanner = nil
        activeLightboxIndex = index

        Task {
            isLoadingFullImage = true
            let result = await loadFullCGImage(for: target)
            await MainActor.run {
                if self.activeLightboxIndex == index {
                    self.baseCGImage = result.cg
                    self.workingCGImage = result.cg
                    self.activeLoadedByteSize = result.byteSize ?? target.fileSizeBytes
                    self.isLoadingFullImage = false
                }
            }
        }
    }

    private func closeLightbox() {
        activeLightboxIndex = nil
        baseCGImage = nil
        workingCGImage = nil
        zoomScale = 1.0
        isCroppingMode = false
        cropStartNorm = nil
        cropEndNorm = nil
    }

    private func loadFullCGImage(for item: PrismPhotoItemMac) async -> (cg: CGImage?, byteSize: Int64?) {
        var data: Data? = nil
        if let url = item.localURL {
            data = try? Data(contentsOf: url)
        } else if let clip = item.vaultClip {
            if let downloaded = try? await PrismAttachmentManager.shared.downloadClipImage(for: clip) {
                data = try? Data(contentsOf: downloaded)
            }
        }
        if data == nil, let remoteStr = item.remoteURL, let url = URL(string: remoteStr),
           ["http", "https"].contains((url.scheme ?? "").lowercased()) {
            var req = URLRequest(url: url, cachePolicy: .returnCacheDataElseLoad, timeoutInterval: 18)
            req.setValue("Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7)", forHTTPHeaderField: "User-Agent")
            data = try? await URLSession.shared.data(for: req).0
        }
        guard let data,
              let src = CGImageSourceCreateWithData(data as CFData, nil),
              let cg = CGImageSourceCreateThumbnailAtIndex(src, 0, [
                kCGImageSourceCreateThumbnailFromImageAlways: true,
                kCGImageSourceCreateThumbnailWithTransform: true,
                kCGImageSourceThumbnailMaxPixelSize: 3200
              ] as CFDictionary) else {
            return (nil, nil)
        }
        return (cg, Int64(data.count))
    }

    private func applyRotate(clockwise: Bool) {
        guard let cg = workingCGImage, let rotated = PrismCGImageTransforms.rotate(cg, clockwise: clockwise) else { return }
        workingCGImage = rotated
        cropStartNorm = nil
        cropEndNorm = nil
        statusBanner = clockwise ? "Rotated +90°" : "Rotated -90°"
    }

    private func applyFlip(horizontal: Bool) {
        guard let cg = workingCGImage, let flipped = PrismCGImageTransforms.flip(cg, horizontal: horizontal) else { return }
        workingCGImage = flipped
        cropStartNorm = nil
        cropEndNorm = nil
        statusBanner = horizontal ? "Flipped Horizontal" : "Flipped Vertical"
    }

    private func applyCrop(_ rect: CGRect) {
        guard let cg = workingCGImage, let cropped = PrismCGImageTransforms.crop(cg, normalizedRect: rect) else { return }
        workingCGImage = cropped
        isCroppingMode = false
        cropStartNorm = nil
        cropEndNorm = nil
        zoomScale = 1.0
        statusBanner = "Cropped to \(cropped.width) × \(cropped.height)"
    }

    private func saveCopy(suggestedName: String) {
        guard let cg = workingCGImage else { return }
        if let savedName = PrismCGImageTransforms.saveCopyWithPanel(cg: cg, suggestedName: suggestedName) {
            statusBanner = "Saved Copy: \(savedName)"
        }
    }

    // MARK: - Local Folder Enumeration

    private func pickLocalFolder() {
        let panel = NSOpenPanel()
        panel.canChooseDirectories = true
        panel.canChooseFiles = false
        panel.allowsMultipleSelection = false
        panel.prompt = "Open Folder"
        guard panel.runModal() == .OK, let url = panel.url else { return }

        releaseLocalFolderSecurityScope()
        isSecurityScopedAccessActive = url.startAccessingSecurityScopedResource()
        localFolderURL = url
        scanLocalFolder(url)
    }

    private func releaseLocalFolderSecurityScope() {
        if isSecurityScopedAccessActive, let url = localFolderURL {
            url.stopAccessingSecurityScopedResource()
        }
        isSecurityScopedAccessActive = false
    }

    private func scanLocalFolder(_ folderURL: URL) {
        isScanningLocal = true
        PrismThumbnailCacheMac.shared.clear()
        Task.detached(priority: .userInitiated) {
            let fm = FileManager.default
            let keys: [URLResourceKey] = [.isRegularFileKey, .fileSizeKey, .contentModificationDateKey, .nameKey]
            let contents = (try? fm.contentsOfDirectory(at: folderURL, includingPropertiesForKeys: keys, options: [.skipsHiddenFiles])) ?? []
            var found: [PrismPhotoItemMac] = []
            for fileUrl in contents {
                guard PrismPhotoFileSupport.isSupportedImageURL(fileUrl) else { continue }
                let vals = try? fileUrl.resourceValues(forKeys: Set(keys))
                guard vals?.isRegularFile == true else { continue }
                let dims = PrismThumbnailCacheMac.readImageDimensions(url: fileUrl)
                found.append(PrismPhotoItemMac(
                    id: "local:\(fileUrl.path)",
                    title: vals?.name ?? fileUrl.lastPathComponent,
                    sourceLabel: folderURL.lastPathComponent,
                    modifiedAt: vals?.contentModificationDate ?? Date.distantPast,
                    fileSizeBytes: vals?.fileSize.map { Int64($0) },
                    width: dims.map { Int($0.width) },
                    height: dims.map { Int($0.height) },
                    localURL: fileUrl,
                    remoteURL: nil,
                    vaultClip: nil
                ))
            }
            await MainActor.run {
                self.localItems = found
                self.isScanningLocal = false
            }
        }
    }

    // MARK: - Keyboard Navigation (Lightbox)

    private func installKeyMonitor() {
        guard keyMonitor == nil else { return }
        keyMonitor = NSEvent.addLocalMonitorForEvents(matching: .keyDown) { event in
            guard let idx = activeLightboxIndex else { return event }
            if let responder = NSApp.keyWindow?.firstResponder, responder is NSTextView || responder is NSTextField {
                return event
            }
            let items = displayedItems
            switch event.keyCode {
            case 123: // Left arrow
                if idx > 0 { openLightbox(at: idx - 1, in: items) }
                return nil
            case 124: // Right arrow
                if idx + 1 < items.count { openLightbox(at: idx + 1, in: items) }
                return nil
            case 53: // Escape
                closeLightbox()
                return nil
            default:
                guard let ch = event.charactersIgnoringModifiers?.lowercased() else { return event }
                switch ch {
                case "+", "=":
                    zoomScale = min(5.0, zoomScale + 0.25)
                    return nil
                case "-":
                    zoomScale = max(0.25, zoomScale - 0.25)
                    return nil
                case "0":
                    zoomScale = 1.0
                    return nil
                case "r":
                    applyRotate(clockwise: true)
                    return nil
                case "l":
                    applyRotate(clockwise: false)
                    return nil
                case "h":
                    applyFlip(horizontal: true)
                    return nil
                case "v":
                    applyFlip(horizontal: false)
                    return nil
                case "i":
                    showInfoBar.toggle()
                    return nil
                default:
                    return event
                }
            }
        }
    }

    private func removeKeyMonitor() {
        if let monitor = keyMonitor {
            NSEvent.removeMonitor(monitor)
            keyMonitor = nil
        }
    }
}
