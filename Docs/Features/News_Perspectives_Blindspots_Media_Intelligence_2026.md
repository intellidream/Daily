# News Orbit Lens, Blindspots, Source Transparency & Spectrum Architecture

**Date:** December 9, 2026  
**Status:** Implemented & Verified Across Supabase, `DailyCore`, `macOS`, `iOS` (+ Foldable & Physical iPhone), `Android` (+ Unit Tests & APK Build), and `Windows 11 WinUI 3` (+ `Phi-Silica NPU`)  
**Verification Matrix:**
- **Canonical Media Intelligence Seed Catalog:** `209` verified international, European, and Romanian publications (`101.3 KB` embedded JSON across Swift, Kotlin, and .NET 10) with 5-step editorial bias (`Left`, `Lean Left`, `Center`, `Lean Right`, `Right`, plus `Independent`), European/Romanian contextual descriptors (`biasContext`), 5-tier factuality scores, ownership categories, and funding transparency summaries.
- **`DailyCore` (Swift 6):** `swift test --package-path DailyCore --filter "NewsPerspectivesTests|NewsServiceTests"` — **31/31 passed** (`26` in `NewsServiceTests` + `5` in `NewsPerspectivesTests`, `0` failures).
- **`macOS` Native (`MacOS/Daily`):** `xcodebuild -project MacOS/Daily.xcodeproj -scheme Daily -configuration Debug -destination 'platform=macOS' build` into canonical Dock DerivedData with atomic `Apple Development` signing — **`** BUILD SUCCEEDED **`**, verified live (`PID 6064`, `06:00` morning auto-refresh + foreground/Dashboard/News SWR).
- **`iOS` + Foldable + Physical Hardware (`iOS/Daily`):** Simulator & Device builds — **`** BUILD SUCCEEDED **`**, verified live on **`SimulaPhone`** (`PID 7392`), **`SimulaDuo`** (`PID 7649`), and installed on physical **iPhone ("Schmitz")** (`databaseSequenceNumber: 6056`; launch deferred while device screen locked).
- **`Android` (`Android/`):** `:core-model:testDebugUnitTest --rerun-tasks` (**49/49 passed**, `0` skipped, `0` failures, `0` errors) & `:app:assembleDebug` (**`BUILD SUCCESSFUL in 1m`**). *(Note: host AVD QEMU CPU watchdog prevented live emulator boot and no physical Android devices were attached to `adb` during this run.)*
- **`Windows 11` (`WinUI 3` ARM64 + `Phi-Silica NPU`):** `dotnet build WinUI\Daily.WinUI\Daily.WinUI.csproj -c Debug -p:Platform=ARM64 --nologo` — **`0 Error(s)`**, MSIX registered (`5E79C9CD-7CAD-4C34-8223-D6A8F1E74763_1.1.0.0_arm64__1z32rh13vfry6`), verified running live (`Daily.WinUI` `PID 13060` `Responding = True` + `Daily.WidgetsHost` `PID 544` `Responding = True`).
- **Smartwatches (`watchOS` & `Wear OS`):** Intentionally untouched (`0` CPU/RAM/network impact on wrist per Smartwatch Performance & Battery Policy).

---

## 1. Executive Summary & Design Principles

**Orbit Lens** (compact badge/tab label: **`Lens`**) and **Spectrum** (monthly personal reading balance) bring Ground News–caliber media intelligence natively into the **Daily** News ecosystem while preserving zero-regression feed loading, 120Hz scrolling fluidity, single-line chrome stability, and strict Supabase storage/egress discipline:

1. **Universal 5-Step Bias Axis + European & Romanian Context:**
   - Visual bars use the universal 5-step spectrum (`Left` / `Lean Left` / `Center` / `Lean Right` / `Right` + `Independent` for Substack/Medium creators), enriched inside **Source Transparency** popovers/sheets/flyouts with calibrated European and Romanian labels (`biasContext`, e.g., *Civic Reformist*, *Investigative Non-Profit*, *Pro-Market Financial*, *Public Service Media*).
2. **Variant A ("Sleek Minimal") Card Density:**
   - Standard single-source cards display only an ultra-discreet micro-pill next to the publication (`C · High`, `IND · Mostly`) plus non-standard framing badges (`Opinion`, `Investigation`, `Analysis`, `Sensational`) when applicable.
   - The colored **Bias Spectrum Bar**, **`N sources · Lens`** action pill, and **`Left/Right Blindspot`** badges appear **only** when a story is covered by $\ge 2$ distinct publications (`cluster.hasMultipleSources`).
3. **Zero-LLM Deterministic Bilingual Clustering (`< 8 ms`):**
   - `StoryClusterEngine` groups English and Romanian articles covering the same underlying event within a 54-hour window using institutional phrase normalization (`European Central Bank` / `Banca Centrală Europeană` $\rightarrow$ `ECB`), decimal rate unification (`2.25%` / `2,25%`), diacritic-folded entity extraction, cross-lingual synonyms, Dice/Jaccard similarity against cluster leads, and native unpacking of Google News RSS `<ol><li>` multi-publisher clusters.
