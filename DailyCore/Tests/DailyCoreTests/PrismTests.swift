import XCTest
@testable import DailyCore

final class PrismTests: XCTestCase {

    func testOmniboxResolvesUrlsDomainsAndQueriesSafely() {
        // Explicit HTTPS
        let full = PrismSearchEngine.resolveOmniboxInput("https://pragmaticengineer.com/p/ai", engine: .google)
        XCTAssertEqual(full?.absoluteString, "https://pragmaticengineer.com/p/ai")

        // Bare domain -> HTTPS upgrade
        let bare = PrismSearchEngine.resolveOmniboxInput("github.com/apple/swift", engine: .google)
        XCTAssertEqual(bare?.absoluteString, "https://github.com/apple/swift")

        // Natural language query -> Search Engine URL
        let query = PrismSearchEngine.resolveOmniboxInput("swift 6 strict concurrency", engine: .perplexity)
        XCTAssertEqual(query?.host, "www.perplexity.ai")
        XCTAssertTrue(query?.absoluteString.contains("swift%206%20strict%20concurrency") == true)

        // Dangerous schemes strictly blocked
        XCTAssertNil(PrismSearchEngine.resolveOmniboxInput("javascript:alert(1)", engine: .google))
        XCTAssertNil(PrismSearchEngine.resolveOmniboxInput("file:///etc/passwd", engine: .google))
        XCTAssertNil(PrismSearchEngine.resolveOmniboxInput("data:text/html,<h1>x</h1>", engine: .google))
    }

    func testPrismClipPostgrestSnakeCaseSerialization() throws {
        let clip = PrismClip(
            userId: "00000000-0000-0000-0000-000000000001",
            clipType: .quote,
            title: "Architecture Notes",
            sourceUrl: "https://www.example.com/post",
            contentText: "Keep background tabs hibernated for 0% idle CPU.",
            userNote: "Key invariant",
            tags: ["prism", "perf"],
            isFavorite: true
        )

        let encoder = JSONEncoder()
        encoder.dateEncodingStrategy = .iso8601
        let data = try encoder.encode(clip)
        let rawJson = try XCTUnwrap(String(data: data, encoding: .utf8))

        XCTAssertTrue(rawJson.contains("\"clip_type\":\"quote\""))
        XCTAssertTrue(rawJson.contains("\"source_url\":\"https:\\/\\/www.example.com\\/post\"") || rawJson.contains("\"source_url\":\"https://www.example.com/post\""))
        XCTAssertTrue(rawJson.contains("\"domain\":\"example.com\""))

        let decoder = JSONDecoder()
        decoder.dateDecodingStrategy = .iso8601
        let decoded = try decoder.decode(PrismClip.self, from: data)
        XCTAssertEqual(decoded.id, clip.id)
        XCTAssertEqual(decoded.clipType, .quote)
        XCTAssertEqual(decoded.domain, "example.com")
        XCTAssertEqual(decoded.tags, ["prism", "perf"])
    }

    func testContentBlockerRulesValidJSONWithAllowlist() throws {
        let json = PrismWebScripts.contentBlockerRulesJSON(allowlistedDomains: ["github.com", "substack.com"])
        let parsed = try JSONSerialization.jsonObject(with: Data(json.utf8)) as? [[String: Any]]
        XCTAssertNotNil(parsed)
        XCTAssertGreaterThan(parsed?.count ?? 0, 10)

        let firstTrigger = parsed?.first?["trigger"] as? [String: Any]
        let unlessDomains = firstTrigger?["unless-domain"] as? [String]
        XCTAssertEqual(unlessDomains, ["*github.com", "*substack.com"])
    }

