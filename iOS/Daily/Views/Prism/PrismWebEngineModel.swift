import SwiftUI
import WebKit
import UIKit
import DailyCore

public struct PrismPageContextPayload: Decodable, Sendable {
    public struct PageImageInfo: Decodable, Sendable, Identifiable {
        public var id: String { src }
        public let src: String
        public let alt: String
        public let width: Int
        public let height: Int
    }
    public let title: String
    public let url: String
    public let selectedText: String
    public let bodyText: String
    public let ogImage: String?
    public let images: [PageImageInfo]
}

public struct PrismSelectionOverlayState: Equatable, Sendable {
    public let text: String
    public let centerX: CGFloat
    public let topY: CGFloat
    public let bottomY: CGFloat
    public let viewportWidth: CGFloat
    public let viewportHeight: CGFloat
}

public struct PrismImageCandidate: Identifiable, Equatable, Sendable {
    public var id: String { src }
    public let src: String
    public let alt: String
    public let width: Int
    public let height: Int
}

private struct PrismContextHit {
    let linkUrl: String?
    let linkText: String?
    let imageSrc: String?
    let imageAlt: String?
    let capturedAt: Date
}

/// Manages the Single-Active `WKWebView` instance on iOS & Foldables (`SimulaDuo` / `Schmitz`).
@MainActor
public final class PrismWebEngineModel: NSObject, ObservableObject {

    @Published public var currentURLString: String = ""
    @Published public var pageTitle: String = ""
    @Published public var isLoading: Bool = false
    @Published public var estimatedProgress: Double = 0.0
    @Published public var canGoBack: Bool = false
    @Published public var canGoForward: Bool = false
    @Published public var isSecureHTTPS: Bool = true
    @Published public var detectedRssUrl: String? = nil
    @Published public var detectedRssTitle: String? = nil
    @Published public var ogImageUrl: String? = nil

    @Published public var isBottomOmniboxCollapsed: Bool = false
    @Published public var selectionState: PrismSelectionOverlayState? = nil
    @Published public var imageCandidate: PrismImageCandidate? = nil
    @Published public var oauthPopupWebView: WKWebView? = nil
    @Published public var oauthPopupTitle: String = "Sign In"

    @Published public var isReaderModeActive: Bool = false
    @Published public var extractedReaderArticle: NewsArticle? = nil
    @Published public var isExtractingReader: Bool = false
    @Published public var pageZoom: CGFloat = 1.0
    @Published public var isStandaloneImagePage: Bool = false
    @Published public var pendingInspectImageRequest: PrismEphemeralImageInputIOS? = nil
    @Published public var toastMessage: String? = nil

    @Published public private(set) var activeTabId: UUID? = nil
    @Published public private(set) var liveWebViewCount: Int = 0
    private var tabWebViews: [UUID: WKWebView] = [:]
    private var delegateCreatedTabIds: Set<UUID> = []
    private var recentContextHit: PrismContextHit? = nil
    private var activeIsPrivate: Bool = false
    private var pendingScrollRestoreY: Double = 0
    private var lastScrollY: Double = 0
    private var sleepSweepTimer: Timer? = nil
    private var memoryWarningObserver: NSObjectProtocol? = nil

    private var progressObservation: NSKeyValueObservation?
    private var titleObservation: NSKeyValueObservation?
    private var urlObservation: NSKeyValueObservation?
    private var backObservation: NSKeyValueObservation?
    private var forwardObservation: NSKeyValueObservation?

    public static let mobileSafariUserAgent = "Mozilla/5.0 (iPhone; CPU iPhone OS 18_2 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.2 Mobile/15E148 Safari/604.1"

    public override init() {
        super.init()
        memoryWarningObserver = NotificationCenter.default.addObserver(
            forName: UIApplication.didReceiveMemoryWarningNotification,
            object: nil,
            queue: .main
        ) { [weak self] _ in
            Task { @MainActor [weak self] in
                self?.sleepAllInactiveTabs()
            }
        }
    }

    public var activeWebView: WKWebView {
        if let currentId = activeTabId, let existing = tabWebViews[currentId] {
            return existing
        }
        if let first = tabWebViews.values.first {
            return first
        }
        let fallback = buildWebView(isPrivate: activeIsPrivate)
        if let currentId = activeTabId {
            tabWebViews[currentId] = fallback
            liveWebViewCount = tabWebViews.count
        }
        attachKVO(to: fallback)
        return fallback
    }

    public func removeTabWebView(for tabId: UUID) {
        if let wv = tabWebViews[tabId] {
            wv.stopLoading()
            wv.navigationDelegate = nil
            wv.uiDelegate = nil
            wv.removeFromSuperview()
            tabWebViews.removeValue(forKey: tabId)
            liveWebViewCount = tabWebViews.count
        }
    }

    public func isTabLoadedInMemory(_ tabId: UUID) -> Bool {
        tabWebViews[tabId] != nil
    }

    public func sleepTab(_ tabId: UUID) {
        guard tabId != activeTabId else { return }
        guard tabWebViews[tabId] != nil else {
            PrismStore.shared.markTabHibernated(tabId, isHibernated: true)
            return
        }
        removeTabWebView(for: tabId)
        PrismStore.shared.markTabHibernated(tabId, isHibernated: true)
        updateSleepTimerState()
    }

    public func sleepAllInactiveTabs() {
        let inactiveIds = tabWebViews.keys.filter { $0 != activeTabId }
        guard !inactiveIds.isEmpty else {
            showToast("All inactive tabs are already sleeping")
            return
        }
        for id in inactiveIds {
            sleepTab(id)
        }
        showToast("Put \(inactiveIds.count) inactive \(inactiveIds.count == 1 ? "tab" : "tabs") to sleep")
    }

