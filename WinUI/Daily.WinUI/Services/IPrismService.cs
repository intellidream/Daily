using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Daily.Models;

namespace Daily_WinUI.Services;

public interface IPrismService
{
    event EventHandler? DataChanged;

    IReadOnlyList<PrismClip> Clips { get; }
    IReadOnlyList<PrismFolder> Folders { get; }
    IReadOnlyList<PrismPinnedSite> PinnedSites { get; }
    IReadOnlyList<PrismTabState> Tabs { get; }
    IReadOnlyList<PrismHistoryEntry> HistoryEntries { get; }
    IReadOnlyList<PrismClosedTabRecord> RecentlyClosedTabs { get; }
    IReadOnlyList<PrismClip> TrashedClips { get; }
    IReadOnlyList<PrismFolder> TrashedFolders { get; }
    IReadOnlyList<PrismPinnedSite> TrashedPinnedSites { get; }
    bool IsLoadingTrash { get; }
    bool IsLocalOnlyMode { get; }
    bool IsPhotoViewerPinned { get; }
    string? ActiveTabId { get; }
    string? PendingUrlRequest { get; }
    string? ClipboardCandidateUrl { get; }

    void SetLocalOnlyMode(bool enabled);
    void SetPhotoViewerPinned(bool pinned);
    bool IsLocalOnlyClip(string clipId);

    Task EnsureLoadedAsync();
    Task SyncWithRemoteAsync();

    PrismTabState? GetActiveTab();
    void SelectTab(string tabId);
    void SelectPreviousTab();
    void SelectNextTab();
    void MarkTabHibernated(string tabId, bool isHibernated);
    PrismTabState OpenNewTab(string url = "", string? title = null, bool isPrivate = false, bool selectImmediately = true);
    void DuplicateTab(string tabId);
    void CloseTab(string tabId);
    void CloseOtherTabs(string exceptTabId);
    void MoveTab(string tabId, string targetTabId);
    void MoveTabByOffset(string tabId, int delta);
    void UpdateActiveTabMetadata(
        string? url = null,
        string? title = null,
        int? scrollY = null,
        bool? isReaderMode = null,
        string? detectedRssUrl = "__keep__",
        string? detectedRssTitle = "__keep__");

    void RequestOpenUrlInPrism(string rawUrl, string? title = null, bool openInNewTab = false);
    string? ConsumePendingUrlRequest();
    void CheckClipboardCandidate(string? rawClipboardText, bool enabled);
    void DismissClipboardCandidate();

    Task<PrismClip> SaveLinkClipAsync(string url, string title, string? previewImageUrl = null, string userNote = "", IReadOnlyList<string>? tags = null, string? folderId = null);
    Task<PrismClip> SaveQuoteClipAsync(string quoteText, string sourceUrl, string pageTitle, string userNote = "", IReadOnlyList<string>? tags = null, string? folderId = null);
    Task<PrismClip> SaveAiSummaryClipAsync(PrismCoPilotTurn turn, string? folderId = null);
    Task<PrismClip> SaveImageClipAsync(byte[]? rawImageBytes, string? remoteImageUrl, string sourceUrl, string title, int? width = null, int? height = null, IReadOnlyList<string>? tags = null, string? folderId = null);

    Task ToggleFavoriteClipAsync(string clipId);
    Task DeleteClipAsync(string clipId);
    Task DeleteClipsAsync(IEnumerable<string> clipIds);
    string? GetCachedClipImagePath(string clipId);
    Task<string?> ResolveClipImageLocalPathAsync(PrismClip clip, CancellationToken ct = default);

    IReadOnlyList<PrismFolder> ChildFolders(string? parentId);
    PrismFolder? GetFolderById(string? folderId);
    IReadOnlyList<PrismFolder> GetFolderBreadcrumb(string? folderId);
    HashSet<string> GetDescendantFolderIds(string folderId);
    IReadOnlyList<PrismFolderNode> GetFlattenedFolderHierarchy(string? excludingRootId = null);
    int GetClipCount(string? folderId, bool includeSubfolders = true);
    Task<PrismFolder> CreateFolderAsync(string name = PrismFolder.DefaultName, string? parentId = null, string colorHex = PrismFolder.DefaultColorHex);
    Task UpdateFolderAsync(string folderId, string? name = null, string? colorHex = null, bool updateParent = false, string? newParentId = null);
    Task MoveClipsAsync(IEnumerable<string> clipIds, string? targetFolderId);
    Task DeleteFolderAsync(string folderId, bool deleteContents = false);

    Task TogglePinSiteAsync(string title, string url);
    Task DeletePinnedSiteAsync(string pinId);

    Task SendClipToTagdosAsync(PrismClip clip);
    Task SendTasksToTagdosAsync(IReadOnlyList<string> tasks, string pageTitle, string sourceUrl);
    Task SaveClipToReadLaterAsync(PrismClip clip);
    Task SubscribeRssFeedAsync(string feedUrl, string feedTitle);

    Task<PrismCoPilotTurn> RunCoPilotActionAsync(
        PrismCoPilotAction action,
        string pageTitle,
        string sourceUrl,
        string bodyText,
        string? selectedText,
        CancellationToken ct = default);

    Task<PrismCoPilotTurn> AskCoPilotQuestionAsync(
        string question,
        string pageTitle,
        string sourceUrl,
        string bodyText,
        string? selectedText,
        CancellationToken ct = default);

    Task RecordHistoryVisitAsync(string url, string? title, bool isPrivate);
    Task DeleteHistoryEntryAsync(string entryId);
    Task ClearHistoryAsync(PrismHistoryClearRange range);
    IReadOnlyList<PrismOmniboxSuggestion> GetOmniboxSuggestions(string query, int limit = 8);
    void ForgetAutocompleteSuggestion(PrismOmniboxSuggestion suggestion);
    void ResetDismissedSuggestions();
    PrismClip? FindActiveClipMatchingUrl(string? url);
    Task<PrismVaultToggleResult> ToggleSaveLinkClipAsync(string url, string title, string? previewImageUrl = null, string? folderId = null);
    PrismTabState? ReopenLastClosedTab();
    PrismTabState? ReopenClosedTab(string closedTabId);
    void ClearRecentlyClosedTabs();

    Task LoadRemoteTrashAsync(CancellationToken ct = default);
    Task RestoreClipAsync(string clipId);
    Task RestoreFolderAsync(string folderId);
    Task RestorePinnedSiteAsync(string pinId);
    Task<PrismTrashPurgeResult> PermanentlyDeleteTrashItemsAsync(
        IEnumerable<string>? clipIds = null,
        IEnumerable<string>? folderIds = null,
        IEnumerable<string>? pinIds = null);
    Task<PrismTrashPurgeResult> EmptyTrashAsync();
}
