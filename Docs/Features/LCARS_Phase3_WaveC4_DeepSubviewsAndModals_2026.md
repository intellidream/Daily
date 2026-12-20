# LCARS Phase 3 — Wave C4: Deep Subviews & Modals (2026)

## Overview
Wave C4 closes deep subview and modal LCARS parity gaps across **iOS**, **macOS**, **Android**, and **WinUI 3** while preserving:
- **Liquid Glass / Orbit** byte-for-byte (all LCARS styling strictly gated by `uiSkin.isLcars` / `SkinManager.IsLcars`).
- **Zero Supabase Egress** (pure UI/presentation updates, zero new queries or background polling).
- **Cosmos Red Night-Vision Priority** (`#FF1824` strictly supersedes LCARS whenever Night-Vision Mode is active).
- **Smokes Type Color Preservation** (Cigarette, Heated, Rolled, and Cigarillo retain their distinct preset colors).

## Deliverables Completed

### 1. Smokes Type Colors
- **iOS (`iOS/Daily/Views/Habits/HabitQuickActionGrid.swift`)** & **macOS (`MacOS/Daily/Views/Habits/HabitQuickActionGrid.swift`)**: Preserved `Color(hex: preset.colorHex)` on smoke chip leading rails in LCARS mode so the four tobacco/nicotine types remain visually distinguishable at a glance.
- **Android (`HabitQuickActionGrid.kt`)**: Already preserves preset colors on all quick-action chips.

### 2. News Article Read Mode
- **iOS (`iOS/Daily/Views/News/NewsReaderView.swift`)** & **macOS (`MacOS/Daily/Views/News/NewsReaderView.swift`)**: Pure black LCARS canvas, asymmetric `BACK`/`STORIES` pill (`.back` sound), uppercase publication title, `LCARSSegmentedRule("SUBSPACE // READER")`, removed `.ultraThinMaterial` overlay in LCARS mode.
- **Android (`Android/.../presentation/news/NewsReaderSheet.kt`)**: Pure `Color.Black` sheet card & toolbar, asymmetric `CLOSE` pill (`BACK` sound), `LcarsSegmentedRule("SUBSPACE // READER")`. Fixed `ReaderTopToolbar` closing brace nesting.
- **WinUI 3 (`WinUI/Daily.WinUI/Views/RssFeedDetailPage.xaml.cs`)**: Live `OnSkinChanged` updates `ReaderViewContainer` to pure black, sets rule label `"SUBSPACE // READER"`, and re-renders open article HTML with `UpdateWebViewBackground()` + `GenerateReaderHtml(...)`.

### 3. Positron Missions & Prompt / New Mission
- **iOS (`iOS/Daily/Views/Positron/PositronMainView.swift`)**: Skinned `foldableSplitLayout`, `missionsSection`, `missionRow` (4pt status rail + asymmetric capsule), `missionDetailCard` (LCARS `APPROVE`/`DENY` pills with `.confirm`/`.alert` sounds), `composerSheet` (`NEW MISSION // DISPATCH`, pure black Form, RO/EN dictation bar, `DICTATE`/`STOP`, `CANCEL`/`DISPATCH`), and optional-palette `missionStatusColor`.
- **macOS (`MacOS/Daily/Views/Positron/PositronMainView.swift`)**: Skinned 3-column root layout, `missionRail`, `NEW MISSION` pill, `missionRow` (4pt status rail), `centerCanvas`, `quotaHeaderStrip`, `emptyComposerCanvas` (`MISSION CONTROL // DISPATCH`), `missionDetailCanvas`, `promptComposer` (`LAUNCH`/`SEND`), and optional-palette `statusColor`.
- **Android (`Android/.../presentation/positron/PositronMainView.kt`)**: Skinned quota bars, `MISSIONS // LOG`, composer bar (`RO/EN`, directive field, mic, asymmetric send pill), `MissionRowItem` (5dp status rail + status capsule), `ApprovalCard` (`APPROVE`/`DENY` asymmetric pills), and `SelectorPill`.
- **WinUI 3 (`WinUI/Daily.WinUI/Views/PositronDetailPage.xaml/.cs`)**: Named and styled `QuotaStripBorder`, `TranscriptBorder`, `ComposerBorder`, `DiffDrawer`, `ApprovalBanner`, `SendButton` (`DISPATCH`), `ApproveButton`, and `DenyButton` inside `ApplyLcarsChrome()`.