    @MainActor
    func testTabHibernationAndMaxTabsInvariant() {
        let store = PrismStore.shared
        // Start clean on a single tab
        let seed = store.openNewTab(url: "https://apple.com", title: "Apple")
        store.closeOtherTabs(except: seed.id)

        let first = store.openNewTab(url: "https://github.com", title: "GitHub")
        let second = store.openNewTab(url: "https://news.ycombinator.com", title: "HN")
        XCTAssertEqual(store.activeTabId, second.id)

        // Opening 15 tabs must NOT vanish earlier tabs
        for i in 0..<15 {
            _ = store.openNewTab(url: "https://example.com/\(i)", title: "Tab \(i)")
        }
        XCTAssertTrue(store.tabs.contains(where: { $0.id == first.id }))
        XCTAssertTrue(store.tabs.contains(where: { $0.id == second.id }))
        XCTAssertEqual(store.tabs.count, 18)

        // Explicit sleep & wake transitions
        store.markTabHibernated(first.id, isHibernated: true)
        XCTAssertEqual(store.tabs.first(where: { $0.id == first.id })?.isHibernated, true)
        store.selectTab(first.id)
        XCTAssertEqual(store.tabs.first(where: { $0.id == first.id })?.isHibernated, false)

        // Step next / previous navigation
        let beforePrevId = store.activeTabId
        store.selectNextTab()
        XCTAssertNotEqual(store.activeTabId, beforePrevId)
        store.selectPreviousTab()
        XCTAssertEqual(store.activeTabId, beforePrevId)

        // Background tab stays unselected and hibernated until clicked
        let activeBeforeBg = store.activeTabId
        let bgTab = store.openNewTab(url: "https://example.com/bg", title: "Background", selectImmediately: false)
        XCTAssertEqual(store.activeTabId, activeBeforeBg)
        XCTAssertEqual(store.tabs.first(where: { $0.id == bgTab.id })?.isHibernated, true)

        // Safety ceiling at maxOpenTabs (50)
        for i in 0..<45 {
            _ = store.openNewTab(url: "https://cap.example.com/\(i)", title: "Cap \(i)")
        }
        XCTAssertLessThanOrEqual(store.tabs.count, PrismTabState.maxOpenTabs)
    }

    func testDeterministicCoPilotFallback() {
        let turn = PrismCoPilotService.shared.buildDeterministicTurn(
            displayPrompt: "✨ TL;DR Summary",
            pageTitle: "Benchmark Report",
            pageUrl: "https://example.com/bench",
            bodyText: """
            Prism reduces PostgREST egress by 92% through monotonic updated_at watermarks and client-side JPEG compression.

            Background tab hibernation keeps memory steady under 120 MB even across 8 open research tabs on macOS and iOS.
            """,
            selectedText: ""
        )
        XCTAssertFalse(turn.isAiGenerated)
        XCTAssertTrue(turn.responseMarkdown.contains("92%"))
        XCTAssertFalse(turn.keyBullets.isEmpty)
        XCTAssertFalse(turn.extractedTasks.isEmpty)
    }

    @MainActor
    func testHierarchicalVaultFoldersMoveAndSafeDelete() {
        let store = PrismStore.shared
        let root = store.createFolder(name: "Research", colorHex: "#0A84FF")
        let child = store.createFolder(name: "Subtopics", parentId: root.id, colorHex: "#5E5CE6")
        let grandChild = store.createFolder(name: "Archive", parentId: child.id)

        // Default name fallback on blank rename + cycle prevention
        let blankNamed = store.createFolder(name: "   ", parentId: nil)
        XCTAssertEqual(blankNamed.name, PrismFolder.defaultName)
        store.updateFolder(root.id, parentId: grandChild.id)
        XCTAssertNil(store.folder(by: root.id)?.parentId, "Must reject cyclic parent assignment")

        let clipA = store.saveQuoteClip(
            quoteText: "Folder hierarchy clip A",
            sourceUrl: "https://example.com/a",
            pageTitle: "Clip A",
            folderId: child.id
        )
        let clipB = store.saveQuoteClip(
            quoteText: "Folder hierarchy clip B",
            sourceUrl: "https://example.com/b",
            pageTitle: "Clip B"
        )

        XCTAssertEqual(store.clipCount(inFolder: root.id, includeSubfolders: true), 1)
        XCTAssertEqual(store.clipCount(inFolder: root.id, includeSubfolders: false), 0)

        // Bulk move clipB into child
        store.moveClips([clipB.id], toFolder: child.id)
        XCTAssertEqual(store.clipCount(inFolder: child.id, includeSubfolders: false), 2)

        // Safe delete `child`: clipA & clipB and `grandChild` must re-parent to `root`, zero clips lost
        store.deleteFolder(child.id)
        XCTAssertNil(store.folder(by: child.id))
        XCTAssertEqual(store.clips.first(where: { $0.id == clipA.id })?.folderId, root.id)
        XCTAssertEqual(store.clips.first(where: { $0.id == clipB.id })?.folderId, root.id)
        XCTAssertEqual(store.folder(by: grandChild.id)?.parentId, root.id)

        // Cleanup test artifacts
        store.deleteClip(clipA.id)
        store.deleteClip(clipB.id)
        store.deleteFolder(grandChild.id)
        store.deleteFolder(root.id)
        store.deleteFolder(blankNamed.id)
    }

