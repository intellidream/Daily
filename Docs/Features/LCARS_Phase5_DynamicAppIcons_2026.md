# Phase 5 — Luminous TNG Default Icon & Dynamic LCARS App Icons (2026)

## Overview

Phase 5 introduces a unified **Luminous Orbit** default application icon (Proposal C — original cyan/electric-blue/magenta colorway active for live comparison, with `--tng` retained in the generator to switch back to the amber/lilac Luminous TNG master at any time) alongside mathematically exact, pure CoreGraphics vector **LCARS Classic (A-TNG)** and **LCARS Modern (A-Picard)** dynamic icons across all six DayOne native applications (`iOS`, `macOS`, `watchOS`, `Android`, `Wear OS`, and `WinUI 3`).

All icon switching is strictly local (zero Supabase Egress, zero remote assets, zero background polling).

---

## Visual Masters (`Resources/AppIcon/`)

Generated deterministically by [`Scripts/generate_all_appicons.swift`](../../Scripts/generate_all_appicons.swift):

- **`source_orbit_original.jpg` / `source_orbit_tng.jpg`**: Persisted Proposal C source masters so switching default colorway is a single local command (`swift Scripts/generate_all_appicons.swift` for original cyan/blue/magenta, or `--tng` for warm amber/lilac).
- **`appicon_orbit_1024.png` / `appicon_orbit_transparent_1024.png`**: Active Luminous Orbit default master on pure `#000000` (original cyan/electric-blue/magenta at `1.05x` scale with cyan-blue-magenta macOS squircle rim; `--tng` uses `1.12x` scale and warm amber/lilac rim); near-black noise clamped to `#000000`; transparent cutout keeps the central orb solid opaque while extracting outer ring alpha smoothly.
- **`appicon_lcars_classic_1024.png` / `_transparent_1024.png`**: Proposal A — TNG pure vector Okudagram (`rx = 398, ry = 240, stroke = 56`), parametric cardinal breaks (`0°/90°/180°/270°`, `7.2°` gap) producing a symmetric alternating figure-8 over-under weave in Amber (`#FF9900`), Peach (`#FFCC99`), Lilac (`#CC99CC`), and Periwinkle (`#9999FF`), surrounding a `#0B0E16` sensor core (`r = 166`) with 6-segment amber reticle and glowing center dot.
- **`appicon_lcars_picard_1024.png` / `_transparent_1024.png`**: Proposal A — Picard pure vector double-rail Okudagram (`Gold #F5A623` + `Cobalt #4F8BFF` and `Cyan #55CCFF` + `Ice #88E0FF`), `#080C14` sensor core with 8-segment outer reticle, thin inner ring, 8 radial tick marks, and glowing cyan center dot.
- **`appicon_monochrome_1024.png`**: Pure `#FFFFFF` transparent vector silhouette powering Android Material You `<monochrome>`, iOS 18 Tinted icons, and the macOS `MenuBarExtra` black template icon.

---

## Platform Implementation Matrix

