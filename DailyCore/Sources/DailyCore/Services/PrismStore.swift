import Foundation
import Combine
import Supabase
#if canImport(UIKit)
import UIKit
#elseif canImport(AppKit)
import AppKit
#endif

/// Centralized reactive store for Prism (Assisted Web & Capture Studio).
/// Orchestrates:
/// 1. Local-first + Lean Supabase cloud sync (`updated_at` watermarks & `returning: .minimal`) for `prism_clips` and `prism_pinned_sites`.
/// 2. Single-Active-Engine Tab Hibernation (up to 8 local tabs; background tabs release WebView memory).
/// 3. App Group Share Extension queue ingestion & Smart Clipboard URL detection.
/// 4. 1-Tap bridges to `TagdosStore` (`#prism`), `SavedArticlesService` (Read Later), and `NewsService` (+Subscribe RSS).
@MainActor
public final class PrismStore: ObservableObject {
    public static let shared = PrismStore()

    // MARK: - Published State
    @Published public private(set) var allClips: [PrismClip] = []
    @Published public private(set) var allFolders: [PrismFolder] = []
    @Published public private(set) var allPinnedSites: [PrismPinnedSite] = []
    @Published public private(set) var tabs: [PrismTabState] = []
    @Published public private(set) var historyEntries: [PrismHistoryEntry] = []
    @Published public private(set) var recentlyClosedTabs: [PrismClosedTabRecord] = []
    @Published public private(set) var dismissedSuggestionKeys: Set<String> = []
    @Published public var focusedVaultClipId: UUID? = nil
    @Published public var activeTabId: UUID?
    @Published public private(set) var isSyncing: Bool = false
    @Published public private(set) var isLoadingTrash: Bool = false
    @Published public private(set) var isLocalOnlyMode: Bool = false
    @Published public private(set) var isPhotoViewerPinned: Bool = true
    @Published public var pendingNavigationRequest: PrismNavigationRequest? = nil
    @Published public var clipboardCandidateUrl: String? = nil

    private var localOnlyClipIds: Set<UUID> = []
    private var localOnlyFolderIds: Set<UUID> = []
    private var localOnlyPinIds: Set<UUID> = []

    // MARK: - Active Computed Collections
    public var clips: [PrismClip] {
        allClips
            .filter { !$0.isDeleted }
            .sorted {
                if $0.isFavorite != $1.isFavorite { return $0.isFavorite && !$1.isFavorite }
                return $0.createdAt > $1.createdAt
            }
    }

    public var folders: [PrismFolder] {
        allFolders
            .filter { !$0.isDeleted }
            .sorted {
                if $0.sortOrder != $1.sortOrder { return $0.sortOrder < $1.sortOrder }
                return $0.name.localizedCaseInsensitiveCompare($1.name) == .orderedAscending
            }
    }

    public var pinnedSites: [PrismPinnedSite] {
        allPinnedSites
            .filter { !$0.isDeleted }
            .sorted { $0.displayOrder < $1.displayOrder }
    }

    public var trashedClips: [PrismClip] {
        allClips
            .filter { $0.isDeleted && !PrismTrashRetention.isExpired(deletedAt: $0.updatedAt) }
            .sorted { $0.updatedAt > $1.updatedAt }
    }

    public var trashedFolders: [PrismFolder] {
        allFolders
            .filter { $0.isDeleted && !PrismTrashRetention.isExpired(deletedAt: $0.updatedAt) }
            .sorted { $0.updatedAt > $1.updatedAt }
    }

    public var trashedPinnedSites: [PrismPinnedSite] {
        allPinnedSites
            .filter { $0.isDeleted && !PrismTrashRetention.isExpired(deletedAt: $0.updatedAt) }
            .sorted { $0.updatedAt > $1.updatedAt }
    }

    public var totalTrashedCount: Int {
        trashedClips.count + trashedFolders.count + trashedPinnedSites.count
    }

    public var activeTab: PrismTabState? {
        if let activeId = activeTabId, let match = tabs.first(where: { $0.id == activeId }) {
            return match
        }
        return tabs.first
    }

    // MARK: - Storage Keys
    private let clipsStorageKey = "daily_prism_clips_v1"
    private let foldersStorageKey = "daily_prism_folders_v1"
    private let pinsStorageKey = "daily_prism_pinned_sites_v1"
    private let tabsStorageKey = "daily_prism_open_tabs_v1"
    private let historyStorageKey = "daily_prism_history_v1"
    private let closedTabsStorageKey = "daily_prism_closed_tabs_v1"
    private let dismissedSuggestionsStorageKey = "daily_prism_dismissed_suggestions_v1"
    private let activeTabStorageKey = "daily_prism_active_tab_id_v1"
    private let clipsWatermarkKey = "daily_prism_clips_watermark_v1"
    private let foldersWatermarkKey = "daily_prism_folders_watermark_v1"
    private let pinsWatermarkKey = "daily_prism_pins_watermark_v1"
    private let lastDismissedClipboardKey = "daily_prism_last_clipboard_url_v1"
    private let localOnlyModeKey = "daily_prism_local_only_mode_v1"
    private let photoViewerPinnedKey = "daily_prism_photo_viewer_pinned_v1"
    private let localOnlyClipIdsKey = "daily_prism_local_only_clip_ids_v1"
    private let localOnlyFolderIdsKey = "daily_prism_local_only_folder_ids_v1"
    private let localOnlyPinIdsKey = "daily_prism_local_only_pin_ids_v1"
    public static let pendingSharesStorageKey = "daily_prism_pending_shares_v1"

    private var realtimeChannel: RealtimeChannelV2?
    private var realtimeDebounceTask: Task<Void, Never>?
    private var lastLocalPushAt: Date = .distantPast
    private var lastForegroundSyncAt: Date = .distantPast

    private var defaults: UserDefaults {
        UserDefaults(suiteName: GroupDefaults.suiteName) ?? .standard
    }

    private init() {
        loadFromLocalStorage()
        ensureAtLeastOneTab()
        consumePendingSharedItems()
        setupLifecycleObservers()

        Task {
            guard !self.isLocalOnlyMode else { return }
            await syncWithSupabase()
            await setupRealtimeSubscription()
        }
    }

    // MARK: - Local-Only Privacy & Photo Viewer Pin Preferences

    public func isLocalOnlyClip(_ id: UUID) -> Bool {
        localOnlyClipIds.contains(id)
    }

    public func setPhotoViewerPinned(_ pinned: Bool) {
        guard isPhotoViewerPinned != pinned else { return }
        isPhotoViewerPinned = pinned
        defaults.set(pinned, forKey: photoViewerPinnedKey)
    }

    public func setLocalOnlyMode(_ enabled: Bool) {
        guard isLocalOnlyMode != enabled else { return }
        isLocalOnlyMode = enabled
        defaults.set(enabled, forKey: localOnlyModeKey)
        if enabled {
            realtimeDebounceTask?.cancel()
            realtimeDebounceTask = nil
            Task { await disconnectRealtimeSubscription() }
        } else {
            Task {
                await syncWithSupabase()
                await setupRealtimeSubscription()
            }
        }
    }

    private func saveLocalOnlyIds() {
        defaults.set(localOnlyClipIds.map { $0.uuidString.lowercased() }, forKey: localOnlyClipIdsKey)
        defaults.set(localOnlyFolderIds.map { $0.uuidString.lowercased() }, forKey: localOnlyFolderIdsKey)
        defaults.set(localOnlyPinIds.map { $0.uuidString.lowercased() }, forKey: localOnlyPinIdsKey)
    }

    private func disconnectRealtimeSubscription() async {
        guard let channel = realtimeChannel else { return }
        await channel.unsubscribe()
        realtimeChannel = nil
    }

    // MARK: - Lifecycle & Clipboard Inspection

    private func setupLifecycleObservers() {
        #if canImport(UIKit)
        NotificationCenter.default.addObserver(
            forName: UIApplication.willEnterForegroundNotification,
            object: nil,
            queue: .main
        ) { [weak self] _ in
            Task { @MainActor [weak self] in
                guard let self = self else { return }
                self.consumePendingSharedItems()
                self.inspectClipboardForUrl()
                guard !self.isLocalOnlyMode else { return }
                guard Date().timeIntervalSince(self.lastForegroundSyncAt) >= 90 else { return }
                self.lastForegroundSyncAt = Date()
                await self.syncWithSupabase()
            }
        }
        #elseif canImport(AppKit)
        NotificationCenter.default.addObserver(
            forName: NSApplication.didBecomeActiveNotification,
            object: nil,
            queue: .main
        ) { [weak self] _ in
            Task { @MainActor [weak self] in
                guard let self = self else { return }
                self.consumePendingSharedItems()
                self.inspectClipboardForUrl()
                guard !self.isLocalOnlyMode else { return }
                guard Date().timeIntervalSince(self.lastForegroundSyncAt) >= 90 else { return }
                self.lastForegroundSyncAt = Date()
                await self.syncWithSupabase()
            }
        }
        #endif
    }

    public func inspectClipboardForUrl() {
        guard SettingsService.shared.settings.prismClipboardDetectEnabled else {
            clipboardCandidateUrl = nil
            return
        }

        var rawString: String? = nil
        #if canImport(UIKit)
        if UIPasteboard.general.hasURLs || UIPasteboard.general.hasStrings {
            rawString = UIPasteboard.general.url?.absoluteString ?? UIPasteboard.general.string
        }
        #elseif canImport(AppKit)
        rawString = NSPasteboard.general.string(forType: .string)
        #endif

        guard let candidate = rawString?.trimmingCharacters(in: .whitespacesAndNewlines),
              (candidate.hasPrefix("https://") || candidate.hasPrefix("http://")),
              !candidate.contains(" "),
              URL(string: candidate)?.host != nil else {
            return
        }

        let lastHandled = defaults.string(forKey: lastDismissedClipboardKey)
        let alreadyOpen = tabs.contains { $0.url == candidate }
        let alreadyClipped = clips.contains { $0.sourceUrl == candidate }
        if candidate != lastHandled && !alreadyOpen && !alreadyClipped {
            clipboardCandidateUrl = candidate
        }
    }