    public func enforceTabSleepPolicy() {
        let timeoutMinutes = SettingsService.shared.settings.prismTabSleepMinutes
        let maxLive = PrismTabState.defaultMaxLiveWebViewsMobile
        let tabs = PrismStore.shared.tabs

        if timeoutMinutes > 0 {
            let cutoff = TimeInterval(timeoutMinutes * 60)
            let now = Date()
            for tab in tabs where tab.id != activeTabId && tabWebViews[tab.id] != nil {
                if now.timeIntervalSince(tab.lastAccessedAt) >= cutoff {
                    sleepTab(tab.id)
                }
            }
        }

        if tabWebViews.count > maxLive {
            let sortedInactive = tabs
                .filter { $0.id != activeTabId && tabWebViews[$0.id] != nil }
                .sorted { $0.lastAccessedAt < $1.lastAccessedAt }
            for tab in sortedInactive where tabWebViews.count > maxLive {
                sleepTab(tab.id)
            }
        }

        updateSleepTimerState()
    }

    private func updateSleepTimerState() {
        let shouldRun = tabWebViews.count > 1 && SettingsService.shared.settings.prismTabSleepMinutes > 0
        if shouldRun {
            guard sleepSweepTimer == nil else { return }
            sleepSweepTimer = Timer.scheduledTimer(withTimeInterval: 60, repeats: true) { [weak self] timer in
                guard let self else {
                    timer.invalidate()
                    return
                }
                Task { @MainActor in
                    self.enforceTabSleepPolicy()
                }
            }
        } else {
            sleepSweepTimer?.invalidate()
            sleepSweepTimer = nil
        }
    }

    private func buildWebView(isPrivate: Bool, existingConfiguration: WKWebViewConfiguration? = nil) -> WKWebView {
        let config = existingConfiguration ?? WKWebViewConfiguration()
        if existingConfiguration == nil {
            config.websiteDataStore = isPrivate ? .nonPersistent() : .default()
            config.allowsInlineMediaPlayback = true
            config.defaultWebpagePreferences.allowsContentJavaScript = true
        }

        let contentController = config.userContentController
        let bridgeName = PrismWebScripts.bridgeHandlerName
        contentController.removeScriptMessageHandler(forName: bridgeName)
        contentController.add(WeakScriptMessageProxy(target: self), name: bridgeName)

        let hasObserver = contentController.userScripts.contains { $0.source.contains("__prismObserverInstalled") }
        if !hasObserver {
            let observerScript = WKUserScript(
                source: PrismWebScripts.pageObserverScript,
                injectionTime: .atDocumentEnd,
                forMainFrameOnly: true
            )
            contentController.addUserScript(observerScript)
        }

        let wv = WKWebView(frame: .zero, configuration: config)
        wv.customUserAgent = Self.mobileSafariUserAgent
        wv.allowsBackForwardNavigationGestures = true
        wv.isOpaque = false
        wv.backgroundColor = .clear
        wv.navigationDelegate = self
        wv.uiDelegate = self

        Task { @MainActor [weak self, weak wv] in
            guard let self = self, let wv = wv else { return }
            await self.refreshShieldRules(on: wv)
        }
        return wv
    }

    private func attachKVO(to webView: WKWebView) {
        progressObservation = webView.observe(\.estimatedProgress, options: [.new]) { [weak self] wv, _ in
            Task { @MainActor [weak self] in
                self?.estimatedProgress = wv.estimatedProgress
            }
        }
        titleObservation = webView.observe(\.title, options: [.new]) { [weak self] wv, _ in
            Task { @MainActor [weak self] in
                if let t = wv.title, !t.isEmpty {
                    self?.pageTitle = t
                    PrismStore.shared.updateActiveTabMetadata(title: t)
                }
            }
        }
        urlObservation = webView.observe(\.url, options: [.new]) { [weak self] wv, _ in
            Task { @MainActor [weak self] in
                if let u = wv.url?.absoluteString, !u.isEmpty, u != "about:blank" {
                    self?.currentURLString = u
                    self?.isSecureHTTPS = u.lowercased().hasPrefix("https://")
                    PrismStore.shared.updateActiveTabMetadata(url: u)
                }
            }
        }
        backObservation = webView.observe(\.canGoBack, options: [.new]) { [weak self] wv, _ in
            Task { @MainActor [weak self] in
                self?.canGoBack = wv.canGoBack
            }
        }
        forwardObservation = webView.observe(\.canGoForward, options: [.new]) { [weak self] wv, _ in
            Task { @MainActor [weak self] in
                self?.canGoForward = wv.canGoForward
            }
        }
    }

    // MARK: - Prism Shield Management

    public var isShieldActiveForCurrentDomain: Bool {
        let settings = SettingsService.shared.settings
        guard settings.prismShieldEnabled else { return false }
        let domain = PrismSearchEngine.extractCleanDomain(from: currentURLString)
        guard !domain.isEmpty else { return true }
        return !settings.prismShieldAllowlist.contains(where: { $0.caseInsensitiveCompare(domain) == .orderedSame })
    }

    public func toggleShieldForCurrentDomain() {
        let domain = PrismSearchEngine.extractCleanDomain(from: currentURLString)
        guard !domain.isEmpty else {
            SettingsService.shared.update { $0.prismShieldEnabled.toggle() }
            Task { await reloadShieldAndPage() }
            return
        }

        SettingsService.shared.update { settings in
            if !settings.prismShieldEnabled {
                settings.prismShieldEnabled = true
                settings.prismShieldAllowlist.removeAll { $0.caseInsensitiveCompare(domain) == .orderedSame }
            } else if let idx = settings.prismShieldAllowlist.firstIndex(where: { $0.caseInsensitiveCompare(domain) == .orderedSame }) {
                settings.prismShieldAllowlist.remove(at: idx)
            } else {
                settings.prismShieldAllowlist.append(domain)
            }
        }
        Task { await reloadShieldAndPage() }
    }

    private func reloadShieldAndPage() async {
        await refreshShieldRules(on: activeWebView)
        activeWebView.reload()
        showToast(isShieldActiveForCurrentDomain ? "Prism Shield Active" : "Shield Paused for Site")
    }

