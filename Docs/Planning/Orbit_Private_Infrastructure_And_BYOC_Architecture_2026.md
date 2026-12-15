# Orbit — Arhitectură Infrastructură Privată, Local-First & BYOC (Bring Your Own Cloud)

> **Versiune:** 1.0 (Living Strategy & Architecture Blueprint)  
> **Data:** Decembrie 2026  
> **Brand Ecosistem:** **Orbit** *(DayOne / Daily)*  
> **Aliniere Strategică:** Document pereche cu [`Orbit_Market_Study_And_Competitive_Landscape_2026.md`](file:///Users/mihai/Source/Daily/Docs/Planning/Orbit_Market_Study_And_Competitive_Landscape_2026.md) și cu inițiativa paralelă **Local AI** (NPU / On-Device / BYOK)

---

## Rezumat Executiv & Direcție Agreată

Obiectivul acestei analize este să definim cum poate funcționa întregul ecosistem **Orbit** în store-urile publice (App Store, Google Play, Microsoft Store) **fără a obliga utilizatorul să își creeze un cont în infrastructura noastră centrală Supabase**, păstrând identitățile/integrările externe (Google, Microsoft, Apple, Yahoo), sincronizarea cross-platform și experiența nativă pe toate cele 7+ sisteme de operare.

Direcția strategică agreată se bazează pe o arhitectură **Storage Modes** implementată în două valuri, guvernată de o invariantă absolută:

- **Valul 1 — Lansare Rapidă & Suveranitate Tehnică (`Mode 0` + `Mode 1` + `Mode 2`)**:
  - **`Mode 0` (`Local-Only`)**: 100% offline pe un singur dispozitiv, cost cloud `\$0`, zero cont obligatoriu, cu backup/portabilitate prin export criptat `.orbitvault`.
  - **`Mode 1` (`Orbit Cloud`)**: Infrastructura actuală Supabase, **păstrată 100% intactă** ca opțiune implicită „zero-config” pentru clienții existenți și utilizatorii care vor Realtime și confort maxim.
  - **`Mode 2` (`BYO-Supabase / Self-Hosted`)**: Utilizatorii tehnici și comunitățile *privacy/self-hosted* își conectează propriul proiect Supabase (cloud propriu sau instanță Docker/HomeLab self-hosted) prin URL + Cheie sau QR Code.
- **Valul 2 — Extensie Privacy Mainstream (`Mode 3` — BYOC Personal Cloud)**:
  - Sincronizare **E2EE (*End-to-End Encrypted*) Append-Only Delta** peste stocarea personală a utilizatorului: **Google Drive (`appDataFolder`)**, **OneDrive (`AppRoot`)**, **WebDAV / S3 / R2**.
- **Invarianta Absolută (Zero-Regression Contract)**:
  - Nicio modificare introdusă pentru modurile private (`Mode 0`, `Mode 2`, `Mode 3`) **nu are voie să degradeze versiunea actuală (`Mode 1 — Orbit Cloud`)** la niciun capitol: egress (`1.5–3.0 MB/zi`), latență UI (`0–1 ms` local-first), fluiditate `60/120 Hz` (inclusiv pe Wear OS / watchOS), notificări locale, widget-uri out-of-process, Realtime WebSockets sau consum de baterie.

---

## 1. Reality Check: Costuri Reale vs. Poziționare Privacy & GDPR Art. 9

Pentru a lua decizii sănătoase, trebuie să separăm corect **economia reală de cloud** de **avantajul competitiv și legal**:

### 1.1 Realitatea Financiară a Infrastructurii Supabase
Conform măsurătorilor reale documentate în [`Supabase_Egress_And_Wearable_Retention_Optimization.md`](file:///Users/mihai/Source/Daily/Docs/Features/Supabase_Egress_And_Wearable_Retention_Optimization.md) și analizei unit economics din [`Orbit_Market_Study_And_Competitive_Landscape_2026.md`](file:///Users/mihai/Source/Daily/Docs/Planning/Orbit_Market_Study_And_Competitive_Landscape_2026.md):
- **Consum post-optimizare `Lean Health v2.1`** (1 utilizator activ: Telefon + Ceas): **`1.5 – 3.0 MB/zi`** (`45 – 90 MB/lună`), obținut prin proiecții scalare, `Prefer: return=minimal` și ceasuri *consumer-only*.
- **Capacitate reală Supabase Pro (`\$25/lună`, 250 GB egress inclus)**: susține **`3.000 – 5.000` DAU** fără overage de bandă.
- **Cost real per utilizator plătitor**: **`\$0.03 – \$0.08 / user / lună`** (incluzând cota de DB compute și stocare medie).

**Concluzie financiară onestă:** Pentru utilizatorii *plătitori*, Supabase nu este un centru de cost care să pună în pericol marja. **Economia reală de cost** apare în două locuri specifice:
1. **Utilizatorii Gratuiți (`Orbit Core` Free Tier)**: Dacă 20.000–50.000 de utilizatori folosesc aplicația gratuit în **`Mode 0 (Local-Only)`**, factura de cloud pentru ei este **exact `\$0`**.
2. **Stocarea binară grea (`prism-clips`, `tagdos-attachments`)**: Capturile de imagini (până la 1600px) și atașamentele sunt singurele active care pot crește exponențial costurile de storage și egress pe termen lung; în **`Mode 2` / `Mode 3`**, aceste fișiere stau în cloud-ul utilizatorului.

### 1.2 Unde Câștigă Cu Adevărat Infrastructura Privată (Poziționare + Legal)
1. **Diferențiator Comercial Rar („Zero-Knowledge Life & Biometric OS”)**:
   - **Orbit** atinge cele mai sensibile 4 domenii ale unui om: **biometrie și sănătate**, **finanțe (`SmartLedger`)**, **note și gânduri private (`TagDoS` + `Loreen Veil`)** și **consum media/web (`Prism` / `News`)**.
   - Posibilitatea de a garanta *„Datele tale nu părăsesc dispozitivul sau stau criptate în propriul tău cloud/server”* diferențiază radical produsul față de Oura, Whoop, Gyroscope, Notion și chiar Day One.
2. **Protecție Legală pe GDPR Art. 9 (Date Biometrice)**:
   - Datele de puls, somn, temperatură și recuperare intră sub **GDPR Art. 9** (categorii speciale de date).
   - Pentru utilizatorii care rulează **`Mode 0` (Local-Only)**, **`Mode 2` (BYO-Supabase)** sau **`Mode 3` (BYOC Drive/OneDrive E2EE)**, **dezvoltatorul NU stochează și NU procesează date biometrice pe serverele sale**. Riscul de breșă centralizată și suprafața de conformitate scad dramatic.
3. **Conformitate App Store Guideline 5.1.1**:
   - Apple cere ca aplicațiile care nu depind intrinsec de un cont social/server să permită utilizarea de bază fără înregistrare obligatorie. `Mode 0 (Local-Only)` rezolvă nativ această cerință.

---

## 2. Auditul Codului Actual (Starea de Fapt pe Toate cele 7+ Platforme)

### 2.1 Active Existente Care Ne Accelerează Enorm
O verificare directă a codului sursă arată că fundația *Local-First* este deja construită în mare parte:

1. **UI-ul este deja decuplat de rețea (`0–1 ms` Local-First)**:
   - **Windows 11 (`WinUI 3`) & `Services/`**: Baza locală SQLite `Daily.db3` cu tracking `SyncedAt` și `SyncService.cs`.
   - **Android (`:core-database`)**: Room SQLite ([`DailyDatabase.kt`](file:///Users/mihai/Source/Daily/Android/core-database/src/main/java/com/intellidream/daily/database/DailyDatabase.kt)) cu DAO-uri și entități locale dedicate.
   - **Apple (`DailyCore`)**: Persistență locală per modul (`GroupDefaults` + fișiere locale JSON), cu widget-urile `WidgetKit` și `watchOS` citind exclusiv din containerul local App Group.
2. **OAuth2 PKCE direct cu Google, Microsoft și Yahoo există DEJA fără Supabase Auth**:
   - [`TagdosExternalTasksService.swift`](file:///Users/mihai/Source/Daily/DailyCore/Sources/DailyCore/Services/TagdosExternalTasksService.swift) (iOS/macOS), [`TagdosExternalTasksService.kt`](file:///Users/mihai/Source/Daily/Android/core-network/src/main/java/com/intellidream/daily/network/TagdosExternalTasksService.kt) (Android) și [`CalendarService.cs`](file:///Users/mihai/Source/Daily/WinUI/Daily.WinUI/Services/CalendarService.cs) (Windows) autentifică deja direct către `accounts.google.com`, `login.microsoftonline.com` și `api.login.yahoo.com`.
   - **Implicație majoră**: Păstrarea integrărilor de identitate și productivitate (Google Calendar/Tasks/YouTube, Microsoft Outlook/ToDo, Sign in with Apple) **NU depinde tehnic de Supabase Auth (GoTrue)**. Supabase Auth este necesar astăzi doar pentru emiterea JWT-ului folosit de RLS-ul PostgreSQL.
3. **Motoarele de calcul biometric sunt deja portate 1:1 on-device**:
   - [`ReadinessEngine.swift`](file:///Users/mihai/Source/Daily/DailyCore/Sources/DailyCore/Services/ReadinessEngine.swift), [`ReadinessEngine.kt`](file:///Users/mihai/Source/Daily/Android/core-health/src/main/java/com/intellidream/daily/health/ReadinessEngine.kt) și [`ReadinessEngine.cs`](file:///Users/mihai/Source/Daily/Services/Health/ReadinessEngine.cs) au paritate matematică 1:1 cu [`engine.ts`](file:///Users/mihai/Source/Daily/supabase/functions/health-engine/engine.ts) din `health-engine` (inclusiv [`ENGINE_SPEC_v1.md`](file:///Users/mihai/Source/Daily/HealthSpec/ENGINE_SPEC_v1.md)), la fel și `StressAnalysisEngine` ([Swift](file:///Users/mihai/Source/Daily/DailyCore/Sources/DailyCore/Services/StressAnalysisEngine.swift), [Kotlin](file:///Users/mihai/Source/Daily/Android/core-health/src/main/java/com/intellidream/daily/health/StressAnalysisEngine.kt)).
4. **Guest Mode există deja ca embrion**:
   - Prezent în [`AuthService.swift`](file:///Users/mihai/Source/Daily/DailyCore/Sources/DailyCore/Services/AuthService.swift) și [`AuthRepository.kt`](file:///Users/mihai/Source/Daily/Android/core-network/src/main/java/com/intellidream/daily/network/AuthRepository.kt), putând evolua curat către `Mode 0 (Local-Only)`.

### 2.2 Harta Exactă de Cuplaj cu Supabase (Punctele de Izolat Fără Regresie)

#### A. Cele 7 Puncte cu URL/Cheie Hardcodată
Astăzi, configurația Supabase este definită static în cod în următoarele locații verificate:
1. **Apple (`iOS` & `macOS`)**: [`SupabaseService.swift`](file:///Users/mihai/Source/Daily/DailyCore/Sources/DailyCore/Services/SupabaseService.swift) (`supabaseUrl`, `supabaseAnonKey`).
2. **Android (`Phone` & `Foldables`)**: [`SupabaseClientManager.kt`](file:///Users/mihai/Source/Daily/Android/core-network/src/main/java/com/intellidream/daily/network/SupabaseClientManager.kt) (`SUPABASE_URL`, `SUPABASE_ANON_KEY`).
3. **Windows 11 (`WinUI 3`) & Shared `Services/`**: [`Secrets.cs`](file:///Users/mihai/Source/Daily/Configuration/Secrets.cs) (`SupabaseUrl`, cheile aferente).
4. **watchOS (`DailyWatch`)**: [`WatchSessionManager.swift`](file:///Users/mihai/Source/Daily/WatchOS/DailyWatch/DailyWatch%20Watch%20App/WatchSessionManager.swift) (`supabaseUrl`).
5. **Wear OS**: [`WatchSessionManager.kt`](file:///Users/mihai/Source/Daily/WearOS/app/src/main/java/com/intellidream/daily/wearos/data/WatchSessionManager.kt) și [`WatchPulseRepository.kt`](file:///Users/mihai/Source/Daily/WearOS/app/src/main/java/com/intellidream/daily/wearos/data/WatchPulseRepository.kt) (`SUPABASE_URL`).
6. **Zepp OS**: [`ZeppOS/app-side/index.js`](file:///Users/mihai/Source/Daily/ZeppOS/app-side/index.js) (`SUPABASE_URL`).
7. **Consola SRE Admin & HarmonyOS**: Referințe implicite în [`SupabaseAdminService.swift`](file:///Users/mihai/Source/Daily/DailyCore/Sources/DailyCore/Services/SupabaseAdminService.swift) / [`SupabaseAdminRepository.kt`](file:///Users/mihai/Source/Daily/Android/core-network/src/main/java/com/intellidream/daily/network/SupabaseAdminRepository.kt) și clientul `HarmonyOS` (de aliniat la Valul 3).

#### B. Servicii și Logică Server-Side de Tratat Explicit
- **~30+ servicii** pe Swift, Kotlin și C# apelează direct PostgREST, Realtime sau Storage (`TagdosStore`, `PrismStore`, `HabitsService`, `HealthDataService`, `SmartLedgerStore`, `CosmosSyncService`, `TagdosAttachmentManager`, `PrismAttachmentManager`, `SyncService.cs`, `HealthHubService.cs`, etc.).
- **Asimetria de stocare locală pe Apple**: Android (`Room`) și Windows (`Daily.db3`) au baze SQLite structurate cu coloane `SyncedAt`; pe Apple (`DailyCore`), fiecare store își persistă separat cache-ul în `GroupDefaults` sau fișiere JSON — aspect critic pentru Valul 2 (`BYOC Delta Sync`), mai puțin blocant pentru Valul 1 (`Mode 0` + `Mode 2`).
- **Logică PostgreSQL & Deno Edge Functions**:
  - Trigger-e Lean Health v2.1 (`trg_fn_guard_health_sleep_sessions`, `trg_fn_guard_health_daily_vitals`, merge recency/priority și guard monotonic de somn);
  - Edge Function `health-engine` (134 KB în [`engine.ts`](file:///Users/mihai/Source/Daily/supabase/functions/health-engine/engine.ts)) care arbitrează surse multiple (Oura + Apple Watch + Pixel Watch) și scrie `health_daily_summary`;
  - RPC-uri de pairing ceasuri (`generate_watch_token()`, `claim_orbit_pin()`);
  - Canale `Supabase Realtime` pentru actualizare sub-secundă între dispozitive;
  - Storage buckets private (`prism-clips`, `tagdos-attachments`) și tabele de cache partajat (`media_outlet_profiles`, `news_perspective_cache`).

---

## 3. Matricea Comparativă a Opțiunilor & Compromisuri Asumate

### 3.1 Comparația Completă a Arhitecturilor Posibile

| Arhitectură / Mod | Cost Server (`Developer`) | Efort Implementare | UX User Normal | Cross-OS (`iOS ↔ Win11 ↔ Android ↔ Mac`) | Wearables (`watchOS` / `Wear` / `Zepp`) | Nivel Privacy |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| **`Mode 0`: Local-Only (Device-Only)** | **\$0** | **Mic** (Val 1A) | Excelent (0 login, pornire instantanee) | Nu (doar backup/import manual `.orbitvault`) | Apple ↔ watchOS & Android ↔ WearOS (local) | **100% Absolut** |
| **`Mode 1`: Orbit Cloud (Supabase-ul nostru)** | **~\$0.03–0.08/user/lună** | **Deja în producție** | **Optim** (1-click Google/Apple, 0 setup) | **Da, 100% + Realtime sub-secundă** | **Da, 100% (inclusiv Zepp/Harmony)** | Standard TLS + RLS (E2EE opțional ulterior) |
| **`Mode 2`: BYO-Supabase / Self-Hosted** | **\$0** | **Mic–Mediu** (Val 1B) | Tehnic (QR setup + repo 1-click) | **Da, 100% + Realtime** | **Da, 100% (QR propagă URL/Key)** | **100% Suveran** |
| **`Mode 3`: BYOC File Cloud** *(Google Drive / OneDrive / WebDAV / S3)* | **\$0** | **Mare** (Val 2) | **Bun** (1-click „Connect Drive / OneDrive”) | **Da** (poll 15–60s + event-driven) | watchOS & WearOS via telefon; fără Zepp/Harmony cloud | **100% Zero-Knowledge (E2EE)** |
| **Apple CloudKit Private DB** *(neales ca principal)* | **\$0** | Mediu (doar Apple) | Excelent (invizibil pe Apple) | **NU** (blochează Windows & Android) | Doar watchOS | Foarte bun (Apple only) |

> **Notă asupra Apple CloudKit**: Deoarece unul dintre avantajele competitive centrale ale Orbit este puntea nativă între **iPhone + Windows 11** și **Android/Foldables + macOS**, CloudKit nu poate fi coloana vertebrală a ecosistemului. Poate fi adăugat doar ulterior ca adapter opțional dedicat utilizatorilor „100% Apple”.

### 3.2 Tratamentul Celor 3 Categorii Distincte de Date

Eliminarea sau înlocuirea Supabase trebuie să țină cont că **Orbit** operează cu 3 tipuri diferite de date:

1. **Date Personale ale Utilizatorului** *(Health, Habits, TagDoS, SmartLedger, Prism Vault, RSS list, Cosmos bookmarks, token-uri OAuth Calendar/ToDo)*:
   - Rulează integral în modul ales de utilizator (`Mode 0`, `Mode 1`, `Mode 2` sau `Mode 3`).
2. **Date Globale / Publice & Proxy-uri Stateless** *(`media_outlet_profiles` — 209 surse, `news_perspective_cache` 72h, Meteo și Piață Financiară)*:
   - Catalogul `media_outlet_profiles` este deja inclus local și poate primi actualizări dintr-un fișier JSON static versionat (cost `\$0`, ex. CDN/GitHub Releases/Cloudflare R2).
   - Pentru Meteo și Finanțe comerciale (conform riscului de licențiere identificat în studiul de piață), un **micro-proxy stateless read-only** (ex. Cloudflare Workers / Edge proxy fără cont și fără date personale) protejează cheile comerciale fără a încălca principiul Zero-Knowledge pe datele personale.
3. **Inteligență Artificială (`SmartBriefing`, `Prism Co-Pilot`, `Orbit Lens`)**:
   - Se aliniază direct cu inițiativa **Local AI**: **On-Device AI** (`Apple FoundationModels`, `Phi-Silica NPU`, `LLamaSharp`) + **BYOK** (cheia proprie Gemini/OpenAI a utilizatorului) + **fallback determinist offline `<10 ms`** = **\$0 cost server și 100% privat**.

### 3.3 Compromisuri Asumate Explicit în `Mode 3` (BYOC Drive / OneDrive / WebDAV)

1. **Fără WebSockets Sub-Secundă**: Google Drive și OneDrive nu oferă push WebSocket către aplicații mobile/desktop fără un server intermediar de webhook-uri. Sincronizarea va fi **event-driven la salvare locală** + **pull la deschidere/foreground** + **polling discret (15–60s în foreground)** prin API-uri eficiente de delta (`changes.list` în Drive / `/delta` în OneDrive).
2. **Wearables prin Releu Telefon**:
   - `watchOS` și `Wear OS` **nu** vor face OAuth Drive/OneDrive și nici decriptare delta pe ceas (protecție baterie, RAM și fluiditate 60/120Hz). Telefonul-pereche sincronizează cloud-ul personal și comunică cu ceasul prin `WatchConnectivity` / `Wearable Data Layer API`.
   - `Zepp OS` și `HarmonyOS` rămân suportate nativ în cloud pe **`Mode 1 (Orbit Cloud)`** și **`Mode 2 (BYO-Supabase)`**.
3. **Anti-Pattern Interzis (Corupere SQLite)**:
   - **Este strict interzisă sincronizarea binară directă a fișierului `Daily.db3`** (sau `-wal`/`-shm`) prin Google Drive / OneDrive / Dropbox. Editările concurente offline pe două dispozitive duc inevitabil la coruperea paginilor B-Tree sau la apariția fișierelor `Conflicted Copy` cu pierdere de date.
   - `Mode 3` folosește exclusiv **E2EE Append-Only Delta Sync** (fișiere mici write-once per dispozitiv + snapshot-uri compactate periodic).

---

## 4. Arhitectura Țintă „Storage Modes” & Contractul Zero-Regresie

Principiul arhitectural este **Open/Closed**: nu rescriem logica funcțională Supabase care livrează deja performanța actuală; o încapsulăm într-un profil de backend selectabil la pornire.

```mermaid
flowchart TB
    UI["100% Native UI (SwiftUI / Jetpack Compose / WinUI 3)<br/>Randare strictă 0–1 ms din Store Local + Widgets + Glance"]
    LOCAL["Store Local & SQLite (Daily.db3 / Room / DailyCore Cache)<br/>Notificări locale • WidgetKit • Glance • WidgetsHost IPC"]
    COORD["StorageBackendCoordinator<br/>(Rezolvat la Startup / Switch Profil — Zero Overhead pe Hot Path)"]

    M0["Mode 0: Local-Only<br/>• $0 cloud • 0 cont<br/>• Direct OAuth Calendar<br/>• Backup .orbitvault"]
    M1["Mode 1: Orbit Cloud (Default)<br/>• Supabase-ul actual NEATINS<br/>• Realtime + health-engine<br/>• Toate 7+ OS-urile"]
    M2["Mode 2: BYO-Supabase<br/>• URL + Key / QR Setup<br/>• Aceleași RPC/RLS/Realtime<br/>• Self-Hosted / Docker"]
    M3["Mode 3: BYOC Personal Cloud (Val 2)<br/>• Google Drive appDataFolder / OneDrive<br/>• WebDAV / S3 • E2EE Delta Sync<br/>• Watch via Phone Relay"]

    UI <--> LOCAL
    LOCAL <--> COORD
    COORD --> M0
    COORD --> M1
    COORD --> M2
    COORD --> M3
```

### Contractul Zero-Regresie (8 Invariante Nenegociabile)

Orice PR / implementare pentru `Mode 0`, `Mode 2` sau `Mode 3` trebuie să treacă obligatoriu aceste 8 invariante pentru a nu afecta cu nimic utilizatorii pe **`Mode 1 (Orbit Cloud)`**:

1. **Zero Overhead pe Hot Path**: În `Mode 1`, clientul folosește exact aceleași instanțe Supabase, aceleași proiecții scalare, `Prefer: return=minimal` și același pool HTTP. `BackendProfile` se rezolvă o singură dată la startup/schimbare de profil — zero citiri extra de disc, zero alocări per frame sau per interogare.
2. **Zero Impact pe Egress & Realtime**: Niciun apel HTTP suplimentar, niciun canal Realtime adițional, nicio relaxare a coalescing-ului `health-engine` sau a TTL-ului de 15 minute pe smartwatch-uri.
3. **Zero Impact pe Fluiditatea `60/120 Hz` & Wearables**: Operațiile de criptare, serializare sau delta merge rulează exclusiv pe background dispatchers/actors. Pe `Wear OS` rămân stricte regulile de memoizare (`remember(...)`, `@Immutable`) în `ScalingLazyColumn` și livrare exclusiv `Release` cu R8.
4. **Zero Impact pe Notificări & Widget-uri**: [`TagdosNotificationScheduler.cs`](file:///Users/mihai/Source/Daily/WinUI/Daily.WinUI/Services/TagdosNotificationScheduler.cs), [`TagdosNotificationManager.swift`](file:///Users/mihai/Source/Daily/DailyCore/Sources/DailyCore/Services/TagdosNotificationManager.swift), `WidgetKit`, `Glance` și `Daily.WidgetsHost.exe` (Named Pipe IPC) citesc exclusiv din store-ul/SQLite-ul local. Stratul de sync doar alimentează acel store local.
5. **Izolarea Strictă a Profilurilor de Date (Anti-Contaminare)**: Trecerea între moduri (de ex. `Local-Only` $\rightarrow$ `Orbit Cloud` sau `BYO-Supabase` $\rightarrow$ `Orbit Cloud`) utilizează directoare/baze izolate per profil sau un flux explicit de migrare/merge ales de utilizator — niciodată amestec silentios de date din două backend-uri diferite.
6. **Backward Compatibility Transparentă**: La upgrade, orice instalare existentă rămâne implicit pe `Mode 1 (Orbit Cloud)` cu sesiunea și token-urile intacte, fără re-autentificare forțată.
7. **Integrări OAuth Externe Independente**: Google Calendar / Tasks / YouTube, Microsoft Outlook / ToDo și Yahoo CalDAV funcționează identic în toate modurile. Singura diferență este locul unde se stochează token-ul criptat (store local în `Mode 0`, backend/vault în `Mode 1/2/3`).
8. **Gate Comparativ Pre-Merge (Regression Check)**: Înainte de lansarea oricărui milestone din Valul 1 sau Valul 2, se verifică pe `Mode 1`:
   - Egress zilnic per user activ $\le 3\text{ MB/zi}$;
   - Timp de pornire rece (`Cold Start`) neschimbat;
   - Declanșare notificări locale, refresh widget-uri și pairing OTP ceasuri 100% funcționale.

---

## 5. Planul Tehnic Fazat (Valul 1 vs. Valul 2)

### Valul 1 — Faza 1A: `BackendProfile` & `Mode 0` (`Local-Only`)
*Obiectiv: Cost `\$0` pe Free Tier, pornire fără cont obligatoriu, suport complet single-device.*

1. **Modelul `BackendProfile` & `StorageMode`**:
   - Definire enum `StorageMode` (`localOnly`, `orbitCloud`, `customSupabase`, `personalCloud` [rezervat Val 2]) și `BackendProfile` (ID, mod, endpoint URL, cheie anonimă, etichetă).
   - Stocare sigură locală: `GroupDefaults` (macOS/iOS, fără SecurityAgent prompts), `EncryptedSharedPreferences` / DataStore (Android), `LocalSettings` + DPAPI (Windows 11).
2. **Short-Circuit Curat în Serviciile de Sync**:
   - La intrarea în `SyncService`, `Realtime` și upload-urile de telemetrie: dacă `activeMode == .localOnly`, se oprește imediat fluxul de rețea (`early return`), păstrând restul codului `Mode 1` neatins.
3. **Health & Calendar în `Mode 0`**:
   - **Health**: Telefonul agregă HealthKit / Health Connect și rulează local [`ReadinessEngine`](file:///Users/mihai/Source/Daily/DailyCore/Sources/DailyCore/Services/ReadinessEngine.swift) + [`StressAnalysisEngine`](file:///Users/mihai/Source/Daily/DailyCore/Sources/DailyCore/Services/StressAnalysisEngine.swift) fără apel către Edge Function `health-engine`.
   - **Calendar / ToDo**: Token-urile OAuth2 PKCE (Google, Microsoft, Yahoo) se persistă criptat local în loc de tabela `calendar_accounts`.
4. **Portabilitate & Backup (`.orbitvault`)**:
   - Export/Import manual al unui pachet complet `.orbitvault` criptat **AES-256-GCM** cu parolă/Recovery Key + Export JSON/CSV (acoperă simultan backup-ul offline și obligația legală GDPR de portabilitate a datelor).

### Valul 1 — Faza 1B: `Mode 2` (`BYO-Supabase / Self-Hosted`)
*Obiectiv: Suveranitate completă a datelor pentru power-users, HomeLab și entități privacy-strict, păstrând 100% din capabilitățile ecosistemului (Realtime, toate ceasurile).*

1. **Parametrizarea Celor 7 Puncte Hardcodate**:
   - Înlocuirea constantelor `SUPABASE_URL` / `SUPABASE_ANON_KEY` din `SupabaseService.swift`, `SupabaseClientManager.kt`, `Secrets.cs`, `WatchSessionManager.swift`, `WatchSessionManager.kt`, `WatchPulseRepository.kt` și `ZeppOS/app-side/index.js` cu citire din `BackendProfile.active` (cu fallback implicit exact pe proiectul actual pentru `Mode 1`).
2. **Onboarding & QR Pairing Cross-Device**:
   - Ecran dedicat în Settings: *„Use Custom Supabase / Self-Hosted Server”* (URL + Anon Key + buton **„Test Connection & Schema”** care verifică tabelele, RLS și disponibilitatea `health-engine`).
   - **QR Code / Deep Link Configuration**: Configurare o singură dată pe desktop/telefon $\rightarrow$ scanare QR pe celelalte dispozitive și propagare automată către `watchOS`, `Wear OS` și `Zepp OS`.
3. **Kit Oficial `orbit-selfhost` (Open-Source Tooling / Repo Separat)**:
   - Pachet curat derivat din `supabase/migrations/` și `supabase/functions/health-engine/` cu:
     - Script 1-click CLI (`supabase link && supabase db push && supabase functions deploy health-engine`);
     - `docker-compose.yml` documentat pentru Supabase Self-Hosted pe VPS / NAS / HomeLab;
     - Ghid pas cu pas pentru configurarea OAuth Google / Apple / Microsoft în proiectul propriu;
     - **Avertisment explicit în UI și docs**: proiectele gratuite pe `supabase.com` intră automat în pauză după 7 zile de inactivitate (recomandat self-hosting Docker sau plan Supabase activ).

### Valul 2 — Faza 2A: Specificația Canonică `OrbitSyncSpec v1` & Alinierea Apple
*Obiectiv: Pregătirea terenului pentru sincronizarea file-based fără conflicte și fără corupere SQLite.*

1. **Contract Canonic Cross-Platform (`Docs/SyncSpec/SYNC_SPEC_v1.md`)**:
   - După modelul de succes al [`HealthSpec/ENGINE_SPEC_v1.md`](file:///Users/mihai/Source/Daily/HealthSpec/ENGINE_SPEC_v1.md), definim schema canonică a entităților sincronizabile, regulile deterministe de merge (*Last-Write-Wins* pe `updated_at` / HLC + reguli monotonice pe `health_sleep_sessions` / `health_daily_vitals`) și fixture-uri de test JSON identice rulate în Swift, Kotlin și C#.
2. **Structura Vault-ului Criptat E2EE (`AES-256-GCM` + `Argon2id` / `PBKDF2`)**:
   ```text
   /OrbitVault/
    ├── vault.meta.json                  # Versiune schemă, salt KDF, key-check hash
    ├── snapshots/
    │    ├── habits_2026-12.enc          # Snapshot compactat periodic
    │    ├── health_2026-12.enc
    │    └── tagdos_latest.enc
    ├── deltas/
    │    ├── dev_iphone_1733660100.enc   # Write-once per device — ZERO suprascrieri!
    │    ├── dev_win11_1733660420.enc
    │    └── dev_pixel_1733660900.enc
    └── blobs/
         └── sha256_<hash>.enc           # Imagini Prism Clips & atașamente TagDoS deduplicate
   ```
3. **Alinierea Persistenței Locale pe Apple (`DailyCore`)**:
   - Adăugarea unui jurnal local unificat de modificări (*change-log / SQLite GRDB*) pe `DailyCore` astfel încât iOS și macOS să emită și să consume delta-uri la fel de determinist ca `Room` (Android) și `Daily.db3` (Windows).

### Valul 2 — Faza 2B: `Mode 3` (`BYOC Personal Cloud`)
*Obiectiv: Sincronizare Zero-Knowledge 1-click pentru utilizatorii mainstream peste propriul lor Google Drive / OneDrive / WebDAV / S3.*

1. **Interfață Minimală `CloudBlobTransport`**:
   - Doar 4 operații primitive (`listChanges`, `download`, `upload`, `delete`), permițând implementarea rapidă și uniformă pe Swift 6, Kotlin și C#.
2. **Adapterii Prioritari**:
   - **Google Drive (`drive.appdata`)**: Folder privat ascuns al aplicației. *Avantaj critic*: `drive.appdata` este un scope *non-restricted* — evită auditul anual plătit Google CASA Tier 2 și folosește fluxul OAuth2 PKCE deja stăpânit în proiect.
   - **Microsoft OneDrive (`Files.ReadWrite.AppFolder`)**: Compatibil nativ cu fluxul existent `login.microsoftonline.com` și ideal pentru utilizatorii de Windows 11.
   - **WebDAV & S3 / Cloudflare R2**: Pentru Nextcloud, Synology NAS și stocări S3-compatible cu cost aproape zero.
3. **Arbitraj Multi-Device Health On-Device & Compaction**:
   - Portarea regulilor de merge multi-device din [`engine.ts`](file:///Users/mihai/Source/Daily/supabase/functions/health-engine/engine.ts) în librăriile client pentru ca telefonul și desktop-ul să arbitreze identic sursele multiple (Oura + Watch + Health Connect) fără server Deno.
   - Compaction periodic în background al fișierelor din `deltas/` în `snapshots/` + garbage collection pentru `blobs/` neînsușite.

---

## 6. Arhitectura Comercială: 2 Nivele Premium (Fără Canibalizare)

Această structură extinde și refinează modelul propus în [`Orbit_Market_Study_And_Competitive_Landscape_2026.md`](file:///Users/mihai/Source/Daily/Docs/Planning/Orbit_Market_Study_And_Competitive_Landscape_2026.md#L100-L150), transformând infrastructura privată într-un **avantaj de monetizare cu marjă brută maximă** (nu într-o breșă de canibalizare):

> **Principiul de bază:** Utilizatorul nu plătește pentru „70 MB într-o bază de date”. Utilizatorul plătește pentru **ecosistemul nativ pe 7 OS-uri, motoarele biometrice clinice (`Readiness`, `Sleep`, `Monkey`), `Glance`, `Prism`, `Orbit Lens` și suveranitatea asupra datelor**.

### 6.1 Matricea celor 3 Tier-uri (1 Gratuit + 2 Nivele Premium)

| Tier | Preț Orientativ (USD) | Cost Cloud pentru Noi | Infrastructură & Sync Inclusă | Funcționalități & AI Incluse |
| :--- | :--- | :--- | :--- | :--- |
| **`Orbit Core`** *(Gratuit)* | **\$0** | **\$0.00** | **`Mode 0` (`Local-Only`, 1 dispozitiv)** + Export/Backup manual `.orbitvault` | Module de bază single-device (Habits, TagDoS limitat, Health snapshot azi, RSS de bază, Weather, Cosmos de bază, AI determinist offline `<10 ms`). |
| **`Orbit Private Pro`** *(Nivel Premium 1 — 99% Marjă)* | **\$34.99 – \$39.99 / an** *(sau Founding Pass limitat pe Web)* | **\$0.00** | **Cross-Device Private Sync**: `Mode 2` (**BYO-Supabase / Self-Hosted** în Val 1) + `Mode 3` (**BYOC Google Drive / OneDrive / WebDAV / S3 E2EE** în Val 2) | **Toate cele 7 platforme & modulele Pro**: Clinical Readiness complet (90 zile), Sleep Studio, Monkey Stress, Glance, Prism (+ Vault în cloud-ul propriu), Orbit Lens & Spectrum, TagDoS complet + Loreen Veil, SmartLedger, Calendar multi-provider, **On-Device AI nelimitat + BYOK AI**. |
| **`Orbit Cloud Pro`** *(Nivel Premium 2 — Zero-Config & Managed AI)* | **\$54.99 – \$59.99 / an** *(sau variantă `Pro+ AI` la \$79.99–\$89.99/an)* | **~\$0.06 cloud + ~\$0.40 AI / user / lună** | **`Mode 1` (`Orbit Managed Cloud`)** + acces complet și la `Mode 2`/`Mode 3` | Tot ce include `Orbit Private Pro` + **Sync instant prin WebSockets Realtime**, `health-engine` multi-device în cloud, suport nativ complet **`Zepp OS` & `HarmonyOS`**, stocare cloud administrată în **`Prism Vault`** (`2–10 GB`), `news_perspective_cache` partajat 72h și **cotă lunară de Managed Cloud AI (`Gemini Flash`)**. |

### 6.2 De Ce Funcționează Excelent Modelul cu 2 Nivele Premium
1. **Zero Pierdere pe `Orbit Private Pro`**: Deși prețul anual (`~\$34.99–\$39.99/an`) este mai accesibil decât `Orbit Cloud Pro`, costul de server și Cloud AI este **\$0.00** — marja netă per utilizator după comisionul Apple/Google/Paddle este **~85–94%**, aproape identică în bani reali cu un abonament cloud mai scump!
2. **Sustine un „Founding Believer Pass” Fără Datorie Viitoare**: Un *Lifetime Pass* (ex. `\$149–\$199` vândut pe Web prin Paddle) este periculos financiar dacă include servere și AI pe viață, dar este **100% sustenabil pe `Orbit Private Pro`** (unde utilizatorul aduce propriul storage/BYO-Supabase și propriul AI local/BYOK).
3. **Upsell Natural Spre `Orbit Cloud Pro`**: Utilizatorii care nu vor să configureze nimic, vor sync instant între 5 dispozitive, au ceasuri Zepp/Huawei sau vor Cloud AI gata activat fac upgrade firesc la `Orbit Cloud Pro`.

*(Alternativă simplificată de păstrat în evaluare la revizuirea finală de prețuri: un singur `Orbit Pro` la `\$49.99/an` în care utilizatorul alege liber între Orbit Cloud și Private Sync, plus `Orbit Pro+ AI` la `\$89.99/an` pentru consumatori intensivi de Cloud AI. Decizia finală între „2 nivele: Private vs. Cloud” și „1 nivel unificat + AI+” se va lua odată cu închiderea analizei de monetizare.)*

---

## 7. Alinierea Celor 3 Analize Strategice & Checklist de Decizii Următoare

Toate cele 3 fire strategice aflate în lucru converg spre o singură propunere de produs coerentă:

| Inițiativă Paralelă | Contribuția Cheie în Produsul Final | Legătura Directă cu Infrastructura Privată |
| :--- | :--- | :--- |
| **1. Productivizare, Monetizare & Branding** ([`Orbit_Market_Study_And_Competitive_Landscape_2026.md`](file:///Users/mihai/Source/Daily/Docs/Planning/Orbit_Market_Study_And_Competitive_Landscape_2026.md)) | Poziționare (*Biometric & Daily Cockpit*), audit nume/trademark, onboarding 60s, Wave 1 (`iOS+macOS+Win11+watchOS`) $\rightarrow$ Wave 2 (`Android+WearOS`), RevenueCat + Paddle. | `Mode 0 (Local-Only)` susține Free Tier la `\$0`; `Orbit Private Pro` / `BYO-Supabase` transformă *privacy* și *self-hosting* într-un pilon unic de PR și încredere la lansare. |
| **2. Local AI** *(în curs)* | Cascadă hibridă: `Apple FoundationModels` / `Phi-Silica NPU` / `LLamaSharp` + `BYOK` + fallback determinist `<10 ms`. | Fără Local AI + BYOK, un ecosistem privat (`Mode 0 / 2 / 3`) ar trimite oricum datele personale către API-uri cloud de AI. Local AI închide cercul **100% Privacy**. |
| **3. Infrastructură Privată & BYOC** *(acest document)* | Decuplarea `BackendProfile` (`Mode 0` + `Mode 1` + `Mode 2` în Val 1; `Mode 3` E2EE Delta Sync în Val 2) sub **Contract Zero-Regresie**. | Garantează că aplicațiile din store nu depind obligatoriu de serverele noastre, reduc riscul GDPR Art. 9 și păstrează neatinsă performanța `Mode 1`. |

### Decizii Punctuale Rămase Înainte de Startul Implementării (Faza 1A)
1. **Alegerea structurii finale de prețuri**: Confirmare între *Private Pro vs. Cloud Pro* (2 nivele) și *Orbit Pro unificat + Pro+ AI*.
2. **Politica de tranziție între moduri (UX)**: Când un utilizator trece din `Mode 0 (Local-Only)` în `Mode 1 (Orbit Cloud)` sau `Mode 2 (BYO-Supabase)`, oferim un **Wizard explicit „Upload local data to cloud / Start fresh”** (pentru a preveni suprascrierile accidentale).
3. **Licențierea și repo-ul `orbit-selfhost`**: Publicare MIT/Apache-2.0 pentru scripturile de deploy SQL + `health-engine` + Docker Compose (crește masiv încrederea fără a expune codul sursă al aplicațiilor native).
4. **Prioritizarea Proxy-urilor Stateless (Weather & Finance)**: Decuplarea apelurilor Yahoo/Finnhub/OpenWeatherMap de client și de Supabase-ul principal într-un micro-proxy comercial ușor, funcțional identic pentru toate modurile (`0`, `1`, `2`, `3`).