    @MainActor
    func testLocalHistoryPrivacyDeduplicationAndAutocomplete() {
        let store = PrismStore.shared
        store.clearHistory(.allTime)

        // Private tabs & OAuth interstitials must NEVER be recorded
        store.recordHistoryVisit(url: "https://private.example.com/secret", title: "Secret", isPrivate: true)
        store.recordHistoryVisit(url: "https://accounts.google.com/v3/signin", title: "Sign In", isPrivate: false)
        XCTAssertTrue(store.historyEntries.isEmpty)

        // Valid visit + deduplication increments visitCount
        store.recordHistoryVisit(url: "https://swift.org/documentation/", title: "Swift Docs", isPrivate: false)
        store.recordHistoryVisit(url: "https://swift.org/documentation", title: "Swift Documentation", isPrivate: false)
        XCTAssertEqual(store.historyEntries.count, 1)
        XCTAssertEqual(store.historyEntries.first?.visitCount, 2)
        XCTAssertEqual(store.historyEntries.first?.title, "Swift Documentation")

        // Omnibox autocomplete merges history
        let suggestions = store.omniboxSuggestions(for: "swift")
        XCTAssertTrue(suggestions.contains(where: { $0.url.contains("swift.org/documentation") }))

        // Closing a tab captures it into Recently Closed Tabs and reopens cleanly
        let tempTab = store.openNewTab(url: "https://developer.apple.com", title: "Apple Dev")
        store.closeTab(tempTab.id)
        XCTAssertEqual(store.recentlyClosedTabs.first?.url, "https://developer.apple.com")
        let reopened = store.reopenLastClosedTab()
        XCTAssertEqual(reopened?.url, "https://developer.apple.com")

        if let reopenedId = reopened?.id {
            store.closeTab(reopenedId)
        }
        XCTAssertFalse(store.recentlyClosedTabs.isEmpty)
        store.clearHistory(.allTime)
        XCTAssertTrue(store.historyEntries.isEmpty)
        XCTAssertTrue(store.recentlyClosedTabs.isEmpty)

        // Independent clearRecentlyClosedTabs() works even without calling clearHistory()
        let extraTab = store.openNewTab(url: "https://webkit.org", title: "WebKit")
        store.closeTab(extraTab.id)
        XCTAssertFalse(store.recentlyClosedTabs.isEmpty)
        store.clearRecentlyClosedTabs()
        XCTAssertTrue(store.recentlyClosedTabs.isEmpty)
    }

    @MainActor
    func testTrashRestoreAndHardPurgeSemantics() async {
        let store = PrismStore.shared
        let folder = store.createFolder(name: "Temp Folder")
        let clip = store.saveQuoteClip(
            quoteText: "Recoverable quote",
            sourceUrl: "https://example.com/trash-test",
            pageTitle: "Trash Test Clip",
            folderId: folder.id
        )

        store.deleteClip(clip.id)
        XCTAssertTrue(store.trashedClips.contains(where: { $0.id == clip.id }))
        XCTAssertFalse(store.clips.contains(where: { $0.id == clip.id }))

        // Soft-delete the parent folder then restore the clip: orphaned folderId resets cleanly to nil
        store.deleteFolder(folder.id)
        store.restoreClip(clip.id)
        XCTAssertEqual(store.clips.first(where: { $0.id == clip.id })?.folderId, nil)

        // Restore folder too, verify retention helper
        store.restoreFolder(folder.id)
        XCTAssertTrue(store.folders.contains(where: { $0.id == folder.id }))
        XCTAssertEqual(PrismTrashRetention.daysRemaining(deletedAt: Date()), 30)

        // Permanently purge both test items
        store.deleteClip(clip.id)
        store.deleteFolder(folder.id)
        await store.permanentlyDeleteTrashItems(clipIds: [clip.id], folderIds: [folder.id])
        XCTAssertFalse(store.allClips.contains(where: { $0.id == clip.id }))
        XCTAssertFalse(store.allFolders.contains(where: { $0.id == folder.id }))
    }

    @MainActor
    func testLiveSupabaseSync() async throws {
        await PrismStore.shared.syncWithSupabase(forceFullPull: true)
        XCTAssertGreaterThanOrEqual(PrismStore.shared.allClips.count, 1)
        XCTAssertFalse(PrismStore.shared.clips.isEmpty)
    }