    public func dismissClipboardCandidate() {
        if let current = clipboardCandidateUrl {
            defaults.set(current, forKey: lastDismissedClipboardKey)
        }
        clipboardCandidateUrl = nil
    }

    // MARK: - Local Persistence

    private func makeEncoder() -> JSONEncoder {
        let enc = JSONEncoder()
        enc.dateEncodingStrategy = .iso8601
        return enc
    }

    private func makeDecoder() -> JSONDecoder {
        let dec = JSONDecoder()
        dec.dateDecodingStrategy = .iso8601
        return dec
    }

    private func loadFromLocalStorage() {
        let decoder = makeDecoder()

        if let data = defaults.data(forKey: clipsStorageKey),
           let decoded = try? decoder.decode([PrismClip].self, from: data) {
            self.allClips = decoded
        }

        if let data = defaults.data(forKey: foldersStorageKey),
           let decoded = try? decoder.decode([PrismFolder].self, from: data) {
            self.allFolders = decoded
        }

        if let data = defaults.data(forKey: pinsStorageKey),
           let decoded = try? decoder.decode([PrismPinnedSite].self, from: data),
           !decoded.isEmpty {
            self.allPinnedSites = decoded
        } else {
            self.allPinnedSites = PrismPinnedSite.defaultStarterSites(userId: AuthService.shared.currentUser?.id)
            savePinsLocally()
        }

        if let data = defaults.data(forKey: tabsStorageKey),
           let decoded = try? decoder.decode([PrismTabState].self, from: data) {
            // Never restore ephemeral private tabs from disk
            self.tabs = decoded.filter { !$0.isPrivate }
        }

        if let data = defaults.data(forKey: historyStorageKey),
           let decoded = try? decoder.decode([PrismHistoryEntry].self, from: data) {
            let cutoff = Date().addingTimeInterval(-TimeInterval(PrismHistoryEntry.maxRetentionDays * 86_400))
            self.historyEntries = decoded
                .filter { $0.lastVisitedAt >= cutoff }
                .sorted { $0.lastVisitedAt > $1.lastVisitedAt }
                .prefix(PrismHistoryEntry.maxEntries)
                .map { $0 }
        }

        if let data = defaults.data(forKey: closedTabsStorageKey),
           let decoded = try? decoder.decode([PrismClosedTabRecord].self, from: data) {
            self.recentlyClosedTabs = Array(decoded.prefix(PrismClosedTabRecord.maxEntries))
        }

        if let dismissedArr = defaults.stringArray(forKey: dismissedSuggestionsStorageKey) {
            self.dismissedSuggestionKeys = Set(dismissedArr)
        }

        self.isLocalOnlyMode = defaults.bool(forKey: localOnlyModeKey)
        if defaults.object(forKey: photoViewerPinnedKey) != nil {
            self.isPhotoViewerPinned = defaults.bool(forKey: photoViewerPinnedKey)
        } else {
            self.isPhotoViewerPinned = true
        }
        if let arr = defaults.stringArray(forKey: localOnlyClipIdsKey) {
            self.localOnlyClipIds = Set(arr.compactMap { UUID(uuidString: $0) })
        }
        if let arr = defaults.stringArray(forKey: localOnlyFolderIdsKey) {
            self.localOnlyFolderIds = Set(arr.compactMap { UUID(uuidString: $0) })
        }
        if let arr = defaults.stringArray(forKey: localOnlyPinIdsKey) {
            self.localOnlyPinIds = Set(arr.compactMap { UUID(uuidString: $0) })
        }

        pruneExpiredLocalTrash()

        if let activeIdStr = defaults.string(forKey: activeTabStorageKey),
           let uuid = UUID(uuidString: activeIdStr),
           tabs.contains(where: { $0.id == uuid }) {
            self.activeTabId = uuid
        } else {
            self.activeTabId = tabs.first?.id
        }

        // Restored background tabs don't have a live WebView yet until selected/woken.
        for idx in tabs.indices {
            if tabs[idx].id == activeTabId || tabs[idx].isStartPage {
                tabs[idx].isHibernated = false
            } else {
                tabs[idx].isHibernated = true
            }
        }
    }

    private func saveClipsLocally() {
        if let data = try? makeEncoder().encode(allClips) {
            defaults.set(data, forKey: clipsStorageKey)
        }
    }

    private func saveFoldersLocally() {
        if let data = try? makeEncoder().encode(allFolders) {
            defaults.set(data, forKey: foldersStorageKey)
        }
    }

    private func saveHistoryLocally() {
        if let data = try? makeEncoder().encode(historyEntries) {
            defaults.set(data, forKey: historyStorageKey)
        }
    }

    private func saveClosedTabsLocally() {
        if let data = try? makeEncoder().encode(recentlyClosedTabs) {
            defaults.set(data, forKey: closedTabsStorageKey)
        }
    }

    private func savePinsLocally() {
        if let data = try? makeEncoder().encode(allPinnedSites) {
            defaults.set(data, forKey: pinsStorageKey)
        }
    }

    private func saveTabsLocally() {
        let persistentTabs = tabs.filter { !$0.isPrivate }
        if let data = try? makeEncoder().encode(persistentTabs) {
            defaults.set(data, forKey: tabsStorageKey)
        }
        if let activeId = activeTabId {
            defaults.set(activeId.uuidString, forKey: activeTabStorageKey)
        }
    }

    // MARK: - Single-Active-Engine Tab & Hibernation Management

    private func ensureAtLeastOneTab() {
        if tabs.isEmpty {
            let startTab = PrismTabState(title: "Start Page")
            tabs = [startTab]
            activeTabId = startTab.id
        } else if activeTabId == nil || !tabs.contains(where: { $0.id == activeTabId }) {
            activeTabId = tabs.first?.id
        }
        enforceHibernationPolicy()
    }

    /// Ensures the active tab is marked awake (`isHibernated = false`) and updates `lastAccessedAt`.
    /// Background tabs keep their live/sleeping status until explicitly slept by engine idle timeout or RAM cap.
    public func enforceHibernationPolicy() {
        for idx in tabs.indices where tabs[idx].id == activeTabId {
            tabs[idx].isHibernated = false
            tabs[idx].lastAccessedAt = Date()
        }
        saveTabsLocally()
    }

    public func markTabHibernated(_ tabId: UUID, isHibernated: Bool) {
        guard let idx = tabs.firstIndex(where: { $0.id == tabId }) else { return }
        if tabs[idx].isHibernated != isHibernated {
            tabs[idx].isHibernated = isHibernated
            saveTabsLocally()
        }
    }

    public func selectPreviousTab() {
        guard tabs.count > 1,
              let activeId = activeTabId,
              let idx = tabs.firstIndex(where: { $0.id == activeId }),
              idx > 0 else { return }
        selectTab(tabs[idx - 1].id)
    }

    public func selectNextTab() {
        guard tabs.count > 1,
              let activeId = activeTabId,
              let idx = tabs.firstIndex(where: { $0.id == activeId }),
              idx + 1 < tabs.count else { return }
        selectTab(tabs[idx + 1].id)
    }

    public func selectTab(_ tabId: UUID) {
        guard tabs.contains(where: { $0.id == tabId }) else { return }
        activeTabId = tabId
        enforceHibernationPolicy()
    }

    @discardableResult
    public func openNewTab(url: String = "", title: String? = nil, isPrivate: Bool = false, selectImmediately: Bool = true) -> PrismTabState {
        if tabs.count >= PrismTabState.maxOpenTabs {
            // Evict least-recently-used background tab cleanly
            if let oldestIdx = tabs
                .enumerated()
                .filter({ $0.element.id != activeTabId })
                .min(by: { $0.element.lastAccessedAt < $1.element.lastAccessedAt })?.offset {
                tabs.remove(at: oldestIdx)
            }
        }

        let resolvedTitle = title ?? (url.isEmpty ? (isPrivate ? "Private Tab" : "Start Page") : PrismSearchEngine.extractCleanDomain(from: url))
        let newTab = PrismTabState(
            url: url,
            title: resolvedTitle,
            isPrivate: isPrivate,
            isHibernated: !selectImmediately && !url.isEmpty
        )
        tabs.append(newTab)
        if selectImmediately {
            activeTabId = newTab.id
            enforceHibernationPolicy()
        } else {
            saveTabsLocally()
        }
        return newTab
    }

    public func closeTab(_ tabId: UUID) {
        guard let idx = tabs.firstIndex(where: { $0.id == tabId }) else { return }
        let removedTab = tabs[idx]
        recordClosedTabIfEligible(removedTab)
        let wasActive = (activeTabId == tabId)
        tabs.remove(at: idx)
        if tabs.isEmpty {
            let fresh = PrismTabState(title: "Start Page")
            tabs = [fresh]
            activeTabId = fresh.id
        } else if wasActive {
            let nextIdx = min(idx, tabs.count - 1)
            activeTabId = tabs[nextIdx].id
        }
        enforceHibernationPolicy()
    }