    public func refreshShieldRules(on webView: WKWebView) async {
        let settings = SettingsService.shared.settings
        let controller = webView.configuration.userContentController
        controller.removeAllContentRuleLists()
        guard settings.prismShieldEnabled else { return }
        if let compiled = await PrismWebScripts.compileShieldRuleList(allowlistedDomains: settings.prismShieldAllowlist) {
            controller.add(compiled)
        }
    }

    // MARK: - Tab Synchronization & Multi-Tab WebViews Pool

    public func syncWithActiveTab(_ tab: PrismTabState?) {
        guard let tab = tab else { return }

        // Clean up webViews for tabs that were removed from PrismStore
        let validIds = Set(PrismStore.shared.tabs.map(\.id))
        let closedIds = tabWebViews.keys.filter { !validIds.contains($0) }
        for id in closedIds {
            removeTabWebView(for: id)
        }

        activeTabId = tab.id
        activeIsPrivate = tab.isPrivate

        if tab.isStartPage {
            PrismStore.shared.markTabHibernated(tab.id, isHibernated: false)
            currentURLString = ""
            pageTitle = tab.isPrivate ? "Private Tab" : "Start Page"
            detectedRssUrl = nil
            detectedRssTitle = nil
            selectionState = nil
            isReaderModeActive = false
            extractedReaderArticle = nil
            isBottomOmniboxCollapsed = false
            enforceTabSleepPolicy()
            objectWillChange.send()
            return
        }

        if let existingWv = tabWebViews[tab.id] {
            // Tab already active and loaded in memory!
            // Seamless switch - DO NOT RELOAD!
            PrismStore.shared.markTabHibernated(tab.id, isHibernated: false)
            attachKVO(to: existingWv)
            currentURLString = existingWv.url?.absoluteString ?? tab.url
            pageTitle = existingWv.title ?? tab.title
            canGoBack = existingWv.canGoBack
            canGoForward = existingWv.canGoForward
            isLoading = existingWv.isLoading
            estimatedProgress = existingWv.estimatedProgress
            isSecureHTTPS = currentURLString.lowercased().hasPrefix("https://")
            isReaderModeActive = tab.isReaderMode
            pageZoom = existingWv.pageZoom
            refreshStandaloneImageFlag(for: existingWv, fallbackUrl: currentURLString)
            detectedRssUrl = tab.detectedRssUrl
            detectedRssTitle = tab.detectedRssTitle
            selectionState = nil
            isBottomOmniboxCollapsed = false

            let wasCreatedByDelegate = delegateCreatedTabIds.remove(tab.id) != nil
            if !wasCreatedByDelegate && (existingWv.url == nil || existingWv.url?.absoluteString == "about:blank") && !tab.url.isEmpty {
                loadURLString(tab.url)
            }
            liveWebViewCount = tabWebViews.count
            enforceTabSleepPolicy()
            objectWillChange.send()
        } else {
            // First time loading (or waking from sleep) this tab: instantiate its dedicated WKWebView
            let wv = buildWebView(isPrivate: tab.isPrivate)
            tabWebViews[tab.id] = wv
            liveWebViewCount = tabWebViews.count
            PrismStore.shared.markTabHibernated(tab.id, isHibernated: false)
            attachKVO(to: wv)
            selectionState = nil
            isReaderModeActive = tab.isReaderMode
            extractedReaderArticle = nil
            pageZoom = wv.pageZoom
            isStandaloneImagePage = false
            detectedRssUrl = tab.detectedRssUrl
            detectedRssTitle = tab.detectedRssTitle
            pendingScrollRestoreY = tab.scrollY
            isBottomOmniboxCollapsed = false
            if !tab.url.isEmpty {
                loadURLString(tab.url)
            }
            enforceTabSleepPolicy()
            objectWillChange.send()
        }
    }

    public func loadOmniboxInput(_ input: String) {
        let engine = SettingsService.shared.settings.prismSearchEngine
        guard let url = PrismSearchEngine.resolveOmniboxInput(input, engine: engine) else {
            showToast("Invalid or blocked address")
            return
        }
        isReaderModeActive = false
        extractedReaderArticle = nil
        selectionState = nil
        isBottomOmniboxCollapsed = false
        PrismStore.shared.updateActiveTabMetadata(
            url: url.absoluteString,
            isReaderMode: false,
            detectedRssUrl: .some(nil),
            detectedRssTitle: .some(nil)
        )
        loadURLString(url.absoluteString)
    }

    public func loadURLString(_ urlString: String) {
        guard let url = URL(string: urlString) else { return }
        currentURLString = urlString
        isSecureHTTPS = urlString.lowercased().hasPrefix("https://")
        let request = URLRequest(url: url, cachePolicy: .useProtocolCachePolicy, timeoutInterval: 25)
        activeWebView.load(request)
    }

    private static let zoomLevels: [CGFloat] = [0.5, 0.75, 0.85, 1.0, 1.15, 1.25, 1.5, 1.75, 2.0, 2.5, 3.0]

    public func setPageZoom(_ factor: CGFloat) {
        let clamped = max(0.5, min(3.0, factor))
        pageZoom = clamped
        activeWebView.pageZoom = clamped
        showToast("Zoom \(Int(round(clamped * 100)))%")
    }

    public func zoomIn() {
        let next = Self.zoomLevels.first(where: { $0 > pageZoom + 0.02 }) ?? 3.0
        setPageZoom(next)
    }

    public func zoomOut() {
        let prev = Self.zoomLevels.last(where: { $0 < pageZoom - 0.02 }) ?? 0.5
        setPageZoom(prev)
    }

    public func resetZoom() {
        setPageZoom(1.0)
    }

