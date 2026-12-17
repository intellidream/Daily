using System.Collections.Generic;
using Daily.Models;
using Xunit;

namespace Daily.Prism.Tests;

public sealed class PrismModelsTests
{
    [Fact]
    public void ResolveOmniboxInput_WithDangerousScheme_ReturnsNull()
    {
        // Arrange
        const string dangerous = "javascript:alert(1)";

        // Act
        string? result = PrismSearchEngineHelper.ResolveOmniboxInput(dangerous);

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public void ResolveOmniboxInput_WithBareDomain_PrependsHttps()
    {
        // Arrange
        const string bareDomain = "news.ycombinator.com";

        // Act
        string? result = PrismSearchEngineHelper.ResolveOmniboxInput(bareDomain);

        // Assert
        Assert.Equal("https://news.ycombinator.com", result);
    }

    [Fact]
    public void ResolveOmniboxInput_WithSearchQuery_BuildsEngineSearchUrl()
    {
        // Arrange
        const string query = "winui 3 webview2 npu";

        // Act
        string? result = PrismSearchEngineHelper.ResolveOmniboxInput(query, PrismSearchEngine.DuckDuckGo);

        // Assert
        Assert.Equal("https://duckduckgo.com/?q=winui%203%20webview2%20npu", result);
    }

    [Fact]
    public void ShouldBlockRequest_ThirdPartyTrackerWhenShieldActive_ReturnsTrue()
    {
        // Arrange
        const string requestUrl = "https://pagead2.googlesyndication.com/pagead/js/adsbygoogle.js";
        const string pageUrl = "https://arstechnica.com/gadgets/2026/11/test/";

        // Act
        bool blocked = PrismShieldRules.ShouldBlockRequest(requestUrl, pageUrl, shieldEnabled: true, allowlistDomains: null);

        // Assert
        Assert.True(blocked);
    }

    [Fact]
    public void ShouldBlockRequest_WhenDomainAllowlisted_ReturnsFalse()
    {
        // Arrange
        const string requestUrl = "https://securepubads.g.doubleclick.net/tag/js/gpt.js";
        const string pageUrl = "https://www.theverge.com/tech";
        var allowlist = new List<string> { "theverge.com" };

        // Act
        bool blocked = PrismShieldRules.ShouldBlockRequest(requestUrl, pageUrl, shieldEnabled: true, allowlistDomains: allowlist);

        // Assert
        Assert.False(blocked);
    }

    [Fact]
    public void DeterministicId_SameUserAndNormalizedUrl_ProducesIdenticalUuid()
    {
        // Arrange
        const string userId = "88888888-4444-4444-4444-121212121212";

        // Act
        string idA = PrismPinnedSite.DeterministicId(userId, "https://Substack.com/inbox/");
        string idB = PrismPinnedSite.DeterministicId(userId, "https://substack.com/inbox");

        // Assert
        Assert.Equal(idA, idB);
        Assert.True(System.Guid.TryParse(idA, out _));
    }

    [Fact]
    public void PrismTabState_MaxOpenTabs_AllowsResearchScaleWithoutEarlyEviction()
    {
        Assert.Equal(50, PrismTabState.MaxOpenTabs);
        Assert.Equal(8, PrismTabState.DefaultMaxLiveWebViews);
        Assert.Equal("15m", PrismTabState.FormatShortSleepLabel(15));
        Assert.Equal("Off", PrismTabState.FormatShortSleepLabel(0));
    }

    [Fact]
    public void PrismFolder_AndClipFolderId_PreserveBackwardCompatibility()
    {
        var unfiledClip = new PrismClip { Title = "Legacy Clip", SourceUrl = "https://example.com" };
        Assert.Null(unfiledClip.FolderId);

        var root = new PrismFolder { Name = "Work", ColorHex = "#0A84FF" };
        var child = new PrismFolder { ParentId = root.Id, Name = "Specs" };
        Assert.Equal(root.Id, child.ParentId);
        Assert.Equal(PrismFolder.DefaultName, new PrismFolder().Name);
    }

    [Fact]
    public void PrismHistoryAndTrashRetention_EnforceBoundsAndExpiration()
    {
        var now = new System.DateTime(2026, 12, 17, 12, 0, 0, System.DateTimeKind.Utc);
        var entry = new PrismHistoryEntry
        {
            Url = "https://example.com/article",
            NormalizedUrl = "https://example.com/article",
            Title = "Article",
            Domain = "example.com",
            VisitCount = 3,
            LastVisitedAt = now,
            FirstVisitedAt = now.AddDays(-2)
        };
        Assert.Equal(3, entry.VisitCount);
        Assert.Equal("example.com", entry.Domain);

        var closed = new PrismClosedTabRecord
        {
            Url = "https://developer.android.com",
            Title = "Android Docs",
            Domain = "developer.android.com",
            ClosedAt = now
        };
        Assert.Equal("Android Docs", closed.Title);

        Assert.Equal(30, PrismTrashRetention.DaysRemaining(now, now));
        Assert.Equal(5, PrismTrashRetention.DaysRemaining(now.AddDays(-25), now));
        Assert.Equal(0, PrismTrashRetention.DaysRemaining(now.AddDays(-35), now));
        Assert.True(PrismTrashRetention.IsExpired(now.AddDays(-30), now));
        Assert.False(PrismTrashRetention.IsExpired(now.AddDays(-29), now));
    }

    [Fact]
    public void PrismClip_ResolvesLinkThumbnails_AndMatchesActiveUrls()
    {
        var directJpg = new PrismClip { ClipType = PrismClipType.Link, Title = "Photo", SourceUrl = "https://cdn.example.com/pic.webp" };
        Assert.Equal("https://cdn.example.com/pic.webp", directJpg.ResolvedLinkThumbnailUrl);

        var xMedia = new PrismClip { ClipType = PrismClipType.Link, Title = "Media", SourceUrl = "https://pbs.twimg.com/media/Abc123?format=jpg" };
        Assert.Equal("https://pbs.twimg.com/media/Abc123?format=jpg", xMedia.ResolvedLinkThumbnailUrl);

        var ogLink = new PrismClip { ClipType = PrismClipType.Link, Title = "Post", SourceUrl = "https://example.com/post", PreviewImageUrl = "https://example.com/cover.png" };
        Assert.Equal("https://example.com/cover.png", ogLink.ResolvedLinkThumbnailUrl);

        var plainPage = new PrismClip { ClipType = PrismClipType.Link, Title = "Docs", SourceUrl = "https://example.com/docs" };
        Assert.Null(plainPage.ResolvedLinkThumbnailUrl);

        Assert.True(plainPage.MatchesActiveUrl("HTTPS://EXAMPLE.COM/docs/#intro"));
        Assert.False(plainPage.MatchesActiveUrl("https://example.com/blog"));

        Assert.Equal(PrismVaultToggleResult.Added, PrismVaultToggleResult.Added);
        Assert.Equal(PrismVaultToggleResult.RestoredAsNew, PrismVaultToggleResult.RestoredAsNew);
        Assert.Equal(PrismVaultToggleResult.Removed, PrismVaultToggleResult.Removed);
    }
}