| Platform | Default Icon | Dynamic LCARS Switching | Toggle & Default | In-App Logos |
| --- | --- | --- | --- | --- |
| **iOS** (`Schmitz`) | C-TNG `AppIcon` (Any / Dark / Tinted) | `UIApplication.shared.setAlternateIconName` via `AppIconManager.swift` (`AppIconLcarsClassic`, `AppIconLcarsPicard`) | `SYNC APP ICON WITH LCARS` (**ON**) | `AppLogo*` in About, `LaunchLogo` |
| **macOS** | C-TNG `960×960` continuous squircle (`r = 215`) | `NSApplication.shared.applicationIconImage` + `NSApp.dockTile.display()` via `MacAppIconManager.swift` (`DockIconLcarsClassic`, `DockIconLcarsPicard`, reset to `nil`) | `SYNC DOCK ICON WITH LCARS` (**ON**) | `AppLogo*` in About (fixed label: `"DayOne for macOS"`), `MenuBarLcarsIcon` template in `MenuBarExtra` |
| **watchOS** (`WU2`) | C-TNG static `1024×1024` (`setAlternateIconName` unsupported by watchOS) | N/A (OS limitation) | N/A | Dynamic `OrbitLogo*` in `AboutView.swift` |
| **WinUI 3** | C-TNG `AppIcon.ico`, `TrayIcon*.ico`, MSIX tiles, Splash & Wide | `SkinManager.ApplyWindowIcon` (`SetTaskbarIcon` + `SetTitleBarIcon`, `SetIcon` fallback) on all 8 window sites, live System Tray icon, plus STA-threaded `IShellLinkW` + `IPersistFile` + `SHCNE_UPDATEITEM` sync for `Daily.lnk` | `Sync App & Taskbar Icon with LCARS` (**ON**) | `TitleBarOrbitIcon`, `LoadingGemIcon`, `AboutPage`, `SettingsPage` (`NavAbout`), `DesktopSidebarView`, `TaskbarGlanceFlyoutControl` |
| **Android** (`Trapper`, `RADAR`) | C-TNG adaptive icon (`#000000` bg, `66%` safe-zone fg, `<monochrome>`) | 3 `<activity-alias>` entries (`.LauncherOrbit`, `.LauncherLcarsClassic`, `.LauncherLcarsPicard`) managed by `LauncherIconManager.kt` on background (`startedActivityCount == 0`, `!isChangingConfigurations`, enable-target-first, `DONT_KILL_APP`) | `DYNAMIC LAUNCHER ICON (BETA)` (**OFF**) | Launcher & notifications |
| **Wear OS** (`PW5`) | C-TNG static adaptive icon (`#000000` bg, `68%` safe-zone fg, `<monochrome>`) | N/A (unsafe on Wear OS launchers) | N/A | Dynamic `orbit_logo*` in `AboutScreen.kt` |

---

## Key Safety Details

- **iOS**: `ASSETCATALOG_COMPILER_INCLUDE_ALL_APPICON_ASSETS = YES` and `ASSETCATALOG_COMPILER_ALTERNATE_APPICON_NAMES = (AppIconLcarsClassic, AppIconLcarsPicard)` configured for both Debug and Release; `AppIconManager` skips redundant switches when `alternateIconName == targetName`. Icon sets use pure iOS 18 single-size `1024×1024` (`Any`, `Dark`, `Tinted`) with legacy multi-size slots removed, and `CFBundleVersion` is bumped to `2` via `$(CURRENT_PROJECT_VERSION)` across host apps & extensions to flush stale `iconservicesagent` / Notification Center caches. Both iOS and macOS `RootView.swift` loading screens (`case .initializing`) now display the active LCARS emblem (`AppLogoLcarsClassic` / `AppLogoLcarsPicard`).
- **macOS**: Canonical Xcode automatic signing preserved; `MacAppIconManager` resets `applicationIconImage = nil` to restore the canonical signed bundle icon.
- **WinUI 3**: `SyncAppIconSwitch` omits hardcoded `IsOn="True"` in XAML and stays guarded by `_isSyncing` and `IsLoaded` in `AppearanceSettingsPage.xaml.cs` (preventing premature `Toggled` events). `SyncPinnedTaskbarShortcut()` runs on a dedicated STA background thread and only modifies `Daily.lnk` when its target ends with `Daily.WinUI.exe` and the icon location changed. `MainWindow()` calls `SkinManager.ApplyToWindow(this, isCompanionAcrylic: false)` explicitly during construction.
- **Android**: All deep links, OAuth PKCE callbacks (`com.intellidream.daily`, `.desktop`, Google Tasks, `daily://`), Share Targets (`SEND`), `ViewPermissionUsageActivity`, and Glance Widget receivers remain untouched on `.MainActivity`. Only `ACTION_MAIN` + `CATEGORY_LAUNCHER` moved onto the 3 `<activity-alias>` entries.
- **Verification**: All icon masters and macOS squircle renders visually inspected prior to compilation.
