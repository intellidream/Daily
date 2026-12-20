# LCARS Phase 3 — Wave C2: Media, Exploration & Studio Hubs

**Date:** 2026-12-20  
**Scope:** iOS, macOS, Android, and WinUI 3  
**Hubs Upgraded:** News (`SUBSPACE // NEWSFEED`), Cosmos (`ASTROMETRICS // SKY`), Prism (`HOLO-VIEWER // PRISM`), Positron (`ENGINEERING // POSITRON`), WinUI Calendar (`CHRONOMETER // SCHEDULE`)  
**Egress Impact:** Zero (pure UI chrome, zero new Supabase or REST requests)  
**Regression Guarantee:** Liquid Glass, WebKit/WebView2, SkyDome/CanvasControl, Syncfusion `SfScheduler`, and Night-Vision Mode (`#FF1824`) preserved byte-for-byte

## Summary of Changes

### iOS & macOS (10 files)
- **`NewsFeedView.swift`**: Asymmetric `BACK` pill (`.back` cue), LCARS search field (`SEARCH SUBSPACE...`), solid right action pills (`slider.horizontal.3`), `LCARSSegmentedRule("SUBSPACE // NEWSFEED")`, and asymmetric sub-tab blocks (`Live`/`Lens`/`Saved`/`Favorites`) with `.tab` cues.
- **`NewsArticleCard.swift`**: Left-rail `p.surfaceElevated` cards with 4pt status rail (favorite/read-later/default), LCARS uppercase publication/category/timestamp metadata, and crisp rounded thumbnails.
- **`CosmosDetailView.swift`**: When LCARS is active and Night-Vision Mode is off, renders asymmetric `BACK` pill, `MET` weather pill, and `LCARSSegmentedRule("ASTROMETRICS // SKY")` without altering sky rendering or gesture hit-testing.
- **`PrismMainView.swift`**: Asymmetric `BACK` pill and `LCARSSegmentedRule("HOLO-VIEWER // PRISM")` on both compact phone and wide/desktop toolbars while keeping WebKit, tabs, and Side Studio intact.
- **`PositronMainView.swift`**: Pure black canvas, asymmetric `BACK` pill, `LCARSSegmentedRule("ENGINEERING // POSITRON")` (iOS) / `"ENG // POSITRON"` (macOS mission rail), left-rail node/quota cards, and `.scan`/`.engage` cues.

### Android (5 files)
- **`NewsFeedView.kt` & `NewsArticleCard.kt`**: Pure `Color.Black` canvas, asymmetric `BACK` pill, LCARS search field, solid right manage/category pills, `LcarsSegmentedRule("SUBSPACE // NEWSFEED")`, and left-rail `NewsArticleCard`.
- **`CosmosScreen.kt`**: LCARS `BACK` + `MET` pills (automatically yields to `#FF1824` Red Night-Vision Mode).
- **`PrismMainView.kt`**: Pure `Color.Black` top chrome bar and asymmetric `BACK` pill (`BACK` sound).
- **`PositronMainView.kt`**: Pure `Color.Black` canvas, asymmetric `BACK` pill, LCARS title/subtitle, and `LcarsSegmentedRule("ENGINEERING // POSITRON")`.

### WinUI 3 (9 files, reusing `LcarsHubChromeHelper.cs`)
- **`CosmosDetailPage.xaml.cs`**: `ASTROMETRICS // SKY` header bar, emblem badge, LIVE badge, respecting `_isNightVision`.
- **`PrismDetailPage.xaml/.cs`**: `RootGrid` black canvas, LCARS tab scroll/new-tab buttons, and `HOLO-VIEWER // PRISM` segmented rule.
- **`PositronDetailPage.xaml/.cs`**: `RootGrid` black canvas, left-rail border accent, and `ENG // POSITRON` title chrome.
- **`CalendarDetailPage.xaml/.cs`**: Added `Loaded`/`Unloaded` `SkinChanged` lifecycle wiring, `CHRONOMETER // SCHEDULE` header chrome, and left-rail `SidebarPanel` while keeping Syncfusion `SfScheduler` completely untouched.
- **`RssFeedDetailPage.xaml/.cs`**: Added `SUBSPACE // NEWSFEED` segmented rule and `SkinChanged` listener.

## Verification
- **macOS (canonical DerivedData, no `-derivedDataPath`):** Built & relaunched single `Daily.app`.
- **iOS (`Schmitz`):** Built & installed cleanly via `xcrun devicectl`.
- **Android (`Trapper` & `RADAR`):** Built with R8 (`assembleDebugOptimized`), installed & launched on both devices.
- **WinUI 3 (`ARM64` Parallels VM):** Pulled from `origin/main` and verified `dotnet build -c Debug -p:Platform=ARM64 --no-restore` (`0 Error(s)`).
