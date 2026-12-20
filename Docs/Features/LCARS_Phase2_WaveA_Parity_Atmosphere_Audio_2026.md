# LCARS Phase 2 — Wave A: Deep Surface Parity, System Screens / Telemetry Codes & Granular Audio

**Data:** 20 decembrie 2026  
**Domeniu:** Toate cele 6 aplicații native (`iOS`, `macOS`, `Android`, `WinUI 3`, `watchOS`, `Wear OS`) + `DailyCore`  
**Garantie Egress:** **Zero Supabase Egress** — toate preferințele noi (`lcarsSoundVolume`, `lcarsSoundNavEnabled`, `lcarsSoundActionsEnabled`, `lcarsSoundAlertsEnabled`, `lcarsPanelCodesEnabled`) sunt stocate strict local.  
**Compatibilitate:** **Liquid Glass** și **Orbit** rămân identice byte-for-byte când `uiSkin == .liquidGlass` / `orbit`.

---

## 1. Control audio granular & timbru dual Classic (TNG) vs Modern (Picard)
- **`DailyCore` (`AppSettings.swift`, `LCARSSoundEngine.swift`, `LCARSEngineTests.swift`):**
  - Adăugate proprietățile strict locale cu decodare backward-compatible: `lcarsSoundVolume = 0.85`, `lcarsSoundNavEnabled = true`, `lcarsSoundActionsEnabled = true`, `lcarsSoundAlertsEnabled = true`, `lcarsPanelCodesEnabled = true`.
  - Clasificare pe 3 categorii (`navigation`: `tap`/`tab`/`back`, `actions`: `confirm`/`engage`/`scan`, `alerts`: `alert`).
  - Profile distincte de sinteză PCM:
    - **Classic (TNG):** cald, 2 armonice (`0.86 / 0.14`), pitch `1.0x`.
    - **Modern (Picard):** cristalin, 3 armonice (`0.76 / 0.18 / 0.06`), pitch `1.08x`.
  - Pool-uri `AVAudioPlayer` separate pe `CacheKey(effect, timbre)` cu volum live `0.15...1.0`.
- **`iOS` & `macOS` (`AppearanceSettingsSection.swift`):** Slider `Console Volume` (`15%–100%`), 3 pill-uri de categorie (`NAV`, `ACTIONS`, `ALERTS`), toggle `PANEL TELEMETRY CODES`.
- **`Android` (`AppSettings.kt`, `LcarsTheme.kt`, `MainActivity.kt`, `LcarsSoundEngine.kt`, `SettingsScreen.kt`):**
  - `ActiveUiSkinCache` sincronizat în `DailyTheme` pentru acces zero-alocare în Compose și non-Composable.
  - Bancă dublă WAV (`classic_*.wav` / `picard_*.wav`) în `SoundPool`, filtrare pe categorie, volum live.
  - Slider `CONSOLE VOLUME`, 3 pill-uri `NAV`/`ACTIONS`/`ALERTS`, switch `PANEL TELEMETRY CODES`.
- **`WinUI 3` (`WinUI/Daily.WinUI/Services/SettingsService.cs`, `LcarsSoundEngine.cs`, `AppearanceSettingsPage.xaml/.cs`):**
  - Cache WAV pinned cheiat pe `(effect, isPicard, volumeBucket)` (pași de 5%), filtrare categorii, sinteză dual-timbru.
  - `Slider` volum (`15–100%`), `CheckBox`-uri `NAV`/`ACTIONS`/`ALERTS`, `ToggleSwitch` coduri telemetrie.
- **`watchOS` (`WatchTheme.swift`):** `WatchLCARSSoundEngine` cheiat pe `(cue, isPicard)` cu sinteză dual-timbru Classic vs Picard + `panelCodesEnabled` în App Group (`group.com.intellidream.daily`).
- **`Wear OS` (`SoundAndHapticFeedback.kt`):** `pcmCache` cheiat pe `(cue, isPicard)` citit din `KEY_UI_SKIN` (`lcars_picard`), fără alocări pe firul Compose.