    private func refreshStandaloneImageFlag(for webView: WKWebView, fallbackUrl: String) {
        let urlStr = webView.url?.absoluteString ?? fallbackUrl
        let lower = urlStr.lowercased()
        let imgExts = ["jpg", "jpeg", "png", "webp", "gif", "avif", "heic", "bmp"]
        let urlExtMatch = URL(string: lower).map { imgExts.contains($0.pathExtension) } ?? false
        if urlExtMatch {
            isStandaloneImagePage = true
        }
        webView.evaluateJavaScript("document.contentType || ''") { [weak self] res, _ in
            Task { @MainActor [weak self] in
                guard let self, self.activeTabId == PrismStore.shared.activeTabId else { return }
                let contentType = (res as? String ?? "").lowercased()
                self.isStandaloneImagePage = contentType.hasPrefix("image/") || urlExtMatch
            }
        }
    }

    public func fetchStandaloneImageData() async -> Data? {
        let targetUrl = activeWebView.url?.absoluteString ?? currentURLString
        guard !targetUrl.isEmpty else { return nil }
        if targetUrl.lowercased().hasPrefix("data:image/") {
            return decodeDataUrl(targetUrl)
        }
        if let url = URL(string: targetUrl) {
            var req = URLRequest(url: url, timeoutInterval: 15)
            req.setValue(Self.mobileSafariUserAgent, forHTTPHeaderField: "User-Agent")
            if let (data, _) = try? await URLSession.shared.data(for: req), !data.isEmpty {
                return data
            }
        }
        return nil
    }

    public func goBack() {
        if isReaderModeActive {
            isReaderModeActive = false
            return
        }
        activeWebView.goBack()
    }

    public func goForward() {
        activeWebView.goForward()
    }

    public func reloadOrStop() {
        if isLoading {
            activeWebView.stopLoading()
        } else {
            activeWebView.reload()
        }
    }

    public func pauseBackgroundMedia() {
        sleepSweepTimer?.invalidate()
        sleepSweepTimer = nil
        for wv in tabWebViews.values {
            wv.evaluateJavaScript("document.querySelectorAll('video, audio').forEach(m => m.pause());", completionHandler: nil)
        }
    }

    public func openInSystemBrowser() {
        guard let url = URL(string: currentURLString), !currentURLString.isEmpty else { return }
        UIApplication.shared.open(url)
    }

    public func toggleReaderMode() {
        guard !currentURLString.isEmpty else { return }
        if isReaderModeActive {
            isReaderModeActive = false
            PrismStore.shared.updateActiveTabMetadata(isReaderMode: false)
            return
        }

        isReaderModeActive = true
        PrismStore.shared.updateActiveTabMetadata(isReaderMode: true)
        isExtractingReader = true

        let targetUrl = currentURLString
        let baseArticle = NewsArticle(
            title: pageTitle.isEmpty ? PrismSearchEngine.extractCleanDomain(from: targetUrl) : pageTitle,
            link: targetUrl,
            imageUrl: ogImageUrl,
            publicationName: PrismSearchEngine.extractCleanDomain(from: targetUrl),
            publicationIconUrl: PrismSearchEngine.faviconURLString(for: targetUrl)
        )

        Task {
            let full = await NewsService.shared.fetchFullArticle(article: baseArticle)
            self.extractedReaderArticle = full
            self.isExtractingReader = false
        }
    }

    public func extractPageContext() async -> PrismPageContextPayload {
        do {
            if let raw = try await activeWebView.evaluateJavaScript("window.__prismExtractPageContext ? window.__prismExtractPageContext() : ''") as? String,
               !raw.isEmpty,
               let data = raw.data(using: .utf8),
               let decoded = try? JSONDecoder().decode(PrismPageContextPayload.self, from: data) {
                return decoded
            }
        } catch {}

        return PrismPageContextPayload(
            title: pageTitle,
            url: currentURLString,
            selectedText: selectionState?.text ?? "",
            bodyText: "",
            ogImage: ogImageUrl,
            images: []
        )
    }

    public func captureViewportCrop(rectInView: CGRect, viewBounds: CGRect) async -> Data? {
        guard viewBounds.width > 10, viewBounds.height > 10, rectInView.width > 8, rectInView.height > 8 else {
            return nil
        }
        let config = WKSnapshotConfiguration()
        let clamped = rectInView.intersection(CGRect(origin: .zero, size: viewBounds.size))
        guard !clamped.isNull, clamped.width > 4, clamped.height > 4 else { return nil }
        config.rect = clamped

        return await withCheckedContinuation { continuation in
            activeWebView.takeSnapshot(with: config) { image, _ in
                continuation.resume(returning: image?.jpegData(compressionQuality: 0.85))
            }
        }
    }

    /// Captures any `data:`, `blob:`, authenticated same-site, or remote HTTP image bytes without writing to Vault.
    public func captureImageData(srcUrl: String, sourceWebView: WKWebView? = nil) async -> Data? {
        let trimmed = srcUrl.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmed.isEmpty else { return nil }

        var capturedData: Data? = nil

        if trimmed.lowercased().hasPrefix("data:image/") {
            capturedData = decodeDataUrl(trimmed)
        }

        if capturedData == nil {
            let wv = sourceWebView ?? activeWebView
            let jsFetch = """
            try {
                const resp = await fetch(imgSrc, { credentials: 'include' });
                if (resp.ok) {
                    const blob = await resp.blob();
                    const dataUrl = await new Promise((resolve, reject) => {
                        const r = new FileReader();
                        r.onloadend = () => resolve(typeof r.result === 'string' ? r.result : '');
                        r.onerror = reject;
                        r.readAsDataURL(blob);
                    });
                    if (dataUrl) return dataUrl;
                }
            } catch (e) {}
            try {
                const el = Array.from(document.querySelectorAll('img')).find(i => (i.currentSrc || i.src) === imgSrc);
                if (el && el.naturalWidth > 0) {
                    const c = document.createElement('canvas');
                    c.width = el.naturalWidth;
                    c.height = el.naturalHeight;
                    const ctx = c.getContext('2d');
                    if (ctx) {
                        ctx.drawImage(el, 0, 0);
                        return c.toDataURL('image/jpeg', 0.92);
                    }
                }
            } catch (e2) {}
            return '';
            """
            if let dataUrl = try? await wv.callAsyncJavaScript(
                jsFetch,
                arguments: ["imgSrc": trimmed],
                in: nil,
                contentWorld: .page
            ) as? String, !dataUrl.isEmpty {
                capturedData = decodeDataUrl(dataUrl)
            }
        }

        if capturedData == nil, let url = URL(string: trimmed), ["http", "https"].contains((url.scheme ?? "").lowercased()) {
            var req = URLRequest(url: url, cachePolicy: .returnCacheDataElseLoad, timeoutInterval: 20)
            req.setValue(Self.mobileSafariUserAgent, forHTTPHeaderField: "User-Agent")
            if !currentURLString.isEmpty {
                req.setValue(currentURLString, forHTTPHeaderField: "Referer")
            }
            if let (data, _) = try? await URLSession.shared.data(for: req), !data.isEmpty {
                capturedData = data
            }
        }

        return capturedData
    }