### 4. TagDoS Import Tasks
- **iOS & macOS (`TagdosImportTasksSheet.swift`)**: Pure black canvas, `EXTERNAL TASKS // IMPORT` rule, asymmetric provider selector pills (Microsoft To Do / Google Tasks), LCARS `CANCEL` / `IMPORT (n)` toolbar buttons.
- **Android (`TagdosImportTasksSheet.kt`)**: Pure black `ModalBottomSheet`, `EXTERNAL TASKS // IMPORT` rule, asymmetric provider selector pills, `CANCEL` / `IMPORT (n)` buttons.
- **WinUI 3 (`TagdosNotesDetailPage.xaml.cs`)**: Styled Import Tasks `ContentDialog` with LCARS dark canvas, primary border, uppercase title/buttons, and accent button tokens.

### 5. Prism New Page, Copilot, Vault, Trash & History
- **iOS (`PrismMainView.swift` & `PrismSideStudioPane.swift`)**: Skinned `prismStartPageView` (`PRISM // NEW TAB`), `addPinnedSiteSheet`, `iosHistorySheet` (`ARCHIVE // BROWSING LOG`, `CLEAR`, `DONE`), `PrismSideStudioPane` (`SCIENCE // CO-PILOT` & `DATA // VAULT` asymmetric pills), and `PrismVaultTrashSheetIOS` (`VAULT // TRASH ARCHIVE`).
- **macOS (`PrismMainView.swift` & `PrismSideStudioPane.swift`)**: Skinned `prismStartPageView`, `historySheet`, `PrismSideStudioPane`, and `PrismVaultTrashSheet`.
- **Android (`PrismMainView.kt`)**: Added missing LCARS designsystem imports; skinned `PrismStartPage`, `showHistorySheet`, `AndroidVaultTrashSheet`, `showStudioSheet` (`Color.Black`), and `PrismStudioContent` (asymmetric `CO-PILOT` / `VAULT` tabs + `LcarsSegmentedRule`).
- **WinUI 3 (`PrismDetailPage.xaml.cs`)**: Styled `StartPageContainer`, `VaultPaneGrid`, `VaultBulkActionBar`, filter buttons (`ALL`, `UNFILED`, `+ FOLDER`, `SELECT`), `OpenHistoryDialogAsync` (`ARCHIVE // BROWSING LOG`), and `OpenTrashDialogAsync` (`VAULT // TRASH`).

### 6. Cosmos Tonight's Sky Observatory (Night-Vision Safe)
- **iOS & macOS (`CosmosDetailView.swift`)**: Strictly gated by `skin.isLcars && !vm.isNightVisionMode` on the `"Tonight (score)"` pill, `observatorySideDeck` (`ASTROMETRICS // TONIGHT`), `observatoryTelemetryContent`, and `tonightsBestSheet` (`ASTROMETRICS // TONIGHT'S SKY`).
- **Android (`CosmosScreen.kt`)**: Added missing LCARS designsystem imports; strictly gated by `LocalDailySkin.current.isLcars && !state.isNightVisionMode` on the `"Tonight (score)"` pill and `CosmosTonightsBestModal`.
- **WinUI 3 (`CosmosDetailPage.xaml.cs`)**: Styled `StargazingDeckCard`, `IssDeckCard`, and `DeckScoreValueText` inside `ApplyLcarsChrome()` (which already enforces `SkinManager.IsLcars && !_isNightVision`).

## Verification
- **macOS canonical**: Built cleanly (`xcodebuild`, no `-derivedDataPath`, automatic Apple Development signing) and relaunched.
- **iOS (`Schmitz`)**: Built cleanly and deployed via `xcrun devicectl`.
- **Android (`Trapper` & `RADAR`)**: Built `assembleDebugOptimized` and deployed via `adb`.
- **WinUI 3 (`ARM64` VM)**: Pulled from `origin/main` and verified `dotnet build ... --no-restore` with `0 Error(s)`.
- **Wear OS**: Unchanged in Wave C4; Pixel Watch 5 remains on Wave C3 Release R8 APK.
