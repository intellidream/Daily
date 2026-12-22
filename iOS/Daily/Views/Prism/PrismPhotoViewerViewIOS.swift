import SwiftUI
import UIKit
import ImageIO
import UniformTypeIdentifiers
import DailyCore

// MARK: - Shared UIImage Ephemeral Editing Helpers (iOS)

public enum PrismUIImageTransforms {
    public static func normalizeOrientation(_ image: UIImage) -> UIImage {
        guard image.imageOrientation != .up else { return image }
        let format = UIGraphicsImageRendererFormat()
        format.scale = 1
        return UIGraphicsImageRenderer(size: image.size, format: format).image { _ in
            image.draw(in: CGRect(origin: .zero, size: image.size))
        }
    }

    public static func rotate(_ image: UIImage, clockwise: Bool) -> UIImage {
        let newSize = CGSize(width: image.size.height, height: image.size.width)
        let format = UIGraphicsImageRendererFormat()
        format.scale = 1
        return UIGraphicsImageRenderer(size: newSize, format: format).image { ctx in
            ctx.cgContext.translateBy(x: newSize.width / 2, y: newSize.height / 2)
            ctx.cgContext.rotate(by: clockwise ? .pi / 2 : -.pi / 2)
            image.draw(in: CGRect(x: -image.size.width / 2, y: -image.size.height / 2, width: image.size.width, height: image.size.height))
        }
    }

    public static func flip(_ image: UIImage, horizontal: Bool) -> UIImage {
        let format = UIGraphicsImageRendererFormat()
        format.scale = 1
        return UIGraphicsImageRenderer(size: image.size, format: format).image { ctx in
            if horizontal {
                ctx.cgContext.translateBy(x: image.size.width, y: 0)
                ctx.cgContext.scaleBy(x: -1, y: 1)
            } else {
                ctx.cgContext.translateBy(x: 0, y: image.size.height)
                ctx.cgContext.scaleBy(x: 1, y: -1)
            }
            image.draw(in: CGRect(origin: .zero, size: image.size))
        }
    }

    public static func crop(_ image: UIImage, normalizedRect rect: CGRect) -> UIImage? {
        guard let cg = image.cgImage else { return nil }
        let pxRect = CGRect(
            x: rect.minX * CGFloat(cg.width),
            y: rect.minY * CGFloat(cg.height),
            width: max(8, rect.width * CGFloat(cg.width)),
            height: max(8, rect.height * CGFloat(cg.height))
        ).integral
        guard let cropped = cg.cropping(to: pxRect) else { return nil }
        return UIImage(cgImage: cropped, scale: 1, orientation: .up)
    }

    @MainActor
    public static func presentShareOrSaveCopy(items: [Any]) {
        guard let scene = UIApplication.shared.connectedScenes
            .compactMap({ $0 as? UIWindowScene })
            .first(where: { $0.activationState == .foregroundActive }) ?? (UIApplication.shared.connectedScenes.first as? UIWindowScene),
              var topVC = scene.windows.first(where: { $0.isKeyWindow })?.rootViewController ?? scene.windows.first?.rootViewController else { return }
        while let presented = topVC.presentedViewController {
            topVC = presented
        }
        let ac = UIActivityViewController(activityItems: items, applicationActivities: nil)
        if let pop = ac.popoverPresentationController {
            pop.sourceView = topVC.view
            pop.sourceRect = CGRect(x: topVC.view.bounds.midX, y: topVC.view.bounds.midY, width: 1, height: 1)
            pop.permittedArrowDirections = []
        }
        topVC.present(ac, animated: true)
    }
}

// MARK: - Memory-Bounded Thumbnail Cache (max 90 images / 30 MB)

public final class PrismThumbnailCacheIOS: @unchecked Sendable {
    public static let shared = PrismThumbnailCacheIOS()
    private let cache = NSCache<NSString, UIImage>()

    private init() {
        cache.countLimit = 90
        cache.totalCostLimit = 30 * 1024 * 1024
    }

    public func image(forKey key: String) -> UIImage? {
        cache.object(forKey: key as NSString)
    }

    public func set(_ image: UIImage, forKey key: String) {
        let estBytes = Int(image.size.width * image.size.height * 4)
        cache.setObject(image, forKey: key as NSString, cost: max(1024, estBytes))
    }

    public func clear() {
        cache.removeAllObjects()
    }

    public static func decodeDownsampled(url: URL, maxPixel: Int = 320) -> UIImage? {
        guard let source = CGImageSourceCreateWithURL(url as CFURL, nil) else { return nil }
        return decodeThumbnail(from: source, maxPixel: maxPixel)
    }

    public static func decodeDownsampled(data: Data, maxPixel: Int = 320) -> UIImage? {
        guard let source = CGImageSourceCreateWithData(data as CFData, nil) else { return nil }
        return decodeThumbnail(from: source, maxPixel: maxPixel)
    }