    public func duplicateTab(_ tabId: UUID) {
        guard let tab = tabs.first(where: { $0.id == tabId }) else { return }
        openNewTab(url: tab.url, title: tab.title, isPrivate: tab.isPrivate)
    }

    public func closeOtherTabs(except tabId: UUID) {
        guard tabs.contains(where: { $0.id == tabId }) else { return }
        for closed in tabs where closed.id != tabId {
            recordClosedTabIfEligible(closed)
        }
        tabs.removeAll { $0.id != tabId }
        activeTabId = tabId
        enforceHibernationPolicy()
    }

    public func moveTab(id: UUID, beforeTargetId targetId: UUID) {
        guard id != targetId,
              let fromIndex = tabs.firstIndex(where: { $0.id == id }),
              let targetIndex = tabs.firstIndex(where: { $0.id == targetId }) else { return }
        let moving = tabs.remove(at: fromIndex)
        let insertIndex = fromIndex < targetIndex ? targetIndex - 1 : targetIndex
        tabs.insert(moving, at: max(0, min(insertIndex, tabs.count)))
        saveTabsLocally()
    }

    public func moveTab(id: UUID, offset delta: Int) {
        guard delta != 0,
              let fromIndex = tabs.firstIndex(where: { $0.id == id }) else { return }
        let targetIndex = max(0, min(tabs.count - 1, fromIndex + delta))
        guard targetIndex != fromIndex else { return }
        let moving = tabs.remove(at: fromIndex)
        tabs.insert(moving, at: targetIndex)
        saveTabsLocally()
    }

    // MARK: - Local Browsing History, Recently Closed Tabs & Omnibox Autocomplete (Zero Egress)

    private static func normalizeHistoryKey(_ rawUrl: String) -> String {
        var trimmed = rawUrl.trimmingCharacters(in: .whitespacesAndNewlines).lowercased()
        while trimmed.hasSuffix("/") && trimmed.count > 9 {
            trimmed.removeLast()
        }
        return trimmed
    }

    private static func isHistoryEligible(urlString: String, isPrivate: Bool) -> Bool {
        if isPrivate { return false }
        let trimmed = urlString.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmed.isEmpty, trimmed != "about:blank", let parsed = URL(string: trimmed) else { return false }
        let scheme = (parsed.scheme ?? "").lowercased()
        guard scheme == "http" || scheme == "https" else { return false }

        let host = (parsed.host ?? "").lowercased()
        let path = parsed.path.lowercased()
        let query = (parsed.query ?? "").lowercased()

        let blockedHosts = [
            "accounts.google.com", "appleid.apple.com", "login.microsoftonline.com", "login.live.com"
        ]
        if blockedHosts.contains(where: { host == $0 || host.hasSuffix("." + $0) }) { return false }
        if path.contains("/oauth") || path.contains("/auth/callback") || path.contains("/checkpoint") ||
           path.contains("two_factor") || query.contains("code=") && path.contains("callback") {
            return false
        }
        return true
    }

    public func recordHistoryVisit(url: String, title: String?, isPrivate: Bool) {
        guard Self.isHistoryEligible(urlString: url, isPrivate: isPrivate) else { return }
        let cleanUrl = url.trimmingCharacters(in: .whitespacesAndNewlines)
        let normKey = Self.normalizeHistoryKey(cleanUrl)
        let resolvedTitle = (title ?? "").trimmingCharacters(in: .whitespacesAndNewlines)
        let domain = PrismSearchEngine.extractCleanDomain(from: cleanUrl)
        let now = Date()

        if let existingIdx = historyEntries.firstIndex(where: { Self.normalizeHistoryKey($0.url) == normKey }) {
            var updated = historyEntries.remove(at: existingIdx)
            updated.url = cleanUrl
            updated.visitCount += 1
            updated.lastVisitedAt = now
            updated.domain = domain
            if !resolvedTitle.isEmpty {
                updated.title = resolvedTitle
            }
            historyEntries.insert(updated, at: 0)
        } else {
            let entry = PrismHistoryEntry(
                url: cleanUrl,
                title: resolvedTitle.isEmpty ? domain : resolvedTitle,
                domain: domain,
                visitCount: 1,
                lastVisitedAt: now
            )
            historyEntries.insert(entry, at: 0)
        }

        let cutoff = now.addingTimeInterval(-TimeInterval(PrismHistoryEntry.maxRetentionDays * 86_400))
        historyEntries = historyEntries
            .filter { $0.lastVisitedAt >= cutoff }
            .prefix(PrismHistoryEntry.maxEntries)
            .map { $0 }
        saveHistoryLocally()
    }

    public func deleteHistoryEntry(_ entryId: UUID) {
        historyEntries.removeAll { $0.id == entryId }
        saveHistoryLocally()
    }

    public func clearHistory(_ range: PrismHistoryClearRange) {
        switch range {
        case .lastHour:
            let cutoff = Date().addingTimeInterval(-3600)
            historyEntries.removeAll { $0.lastVisitedAt >= cutoff }
            recentlyClosedTabs.removeAll { $0.closedAt >= cutoff }
        case .today:
            let startOfDay = Calendar.current.startOfDay(for: Date())
            historyEntries.removeAll { $0.lastVisitedAt >= startOfDay }
            recentlyClosedTabs.removeAll { $0.closedAt >= startOfDay }
        case .allTime:
            historyEntries.removeAll()
            recentlyClosedTabs.removeAll()
        }
        saveHistoryLocally()
        saveClosedTabsLocally()
    }

    public func clearRecentlyClosedTabs() {
        recentlyClosedTabs.removeAll()
        saveClosedTabsLocally()
    }

    private func recordClosedTabIfEligible(_ tab: PrismTabState) {
        guard !tab.isPrivate, !tab.isStartPage else { return }
        let trimmed = tab.url.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmed.isEmpty, trimmed != "about:blank" else { return }
        let normKey = Self.normalizeHistoryKey(trimmed)
        recentlyClosedTabs.removeAll { Self.normalizeHistoryKey($0.url) == normKey }
        let rec = PrismClosedTabRecord(
            url: trimmed,
            title: tab.title,
            domain: tab.domain.isEmpty ? PrismSearchEngine.extractCleanDomain(from: trimmed) : tab.domain,
            faviconUrl: tab.faviconUrl
        )
        recentlyClosedTabs.insert(rec, at: 0)
        if recentlyClosedTabs.count > PrismClosedTabRecord.maxEntries {
            recentlyClosedTabs = Array(recentlyClosedTabs.prefix(PrismClosedTabRecord.maxEntries))
        }
        saveClosedTabsLocally()
    }

    @discardableResult
    public func reopenLastClosedTab() -> PrismTabState? {
        guard let first = recentlyClosedTabs.first else { return nil }
        return reopenClosedTab(first.id)
    }

    @discardableResult
    public func reopenClosedTab(_ id: UUID) -> PrismTabState? {
        guard let idx = recentlyClosedTabs.firstIndex(where: { $0.id == id }) else { return nil }
        let record = recentlyClosedTabs.remove(at: idx)
        saveClosedTabsLocally()
        return openNewTab(url: record.url, title: record.title, isPrivate: false, selectImmediately: true)
    }

    public func omniboxSuggestions(for query: String, limit: Int = 7) -> [PrismOmniboxSuggestion] {
        let q = query.trimmingCharacters(in: .whitespacesAndNewlines).lowercased()
        guard !q.isEmpty else { return [] }

        var results: [PrismOmniboxSuggestion] = []
        var seenUrls = Set<String>()

        func tryAdd(title: String, url: String, domain: String, source: PrismSuggestionSource, idPrefix: String) {
            guard results.count < limit else { return }
            let cleanUrl = url.trimmingCharacters(in: .whitespacesAndNewlines)
            guard !cleanUrl.isEmpty else { return }
            let normKey = Self.normalizeHistoryKey(cleanUrl)
            guard !seenUrls.contains(normKey), !dismissedSuggestionKeys.contains(normKey) else { return }
            let matchHay = "\(title) \(domain) \(cleanUrl)".lowercased()
            guard matchHay.contains(q) else { return }
            seenUrls.insert(normKey)
            results.append(PrismOmniboxSuggestion(
                id: "\(idPrefix)_\(normKey)",
                title: title.isEmpty ? domain : title,
                url: cleanUrl,
                domain: domain.isEmpty ? PrismSearchEngine.extractCleanDomain(from: cleanUrl) : domain,
                source: source
            ))
        }

        for pin in pinnedSites {
            tryAdd(title: pin.title, url: pin.url, domain: pin.domain, source: .pinned, idPrefix: "pin")
        }
        for clip in clips {
            tryAdd(title: clip.title, url: clip.sourceUrl, domain: clip.domain, source: .vault, idPrefix: "vault")
        }
        for h in historyEntries {
            tryAdd(title: h.title, url: h.url, domain: h.domain, source: .history, idPrefix: "hist")
        }
        return results
    }

    public func forgetAutocompleteSuggestion(_ suggestion: PrismOmniboxSuggestion) {
        let normKey = Self.normalizeHistoryKey(suggestion.url)
        if suggestion.source == .history {
            historyEntries.removeAll { Self.normalizeHistoryKey($0.url) == normKey }
            saveHistoryLocally()
        } else {
            dismissedSuggestionKeys.insert(normKey)
            defaults.set(Array(dismissedSuggestionKeys), forKey: dismissedSuggestionsStorageKey)
        }
    }

    public func resetDismissedSuggestions() {
        dismissedSuggestionKeys.removeAll()
        defaults.removeObject(forKey: dismissedSuggestionsStorageKey)
    }

    public func activeClip(matchingUrl rawUrl: String) -> PrismClip? {
        clips.first { $0.matchesActiveUrl(rawUrl) }
    }

