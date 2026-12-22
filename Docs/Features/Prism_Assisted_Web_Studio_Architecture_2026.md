# Prism (`daily://prism`) — Assisted Web Capture & AI Studio Architecture

**Date:** November 10, 2026  
**Status:** Implemented & Live-Verified Across Supabase, `DailyCore`, `macOS`, `iOS` (+ Foldable & Share Extension), `Android` (+ Foldable & Share Target), and `Windows 11 WinUI 3` (+ `WebView2` & Hardware NPU)  
**Verification Matrix:**
- **Supabase Cloud (`akkfouifxztnfwwiclwg`):** Migration `20261110000001_prism_web_studio.sql` applied live (`HTTP 201`), verified `prism_clips` (`rls=true`), `prism_pinned_sites` (`rls=true`), private bucket `prism-clips` (`public=false`), 12 RLS policies, `updated_at` triggers, and `supabase_realtime` publication.
- **`DailyCore` (Swift 6):** `swift test --filter PrismTests` — **5/5 passed (0 failures)**.
- **`macOS` Native:** `xcodebuild -project MacOS/Daily.xcodeproj -scheme Daily -configuration Debug -destination 'platform=macOS' build` — **`** BUILD SUCCEEDED **`**, verified live at **`0.0%` idle CPU** over 65+ minutes.
- **`iOS` + Foldable + Physical Hardware:** `xcodebuild` Simulator & Device (`Daily.app` + `DailyShareExtension.appex`) — **`** BUILD SUCCEEDED **`**, verified live on **`Simula Phone`**, **`SimulaDuo`**, and physical **iPhone 16 Pro ("Schmitz")** (`-startTabPrism`).
- **`Android` + Foldable:** `:core-model:testDebugUnitTest` & `assembleDebug` — **`BUILD SUCCESSFUL`**, verified live on **`Medium_Phone_API_36.1`** (compact Bottom Thumb Omnibox + `+RSS` auto-sniffing + `Intent.ACTION_SEND` Share Sheet) and unfolded **Foldable Dual-Pane** (`2208×1840`).
- **`Windows 11` (`WinUI 3` ARM64):** `dotnet build -c Debug -p:Platform=ARM64` — **`0 Error(s)`**, `Daily.Prism.Tests` — **6/6 passed**, MSIX registered (`Add-AppxPackage -Register`), launched live into `65% / 35%` Research Split with live Supabase Vault hydration (`Vault (10)`).

---

## 1. Executive Summary

**Prism** (`daily://prism`) introduces a sleek, safe, native Assisted Web Capture & AI Research Studio integrated natively into the **DayOne / Daily** ecosystem:

1. **Persistent Login Cache Shared with `News`:**
   - Reuses the persistent default `WKWebsiteDataStore` (`macOS` / `iOS`), `CookieManager` (`Android`), and `%LocalAppData%\Daily.WinUI\WebView2` profile (`Windows 11`), sharing authenticated sessions seamlessly with `News` (Medium, Substack, GitHub, X, Google) plus dedicated OAuth SSO popup delegation and 1-tap ephemeral **InPrivate / Private Tab** browsing.
2. **Single-Active-Engine Tab Hibernation (`0.0%` Idle CPU):**
   - Supports cloud-synced **Pinned Speed Dial** sites plus up to 8 open tabs while keeping **at most 1 live WebView** mounted in RAM at any time (`0.0%` idle background CPU verified on `macOS` and `Windows 11`).
3. **Prism Shield (Zero-Overhead Tracker & Ad Blocker):**
   - Built-in deterministic tracker/ad filter (`WKContentRuleList` on Apple platforms, `WebViewClient.shouldInterceptRequest` on Android, `CoreWebView2.WebResourceRequested` on WinUI 3) with 1-tap per-domain toggle.
4. **Dedicated Prism Vault + Ecosystem Bridges:**
   - Captures **Links**, **Quotes** (via floating text-selection pill), **Images** (long-press / right-click context menu + interactive **Viewport Region Crop** compressed to max 1600px JPEG ~80–180 KB), and **AI Notes**, synced via Supabase Realtime + Lean `updated_at` watermarks, with 1-tap bridges to **`TagDoS` (`#prism`)** and **`News` Read Later / RSS Subscriptions**.
5. **Prism Co-Pilot (Cloud + On-Device NPU + Offline Fallback):**
   - 4 instant 1-tap actions (`TL;DR Summary`, `Tasks → TagDoS`, `Key Facts & Numbers`, `Explain Selection`) + custom contextual Q&A powered by `gemini-2.5-flash`, **Qualcomm Hexagon Phi Silica NPU / Local AI** on Windows 11 (`ISmartIntelligenceService`), and zero-latency offline extractive synthesis.
6. **Adaptive Form-Factor Ergonomics:**
   - **Compact Phones (`Simula Phone`, iPhone 16 Pro `Schmitz`, `Medium_Phone_API_36.1`, `Trapper`):** Auto-collapsing Bottom Liquid Glass Thumb Omnibox + `.medium`/`.large` Studio bottom sheet.
   - **Foldables (`SimulaDuo`, Galaxy Z Fold 8 `RADAR`) & Desktop (`macOS` `⌘9`, `WinUI 3` `Ctrl+0`):** Dual-Pane Detail Hub + 1-tap **`65% / 35%` Full Research Split** + Desktop **Pop-Out Research Window**.
   - **Smartwatches (`watchOS` / `Wear OS`):** Intentionally untouched (`0` WebView footprint on wrist per Smartwatch Battery Policy; tasks bridged to TagDoS sync automatically to watches).

---

## 2. Supabase Cloud Schema & Storage (`20261110000001_prism_web_studio.sql`)

- **`public.prism_clips`:**
  - `id UUID PRIMARY KEY`, `user_id UUID NOT NULL REFERENCES auth.users(id) ON DELETE CASCADE`, `clip_type TEXT CHECK IN ('link','quote','image','ai_summary')`, `title`, `source_url`, `domain`, `content_text`, `user_note`, `tags TEXT[]`, `preview_image_url`, `storage_path`, `image_width`, `image_height`, `is_favorite`, `is_deleted`, `tagdos_note_id`, `created_at`, `updated_at`.
  - Strict `auth.uid() = user_id` RLS policies (`SELECT`, `INSERT`, `UPDATE`, `DELETE`), composite `(user_id, updated_at DESC)` + GIN `tags` indexes, `updated_at` trigger, and `supabase_realtime` publication.
- **`public.prism_pinned_sites`:**
  - Deterministic UUID v5 per `(user_id, normalized_url)` across all 4 platforms to prevent duplicate starter/pinned Speed Dial entries, with full RLS and `supabase_realtime` publication.
- **Private Storage Bucket `prism-clips`:**
  - `public = false`, `5 MB` file size limit, `image/jpeg`, `image/png`, `image/webp` MIME enforcement, and `storage.foldername(name)[1] = auth.uid()::text` RLS policies.

---

## 3. Platform-by-Platform Architecture

### A. `DailyCore` (Swift 6)
- `DailyCore/Sources/DailyCore/Models/PrismModels.swift`: Domain & Codable models, deterministic UUID v5 generator, Omnibox URL/search resolver, and `PrismShieldRules` `WKContentRuleList` JSON builder.
- `DailyCore/Sources/DailyCore/Services/PrismAttachmentManager.swift`: Local cache + max-1600px JPEG compression + authenticated Supabase Storage upload/download.
- `DailyCore/Sources/DailyCore/Services/PrismWebScripts.swift`: JS observer for text selection coordinates, `<img>` context/long-press candidates, RSS `<link rel="alternate">` + Substack `/feed` auto-sniffing, and DOM article extraction.
- `DailyCore/Sources/DailyCore/Services/PrismCoPilotService.swift`: `gemini-2.5-flash` structured JSON synthesis + deterministic offline extractive fallback.
- `DailyCore/Sources/DailyCore/Services/PrismStore.swift`: `@MainActor ObservableObject` managing Single-Active-Engine tab hibernation, Vault CRUD, Lean `updated_at` watermark sync, Realtime channels, and `TagDoS` / `News` bridges.
- `DailyCore/Tests/DailyCoreTests/PrismTests.swift`: 5/5 Swift Testing unit tests passing.