    /// Captures any `data:`, `blob:`, authenticated same-site, or remote HTTP image directly into Prism Vault.
    public func saveImageToVault(srcUrl: String, alt: String?, sourceWebView: WKWebView? = nil) async {
        let trimmed = srcUrl.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmed.isEmpty else { return }

        guard let finalBytes = await captureImageData(srcUrl: trimmed, sourceWebView: sourceWebView), !finalBytes.isEmpty else {
            showToast("Could not save protected image")
            return
        }

        let resolvedTitle = (alt?.isEmpty == false) ? (alt ?? pageTitle) : (pageTitle.isEmpty ? "Web Image" : pageTitle)
        let remoteRef = trimmed.lowercased().hasPrefix("http") ? trimmed : nil
        _ = await PrismStore.shared.saveImageClip(
            rawImageData: finalBytes,
            remoteImageUrl: remoteRef,
            sourceUrl: currentURLString,
            title: resolvedTitle
        )
        showToast("Saved Image to Prism Vault")
    }

    private func decodeDataUrl(_ dataUrl: String) -> Data? {
        guard let commaIdx = dataUrl.firstIndex(of: ",") else { return nil }
        let base64Str = String(dataUrl[dataUrl.index(after: commaIdx)...])
        return Data(base64Encoded: base64Str, options: .ignoreUnknownCharacters)
    }

    public func showToast(_ message: String) {
        if SettingsService.shared.settings.hapticsEnabled {
            UIImpactFeedbackGenerator(style: .light).impactOccurred()
        }
        withAnimation(.spring(response: 0.3, dampingFraction: 0.8)) {
            toastMessage = message
        }
        Task { @MainActor [weak self] in
            try? await Task.sleep(nanoseconds: 2_200_000_000)
            if self?.toastMessage == message {
                withAnimation(.easeOut(duration: 0.25)) {
                    self?.toastMessage = nil
                }
            }
        }
    }

    // MARK: - OAuth & Link Detection Helpers

    private func isOAuthOrAuthenticationRequest(url: URL, windowFeatures: WKWindowFeatures) -> Bool {
        let host = (url.host ?? "").lowercased()
        let path = url.path.lowercased()
        let query = (url.query ?? "").lowercased()

        let authDomains = [
            "instagram.com", "threads.net", "threads.com", "facebook.com", "meta.com",
            "accounts.google.com", "appleid.apple.com", "github.com",
            "twitter.com", "x.com", "linkedin.com", "discord.com",
            "login.microsoftonline.com", "login.live.com", "auth0.com", "okta.com"
        ]

        if authDomains.contains(where: { host.contains($0) }) {
            if path.contains("login") || path.contains("auth") || path.contains("oauth") ||
               path.contains("signin") || path.contains("checkpoint") || path.contains("two_factor") ||
               query.contains("client_id") || query.contains("redirect_uri") || query.contains("response_type") {
                return true
            }
        }

        if path.contains("/oauth") || path.contains("/auth/") || path.contains("/login") || path.contains("/signin") {
            return true
        }

        if query.contains("client_id=") || query.contains("redirect_uri=") || query.contains("response_type=") {
            return true
        }

        if windowFeatures.width != nil || windowFeatures.height != nil {
            return true
        }

        return false
    }

    private func isOAuthCompletionRedirect(url: URL) -> Bool {
        let host = (url.host ?? "").lowercased()
        let path = url.path.lowercased()
        let query = (url.query ?? "").lowercased()

        if let activeUrl = URL(string: currentURLString), let activeHost = activeUrl.host?.lowercased() {
            let cleanActive = PrismSearchEngine.extractCleanDomain(from: activeHost)
            let cleanPopup = PrismSearchEngine.extractCleanDomain(from: host)
            if !cleanActive.isEmpty && (cleanActive == cleanPopup || (cleanActive.contains("threads") && cleanPopup.contains("threads"))) {
                if !path.contains("login") && !path.contains("oauth/authorize") && !path.contains("accounts/login") {
                    return true
                }
                if query.contains("code=") || query.contains("oauth_token=") || query.contains("access_token=") {
                    return true
                }
            }
        }

        if path.hasSuffix("/oauth/callback") || path.hasSuffix("/auth/callback") || path.contains("login/callback") {
            return true
        }

        return false
    }
}

// MARK: - WKNavigationDelegate & WKUIDelegate & Script Bridge

extension PrismWebEngineModel: WKNavigationDelegate, WKUIDelegate, WKScriptMessageHandler {