    @discardableResult
    public func focusVaultClipIfPresent(forUrl rawUrl: String) -> PrismClip? {
        guard let match = activeClip(matchingUrl: rawUrl) else { return nil }
        focusedVaultClipId = match.id
        return match
    }

    public func updateActiveTabMetadata(
        url: String? = nil,
        title: String? = nil,
        scrollY: Double? = nil,
        isReaderMode: Bool? = nil,
        detectedRssUrl: String?? = nil,
        detectedRssTitle: String?? = nil
    ) {
        guard let activeId = activeTabId,
              let idx = tabs.firstIndex(where: { $0.id == activeId }) else { return }

        if let url = url, !url.isEmpty {
            tabs[idx].url = url
            tabs[idx].domain = PrismSearchEngine.extractCleanDomain(from: url)
            tabs[idx].faviconUrl = PrismSearchEngine.faviconURLString(for: url)
        }
        if let title = title, !title.isEmpty {
            tabs[idx].title = title
        }
        if let scrollY = scrollY {
            tabs[idx].scrollY = scrollY
        }
        if let isReaderMode = isReaderMode {
            tabs[idx].isReaderMode = isReaderMode
        }
        if let rssOpt = detectedRssUrl {
            tabs[idx].detectedRssUrl = rssOpt
        }
        if let rssTitleOpt = detectedRssTitle {
            tabs[idx].detectedRssTitle = rssTitleOpt
        }
        saveTabsLocally()
    }

    public func requestOpenInPrism(
        url: String,
        title: String? = nil,
        openInNewTab: Bool = false,
        isPrivate: Bool = false,
        autoTriggerCoPilot: PrismCoPilotAction? = nil
    ) {
        guard let safeUrl = PrismSearchEngine.resolveOmniboxInput(url, engine: SettingsService.shared.settings.prismSearchEngine) else {
            return
        }
        let finalUrl = safeUrl.absoluteString
        if openInNewTab || activeTab?.isPrivate != isPrivate {
            openNewTab(url: finalUrl, title: title, isPrivate: isPrivate)
        } else if let activeId = activeTabId, let idx = tabs.firstIndex(where: { $0.id == activeId }) {
            tabs[idx].url = finalUrl
            tabs[idx].domain = PrismSearchEngine.extractCleanDomain(from: finalUrl)
            tabs[idx].faviconUrl = PrismSearchEngine.faviconURLString(for: finalUrl)
            if let title = title, !title.isEmpty {
                tabs[idx].title = title
            }
            tabs[idx].isReaderMode = false
            saveTabsLocally()
        }
        pendingNavigationRequest = PrismNavigationRequest(
            url: finalUrl,
            title: title,
            openInNewTab: openInNewTab,
            isPrivate: isPrivate,
            autoTriggerCoPilot: autoTriggerCoPilot
        )
    }

    // MARK: - Vault Clipping Operations (Links, Quotes, Images/Crops, AI Summaries)

    @discardableResult
    public func saveLinkClip(
        url: String,
        title: String,
        previewImageUrl: String? = nil,
        userNote: String = "",
        tags: [String] = [],
        folderId: UUID? = nil
    ) -> PrismClip {
        if let existingIdx = allClips.firstIndex(where: { !$0.isDeleted && $0.clipType == .link && $0.sourceUrl == url }) {
            allClips[existingIdx].title = title.isEmpty ? allClips[existingIdx].title : title
            if !userNote.isEmpty { allClips[existingIdx].userNote = userNote }
            if !tags.isEmpty { allClips[existingIdx].tags = Array(Set(allClips[existingIdx].tags + tags)).sorted() }
            if let folderId, allClips[existingIdx].folderId == nil {
                allClips[existingIdx].folderId = folderId
            }
            allClips[existingIdx].updatedAt = Date()
            saveClipsLocally()
            let updated = allClips[existingIdx]
            Task { await pushClipToSupabase(updated) }
            return updated
        }

        let clip = PrismClip(
            userId: isLocalOnlyMode ? nil : AuthService.shared.currentUser?.id,
            clipType: .link,
            title: title.isEmpty ? PrismSearchEngine.extractCleanDomain(from: url) : title,
            sourceUrl: url,
            userNote: userNote,
            tags: tags,
            previewImageUrl: previewImageUrl,
            folderId: folderId
        )
        if isLocalOnlyMode {
            localOnlyClipIds.insert(clip.id)
            saveLocalOnlyIds()
        }
        allClips.insert(clip, at: 0)
        saveClipsLocally()
        Task { await pushClipToSupabase(clip) }
        return clip
    }

    @discardableResult
    public func toggleSaveLinkClip(
        url: String,
        title: String,
        previewImageUrl: String? = nil,
        folderId: UUID? = nil
    ) -> PrismVaultToggleResult {
        if let activeMatch = clips.first(where: { $0.matchesActiveUrl(url) }) {
            deleteClip(activeMatch.id)
            if focusedVaultClipId == activeMatch.id {
                focusedVaultClipId = nil
            }
            return .removed
        }

        if let trashedIdx = allClips.firstIndex(where: { $0.isDeleted && $0.matchesActiveUrl(url) }) {
            var recycled = allClips.remove(at: trashedIdx)
            let now = Date()
            recycled.isDeleted = false
            recycled.sourceUrl = url
            recycled.domain = PrismSearchEngine.extractCleanDomain(from: url)
            if !title.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty {
                recycled.title = title.trimmingCharacters(in: .whitespacesAndNewlines)
            }
            if let previewImageUrl, !previewImageUrl.isEmpty {
                recycled.previewImageUrl = previewImageUrl
            }
            if let folderId {
                recycled.folderId = folderId
            }
            recycled.createdAt = now
            recycled.updatedAt = now
            allClips.insert(recycled, at: 0)
            saveClipsLocally()
            focusedVaultClipId = recycled.id
            Task { await pushClipToSupabase(recycled) }
            return .restoredAsNew
        }

        let created = saveLinkClip(
            url: url,
            title: title,
            previewImageUrl: previewImageUrl,
            folderId: folderId
        )
        focusedVaultClipId = created.id
        return .added
    }

    @discardableResult
    public func saveQuoteClip(
        quoteText: String,
        sourceUrl: String,
        pageTitle: String,
        userNote: String = "",
        tags: [String] = [],
        folderId: UUID? = nil
    ) -> PrismClip {
        let clip = PrismClip(
            userId: isLocalOnlyMode ? nil : AuthService.shared.currentUser?.id,
            clipType: .quote,
            title: pageTitle.isEmpty ? PrismSearchEngine.extractCleanDomain(from: sourceUrl) : pageTitle,
            sourceUrl: sourceUrl,
            contentText: quoteText.trimmingCharacters(in: .whitespacesAndNewlines),
            userNote: userNote,
            tags: tags,
            folderId: folderId
        )
        if isLocalOnlyMode {
            localOnlyClipIds.insert(clip.id)
            saveLocalOnlyIds()
        }
        allClips.insert(clip, at: 0)
        saveClipsLocally()
        Task { await pushClipToSupabase(clip) }
        return clip
    }

    @discardableResult
    public func saveAISummaryClip(
        turn: PrismCoPilotTurn,
        tags: [String] = ["ai"],
        folderId: UUID? = nil
    ) -> PrismClip {
        var mdLines: [String] = [turn.responseMarkdown]
        if !turn.keyBullets.isEmpty {
            mdLines.append("")
            for b in turn.keyBullets {
                mdLines.append("• \(b)")
            }
        }
        let clip = PrismClip(
            userId: isLocalOnlyMode ? nil : AuthService.shared.currentUser?.id,
            clipType: .aiSummary,
            title: turn.pageTitle.isEmpty ? turn.prompt : "\(turn.pageTitle) — \(turn.prompt)",
            sourceUrl: turn.sourceUrl,
            contentText: mdLines.joined(separator: "\n"),
            tags: tags,
            folderId: folderId
        )
        if isLocalOnlyMode {
            localOnlyClipIds.insert(clip.id)
            saveLocalOnlyIds()
        }
        allClips.insert(clip, at: 0)
        saveClipsLocally()
        Task { await pushClipToSupabase(clip) }
        return clip
    }

    @discardableResult
    public func saveImageClip(
        rawImageData: Data?,
        remoteImageUrl: String? = nil,
        sourceUrl: String,
        title: String,
        tags: [String] = [],
        folderId: UUID? = nil
    ) async -> PrismClip {
        let clipId = UUID()
        var compressedPayload: PrismAttachmentManager.CompressedImagePayload? = nil
        var resolvedRawData = rawImageData

        if resolvedRawData == nil, let imgUrlStr = remoteImageUrl, let imgUrl = URL(string: imgUrlStr) {
            if let (downloaded, _) = try? await URLSession.shared.data(from: imgUrl) {
                resolvedRawData = downloaded
            }
        }

        if let data = resolvedRawData {
            compressedPayload = PrismAttachmentManager.shared.compressImageData(data)
            if let payload = compressedPayload {
                _ = try? PrismAttachmentManager.shared.saveLocalImageData(payload.data, for: clipId, ext: payload.fileExtension, persistent: isLocalOnlyMode)
            } else {
                _ = try? PrismAttachmentManager.shared.saveLocalImageData(data, for: clipId, ext: "jpg", persistent: isLocalOnlyMode)
            }
        }

        var clip = PrismClip(
            id: clipId,
            userId: isLocalOnlyMode ? nil : AuthService.shared.currentUser?.id,
            clipType: .image,
            title: title.isEmpty ? PrismSearchEngine.extractCleanDomain(from: sourceUrl) : title,
            sourceUrl: sourceUrl,
            tags: tags,
            previewImageUrl: remoteImageUrl,
            imageWidth: compressedPayload?.width,
            imageHeight: compressedPayload?.height,
            folderId: folderId
        )

        if isLocalOnlyMode {
            localOnlyClipIds.insert(clipId)
            saveLocalOnlyIds()
        } else if let userId = await effectiveUserIdAsync(),
                  let uploadBytes = compressedPayload?.data ?? resolvedRawData {
            if let storagePath = try? await PrismAttachmentManager.shared.uploadClipImage(
                clipId: clipId,
                data: uploadBytes,
                mimeType: compressedPayload?.mimeType ?? "image/jpeg",
                ext: compressedPayload?.fileExtension ?? "jpg",
                userId: userId
            ) {
                clip.storagePath = storagePath
            }
        }

        allClips.insert(clip, at: 0)
        saveClipsLocally()
        await pushClipToSupabase(clip)
        return clip
    }