    private static func decodeThumbnail(from source: CGImageSource, maxPixel: Int) -> UIImage? {
        let opts: [CFString: Any] = [
            kCGImageSourceCreateThumbnailFromImageAlways: true,
            kCGImageSourceCreateThumbnailWithTransform: true,
            kCGImageSourceShouldCacheImmediately: true,
            kCGImageSourceThumbnailMaxPixelSize: maxPixel
        ]
        guard let cg = CGImageSourceCreateThumbnailAtIndex(source, 0, opts as CFDictionary) else { return nil }
        return UIImage(cgImage: cg)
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

// MARK: - Local Folder Picker (`UIDocumentPickerViewController`)

private struct PrismLocalFolderPickerIOS: UIViewControllerRepresentable {
    let onPicked: (URL) -> Void

    func makeCoordinator() -> Coordinator {
        Coordinator(onPicked: onPicked)
    }

    func makeUIViewController(context: Context) -> UIDocumentPickerViewController {
        let picker = UIDocumentPickerViewController(forOpeningContentTypes: [.folder])
        picker.allowsMultipleSelection = false
        picker.delegate = context.coordinator
        return picker
    }

    func updateUIViewController(_ uiViewController: UIDocumentPickerViewController, context: Context) {}

    final class Coordinator: NSObject, UIDocumentPickerDelegate {
        let onPicked: (URL) -> Void
        init(onPicked: @escaping (URL) -> Void) { self.onPicked = onPicked }

        func documentPicker(_ controller: UIDocumentPickerViewController, didPickDocumentsAt urls: [URL]) {
            if let url = urls.first {
                onPicked(url)
            }
        }
    }
}

// MARK: - Unified Photo Item (iOS)

public struct PrismPhotoItemIOS: Identifiable, Hashable, Sendable {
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
        if let w = width, let h = height, w > 0, h > 0 { return "\(w) × \(h)" }
        return "—"
    }

    public var sizeText: String {
        guard let fileSizeBytes else { return "—" }
        return PrismPhotoFileSupport.formatByteCount(fileSizeBytes)
    }

    public static func == (lhs: PrismPhotoItemIOS, rhs: PrismPhotoItemIOS) -> Bool {
        lhs.id == rhs.id && lhs.modifiedAt == rhs.modifiedAt && lhs.title == rhs.title
    }

    public func hash(into hasher: inout Hasher) {
        hasher.combine(id)
    }
}

private struct PrismPhotoThumbIOS: View {
    let item: PrismPhotoItemIOS
    let contentMode: ContentMode
    @State private var image: UIImage? = nil

    var body: some View {
        Color.white.opacity(0.04)
            .overlay {
                if let image {
                    GeometryReader { geo in
                        Image(uiImage: image)
                            .resizable()
                            .aspectRatio(contentMode: contentMode)
                            .frame(width: geo.size.width, height: geo.size.height)
                            .clipped()
                    }
                } else {
                    Image(systemName: "photo")
                        .font(.system(size: 16, weight: .light))
                        .foregroundColor(.white.opacity(0.28))
                }
            }
            .clipped()
            .task(id: item.id) {
                if let cached = PrismThumbnailCacheIOS.shared.image(forKey: item.id) {
                    image = cached
                    return
                }
                let allowCloudDownload = !PrismStore.shared.isLocalOnlyMode
                let loaded = await Task.detached(priority: .utility) { () -> UIImage? in
                    if let url = item.localURL {
                        return PrismThumbnailCacheIOS.decodeDownsampled(url: url, maxPixel: 320)
                    }
                    if let clip = item.vaultClip {
                        if let cachedFile = PrismAttachmentManager.shared.existingLocalFileURL(for: clip) {
                            return PrismThumbnailCacheIOS.decodeDownsampled(url: cachedFile, maxPixel: 320)
                        }
                        if allowCloudDownload,
                           item.remoteURL == nil,
                           !(clip.storagePath ?? "").isEmpty,
                           let downloaded = try? await PrismAttachmentManager.shared.downloadClipImage(for: clip) {
                            return PrismThumbnailCacheIOS.decodeDownsampled(url: downloaded, maxPixel: 320)
                        }
                    }
                    if let remoteStr = item.remoteURL, let url = URL(string: remoteStr),
                       ["http", "https"].contains((url.scheme ?? "").lowercased()) {
                        var req = URLRequest(url: url, cachePolicy: .returnCacheDataElseLoad, timeoutInterval: 12)
                        req.setValue("Mozilla/5.0 (iPhone; CPU iPhone OS 18_0 like Mac OS X)", forHTTPHeaderField: "User-Agent")
                        if let (data, _) = try? await URLSession.shared.data(for: req) {
                            return PrismThumbnailCacheIOS.decodeDownsampled(data: data, maxPixel: 320)
                        }
                    }
                    return nil
                }.value
                if let loaded {
                    PrismThumbnailCacheIOS.shared.set(loaded, forKey: item.id)
                    await MainActor.run { self.image = loaded }
                }
            }
    }
}

// MARK: - Main Photo Viewer Module (iOS & Foldables)

public struct PrismPhotoViewerViewIOS: View {
    public let showBackToBrowserButton: Bool
    public let onBackToBrowser: (() -> Void)?

    @ObservedObject private var prismStore = PrismStore.shared