    public func webView(
        _ webView: WKWebView,
        decidePolicyFor navigationAction: WKNavigationAction,
        decisionHandler: @escaping (WKNavigationActionPolicy) -> Void
    ) {
        guard let url = navigationAction.request.url else {
            decisionHandler(.cancel)
            return
        }

        let scheme = (url.scheme ?? "").lowercased()

        // Handle app-specific OAuth callback schemes (e.g. threads://, instagram://, barcelona://, fbconnect://)
        let authCallbackSchemes: Set<String> = ["threads", "instagram", "barcelona", "fbconnect"]
        if authCallbackSchemes.contains(scheme) {
            if webView === oauthPopupWebView {
                self.oauthPopupWebView = nil
                Task { @MainActor in
                    try? await Task.sleep(nanoseconds: 300_000_000)
                    self.activeWebView.reload()
                }
            }
            decisionHandler(.cancel)
            return
        }

        let allowedSchemes: Set<String> = ["https", "http", "about", "blob"]
        guard allowedSchemes.contains(scheme) else {
            decisionHandler(.cancel)
            return
        }

        // Handle OAuth Popup Completion / Redirect back to target domain
        if webView === oauthPopupWebView {
            if isOAuthCompletionRedirect(url: url) {
                self.oauthPopupWebView = nil
                Task { @MainActor in
                    try? await Task.sleep(nanoseconds: 400_000_000)
                    self.activeWebView.reload()
                }
                decisionHandler(.cancel)
                return
            }
            decisionHandler(.allow)
            return
        }

        // Download-triggered image links -> route into Prism Vault instead of failing/external
        if navigationAction.shouldPerformDownload {
            let ext = url.pathExtension.lowercased()
            let imageExts: Set<String> = ["jpg", "jpeg", "png", "webp", "gif", "avif", "heic", "bmp"]
            if imageExts.contains(ext) {
                let targetUrl = url.absoluteString
                let fallbackAlt = pageTitle
                Task { @MainActor in
                    await self.saveImageToVault(srcUrl: targetUrl, alt: fallbackAlt, sourceWebView: webView)
                }
                decisionHandler(.cancel)
                return
            }
        }

        // Target=_blank link clicked in web page: open in new Prism tab or OAuth popup cleanly
        if navigationAction.targetFrame == nil {
            if isOAuthOrAuthenticationRequest(url: url, windowFeatures: WKWindowFeatures()) {
                decisionHandler(.allow)
                return
            }
            if navigationAction.navigationType == .linkActivated {
                let selectNow = !SettingsService.shared.settings.prismOpenNewTabsInBackground
                PrismStore.shared.openNewTab(url: url.absoluteString, isPrivate: activeIsPrivate, selectImmediately: selectNow)
                if !selectNow { showToast("Opened in Background Tab") }
                decisionHandler(.cancel)
                return
            } else {
                decisionHandler(.allow)
                return
            }
        }

        decisionHandler(.allow)
    }

    public func webView(
        _ webView: WKWebView,
        decidePolicyFor navigationResponse: WKNavigationResponse,
        decisionHandler: @escaping (WKNavigationResponsePolicy) -> Void
    ) {
        if !navigationResponse.canShowMIMEType,
           let mime = navigationResponse.response.mimeType?.lowercased(),
           mime.hasPrefix("image/"),
           let url = navigationResponse.response.url {
            let targetUrl = url.absoluteString
            let fallbackAlt = pageTitle
            Task { @MainActor in
                await self.saveImageToVault(srcUrl: targetUrl, alt: fallbackAlt, sourceWebView: webView)
            }
            decisionHandler(.cancel)
            return
        }
        decisionHandler(.allow)
    }

    public func webView(_ webView: WKWebView, didStartProvisionalNavigation navigation: WKNavigation!) {
        if webView === oauthPopupWebView { return }
        isLoading = true
        selectionState = nil
    }

    public func webView(_ webView: WKWebView, didFinish navigation: WKNavigation!) {
        if webView === oauthPopupWebView {
            oauthPopupTitle = webView.title ?? "Sign In"
            if let u = webView.url, isOAuthCompletionRedirect(url: u) {
                oauthPopupWebView = nil
                Task { @MainActor in
                    try? await Task.sleep(nanoseconds: 300_000_000)
                    self.activeWebView.reload()
                }
            }
            return
        }
        isLoading = false
        refreshStandaloneImageFlag(for: webView, fallbackUrl: webView.url?.absoluteString ?? currentURLString)
        PrismStore.shared.recordHistoryVisit(
            url: webView.url?.absoluteString ?? currentURLString,
            title: webView.title ?? pageTitle,
            isPrivate: activeIsPrivate
        )
        lastScrollY = 0
        if pendingScrollRestoreY > 10 {
            let y = pendingScrollRestoreY
            pendingScrollRestoreY = 0
            webView.evaluateJavaScript("window.scrollTo({ top: \(y), behavior: 'instant' });", completionHandler: nil)
        }
    }

    public func webView(_ webView: WKWebView, didFail navigation: WKNavigation!, withError error: Error) {
        if webView !== oauthPopupWebView { isLoading = false }
    }

    public func webView(_ webView: WKWebView, didFailProvisionalNavigation navigation: WKNavigation!, withError error: Error) {
        if webView !== oauthPopupWebView { isLoading = false }
    }

    public func webView(
        _ webView: WKWebView,
        createWebViewWith configuration: WKWebViewConfiguration,
        for navigationAction: WKNavigationAction,
        windowFeatures: WKWindowFeatures
    ) -> WKWebView? {
        let url = navigationAction.request.url

        // 1. True federated OAuth / SSO popup windows keep window.opener and EXACT WebKit configuration intact
        if let url = url, isOAuthOrAuthenticationRequest(url: url, windowFeatures: windowFeatures) {
            let popup = WKWebView(frame: .zero, configuration: configuration)
            popup.customUserAgent = Self.mobileSafariUserAgent
            popup.navigationDelegate = self
            popup.uiDelegate = self
            let host = (url.host ?? "").lowercased()
            self.oauthPopupTitle = host.isEmpty ? "Sign In" : host
            self.oauthPopupWebView = popup
            return popup
        }

        // 2. Normal link or target="_blank" window.open request -> OPEN IN NEW PRISM TAB reusing WebKit's configuration!
        let rawUrl = url?.absoluteString ?? ""
        let initialUrl = (rawUrl == "about:blank") ? "" : rawUrl
        let selectNow = !SettingsService.shared.settings.prismOpenNewTabsInBackground
        let newTab = PrismStore.shared.openNewTab(url: initialUrl, isPrivate: activeIsPrivate, selectImmediately: selectNow)
        let newWv = buildWebView(isPrivate: newTab.isPrivate, existingConfiguration: configuration)
        tabWebViews[newTab.id] = newWv
        liveWebViewCount = tabWebViews.count
        delegateCreatedTabIds.insert(newTab.id)
        if selectNow {
            activeTabId = newTab.id
            activeIsPrivate = newTab.isPrivate
            attachKVO(to: newWv)
        } else {
            showToast("Opened in Background Tab")
        }
        enforceTabSleepPolicy()
        objectWillChange.send()
        return newWv
    }