    public func toggleFavoriteClip(_ clipId: UUID) {
        guard let idx = allClips.firstIndex(where: { $0.id == clipId }) else { return }
        allClips[idx].isFavorite.toggle()
        allClips[idx].updatedAt = Date()
        saveClipsLocally()
        let updated = allClips[idx]
        Task { await pushClipToSupabase(updated) }
    }

    public func updateClipTagsAndNote(_ clipId: UUID, userNote: String, tags: [String]) {
        guard let idx = allClips.firstIndex(where: { $0.id == clipId }) else { return }
        allClips[idx].userNote = userNote
        allClips[idx].tags = tags
            .map { $0.trimmingCharacters(in: CharacterSet(charactersIn: "# \t\n")).lowercased() }
            .filter { !$0.isEmpty }
        allClips[idx].updatedAt = Date()
        saveClipsLocally()
        let updated = allClips[idx]
        Task { await pushClipToSupabase(updated) }
    }

    public func deleteClip(_ clipId: UUID) {
        guard let idx = allClips.firstIndex(where: { $0.id == clipId }) else { return }
        allClips[idx].isDeleted = true
        allClips[idx].updatedAt = Date()
        if focusedVaultClipId == clipId {
            focusedVaultClipId = nil
        }
        let removed = allClips[idx]
        saveClipsLocally()
        // Keep image bytes intact during soft-delete so Trash Restore recovers full images.
        Task {
            await pushClipToSupabase(removed)
        }
    }

    public func deleteClips(_ clipIds: [UUID]) {
        guard !clipIds.isEmpty else { return }
        let idSet = Set(clipIds)
        let now = Date()
        var removedClips: [PrismClip] = []

        for idx in allClips.indices where idSet.contains(allClips[idx].id) && !allClips[idx].isDeleted {
            allClips[idx].isDeleted = true
            allClips[idx].updatedAt = now
            removedClips.append(allClips[idx])
        }
        guard !removedClips.isEmpty else { return }

        if let focused = focusedVaultClipId, idSet.contains(focused) {
            focusedVaultClipId = nil
        }
        saveClipsLocally()
        // Keep image bytes intact during soft-delete so Trash Restore recovers full images.
        Task {
            for removed in removedClips {
                await pushClipToSupabase(removed)
            }
        }
    }

    // MARK: - Trash / Recently Deleted (Restore, On-Demand Fetch & Hard Purge)

    private func pruneExpiredLocalTrash() {
        let expiredClips = allClips.filter { $0.isDeleted && PrismTrashRetention.isExpired(deletedAt: $0.updatedAt) }
        for clip in expiredClips {
            PrismAttachmentManager.shared.deleteLocalClipFiles(for: clip.id)
        }
        let hadExpiredClips = !expiredClips.isEmpty
        let hadExpiredFolders = allFolders.contains { $0.isDeleted && PrismTrashRetention.isExpired(deletedAt: $0.updatedAt) }
        let hadExpiredPins = allPinnedSites.contains { $0.isDeleted && PrismTrashRetention.isExpired(deletedAt: $0.updatedAt) }

        if hadExpiredClips {
            allClips.removeAll { $0.isDeleted && PrismTrashRetention.isExpired(deletedAt: $0.updatedAt) }
            saveClipsLocally()
        }
        if hadExpiredFolders {
            allFolders.removeAll { $0.isDeleted && PrismTrashRetention.isExpired(deletedAt: $0.updatedAt) }
            saveFoldersLocally()
        }
        if hadExpiredPins {
            allPinnedSites.removeAll { $0.isDeleted && PrismTrashRetention.isExpired(deletedAt: $0.updatedAt) }
            savePinsLocally()
        }
    }

    /// Loads soft-deleted items from Supabase strictly on-demand when opening Trash.
    public func loadRemoteTrash() async {
        pruneExpiredLocalTrash()
        guard !isLocalOnlyMode,
              SettingsService.shared.settings.cloudSyncEnabled,
              let userId = await effectiveUserIdAsync() else { return }

        isLoadingTrash = true
        defer { isLoadingTrash = false }

        let client = SupabaseService.shared.client
        let decoder = makeDecoder()

        do {
            let clipsResp = try await client
                .from("prism_clips")
                .select()
                .eq("user_id", value: userId)
                .eq("is_deleted", value: true)
                .order("updated_at", ascending: false)
                .limit(200)
                .execute()
            let remoteClips = try decoder.decode([PrismClip].self, from: clipsResp.data)
            for rc in remoteClips where !PrismTrashRetention.isExpired(deletedAt: rc.updatedAt) {
                if let idx = allClips.firstIndex(where: { $0.id == rc.id }) {
                    if rc.updatedAt >= allClips[idx].updatedAt { allClips[idx] = rc }
                } else {
                    allClips.append(rc)
                }
            }
            saveClipsLocally()
        } catch {
            print("[PrismStore] Trash clips fetch notice: \(error)")
        }

        do {
            let foldersResp = try await client
                .from("prism_folders")
                .select()
                .eq("user_id", value: userId)
                .eq("is_deleted", value: true)
                .order("updated_at", ascending: false)
                .limit(200)
                .execute()
            let remoteFolders = try decoder.decode([PrismFolder].self, from: foldersResp.data)
            for rf in remoteFolders where !PrismTrashRetention.isExpired(deletedAt: rf.updatedAt) {
                if let idx = allFolders.firstIndex(where: { $0.id == rf.id }) {
                    if rf.updatedAt >= allFolders[idx].updatedAt { allFolders[idx] = rf }
                } else {
                    allFolders.append(rf)
                }
            }
            saveFoldersLocally()
        } catch {
            print("[PrismStore] Trash folders fetch notice: \(error)")
        }

        do {
            let pinsResp = try await client
                .from("prism_pinned_sites")
                .select()
                .eq("user_id", value: userId)
                .eq("is_deleted", value: true)
                .order("updated_at", ascending: false)
                .limit(100)
                .execute()
            let remotePins = try decoder.decode([PrismPinnedSite].self, from: pinsResp.data)
            for rp in remotePins where !PrismTrashRetention.isExpired(deletedAt: rp.updatedAt) {
                if let idx = allPinnedSites.firstIndex(where: { $0.id == rp.id }) {
                    if rp.updatedAt >= allPinnedSites[idx].updatedAt { allPinnedSites[idx] = rp }
                } else {
                    allPinnedSites.append(rp)
                }
            }
            savePinsLocally()
        } catch {
            print("[PrismStore] Trash pins fetch notice: \(error)")
        }
    }

    public func restoreClip(_ clipId: UUID) {
        guard let idx = allClips.firstIndex(where: { $0.id == clipId && $0.isDeleted }) else { return }
        if let fId = allClips[idx].folderId, folder(by: fId) == nil {
            allClips[idx].folderId = nil
        }
        allClips[idx].isDeleted = false
        allClips[idx].updatedAt = Date()
        let restored = allClips[idx]
        saveClipsLocally()
        Task { await pushClipToSupabase(restored) }
    }

    public func restoreFolder(_ folderId: UUID) {
        guard let idx = allFolders.firstIndex(where: { $0.id == folderId && $0.isDeleted }) else { return }
        if let pId = allFolders[idx].parentId, folder(by: pId) == nil {
            allFolders[idx].parentId = nil
        }
        allFolders[idx].isDeleted = false
        allFolders[idx].updatedAt = Date()
        let restored = allFolders[idx]
        saveFoldersLocally()
        Task { await pushFolderToSupabase(restored) }
    }

    public func restorePinnedSite(_ pinId: UUID) {
        guard let idx = allPinnedSites.firstIndex(where: { $0.id == pinId && $0.isDeleted }) else { return }
        allPinnedSites[idx].isDeleted = false
        allPinnedSites[idx].updatedAt = Date()
        let restored = allPinnedSites[idx]
        savePinsLocally()
        Task { await pushPinToSupabase(restored) }
    }

    private struct PurgeTrashParams: Encodable {
        let p_clip_ids: [String]?
        let p_folder_ids: [String]?
        let p_pin_ids: [String]?
        let p_purge_all: Bool
    }

    private struct PurgeTrashResponse: Decodable {
        let storage_paths: [String]?
    }

