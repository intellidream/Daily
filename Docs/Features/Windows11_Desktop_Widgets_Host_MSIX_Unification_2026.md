# Windows 11 Desktop Widgets Host — MSIX Unification, IPC v2 & Lifecycle Architecture (2026)

**Data:** 2026-12-26  
**Platformă:** Windows 11 (ARM64 & x64, WinUI 3 Packaged MSIX — `5E79C9CD-7CAD-4C34-8223-D6A8F1E74763_1z32rh13vfry6`, v1.1.3.0)  
**Componente:** `WinUI/Daily.WinUI/DesktopWidgets/{DailyStoragePaths,WidgetsHostRunner,WidgetsHostIpc,WidgetsHostAutoStartManager,DesktopWidgetManager}.cs`, `WinUI/Daily.WinUI/App.xaml.cs`, `WinUI/Daily.WinUI/MainWindow.xaml.cs`, `WinUI/Daily.WinUI/Services/SettingsService.cs`, `Services/DatabaseService.cs`, `WinUI/Daily.WinUI/Package.appxmanifest`, `WinUI/Daily.WinUI/Daily.WinUI.csproj`, `WinUI/Daily.WinUI/Views/AppearanceSettingsPage.xaml(.cs)`, `WinUI/Daily.WidgetsHost/App.xaml.cs`

---

## 1. Problema rezolvată (MSIX Split-Brain)

Anterior, `Daily.WinUI.exe` rula **Packaged MSIX** (necesar pentru Phi Silica NPU), virtualizând `LocalApplicationData` în:
- `%LOCALAPPDATA%\Packages\5E79C9CD-7CAD-4C34-8223-D6A8F1E74763_1z32rh13vfry6\LocalCache\Local\DailyApp\Daily.db3`
- `%LOCALAPPDATA%\Packages\5E79C9CD-7CAD-4C34-8223-D6A8F1E74763_1z32rh13vfry6\LocalCache\Local\Daily.WinUI\settings.json`

`Daily.WidgetsHost.exe` era lansat din `WinUI\Daily.WidgetsHost\bin\...` cu `UseShellExecute = true` (**unpackaged**), deci citea folderul nevirtualizat `%LOCALAPPDATA%\DailyApp\Daily.db3` și `%LOCALAPPDATA%\Daily.WinUI\settings.json`, provocând date înghețate și skin desincronizat deși IPC-ul livra `refresh`/`skin`.

Încercarea intermediară de a rula un al doilea executabil WinUI 3 (`WidgetsHost\Daily.WidgetsHost.exe`, `WindowsPackageType=None`, `WindowsAppSDKSelfContained=true`) cu identitatea MSIX moștenită a eșuat live cu `0x80000012 (RO_E_INVALID_METADATA_FILE)` din cauza limitării single-project MSIX privind `resources.pri` și graful unic de metadate XAML.

---

## 2. Arhitectura unificată single-binary (`Daily.WinUI.exe --widgets-host`)

Host-ul desktop rulează acum ca **proces separat suplu**, folosind exact același executabil MSIX (`Daily.WinUI.exe --widgets-host`):

- **Identitate MSIX 100% unificată & Zero Split-Brain**: același `PackageFamilyName`, același `resources.pri`, `App.xbf` și `DesktopWidgets\*.xbf`, zero coliziuni `0x80000012` și ~120 MB mai puțin în pachetul MSIX.
- **Consum minim**: `WidgetsHostRunner` nu instanțiază `MainWindow`, `SupabaseClient`, `Syncfusion`, `WebView2`, `LLamaSharp` sau `Phi Silica`. Memoria rezidentă tipică pe Windows 11 ARM64 este ~219–233 MB cu 4 widgeturi active (zero egress Supabase).
- **Protecție single-instance**: PID-ul host-ului este salvat în `widgetshost.pid` (`DailyStoragePaths.WidgetsHostPidFilePath`); `App.Main` ignoră acest PID în logica de înlocuire/activare a instanței principale DayOne.

---

## 3. Stocare unificată & siguranță la concurență

- **`DailyStoragePaths.cs`**: sursă unică pentru `IsPackaged`, `PackageFamilyName`, `AppVersion`, `DataDir`, `DatabasePath`, `SettingsDir`, `SettingsFilePath`, `CosmosCacheDir` și `WidgetsHostPidFilePath`, cu suport pentru argumente explicite `--data-dir`, `--settings-dir`, `--cosmos-cache-dir` (necesar și în dev unpackaged).
- **`DatabaseService.cs`**: overload opțional `DatabaseService(string? appDataPathOverride)` păstrând compatibilitatea completă cu iOS/Android/MAUI și auto-recovery (`quick_check(1)` + carantinare).
- **`SettingsService.cs`**:
  - Mutex numit cross-process (`Local\Daily_SettingsJson_FileMutex`).
  - Scriere atomică (`${path}.${pid}.tmp` + `File.Move(..., overwrite: true)`).
  - Reîncărcare automată în `Load()` când `LastWriteTimeUtc` se schimbă pe disc.
  - Metodă atomică `Update(Action<AppSettings>)` folosită de `DesktopWidgetManager` și setările host-ului pentru a elimina suprascrierile pierdute între procese.
- **Căi hardcodate eliminate**: `DesktopPoesisWidgetView.xaml.cs` și `DesktopCosmosWidgetView.xaml.cs` folosesc `DailyStoragePaths`.

---

## 4. IPC v2 bidirecțional, Lifecycle & Auto-start