    public func webViewDidClose(_ webView: WKWebView) {
        if webView === oauthPopupWebView {
            oauthPopupWebView = nil
            Task { @MainActor in
                try? await Task.sleep(nanoseconds: 300_000_000)
                self.activeWebView.reload()
            }
        }
    }

    // MARK: - Native iOS Long-Press Context Menu (Open in New Tab, Private Tab, Vault, Share)

    public func webView(
        _ webView: WKWebView,
        contextMenuConfigurationForElement elementInfo: WKContextMenuElementInfo,
        completionHandler: @escaping (UIContextMenuConfiguration?) -> Void
    ) {
        let hit = recentContextHit.flatMap { Date().timeIntervalSince($0.capturedAt) < 12.0 ? $0 : nil }
        let linkUrl = elementInfo.linkURL ?? hit?.linkUrl.flatMap { URL(string: $0) }
        let imageSrc = hit?.imageSrc
        let imageAlt = hit?.imageAlt

        guard linkUrl != nil || (imageSrc?.isEmpty == false) else {
            completionHandler(nil)
            return
        }

        let config = UIContextMenuConfiguration(identifier: nil, previewProvider: nil) { [weak self, weak webView] _ in
            var actions: [UIMenuElement] = []

            if let linkUrl {
                let openNewTabAction = UIAction(
                    title: "Open in New Tab",
                    image: UIImage(systemName: "plus.square.on.square")
                ) { _ in
                    let selectNow = !SettingsService.shared.settings.prismOpenNewTabsInBackground
                    PrismStore.shared.openNewTab(url: linkUrl.absoluteString, isPrivate: self?.activeIsPrivate ?? false, selectImmediately: selectNow)
                    if !selectNow { self?.showToast("Opened in Background Tab") }
                }

                let openBgTabAction = UIAction(
                    title: "Open in Background Tab",
                    image: UIImage(systemName: "square.stack")
                ) { _ in
                    _ = PrismStore.shared.openNewTab(url: linkUrl.absoluteString, isPrivate: self?.activeIsPrivate ?? false, selectImmediately: false)
                    self?.showToast("Opened in Background Tab")
                }

                let openPrivateTabAction = UIAction(
                    title: "Open in Private Tab",
                    image: UIImage(systemName: "eyeglasses")
                ) { _ in
                    PrismStore.shared.openNewTab(url: linkUrl.absoluteString, isPrivate: true)
                }

                let saveClipAction = UIAction(
                    title: "Save Link to Prism Vault",
                    image: UIImage(systemName: "bookmark")
                ) { _ in
                    PrismStore.shared.saveLinkClip(url: linkUrl.absoluteString, title: "")
                    self?.showToast("Saved Link to Prism Vault")
                }

                let copyAction = UIAction(
                    title: "Copy Link",
                    image: UIImage(systemName: "doc.on.doc")
                ) { _ in
                    UIPasteboard.general.url = linkUrl
                    self?.showToast("Copied Link")
                }

                let shareAction = UIAction(
                    title: "Share...",
                    image: UIImage(systemName: "square.and.arrow.up")
                ) { _ in
                    let av = UIActivityViewController(activityItems: [linkUrl], applicationActivities: nil)
                    if let topVc = UIApplication.shared.connectedScenes
                        .compactMap({ ($0 as? UIWindowScene)?.keyWindow?.rootViewController })
                        .first {
                        topVc.present(av, animated: true)
                    }
                }

                actions.append(contentsOf: [openNewTabAction, openBgTabAction, openPrivateTabAction, saveClipAction, copyAction, shareAction])
            }

            if let imageSrc, !imageSrc.isEmpty {
                let saveImageAction = UIAction(
                    title: "Save Image to Prism Vault",
                    image: UIImage(systemName: "photo.badge.plus")
                ) { _ in
                    guard let self else { return }
                    Task { @MainActor in
                        await self.saveImageToVault(srcUrl: imageSrc, alt: imageAlt, sourceWebView: webView)
                    }
                }

                let saveCopyAction = UIAction(
                    title: "Save Copy",
                    image: UIImage(systemName: "square.and.arrow.down")
                ) { _ in
                    guard let self else { return }
                    Task { @MainActor in
                        if let data = await self.captureImageData(srcUrl: imageSrc, sourceWebView: webView),
                           let img = UIImage(data: data) {
                            PrismUIImageTransforms.presentShareOrSaveCopy(items: [img])
                        } else {
                            self.showToast("Could not capture image copy")
                        }
                    }
                }

                let inspectImageAction = UIAction(
                    title: "Inspect / Edit Image",
                    image: UIImage(systemName: "crop.rotate")
                ) { _ in
                    guard let self else { return }
                    Task { @MainActor in
                        let data = await self.captureImageData(srcUrl: imageSrc, sourceWebView: webView)
                        let title = (imageAlt?.isEmpty == false) ? imageAlt! : (self.pageTitle.isEmpty ? "Web Image" : self.pageTitle)
                        self.pendingInspectImageRequest = PrismEphemeralImageInputIOS(
                            title: title,
                            initialData: data,
                            remoteUrl: imageSrc
                        )
                    }
                }

                let openImageTabAction = UIAction(
                    title: "Open Image in New Tab",
                    image: UIImage(systemName: "photo")
                ) { _ in
                    PrismStore.shared.openNewTab(
                        url: imageSrc,
                        title: (imageAlt?.isEmpty == false) ? imageAlt : "Image",
                        isPrivate: self?.activeIsPrivate ?? false
                    )
                }

                actions.append(UIMenu(title: "Image", options: .displayInline, children: [saveImageAction, saveCopyAction, inspectImageAction, openImageTabAction]))
            }

            let menuTitle = linkUrl?.host ?? ((imageAlt?.isEmpty == false) ? imageAlt! : "Prism Actions")
            return UIMenu(title: menuTitle, children: actions)
        }
        completionHandler(config)
    }