    @State private var sourceMode: PrismPhotoSourceMode = .vault
    @State private var selectedVaultFolderScope: String = "all"
    @State private var localFolderURL: URL? = nil
    @State private var isSecurityScopedAccessActive: Bool = false
    @State private var localItems: [PrismPhotoItemIOS] = []
    @State private var isScanningLocal: Bool = false
    @State private var showFolderPicker: Bool = false

    @State private var viewMode: PrismPhotoViewMode = .thumbnails
    @State private var sortOption: PrismPhotoSortOption = .dateNewest
    @State private var searchQuery: String = ""
    @State private var showInfoBar: Bool = true

    // Full-Window Lightbox State
    @State private var activeLightboxIndex: Int? = nil
    @State private var baseImage: UIImage? = nil
    @State private var workingImage: UIImage? = nil
    @State private var activeLoadedByteSize: Int64? = nil
    @State private var isLoadingFullImage: Bool = false
    @State private var zoomScale: CGFloat = 1.0
    @State private var gestureBaseZoom: CGFloat = 1.0
    @State private var panOffset: CGSize = .zero
    @State private var dragStartPan: CGSize? = nil
    @State private var viewportSize: CGSize = .zero
    @State private var isCropping: Bool = false
    @State private var cropStartNorm: CGPoint? = nil
    @State private var cropEndNorm: CGPoint? = nil
    @State private var statusBanner: String? = nil

    public init(showBackToBrowserButton: Bool = false, onBackToBrowser: (() -> Void)? = nil) {
        self.showBackToBrowserButton = showBackToBrowserButton
        self.onBackToBrowser = onBackToBrowser
    }

