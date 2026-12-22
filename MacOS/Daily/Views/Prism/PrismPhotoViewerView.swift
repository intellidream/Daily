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

    public func remove(forKey key: String) {
        cache.removeObject(forKey: key as NSString)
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

private final class PrismLocalFolderWatcher {
    private var fileDescriptor: Int32 = -1
    private var source: DispatchSourceFileSystemObject? = nil
    private var debounceWork: DispatchWorkItem? = nil

    func watch(url: URL, onChange: @escaping () -> Void) {
        stop()
        let fd = open(url.path, O_EVTONLY)
        guard fd >= 0 else { return }
        fileDescriptor = fd
        let src = DispatchSource.makeFileSystemObjectSource(
            fileDescriptor: fd,
            eventMask: [.write, .rename, .delete, .extend, .attrib],
            queue: .main
        )
        src.setEventHandler { [weak self] in
            self?.debounceWork?.cancel()
            let work = DispatchWorkItem { onChange() }
            self?.debounceWork = work
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.30, execute: work)
        }
        src.setCancelHandler { [fd] in
            close(fd)
        }
        source = src
        src.resume()
    }

    func stop() {
        debounceWork?.cancel()
        debounceWork = nil
        if let src = source {
            src.cancel()
            source = nil
            fileDescriptor = -1
        } else if fileDescriptor >= 0 {
            close(fileDescriptor)
            fileDescriptor = -1
        }
    }

    deinit {
        stop()
    }
}

private struct PrismPhotoThumbMac: View {
    let item: PrismPhotoItemMac
    let contentMode: ContentMode
    var refreshToken: Int = 0
    @State private var image: NSImage? = nil