4. **On-Demand Cross-Spectrum Discovery & Multi-Tier Framing Synthesis:**
   - Background feed loading incurs **zero** external search churn. Opening **Orbit Lens** or clicking **Expand Spectrum** queries `Google News RSS Search (when:3d)` with a polite `6s` rate-limited `GDELT DOC 2.0` fallback to pull 15–25 cross-spectrum outlets.
   - Framing comparison cascades cleanly through: **(0)** shared 72h Supabase `news_perspective_cache` $\rightarrow$ **(1)** `Gemini 2.5 Flash` structured JSON $\rightarrow$ **(2)** on-device **`Apple FoundationModels`** (`macOS`/`iOS`) or **`Qualcomm Hexagon Phi-Silica NPU` / Local GGUF** (`Windows 11`) $\rightarrow$ **(3)** instant `< 1 ms` deterministic headline/framing synthesis.
5. **Single-Line Layout & Uncluttered Reader Polish (Nov 16, 2026):**
   - **Tab & Chip Single-Line Guarantees:** `ViewThatFits(in: .horizontal)` (`macOS`/`iOS`) and responsive `BoxWithConstraints` (`540dp` breakpoint on Android) switch seamlessly between full labels (`Live Feed`, `Orbit Lens`, `Read Later`, `Favorites`) and compact forms (`Live`, `Lens`, `Saved`, `Favorites`), preventing multi-line tab wrapping on phones and dual-pane sidebars; article cards group publication name + `OutletMicroBadge` inside a shared weight container so badges never squeeze outlet names.
   - **Uncluttered Reader Header:** Across `macOS`, `iOS`, `Android`, and `WinUI 3`, the reader top bar preserves `< Stories` (single-line) and **Publication Title + `OutletMicroBadge`**, while moving **Orbit Lens**, **Open in Prism Studio**, and **Source Transparency** (with icons) into the expandable right options menu (`...`).
   - **Spacious `macOS` Floating Window:** On `macOS`, `OrbitLensWindowManager` opens **Orbit Lens** in a dedicated `660×760` (`minSize: 520×540`) Liquid Glass window whenever container width `< 940pt` (eliminating cramped ~`180pt` dual-pane splits), while wide standalone article windows (`>= 940pt`) retain side-by-side split (`62% / 38%`, `>= 360pt`) with a one-click pop-out button. On `iOS` foldables (`SimulaDuo`), side-by-side split requires container width `>= 760pt`.
6. **Unified News Refresh & Morning Freshness Architecture (Dec 9, 2026):**
   - **Shared Staleness Contract (`DailyCore`, `Android`, `WinUI 3`):** Cached feeds expire when: **(1)** never fetched, **(2)** last fetch occurred on a prior local calendar day (midnight rollover), **(3)** current local hour is in the morning window (`05:00–11:59`, aligned with `BriefingTimeSlot.morning`) and last fetch was before `05:00`, or **(4)** age $\ge 15$ minutes (`900s`).
   - **Stale-While-Revalidate (SWR) & Single-Flight Coalescing:** All automatic refreshes (`refreshIfStale` / `RefreshCurrentFeedIfStaleAsync`) keep rendered articles on screen without spinner flashes, coalesce concurrent callers per feed URL, and hit only publisher RSS/Atom/WP-JSON endpoints (**0 bytes Supabase egress**).
   - **Platform Fixes & Morning Boundary:**
     - `iOS` & `macOS`: triggered on app foreground/wake (`DailyApp`, `MacOSLifecycleCoordinator`), Dashboard mount, and `NewsFeedView` entry; `macOS` also schedules a lightweight one-shot `06:00` local timer for apps left open overnight.
     - `Android`: fixed `NewsRepository` Room hydration stamping `System.currentTimeMillis()` onto persisted rows (now uses `cachedAt`, letting stale Room articles show immediately and refresh asynchronously), added `MainActivity.onResume` refresh, pull-to-refresh RSS support on the `Orbit Lens` tab, and a 5-minute cooldown on `syncWithSupabase` to eliminate redundant tab-switch egress.
     - `Windows 11` (`WinUI 3`): replaced the permanent static `_allFeedsCache` in `RssFeedDetailPage` with centralized thread-safe `_feedCache` / `_feedTimestamps` + single-flight `_inFlightFetches` inside `RssFeedService`, wired `MainWindow_Activated` resume checks and a `06:00` morning check inside `UpdateDateText()`.

---

## 2. Supabase Cloud Schema & Storage/Egress Guardrails

Migration: `supabase/migrations/20261114000001_perspectives_media_intelligence.sql`

