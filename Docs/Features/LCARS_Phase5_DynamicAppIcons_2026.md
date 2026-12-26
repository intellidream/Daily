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

- **iOS**: `ASSETCATALOG_COMPILER_INCLUDE_ALL_APPICON_ASSETS = YES` and `ASSETCATALOG_COMPILER_ALTERNATE_APPICON_NAMES = (AppIconLcarsClassic, AppIconLcarsPicard)` configured for both Debug and Release; `AppIconManager` skips redundant switches when `alternateIconName == targetName`. Primary icon set renamed to **`AppIconOrbit`** (`CFBundleVersion = 3` across host + extensions) to invalidate stale iOS `lsd.iconscache` / `iconservicesagent` entries keyed on `("com.intellidream.daily", "AppIcon")` without uninstalling. Icon sets use pure iOS 18 single-size `1024×1024` (`Any`, `Dark`, `Tinted`) with legacy multi-size slots removed. Both iOS and macOS `RootView.swift` loading screens (`case .initializing`) now display the active LCARS emblem (`AppLogoLcarsClassic` / `AppLogoLcarsPicard`).
- **macOS**: Canonical Xcode automatic signing preserved; `MacAppIconManager` resets `applicationIconImage = nil` to restore the canonical signed bundle icon.
- **WinUI 3**: `SyncAppIconSwitch` omits hardcoded `IsOn="True"` in XAML and stays guarded by `_isSyncing` and `IsLoaded` in `AppearanceSettingsPage.xaml.cs` (preventing premature `Toggled` events). `SyncPinnedTaskbarShortcut()` runs on a dedicated STA background thread and only modifies `Daily.lnk` when its target ends with `Daily.WinUI.exe` and the icon location changed. `MainWindow()` calls `SkinManager.ApplyToWindow(this, isCompanionAcrylic: false)` explicitly during construction.
- **Android**: All deep links, OAuth PKCE callbacks (`com.intellidream.daily`, `.desktop`, Google Tasks, `daily://`), Share Targets (`SEND`), `ViewPermissionUsageActivity`, and Glance Widget receivers remain untouched on `.MainActivity`. Only `ACTION_MAIN` + `CATEGORY_LAUNCHER` moved onto the 3 `<activity-alias>` entries.
- **Verification**: All icon masters and macOS squircle renders visually inspected prior to compilation.

---

## Windows 11 Dedicated Icon Pipeline (`Scripts/generate_winui_appicon.swift`)

Windows 11 icons are generated independently from macOS squircles (no macOS drop-shadow padding!) so they fill the full taskbar/shell silhouette cleanly at every DPI:

- **Full-Bleed Windows Plate (`98%` / `1004×1024`)**: Continuous rounded square (`r = 220`), pure `#000000` background, zero outer shadow margin, subtle hairline specular rim only on sizes `≥ 48px` (`0.85px` at `48–96px`, `1.5px` at `128–256px`).
- **Optical Size-Adaptive LCARS Vectors (`4×` supersampled, progressive `2×` halving)**:
  - `≥ 64px`: Full TNG & Picard double-rail Okudagram detail (incl. 8 inner ticks on Picard).
  - `36–63px` (Windows 11 Taskbar @ 150–200% DPI): Bold thickened rails, single high-contrast rail for Picard so nothing collapses below `1px`.
  - `< 36px` (`16–32px` System Tray, Titlebar, Explorer list): Micro-tuned emblem with thick rings and bright core dot.