    var body: some View {
        Color.white.opacity(0.04)
            .overlay {
                if let image {
                    GeometryReader { geo in
                        Image(nsImage: image)
                            .resizable()
                            .aspectRatio(contentMode: contentMode)
                            .frame(width: geo.size.width, height: geo.size.height)
                            .clipped()
                    }
                } else {
                    Image(systemName: "photo")
                        .font(.system(size: 18, weight: .light))
                        .foregroundColor(.white.opacity(0.28))
                }
            }
            .clipped()
            .task(id: "\(item.id)|\(item.localURL?.path ?? "")|\(item.modifiedAt.timeIntervalSince1970)|\(refreshToken)") {
                if let cached = PrismThumbnailCacheMac.shared.image(forKey: item.id) {
                    image = cached
                    return
                }
                let allowCloudDownload = !PrismStore.shared.isLocalOnlyMode
                let loaded = await Task.detached(priority: .utility) { () -> NSImage? in
                    if let url = item.localURL {
                        return PrismThumbnailCacheMac.decodeDownsampled(url: url, maxPixel: 360)
                    }
                    if let clip = item.vaultClip {
                        if let cachedFile = PrismAttachmentManager.shared.existingLocalFileURL(for: clip) {
                            return PrismThumbnailCacheMac.decodeDownsampled(url: cachedFile, maxPixel: 360)
                        }
                        if allowCloudDownload,
                           item.remoteURL == nil,
                           !(clip.storagePath ?? "").isEmpty,
                           let downloaded = try? await PrismAttachmentManager.shared.downloadClipImage(for: clip) {
                            return PrismThumbnailCacheMac.decodeDownsampled(url: downloaded, maxPixel: 360)
                        }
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
    @State private var toolbarWidth: CGFloat = 960

    // Full-Window Lightbox State (tracked by stable ID so background additions never shift selection)
    @State private var activeLightboxItemId: String? = nil
    @State private var baseCGImage: CGImage? = nil
    @State private var workingCGImage: CGImage? = nil
    @State private var activeLoadedByteSize: Int64? = nil
    @State private var isLoadingFullImage: Bool = false
    @State private var zoomScale: CGFloat = 1.0
    @State private var gestureBaseZoom: CGFloat = 1.0
    @State private var panOffset: CGSize = .zero
    @State private var dragStartPan: CGSize? = nil
    @State private var viewportSize: CGSize = .zero
    @State private var lastHoverLocation: CGPoint? = nil
    @State private var isCroppingMode: Bool = false
    @State private var cropStartNorm: CGPoint? = nil
    @State private var cropEndNorm: CGPoint? = nil
    @State private var statusBanner: String? = nil
    @State private var eventMonitor: Any? = nil
    @State private var folderWatcher = PrismLocalFolderWatcher()
    @State private var thumbRefreshToken: Int = 0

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

    private var activeLightboxIndex: Int? {
        guard let id = activeLightboxItemId else { return nil }
        return displayedItems.firstIndex(where: { $0.id == id })
    }

    public var body: some View {
        ZStack {
            ThemeColors.panelCanvas.ignoresSafeArea()

            if let idx = activeLightboxIndex, displayedItems.indices.contains(idx) {
                fullWindowLightbox(index: idx, items: displayedItems)
            } else {
                VStack(spacing: 0) {
                    if isStandaloneWindow {
                        standaloneTitlebarStrip(
                            title: sourceMode == .localFolder ? (localFolderURL?.lastPathComponent ?? "Local Folder") : "Photo Viewer — Vault",
                            countText: "\(displayedItems.count) photo\(displayedItems.count == 1 ? "" : "s")",
                            pathText: sourceMode == .localFolder ? localFolderURL?.path : nil,
                            isScanning: isScanningLocal
                        )
                    }
                    browseToolbar
                    Divider().background(Color.white.opacity(0.08))
                    browseBody
                }
            }
        }
        .onAppear {
            installEventMonitor()
        }
        .onDisappear {
            removeEventMonitor()
            folderWatcher.stop()
            releaseLocalFolderSecurityScope()
            baseCGImage = nil
            workingCGImage = nil
        }
    }

    private func standaloneTitlebarStrip(title: String, countText: String, pathText: String?, isScanning: Bool) -> some View {
        HStack(spacing: 8) {
            Image(systemName: "photo.on.rectangle.angled")
                .font(.system(size: 11, weight: .semibold))
                .foregroundColor(ThemeColors.accentCyan)
            Text(title)
                .font(.system(size: 12, weight: .semibold))
                .foregroundColor(.white.opacity(0.92))
                .lineLimit(1)
            Text("• \(countText)")
                .font(.system(size: 11, weight: .medium).monospacedDigit())
                .foregroundColor(ThemeColors.fgMutedDark)
            if let pathText, !pathText.isEmpty {
                Text(pathText)
                    .font(.system(size: 10.5))
                    .foregroundColor(.white.opacity(0.42))
                    .lineLimit(1)
                    .truncationMode(.middle)
            }
            Spacer(minLength: 8)
            if isScanning {
                ProgressView().controlSize(.mini)
            }
        }
        .padding(.leading, 78)
        .padding(.trailing, 14)
        .frame(height: 28)
        .background(ThemeColors.panelElevated.opacity(0.95))
    }

    // MARK: - Browse Toolbar

    private var browseToolbar: some View {
        let isCompact = toolbarWidth < 760
        return Group {
            if isCompact {
                VStack(alignment: .leading, spacing: 7) {
                    HStack(spacing: 6) {
                        sourcePicker(width: 148)
                        folderControl(maxWidth: 150)
                        if !isStandaloneWindow {
                            countBadge
                        }
                        Spacer(minLength: 4)
                        viewModeControl
                        popOutButton
                    }
                    HStack(spacing: 6) {
                        searchField(expanding: true)
                        sortMenu
                    }
                }
            } else {
                HStack(spacing: 8) {
                    sourcePicker(width: 176)
                    folderControl(maxWidth: 180)
                    if !isStandaloneWindow {
                        countBadge
                    }
                    Spacer(minLength: 6)
                    searchField(expanding: false)
                    sortMenu
                    viewModeControl
                    popOutButton
                }
            }
        }
        .frame(maxWidth: .infinity, alignment: .leading)
        .padding(.horizontal, 12)
        .padding(.top, isStandaloneWindow ? 4 : 8)
        .padding(.bottom, 8)
        .background(ThemeColors.panelElevated.opacity(0.88))
        .background(
            GeometryReader { geo in
                Color.clear
                    .onAppear {
                        if geo.size.width > 0 { toolbarWidth = geo.size.width }
                    }
                    .onChange(of: geo.size.width) { _, newWidth in
                        if newWidth > 0 { toolbarWidth = newWidth }
                    }
            }
        )
    }

    private func sourcePicker(width: CGFloat) -> some View {
        Picker("", selection: $sourceMode) {
            ForEach(PrismPhotoSourceMode.allCases) { mode in
                Text(mode.rawValue).tag(mode)
            }
        }
        .labelsHidden()
        .pickerStyle(.segmented)
        .frame(width: width)
        .fixedSize(horizontal: true, vertical: false)
    }

    @ViewBuilder
    private func folderControl(maxWidth: CGFloat) -> some View {
        if sourceMode == .vault {
            Picker("", selection: $selectedVaultFolderScope) {
                Text("All Photos").tag("all")
                Text("Unfiled").tag("unfiled")
                ForEach(prismStore.folders) { folder in
                    Text(folder.name).tag(folder.id.uuidString)
                }
            }
            .labelsHidden()
            .frame(minWidth: 100, maxWidth: maxWidth)
        } else {
            Button {
                pickLocalFolder()
            } label: {
                Label(localFolderURL?.lastPathComponent ?? "Choose Folder…", systemImage: "folder.badge.plus")
                    .lineLimit(1)
            }
            .buttonStyle(.bordered)
            .frame(maxWidth: maxWidth, alignment: .leading)
            .help(localFolderURL?.path ?? "Choose a local folder to browse")
        }
    }

    private var countBadge: some View {
        HStack(spacing: 4) {
            Text("\(displayedItems.count)")
                .font(.system(size: 10.5, weight: .bold).monospacedDigit())
                .foregroundColor(ThemeColors.accentCyan)
                .padding(.horizontal, 7)
                .padding(.vertical, 3)
                .background(ThemeColors.accentCyan.opacity(0.14), in: Capsule())
                .fixedSize(horizontal: true, vertical: false)
                .help(sourceMode == .localFolder ? (localFolderURL?.path ?? "Local Folder") : "\(displayedItems.count) photo(s) in Vault")
            if isScanningLocal {
                ProgressView().controlSize(.mini)
            }
        }
    }

    private func searchField(expanding: Bool) -> some View {
        HStack(spacing: 6) {
            Image(systemName: "magnifyingglass")
                .font(.system(size: 11))
                .foregroundColor(.white.opacity(0.5))
            TextField("Filter photos…", text: $searchQuery)
                .textFieldStyle(.plain)
                .font(.system(size: 12))
                .foregroundColor(.white)
                .frame(minWidth: expanding ? 80 : 120, maxWidth: expanding ? .infinity : 156)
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
        .frame(maxWidth: expanding ? .infinity : nil)
        .background(Color.white.opacity(0.07), in: Capsule())
    }

    private var sortMenu: some View {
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
            HStack(spacing: 4) {
                Image(systemName: "arrow.up.arrow.down")
                    .font(.system(size: 10.5, weight: .semibold))
                Text("Sort")
                    .font(.system(size: 11.5, weight: .semibold))
                    .lineLimit(1)
            }
            .foregroundColor(.white.opacity(0.9))
            .fixedSize(horizontal: true, vertical: false)
        }
        .menuStyle(.borderlessButton)
        .fixedSize(horizontal: true, vertical: false)
        .padding(.horizontal, 9)
        .padding(.vertical, 5)
        .background(Color.white.opacity(0.07), in: Capsule())
    }

    private var viewModeControl: some View {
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
        .fixedSize(horizontal: true, vertical: false)
    }

    @ViewBuilder
    private var popOutButton: some View {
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
                        columns: [GridItem(.adaptive(minimum: 154, maximum: 196), spacing: 12)],
                        spacing: 12
                    ) {
                        ForEach(Array(items.enumerated()), id: \.element.id) { index, item in
                            Button {
                                openLightbox(at: index, in: items)
                            } label: {
                                VStack(alignment: .leading, spacing: 6) {
                                    PrismPhotoThumbMac(item: item, contentMode: .fill, refreshToken: thumbRefreshToken)
                                        .frame(maxWidth: .infinity)
                                        .frame(height: 124)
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
                                .frame(maxWidth: .infinity, alignment: .leading)
                                .background(Color.white.opacity(0.05), in: RoundedRectangle(cornerRadius: 12, style: .continuous))
                                .overlay(
                                    RoundedRectangle(cornerRadius: 12, style: .continuous)
                                        .strokeBorder(Color.white.opacity(0.08), lineWidth: 1)
                                )
                                .clipped()
                                .contentShape(RoundedRectangle(cornerRadius: 12, style: .continuous))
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
                                    PrismPhotoThumbMac(item: item, contentMode: .fill, refreshToken: thumbRefreshToken)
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
                                        PrismPhotoThumbMac(item: item, contentMode: .fill, refreshToken: thumbRefreshToken)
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
            if isStandaloneWindow {
                standaloneTitlebarStrip(
                    title: item.title,
                    countText: "\(index + 1) / \(items.count)",
                    pathText: item.sourceLabel,
                    isScanning: false
                )
            }

            // Editor & Navigation Bar (Left Back button & right Save Copy stay pinned; center tools scroll cleanly)
            HStack(spacing: 8) {
                Button {
                    closeLightbox()
                } label: {
                    Label("Back", systemImage: "chevron.left")
                        .font(.system(size: 11.5, weight: .semibold))
                }
                .buttonStyle(.bordered)
                .fixedSize(horizontal: true, vertical: false)
                .help("Back to Photos List (Esc)")

                if !isStandaloneWindow {
                    Text("\(index + 1) / \(items.count)")
                        .font(.system(size: 11.5, weight: .semibold).monospacedDigit())
                        .foregroundColor(.white.opacity(0.72))
                        .fixedSize(horizontal: true, vertical: false)
                }

                ScrollView(.horizontal, showsIndicators: false) {
                    HStack(spacing: 6) {
                        HStack(spacing: 3) {
                            Button {
                                applyAnchoredZoom(to: zoomScale - 0.25, anchor: nil)
                            } label: {
                                Image(systemName: "minus.magnifyingglass")
                            }
                            .help("Zoom Out (-)")
                            Button("\(Int(round(zoomScale * 100)))%") {
                                resetZoomAndPan(animate: true)
                            }
                            .help("Reset Zoom (0)")
                            Button {
                                applyAnchoredZoom(to: zoomScale + 0.25, anchor: nil)
                            } label: {
                                Image(systemName: "plus.magnifyingglass")
                            }
                            .help("Zoom In (+)")
                        }
                        .buttonStyle(.bordered)

                        Divider().frame(height: 18)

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
                                if isCroppingMode {
                                    resetZoomAndPan(animate: false)
                                }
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
                                resetZoomAndPan(animate: false)
                                isCroppingMode = false
                                cropStartNorm = nil
                                cropEndNorm = nil
                                statusBanner = "Restored original"
                            }
                            .disabled(baseCGImage == nil)
                        }
                        .buttonStyle(.bordered)
                    }
                    .frame(maxWidth: .infinity, alignment: .center)
                }

                Button {
                    saveCopy(suggestedName: item.title)
                } label: {
                    Label("Save Copy", systemImage: "square.and.arrow.down")
                }
                .buttonStyle(.borderedProminent)
                .tint(ThemeColors.accentCyan)
                .fixedSize(horizontal: true, vertical: false)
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
            .padding(.top, isStandaloneWindow ? 4 : 8)
            .padding(.bottom, 8)
            .background(ThemeColors.panelElevated)

            Divider().background(Color.white.opacity(0.08))

            // Centered Canvas with Pinch/Scroll Zoom & Prev/Next Floating Arrows
            ZStack {
                Color.black.opacity(0.90)

                if let cg = workingCGImage {
                    let nsImg = NSImage(cgImage: cg, size: NSSize(width: cg.width, height: cg.height))
                    GeometryReader { outerGeo in
                        let fit = lightboxFitSize(cg: cg, viewport: outerGeo.size)
                        let scaledW = fit.width * zoomScale
                        let scaledH = fit.height * zoomScale

                        ZStack(alignment: .center) {
                            ZStack {
                                Image(nsImage: nsImg)
                                    .resizable()
                                    .scaledToFit()
                                    .frame(width: scaledW, height: scaledH)

                                if let rect = currentNormalizedCropRect {
                                    Rectangle()
                                        .fill(ThemeColors.accentCyan.opacity(0.18))
                                        .overlay(Rectangle().stroke(ThemeColors.accentCyan, lineWidth: 2))
                                        .frame(width: rect.width * scaledW, height: rect.height * scaledH)
                                        .position(
                                            x: (rect.minX + rect.width / 2) * scaledW,
                                            y: (rect.minY + rect.height / 2) * scaledH
                                        )
                                }
                            }
                            .frame(width: scaledW, height: scaledH)
                            .contentShape(Rectangle())
                            .gesture(
                                DragGesture(minimumDistance: 2)
                                    .onChanged { val in
                                        guard isCroppingMode, scaledW > 0, scaledH > 0 else { return }
                                        if cropStartNorm == nil {
                                            cropStartNorm = CGPoint(
                                                x: max(0, min(1, val.startLocation.x / scaledW)),
                                                y: max(0, min(1, val.startLocation.y / scaledH))
                                            )
                                        }
                                        cropEndNorm = CGPoint(
                                            x: max(0, min(1, val.location.x / scaledW)),
                                            y: max(0, min(1, val.location.y / scaledH))
                                        )
                                    },
                                including: isCroppingMode ? .all : .none
                            )
                            .offset(x: panOffset.width, y: panOffset.height)
                        }
                        .frame(width: outerGeo.size.width, height: outerGeo.size.height, alignment: .center)
                        .contentShape(Rectangle())
                        .clipped()
                        .onAppear {
                            viewportSize = outerGeo.size
                            panOffset = clampPan(panOffset, scale: zoomScale, cg: cg, viewport: outerGeo.size)
                        }
                        .onChange(of: outerGeo.size) { _, newSize in
                            viewportSize = newSize
                            panOffset = clampPan(panOffset, scale: zoomScale, cg: cg, viewport: newSize)
                        }
                        .onContinuousHover(coordinateSpace: .local) { phase in
                            switch phase {
                            case .active(let pt):
                                lastHoverLocation = pt
                            case .ended:
                                lastHoverLocation = nil
                            }
                        }
                        .onTapGesture(count: 2, coordinateSpace: .local) { location in
                            guard !isCroppingMode else { return }
                            handleDoubleClickZoom(at: location)
                        }
                        .gesture(
                            DragGesture(minimumDistance: 3)
                                .onChanged { val in
                                    guard !isCroppingMode else { return }
                                    let base = dragStartPan ?? panOffset
                                    if dragStartPan == nil { dragStartPan = base }
                                    let candidate = CGSize(
                                        width: base.width + val.translation.width,
                                        height: base.height + val.translation.height
                                    )
                                    panOffset = clampPan(candidate, scale: zoomScale, cg: cg, viewport: outerGeo.size)
                                }
                                .onEnded { _ in
                                    dragStartPan = nil
                                },
                            including: isCroppingMode ? .none : .all
                        )
                        .simultaneousGesture(
                            MagnificationGesture()
                                .onChanged { val in
                                    guard !isCroppingMode else { return }
                                    let next = max(0.25, min(6.0, gestureBaseZoom * val))
                                    applyAnchoredZoom(to: next, anchor: lastHoverLocation, updateBase: false)
                                }
                                .onEnded { _ in
                                    gestureBaseZoom = zoomScale
                                }
                        )
                    }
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

    private func lightboxFitSize(cg: CGImage, viewport: CGSize) -> CGSize {
        let availW = max(120, viewport.width - 120)
        let availH = max(120, viewport.height - 32)
        let imgAspect = CGFloat(cg.width) / max(1, CGFloat(cg.height))
        let boxAspect = availW / availH
        let fitW = imgAspect > boxAspect ? availW : (availH * imgAspect)
        let fitH = imgAspect > boxAspect ? (availW / imgAspect) : availH
        return CGSize(width: fitW, height: fitH)
    }

    private func clampPan(_ pan: CGSize, scale: CGFloat, cg: CGImage, viewport: CGSize) -> CGSize {
        guard viewport.width > 0, viewport.height > 0 else { return .zero }
        let fit = lightboxFitSize(cg: cg, viewport: viewport)
        let maxX = max(0, (fit.width * scale - viewport.width) / 2)
        let maxY = max(0, (fit.height * scale - viewport.height) / 2)
        return CGSize(
            width: max(-maxX, min(maxX, pan.width)),
            height: max(-maxY, min(maxY, pan.height))
        )
    }

    private func resetZoomAndPan(animate: Bool) {
        dragStartPan = nil
        let apply = {
            zoomScale = 1.0
            gestureBaseZoom = 1.0
            panOffset = .zero
        }
        if animate {
            withAnimation(.easeInOut(duration: 0.18), apply)
        } else {
            apply()
        }
    }

    private func applyAnchoredZoom(to targetScale: CGFloat, anchor: CGPoint?, animate: Bool = false, updateBase: Bool = true) {
        let s1 = zoomScale
        let s2 = max(0.25, min(6.0, targetScale))
        guard let cg = workingCGImage, viewportSize.width > 0, viewportSize.height > 0 else {
            zoomScale = s2
            if updateBase { gestureBaseZoom = s2 }
            if s2 <= 1.0 { panOffset = .zero }
            return
        }
        let cx = viewportSize.width / 2
        let cy = viewportSize.height / 2
        let p = anchor ?? CGPoint(x: cx, y: cy)
        let ux = p.x - cx
        let uy = p.y - cy
        let ratio = s2 / max(0.01, s1)
        let rawPan = CGSize(
            width: ux - (ux - panOffset.width) * ratio,
            height: uy - (uy - panOffset.height) * ratio
        )
        let clamped = clampPan(rawPan, scale: s2, cg: cg, viewport: viewportSize)
        let apply = {
            zoomScale = s2
            if updateBase { gestureBaseZoom = s2 }
            panOffset = clamped
        }
        if animate {
            withAnimation(.easeInOut(duration: 0.18), apply)
        } else {
            apply()
        }
    }

    private func handleDoubleClickZoom(at location: CGPoint) {
        guard let cg = workingCGImage, viewportSize.width > 0, viewportSize.height > 0 else { return }
        if zoomScale > 1.15 {
            resetZoomAndPan(animate: true)
            return
        }
        let s1 = max(0.01, zoomScale)
        let s2: CGFloat = 2.5
        let ux = location.x - viewportSize.width / 2
        let uy = location.y - viewportSize.height / 2
        let imgX = (ux - panOffset.width) / s1
        let imgY = (uy - panOffset.height) / s1
        let rawPan = CGSize(width: -imgX * s2, height: -imgY * s2)
        let clamped = clampPan(rawPan, scale: s2, cg: cg, viewport: viewportSize)
        withAnimation(.easeInOut(duration: 0.18)) {
            zoomScale = s2
            gestureBaseZoom = s2
            panOffset = clamped
        }
    }

    private func openLightbox(at index: Int, in items: [PrismPhotoItemMac]) {
        guard items.indices.contains(index) else { return }
        let target = items[index]
        baseCGImage = nil
        workingCGImage = nil
        activeLoadedByteSize = target.fileSizeBytes
        resetZoomAndPan(animate: false)
        isCroppingMode = false
        cropStartNorm = nil
        cropEndNorm = nil
        statusBanner = nil
        activeLightboxItemId = target.id

        Task {
            isLoadingFullImage = true
            let result = await loadFullCGImage(for: target)
            await MainActor.run {
                if self.activeLightboxItemId == target.id {
                    self.baseCGImage = result.cg
                    self.workingCGImage = result.cg
                    self.activeLoadedByteSize = result.byteSize ?? target.fileSizeBytes
                    self.isLoadingFullImage = false
                    if target.vaultClip != nil && result.didDownload {
                        PrismThumbnailCacheMac.shared.remove(forKey: target.id)
                        self.thumbRefreshToken += 1
                    }
                }
            }
        }
    }

    private func closeLightbox() {
        activeLightboxItemId = nil
        baseCGImage = nil
        workingCGImage = nil
        resetZoomAndPan(animate: false)
        isCroppingMode = false
        cropStartNorm = nil
        cropEndNorm = nil
    }

    private func loadFullCGImage(for item: PrismPhotoItemMac) async -> (cg: CGImage?, byteSize: Int64?, didDownload: Bool) {
        var data: Data? = nil
        var didDownload = false
        if let url = item.localURL {
            data = try? Data(contentsOf: url)
        } else if let clip = item.vaultClip {
            if let downloaded = try? await PrismAttachmentManager.shared.downloadClipImage(for: clip) {
                data = try? Data(contentsOf: downloaded)
                didDownload = (data != nil)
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
            return (nil, nil, didDownload)
        }
        return (cg, Int64(data.count), didDownload)
    }

    private func applyRotate(clockwise: Bool) {
        guard let cg = workingCGImage, let rotated = PrismCGImageTransforms.rotate(cg, clockwise: clockwise) else { return }
        workingCGImage = rotated
        resetZoomAndPan(animate: false)
        cropStartNorm = nil
        cropEndNorm = nil
        statusBanner = clockwise ? "Rotated +90°" : "Rotated -90°"
    }

    private func applyFlip(horizontal: Bool) {
        guard let cg = workingCGImage, let flipped = PrismCGImageTransforms.flip(cg, horizontal: horizontal) else { return }
        workingCGImage = flipped
        resetZoomAndPan(animate: false)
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
        resetZoomAndPan(animate: false)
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
        folderWatcher.stop()
        isSecurityScopedAccessActive = url.startAccessingSecurityScopedResource()
        localFolderURL = url
        scanLocalFolder(url, preserveCache: false)
        folderWatcher.watch(url: url) {
            scanLocalFolder(url, preserveCache: true)
        }
    }

    private func releaseLocalFolderSecurityScope() {
        if isSecurityScopedAccessActive, let url = localFolderURL {
            url.stopAccessingSecurityScopedResource()
        }
        isSecurityScopedAccessActive = false
    }

    private func scanLocalFolder(_ folderURL: URL, preserveCache: Bool) {
        if !preserveCache {
            isScanningLocal = true
            PrismThumbnailCacheMac.shared.clear()
        }
        let existingKeys = Set(localItems.map(\.id))
        let existingMtimes = Dictionary(uniqueKeysWithValues: localItems.map { ($0.id, $0.modifiedAt) })
        Task.detached(priority: .userInitiated) {
            let fm = FileManager.default
            let keys: [URLResourceKey] = [.isRegularFileKey, .fileSizeKey, .contentModificationDateKey, .nameKey]
            let contents = (try? fm.contentsOfDirectory(at: folderURL, includingPropertiesForKeys: keys, options: [.skipsHiddenFiles])) ?? []
            var found: [PrismPhotoItemMac] = []
            var changedKeys: [String] = []
            for fileUrl in contents {
                guard PrismPhotoFileSupport.isSupportedImageURL(fileUrl) else { continue }
                let vals = try? fileUrl.resourceValues(forKeys: Set(keys))
                guard vals?.isRegularFile == true else { continue }
                let itemId = "local:\(fileUrl.path)"
                let mtime = vals?.contentModificationDate ?? Date.distantPast
                if preserveCache, let prev = existingMtimes[itemId], prev != mtime {
                    changedKeys.append(itemId)
                }
                let dims = PrismThumbnailCacheMac.readImageDimensions(url: fileUrl)
                found.append(PrismPhotoItemMac(
                    id: itemId,
                    title: vals?.name ?? fileUrl.lastPathComponent,
                    sourceLabel: folderURL.lastPathComponent,
                    modifiedAt: mtime,
                    fileSizeBytes: vals?.fileSize.map { Int64($0) },
                    width: dims.map { Int($0.width) },
                    height: dims.map { Int($0.height) },
                    localURL: fileUrl,
                    remoteURL: nil,
                    vaultClip: nil
                ))
            }
            let newKeys = Set(found.map(\.id))
            let removedKeys = existingKeys.subtracting(newKeys)
            await MainActor.run {
                for key in removedKeys { PrismThumbnailCacheMac.shared.remove(forKey: key) }
                for key in changedKeys { PrismThumbnailCacheMac.shared.remove(forKey: key) }
                self.localItems = found
                self.isScanningLocal = false
                if !changedKeys.isEmpty {
                    self.thumbRefreshToken += 1
                }
            }
        }
    }

    // MARK: - Keyboard & Mouse-Wheel Navigation (Lightbox)

    private func installEventMonitor() {
        guard eventMonitor == nil else { return }
        eventMonitor = NSEvent.addLocalMonitorForEvents(matching: [.keyDown, .scrollWheel]) { event in
            guard let idx = activeLightboxIndex else { return event }
            if event.type == .scrollWheel {
                guard event.window == nil || event.window == NSApp.keyWindow else { return event }
                let isMouseWheel = !event.hasPreciseScrollingDeltas
                let hasModifier = !event.modifierFlags.intersection([.command, .control, .option]).isEmpty
                if isMouseWheel || hasModifier {
                    let delta = event.scrollingDeltaY
                    guard abs(delta) > 0.01 else { return event }
                    let factor: CGFloat = delta > 0 ? 1.10 : 0.91
                    applyAnchoredZoom(to: zoomScale * factor, anchor: lastHoverLocation)
                    return nil
                }
                if event.hasPreciseScrollingDeltas, zoomScale > 1.01, lastHoverLocation != nil, let cg = workingCGImage {
                    let dx = event.scrollingDeltaX
                    let dy = event.scrollingDeltaY
                    guard abs(dx) > 0.01 || abs(dy) > 0.01 else { return event }
                    panOffset = clampPan(
                        CGSize(width: panOffset.width + dx, height: panOffset.height + dy),
                        scale: zoomScale,
                        cg: cg,
                        viewport: viewportSize
                    )
                    return nil
                }
                return event
            }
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
                    applyAnchoredZoom(to: zoomScale + 0.25, anchor: nil)
                    return nil
                case "-":
                    applyAnchoredZoom(to: zoomScale - 0.25, anchor: nil)
                    return nil
                case "0":
                    resetZoomAndPan(animate: true)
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

    private func removeEventMonitor() {
        if let monitor = eventMonitor {
            NSEvent.removeMonitor(monitor)
            eventMonitor = nil
        }
    }
}