    func testLinkThumbnailResolutionAndActiveUrlMatching() {
        let directJpg = PrismClip(clipType: .link, title: "Photo", sourceUrl: "https://cdn.example.com/pic.jpg")
        XCTAssertEqual(directJpg.resolvedLinkThumbnailUrl, "https://cdn.example.com/pic.jpg")

        let xMedia = PrismClip(clipType: .link, title: "Post media", sourceUrl: "https://pbs.twimg.com/media/AbCdEf?format=webp&name=large")
        XCTAssertEqual(xMedia.resolvedLinkThumbnailUrl, "https://pbs.twimg.com/media/AbCdEf?format=webp&name=large")

        let ogArticle = PrismClip(clipType: .link, title: "Article", sourceUrl: "https://example.com/news/1", previewImageUrl: "https://example.com/og.png")
        XCTAssertEqual(ogArticle.resolvedLinkThumbnailUrl, "https://example.com/og.png")

        let plainPage = PrismClip(clipType: .link, title: "Page", sourceUrl: "https://example.com/about")
        XCTAssertNil(plainPage.resolvedLinkThumbnailUrl)

        let imageClip = PrismClip(clipType: .image, title: "Saved Image", sourceUrl: "https://example.com/pic.jpg", previewImageUrl: "https://example.com/pic.jpg")
        XCTAssertNil(imageClip.resolvedLinkThumbnailUrl)

        XCTAssertTrue(plainPage.matchesActiveUrl("HTTPS://EXAMPLE.COM/about/#top"))
        XCTAssertFalse(plainPage.matchesActiveUrl("https://example.com/contact"))
    }

    @MainActor
    func testTabReorderAutocompleteForgetAndSmartVaultToggleRecycling() {
        let store = PrismStore.shared
        let firstTab = store.openNewTab(url: "https://example.com/tab-a", title: "Tab A")
        let secondTab = store.openNewTab(url: "https://example.com/tab-b", title: "Tab B")
        defer {
            store.closeTab(firstTab.id)
            store.closeTab(secondTab.id)
        }

        let beforeOrder = store.tabs.map(\.id)
        if let idxA = beforeOrder.firstIndex(of: firstTab.id),
           let idxB = beforeOrder.firstIndex(of: secondTab.id), idxA < idxB {
            store.moveTab(id: secondTab.id, beforeTargetId: firstTab.id)
            let afterOrder = store.tabs.map(\.id)
            XCTAssertTrue(afterOrder.firstIndex(of: secondTab.id)! < afterOrder.firstIndex(of: firstTab.id)!)
        }

        let uniqueUrl = "https://forget-test-\(UUID().uuidString.lowercased()).example.com/docs"
        store.recordHistoryVisit(url: uniqueUrl, title: "Forget Me Docs", isPrivate: false)
        let suggestionsBefore = store.omniboxSuggestions(for: "Forget Me Docs", limit: 10)
        XCTAssertTrue(suggestionsBefore.contains(where: { $0.url == uniqueUrl }))
        if let match = suggestionsBefore.first(where: { $0.url == uniqueUrl }) {
            store.forgetAutocompleteSuggestion(match)
        }
        let suggestionsAfter = store.omniboxSuggestions(for: "Forget Me Docs", limit: 10)
        XCTAssertFalse(suggestionsAfter.contains(where: { $0.url == uniqueUrl }))
        store.resetDismissedSuggestions()

        let toggleUrl = "https://toggle-test-\(UUID().uuidString.lowercased()).example.com/article"
        let addResult = store.toggleSaveLinkClip(url: toggleUrl, title: "Original Title")
        XCTAssertEqual(addResult, .added)
        let createdId = store.clips.first(where: { $0.matchesActiveUrl(toggleUrl) })?.id
        XCTAssertNotNil(createdId)

        let removeResult = store.toggleSaveLinkClip(url: toggleUrl, title: "Original Title")
        XCTAssertEqual(removeResult, .removed)
        XCTAssertNil(store.clips.first(where: { $0.matchesActiveUrl(toggleUrl) }))
        XCTAssertNotNil(store.trashedClips.first(where: { $0.id == createdId }))

        let readdResult = store.toggleSaveLinkClip(url: toggleUrl, title: "Re-Added Title")
        XCTAssertEqual(readdResult, .restoredAsNew)
        let matchingAll = store.allClips.filter { $0.matchesActiveUrl(toggleUrl) }
        XCTAssertEqual(matchingAll.count, 1)
        XCTAssertEqual(matchingAll.first?.id, createdId)
        XCTAssertEqual(matchingAll.first?.isDeleted, false)
        XCTAssertEqual(matchingAll.first?.title, "Re-Added Title")

        if let cid = createdId {
            store.deleteClip(cid)
            Task { await store.permanentlyDeleteTrashItems(clipIds: [cid]) }
        }
    }