    private var vaultPhotoItems: [PrismPhotoItemIOS] {
        let filteredClips = prismStore.clips.filter { clip in
            let isPhoto = (clip.clipType == .image) || (clip.resolvedLinkThumbnailUrl != nil)
            guard isPhoto else { return false }
            switch selectedVaultFolderScope {
            case "all": return true
            case "unfiled": return clip.folderId == nil
            default: return clip.folderId?.uuidString == selectedVaultFolderScope
            }
        }
        return filteredClips.map { clip in
            let cachedUrl = PrismAttachmentManager.shared.existingLocalFileURL(for: clip)
            var fileSize: Int64? = nil
            if let cachedUrl, let attrs = try? FileManager.default.attributesOfItem(atPath: cachedUrl.path),
               let sz = attrs[.size] as? Int64 {
                fileSize = sz
            }
            let folderName = clip.folderId.flatMap { prismStore.folder(by: $0)?.name } ?? "Unfiled"
            return PrismPhotoItemIOS(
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

    private var displayedItems: [PrismPhotoItemIOS] {
        let raw = (sourceMode == .vault) ? vaultPhotoItems : localItems
        let q = searchQuery.trimmingCharacters(in: .whitespacesAndNewlines).lowercased()
        let filtered = q.isEmpty ? raw : raw.filter {
            $0.title.lowercased().contains(q) || $0.sourceLabel.lowercased().contains(q)
        }
        switch sortOption {
        case .dateNewest: return filtered.sorted { $0.modifiedAt > $1.modifiedAt }
        case .dateOldest: return filtered.sorted { $0.modifiedAt < $1.modifiedAt }
        case .nameAsc: return filtered.sorted { $0.title.localizedCaseInsensitiveCompare($1.title) == .orderedAscending }
        case .nameDesc: return filtered.sorted { $0.title.localizedCaseInsensitiveCompare($1.title) == .orderedDescending }
        case .sizeLargest: return filtered.sorted { ($0.fileSizeBytes ?? -1) > ($1.fileSizeBytes ?? -1) }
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
        .sheet(isPresented: $showFolderPicker) {
            PrismLocalFolderPickerIOS { pickedUrl in
                releaseLocalFolderSecurityScope()
                isSecurityScopedAccessActive = pickedUrl.startAccessingSecurityScopedResource()
                localFolderURL = pickedUrl
                scanLocalFolder(pickedUrl)
            }
        }
        .onDisappear {
            releaseLocalFolderSecurityScope()
            baseImage = nil
            workingImage = nil
        }
    }

    // MARK: - Browse Toolbar

    private var browseToolbar: some View {
        VStack(spacing: 8) {
            ScrollView(.horizontal, showsIndicators: false) {
                HStack(spacing: 8) {
                    if showBackToBrowserButton, let onBackToBrowser {
                        Button(action: onBackToBrowser) {
                            HStack(spacing: 4) {
                                Image(systemName: "chevron.left")
                                    .font(.system(size: 10.5, weight: .bold))
                                Text("Browser")
                                    .font(.system(size: 11.5, weight: .semibold))
                                    .lineLimit(1)
                            }
                            .foregroundColor(.black)
                            .padding(.horizontal, 10)
                            .padding(.vertical, 6)
                            .background(ThemeColors.accentCyan, in: Capsule())
                        }
                        .buttonStyle(.plain)
                        .fixedSize(horizontal: true, vertical: false)
                    }

                    Picker("", selection: $sourceMode) {
                        ForEach(PrismPhotoSourceMode.allCases) { mode in
                            Text(mode.rawValue).tag(mode)
                        }
                    }
                    .labelsHidden()
                    .pickerStyle(.segmented)
                    .frame(width: 170)
                    .fixedSize(horizontal: true, vertical: false)

                    if sourceMode == .vault {
                        Menu {
                            Button("All Photos") { selectedVaultFolderScope = "all" }
                            Button("Unfiled") { selectedVaultFolderScope = "unfiled" }
                            Divider()
                            ForEach(prismStore.folders) { folder in
                                Button(folder.name) { selectedVaultFolderScope = folder.id.uuidString }
                            }
                        } label: {
                            let label: String = {
                                if selectedVaultFolderScope == "all" { return "All Photos" }
                                if selectedVaultFolderScope == "unfiled" { return "Unfiled" }
                                return prismStore.folders.first(where: { $0.id.uuidString == selectedVaultFolderScope })?.name ?? "Folder"
                            }()
                            HStack(spacing: 4) {
                                Image(systemName: "folder")
                                    .font(.system(size: 10.5, weight: .semibold))
                                Text(label)
                                    .font(.system(size: 11.5, weight: .semibold))
                                    .lineLimit(1)
                            }
                            .foregroundColor(.white)
                            .padding(.horizontal, 10)
                            .padding(.vertical, 6)
                            .background(Color.white.opacity(0.08), in: Capsule())
                            .fixedSize(horizontal: true, vertical: false)
                        }
                    } else {
                        Button {
                            showFolderPicker = true
                        } label: {
                            HStack(spacing: 4) {
                                Image(systemName: "folder.badge.plus")
                                    .font(.system(size: 10.5, weight: .semibold))
                                Text(localFolderURL?.lastPathComponent ?? "Choose Folder")
                                    .font(.system(size: 11.5, weight: .semibold))
                                    .lineLimit(1)
                            }
                            .foregroundColor(.white)
                            .padding(.horizontal, 10)
                            .padding(.vertical, 6)
                            .background(Color.white.opacity(0.08), in: Capsule())
                            .fixedSize(horizontal: true, vertical: false)
                        }
                        .buttonStyle(.plain)
                    }

                    Menu {
                        ForEach(PrismPhotoSortOption.allCases) { opt in
                            Button {
                                sortOption = opt
                            } label: {
                                Label(opt.rawValue, systemImage: sortOption == opt ? "checkmark" : "")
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
                        .foregroundColor(.white)
                        .padding(.horizontal, 10)
                        .padding(.vertical, 6)
                        .background(Color.white.opacity(0.08), in: Capsule())
                        .fixedSize(horizontal: true, vertical: false)
                    }

                    HStack(spacing: 2) {
                        ForEach(PrismPhotoViewMode.allCases) { mode in
                            Button {
                                viewMode = mode
                            } label: {
                                Image(systemName: mode.iconName)
                                    .font(.system(size: 11.5, weight: .semibold))
                                    .foregroundColor(viewMode == mode ? .black : .white.opacity(0.82))
                                    .frame(width: 28, height: 24)
                                    .background(viewMode == mode ? ThemeColors.accentCyan : Color.clear, in: RoundedRectangle(cornerRadius: 6))
                            }
                            .buttonStyle(.plain)
                        }
                    }
                    .padding(2)
                    .background(Color.white.opacity(0.07), in: RoundedRectangle(cornerRadius: 8))
                }
                .padding(.horizontal, 12)
            }

            HStack(spacing: 8) {
                HStack(spacing: 5) {
                    Image(systemName: "magnifyingglass")
                        .font(.system(size: 11))
                        .foregroundColor(.white.opacity(0.45))
                    TextField("Filter photos…", text: $searchQuery)
                        .font(.system(size: 12))
                        .foregroundColor(.white)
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
                .background(Color.white.opacity(0.06), in: Capsule())

                Text("\(displayedItems.count)")
                    .font(.system(size: 11, weight: .bold).monospacedDigit())
                    .foregroundColor(ThemeColors.accentCyan)
                    .padding(.horizontal, 8)
                    .padding(.vertical, 4)
                    .background(ThemeColors.accentCyan.opacity(0.14), in: Capsule())

                if isScanningLocal {
                    ProgressView().scaleEffect(0.75)
                }
            }
            .padding(.horizontal, 12)
        }
        .padding(.vertical, 8)
        .background(ThemeColors.panelElevated.opacity(0.88))
    }

    // MARK: - Browse Body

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
                Text("Open photos stored locally on your device with zero cloud egress.")
                    .font(.system(size: 12.5))
                    .foregroundColor(ThemeColors.fgMutedDark)
                    .multilineTextAlignment(.center)
                Button { showFolderPicker = true } label: {
                    Label("Choose Folder", systemImage: "folder.badge.plus")
                }
                .buttonStyle(.borderedProminent)
                .tint(ThemeColors.accentCyan)
            }
            .padding(24)
            .frame(maxWidth: .infinity, maxHeight: .infinity)
        } else if items.isEmpty {
            VStack(spacing: 10) {
                Image(systemName: "photo.on.rectangle.angled")
                    .font(.system(size: 32))
                    .foregroundColor(.white.opacity(0.3))
                Text("No Photos Found")
                    .font(.system(size: 15, weight: .semibold))
                    .foregroundColor(.white)
            }
            .frame(maxWidth: .infinity, maxHeight: .infinity)
        } else {
            switch viewMode {
            case .thumbnails:
                ScrollView(.vertical, showsIndicators: true) {
                    LazyVGrid(
                        columns: [GridItem(.adaptive(minimum: 118, maximum: 164), spacing: 10)],
                        spacing: 10
                    ) {
                        ForEach(Array(items.enumerated()), id: \.element.id) { index, item in
                            Button { openLightbox(at: index, in: items) } label: {
                                VStack(alignment: .leading, spacing: 5) {
                                    PrismPhotoThumbIOS(item: item, contentMode: .fill)
                                        .frame(maxWidth: .infinity)
                                        .frame(height: 104)
                                        .clipShape(RoundedRectangle(cornerRadius: 9, style: .continuous))
                                    Text(item.title)
                                        .font(.system(size: 10.5, weight: .semibold))
                                        .foregroundColor(.white)
                                        .lineLimit(1)
                                }
                                .padding(6)
                                .frame(maxWidth: .infinity, alignment: .leading)
                                .background(Color.white.opacity(0.05), in: RoundedRectangle(cornerRadius: 11, style: .continuous))
                                .clipped()
                                .contentShape(RoundedRectangle(cornerRadius: 11, style: .continuous))
                            }
                            .buttonStyle(.plain)
                        }
                    }
                    .padding(12)
                }

            case .list:
                ScrollView(.vertical, showsIndicators: true) {
                    LazyVStack(spacing: 6) {
                        ForEach(Array(items.enumerated()), id: \.element.id) { index, item in
                            Button { openLightbox(at: index, in: items) } label: {
                                HStack(spacing: 10) {
                                    PrismPhotoThumbIOS(item: item, contentMode: .fill)
                                        .frame(width: 48, height: 48)
                                        .clipShape(RoundedRectangle(cornerRadius: 8))
                                    VStack(alignment: .leading, spacing: 2) {
                                        Text(item.title)
                                            .font(.system(size: 12.5, weight: .semibold))
                                            .foregroundColor(.white)
                                            .lineLimit(1)
                                        Text("\(item.sourceLabel) · \(item.dimensionsText)")
                                            .font(.system(size: 10.5))
                                            .foregroundColor(ThemeColors.fgMutedDark)
                                            .lineLimit(1)
                                    }
                                    Spacer()
                                    Text(item.sizeText)
                                        .font(.system(size: 10.5).monospacedDigit())
                                        .foregroundColor(.white.opacity(0.55))
                                }
                                .padding(8)
                                .background(Color.white.opacity(0.045), in: RoundedRectangle(cornerRadius: 10))
                            }
                            .buttonStyle(.plain)
                        }
                    }
                    .padding(12)
                }

            case .details:
                ScrollView(.vertical, showsIndicators: true) {
                    LazyVStack(spacing: 4) {
                        ForEach(Array(items.enumerated()), id: \.element.id) { index, item in
                            Button { openLightbox(at: index, in: items) } label: {
                                HStack(spacing: 8) {
                                    PrismPhotoThumbIOS(item: item, contentMode: .fill)
                                        .frame(width: 38, height: 32)
                                        .clipShape(RoundedRectangle(cornerRadius: 5))
                                    VStack(alignment: .leading, spacing: 1) {
                                        Text(item.title)
                                            .font(.system(size: 11.5, weight: .semibold))
                                            .foregroundColor(.white)
                                            .lineLimit(1)
                                        Text(item.sourceLabel)
                                            .font(.system(size: 9.5))
                                            .foregroundColor(ThemeColors.fgMutedDark)
                                            .lineLimit(1)
                                    }
                                    Spacer(minLength: 4)
                                    VStack(alignment: .trailing, spacing: 1) {
                                        Text(item.dimensionsText)
                                            .font(.system(size: 10).monospacedDigit())
                                            .foregroundColor(.white.opacity(0.75))
                                        Text(item.sizeText)
                                            .font(.system(size: 9.5).monospacedDigit())
                                            .foregroundColor(.white.opacity(0.5))
                                    }
                                }
                                .padding(.horizontal, 10)
                                .padding(.vertical, 6)
                                .background(index.isMultiple(of: 2) ? Color.white.opacity(0.03) : Color.clear, in: RoundedRectangle(cornerRadius: 6))
                            }
                            .buttonStyle(.plain)
                        }
                    }
                    .padding(10)
                }
            }
        }
    }

    // MARK: - Full-Window Lightbox with Swipe, Pinch, Double-Tap & Ephemeral Editor

    private func fullWindowLightbox(index: Int, items: [PrismPhotoItemIOS]) -> some View {
        let item = items[index]
        let canPrev = index > 0
        let canNext = index + 1 < items.count

        return VStack(spacing: 0) {
            // Top nav bar
            HStack(spacing: 8) {
                Button { closeLightbox() } label: {
                    Label("Back", systemImage: "chevron.left")
                        .font(.system(size: 11.5, weight: .semibold))
                }
                .buttonStyle(.bordered)

                Text("\(index + 1) / \(items.count)")
                    .font(.system(size: 11.5, weight: .semibold).monospacedDigit())
                    .foregroundColor(.white.opacity(0.75))

                Spacer()

                Button { showInfoBar.toggle() } label: {
                    Image(systemName: showInfoBar ? "info.circle.fill" : "info.circle")
                }
                .buttonStyle(.bordered)

                Button { saveCopy(for: item) } label: {
                    Label("Save Copy", systemImage: "square.and.arrow.down")
                        .font(.system(size: 11.5, weight: .semibold))
                }
                .buttonStyle(.borderedProminent)
                .tint(ThemeColors.accentCyan)
                .disabled(workingImage == nil)
            }
            .padding(.horizontal, 12)
            .padding(.vertical, 8)
            .background(ThemeColors.panelElevated)

            // Main Canvas
            ZStack {
                Color.black.opacity(0.92)

                if let img = workingImage {
                    GeometryReader { geo in
                        let fit = fitSize(for: img, in: geo.size)
                        let scaledW = fit.width * zoomScale
                        let scaledH = fit.height * zoomScale

                        ZStack(alignment: .center) {
                            ZStack {
                                Image(uiImage: img)
                                    .resizable()
                                    .scaledToFit()
                                    .frame(width: scaledW, height: scaledH)

                                if let rect = currentNormalizedCropRect {
                                    Rectangle()
                                        .fill(ThemeColors.accentCyan.opacity(0.20))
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
                                        guard isCropping, scaledW > 0, scaledH > 0 else { return }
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
                                including: isCropping ? .all : .none
                            )
                            .offset(x: panOffset.width, y: panOffset.height)
                        }
                        .frame(width: geo.size.width, height: geo.size.height, alignment: .center)
                        .contentShape(Rectangle())
                        .clipped()
                        .onAppear {
                            viewportSize = geo.size
                            panOffset = clampPan(panOffset, scale: zoomScale, img: img, viewport: geo.size)
                        }
                        .onChange(of: geo.size) { _, newSize in
                            viewportSize = newSize
                            panOffset = clampPan(panOffset, scale: zoomScale, img: img, viewport: newSize)
                        }
                        .onTapGesture(count: 2, coordinateSpace: .local) { location in
                            guard !isCropping else { return }
                            handleDoubleTapZoom(at: location, img: img, viewport: geo.size)
                        }
                        .gesture(
                            DragGesture(minimumDistance: 6)
                                .onChanged { val in
                                    guard !isCropping, zoomScale > 1.05 else { return }
                                    let base = dragStartPan ?? panOffset
                                    if dragStartPan == nil { dragStartPan = base }
                                    let candidate = CGSize(
                                        width: base.width + val.translation.width,
                                        height: base.height + val.translation.height
                                    )
                                    panOffset = clampPan(candidate, scale: zoomScale, img: img, viewport: geo.size)
                                }
                                .onEnded { val in
                                    dragStartPan = nil
                                    if !isCropping && zoomScale <= 1.05 {
                                        let dx = val.translation.width
                                        if dx > 55 && canPrev {
                                            openLightbox(at: index - 1, in: items)
                                        } else if dx < -55 && canNext {
                                            openLightbox(at: index + 1, in: items)
                                        }
                                    }
                                },
                            including: isCropping ? .none : .all
                        )
                        .simultaneousGesture(
                            MagnificationGesture()
                                .onChanged { val in
                                    guard !isCropping else { return }
                                    let next = max(1.0, min(6.0, gestureBaseZoom * val))
                                    zoomScale = next
                                    panOffset = clampPan(panOffset, scale: next, img: img, viewport: geo.size)
                                }
                                .onEnded { _ in
                                    gestureBaseZoom = zoomScale
                                }
                        )
                    }
                } else if isLoadingFullImage {
                    ProgressView().tint(ThemeColors.accentCyan)
                } else {
                    Text("Unable to load photo").foregroundColor(ThemeColors.fgMutedDark)
                }

                // On-screen Prev / Next controls
                HStack {
                    Button {
                        if canPrev { openLightbox(at: index - 1, in: items) }
                    } label: {
                        Image(systemName: "chevron.left")
                            .font(.system(size: 16, weight: .bold))
                            .foregroundColor(.white.opacity(canPrev ? 0.9 : 0.22))
                            .frame(width: 34, height: 50)
                            .background(Color.black.opacity(0.45), in: RoundedRectangle(cornerRadius: 10))
                    }
                    .buttonStyle(.plain)
                    .disabled(!canPrev)
                    .padding(.leading, 8)

                    Spacer()

                    Button {
                        if canNext { openLightbox(at: index + 1, in: items) }
                    } label: {
                        Image(systemName: "chevron.right")
                            .font(.system(size: 16, weight: .bold))
                            .foregroundColor(.white.opacity(canNext ? 0.9 : 0.22))
                            .frame(width: 34, height: 50)
                            .background(Color.black.opacity(0.45), in: RoundedRectangle(cornerRadius: 10))
                    }
                    .buttonStyle(.plain)
                    .disabled(!canNext)
                    .padding(.trailing, 8)
                }
            }
            .frame(maxWidth: .infinity, maxHeight: .infinity)

            // Info bar + Editing strip
            VStack(spacing: 6) {
                if showInfoBar {
                    HStack(spacing: 10) {
                        Text(item.title)
                            .font(.system(size: 11, weight: .semibold))
                            .foregroundColor(.white)
                            .lineLimit(1)
                        if let img = workingImage, let cg = img.cgImage {
                            Text("\(cg.width)×\(cg.height)")
                                .font(.system(size: 10.5).monospacedDigit())
                                .foregroundColor(.white.opacity(0.68))
                        }
                        if let bytes = activeLoadedByteSize ?? item.fileSizeBytes {
                            Text(PrismPhotoFileSupport.formatByteCount(bytes))
                                .font(.system(size: 10.5).monospacedDigit())
                                .foregroundColor(.white.opacity(0.58))
                        }
                        Spacer()
                        if let statusBanner {
                            Text(statusBanner)
                                .font(.system(size: 10.5, weight: .semibold))
                                .foregroundColor(ThemeColors.accentCyan)
                        }
                    }
                    .padding(.horizontal, 12)
                }

                ScrollView(.horizontal, showsIndicators: false) {
                    HStack(spacing: 6) {
                        Button {
                            let next = max(1.0, zoomScale - 0.25)
                            zoomScale = next
                            gestureBaseZoom = next
                            if let img = workingImage {
                                panOffset = clampPan(panOffset, scale: next, img: img, viewport: viewportSize)
                            } else {
                                panOffset = .zero
                            }
                        } label: { Image(systemName: "minus.magnifyingglass") }
                        Button("\(Int(round(zoomScale * 100)))%") {
                            resetZoomAndPan(animate: true)
                        }
                        Button {
                            let next = min(6.0, zoomScale + 0.25)
                            zoomScale = next
                            gestureBaseZoom = next
                            if let img = workingImage {
                                panOffset = clampPan(panOffset, scale: next, img: img, viewport: viewportSize)
                            }
                        } label: { Image(systemName: "plus.magnifyingglass") }
                        Button { applyRotate(clockwise: false) } label: { Image(systemName: "rotate.left") }
                        Button { applyRotate(clockwise: true) } label: { Image(systemName: "rotate.right") }
                        Button { applyFlip(horizontal: true) } label: { Label("Flip H", systemImage: "arrow.left.and.right.righttriangle.left.righttriangle.right") }
                        Button { applyFlip(horizontal: false) } label: { Label("Flip V", systemImage: "arrow.up.and.down.righttriangle.up.righttriangle.down") }
                        Button {
                            isCropping.toggle()
                            if isCropping {
                                resetZoomAndPan(animate: false)
                            }
                            cropStartNorm = nil
                            cropEndNorm = nil
                        } label: {
                            Label(isCropping ? "Cancel" : "Crop", systemImage: "crop")
                        }
                        if let rect = currentNormalizedCropRect, rect.width > 0.04, rect.height > 0.04 {
                            Button("Apply Crop") { applyCrop(rect) }
                                .tint(Color(hex: "#10B981"))
                        }
                        Button("Reset") {
                            workingImage = baseImage
                            resetZoomAndPan(animate: false)
                            isCropping = false
                            cropStartNorm = nil
                            cropEndNorm = nil
                            statusBanner = "Restored"
                        }
                    }
                    .buttonStyle(.bordered)
                    .font(.system(size: 11.5, weight: .semibold))
                    .padding(.horizontal, 12)
                }
            }
            .padding(.vertical, 8)
            .background(ThemeColors.panelElevated)
        }
    }

    // MARK: - Actions

    private var currentNormalizedCropRect: CGRect? {
        guard isCropping, let s = cropStartNorm, let e = cropEndNorm else { return nil }
        return CGRect(x: min(s.x, e.x), y: min(s.y, e.y), width: abs(e.x - s.x), height: abs(e.y - s.y))
    }

    private func fitSize(for img: UIImage, in viewport: CGSize) -> CGSize {
        let availW = max(120, viewport.width)
        let availH = max(120, viewport.height)
        let imgAspect = img.size.width / max(1, img.size.height)
        let boxAspect = availW / availH
        let fitW = imgAspect > boxAspect ? availW : (availH * imgAspect)
        let fitH = imgAspect > boxAspect ? (availW / imgAspect) : availH
        return CGSize(width: fitW, height: fitH)
    }

    private func clampPan(_ pan: CGSize, scale: CGFloat, img: UIImage, viewport: CGSize) -> CGSize {
        guard viewport.width > 0, viewport.height > 0 else { return .zero }
        let fit = fitSize(for: img, in: viewport)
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
            withAnimation(.easeInOut(duration: 0.2), apply)
        } else {
            apply()
        }
    }

    private func handleDoubleTapZoom(at location: CGPoint, img: UIImage, viewport: CGSize) {
        guard viewport.width > 0, viewport.height > 0 else { return }
        if zoomScale > 1.15 {
            resetZoomAndPan(animate: true)
            return
        }
        let s1 = max(0.01, zoomScale)
        let s2: CGFloat = 2.5
        let ux = location.x - viewport.width / 2
        let uy = location.y - viewport.height / 2
        let imgX = (ux - panOffset.width) / s1
        let imgY = (uy - panOffset.height) / s1
        let rawPan = CGSize(width: -imgX * s2, height: -imgY * s2)
        let clamped = clampPan(rawPan, scale: s2, img: img, viewport: viewport)
        withAnimation(.easeInOut(duration: 0.2)) {
            zoomScale = s2
            gestureBaseZoom = s2
            panOffset = clamped
        }
    }

    private func openLightbox(at index: Int, in items: [PrismPhotoItemIOS]) {
        guard items.indices.contains(index) else { return }
        let target = items[index]
        baseImage = nil
        workingImage = nil
        activeLoadedByteSize = target.fileSizeBytes
        resetZoomAndPan(animate: false)
        isCropping = false
        cropStartNorm = nil
        cropEndNorm = nil
        statusBanner = nil
        activeLightboxIndex = index

        Task {
            isLoadingFullImage = true
            let result = await loadFullUIImage(for: target)
            await MainActor.run {
                if self.activeLightboxIndex == index {
                    self.baseImage = result.image
                    self.workingImage = result.image
                    self.activeLoadedByteSize = result.byteSize ?? target.fileSizeBytes
                    self.isLoadingFullImage = false
                }
            }
        }
    }

    private func closeLightbox() {
        activeLightboxIndex = nil
        baseImage = nil
        workingImage = nil
        resetZoomAndPan(animate: false)
        isCropping = false
        cropStartNorm = nil
        cropEndNorm = nil
    }

    private func loadFullUIImage(for item: PrismPhotoItemIOS) async -> (image: UIImage?, byteSize: Int64?) {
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
            req.setValue("Mozilla/5.0 (iPhone; CPU iPhone OS 18_0 like Mac OS X)", forHTTPHeaderField: "User-Agent")
            data = try? await URLSession.shared.data(for: req).0
        }
        guard let data, let ui = PrismThumbnailCacheIOS.decodeDownsampled(data: data, maxPixel: 2400) else {
            return (nil, nil)
        }
        return (PrismUIImageTransforms.normalizeOrientation(ui), Int64(data.count))
    }

    private func applyRotate(clockwise: Bool) {
        guard let img = workingImage else { return }
        workingImage = PrismUIImageTransforms.rotate(img, clockwise: clockwise)
        resetZoomAndPan(animate: false)
        cropStartNorm = nil
        cropEndNorm = nil
        statusBanner = clockwise ? "Rotated +90°" : "Rotated -90°"
    }

    private func applyFlip(horizontal: Bool) {
        guard let img = workingImage else { return }
        workingImage = PrismUIImageTransforms.flip(img, horizontal: horizontal)
        resetZoomAndPan(animate: false)
        cropStartNorm = nil
        cropEndNorm = nil
        statusBanner = horizontal ? "Flipped H" : "Flipped V"
    }

    private func applyCrop(_ rect: CGRect) {
        guard let img = workingImage, let cropped = PrismUIImageTransforms.crop(img, normalizedRect: rect) else { return }
        workingImage = cropped
        isCropping = false
        cropStartNorm = nil
        cropEndNorm = nil
        resetZoomAndPan(animate: false)
        statusBanner = "Cropped"
    }

    private func saveCopy(for item: PrismPhotoItemIOS) {
        guard let img = workingImage else { return }
        PrismUIImageTransforms.presentShareOrSaveCopy(items: [img])
        statusBanner = "Ready to Save Copy"
    }

    private func releaseLocalFolderSecurityScope() {
        if isSecurityScopedAccessActive, let url = localFolderURL {
            url.stopAccessingSecurityScopedResource()
        }
        isSecurityScopedAccessActive = false
    }

    private func scanLocalFolder(_ folderURL: URL) {
        isScanningLocal = true
        PrismThumbnailCacheIOS.shared.clear()
        Task.detached(priority: .userInitiated) {
            let fm = FileManager.default
            let keys: [URLResourceKey] = [.isRegularFileKey, .fileSizeKey, .contentModificationDateKey, .nameKey]
            let contents = (try? fm.contentsOfDirectory(at: folderURL, includingPropertiesForKeys: keys, options: [.skipsHiddenFiles])) ?? []
            var found: [PrismPhotoItemIOS] = []
            for fileUrl in contents {
                guard PrismPhotoFileSupport.isSupportedImageURL(fileUrl) else { continue }
                let vals = try? fileUrl.resourceValues(forKeys: Set(keys))
                guard vals?.isRegularFile == true else { continue }
                let dims = PrismThumbnailCacheIOS.readImageDimensions(url: fileUrl)
                found.append(PrismPhotoItemIOS(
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
}