    public func permanentlyDeleteTrashItems(
        clipIds: [UUID] = [],
        folderIds: [UUID] = [],
        pinIds: [UUID] = []
    ) async {
        let clipSet = Set(clipIds)
        let folderSet = Set(folderIds)
        let pinSet = Set(pinIds)
        guard !clipSet.isEmpty || !folderSet.isEmpty || !pinSet.isEmpty else { return }

        let targetClips = allClips.filter { $0.isDeleted && clipSet.contains($0.id) }
        var storagePaths = targetClips.compactMap(\.storagePath).filter { !$0.isEmpty }

        for clip in targetClips {
            PrismAttachmentManager.shared.deleteLocalClipFiles(for: clip.id)
        }

        allClips.removeAll { $0.isDeleted && clipSet.contains($0.id) }
        allFolders.removeAll { $0.isDeleted && folderSet.contains($0.id) }
        allPinnedSites.removeAll { $0.isDeleted && pinSet.contains($0.id) }
        let remoteClipSet = clipSet.subtracting(localOnlyClipIds)
        let remoteFolderSet = folderSet.subtracting(localOnlyFolderIds)
        let remotePinSet = pinSet.subtracting(localOnlyPinIds)
        localOnlyClipIds.subtract(clipSet)
        localOnlyFolderIds.subtract(folderSet)
        localOnlyPinIds.subtract(pinSet)
        saveLocalOnlyIds()
        saveClipsLocally()
        saveFoldersLocally()
        savePinsLocally()

        guard !isLocalOnlyMode,
              SettingsService.shared.settings.cloudSyncEnabled,
              !remoteClipSet.isEmpty || !remoteFolderSet.isEmpty || !remotePinSet.isEmpty,
              await effectiveUserIdAsync() != nil else { return }

        do {
            let params = PurgeTrashParams(
                p_clip_ids: remoteClipSet.isEmpty ? nil : remoteClipSet.map { $0.uuidString.lowercased() },
                p_folder_ids: remoteFolderSet.isEmpty ? nil : remoteFolderSet.map { $0.uuidString.lowercased() },
                p_pin_ids: remotePinSet.isEmpty ? nil : remotePinSet.map { $0.uuidString.lowercased() },
                p_purge_all: false
            )
            let response = try await SupabaseService.shared.client
                .rpc("purge_prism_trash", params: params)
                .execute()
            if let decoded = try? makeDecoder().decode(PurgeTrashResponse.self, from: response.data),
               let rpcPaths = decoded.storage_paths {
                storagePaths = Array(Set(storagePaths + rpcPaths))
            }
        } catch {
            print("[PrismStore] Hard purge RPC notice: \(error)")
        }

        await PrismAttachmentManager.shared.removeRemoteStoragePaths(storagePaths)
    }

    public func emptyTrash() async {
        let localTrashedClips = allClips.filter(\.isDeleted)
        var storagePaths = localTrashedClips.compactMap(\.storagePath).filter { !$0.isEmpty }
        for clip in localTrashedClips {
            PrismAttachmentManager.shared.deleteLocalClipFiles(for: clip.id)
        }

        let removedClipIds = Set(allClips.filter(\.isDeleted).map(\.id))
        let removedFolderIds = Set(allFolders.filter(\.isDeleted).map(\.id))
        let removedPinIds = Set(allPinnedSites.filter(\.isDeleted).map(\.id))
        allClips.removeAll(where: \.isDeleted)
        allFolders.removeAll(where: \.isDeleted)
        allPinnedSites.removeAll(where: \.isDeleted)
        localOnlyClipIds.subtract(removedClipIds)
        localOnlyFolderIds.subtract(removedFolderIds)
        localOnlyPinIds.subtract(removedPinIds)
        saveLocalOnlyIds()
        saveClipsLocally()
        saveFoldersLocally()
        savePinsLocally()

        guard !isLocalOnlyMode,
              SettingsService.shared.settings.cloudSyncEnabled,
              await effectiveUserIdAsync() != nil else { return }

        do {
            let params = PurgeTrashParams(p_clip_ids: nil, p_folder_ids: nil, p_pin_ids: nil, p_purge_all: true)
            let response = try await SupabaseService.shared.client
                .rpc("purge_prism_trash", params: params)
                .execute()
            if let decoded = try? makeDecoder().decode(PurgeTrashResponse.self, from: response.data),
               let rpcPaths = decoded.storage_paths {
                storagePaths = Array(Set(storagePaths + rpcPaths))
            }
        } catch {
            print("[PrismStore] Empty trash RPC notice: \(error)")
        }

        await PrismAttachmentManager.shared.removeRemoteStoragePaths(storagePaths)
    }

    // MARK: - Hierarchical Vault Folders

    public func childFolders(of parentId: UUID?) -> [PrismFolder] {
        folders.filter { $0.parentId == parentId }
    }

    public func folder(by id: UUID?) -> PrismFolder? {
        guard let id else { return nil }
        return folders.first { $0.id == id }
    }

    public func folderBreadcrumb(for folderId: UUID?) -> [PrismFolder] {
        var chain: [PrismFolder] = []
        var visited = Set<UUID>()
        var cursor = folderId
        while let id = cursor, !visited.contains(id), let f = folder(by: id) {
            visited.insert(id)
            chain.append(f)
            cursor = f.parentId
        }
        return chain.reversed()
    }

    public func descendantFolderIds(of folderId: UUID) -> Set<UUID> {
        var result: Set<UUID> = [folderId]
        var queue: [UUID] = [folderId]
        while !queue.isEmpty {
            let current = queue.removeFirst()
            for child in folders where child.parentId == current && !result.contains(child.id) {
                result.insert(child.id)
                queue.append(child.id)
            }
        }
        return result
    }

    public func flattenedFolderHierarchy(excluding excludedRootId: UUID? = nil) -> [PrismFolderNode] {
        let excluded: Set<UUID> = excludedRootId.map { descendantFolderIds(of: $0) } ?? []
        var result: [PrismFolderNode] = []
        var visited = Set<UUID>()

        func walk(parentId: UUID?, depth: Int) {
            for f in folders where f.parentId == parentId && !excluded.contains(f.id) && !visited.contains(f.id) {
                visited.insert(f.id)
                result.append(PrismFolderNode(folder: f, depth: depth))
                walk(parentId: f.id, depth: depth + 1)
            }
        }

        walk(parentId: nil, depth: 0)

        // Append any orphan folders whose parent was soft-deleted remotely or missing locally
        for f in folders where !excluded.contains(f.id) && !visited.contains(f.id) {
            visited.insert(f.id)
            result.append(PrismFolderNode(folder: f, depth: 0))
            walk(parentId: f.id, depth: 1)
        }
        return result
    }

    public func clipCount(inFolder folderId: UUID?, includeSubfolders: Bool = true) -> Int {
        guard let folderId else {
            return clips.filter { $0.folderId == nil }.count
        }
        if includeSubfolders {
            let ids = descendantFolderIds(of: folderId)
            return clips.filter { clip in clip.folderId.map { ids.contains($0) } ?? false }.count
        }
        return clips.filter { $0.folderId == folderId }.count
    }

    @discardableResult
    public func createFolder(
        name: String = PrismFolder.defaultName,
        parentId: UUID? = nil,
        colorHex: String = PrismFolder.defaultColorHex
    ) -> PrismFolder {
        let validatedParent = parentId.flatMap { folder(by: $0)?.id }
        let siblingMaxOrder = childFolders(of: validatedParent).map(\.sortOrder).max() ?? -1
        let created = PrismFolder(
            userId: isLocalOnlyMode ? nil : AuthService.shared.currentUser?.id,
            parentId: validatedParent,
            name: name,
            colorHex: colorHex,
            sortOrder: siblingMaxOrder + 1
        )
        if isLocalOnlyMode {
            localOnlyFolderIds.insert(created.id)
            saveLocalOnlyIds()
        }
        allFolders.append(created)
        saveFoldersLocally()
        Task { await pushFolderToSupabase(created) }
        return created
    }

    public func updateFolder(
        _ folderId: UUID,
        name: String? = nil,
        colorHex: String? = nil,
        parentId: UUID?? = nil
    ) {
        guard let idx = allFolders.firstIndex(where: { $0.id == folderId && !$0.isDeleted }) else { return }
        if let name {
            let trimmed = name.trimmingCharacters(in: .whitespacesAndNewlines)
            allFolders[idx].name = trimmed.isEmpty ? PrismFolder.defaultName : trimmed
        }
        if let colorHex, !colorHex.isEmpty {
            allFolders[idx].colorHex = colorHex
        }
        if let newParentOpt = parentId {
            if let newParentId = newParentOpt {
                let forbidden = descendantFolderIds(of: folderId)
                if !forbidden.contains(newParentId), folder(by: newParentId) != nil {
                    allFolders[idx].parentId = newParentId
                }
            } else {
                allFolders[idx].parentId = nil
            }
        }
        allFolders[idx].updatedAt = Date()
        let updated = allFolders[idx]
        saveFoldersLocally()
        Task { await pushFolderToSupabase(updated) }
    }

    /// Moves clips (single or batch) into `folderId` (`nil` = Unfiled / Root).
    public func moveClips(_ clipIds: [UUID], toFolder folderId: UUID?) {
        let idSet = Set(clipIds)
        guard !idSet.isEmpty else { return }
        let targetFolderId = folderId.flatMap { folder(by: $0)?.id }
        let now = Date()
        var modifiedClips: [PrismClip] = []
        for idx in allClips.indices where idSet.contains(allClips[idx].id) && !allClips[idx].isDeleted {
            guard allClips[idx].folderId != targetFolderId else { continue }
            allClips[idx].folderId = targetFolderId
            allClips[idx].updatedAt = now
            modifiedClips.append(allClips[idx])
        }
        guard !modifiedClips.isEmpty else { return }
        saveClipsLocally()
        Task {
            for clip in modifiedClips {
                await pushClipToSupabase(clip)
            }
        }
    }