    @MainActor
    func testBulkDeleteClipsAndRecursiveFolderDelete() {
        let store = PrismStore.shared
        let rootFolder = store.createFolder(name: "Bulk Delete Root")
        let childFolder = store.createFolder(name: "Bulk Delete Child", parentId: rootFolder.id)
        let outsideClip = store.saveLinkClip(
            url: "https://outside-\(UUID().uuidString.lowercased()).example.com",
            title: "Outside Clip"
        )
        let bulkClipA = store.saveLinkClip(
            url: "https://bulka-\(UUID().uuidString.lowercased()).example.com",
            title: "Bulk Clip A"
        )
        let bulkClipB = store.saveLinkClip(
            url: "https://bulkb-\(UUID().uuidString.lowercased()).example.com",
            title: "Bulk Clip B"
        )
        let nestedRootClip = store.saveLinkClip(
            url: "https://nestedroot-\(UUID().uuidString.lowercased()).example.com",
            title: "Nested Root Clip",
            folderId: rootFolder.id
        )
        let nestedChildClip = store.saveLinkClip(
            url: "https://nestedchild-\(UUID().uuidString.lowercased()).example.com",
            title: "Nested Child Clip",
            folderId: childFolder.id
        )

        store.deleteClips([bulkClipA.id, bulkClipB.id])
        XCTAssertNil(store.clips.first(where: { $0.id == bulkClipA.id }))
        XCTAssertNil(store.clips.first(where: { $0.id == bulkClipB.id }))
        XCTAssertNotNil(store.trashedClips.first(where: { $0.id == bulkClipA.id }))
        XCTAssertNotNil(store.trashedClips.first(where: { $0.id == bulkClipB.id }))
        XCTAssertNotNil(store.clips.first(where: { $0.id == outsideClip.id }))

        store.deleteFolder(rootFolder.id, deleteContents: true)
        XCTAssertNil(store.folder(by: rootFolder.id))
        XCTAssertNil(store.folder(by: childFolder.id))
        XCTAssertNil(store.clips.first(where: { $0.id == nestedRootClip.id }))
        XCTAssertNil(store.clips.first(where: { $0.id == nestedChildClip.id }))
        XCTAssertNotNil(store.trashedFolders.first(where: { $0.id == rootFolder.id }))
        XCTAssertNotNil(store.trashedFolders.first(where: { $0.id == childFolder.id }))
        XCTAssertNotNil(store.trashedClips.first(where: { $0.id == nestedRootClip.id }))
        XCTAssertNotNil(store.trashedClips.first(where: { $0.id == nestedChildClip.id }))
        XCTAssertNotNil(store.clips.first(where: { $0.id == outsideClip.id }))

        let createdClipIds = [outsideClip.id, bulkClipA.id, bulkClipB.id, nestedRootClip.id, nestedChildClip.id]
        store.deleteClips([outsideClip.id])
        Task {
            await store.permanentlyDeleteTrashItems(
                clipIds: createdClipIds,
                folderIds: [rootFolder.id, childFolder.id]
            )
        }
    }

    func testPhotoViewerFileSupportAndByteFormatting() {
        XCTAssertTrue(PrismPhotoFileSupport.isSupportedImageExtension("jpg"))
        XCTAssertTrue(PrismPhotoFileSupport.isSupportedImageExtension(".PNG"))
        XCTAssertTrue(PrismPhotoFileSupport.isSupportedImageExtension("heic"))
        XCTAssertTrue(PrismPhotoFileSupport.isSupportedImageExtension("webp"))
        XCTAssertTrue(PrismPhotoFileSupport.isSupportedImageExtension("AVIF"))
        XCTAssertFalse(PrismPhotoFileSupport.isSupportedImageExtension("pdf"))
        XCTAssertFalse(PrismPhotoFileSupport.isSupportedImageExtension("mp4"))
        XCTAssertFalse(PrismPhotoFileSupport.isSupportedImageExtension(""))

        XCTAssertTrue(PrismPhotoFileSupport.isSupportedImageURL(URL(fileURLWithPath: "/tmp/sample.jpeg")))
        XCTAssertFalse(PrismPhotoFileSupport.isSupportedImageURL(URL(fileURLWithPath: "/tmp/notes.txt")))

        XCTAssertEqual(PrismPhotoFileSupport.formatByteCount(512), "512 B")
        XCTAssertEqual(PrismPhotoFileSupport.formatByteCount(2048), "2 KB")
        XCTAssertEqual(PrismPhotoFileSupport.formatByteCount(1_572_864), "1.5 MB")
        XCTAssertEqual(PrismPhotoFileSupport.formatByteCount(2_147_483_648), "2.00 GB")
    }
}