### B. `macOS` Native (`MacOS/`)
- `MacOS/Daily/Views/Prism/`: `PrismWebEngineModel.swift`, `PrismMainView.swift`, `PrismSideStudioPane.swift`, `PrismWindowManager.swift`.
- `MacOS/Daily/Views/Dashboard/PrismDashboardCard.swift`: Small, Wide, Tall, and Large Liquid Glass Dashboard widget variants.
- Integrated into `FloatingGlassCapsule` & Collapsible Sidebar (`⌘9`), `MenuBarCompanionView` quick-jump, and `NewsReaderView` / `ArticleWebView` link routing.

### C. `iOS` + Foldable + Share Extension (`iOS/`)
- `iOS/Daily/Views/Prism/`: `PrismWebEngineModel.swift`, `PrismMainView.swift` (Bottom Liquid Glass Thumb Omnibox on compact iPhones + `65% / 35%` Research Split on `SimulaDuo`), `PrismSideStudioPane.swift`.
- `iOS/DailyShare/`: `ShareViewController.swift`, `Info.plist` (`DailyShareExtension.appex` target embedded & signed for physical iPhone **Schmitz**).

### D. `Android` + Foldable (`Android/`)
- `core-model`: `PrismModels.kt` + JUnit suite `PrismModelsTest.kt`.
- `core-database`: `PrismEntities.kt`, `PrismDao.kt`, `DailyDatabase.kt` (`version = 10` with non-destructive `MIGRATION_9_10`), `PrismRepository.kt` (IO-dispatched cold-start zero-stall Room flows + max-1600px JPEG scaling).
- `core-network`: `PrismRemoteService.kt` (lazy Ktor CIO Storage client + PostgREST watermark sync + Gemini Co-Pilot).
- `app`: `PrismMainView.kt`, `PrismDashboardCard.kt`, `Intent.ACTION_SEND` Share Sheet target (`text/plain` & `image/*`), Dual-Pane + `OpenInFull` Research Split, and `NewsReaderSheet` / `TagdosQuickNotesView` Prism link bridges.

### E. `Windows 11` (`WinUI 3` + `WebView2` + Hardware NPU)
- `Models/PrismModels.cs` + `Tests/Daily.Prism.Tests/PrismModelsTests.cs` (6/6 xUnit tests passing; `Newtonsoft.Json` `BaseModel` PostgREST entities + `SQLite` entities).
- `WinUI/Daily.WinUI/Services/IPrismService.cs` & `PrismService.cs`: SQLite + Supabase watermark sync (`ReturnType.Minimal`), `Windows.Graphics.Imaging` max-1600px JPEG encoder, and 3-tier Co-Pilot (`Gemini 2.5 Flash` → `ISmartIntelligenceService` **`PhiSilicaNpuEngine` / Local AI** → deterministic offline fallback).
- `WinUI/Daily.WinUI/Views/PrismDetailPage.xaml(.cs)` & `Controls/PrismWidgetControl.xaml(.cs)`: Single-flight `EnsureCoreWebView2Async` sharing `%LocalAppData%\Daily.WinUI\WebView2` cookies with `News`, native `IsInPrivateModeEnabled` controller for Private tabs, `WebResourceRequested` Prism Shield, right-click `"Save Image to Prism Vault"` context menu item, `CapturePreviewAsync` interactive Region Crop, `Ctrl+0` Sidebar/Capsule shortcut, Taskbar Glance card, and Pop-Out Research Window.

### Supabase Ingress & Egress Sync Contract Update (macOS & iOS)
- **Supabase Swift Overload Resolution Fix**: Removed `: PostgrestResponse<Data>` type annotation on PostgREST queries in `PrismStore.swift`. `execute<T: Decodable>` coerced Foundation `Data` expecting a base64 string, failing on JSON arrays. Using untyped `execute()` returning `PostgrestResponse<Void>` provides raw `res.data` for standard ISO-8601 JSON decoding.
- **Eager Lifecycle Sync Triggers**: Added `PrismStore.shared.syncWithSupabase()` to `AuthService` session hydration/login callbacks, `DailyMacOSApp.init()` eager startup sequence, `RootView.swift` `⌘R` multi-service refresh, `PrismMainView` `.onAppear`, and `PrismSideStudioPane` `.onAppear` with manual `arrow.clockwise` refresh button and realtime sync indicator.

### Physical Device Deployment & Live Verification
- **Google Pixel 9 Pro ("Trapper", `caiman`)**: Paired via Wireless Debugging TLS, deployed `app-debug.apk` with `--no-streaming`, launched live with `daily://prism` (PID 30004).
- **Samsung Galaxy Z Fold 8 ("RADAR", `SM-F971B`, `h8q`)**: Connected over Wireless TLS, deployed `app-debug.apk` with `--no-streaming`, launched live with `daily://prism` (PID 23982) with Foldable Dual-Pane and Research Split support.

---

## 4. Pop-Out Window Chrome Integration & Memory Optimization (macOS & iOS)

### A. Titlebar Chrome Integration (macOS)
- **Zero Redundant Vertical Space**: In `PrismWindowManager.swift`, the detached pop-out window configures `window.titlebarAppearsTransparent = true`, `window.titleVisibility = .hidden`, `window.titlebarSeparatorStyle = .none`, and `window.isMovableByWindowBackground = true`. The hosting view is wrapped in `.ignoresSafeArea(.all)`.
- **Integrated Omnibox & Controls**: The top navigation bar (`topNavigationChrome`) places a 76pt leading spacer to cleanly clear macOS traffic lights (`close`, `minimize`, `zoom`), embedding the back/forward controls, search omnibox, Vault bookmark, reader mode, region crop, and Studio toggles directly in the titlebar line. Reclaims ~32pt of vertical screen space for the web canvas.

### B. Studio Button Anti-Wrap Safeguard (macOS & iOS)
- **Problem**: When window or sheet width was narrow, the `✨ Studio [N]` button text would wrap into two lines, distorting the top bar height.
- **Solution**: Implemented `ViewThatFits(in: .horizontal)` with `.lineLimit(1)`, `fixedSize(horizontal: true, vertical: false)`, and a strict `.frame(height: 30)`. On constrained widths, the label automatically drops the `"Studio"` string, cleanly showing only the `sparkles` icon and clip count badge without ever expanding vertically. Applied across macOS desktop and iOS phone/foldable layouts.

### C. Mouse-Friendly 2x2 Quick Co-Pilot Suggestions (macOS)
- **Problem**: The horizontal action chips required horizontal scrolling, which was inaccessible on Mac without touch screens or tilt-wheel mice, and were hidden when viewing the Vault tab.
- **Solution**: Refactored `coPilotActionsStrip` in `PrismSideStudioPane.swift` into a compact 2x2 `LazyVGrid` positioned directly beneath the header switcher. All 4 quick actions (`TL;DR Summary`, `Tasks → TagDoS`, `Key Facts & Numbers`, `Explain Selection`) are 100% visible at all times with 0 scrolling. Clicking any action while in the `Vault` tab automatically animates the tab switch to `Co-Pilot` and triggers Gemini streaming immediately.

### D. Multi-Window Memory Optimization & Hibernation
- **Memory Duplication Elimination**: When detached into a separate window on macOS, the main window replaces its live `PrismMainView` `WKWebView` with `detachedPopOutPlaceholderView` observed through `PrismWindowManager.shared.isPopOutWindowActive`. This completely unmounts the background `WKWebView`, dropping background WebProcess CPU to `0.0%` and preventing duplicated memory consumption.
- **Single-Window Invariant on Foldables & WinUI 3**: On foldables (`SimulaDuo`, `RADAR`) and WinUI 3, expanding/unfolding occurs in-place within a single Activity or Window using a single WebView engine, ensuring zero memory duplication by design.