    /// Safely deletes a folder WITHOUT losing any clips:
    /// direct clips and direct child folders are re-parented to the deleted folder's `parentId`.
    /// Deletes a folder either safely (`deleteContents: false`, re-parenting direct clips and child folders)
    /// or recursively (`deleteContents: true`, soft-deleting the folder, nested subfolders, and all clips inside to Vault Trash).
    public func deleteFolder(_ folderId: UUID, deleteContents: Bool = false) {
        guard let fIdx = allFolders.firstIndex(where: { $0.id == folderId && !$0.isDeleted }) else { return }
        let fallbackParentId = allFolders[fIdx].parentId
        let now = Date()
        var modifiedClips: [PrismClip] = []
        var modifiedFolders: [PrismFolder] = []

        if deleteContents {
            let subtreeIds = descendantFolderIds(of: folderId)
            var deletedClipIds: Set<UUID> = []

            for idx in allClips.indices where !allClips[idx].isDeleted {
                if let clipFolderId = allClips[idx].folderId, subtreeIds.contains(clipFolderId) {
                    allClips[idx].isDeleted = true
                    allClips[idx].updatedAt = now
                    modifiedClips.append(allClips[idx])
                    deletedClipIds.insert(allClips[idx].id)
                }
            }

            if let focused = focusedVaultClipId, deletedClipIds.contains(focused) {
                focusedVaultClipId = nil
            }

            for idx in allFolders.indices where !allFolders[idx].isDeleted && subtreeIds.contains(allFolders[idx].id) {
                allFolders[idx].isDeleted = true
                allFolders[idx].updatedAt = now
                modifiedFolders.append(allFolders[idx])
            }

            saveClipsLocally()
            saveFoldersLocally()

            Task {
                for clip in modifiedClips {
                    await pushClipToSupabase(clip)
                }
                for folder in modifiedFolders {
                    await pushFolderToSupabase(folder)
                }
            }
            return
        }

        for idx in allClips.indices where !allClips[idx].isDeleted && allClips[idx].folderId == folderId {
            allClips[idx].folderId = fallbackParentId
            allClips[idx].updatedAt = now
            modifiedClips.append(allClips[idx])
        }

        for idx in allFolders.indices where !allFolders[idx].isDeleted && allFolders[idx].parentId == folderId {
            allFolders[idx].parentId = fallbackParentId
            allFolders[idx].updatedAt = now
            modifiedFolders.append(allFolders[idx])
        }

        allFolders[fIdx].isDeleted = true
        allFolders[fIdx].updatedAt = now
        let removedFolder = allFolders[fIdx]

        saveClipsLocally()
        saveFoldersLocally()

        Task {
            for clip in modifiedClips {
                await pushClipToSupabase(clip)
            }
            for child in modifiedFolders {
                await pushFolderToSupabase(child)
            }
            await pushFolderToSupabase(removedFolder)
        }
    }

    // MARK: - Pinned Speed Dial Operations

    public func isPinned(url: String) -> Bool {
        let domain = PrismSearchEngine.extractCleanDomain(from: url)
        return pinnedSites.contains { $0.url.caseInsensitiveCompare(url) == .orderedSame || $0.domain == domain }
    }

    public func togglePinSite(title: String, url: String) {
        let cleanTitle = title.isEmpty ? PrismSearchEngine.extractCleanDomain(from: url) : title
        if let idx = allPinnedSites.firstIndex(where: { !$0.isDeleted && $0.url.caseInsensitiveCompare(url) == .orderedSame }) {
            allPinnedSites[idx].isDeleted = true
            allPinnedSites[idx].updatedAt = Date()
            let updated = allPinnedSites[idx]
            savePinsLocally()
            Task { await pushPinToSupabase(updated) }
        } else {
            let pin = PrismPinnedSite(
                userId: isLocalOnlyMode ? nil : AuthService.shared.currentUser?.id,
                title: cleanTitle,
                url: url,
                displayOrder: pinnedSites.count
            )
            if isLocalOnlyMode {
                localOnlyPinIds.insert(pin.id)
                saveLocalOnlyIds()
            }
            allPinnedSites.append(pin)
            savePinsLocally()
            Task { await pushPinToSupabase(pin) }
        }
    }

    public func deletePinnedSite(_ pinId: UUID) {
        guard let idx = allPinnedSites.firstIndex(where: { $0.id == pinId }) else { return }
        allPinnedSites[idx].isDeleted = true
        allPinnedSites[idx].updatedAt = Date()
        let updated = allPinnedSites[idx]
        savePinsLocally()
        Task { await pushPinToSupabase(updated) }
    }

    // MARK: - 1-Tap Bridges to TagDoS & News

    @discardableResult
    public func sendClipToTagdos(_ clip: PrismClip) -> TagDoQuickNote {
        var lines: [String] = []
        if !clip.contentText.isEmpty {
            lines.append("> \(clip.contentText.replacingOccurrences(of: "\n", with: "\n> "))")
            lines.append("")
        }
        if !clip.userNote.isEmpty {
            lines.append(clip.userNote)
            lines.append("")
        }
        lines.append("🔗 [\(clip.domain.isEmpty ? clip.sourceUrl : clip.domain)](\(clip.sourceUrl))")

        let mergedTags = Array(Set(["prism"] + clip.tags)).sorted()
        let tagLine = mergedTags.map { "#\($0)" }.joined(separator: " ")
        lines.append(tagLine)

        let note = TagdosStore.shared.createQuickNote(
            title: "💎 \(clip.title)",
            content: lines.joined(separator: "\n"),
            tags: mergedTags
        )

        if let idx = allClips.firstIndex(where: { $0.id == clip.id }) {
            allClips[idx].tagdosNoteId = note.id
            allClips[idx].updatedAt = Date()
            saveClipsLocally()
            let updated = allClips[idx]
            Task { await pushClipToSupabase(updated) }
        }
        return note
    }

    public func sendTasksToTagdosQuickNote(tasks: [String], pageTitle: String, sourceUrl: String) {
        guard !tasks.isEmpty else { return }
        var lines = tasks.map { "- [ ] \($0)" }
        lines.append("")
        lines.append("🔗 [\(pageTitle.isEmpty ? sourceUrl : pageTitle)](\(sourceUrl))")
        lines.append("#prism #tasks")

        _ = TagdosStore.shared.createQuickNote(
            title: "🎯 Tasks: \(pageTitle.isEmpty ? PrismSearchEngine.extractCleanDomain(from: sourceUrl) : pageTitle)",
            content: lines.joined(separator: "\n"),
            tags: ["prism", "tasks"]
        )
    }

    public func saveUrlToNewsReadLater(url: String, title: String, previewImageUrl: String? = nil, summary: String = "") {
        let article = NewsArticle(
            title: title.isEmpty ? PrismSearchEngine.extractCleanDomain(from: url) : title,
            link: url,
            publishDate: Date(),
            imageUrl: previewImageUrl ?? "",
            description: summary,
            publicationName: PrismSearchEngine.extractCleanDomain(from: url),
            publicationIconUrl: PrismSearchEngine.faviconURLString(for: url)
        )
        if !SavedArticlesService.shared.isReadLater(url: url) {
            SavedArticlesService.shared.toggleReadLater(for: article)
        }
    }

    public func isFeedSubscribedInNews(feedUrl: String) -> Bool {
        NewsService.shared.feeds.contains { $0.url.caseInsensitiveCompare(feedUrl) == .orderedSame }
    }

    public func subscribeFeedInNews(feedUrl: String, title: String, siteUrl: String) {
        guard !isFeedSubscribedInNews(feedUrl: feedUrl) else { return }
        let cleanName = title.isEmpty ? PrismSearchEngine.extractCleanDomain(from: siteUrl) : title
        NewsService.shared.addFeed(
            name: cleanName,
            url: feedUrl,
            iconUrl: PrismSearchEngine.faviconURLString(for: siteUrl),
            category: .tech
        )
    }

    // MARK: - Share Extension App Group Queue Ingestion

    public static func enqueueSharedItem(_ item: PrismPendingShareItem) {
        let suite = UserDefaults(suiteName: GroupDefaults.suiteName) ?? .standard
        let decoder = JSONDecoder()
        decoder.dateDecodingStrategy = .iso8601
        let encoder = JSONEncoder()
        encoder.dateEncodingStrategy = .iso8601

        var queue: [PrismPendingShareItem] = []
        if let existing = suite.data(forKey: pendingSharesStorageKey),
           let decoded = try? decoder.decode([PrismPendingShareItem].self, from: existing) {
            queue = decoded
        }
        queue.append(item)
        if let encoded = try? encoder.encode(queue) {
            suite.set(encoded, forKey: pendingSharesStorageKey)
        }
    }

    public func consumePendingSharedItems() {
        guard let data = defaults.data(forKey: Self.pendingSharesStorageKey),
              let pending = try? makeDecoder().decode([PrismPendingShareItem].self, from: data),
              !pending.isEmpty else {
            return
        }
        defaults.removeObject(forKey: Self.pendingSharesStorageKey)

        for item in pending {
            switch item.clipType {
            case .quote:
                saveQuoteClip(
                    quoteText: item.text,
                    sourceUrl: item.url.isEmpty ? "https://shared.local" : item.url,
                    pageTitle: item.title.isEmpty ? "Shared Quote" : item.title,
                    tags: ["shared"]
                )
            case .image:
                if let fileName = item.localImageFileName {
                    let fileUrl = PrismAttachmentManager.shared.cacheDirectoryURL.appendingPathComponent(fileName)
                    let imgData = try? Data(contentsOf: fileUrl)
                    try? FileManager.default.removeItem(at: fileUrl)
                    Task {
                        await saveImageClip(
                            rawImageData: imgData,
                            sourceUrl: item.url.isEmpty ? "https://shared.local" : item.url,
                            title: item.title.isEmpty ? "Shared Image" : item.title,
                            tags: ["shared"]
                        )
                    }
                }
            case .link, .aiSummary:
                if !item.url.isEmpty {
                    saveLinkClip(
                        url: item.url,
                        title: item.title,
                        userNote: item.text,
                        tags: ["shared"]
                    )
                    if item.openImmediatelyInPrism {
                        requestOpenInPrism(url: item.url, title: item.title, openInNewTab: true)
                    }
                }
            }
        }
    }