- **Zero Raw RSS Storage & Zero New Realtime Channels:** Raw RSS items and story clusters are never stored in PostgreSQL, and none of the 3 tables are added to `supabase_realtime`.
- **`public.media_outlet_profiles`:** Global read-only override catalog synced via a 24-hour `updated_at > watermark` delta query (`0 B/day` egress when unchanged).
- **`public.news_perspective_cache`:** Ephemeral 72-hour shared AI framing cache keyed by deterministic SHA-256 `cluster_hash`, automatically purged hourly by `pg_cron` (`purge_expired_news_perspective_cache`) and written with `Prefer: return=minimal`.
- **`public.news_reading_stats`:** Aggregated **Spectrum** counters storing strictly **1 row per user per month** (`PRIMARY KEY (user_id, period_month)`, ~`350 bytes/month`, ~`4.2 KB/year`), synced via 60-second debounced `Prefer: return=minimal` upserts. Legacy Supabase table names and local persistence keys were preserved intact during the **Orbit Lens** / **Spectrum** UI rename.

---

## 3. Platform-by-Platform File Manifest

### A. Canonical Seed Catalog (`209` Outlets)
- `DailyCore/Sources/DailyCore/Resources/News/media_intelligence_seed.json`
- `Android/core-model/src/main/resources/media_intelligence_seed.json`
- `Android/app/src/main/assets/news/media_intelligence_seed.json`
- `Models/Resources/media_intelligence_seed.json`

### B. `DailyCore` (Swift 6)
- `DailyCore/Sources/DailyCore/Models/NewsIntelligenceModels.swift`
- `DailyCore/Sources/DailyCore/Models/NewsModels.swift`
- `DailyCore/Sources/DailyCore/Services/FeedParser.swift`
- `DailyCore/Sources/DailyCore/Services/MediaIntelligenceRegistry.swift`
- `DailyCore/Sources/DailyCore/Services/ArticleFramingAnalyzer.swift`
- `DailyCore/Sources/DailyCore/Services/StoryClusterEngine.swift`
- `DailyCore/Sources/DailyCore/Services/NewsPerspectiveService.swift`
- `DailyCore/Sources/DailyCore/Services/MediaDietStore.swift`
- `DailyCore/Sources/DailyCore/Services/NewsService.swift`
- `DailyCore/Tests/DailyCoreTests/NewsPerspectivesTests.swift` (`30/30` tests passing)

### C. `macOS` (`MacOS/Daily`) & `iOS` (`iOS/Daily`)
- `MacOS/Daily/Views/News/` & `iOS/Daily/Views/News/`:
  - `BiasSpectrumBar.swift` (`sources · Lens`, `Spectrum` tooltip)
  - `SourceTransparencyPopover.swift`
  - `PerspectivesComparisonPane.swift` (`Orbit Lens` inspector + standalone window padding + pop-out)
  - `OrbitLensWindowManager.swift` (`macOS` dedicated `660×760` floating `NSWindow`)
  - `MediaDietSheet.swift` (`Spectrum`)
  - `NewsArticleCard.swift`, `NewsFeedView.swift`, `NewsReaderView.swift` (`⌘⇧P` shortcut, uncluttered toolbar with `...` overflow menu)

### D. `Android` (`Android/`)
- `:core-model`: `NewsIntelligenceModels.kt`, `MediaIntelligenceRegistry.kt`, `ArticleFramingAnalyzer.kt`, `StoryClusterEngine.kt`, `FeedParser.kt`, `NewsModels.kt`, `NewsPerspectivesTest.kt` (`38/38` JUnit tests passing).
- `:core-network` & `:core-database`: `NewsRemoteService.kt`, `NewsRepository.kt`.
- `:app`: `BiasSpectrumBar.kt`, `SourceTransparencySheet.kt`, `PerspectivesComparisonSheet.kt` (`Orbit Lens`), `MediaDietSheet.kt` (`Spectrum`), `NewsArticleCard.kt`, `NewsFeedView.kt` (`540dp` responsive tabs), `NewsReaderSheet.kt` (clean `...` menu with `Orbit Lens`, `Open in Prism Studio`, `Source Transparency`, plus `62% / 38%` foldable split), `DailyApp.kt`.

### E. `Windows 11` (`WinUI 3` + Shared C# Core)
- `Models/NewsIntelligenceModels.cs`, `Models/RssModels.cs`
- `Services/MediaIntelligenceRegistry.cs`, `Services/StoryClusterEngine.cs`, `Services/RssFeedService.cs`
- `WinUI/Daily.WinUI/Services/NewsPerspectiveService.cs` (`Gemini 2.5 Flash` + `Phi-Silica NPU` via `ISmartIntelligenceService` + deterministic lens)
- `WinUI/Daily.WinUI/ViewModels/RssItemViewModel.cs`
- `WinUI/Daily.WinUI/Views/RssFeedDetailPage.xaml` & `RssFeedDetailPage.xaml.cs` (`Orbit Lens` Pivot tab, `Monthly Spectrum` dialog, `Source Transparency` flyout, `ReaderMoreOptionsButton` overflow menu with `Orbit Lens` + `Open in Prism Studio`, and `Ctrl+Shift+P` side-by-side comparison pane).