- **Luminous Orbit Micro-Sharpening**: Progressive `2×` halving + `CISharpenLuminance` (`0.35`) for sizes `≤ 64px`.
- **High-Contrast Light-Taskbar Variant**: `TrayIconLightTheme.ico` & `Square44x44Logo.targetsize-*_altform-lightunplated.png` apply saturation boost + tight `#0A0E18` halo backing so luminous rings pop sharply on light Windows 11 taskbars.
- **Complete MSIX & In-App Set**: Multi-res `AppIcon*.ico` (`16..256`), `TrayIcon*.ico` (`16..256`), `OrbitIcon*-Unplated-128.png`, dedicated micro-optical **`OrbitIcon*-Micro-64.png`** (matching SysTray's bold optical weight for Titlebar `16dip`, Sidebar `22dip`, Glance Flyout `20dip`, and Settings `NavAbout`), full `StoreLogo`, `Square44x44Logo` (all scales + 14 `unplated` + 6 `lightunplated` target sizes), `Square150x150Logo`, `Wide310x150Logo`, and `SplashScreen` — all marked `PreserveNewest` so dev MSIX `InstallLocation` always gets fresh copies.
- **Runtime Polish**:
  - `SkinManager.ApplyWindowIcon()` loads DPI-exact Win32 icons (`LoadImageW` + `GetSystemMetricsForDpi`) and sends live `WM_SETICON` (`ICON_BIG`, `ICON_SMALL`, `ICON_SMALL2`) alongside `SetTaskbarIcon(IconId)` / `SetTitleBarIcon(IconId)` (releasing prior handles via `DestroyIcon`), so the running Windows 11 Taskbar & Alt+Tab icons switch instantaneously with LCARS.
  - `MainWindow.UpdateTrayIcon()` picks the exact DPI-aware `SM_CXSMICON`/`SM_CYSMICON` size via `GetSystemMetricsForDpi`.
  - `MainWindow()` calls `ApplyLcarsChromeVisuals()` before `LoadingStoryboard.Begin()` so frame 0 of the startup loading overlay already displays the active skin logo.
  - `SettingsPage.xaml/.cs` uses `<ImageIcon>` (Direct2D pipeline matching Titlebar & SysTray) instead of `<BitmapIcon>`.
  - `MainPage.xaml/.cs` replaces both stale `GemAIcon.svg` (`SmartBriefAIIcon` & `LoadingAIIcon`) with live skin-aware `OrbitIcon-256.png` / LCARS emblem + dynamic `AIIconGlow`.
  - `AboutPage.xaml` removes the nested grey/bordered double-box around the icon.
  - `LoginPage.xaml/.cs` replaces the stale `GemIcon.svg` with the live skin-aware `OrbitIcon-256.png` / LCARS emblem.
  - `App.xaml` `AppIconSource` updated from stale `appicon.theme-dark/light.svg` to `OrbitIcon-Micro-64.png`.
  - `Package.appxmanifest` background updated to `#000000` and version bumped to `1.1.1.0` so `Add-AppxPackage -Register` cleanly refreshes the dev MSIX package's MRT resource cache (Start Menu tile & OS SplashScreen) without `0x80073CFB`.
  - `MainWindow.xaml` `LcarsStripElbowCap` switched from fixed `Width="76"` to `MinWidth="96"` with `Padding="14,0,8,0"` so `"LCARS PICARD"` / `"LCARS CLASSIC"` never clips the leading `"L"` past the `10px` rounded cap.
  - `Daily.WidgetsHost.csproj` embeds `<ApplicationIcon>..\Daily.WinUI\Assets\AppIcon.ico</ApplicationIcon>`.
  - `Scripts/generate_all_appicons.swift` delegates its WinUI section to `Scripts/generate_winui_appicon.swift` so both stay in sync.
  - `SkinManager.ApplyTaskbarOverlay()` uses native Win32 COM `ITaskbarList3.SetOverlayIcon` (with dedicated supersampled `TaskbarOverlayLcarsClassic.ico` / `TaskbarOverlayLcarsPicard.ico` badges, DPI-aware via `GetSystemMetricsForDpi`) when running as a **Packaged MSIX** app (required for Phi Silica NPU), attaching a crisp LCARS badge over the static MSIX Taskbar button (cleared in Liquid Glass or when icon sync is disabled). Re-attached automatically on first activation, visibility restore (`AppWindow_Changed`), and Close-to-Tray restore (`AppWindow_Closing` resets flag + `ShowAndActivate` schedules immediate + 450ms refresh).
  - **Unified LCARS Micro-Sensor Ring (16–24px Optical Tier)**:
    - **WinUI 3**: `TrayIconLcarsClassic/Picard.ico`, `OrbitIconLcarsClassic/Picard-Micro-64.png` (Titlebar, Sidebar, Glance Flyout, Settings `NavAbout`), and the `16/20/24px` micro layers of `AppIconLcarsClassic/Picard.ico` now use the full-bleed Varianta 1 obsidian LCARS Sensor Ring medallion (while `≥ 32px` keeps the full plated Okudagram).
    - **macOS**: `MenuBarLcarsIcon` (`@1x` 18px / `@2x` 36px template) switched to the pure monochrome LCARS Sensor Ring vector template for crisp rendering beside BPM/Cosmos in the menu bar.
    - **Android**: `TagdosNotificationScheduler.kt` switched from `R.mipmap.ic_launcher` to pure `#FFFFFF` vector drawable `R.drawable.ic_stat_dayone_lcars` (`24dp` LCARS Sensor Ring) for crisp status-bar notification icons.
  - `SkinManager.SyncPinnedTaskbarShortcut()` scans all `*.lnk` shortcuts in `User Pinned\TaskBar` targeting `Daily.WinUI.exe` (supporting both `Daily.lnk` and `DayOne.lnk`) for unpackaged launches.
  - Note: On Windows 11 **Packaged MSIX** (required for Phi Silica NPU), Start Menu tiles and the base Taskbar button icon are OS-bound to the static `Package.appxmanifest` (`Square44x44Logo` / Luminous Orbit); the live LCARS Taskbar Overlay badge (`ITaskbarList3.SetOverlayIcon`), System Tray, Titlebar, Startup Splash, Briefing, Sidebar, Glance, About, Login, and Settings all switch dynamically with LCARS. When launched **unpackaged** (`Daily.WinUI.exe` directly), the entire Taskbar button icon also switches dynamically.