    // MARK: - Lean Supabase Cloud Synchronization (`updated_at` Watermark + Realtime)

    private func effectiveUserIdAsync() async -> String? {
        if let id = AuthService.shared.currentUser?.id, id != "guest" {
            return id.lowercased()
        }
        if let stored = GroupDefaults.shared.userDefaults.string(forKey: "supabase_user_id"), stored != "guest" {
            return stored.lowercased()
        }
        if let session = try? await SupabaseService.shared.client.auth.session {
            let uid = session.user.id.uuidString.lowercased()
            if uid != "guest" { return uid }
        }
        return nil
    }

    public func syncWithSupabase(forceFullPull: Bool = false) async {
        guard !isLocalOnlyMode else { return }
        guard SettingsService.shared.settings.cloudSyncEnabled else { return }
        guard let userId = await effectiveUserIdAsync() else { return }

        isSyncing = true
        defer { isSyncing = false }

        let client = SupabaseService.shared.client
        let decoder = makeDecoder()

        // 1. Incremental Delta Pull for `prism_clips`
        do {
            let lastClipWatermark = forceFullPull ? nil : defaults.string(forKey: clipsWatermarkKey)
            var query = client
                .from("prism_clips")
                .select()
                .eq("user_id", value: userId)

            if let wm = lastClipWatermark, !wm.isEmpty {
                query = query.gt("updated_at", value: wm)
            } else {
                query = query.eq("is_deleted", value: false)
            }

            let response = try await query
                .order("updated_at", ascending: false)
                .limit(200)
                .execute()

            let remoteClips = try decoder.decode([PrismClip].self, from: response.data)
            var merged = allClips
            var newestDate: Date? = nil
            for rc in remoteClips {
                if newestDate == nil || rc.updatedAt > newestDate! {
                    newestDate = rc.updatedAt
                }
                if let idx = merged.firstIndex(where: { $0.id == rc.id }) {
                    if rc.updatedAt >= merged[idx].updatedAt {
                        merged[idx] = rc
                    }
                } else if !rc.isDeleted {
                    merged.append(rc)
                }
            }
            allClips = merged
            saveClipsLocally()
            if let maxDate = newestDate {
                defaults.set(ISO8601DateFormatter().string(from: maxDate), forKey: clipsWatermarkKey)
            }
        } catch {
            print("[PrismStore] Supabase clips sync notice: \(error)")
        }

        // 2. Incremental Delta Pull for `prism_folders`
        do {
            let lastFolderWatermark = forceFullPull ? nil : defaults.string(forKey: foldersWatermarkKey)
            var query = client
                .from("prism_folders")
                .select()
                .eq("user_id", value: userId)

            if let wm = lastFolderWatermark, !wm.isEmpty {
                query = query.gt("updated_at", value: wm)
            } else {
                query = query.eq("is_deleted", value: false)
            }

            let response = try await query
                .order("sort_order", ascending: true)
                .limit(200)
                .execute()

            let remoteFolders = try decoder.decode([PrismFolder].self, from: response.data)
            if !remoteFolders.isEmpty {
                var merged = allFolders
                var newestDate: Date? = nil
                for rf in remoteFolders {
                    if newestDate == nil || rf.updatedAt > newestDate! {
                        newestDate = rf.updatedAt
                    }
                    if let idx = merged.firstIndex(where: { $0.id == rf.id }) {
                        if rf.updatedAt >= merged[idx].updatedAt {
                            merged[idx] = rf
                        }
                    } else if !rf.isDeleted {
                        merged.append(rf)
                    }
                }
                allFolders = merged
                saveFoldersLocally()
                if let maxDate = newestDate {
                    defaults.set(ISO8601DateFormatter().string(from: maxDate), forKey: foldersWatermarkKey)
                }
            }
        } catch {
            print("[PrismStore] Supabase folders sync notice: \(error)")
        }

        // 3. Incremental Delta Pull for `prism_pinned_sites`
        do {
            let lastPinWatermark = forceFullPull ? nil : defaults.string(forKey: pinsWatermarkKey)
            var query = client
                .from("prism_pinned_sites")
                .select()
                .eq("user_id", value: userId)

            if let wm = lastPinWatermark, !wm.isEmpty {
                query = query.gt("updated_at", value: wm)
            } else {
                query = query.eq("is_deleted", value: false)
            }

            let response = try await query
                .order("display_order", ascending: true)
                .limit(100)
                .execute()
            let remotePins = try decoder.decode([PrismPinnedSite].self, from: response.data)
            if !remotePins.isEmpty {
                var merged = allPinnedSites
                var newestDate: Date? = nil
                for rp in remotePins {
                    if newestDate == nil || rp.updatedAt > newestDate! {
                        newestDate = rp.updatedAt
                    }
                    if let idx = merged.firstIndex(where: { $0.id == rp.id || $0.url.caseInsensitiveCompare(rp.url) == .orderedSame }) {
                        if rp.updatedAt >= merged[idx].updatedAt {
                            merged[idx] = rp
                        }
                    } else if !rp.isDeleted {
                        merged.append(rp)
                    }
                }
                allPinnedSites = merged
                savePinsLocally()
                if let maxDate = newestDate {
                    defaults.set(ISO8601DateFormatter().string(from: maxDate), forKey: pinsWatermarkKey)
                }
            }
        } catch {
            print("[PrismStore] Supabase pins sync notice: \(error)")
        }
    }

    private func pushClipToSupabase(_ clip: PrismClip) async {
        guard !isLocalOnlyMode,
              !localOnlyClipIds.contains(clip.id),
              SettingsService.shared.settings.cloudSyncEnabled,
              let userId = await effectiveUserIdAsync() else { return }
        var payload = clip
        payload.userId = userId
        lastLocalPushAt = Date()
        _ = try? await SupabaseService.shared.client
            .from("prism_clips")
            .upsert(payload, onConflict: "id", returning: .minimal)
            .execute()
    }

    private func pushFolderToSupabase(_ folder: PrismFolder) async {
        guard !isLocalOnlyMode,
              !localOnlyFolderIds.contains(folder.id),
              SettingsService.shared.settings.cloudSyncEnabled,
              let userId = await effectiveUserIdAsync() else { return }
        var payload = folder
        payload.userId = userId
        if payload.parentId == payload.id { payload.parentId = nil }
        lastLocalPushAt = Date()
        _ = try? await SupabaseService.shared.client
            .from("prism_folders")
            .upsert(payload, onConflict: "id", returning: .minimal)
            .execute()
    }

    private func pushPinToSupabase(_ pin: PrismPinnedSite) async {
        guard !isLocalOnlyMode,
              !localOnlyPinIds.contains(pin.id),
              SettingsService.shared.settings.cloudSyncEnabled,
              let userId = await effectiveUserIdAsync() else { return }
        var payload = pin
        payload.userId = userId
        payload.id = PrismPinnedSite.deterministicId(userId: userId, url: pin.url)
        lastLocalPushAt = Date()
        _ = try? await SupabaseService.shared.client
            .from("prism_pinned_sites")
            .upsert(payload, onConflict: "id", returning: .minimal)
            .execute()
    }

    private func scheduleRealtimeSync() {
        guard !isLocalOnlyMode else { return }
        guard Date().timeIntervalSince(lastLocalPushAt) >= 6.0 else { return }
        realtimeDebounceTask?.cancel()
        realtimeDebounceTask = Task { @MainActor [weak self] in
            try? await Task.sleep(nanoseconds: 2_500_000_000)
            guard let self = self, !Task.isCancelled else { return }
            guard !self.isLocalOnlyMode else { return }
            guard Date().timeIntervalSince(self.lastLocalPushAt) >= 6.0 else { return }
            await self.syncWithSupabase()
        }
    }

    private func setupRealtimeSubscription() async {
        guard !isLocalOnlyMode else { return }
        guard let userId = await effectiveUserIdAsync() else { return }
        if realtimeChannel != nil { return }

        let client = SupabaseService.shared.client
        let channel = client.channel("daily_prism_\(userId)")

        let clipChanges = channel.postgresChange(
            AnyAction.self,
            schema: "public",
            table: "prism_clips",
            filter: .eq("user_id", value: userId)
        )

        let folderChanges = channel.postgresChange(
            AnyAction.self,
            schema: "public",
            table: "prism_folders",
            filter: .eq("user_id", value: userId)
        )

        let pinChanges = channel.postgresChange(
            AnyAction.self,
            schema: "public",
            table: "prism_pinned_sites",
            filter: .eq("user_id", value: userId)
        )

        do {
            try await channel.subscribeWithError()
            self.realtimeChannel = channel

            Task { [weak self] in
                for await _ in clipChanges {
                    self?.scheduleRealtimeSync()
                }
            }
            Task { [weak self] in
                for await _ in folderChanges {
                    self?.scheduleRealtimeSync()
                }
            }
            Task { [weak self] in
                for await _ in pinChanges {
                    self?.scheduleRealtimeSync()
                }
            }
        } catch {}
    }
}
