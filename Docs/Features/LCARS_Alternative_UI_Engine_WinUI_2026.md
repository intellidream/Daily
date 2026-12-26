# LCARS Alternative UI Engine & Chrome Shell — WinUI 3 (Phase 1B-2)

## Overview
Adds a strictly local, zero-egress alternative **Star Trek LCARS** UI engine and chrome shell to `WinUI/Daily.WinUI` (Windows App SDK, .NET 10, `ARM64`), matching the 3-skin architecture established on iOS, macOS, and Android:

1. **Liquid Glass** (default Mica/Acrylic, preserved byte-for-byte)
2. **LCARS Classic (TNG)** — Amber `#FF9900`, Peach `#FFCC99`, Lavender `#CC99CC`, Periwinkle `#9999FF`, Ice Blue `#99CCFF`, Alert `#CC4444` on pure OLED `#000000`
3. **LCARS Modern (Picard)** — Cyan `#55CCFF`, Gold `#F5A623`, Cobalt `#4F8BFF`, Slate-Blue `#7CA6D8`, Sky `#88E0FF`, Crimson `#FF3B30` on pure OLED `#000000`

All navigation flows, `RootFrame.CacheSize = 11`, active `WebView2` instances, keyboard shortcuts (`Ctrl+1..0`, `Ctrl+S`, `Ctrl+R`, `Ctrl+Shift+P`), and Supabase sync logic remain 100% intact.

## Key Components
- **Strictly Local Persistence (`WinUI/Daily.WinUI/Services/SettingsService.cs`)**
  - Added `UiSkin` (`"LiquidGlass"` | `"LcarsClassic"` | `"LcarsPicard"`) and `LcarsSoundEffectsEnabled` (default `false`) exclusively in `%LocalAppData%\Daily.WinUI\settings.json`. **Root `Services/SettingsService.cs` and `UserPreferences` were NOT touched — zero Supabase Egress.**
- **Font & Theme Dictionaries**
  - Bundled 72 KB SIL OFL `Assets/Fonts/Antonio-Regular.ttf` (`CopyToOutputDirectory=PreserveNewest`) and registered `{StaticResource LcarsFont}` in `App.xaml`.
  - Created `Themes/LcarsClassicTheme.xaml` and `Themes/LcarsPicardTheme.xaml` defining OLED `#000000` brushes in both `Dark` and `Light` `ThemeDictionaries` so LCARS renders authentically regardless of Windows system theme.
- **Engine & Audio (`Services/`)**
  - `LcarsPalette.cs`: `AppUiSkin`, `LcarsPalette.Classic`/`.Picard`, and `LcarsStardate`.
  - `SkinManager.cs`: Swaps the active LCARS `ResourceDictionary` in `Application.Current.Resources.MergedDictionaries` (preserving `XamlControlsResources`), toggles `SystemBackdrop` (`null` in LCARS; restores `MicaBackdrop`/`DesktopAcrylicBackdrop` in Liquid Glass), pulses `RequestedTheme` to live-refresh `{ThemeResource}` bindings across cached pages without teardown, and propagates cleanly to all secondary windows registered in `App.RegisterSecondaryWindow`.
  - `LcarsSoundEngine.cs`: Pure C# 44.1 kHz 16-bit mono PCM WAV synthesizer (15ms DAC lead-in, 6ms Hann fades, cached pinned buffers) played asynchronously via `winmm.dll` `PlaySoundW` (`SND_MEMORY | SND_ASYNC | SND_NODEFAULT`). Disabled by default.
- **Chrome Shell, Controls & Views**
  - `MainWindow.xaml/.cs`: Collapsible `LcarsTelemetryStrip` row beneath `AppTitleBar` featuring sweeping elbow cap, skin badge, segmented accent bars, live `STARDATE`, and `ONLINE` cap. Preserves `SetTitleBar(AppTitleBar)` and all accelerators.
  - `Controls/GlassWidgetContainer.cs`: In LCARS mode, stops the 1s aging `DispatcherTimer`, hides dirt/noise/wipe overlays, and applies crisp asymmetric corner radius + 4px left accent spine.
  - `Controls/FloatingGlassCapsule.xaml.cs` & `Controls/DesktopSidebarView.xaml.cs`: High-contrast OLED LCARS command bars with `Antonio` typography and opt-in `ChirpTab` audio feedback.
  - `TaskbarCompanionWindow.cs`: Disables `DesktopAcrylicBackdrop` and uses pure `#000000` OLED background when LCARS is active.
  - `Views/AppearanceSettingsPage.xaml/.cs`: Added **Interface Skin** selector card (3 swatch cards with OLED badges), **LCARS Sound Effects (Chirp)** toggle, and **Test Chirp** button.
  - `Views/CalendarDetailPage.xaml`: Switched Scheduler header/ruler backgrounds to transparent so the OLED canvas shines through cleanly.
  - `Views/RssFeedDetailPage.xaml.cs`: Emits `#000000` OLED reader CSS with LCARS accent links/metadata in LCARS mode.
  - `Services/LcarsHubChromeHelper.cs` & Hub Headers (`Habits`, `Calendar`, `Health`, `Finances`, `Weather`, `Cosmos`, `Prism`, `RssFeed`, `TagDoS`, `Poesis`): `ApplyRuleToHeaderGrid` now allocates a dedicated `Row 1 (Auto)` strictly below all `Row 0` header controls (tracked via `ConditionalWeakTable` and cleanly restored on exit to Liquid Glass), removing any overlap between LCARS segmented rule bars and header buttons/subtitles/tabs; removed negative top margins in `TagdosNotesDetailPage.xaml` and `PoesisDetailPage.xaml`, and switched fixed-height headers in `CosmosDetailPage.xaml` (`MinHeight="76"`) and `RssFeedDetailPage.xaml` (`MinHeight="60"`) to `Height="Auto"` so LCARS rules fit with balanced vertical breathing room.

## Verification
- **Commits:** `bd83dd3c` (feature) + `4432d29f` (qualified `Daily_WinUI.Services.SkinManager` in `App.xaml.cs`).
- **Parallels Windows 11 VM (`ARM64`):** `dotnet build -c Debug -p:Platform=ARM64 --no-restore` -> **Build succeeded, `0 Error(s)`** (12.4s). Verified clean process termination of stale instance (`PID 1664`) and fresh ARM64 output generation.