## 2. Ecrane de sistem LCARS & Panel Telemetry Codes (`01-MET`…`10-ENG`)
- **Coduri telemetrie pe cardurile Dashboard:**
  - Tag-uri discrete (`9pt`/`9sp` `Antonio`, colț dreapta-sus, toggleabile local prin `lcarsPanelCodesEnabled`) pe toate cele 10 carduri: `01-MET` (Weather), `02-AST` (Cosmos), `03-COM` (News), `04-BIO` (Health), `05-NEU` (Stress), `06-HAB` (Habits), `07-FIN` (Finances), `08-OPS` (TagDoS), `09-NAV` (Prism), `10-ENG` (Positron).
  - Implementat în `GlassCard.swift` (iOS/macOS) și `GlassCard.kt` (Android).
- **Login & Splash LCARS:**
  - **`iOS` & `macOS`:** `LoginView.swift` (`LCARSSegmentedRule` cu `DAYONE // ACCESS` + stardate live, ascunde glow-ul, card `00-ACC`) și `RootView.swift` (splash `.initializing` pe `#000000` cu `LCARS // INITIALIZING`, `LCARSSegmentedRule`, `LCARSStardate.string()` și `.lcarsNumeric`).
  - **`Android`:** `LoginScreen.kt` (bară segmentată LCARS + stardate live, fără orb/umbră, buton Google solid LCARS pill, card `00-ACC`).
  - **`WinUI 3`:** `LoginPage.xaml/.cs` (bară `LcarsLoginHeader` cu stardate live via `LcarsStardate.NowString()`, ascunde `LoginGlowEllipse` și `AppGemIcon`, buton Google LCARS pill negru/primary, sunete `Engage`/`Tap`).

## 3. Deep Surface Parity (eliminare navy hardcodat în hub-uri profunde)
- Adăugate token-urile semantice `panelSurface`, `panelElevated`, `panelCanvas` în `ThemeColors.swift` (iOS/macOS) și `ThemeColors.kt` (Android).
- Înlocuite culorile navy hardcodate (`#090F1E`, `#0D182E`, `#060B16`, `#0D1324`, `#0A1020`, `#081426`, `#060D1A`, `#0F1A2E`, `#0F1B30`, `#0D1A35`, `#0A1224` etc.) în toate hub-urile profunde:
  - **iOS & macOS:** `TagdosNotesHubView`, `PrismMainView`, `PrismSideStudioPane`, `SmartBriefingOverlayView`, `HealthMainView`, `DailyFoldableCompanionPane`, `PerspectivesComparisonPane`, `HeaderGreetingView`, `MacOSSidebarView`, `LoreenGlyphStudioView`, `LoreenCodexView`, `LoreenInitiationSheet`.
  - **Android:** 20 fișiere de prezentare (`PositronMainView`, `PrismMainView`, `HealthMainView`, `StressStudioView`, `SleepAICoachCard`, `ConstellationSheet`, `ConstellationHandoffBanner`, `DailyFoldableCompanionPane`, `SmartBriefingFoldablePane`, `HabitsMainView`, `DashboardView`, `TagdosNotesDashboardCard` — cu `fadeBrush` reactiv prin `remember(activeSkin)` — `SmartBriefingBottomSheet`, `NewsFeedsManagementSheet`, `NewsReaderSheet`, `NewsFeedView`, `TagdosNotesHubView`, `TagdosQuickNotesView`, `WeatherDetailView`, `FinancesMainView`).

## 4. Verificare & Deployment
- **`DailyCore`:** `swift test --package-path DailyCore --filter LCARSEngineTests` — **6/6 passed** (`0.029s`).
- **`macOS` (canonic, fără `-derivedDataPath`):** `BUILD SUCCEEDED`, instanță unică lansată (`Daily.app`).
- **`iOS` (`Schmitz`):** `BUILD SUCCEEDED`, instalat via `xcrun devicectl`.
- **`Android`:** `testDebugUnitTest assembleDebugOptimized` (`7.8 MB`, R8) — **BUILD SUCCESSFUL**, instalat & pornit pe **Trapper** (`Pixel 9 Pro`) și **RADAR** (`SM_F971B`).
- **`watchOS`:** `BUILD SUCCEEDED`, instalat pe **WU2** (`Apple Watch Ultra 2`).
- **`Wear OS`:** `assembleRelease` (`9.8 MB`, R8) — **BUILD SUCCESSFUL** (PW5 offline în `adb` la momentul instalării).
- **`WinUI 3`:** Verificat pe Parallels Windows 11 VM (`ARM64`, `0 Error(s)`) după commit/push.