---

## 5. Multi-Tab Session Preservation & Instant Tab Switching (macOS & iOS)

- **Elimination of Constant Page Reloads**:
  - Replaced single `persistentWebView` singleton with a dedicated per-tab pool: `tabWebViews: [UUID: WKWebView]`.
  - When switching between tabs in `syncWithActiveTab`, if a tab's `WKWebView` already exists in `tabWebViews[tab.id]`, the engine simply re-attaches KVO and swaps the view in `PrismHostedWebView` with **zero network fetch and zero page reload**.
  - All DOM trees, scroll offsets, form inputs, and video playback states are preserved intact.
  - Closed tabs cleanly clean up and remove their `WKWebView` instances via `removeTabWebView(for:)`.

---

## 6. Comprehensive "Open in New Tab" Link & Tab Management (macOS & iOS)

- **`target="_blank"` & Window Open Delegation**:
  - Intercepted in `decidePolicyFor navigationAction` (`navigationAction.targetFrame == nil && navigationAction.navigationType == .linkActivated`) and `createWebViewWith` to open directly into a fresh tab via `PrismStore.shared.openNewTab(url:)`, preventing active page hijacking.
- **Desktop Command-Click (macOS)**:
  - `navigationAction.modifierFlags.contains(.command)` opens any clicked link in a background/new tab.
- **Native iOS Long-Press Context Menu**:
  - Implemented `WKUIDelegate.contextMenuConfigurationForElement` on iOS with native actions:
    - `"Open in New Tab"` (`+` icon)
    - `"Open in Private Tab"` (`eyeglasses` icon)
    - `"Save Link to Vault"` (`bookmark` icon)
    - `"Copy Link"` (`doc.on.doc` icon)
    - `"Share..."` (`square.and.arrow.up` icon via `UIActivityViewController`)
- **Tab Strip Context Menus**:
  - Both macOS and iOS tab strips now support right-click / long-press menus with `"Duplicate Tab"`, `"New Tab"`, `"New Private Tab"`, `"Close Tab"`, and `"Close Other Tabs"`.

---

## 7. Federated OAuth & SSO Redirection Architecture (Threads / Instagram / Meta / Google)

- **The Problem**:
  - Previous implementations failed on Instagram/Threads logins because `instagram.com` and `threads.net` were not recognized as authentication popup providers, forcing `window.open` requests into the parent WebView and severing `window.opener`. This caused cross-origin scripts to fail before redirecting back to the app.
- **Comprehensive Auth Recognition**:
  - Added deterministic recognition for Meta/Instagram/Threads (`instagram.com`, `threads.net`, `threads.com`, `facebook.com`, `meta.com`), Google, Apple, GitHub, Twitter/X, Microsoft, Auth0, and Okta, alongside parameter checks (`client_id`, `redirect_uri`, `response_type`, `checkpoint`).
- **Opener Preservation & Shared Data Store**:
  - Popups retain their native parent configuration with `configuration.websiteDataStore = activeWebView.configuration.websiteDataStore` and proper desktop/mobile User-Agents.
- **Automatic Completion & Session Hydration**:
  - `isOAuthCompletionRedirect` detects when the popup navigates back to the root application domain (e.g. `threads.net`) or OAuth callback routes (`/oauth/callback`, `/login/callback`).
  - Supports app-specific callback schemes (`threads://`, `instagram://`, `barcelona://`, `fbconnect://`).
  - When the OAuth popup completes or calls `window.close()` / `webViewDidClose`, the popup sheet auto-dismisses and triggers `activeWebView.reload()` after 300ms, seamlessly hydrating the logged-in session into the main tab.

---

## 8. Responsive Overflow Prevention, Icon-First Omnibox & Floating Studio Overlay (macOS, iOS & Android)

### A. Adaptive Top Navigation Chrome & Overflow Menu
- **Half-Pane / Constrained Width Protection**:
  - Added width-aware breakpoints across `macOS` (`containerWidth >= 760`), `iOS` (`containerWidth >= 780`), and `Android` (`maxWidth >= 780.dp`).
  - In full-width mode (`>= 760–780`), Bookmark, Reader Mode, Crop, Full Research Split, Studio (`ViewThatFits`), and external browser buttons sit inline cleanly.
  - In Dual-Pane half-width or compact foldable modes, secondary page tools (`Forward`, `Save Link to Vault`, `Reader Mode`, `Capture Visual Region`, `Pin/Unpin`, `Subscribe RSS`, `Open in Browser`, `Search Engine`) collapse automatically into a single compact `•••` menu so right-hand controls never clip or spill outside the panel.
  - Added `.clipped()` on top chrome bars (`macOS` & `iOS`) and `softWrap = false` across pill controls (`Android`).

### B. Fixed-Height Icon-First Omnibox (`34pt` Apple / `38dp–46dp` Android)
- **Zero Vertical or Horizontal Bloating**:
  - Replaced verbose text badges inside the Omnibox (`"PRIVATE"`, `"+ News RSS"` / `"In News"` / `"+RSS"`) with compact, fixed-size icon badges (`eyeglasses` in purple with a tinted Omnibox capsule border for Private tabs; `22pt`/`24dp` circular green `dot.radiowaves.up.forward` / `RssFeed` or `checkmark.circle.fill` for auto-detected News RSS feeds).
  - Locked Omnibox containers to a single-line height (`34pt` on macOS/iOS wide, `44pt` on iOS compact bottom, `38dp`/`46dp` on Android) with `.lineLimit(1)` / `singleLine = true` and `.layoutPriority(1)` / `Modifier.weight(1f)`.

### C. Floating vs. Docked Studio Pane (Zero WebView Teardown)
- **Smart Default by Screen Geometry**:
  - In Dual-Pane half-width or narrow wide layouts (`< 800pt` on Apple / `< 760.dp` on Android), Studio opens automatically as a **Floating Liquid Glass Overlay Pane** anchored to the trailing edge over a dismissible scrim, avoiding cramped double-splitting of an already-half-width pane.
  - In full-window / unfolded wide layouts (`>= 800pt` / `>= 760.dp`), Studio defaults to the **65% / 35% Docked Split**, with a 1-tap header toggle (`macwindow.on.rectangle` / `sidebar.right` on Apple, `Layers` / `VerticalSplit` on Android) whenever width allows (`>= 760pt` / `>= 740.dp`).
  - Kept the live `WKWebView` / Android `WebView` mounted in a structurally invariant `ZStack { HStack { ... } }` / `Box { Row { ... } }` container so toggling Studio between Closed, Floating, and Docked never reloads or resets page state.

### D. Anti-Bloat Studio Switcher & Mouse-Friendly Vault Filters
- **Fixed-Height Tab Pills (`Co-Pilot` | `Vault [N]`)**:
  - Moved the manual Supabase refresh (`arrow.clockwise`) button out of `headerSwitcher` into the `vaultBody` search row so tapping `Vault` causes zero header width shift.
  - Wrapped `studioTabButton` in `ViewThatFits(in: .horizontal)` (`macOS` & `iOS`) and `maxLines = 1, softWrap = false` (`Android`) with strict fixed heights (`28pt`/`30pt`/`30dp`) so `Vault` + clip count badge never wraps onto 2 lines.
  - Converted macOS `vaultBody` type filters (`All`, `Links`, `Quotes`, `Images`, `AI Notes`) into an adaptive `LazyVGrid` so Mac mouse users can select every filter without horizontal scrolling.

---

## 9. Non-Evicting Tabs, Horizontal Mouse Navigation, Vertical Tabs Sidebar, Configurable Sleep & WinUI Parity