    public func userContentController(_ userContentController: WKUserContentController, didReceive message: WKScriptMessage) {
        guard message.name == PrismWebScripts.bridgeHandlerName,
              let body = message.body as? [String: Any],
              let type = body["type"] as? String else {
            return
        }

        switch type {
        case "metadata":
            let rssUrl = body["rssUrl"] as? String
            let rssTitle = body["rssTitle"] as? String
            let ogImg = body["ogImage"] as? String
            self.detectedRssUrl = (rssUrl?.isEmpty == false) ? rssUrl : nil
            self.detectedRssTitle = rssTitle
            self.ogImageUrl = ogImg
            PrismStore.shared.updateActiveTabMetadata(
                detectedRssUrl: .some(self.detectedRssUrl),
                detectedRssTitle: .some(self.detectedRssTitle)
            )

        case "selection":
            if let text = body["text"] as? String,
               let x = body["x"] as? Double,
               let y = body["y"] as? Double,
               let bottom = body["bottom"] as? Double,
               let vw = body["viewportWidth"] as? Double,
               let vh = body["viewportHeight"] as? Double {
                if SettingsService.shared.settings.hapticsEnabled {
                    UISelectionFeedbackGenerator().selectionChanged()
                }
                withAnimation(.spring(response: 0.25, dampingFraction: 0.82)) {
                    self.selectionState = PrismSelectionOverlayState(
                        text: text,
                        centerX: CGFloat(x),
                        topY: CGFloat(y),
                        bottomY: CGFloat(bottom),
                        viewportWidth: CGFloat(max(1, vw)),
                        viewportHeight: CGFloat(max(1, vh))
                    )
                }
            }

        case "selectionCleared":
            if selectionState != nil {
                withAnimation(.easeOut(duration: 0.18)) {
                    self.selectionState = nil
                }
            }

        case "contextHit":
            let linkUrl = (body["linkUrl"] as? String).flatMap { $0.isEmpty ? nil : $0 }
            let linkText = (body["linkText"] as? String).flatMap { $0.isEmpty ? nil : $0 }
            let imageSrc = (body["imageSrc"] as? String).flatMap { $0.isEmpty ? nil : $0 }
            let imageAlt = (body["imageAlt"] as? String).flatMap { $0.isEmpty ? nil : $0 }
            if linkUrl != nil || imageSrc != nil {
                self.recentContextHit = PrismContextHit(
                    linkUrl: linkUrl,
                    linkText: linkText,
                    imageSrc: imageSrc,
                    imageAlt: imageAlt,
                    capturedAt: Date()
                )
            }

        case "imageCandidate":
            if let src = body["src"] as? String, !src.isEmpty {
                let alt = (body["alt"] as? String) ?? pageTitle
                let w = (body["width"] as? Int) ?? 0
                let h = (body["height"] as? Int) ?? 0
                if SettingsService.shared.settings.hapticsEnabled {
                    UIImpactFeedbackGenerator(style: .medium).impactOccurred()
                }
                withAnimation(.spring(response: 0.28, dampingFraction: 0.8)) {
                    self.imageCandidate = PrismImageCandidate(src: src, alt: alt, width: w, height: h)
                }
            }

        case "scroll":
            if let sy = body["scrollY"] as? Double {
                let delta = sy - lastScrollY
                if sy > 90 && delta > 18 && !isBottomOmniboxCollapsed {
                    withAnimation(.spring(response: 0.3, dampingFraction: 0.85)) {
                        isBottomOmniboxCollapsed = true
                    }
                } else if (delta < -16 || sy <= 40) && isBottomOmniboxCollapsed {
                    withAnimation(.spring(response: 0.3, dampingFraction: 0.85)) {
                        isBottomOmniboxCollapsed = false
                    }
                }
                lastScrollY = sy
                PrismStore.shared.updateActiveTabMetadata(scrollY: sy)
            }

        default:
            break
        }
    }
}

private final class WeakScriptMessageProxy: NSObject, WKScriptMessageHandler {
    weak var target: WKScriptMessageHandler?
    init(target: WKScriptMessageHandler) {
        self.target = target
    }
    func userContentController(_ userContentController: WKUserContentController, didReceive message: WKScriptMessage) {
        target?.userContentController(userContentController, didReceive: message)
    }
}

public struct PrismHostedWebView: UIViewRepresentable {
    public let webView: WKWebView

    public init(webView: WKWebView) {
        self.webView = webView
    }

    public func makeUIView(context: Context) -> UIView {
        let container = UIView(frame: .zero)
        container.backgroundColor = .clear
        embed(webView, into: container)
        return container
    }

    public func updateUIView(_ uiView: UIView, context: Context) {
        if webView.superview !== uiView {
            uiView.subviews.forEach { $0.removeFromSuperview() }
            embed(webView, into: uiView)
        }
    }

    private func embed(_ child: WKWebView, into container: UIView) {
        child.removeFromSuperview()
        child.translatesAutoresizingMaskIntoConstraints = false
        container.addSubview(child)
        NSLayoutConstraint.activate([
            child.leadingAnchor.constraint(equalTo: container.leadingAnchor),
            child.trailingAnchor.constraint(equalTo: container.trailingAnchor),
            child.topAnchor.constraint(equalTo: container.topAnchor),
            child.bottomAnchor.constraint(equalTo: container.bottomAnchor)
        ])
    }
}