- **Named Pipe bidirecțional (`Daily_WidgetsHost_IpcPipe`, `PipeDirection.InOut`)**:
  - `ProtocolVersion = 2`.
  - Comenzi noi: `status` / `hello` (returnează JSON cu `ProtocolVersion`, `HostVersion`, `Pid`, `ExePath`, `ExeWriteUtcTicks`, `IsPackaged`, `PackageFamilyName`, `DataDir`, `SettingsDir`, `DbPath`, `DbExists`, `LifecycleMode`, `RefreshMinutes`, `StartedAtUtc`, `WidgetCount`), `ping` (`pong`) și `reload_config`.
  - Comenzile existente (`refresh`, `skin`, `show_all`, `hide_all`, `lock`, `unlock`, `reset`, `add:...`, `shutdown`) returnează `ok`.
  - **Fix important**: `shutdown` și `parent-exit` închid ferestrele (`CloseAllSecondaryWindows()`) **fără** a apela `HideAll()`, păstrând `DesktopWidgetsEnabled = true` la următorul restart.
- **`EnsureHostRunningAsync()`**: compară versiunea IPC, `IsPackaged`, `DataDir`, `SettingsDir`, `ExePath`, timestamp-ul executabilului și `LifecycleMode`; la orice diferență (ex. upgrade sau schimbare lifecycle) închide curat instanța veche și pornește una nouă cu `UseShellExecute = false` pentru moștenirea tokenului MSIX.
- **Moduri Lifecycle**:
  - **`Independent`** *(implicit)*: widgeturile rămân active după închiderea `Daily.WinUI`.
  - **`LinkedToMainApp`**: atașează host-ul la un Windows `JobObject` (`JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE`), pasează `--parent-pid` ca watcher secundar și trimite `shutdown` din `MainWindow.ExitApp()` (pe un thread-pool task cu `Wait(750)` pentru a evita orice deadlock UI). Close-to-Tray **nu** închide widgeturile.
- **Navigare inversă MSIX**: `ForwardNavigationToMainApp` și `ForwardUriToMainApp` lansează protocolul `com.intellidream.daily.desktop://` când rulează packaged (rescriind `daily://` → `com.intellidream.daily.desktop://`).
- **Auto-start (`WidgetsHostAutoStartManager.cs`)**:
  - Packaged MSIX: `<desktop:Extension Category="windows.startupTask" Executable="Daily.WinUI.exe" EntryPoint="Windows.FullTrustApplication">` cu `TaskId="DayOneWidgetsHostStartupTask"`; `ShouldRunAsWidgetsHost()` detectează `ExtendedActivationKind.StartupTask` și pornește direct modul suplu. Orice intrare veche `HKCU\...\Run\DailyWidgetsHost` este eliminată automat.
  - Unpackaged dev fallback: `HKCU\...\Run\DailyWidgetsHost` cu `--widgets-host --data-dir ... --settings-dir ... --cosmos-cache-dir ...`, auto-reconciliat la pornire.

---

## 5. UI în Settings (`AppearanceSettingsPage`)

Card dedicat **Desktop Widgets Host** chiar sub cardul **Desktop Widgets**, cu:
- Badge live (`Running` / `Mismatch` / `Stopped` / `Unavailable`).
- Diagnostic live (`PID`, `Version`, `IPC v2`, `MSIX Packaged`, `Lifecycle`, număr widgeturi, interval refresh, verificare `Unified DB ✓` și avertizare non-distructivă dacă există un fișier vechi nevirtualizat).
- Selector **Host Lifecycle Mode** (`Independent` / `Linked to DayOne`) cu restart automat.
- Toggle **Auto-start at Windows Login** (`MSIX StartupTask` / `Registry Run`).
- Selector **Background Refresh Interval** (`5 / 15 / 30 / 60 min`, aplicat live via `reload_config`).
- Acțiuni **Restart Host**, **Resync Now**, **Repair**.

---

## 6. Verificare live pe Windows 11 VM (ARM64)

- **Build & Packaging**: `dotnet build WinUI\Daily.WinUI\Daily.WinUI.csproj -c Debug -p:Platform=ARM64` — **0 erori**. Artefactele vechi `WidgetsHost\` și `Daily.WidgetsHost.exe`/`.dll` au fost curățate.
- **Manifest**: `Package.appxmanifest` v1.1.3.0 înregistrat in-place via `Add-AppxPackage -Register` (păstrând datele din `LocalCache\Local`).
- **Identitate & IPC v2**:
  - `Daily.WinUI.exe` (`PID 2228`, main) + `Daily.WinUI.exe --widgets-host` (`PID 16148`, ~224 MB, `ActiveWidgets=4`).
  - Handshake `status`: `ProtocolVersion=2`, `HostVersion="1.1.3.0"`, `IsPackaged=true`, `PackageFamilyName="5E79C9CD-7CAD-4C34-8223-D6A8F1E74763_1z32rh13vfry6"`, `DbPath` = `...\LocalCache\Local\DailyApp\Daily.db3`, `DbExists=true`.
  - `ping` → `pong`, `reload_config` → `ok`, `widgetshost.pid` corect, **0 crash-uri** în Event Viewer, zero intrări concurente în `HKCU\...\Run`.
- **Lifecycle**:
  - `Independent`: după `exit` pe `DailyWinUI_ProtocolPipe`, main app s-a închis iar host-ul (`PID 16148`) a rămas activ și responsiv.
  - Mismatch auto-restart: la schimbarea `DesktopWidgetsLifecycleMode` în `LinkedToMainApp`, relansarea DayOne a detectat diferența și a repornit host-ul în `LinkedToMainApp` cu `--parent-pid`.
  - `LinkedToMainApp` exit: după `exit` pe `DailyWinUI_ProtocolPipe`, **ambele** procese (`PID 3320` și `PID 2752`) s-au închis curat, iar `DesktopWidgetsEnabled` a rămas `true`.
- **Stare finală VM**: restaurat `DesktopWidgetsLifecycleMode = "Independent"` cu DayOne și host-ul pornite sănătos.