### A. Non-Disappearing Tabs (`maxOpenTabs = 50`)
- Raised `maxOpenTabs` / `MAX_OPEN_TABS` / `MaxOpenTabs` from `8` to `50` across `DailyCore`, `Android`, and `Windows (WinUI 3)`. Opening additional tabs no longer silently deletes earlier research tabs.
- Added `selectPreviousTab()` / `selectNextTab()` across `PrismStore`, `PrismRepository`, and `PrismService`.

### B. Horizontal Mouse Navigation & Auto-Scroll (`macOS`, `iOS Wide`, `Android Wide`, `WinUI 3`)
- Wrapped horizontal tab strips in `ScrollViewReader` (Apple), `LazyRow` with `rememberLazyListState()` (Android), and named `TabScrollViewer` with `StartBringIntoView()` (WinUI 3) so the active tab automatically stays centered/visible.
- Added `<` (`Previous Tab`) and `>` (`Next Tab`) chevron buttons flanking horizontal tab bars so desktop mouse users can step and scroll cleanly across many open tabs without touch swipe.

### C. Vertical Left Tabs Sidebar (Fixed Docked OR Retractable Floating Overlay)
- Added `prismVerticalTabsEnabled` (default `false`) and `prismVerticalTabsPinned` (default `true`) to `AppSettings` (`DailyCore`, `Android`, `WinUI`).
- Added a 1-tap `sidebar.left` / `ViewSidebar` / `&#xE8A0;` toggle button in the top bar; enabling Vertical Tabs hides the horizontal tab strip to reclaim vertical viewport height.
- **Invariant Layout Tree**: Both Fixed Docked (`>= 820pt` Apple / `>= 780.dp` Android / `>= 920px` WinUI when pinned) and Retractable Floating Overlay (narrower panes or unpinned) live inside the same parent `ZStack`/`Box`/`Grid` as the live `WKWebView`/`WebView`/`WebView2` pool and Studio pane, guaranteeing zero WebView teardown or reload when switching modes.

### D. Configurable Smart Tab Memory & Sleep (`5m / 15m / 30m / 60m / Off`)
- Stopped marking every inactive tab `isHibernated = true` unconditionally on tab switch. Live active/recent WebViews remain instant (`0 ms` swap, zero reload) up to a soft RAM ceiling (`8` live desktop / `5` live mobile), while `isHibernated` accurately tracks whether a tab's WebView has been unloaded from memory.
- Added persisted `prismTabSleepMinutes` (default `15`; selectable presets: `5 min`, `15 min`, `30 min`, `60 min`, `Never / Off`) plus manual `"Put Tab to Sleep"` and `"Sleep Inactive Tabs Now"` actions.
- Sleeping background WebViews unload gracefully (recording scroll position) and display a subtle moon sleeping indicator (`moon.zzz` / `DarkMode` / `&#xE708;`); desktop sweep checks run only while `liveWebViewCount > 1` (`0.0%` idle CPU otherwise), and iOS additionally responds to `UIApplication.didReceiveMemoryWarningNotification`.

### E. Windows 11 (`WinUI 3`) Feature Parity
- Upgraded `PrismDetailPage` from two shared `WebView2` controls to a pooled `Dictionary<string, WebView2>` inside `WebViewPoolGrid`, giving Windows instant zero-reload tab switching and configurable tab sleep.
- Added right-click `"Open Link in New Prism Tab"` in `CoreWebView2.ContextMenuRequested`, per-tab right-click `MenuFlyout` (*Duplicate*, *Put to Sleep*, *Close*, *Close Other Tabs*), icon-only `DetectedRssButton` & `PrivateBadgePill`, Meta/Instagram/Threads/X/Microsoft OAuth popup detection & auto-reload on callback, and Floating/Docked Studio toggling.

---

## 10. Crash-Proof `Open in New Tab / Window` & Native Context Menu (`Save Image to Prism Vault`) on macOS

### A. Root-Cause Fix for WebKit `createNewPage` Crash (`SIGABRT`)
- Fixed `PrismWebEngineModel.webView(_:createWebViewWith:for:windowFeatures:)` on macOS so every newly created tab or OAuth popup `WKWebView` strictly reuses the exact `WKWebViewConfiguration` supplied by WebKit (`existingConfiguration`) rather than allocating a fresh `WKWebViewConfiguration()` (which triggered WebKit's `NSInternalInconsistencyException` crash on `Open Link in New Window` / `window.open`).
- Guarded script message handler registration with `removeScriptMessageHandler(forName:)` and prevented script duplication when reusing inherited `WKUserContentController` instances.
- Added `delegateCreatedTabIds` tracking so `syncWithActiveTab` binds KVO and UI metadata cleanly without calling a competing `loadURLString` during WebKit's popup navigation handoff.

### B. Custom `PrismWKWebView` Context Menu & Background Tab Support (`macOS`)
- Subclassed `WKWebView` as `PrismWKWebView` overriding `willOpenMenu(_:with:)` to strip external browser / external Downloads / Photos actions (`Open Link in New Window`, `Open Image in New Window`, `Download Image`, `Save Image to Downloads`, `Add Image to Photos`).
- Replaced them with native Prism actions backed by capture-phase `document.elementsFromPoint(x, y)` DOM hit-testing (`__prismHitTestAtPoint` in `PrismWebScripts.swift`):
  - **Open Link in New Tab** / **Open Link in Background Tab** (`selectImmediately: false` in `PrismStore.openNewTab`) / **Open Link in Prism Window** (`PrismWindowManager.openPopOutWindow(initialUrl:)`) / **Save Link to Prism Vault**
  - **Save Image to Prism Vault** / **Open Image in New Tab**
- Implemented authenticated in-page image capture (`PrismWebEngineModel.saveImageToVault`) supporting `data:image/`, `blob:` URLs, credentialed `fetch(..., { credentials: 'include' })`, `<canvas>` extraction, and `Referer`-authenticated `URLSession` fallback so protected images save cleanly into Prism Vault without external downloads.
- Added download-mime/extension interception (`shouldPerformDownload` and `decidePolicyFor navigationResponse`) to route downloaded images directly into Prism Vault.

---

## 11. Cross-Platform `Open in New Tab / Window` & `Save Image to Prism Vault` Parity (`iOS`, `Android`, `WinUI 3`)

### A. iOS & Foldables (`PrismWebEngineModel.swift` & `PrismMainView.swift`)
- Ported WebKit `existingConfiguration` reuse (`buildWebView(isPrivate:existingConfiguration:)`), `delegateCreatedTabIds` navigation guard, and clean `WKUserContentController` handler deduplication to prevent `SIGABRT` on `target="_blank"` / `window.open` flows while keeping federated OAuth popups isolated inside the modal sheet.
- Upgraded `contextMenuConfigurationForElement` using `recentContextHit` DOM coordinates so long-pressing links or images exposes *Open in New Tab*, *Open in Background Tab*, *Open in Private Tab*, *Save Link to Prism Vault*, *Save Image to Prism Vault*, and *Open Image in New Tab*.
- Added `decidePolicyFor navigationResponse` & `shouldPerformDownload` image MIME/extension interception plus authenticated `saveImageToVault` (`data:`, `blob:`, `fetch(..., { credentials: 'include' })`, `<canvas>`, and `Referer` fallback), wired to both the context menu and `quickImageSaveBanner`.

### B. Android (`PrismMainView.kt` & `PrismRepository.kt`)
- Added `selectImmediately: Boolean` on `PrismRepository.openNewTab(...)` and added `window.__prismCaptureImageDataUrl` + `PrismBridge.onCapturedImage` for authenticated in-page image capture (`CompletableDeferred` + 6s timeout + Base64 decoding).
- Added `setDownloadListener` image interception (`image/*` and image extensions) and `setOnLongClickListener` (`SRC_ANCHOR_TYPE`, `IMAGE_TYPE`, `SRC_IMAGE_ANCHOR_TYPE` via `requestFocusNodeHref`) opening a dark Liquid Glass `ModalBottomSheet` with *Open Link in New Tab / Background Tab / Private Tab*, *Save Link to Prism Vault*, *Copy Link*, *Save Image to Prism Vault*, and *Open Image in New Tab*.

### C. Windows 11 (`WinUI 3`: `PrismDetailPage.xaml.cs` & `PrismService.cs`)
- Added `selectImmediately: bool` on `IPrismService.OpenNewTab(...)`.
- Enhanced `CoreWebView2.ContextMenuRequested` (suppressing external `openLinkInNewWindow`, `saveImageAs`, `saveLinkAs`) with *Open Link in New Prism Tab*, *Open Link in Background Tab*, *Open Link in Private Tab*, *Save Link to Prism Vault*, *Save Image to Prism Vault*, and *Open Image in New Prism Tab*.
- Added `CoreWebView2.DownloadStarting` image interception and `CaptureAndSaveImageToVaultAsync` (`window.__prismCaptureImageDataUrl` over WebMessage bridge + HTTP fallback).

---

## 12. Hierarchical Safari-Style Vault Folders Across All Platforms + Supabase

### A. Strictly Additive Database & Sync Schema (`supabase/migrations/20261217000001_prism_vault_folders.sql`)
- Created `public.prism_folders` (`id`, `user_id`, `parent_id` self-FK `ON DELETE SET NULL`, `name` default `'New Folder'`, `color_hex` default `'#0A84FF'`, `sort_order`, `is_deleted`, `created_at`, `updated_at`) with partial active indexes, `trg_touch_prism_folders_updated_at`, InitPlan RLS policies (`TO authenticated`, `(SELECT auth.uid()) = user_id`), and `supabase_realtime` publication.
- Added nullable `folder_id uuid REFERENCES public.prism_folders(id) ON DELETE SET NULL` to `public.prism_clips` strictly additively with zero migration loss—existing Vault clips retain `folder_id = NULL` (`Unfiled`) and remain visible in `All` and `Unfiled`.

### B. Local-First Store, Room v12 & SQLite Parity
- **`DailyCore` (`PrismModels.swift`, `PrismStore.swift`)**: Added `PrismFolder`, `PrismFolderNode`, `PrismClip.folderId`, local persistence (`daily_prism_folders_v1`), `childFolders`, `folderBreadcrumb`, `flattenedFolderHierarchy`, `descendantFolderIds`, `clipCount`, `createFolder`, cycle-safe `updateFolder`, bulk/single `moveClips`, safe zero-loss `deleteFolder` (re-parenting direct clips and child folders up to `parentId`), and incremental `prism_folders` Supabase + Realtime sync.
- **`Android` (`PrismEntities.kt`, `DailyDatabase.kt` v12 `MIGRATION_11_12`, `PrismDao.kt`, `PrismRemoteService.kt`, `PrismRepository.kt`)**: Added `PrismFolderEntity`, `MIGRATION_11_12`, folder DAO queries, PostgREST delta sync (pushing dirty folders before clips), and repository CRUD/move/safe-delete.
- **`WinUI 3` (`PrismModels.cs`, `DatabaseService.cs`, `PrismService.cs`)**: Added `PrismFolder`, `LocalPrismFolder`, `RemotePrismFolder`, nullable `FolderId` on `LocalPrismClip`/`RemotePrismClip` (`AddColumnIfNotExists("prism_clips", "FolderId", "varchar")`), delta watermarks (`FoldersWatermarkByUser`), and `_foldersChannel` Realtime subscription.

### C. Unified Vault Organization UX (`macOS`, `iOS`, `Android`, `WinUI 3`)
- Added `All (N)` / `Unfiled (N)` scope pills, interactive breadcrumb navigation (`All > Folder > Subfolder`), `+ Folder` button with customizable name (default `"New Folder"`) and 8-color swatch palette, inline child folder cards (with *New Subfolder*, *Rename / Color*, *Move Folder*, and *Delete Folder (Keep Clips)* confirmation), clip folder badge when viewing `All`, single-clip folder move menu/dialog, and `Select` / `Done` Multi-Select mode with `Select All` and bulk `Move (N)` between folders.

---

## 13. Local-Only Browsing History, Omnibox Autocomplete, Closed Tabs & Vault Trash (`macOS`, `iOS`, `Android`, `WinUI 3`)

### A. Strictly Local-Only Browsing History & Omnibox Autocomplete (`0 bytes` Supabase Egress)
- **Privacy & Storage Design**: Browsing history is kept strictly local per device (zero Supabase tables, zero sync, zero egress):
  - **Apple (`DailyCore` / `PrismStore`)**: JSON persistence (`daily_prism_history_v1`, `daily_prism_closed_tabs_v1`), 90-day retention, max `1,000` deduplicated entries (`visitCount`, `lastVisitedAt`, `firstVisitedAt`).
  - **Android (`Room v13`)**: Added `PrismHistoryEntity` (`prism_history` table with unique index on `normalized_url`) via `MIGRATION_12_13` in `DailyDatabase`.
  - **Windows (`WinUI 3` / SQLite)**: Added `LocalPrismHistoryEntry` (`prism_history` table with indexed `NormalizedUrl`) and `prism_closed_tabs.json` in `PrismService`.
- **Automatic Filtering**: History recording and Closed Tabs tracking exclude Private/Incognito tabs, `about:blank`, non-HTTP(S) schemes, and OAuth/federated sign-in URLs (`/oauth`, Google/Apple/Microsoft/GitHub/Instagram OAuth callbacks).
- **Sub-millisecond Omnibox Autocomplete**: As the user types in the Omnibox across macOS (popover), iOS (compact bottom card + wide popover), Android (`AndroidOmniboxSuggestionCard`), and Windows (`OmniboxSuggestionsCard`), local matches merge **Pinned Speed Dial** (`Pin`), **Prism Vault Clips** (`Vault`), and **Local History** (`History`) in `< 1 ms` with domain/prefix/recency/visit-count ranking.
- **Recently Closed Tabs**: Closing tabs (or using *Close Other Tabs*) pushes up to `15` recoverable tab records (`PrismClosedTabRecord`) with one-click reopen from the History sheet/dialog and keyboard shortcuts (`⌘⇧T` on macOS, `Ctrl+Shift+T` on Windows). History UI supports search, *Clear Last Hour* / *Clear Today* / *Clear All Time*, open, save to Vault, and single-entry removal.

### B. Vault Trash (`prism_clips`, `prism_folders`, `prism_pinned_sites`), On-Demand Inspection, Hard Purge & 30-Day `pg_cron` Auto-Purge
- **Asset Preservation on Soft Delete**: Updated `PrismStore.deleteClip` (`DailyCore`), `PrismRepository.deleteClip` (`Android`), and `PrismService.DeleteClipAsync` (`WinUI 3`) so soft-deleting a clip preserves both the local `.jpg` thumbnail and the Supabase Storage object (`prism-clips`). Assets are only deleted during permanent hard-purge or 30-day expiration.
- **Zero-Egress-Until-Opened Trash Fetch**: Active Vault startup and incremental delta sync remain untouched (`0 bytes` extra egress). When the user opens the **Vault Trash** view, the client executes a single on-demand fetch (`loadRemoteTrash`) for rows with `is_deleted = true` across `prism_clips`, `prism_folders`, and `prism_pinned_sites`.
- **Interactive Recovery & Hard Purge**:
  - Filterable across `All`, `Clips`, `Folders`, and `Pins`, with a 30-day remaining badge (`PrismTrashRetention.DaysRemaining`), **Restore**, **Delete Forever**, **Multi-Select** bulk restore/purge, and **Empty Trash** confirmation.
  - Restoring a clip whose parent folder was deleted clears `folder_id` cleanly (`Unfiled`).
- **Atomic Supabase RPC & 30-Day Scheduled Cleanup (`supabase/migrations/20261217000002_prism_trash_purge_and_autopurge.sql`)**:
  - `public.purge_prism_trash(p_clip_ids uuid[], p_folder_ids uuid[], p_pin_ids uuid[], p_purge_all boolean)` runs as `SECURITY INVOKER`, validates `auth.uid()`, strictly enforces `is_deleted = true` (active Vault items can never be deleted), returns the `storage_paths` array of permanently purged image clips so clients remove orphaned objects from Storage, and returns deleted counts.
  - `public.auto_purge_expired_prism_trash()` runs daily via `pg_cron` (`daily-prism-trash-autopurge` at `03:15 UTC`) to delete soft-deleted rows older than 30 days (`updated_at < now() - interval '30 days'`). Clients enforce the same 30-day expiration (`pruneExpiredLocalTrash`) locally alongside local image file cleanup.

### C. Vault One-Tap Current-Tab Navigation, Active Highlight, Link Thumbnails & 1-Click History Access
- **Instant Current-Tab Opening (`macOS`, `iOS`, `Android`, `WinUI 3`)**: Tapping anywhere on a Vault clip card (when not in Multi-Select mode) loads its URL immediately in the active browser tab via direct engine navigation (`openUrlInCurrentTab` on Apple bypassing `syncWithActiveTab`'s live-tab guard, `navigateOmnibox` on Android, and `OpenVaultClipInCurrentTab` on Windows).
- **Active Vault Clip State**: Each Vault card compares the active tab's normalized URL (`matchesActiveUrl`)—with domain fallback for redirecting links—to highlight the currently open clip with a cyan border, tinted glass card background, and an `Active` pill badge.
- **Compact Right-Side Thumbnails for Links**: `PrismClip.resolvedLinkThumbnailUrl` resolves OpenGraph `previewImageUrl` or direct image URLs (`.jpg`/`.png`/`.webp`/`.gif`, `format=...`, `i.redd.it`, `pbs.twimg.com/media`, `images.unsplash.com`, `i.imgur.com`) into a `56×56` rounded right-side thumbnail inside non-image Vault cards (`AsyncImage` on Apple, in-memory `LruCache<String, Bitmap>` on Android, decoded `BitmapImage` on WinUI 3), collapsing cleanly on load failure.
- **1-Click Studio History Access**: Added a dedicated circular History button directly in the Studio header across macOS (`⌘Y`), iOS, Android, and Windows (`Ctrl+H`), alongside fixing the macOS `⋯` menu so `History` and `Reopen Closed Tab` stay accessible on the Start Page as well as loaded sites.

---

## 14. Power-User Ergonomics, Ephemeral Image Inspector, Reordering & Zero-Orphan Vault Recycling (`macOS`, `iOS`, `Android`, `WinUI 3`)

### A. Background New-Tab Preference (`prismOpenNewTabsInBackground`)
- Added `prismOpenNewTabsInBackground` (`Bool`, default `false`) across `DailyCore` `AppSettings`, Android `AppSettings`, and WinUI `SettingsService`.
- When enabled, middle-clicks, context-menu *Open in New Tab* actions, and `target="_blank"` / `window.open` non-SSO links create and load the new tab in the background without stealing focus from the active tab.

### B. Web Page Zoom & Ephemeral Image Zoom / Rotate / Crop Inspector
- **Page Zoom Controls**: Added per-tab Zoom In / Zoom Out / Reset (`100%`) across macOS (`WKWebView.pageZoom`, `⌘+`/`⌘-`/`⌘⌥0`), iOS (`WKWebView.pageZoom`), Android (`WebSettings.textZoom` + native zoom controls), and Windows (`WebView2.ZoomFactor`, `Ctrl+±0`), surfaced as a compact toolbar badge when zoom != `100%`.
- **Ephemeral Image Inspector (Zero Vault Duplicates)**:
  - Implemented dedicated non-persistent image inspectors on macOS (`PrismEphemeralImageInspectorSheet`), iOS (`PrismEphemeralImageInspectorSheetIOS`), Android (`AndroidEphemeralImageInspectorDialog`), and Windows (`OpenEphemeralImageInspectorDialogAsync`), launchable from standalone image pages, web image context menus, or Vault image/link thumbnails.
  - Supports **Zoom In/Out/`100%`** (+ pinch/scroll zoom), **Rotate `-90°` / `+90°`**, **Interactive Drag Crop + Apply Crop**, and **Reset** purely in memory without touching `saveImageClip` or Supabase Storage.
  - Exporting via **Save Locally…** writes only to a user-chosen local destination (`NSSavePanel`, `UIActivityViewController`, Android `MediaStore`, Windows `FileSavePicker`), avoiding duplicate Vault clips.

### C. Full-Row Vertical Tabs & Persisted Cross-Mode Tab Reordering
- Made every row in Vertical Tabs (`macOS`, `iOS`, `Android`, `WinUI 3`) respond across its entire row hit target rather than just the text label.
- Added `moveTab(id:beforeTargetId:)` and `moveTabByOffset(id:offset:)` (`DailyCore` `PrismStore`, Android `PrismRepository`, WinUI `PrismService`), persisting tab order alongside `prismTabs`.
- Wired native drag-and-drop reordering on both Horizontal Tab Bars and Vertical Tab Sidebars on macOS (`NSItemProvider` + `PrismTabDropDelegate`), iOS (`PrismTabDropDelegateIOS`), and Windows (`CanDrag` + `AllowDrop`), plus context-menu/button move actions (`Move Earlier/Later`, `Move Up/Down`) across all four platforms.

### D. Autocomplete Forget (`×`) & Pinned/Vault vs Cleared History Clarification
- Clearing local history (`clearHistory`) immediately removes all `History` autocomplete suggestions (`0` retained rows), while active **Pinned Speed Dial** sites (`Pin`) and active **Vault Clips** (`Vault`) intentionally remain searchable in Omnibox autocomplete until unpinned/deleted.
- Added `dismissedSuggestionKeys` + `forgetAutocompleteSuggestion(_:)` + `resetDismissedSuggestions()` across all three core stores and wired an explicit `×` button directly on every Omnibox suggestion row (`macOS`, `iOS`, `Android`, `WinUI 3`) so users can suppress any unwanted `Pin`, `Vault`, or `History` suggestion instantaneously.

### E. Mouse Side Buttons, Keyboard Shortcuts & Mobile Gestures
- **macOS (`PrismWKWebView`) & Windows (`PrismRootGrid_PointerPressed`)**: Mouse extra buttons `XButton1`/`Back` (`buttonNumber 3`) and `XButton2`/`Forward` (`buttonNumber 4`) navigate Back/Forward, and middle-click (`buttonNumber 2` / `auxclick === 1`) opens links in Prism honoring background tab settings.
- **Desktop / iPad Shortcuts**: `⌘L`/`Ctrl+L` focus omnibox, `⌘T`/`Ctrl+T` new tab, `⌘⇧N`/`Ctrl+Shift+N` private tab, `⌘W`/`Ctrl+W` close tab, `⌘R`/`Ctrl+R`/`F5` reload, `⌘[`/`Alt+Left` Back, `⌘]`/`Alt+Right` Forward, `⌘+`/`⌘-`/`⌘⌥0` & `Ctrl+±0` zoom, `⌘D`/`Ctrl+D` smart save toggle, `⌘⇧T`/`Ctrl+Shift+T` reopen closed tab, `⌘Y`/`Ctrl+H` history, `Ctrl+Tab`/`Ctrl+Shift+Tab` cycle tabs (leaving global Mac navigation `⌘1`–`⌘9` untouched).
- **Mobile Gestures (`iOS` & `Android`)**: `WKWebView.allowsBackForwardNavigationGestures = true` on iOS, system `BackHandler` on Android, and horizontal swipe across the compact bottom omnibox pill to cycle previous/next tabs.

### F. Open-Tab ↔ Vault Sync & Zero-Orphan Save Toggle
- Open tabs whose URL matches an active Vault clip display a cyan bookmark indicator; clicking such a tab triggers `focusVaultClipIfPresent` and auto-scrolls the Vault list directly to that clip (`ScrollViewReader` on Apple, `LazyListState` on Android, `StartBringIntoView()` on WinUI).
- Implemented `toggleSaveLinkClip` (`PrismVaultToggleResult`: `Added`, `RestoredAsNew`, `Removed`):
  - Tapping **Save to Vault** on an already-saved URL soft-deletes it (`Removed`).
  - Pressing **Save** again on that same URL checks Vault Trash first (`is_deleted = true`) and **recycles/restores the existing row in place** with fresh `created_at`/`updated_at` timestamps (`RestoredAsNew`), preventing orphaned soft-deleted duplicates in Trash.

### G. Bulk Vault Clip Deletion & Optional Recursive Folder Deletion
- **Bulk Multi-Select Clip Deletion**: Expanded Vault Multi-Select (`Select` -> `Select All` / individual checkboxes -> `Delete (N)`) across macOS, iOS, Android, and WinUI 3 with confirmation dialogs backed by batch `deleteClips` / `DeleteClipsAsync`. All deleted clips move softly into **Vault Trash** with image assets preserved intact for 30 days.
- **Recursive vs Safe Folder Deletion**: Updated folder deletion (`deleteFolder(..., deleteContents: Bool = false)` / `DeleteFolderAsync(..., deleteContents = false)`) and its confirmation dialogs so users can choose **Delete Folder Only (Keep Clips)** (re-parenting direct children safely upward) or **Delete Folder & Contents** (soft-deleting the folder, all nested subfolders, and every contained clip into **Vault Trash**).
- **Clear Recently Closed Tabs with History**: `clearHistory` / `ClearHistoryAsync` now prunes matching `recentlyClosedTabs` entries alongside browsing history (and clears all when **All Time** is selected), plus each platform History dialog exposes an independent `Clear Recently Closed Tabs` control enabled whenever closed tabs exist.

### H. Unified Studio Header Trash Access, Multi-Select Polish & Menu Sectioning
- **Unified Top-Header Vault Trash Access (`iOS`, `macOS`, `Android`, `WinUI 3`)**: Relocated the Vault Trash trigger out of the Vault filter pill bar into the Studio header directly beside the **History** and **Close/Float** controls as a compact icon-only button (`28×28` / `26×26` / `30×30` with `Icons.Rounded.DeleteOutline` / `trash` / `&#xE74D;` replacing text `"Trash"` on WinUI 3) with a subtle red badge indicator whenever trashed items exist, hoisted to screen-level Trash sheets/modals on Apple and Android so Trash remains accessible even when Studio is closed.
- **Overflow `⋯` Menu Organization**: Reorganized the main `⋯` menu across all 4 platforms to surface `New Tab` and `New Private Tab` in the top group, followed by `History`, `Vault Trash`, and `Reopen Closed Tab` in a dedicated middle group bounded cleanly by top and bottom dividers.
- **iOS Multi-Select & Empty Trash Bar Fixes**: Wrapped the iOS Vault Multi-Select bar in a horizontal scroll container with `.lineLimit(1)` and `.fixedSize(horizontal: true, vertical: false)` so `Move (N)` never swells or wraps vertically between `Select All` and `Delete (N)`, and moved the `totalTrashedCount > 0` condition outside `ToolbarItemGroup(placement: .topBarLeading)` in `PrismVaultTrashSheetIOS` so iOS 26 Liquid Glass never renders an empty ghost pill when Trash is empty.

---

## 15. `Save Copy` Context Actions & Lightweight Cross-Platform Photo Viewer (`macOS`, `iOS`, `Android`, `WinUI 3`)

### A. Unified `Save Copy` & Direct Web-Image Context Menu Actions
- **Standardized Editor Labeling & Flip Transforms**: Renamed the ephemeral editor save button across all 4 platforms to **`Save Copy`** (`NSSavePanel` on macOS, `UIActivityViewController` on iOS, `MediaStore` `Pictures/DailyPrism` on Android, `FileSavePicker` initialized with the active host window HWND on Windows) and added **`Flip H`** / **`Flip V`** alongside Zoom, Rotate `±90°`, Crop, and Reset.
- **Direct Right-Click / Long-Press `Save Copy` (Zero Vault Duplicates)**: Extracted reusable image-byte capture helpers (`captureImageData` on Apple, `captureImageBytes` on Android, `CaptureImageBytesAsync` on WinUI) shared by both Vault saving and **`Save Copy`** / **`Inspect / Edit Image`** directly inside image context menus across macOS (`PrismWKWebView.willOpenMenu`), iOS (`UIContextMenuConfiguration`), Android (long-press bottom sheet), and Windows (`CoreWebView2.ContextMenuRequested`).

### B. Lightweight Photo Viewer Module (`Vault` + `Local Folder`)
- **Shared Core Models (`DailyCore`)**: Added `PrismPhotoSourceMode`, `PrismPhotoViewMode`, `PrismPhotoSortOption`, and `PrismPhotoFileSupport` (supported extensions + human-readable byte formatter) with unit test coverage in `PrismTests`.
- **Dual Folder Sources (`0 extra Supabase egress`)**:
  - **Prism Vault Folders**: Browses active image clips and image-link clips (`All Photos`, `Unfiled`, or any `PrismFolder`), reading straight from local disk cache (`PrismAttachmentManager` / local clip cache) and downloading on demand only when opening an uncached photo.
  - **Local Device Folders**: Uses security-scoped `NSOpenPanel` on macOS (`com.apple.security.files.user-selected.read-write`), `UIDocumentPickerViewController` on iOS, Android Storage Access Framework (`OpenDocumentTree` + `DocumentsContract`, zero extra Gradle dependencies), and WinUI `FolderPicker` with host-window HWND ownership on Windows.
- **Pinned First Tab + Independent Desktop Window**:
  - Anchored as a non-closable, pinned **`Photos`** tab at index `0` in both horizontal and vertical tab bars across macOS, iOS, Android, and Windows (`0 MB` browser engine RAM; live WebViews stay intact when switching to/from `Photos`).
  - **Separate Independent Windows**: Added `PrismWindowManager.openPhotoViewerWindow()` on macOS and `PrismPhotoViewerPage` via `MainWindow.OpenDetailWindow(typeof(PrismPhotoViewerPage))` on Windows so users can pop Photo Viewer out independently of the Prism browser window.
- **3 Browse Modes & Full-Window Lightbox**:
  - **Thumbnails**, **List**, and **Details** views with quick search filtering and **Sort** (`Newest`, `Oldest`, `Name A–Z/Z–A`, `Size Largest`).
  - **Full-Window Lightbox**: Left/Right folder navigation (`←`/`→` keyboard + buttons on macOS/Windows; horizontal swipe when zoomed out + buttons on iOS/Android), pinch/double-tap/scroll zoom, Rotate `±90°`, **Flip H/V**, interactive drag **Crop**, **Reset**, **`Save Copy`**, and toggleable **Metadata Info Bar** (title, pixel dimensions, byte size, date, source/folder).
- **Memory-Bounded Downsampled Caching**:
  - macOS (`PrismThumbnailCacheMac`, `NSCache` ≤ `120` items / `40 MB`, `360px`), iOS (`PrismThumbnailCacheIOS`, `NSCache` ≤ `90` items / `30 MB`, `320px`), Android (`AndroidPhotoThumbCache`, `LruCache` ≤ `24 MB`, `inSampleSize` `320px`), WinUI (`BitmapImage.DecodePixelWidth = 320`, FIFO cache ≤ `80` items). Full-window bitmaps are released immediately upon navigating to the next image or exiting lightbox.
- **Desktop Ergonomics & Live Folder Refresh Polish**:
  - **Resizable & Maximizable Image Editor Windows**: Replaced fixed-size modal inspector sheets on macOS (`PrismWindowManager.openImageEditorWindow`) and Windows (`PrismImageEditorPage` in `DetailWindow`, reusing `PrismPhotoViewerControl.OpenSingleImageAsync`) with full resizable/maximizable windows supporting pinch/scroll-wheel zoom, double-click `100% ↔ 200%`, and keyboard shortcuts (`+`/`-`/`0`, `R`/`L`, `H`/`V`, `Esc`).
  - **Compact Single-Row Toolbar & Titlebar Stats**: Applied `.labelsHidden()` to macOS `Source`/`Folder` pickers (preventing `"Source"` wrapping onto 2 columns), moved photo count & folder path into the standalone titlebar strip (or inline pill badge + tooltip when embedded), and added an unmistakable pinned **`← Back`** button in Lightbox across macOS, Windows, and iOS.
  - **Centered Zoomable Lightbox & Auto-Refresh**: Reworked both macOS and WinUI Lightbox canvases to keep images centered horizontally and vertically at every zoom level (`0.25x`–`6.0x`), added physical mouse-wheel zoom (`NSEvent` monitor on macOS, `PointerWheelChanged` on WinUI) and additive pinch-to-zoom, switched active Lightbox tracking to stable item IDs, used zero-egress `GetCachedClipImagePath` for WinUI Vault thumbnails, and attached debounced local-folder watchers (`DispatchSource` on macOS, `FileSystemWatcher` on Windows) so newly added/removed images refresh automatically without clearing unchanged cached thumbnails.
- **Direct Drag Panning & Cursor/Tap-Anchored Zoom (All 4 Platforms)**:
  - Replaced `ScrollView` / `ScrollViewer` Lightbox & Image Editor canvases on **macOS** (`PrismPhotoViewerView.swift`, `PrismSideStudioPane.swift`), **iOS** (`PrismPhotoViewerViewIOS.swift`, `PrismSideStudioPane.swift`), and **Windows 11** (`PrismPhotoViewerControl.xaml`/`.xaml.cs`) with clipped direct-transform viewports, and unified transform clamping (`computePhotoFitSize`, `clampPhotoPan`, `computeDoubleTapZoom`) across **Android** (`PrismPhotoViewerView.kt`, `PrismMainView.kt`).
  - **Direct Click-Drag / Touch-Drag Panning**: In View mode, dragging with the mouse (macOS/Windows) or finger (iOS/Android/Windows touchscreens) pans horizontally and vertically smoothly while clamping cleanly to scaled image edges (`0` when an axis fits inside the viewport, preserving mobile `Left/Right` folder swipe when `zoomScale <= 1.05` and disabling pan while in Crop mode). On macOS, unmodified 2-finger trackpad scroll also pans zoomed images.
  - **Cursor-Anchored Scroll-Wheel Zoom & Cursor/Tap-Centered Double-Click/Double-Tap**: Scroll-wheel zoom on macOS (tracked via `.onContinuousHover` + `NSApp.keyWindow`-scoped `NSEvent` monitor) and Windows (`PointerWheelChanged`) keeps the pixel under the cursor pinned in place, while double-click / double-tap across all 4 platforms zooms to `2.5x` centered directly on the cursor/tap point (or resets smoothly to `1.0x` centered when already zoomed in `> 1.15x`).

### C. Prism Local-Only Privacy Mode, Unpinnable `Photos` Tab & Responsive Toolbar Fix
- **100% Local-Only Privacy Toggle (All 4 Platforms)**:
  - Per-device preference (`isLocalOnlyMode` / `IsLocalOnlyMode`) covering **Vault clips + images + Folders + Pinned Sites** with **zero Supabase traffic** (disables delta pulls, pushes, Storage uploads, remote Trash RPCs, and Realtime channels; disconnects active Realtime channels immediately when toggled ON).
  - Items created while Local-Only is active are tracked in persistent local-only ID sets (`localOnlyClipIds`, `localOnlyFolderIds`, `localOnlyPinIds`) and **permanently stay local** — they are never auto-uploaded even if Cloud Sync is later re-enabled.
  - Local-only images are stored in persistent app directories (`PrismLocalClips` in App Group Application Support on Apple; `filesDir/PrismLocalClips` on Android; `%LocalAppData%\Daily.WinUI\PrismClips` on Windows) so OS cache cleanup never evicts them.
  - Exposed in both the `⋯` menu (`Local-Only Mode (No Cloud Sync)`) and as a 1-click **`Local-Only` / `Cloud`** pill in the Vault header, with a subtle shield/lock badge on local-only clip cards.
  - Confirmed existing privacy invariant: **Browsing History** and **Recently Closed Tabs** remain 100% local-only on all 4 platforms.
- **Studio Header Photo Viewer Button, Unpinnable `Photos` Tab & Smart `"Photo Viewer"` Menu**:
  - Added a circular **Photo Viewer** button inside the Co-Pilot / Vault Studio header immediately before **History** and **Vault Trash**, separated from them by a subtle vertical divider line on all 4 platforms.
  - Added per-device **`Pin Photos Tab`** preference (default `true`) with **`Unpin Photos Tab`** in the `Photos` tab context menu (and long-press on Android) plus a toggle in the `⋯` menu.
  - Renamed `"Photo Viewer Window"` → **`"Photo Viewer"`** inside its own divider-bounded section of the `⋯` menu: on **macOS & Windows**, it jumps to the `Photos` tab when pinned or opens the separate Photo Viewer window when unpinned; on **iOS & Android**, it opens the integrated Photo Viewer (showing a `← Browser` chip when unpinned).
- **Responsive Photo Viewer Browse Toolbar**:
  - Fixed macOS embedded/"foldable" toolbar overflow, left-margin drift, and wrapped `"Sort"` label under arrows by switching to a width-responsive layout (`>= 760pt` single row, `< 760pt` clean 2 rows) with a non-wrapping `HStack` label for `Sort`.
  - Upgraded WinUI `PrismPhotoViewerControl` to a responsive 1-row (`>= 820px`) / 2-row (`< 820px`) browse toolbar using guarded slot migration (`Row0SearchSlot` ↔ `Row1SearchSlot`).
  - Hardened iOS (`.labelsHidden()`, `.lineLimit(1)`, `.fixedSize()`) and Android browse toolbars for compact/foldable widths.
- **Uniform Thumbnail Grid & Reliable Stream Decoding (`macOS`, `iOS`, `WinUI 3`)**:
  - **macOS & iOS (`PrismPhotoThumbMac` / `PrismPhotoThumbIOS`)**: Replaced direct `ZStack` aspect-fill images (whose unclipped aspect widths bled out across `LazyVGrid` columns, creating uneven overlapping cards and negative left bleed) with a fixed layout-defining base layer (`Color.white.opacity(0.04)`) and an `.overlay { GeometryReader { ... } }.clipped()` image, uniform card bounds (`.frame(maxWidth: .infinity, alignment: .leading).clipped()`), and once-cached cloud fallback download when `!isLocalOnlyMode`.
  - **Windows 11 (`PrismPhotoViewerControl`)**: Replaced `BitmapImage.UriSource` and unattached `DecodePixelWidth`/`DecodePixelType.Logical` (which broke WIC JPEG decoding while PNGs still rendered) with throttled (`SemaphoreSlim(4, 4)`) raw-byte acquisition (`StorageFile.OpenReadAsync()` / `File.ReadAllBytesAsync()` / once-cached `ResolveClipImageLocalPathAsync()` / browser `User-Agent` HTTP fallback), background `BitmapDecoder` + `BitmapTransform` downscaling (computed from unoriented `PixelWidth`/`PixelHeight` with `ExifOrientationMode.RespectExifOrientation`, retrying without EXIF on malformed metadata) → `SoftwareBitmapSource` (with plain `BitmapImage` fallback), explicit `Image` dimensions, uniform `176px` cards, and centered photo placeholders (`\uEB9F`).




