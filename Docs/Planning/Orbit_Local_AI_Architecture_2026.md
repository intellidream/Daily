# Orbit — Local AI Architecture, Fine-Tuning & On-Device Execution Blueprint (2026)

> **Versiune:** 1.0 (Living Architecture RFC, Forensic Audit & Implementation Blueprint)  
> **Data:** Decembrie 2026  
> **Brand Ecosistem:** **Orbit** *(Daily / DayOne)*  
> **Domeniu:** Strat nativ 100% local-first de inteligență artificială (`liborbit_ai`), fine-tuning propriu (`orbit-core.lora`), decodare constrânsă (`GBNF`), memorie semantică locală (`sqlite-vec` + `FTS5`) și integrare hibridă pe `iOS`, `macOS`, `Android` (Phone & Foldables), `Windows 11` (`WinUI 3` ARM64/x64) și Wearables (`watchOS`, `Wear OS`, `Zepp OS`, `HarmonyOS`).  
> **Documente Pereche:**  
> - [`Orbit_Private_Infrastructure_And_BYOC_Architecture_2026.md`](file:///Users/mihai/Source/Daily/Docs/Planning/Orbit_Private_Infrastructure_And_BYOC_Architecture_2026.md) *(Storage Modes 0/1/2/3 & GDPR Art. 9)*  
> - [`Habits_Ecosystem_Expansion_And_Custom_Engine_2026.md`](file:///Users/mihai/Source/Daily/Docs/Planning/Habits_Ecosystem_Expansion_And_Custom_Engine_2026.md) *(Generic Custom Habits: `CHECK`/`BUILD`/`LIMIT`/`TIMER`)*  
> - [`Positron_Agentic_Coding_Studio_Architecture_2026.md`](file:///Users/mihai/Source/Daily/Docs/Planning/Positron_Agentic_Coding_Studio_Architecture_2026.md) *(Separare explicită de scop: `Positron` = modele frontier de coding / daemon extern; `liborbit_ai` = SLM personal 2B–4B pentru Life OS)*  
> - [`Clinical_Readiness_Engine_And_MultiPlatform_Studio_2026.md`](file:///Users/mihai/Source/Daily/Docs/Features/Clinical_Readiness_Engine_And_MultiPlatform_Studio_2026.md) *(Scorul clinic 0–100, 3 piloni / 10 contributori)*  
> - [`Prism_Assisted_Web_Studio_Architecture_2026.md`](file:///Users/mihai/Source/Daily/Docs/Features/Prism_Assisted_Web_Studio_Architecture_2026.md) *(Web Studio, Vault, Co-Pilot)*  
> - [`LCARS_Phase2_WaveB1_Constellation_Briefing_Bridge_2026.md`](file:///Users/mihai/Source/Daily/Docs/Features/LCARS_Phase2_WaveB1_Constellation_Briefing_Bridge_2026.md) *(Captain's Log Briefing & skin dual Liquid Glass / LCARS)*

---

## Rezumat Executiv & Cei 4 Invarianți Arhitecturali Orbit

Acest document definește arhitectura finală, revizuită și aliniată **100% la codul real al ecosistemului Orbit (Decembrie 2026)** pentru introducerea unui strat **local-first, nativ, privat și adaptat fin (`liborbit_ai`)** peste modulele personale ale aplicației (`Smart Briefing`, `Omni-Capture`, `Sleep & Readiness AI Coach`, `Prism Co-Pilot & Vault`, `Orbit Lens`, `Habits/Smokes`).

Spre deosebire de draftul conceptual inițial, această versiune corectează **10 discrepanțe critice** identificate prin audit direct în codebase (`WinUI LLamaSharp` existent, sintaxa reală `SmartLedger` cu scalare ×100, sintaxa reală `TagDoS`, lipsa SQLite pe Apple `DailyCore`, stub-ul `SleepAICoachCard`, limita de 120 MB din `DailyShare`, capcana `<think>` din `Qwen3.5`, avantajul `Apple M3 Max 96 GB`, starea reală `daily_smart_summaries` pe ceasuri și integrarea noutăților Decembrie 2026).

### Cei 4 Invarianți Non-Negociabili

1. **Local-First & Thick-Client Compute (`0–1 ms` UI):** Inferența personală și căutarea semantică rulează exclusiv local pe dispozitiv, cu zero dependență de rețea și zero scurgere de date biometrice (**GDPR Art. 9**) sau financiare către servere terțe.
2. **Paritate Cross-Platform cu Ergonomie Nativă:** Exact cum `ReadinessEngine`, `StressAnalysisEngine`, `SmartLedgerParser`, `TagdosParser`, `StoryClusterEngine` și `CAstronomy` garantează comportament identic în Swift 6, Kotlin și C#, un **nucleu C/C++ unic (`liborbit_ai`)** compilat din același commit `llama.cpp` + `sqlite3` + `sqlite-vec` + `FTS5` asigură paritate exactă pe Apple, Android și Windows 11.
3. **Disciplina Egress, Storage Modes & Baterie (Varianta A — Supabase Free Default + HuggingFace Pinned CDN):** Greutățile modelelor **NU** se includ în binarele din magazinele de aplicații. Modelele mari open-weight (`base_model` `1.5–2.9 GB`, `e5-small` `~115 MB`, opțional `mmproj` `~300–550 MB`) **NU** se urcă niciodată în Supabase Storage (respectând limitele planului actual **Supabase Free**: `50 MB/fișier`, `1 GB` storage total, `5 GB/lună` egress) — ele se descarcă direct de pe **HuggingFace CDN (pinned commit SHA + verificare `SHA-256`)**. Proiectul Supabase default (`akkfouifxztnfwwiclwg`) găzduiește tabelul `public.ai_model_manifests` (`~2 KB`) și un bucket public read-only minuscul `orbit-ai-artifacts` (`< 60 MB` total, `<= 45 MiB/fișier`) exclusiv pentru artefactele compacte proprietare: `orbit-core-v1-2b.lora.gguf` (`~25–30 MB`), `gbnf_bundle.json` (`~20 KB`) și `manifest.v1.json` (`~3 KB`, citibil fără login chiar și în **`Mode 0 Local-Only`** și **`Mode 3 BYOC`**). Pentru scalare viitoare (**Varianta C** / `Cloudflare R2` / `Supabase Pro`), clientul este complet URL-agnostic: mutarea oricărui artefact (de ex. un LoRA `4B > 45 MB` sau trafic public mare) necesită doar un `UPDATE` de URL + `SHA-256` în manifest, zero update de aplicație. Vectorii semantici rămân 100% locali. Ceasurile (`watchOS`, `Wear OS`, `Zepp OS`, `HarmonyOS`), widget-urile OS, `DailyShare` și `Daily.WidgetsHost.exe` rămân **STRICT ZERO-AI**.
4. **Regula de Aur a Orbit AI:**
   > **Engine-urile deterministe calculează adevărul. Modelul local (SLM) face exclusiv traducere semantică, corelare cross-hub și sinteză.**  
   > Modelul local **nu** este folosit niciodată pentru aritmetică financiară (`SmartLedgerParser`), scoruri fiziologice (`ReadinessEngine`, `StressAnalysisEngine`, `SleepClusteringEngine`), corelații statistice brute (`Habits` N≥7), clustering de știri (`StoryClusterEngine`) sau efemeride astronomice (`AstronomyService` / `CAstronomy` / `SGP4Propagator`).

> **Clarificare de Scop (`Orbit Local AI` vs. `Positron`):**  
> [`Positron`](file:///Users/mihai/Source/Daily/Docs/Planning/Positron_Agentic_Coding_Studio_Architecture_2026.md) orchestrează agenți externi de coding cu modele frontier (GitHub Copilot, Claude Code, Codex, Ollama pe workstation) printr-un daemon dedicat. **`liborbit_ai`** este motorul compact embedded (`2B–4B`, `~1.5–2.9 GB`) destinat exclusiv funcțiilor personale Life OS direct pe telefon, tabletă pliabilă și desktop, fără daemon extern.

---

## 1. Auditul Forensic al Codului Real (Decembrie 2026)

Înainte de a scrie o linie de cod, fiecare presupunere din analiza inițială a fost verificată direct pe repository (`/Users/mihai/Source/Daily`). Tabelul de mai jos documentează **cele 10 discrepanțe critice** descoperite și corecția arhitecturală aplicată.

| # | Presupunerea din draftul inițial | Realitatea verificată în codebase | Corecție arhitecturală obligatorie |
| :--- | :--- | :--- | :--- |
| **1** | **WinUI 3** pornește de la zero cu `LLamaSharp`. | [`Daily.WinUI.csproj`](file:///Users/mihai/Source/Daily/WinUI/Daily.WinUI/Daily.WinUI.csproj) **are deja** `LLamaSharp 0.27.0` (`Cpu`, `Cuda12`, `Vulkan`) cu MSIX payload (`AddLLamaBackendsToPayload`), [`AIManager.cs`](file:///Users/mihai/Source/Daily/WinUI/Daily.WinUI/Services/AIManager.cs), [`LLamaUniversalEngine.cs`](file:///Users/mihai/Source/Daily/WinUI/Daily.WinUI/Services/LLamaUniversalEngine.cs), [`PhiSilicaNpuEngine.cs`](file:///Users/mihai/Source/Daily/WinUI/Daily.WinUI/Services/PhiSilicaNpuEngine.cs) (cu token Microsoft LAF activ), [`ModelDownloadManager.cs`](file:///Users/mihai/Source/Daily/WinUI/Daily.WinUI/Services/ModelDownloadManager.cs), [`SmartBriefingPromptBuilder.cs`](file:///Users/mihai/Source/Daily/WinUI/Daily.WinUI/Services/SmartBriefingPromptBuilder.cs) (adaptive token pruning), [`SmartIntelligenceService.cs`](file:///Users/mihai/Source/Daily/WinUI/Daily.WinUI/Services/SmartIntelligenceService.cs) și [`LlmDebugLogger.cs`](file:///Users/mihai/Source/Daily/WinUI/Daily.WinUI/Services/LlmDebugLogger.cs). [`Daily.WidgetsHost.csproj`](file:///Users/mihai/Source/Daily/WinUI/Daily.WidgetsHost/Daily.WidgetsHost.csproj) este deja **100% izolat (zero AI)**. | Modernizăm, nu dublăm! Reparăm datoria tehnică reală din WinUI: modele vechi hardcodate pe HuggingFace (`llama32_1b`, `qwen25_15b`, `gemma3_1b`, `phi35_mini`), lipsă SHA-256 și HTTP `Range` resume, lipsă `GBNF`/LoRA/Prefix KV Cache, `StatelessExecutor` recreat la fiecare apel, și template Llama-3 hardcodat în `SmartIntelligenceService.cs` (care corupe Qwen/Gemma). Păstrăm `PhiSilicaNpuEngine` ca fallback opțional zero-download, dar nu îl lăsăm să eclipseze `liborbit_ai` odată descărcat. |
| **2** | **SmartLedger DSL** este un log de tranzacții (`"Outgoing 280 // Motorină"`, `RON`). | [`SmartLedgerParser.swift`](file:///Users/mihai/Source/Daily/DailyCore/Sources/DailyCore/Services/SmartLedgerParser.swift) și [`SmartLedgerStore.swift`](file:///Users/mihai/Source/Daily/DailyCore/Sources/DailyCore/Services/SmartLedgerStore.swift) arată că SmartLedger este un **document text de tip budget-envelope / balance-sheet** (`**Incoming**`, `**Outgoing**`, `**Balance**`, `**Deposit**`, plus secțiuni custom precum `**Dentist**`), linii `Key = Value (note informative)`, **scalare shorthand ×100 înainte de `**Deposit**`** (`2.8` = `280 Lei`, `151` = `15.100 Lei`), valori nescalate de la `**Deposit**` în jos (`44.000L`, `53.156,47`, `0€`) și moneda **`Lei` / `EUR`** (nu `RON`). | **Critic!** Modelul NU emite text DSL brut și NU face împărțirea la 100. Emite intenții structurate `smart_ledger_adjust` cu `delta_lei` și `target_key_match`, iar codul nativ determinist aplică `/ 100.0` pentru liniile cu `isScaled == true`, validează prin `SmartLedgerParser` și afișează preview 1-tap. |
| **3** | **TagDoS** folosește coduri GTD `$I`, `$A`, `$W`, `$R`, `$S`. | [`TagdosParser.swift`](file:///Users/mihai/Source/Daily/DailyCore/Sources/DailyCore/Services/TagdosParser.swift) și [`TagdoModels.swift`](file:///Users/mihai/Source/Daily/DailyCore/Sources/DailyCore/Models/TagdoModels.swift) definesc **Stream-uri (`TagDoStream`) cu titluri custom**, clustere separate prin ` & `, pastile (`TagDoPill`) separate prin `/`, tokeni semantici pe pastilă (`$`/`€` = `.financial`, `!` = `.urgent`, cifre = `.temporalOrMetric`), `activeMemos`, `attachments`, `tagdos_quick_notes` și integrare externă ([`TagdosExternalTasksService.swift`](file:///Users/mihai/Source/Daily/DailyCore/Sources/DailyCore/Services/TagdosExternalTasksService.swift): Google Tasks, Microsoft To Do, Yahoo!). | Injectăm titlurile reale ale stream-urilor active (~30 tokeni) în context și emitem strict `tagdos_pill` sau `tagdos_quick_note`, procesate apoi prin `TagdosParser.addPill(...)`. |
| **4** | „Toate platformele folosesc deja SQLite” (`sqlite-vec` direct pe DB-urile existente). | **Apple (`DailyCore`) NU folosește SQLite** — `PrismStore`, `TagdosStore`, `SmartLedgerStore` și `HealthDataService` persistă în `UserDefaults` (`GroupDefaults`) + fișiere JSON. **Android** folosește Room `2.7.0-alpha13` ([`DailyDatabase.kt`](file:///Users/mihai/Source/Daily/Android/core-database/src/main/java/com/intellidream/daily/database/DailyDatabase.kt)) peste SQLite-ul sistemului, care blochează `sqlite3_load_extension` pe multe ROM-uri OEM. **Windows** partajează `Daily.db3` între `Daily.WinUI` și `Daily.WidgetsHost.exe` (risc de lock contention). | `liborbit_ai` deține propria bază sidecar **`orbit_semantic_index.sqlite`** cu `sqlite3` + `sqlite-vec` + `FTS5` compilate static în același nucleu C/C++. Zero migrări riscante pe `DailyCore`, zero blocaje Room, zero lock contention cu `WidgetsHost`. |
| **5** | **Sleep AI Coach** lipsește din analiza inițială. | [`SleepAICoachCard.swift`](file:///Users/mihai/Source/Daily/iOS/Daily/Views/Health/SleepAICoachCard.swift) (iOS) și [`SleepAICoachCard.swift`](file:///Users/mihai/Source/Daily/MacOS/Daily/Views/Health/SleepAICoachCard.swift) (macOS) au **deja UI complet de chat** (`SleepAIChatSheet`), dar funcția `generateIntelligentResponse(for:)` este un **stub `if/else` în română** pe cuvinte cheie (`"deep"`, `"antrenament"`, `"rem"`, `"trezir"`). | Este cel mai rapid **quick-win** cu UI gata construit pentru validarea end-to-end a lui `liborbit_ai` în Faza 1! |
| **6** | **Smart Briefing** generează stream bilingv liber + `Calendar` în 6 hub-uri. | [`SmartBriefingModels.swift`](file:///Users/mihai/Source/Daily/DailyCore/Sources/DailyCore/Models/SmartBriefingModels.swift), [`GeminiApiService.swift`](file:///Users/mihai/Source/Daily/DailyCore/Sources/DailyCore/Services/GeminiApiService.swift) și [`GeminiApiService.kt`](file:///Users/mihai/Source/Daily/Android/core-network/src/main/java/com/intellidream/daily/network/GeminiApiService.kt) impun **9 câmpuri JSON exacte** (`greeting`, `weatherText`, `healthText`, `stressText`, `habitsText`, `financeText`, `tagdosText`, `newsText`, `outroText`) + `closingWish`/`closingIcon`, în **engleză** (cu moneda `"Lei"`). `CalendarService.cs` există acum complet doar pe WinUI (`iOS`/`macOS`/`Android` folosesc `EventKit`/`CalendarContract` doar la Cosmos). | Păstrăm contractul exact cu 9 câmpuri (zero breaking changes în UI), adăugăm `wearableDigest` ca câmp nou aditiv, tratăm `Calendar` ca al 7-lea hub opțional (activ pe WinUI și extensibil prin `EventKit` pe Apple), și unificăm formatul WinUI (eliminând `<insights>` XML ad-hoc). |
| **7** | **`DailyShare`** apelează direct Omni-Capture local. | [`ShareViewController.swift`](file:///Users/mihai/Source/Daily/iOS/DailyShare/ShareViewController.swift) rulează într-o extensie iOS limitată dur de Jetsam la **~120 MB RAM**. | **`DailyShare` rămâne STRICT ZERO-AI.** Doar adaugă payload-ul în coada `GroupDefaults` (`daily_prism_pending_shares_v1` / `daily_pending_omnicapture_v1`), iar aplicația principală procesează cu `liborbit_ai` la revenirea în foreground. |
| **8** | **Ceasurile** consumă deja rezumate `~650 B` din `daily_smart_summaries`. | Tabelul [`daily_smart_summaries`](file:///Users/mihai/Source/Daily/Docs/SQL/20260916_DailySmartSummaries.sql) există și este scris de `SmartBriefingService.swift` / `SmartBriefingRepository.kt`, dar stochează doar JSON-ul complet (`narrative` + `metrics`, ~2–3 KB) și **niciun ceas** (`watchOS`, `Wear OS`, `Zepp OS`, `HarmonyOS`) nu îl interoghează astăzi. | Adăugăm coloana aditivă `wearable_digest jsonb` cu constrângere `octet_length <= 700` și index `(user_id, updated_at DESC)`, pentru citire ultra-lean pe ceasuri cu cache local `<1 ms` și TTL minim 15 min. |
| **9** | Fine-tuning estimat pe GPU cloud (~15 USD/versiune) + 3 LoRA separate. | Host-ul tău Mac este un **Apple M3 Max cu 96 GB Unified Memory**. Schimbarea a 3 LoRA diferite în `llama.cpp` invalidează KV cache-ul (inclusiv Prefix KV Cache). | Antrenăm **100% local, cost \$0**, cu **`mlx-lm`** pe M3 Max (8–12 min pentru `2B`, 20–30 min pentru `4B`), pornind cu **1 singur LoRA multi-task (`orbit-core.lora`, ~25–35 MB)** pentru a păstra Prefix KV Cache fierbinte! |
| **10** | Lipsesc gardurile pentru `Qwen3.5` thinking mode, `mmproj` RAM și codegen `AISpec`. | Familia `Qwen3/3.5` emite implicit blocuri `<think>...</think>` care strică gramaticile `GBNF` și adaugă 5–15s latență. Repository-ul are deja un pattern excelent de codegen în [`HealthSpec/generate_contracts.js`](file:///Users/mihai/Source/Daily/HealthSpec/generate_contracts.js). | Impunem `enable_thinking=false` (template non-thinking) pentru toate fluxurile GBNF interactive, separăm `mmproj` (vision) ca artefact opțional lazy-loaded, și construim **`AISpec/`** (oglindă după `HealthSpec/`) ca Single Source of Truth. |

### Sinergii Noi Din Ecosistem (Noiembrie–Decembrie 2026) Integrate în Acest Plan

1. **Clinical Readiness Engine (0–100):** Modelele `Smart Briefing` și `Sleep & Readiness AI Coach` primesc direct structura `ReadinessSummary` (3 piloni: *Recovery 40%*, *Sleep 35%*, *Body Balance 25%*, 10 contributori cu delte 28d/7d și avertismentul termic `>= +1.0°C` care plafonează scorul la `55`). Vezi [`Clinical_Readiness_Engine_And_MultiPlatform_Studio_2026.md`](file:///Users/mihai/Source/Daily/Docs/Features/Clinical_Readiness_Engine_And_MultiPlatform_Studio_2026.md).
2. **LCARS Alternative UI Engine (`Captain's Log`):** Toate suprafețele AI (`Smart Briefing` → `CAPTAIN'S LOG / TACTICAL BRIEFING`, `Omni-Capture`, `Sleep/Readiness Coach`, `Orbit AI Settings`) respectă dual-skin **Liquid Glass** și **LCARS** (pure `#000000`, `Antonio`, fără blur, sunete LCARS). În mod LCARS, `[STYLE:LCARS_CAPTAINS_LOG]` permite opțional un ton tactic/concis păstrând exact aceeași structură JSON. Vezi [`LCARS_Phase2_WaveB1_Constellation_Briefing_Bridge_2026.md`](file:///Users/mihai/Source/Daily/Docs/Features/LCARS_Phase2_WaveB1_Constellation_Briefing_Bridge_2026.md).
3. **Prism Upgrades (Dec 2026):** Suport pentru modul **`Local-Only` privacy mode** al Prism (unde AI-ul cloud este blocat explicit, iar `liborbit_ai` rămâne singurul motor permis), folderele ierarhice ([`prism_folders`](file:///Users/mihai/Source/Daily/supabase/migrations/20261217000001_prism_vault_folders.sql)), excluderea automată a itemilor din Trash ([`purge_prism_trash`](file:///Users/mihai/Source/Daily/supabase/migrations/20261217000002_prism_trash_purge_and_autopurge.sql)) din indexul semantic, și analiză opțională cu `mmproj` direct din **Prism Photo Viewer**.
4. **Loreen Veil (Visual Privacy Shield):** [`AppSettings.swift`](file:///Users/mihai/Source/Daily/DailyCore/Sources/DailyCore/Models/AppSettings.swift) și [`user_loreen_scripts`](file:///Users/mihai/Source/Daily/supabase/migrations/20261210000001_loreen_custom_scripts.sql) definesc scutul vizual anti-shoulder-surfing (randare prin glife custom `Loreen`). **Regulă strictă de confidențialitate:** când `isLoreenVeilActiveForTagdos` / `isLoreenVeilActiveForNotes` / `loreenVeilRequireBiometricsForPeek` sunt active, suprafețele AI (`Smart Briefing`, `Semantic Vault Recall` snippets, `Wearable Digest`) **nu expun textul în clar** fără autorizare biometrică / peek — altfel AI-ul ar ocoli protecția vizuală Loreen Veil.
5. **Orbit File Drops (`orbit_drops`):** Infrastructura din [`20261218000001_orbit_file_drops_and_storage.sql`](file:///Users/mihai/Source/Daily/supabase/migrations/20261218000001_orbit_file_drops_and_storage.sql) oferă un hook viitor excelent pentru ingestie locală (PDF/imagine transferat via LAN/Drop → rezumat local sau extracție `SmartLedger`/`TagDoS`).
6. **Generic Custom Habits (`CHECK`, `BUILD`, `LIMIT`, `TIMER`):** Schema `habit_log` din `Omni-Capture` este proiectată de la început să suporte atât `water`/`coffee`/`smokes`, cât și viitoarele 4 arhetipuri universale din [`Habits_Ecosystem_Expansion_And_Custom_Engine_2026.md`](file:///Users/mihai/Source/Daily/Docs/Planning/Habits_Ecosystem_Expansion_And_Custom_Engine_2026.md).

---

## 2. De ce `liborbit_ai` (`llama.cpp` C ABI) ca Motor Principal & Cascada Hibridă

### 2.1 Comparație: OS-Native AI vs. `liborbit_ai`

| Criteriu | OS-Native AI (`Apple FoundationModels`, `Gemini Nano`, `Phi-Silica`) | `liborbit_ai` (`llama.cpp` C ABI + `orbit-core.lora` + `GBNF`) |
| :--- | :--- | :--- |
| **Over-Refusal pe modulele Orbit** | **Risc ridicat:** filtrele de siguranță ale OS-ului blochează sau deviază frecvent discuții legitime despre `Smokes` (tutun/craving), `Health` (biometrie/febră/HRV) și `Orbit Lens` (politică/polarizare). | **Zero blocaje false:** control complet asupra system prompt-ului, datelor de fine-tuning și comportamentului de răspuns. |
| **Adaptare fină la DSL-urile Orbit** | **Imposibil:** nu permit atașarea de adaptori LoRA proprii și nici decodare constrânsă `GBNF` pentru intențiile `SmartLedger`/`TagDoS`. | **Nativ:** decodare `GBNF` (100% validitate sintactică JSON) + adaptor `orbit-core.lora` de ~25–35 MB. |
| **Paritate Cross-Platform & Română** | **Fragmentată:** 3 familii diferite de modele, calitate inegală pe română/Romgleză, praguri hardware restrictive (doar Copilot+ PC / flagship recent). | **Identică 100%:** același GGUF, același tokenizer, aceeași gramatică `.gbnf`, aceeași bază `orbit_semantic_index.sqlite` pe iOS, macOS, Android și Windows 11. |
| **Actualizări rapide vs. `LLamaSharp`** | Depinde de ciclul anual al OS-ului. | Control direct asupra commit-ului `llama.cpp` (zero întârziere pentru `Qwen3.5`, `Gemma 4`, KV `q8_0`, LoRA v3), spre deosebire de `LLamaSharp` care întârzie cu săptămâni/luni. |

### 2.2 Strategia Finală a Cascadei Hybrid AI (`OrbitAIProvider`)

Toate modulele Orbit (`SmartBriefingService`, `OmniCaptureService`, `SleepReadinessCoachService`, `PrismCoPilotService`, `NewsPerspectiveService`) apelează exclusiv interfața unificată `OrbitAIProvider`:

1. **Tier 1 — Default Local-First (`liborbit_ai` + `orbit-core.lora` + `GBNF`):** Motorul principal pentru toate fluxurile personale, private, offline, în `Mode 0 (Local-Only)` și în `Prism Local-Only`. Cost server: **\$0**.
2. **Tier 2 — Optional Zero-Download OS Fallback:** [`PhiSilicaNpuEngine`](file:///Users/mihai/Source/Daily/WinUI/Daily.WinUI/Services/PhiSilicaNpuEngine.cs) (Copilot+ PC ARM64) și opțional `Apple FoundationModels` (iOS/macOS recent) — activ **exclusiv** dacă utilizatorul refuză descărcarea greutăților externe (funcționalitate generală, fără LoRA/GBNF custom).
3. **Tier 3 — Explicit Cloud Escalation (`Gemini 2.5 Flash` / BYOK):** Păstrat explicit pentru:
   - `news_perspective_cache` partajat global 72h în `Mode 1/2` (1 apel Cloud amortizat la toți utilizatorii este net superior energetic);
   - Modul manual **Deep Analysis (Cloud)** pe documente foarte lungi sau cercetare multi-sursă (blocat automat în `Prism Local-Only`).
4. **Tier 4 — Instant Deterministic Safety Net (`<10 ms`):** `synthesizeLocalNarrative`, `buildDeterministicTurn`, `buildDeterministicComparison`, `SleepGuidance`, `HabitsGuidance` — activ instant când modelul nu e descărcat, bateria `< 15%` neîncărcat sau starea termică e ridicată.

---

## 3. Arhitectura de Sistem, Topologia & Specificația C ABI

```mermaid
flowchart TB
    subgraph LocalLab["Laborator Local Fine-Tuning (Apple M3 Max 96GB - $0 Cloud GPU)"]
        SYN["Generator Dataset + Poarta Determinista<br/>(SmartLedgerParser + TagdosParser + GBNF)"]
        MLX["mlx-lm QLoRA Trainer<br/>orbit-core-v1 (2B & 4B)"]
        CONV["convert_lora_to_gguf + 150-Case Eval Suite"]
        SYN --> MLX --> CONV
    end

    subgraph Dist["Distributie Hibrida Varianta A (Supabase Free + HuggingFace Pinned)"]
        HF["HuggingFace CDN ($0 Egress)<br/>Pinned Commit + SHA-256<br/>Base GGUF + e5-small + optional mmproj"]
        SB["Supabase Default (Free -> Pro)<br/>ai_model_manifests + orbit-ai-artifacts (<60MB)<br/>orbit-core-2b.lora + gbnf + manifest.v1.json + wearable_digest"]
        OPT["Scalare Viitoare (URL-Swap Zero Code)<br/>Varianta C (HF Repo / GH Releases) sau Cloudflare R2"]
        GEM["Gemini 2.5 Flash (Explicit Cloud / BYOK)<br/>72h shared Orbit Lens + Deep Mode"]
    end

    subgraph Core["liborbit_ai — Nucleu C/C++ Unic (~600 LOC Wrapper)"]
        ABI["C ABI (orbit_ai.h)<br/>Lifecycle + Thermal/RAM Guard + Prefix KV + GBNF + LoRA"]
        VDB[("orbit_semantic_index.sqlite<br/>Static sqlite3 + sqlite-vec (int8 384d) + FTS5")]
        EMB["multilingual-e5-small (Q8_0, ~115MB)<br/>CPU <15ms/chunk"]
        ABI <--> VDB
        EMB --> VDB
    end

    subgraph Clients["Clienti Nativi Orbit (Contracte AISpec Partajate)"]
        AP["Apple: DailyCore (Swift 6)<br/>OrbitAI.xcframework (Metal)"]
        AN["Android & Foldables: :core-ai<br/>liborbit_ai.so (NDK/JNI, Vulkan + KleidiAI)"]
        WN["Windows 11: Daily.WinUI (.NET 10)<br/>orbit_ai.dll P/Invoke (x64 CUDA/Vulkan, ARM64 OpenCL/CPU)"]
        ZAI["STRICT ZERO-AI<br/>Daily.WidgetsHost.exe + DailyWidgets + DailyShare"]
        WR["Wearables (watchOS, Wear OS, Zepp OS, HarmonyOS)<br/>STRICT ZERO-AI (<=650B wearable_digest, TTL 15m)"]
    end

    CONV -- "Base Ref / Pinned SHA" --> HF
    CONV -- "LoRA 2B + GBNF + Manifest" --> SB
    HF == "Wi-Fi Opt-In + HTTP Range + SHA-256" ==> AP & AN & WN
    SB -. "manifest.v1.json + LoRA 2B + Kill-Switch" .-> AP & AN & WN
    OPT -. "Optional URL Swap (4B LoRA >45MB / Scale)" .-> SB
    AP & AN & WN <--> ABI
    AP & AN & WN -. "Optional Deep / 72h Lens" .-> GEM
    WN -- "Named Pipe IPC + Daily.db3" --> ZAI
    AP & AN & WN -. "wearable_digest (<=650B)" .-> WR
```

### 3.1 Matricea de Integrare Nativă per Platformă

| Platformă | Modul / Target | Integrare `liborbit_ai` | Accelerare Hardware | Izolare Proces, Memorie & Stocare |
| :--- | :--- | :--- | :--- | :--- |
| **macOS** | `DailyCore` (Swift 6) + `MacOS/Daily` | `OrbitAI.xcframework` static + `actor OrbitAIEngine` | **Metal** (Apple Silicon) | Container sandbox `Application Support/OrbitAI/Models/`; `NSURLIsExcludedFromBackupKey = true`; semnat atomic Xcode (`Apple Development`, Team `7LZ9ZT2Z5B`). |
| **iOS & Foldables** | `DailyCore` (Swift 6) + `iOS/Daily` | `OrbitAI.xcframework` static + `actor OrbitAIEngine` | **Metal** (A17 Pro+) | `com.apple.developer.kernel.increased-memory-limit`; `NSURLIsExcludedFromBackupKey = true`; context cap `4,096`; unload la `180s` idle / `didReceiveMemoryWarning` / background. |
| **Android & Foldables** | Modul Gradle nou `:core-ai` | `liborbit_ai.so` (`arm64-v8a`) via CMake/NDK + JNI | **Vulkan / OpenCL** (Adreno) + ARM64 **KleidiAI / `i8mm`** | `context.noBackupFilesDir/orbit_ai/`; execuție cu `THREAD_PRIORITY_BACKGROUND` pentru protecția scroll-ului **120Hz** Compose; `onTrimMemory` + `PowerManager` thermal guard. |
| **Windows 11 (`x64` / `ARM64`)** | `WinUI/Daily.WinUI` (.NET 10) | `orbit_ai.dll` P/Invoke (înlocuiește `LLamaSharp` în spatele `AIManager` în Faza 4) | **CUDA 12 / Vulkan / AVX2** (`x64`), **OpenCL Adreno / NEON** (`ARM64`) | `%LocalAppData%\Daily.WinUI\OrbitAI\Models\`; păstrează [`PhiSilicaNpuEngine`](file:///Users/mihai/Source/Daily/WinUI/Daily.WinUI/Services/PhiSilicaNpuEngine.cs) ca fallback zero-download. |
| **Extensions & Host** | `DailyWidgets`, `DailyShare`, `Daily.WidgetsHost.exe` | **N/A (ZERO-AI)** | N/A | Nu linkează niciodată `liborbit_ai` / `orbit_ai.dll`. `DailyShare` doar scrie în coada `GroupDefaults`. |
| **Wearables** | `watchOS`, `Wear OS`, `Zepp OS`, `HarmonyOS` | **N/A (ZERO-AI)** | N/A | Consumă strict `wearable_digest` (`<= 650 B`) cu cache local `<1 ms` și TTL `>= 15 min`. |

### 3.2 Suprafața C ABI (`OrbitAI/native/include/orbit_ai.h`)

Wrapper-ul C este intenționat minimal (~600 LOC C/C++) și nu expune tipuri interne `llama.cpp` către Swift/Kotlin/C#:

```c
// Lifecycle & Guardrails
orbit_ai_ctx* orbit_ai_init(const orbit_ai_config_t* cfg);
void          orbit_ai_destroy(orbit_ai_ctx* ctx);
int           orbit_ai_load_model(orbit_ai_ctx* ctx, const char* gguf_path, const orbit_load_opts_t* opts);
int           orbit_ai_load_lora(orbit_ai_ctx* ctx, const char* lora_gguf_path, float scale);
void          orbit_ai_unload_llm(orbit_ai_ctx* ctx);
void          orbit_ai_memory_trim(orbit_ai_ctx* ctx, int level); // 1=cache, 2=unload mmproj, 3=unload llm

// Inference (Prefix KV Cache + GBNF + Non-Thinking + Cooperative Cancel)
int orbit_ai_prepare_prefix_kv(orbit_ai_ctx* ctx, const char* system_prefix_utf8);
int orbit_ai_generate_stream(
    orbit_ai_ctx* ctx,
    const char* prompt_utf8,
    const char* gbnf_grammar_utf8,      // NULL pentru text liber (ex. Sleep Coach chat)
    const orbit_gen_opts_t* opts,       // max_tokens, temp, top_p, enable_thinking=0
    orbit_token_cb on_token,
    void* user_data,
    volatile int32_t* cancel_flag
);

// Optional Vision Add-On (Lazy-Loaded & Immediately Unloaded)
int  orbit_ai_load_mmproj(orbit_ai_ctx* ctx, const char* mmproj_gguf_path);
int  orbit_ai_vision_infer(orbit_ai_ctx* ctx, const uint8_t* img_rgb, int w, int h,
                           const char* prompt_utf8, const char* gbnf_grammar_utf8,
                           orbit_token_cb on_token, void* user_data, volatile int32_t* cancel_flag);
void orbit_ai_unload_mmproj(orbit_ai_ctx* ctx);

// Local Semantic Memory (Static sqlite3 + sqlite-vec + FTS5)
int  orbit_ai_index_open(orbit_ai_ctx* ctx, const char* sqlite_path, const char* e5_gguf_path);
int  orbit_ai_embed_and_upsert(orbit_ai_ctx* ctx, const char* doc_id, const char* source_hub,
                               const char* folder_id, const char* text_utf8, int64_t updated_at_ms);
int  orbit_ai_delete_doc(orbit_ai_ctx* ctx, const char* doc_id);
int  orbit_ai_hybrid_search(orbit_ai_ctx* ctx, const char* query_utf8, const char* source_hub_filter,
                            int top_k, char** out_json_utf8); // RRF (sqlite-vec + FTS5)
void orbit_ai_free_string(char* str);
```

> **Invarianță de securitate memorie:** Toate pointerele `out_json_utf8` se eliberează prin `orbit_ai_free_string`. Codașul C nu atinge niciodată fire UI; apelurile sunt serializate prin `actor OrbitAIEngine` (Swift), `Mutex` pe `Dispatchers.Default` (Kotlin) și `SemaphoreSlim` (C#).

---

## 4. Strategia de Modele, Cuantizare & Pipeline-ul Local de Fine-Tuning (M3 Max 96 GB)

### 4.1 Matricea de Tier-uri Hardware (Pe Flota Reală Orbit)

Toate LLM-urile se distribuie cuantizate **`Q4_K_M`**, cu **KV Cache cuantizat `q8_0`** (reduce consumul RAM al contextului cu ~45% cu impact neglijabil pe extracție și sinteză).

| Tier | Dispozitive Țintă Reale | Model Recomandat (Apache 2.0 / Open) | Download (Pinned HF / Supabase) | Peak RAM (cu KV `q8_0`) | Context Cap | Viteză Estimată |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| **Tier 0 (Low RAM)** | Telefoane 4–6 GB RAM | `Qwen3.5-0.8B` *(sau `LFM2.5-1.2B`)* | `~0.6–0.8 GB` *(HF pinned)* | `~1.0–1.3 GB` | `4,096` | 25–45 tok/s |
| **Tier 1 (Mobile Flagship — Default Launch)** | **iPhone (`Schmitz`)**, `SimulaDuo`, **Pixel 9 Pro (`Trapper`)**, **Galaxy Z Fold 8 (`RADAR`)**, **S25 Edge** | **`Qwen3.5-2B`** *(principal)* vs. **`Gemma 4 E2B`** *(benchmark A/B în Faza 0)* | `~1.4–1.6 GB` *(HF pinned)* + `~25–30 MB` LoRA *(Supabase)* | `~1.8–2.1 GB` | `4,096` (iOS) / `8,192` (Android) | 22–40 tok/s (Metal / Vulkan) |
| **Tier 2 (Desktop Pro — Faza 2+)** | **Mac M3 Max 96 GB**, **Windows 11 ARM64/x64 (16+ GB)** | **`Qwen3.5-4B`** vs. **`Gemma 4 E4B`** | `~2.7–2.9 GB` *(HF pinned)* + LoRA `4B` *(Varianta C / R2 dacă >45 MB)* | `~3.5–4.1 GB` | `16,384` | 55–110+ tok/s |
| **Vision Add-On (`mmproj`)** | Opțional, lazy-loaded (doar OCR / Photo Viewer / Bonuri) | `mmproj` aferent modelului activ | `~300–550 MB` *(HF pinned)* | `+450 MB` *(descărcat imediat după apel)* | — | 1–3s / imagine `<= 1600px` |
| **Embedding Encoder** | Toate platformele (`macOS`, `iOS`, `Android`, `WinUI`) | **`multilingual-e5-small`** (`Q8_0` GGUF) | `~115 MB` *(HF pinned)* | `~150 MB` | `512` tokeni | `<15 ms` / chunk CPU |

### 4.2 Capcana Critică `Qwen3.5` Thinking Mode (Rezolvată Structural)

Modelele din familia Qwen3/3.5 activează implicit modul de raționament `<think>...</think>`. Într-un sistem bazat pe `GBNF` pentru JSON strict, acest lucru produce **două defecte fatale**:
1. Gramatica JSON blochează tokenul `<think>`, cauzând bucle de eroare sau output corupt;
2. Chiar și în text liber, `<think>` consumă 200–800 tokeni invizibili (5–15s latență inutilă și încălzire termică pe telefon).

**Soluție obligatorie:**
- `chat_template_id = "qwen35_nothink"` în manifest;
- Flag explicit `enable_thinking = false` (sau pre-fill `<think>\n\n</think>\n` în prompt builder) pe toate cele 5 task-uri interactive (`CAPTURE`, `BRIEFING`, `PRISM`, `LENS`, `HEALTH_COACH`);
- Un test de regresie automat în `AISpec/eval_fixtures/` verifică faptul că **0%** din răspunsuri conțin tag-uri `<think>`.

### 4.3 Decizia LoRA: 1 Adaptor Multi-Task (`orbit-core-v1.lora`) vs. 3 Adaptoare Separate

| Criteriu | 3 LoRA Separate (`capture`, `briefing`, `prism`) | **1 LoRA Multi-Task (`orbit-core-v1.lora`)** *(ales la lansare)* |
| :--- | :--- | :--- |
| **Prefix KV Cache** | **Invalidat** la fiecare switch între module (re-evaluare prompt = latență + baterie). | **Rămâne fierbinte** între module (`TTFT ~250–450 ms`). |
| **Transfer cross-hub** | Vocabularul Orbit (`TagDoS`, `SmartLedger`, `Lei`, `Monkey`) se duplică de 3 ori. | Generalizare naturală (`Prism` → `TagDoS`/`SmartLedger`, `Health` → `Briefing`). |
| **Mentenanță & Distribuție** | 3 pipeline-uri, 3 eval suites, 3 fișiere versiunate de sincronizat. | **1 pipeline, 1 eval suite, 1 delta de ~25–35 MB** (`rank=32`, `alpha=64`, încape în limita Supabase Free `< 50 MB`). |

Fiecare task este separat determinist printr-un tag scurt de prefix (`[TASK:CAPTURE]`, `[TASK:BRIEFING]`, `[TASK:PRISM]`, `[TASK:LENS]`, `[TASK:HEALTH_COACH]`). Dacă matricea de evaluare din Faza 2 arată interferență măsurabilă între `Orbit Lens` (analiză lungă) și `Omni-Capture` (JSON ultra-scurt), abia atunci extragem `orbit-lens.lora` ca adaptor secundar.

> **Compatibilitate dimensiuni `2B` vs `4B`:** Un adaptor LoRA este legat strict de matricele modelului de bază (`2B` nu rulează pe `4B`). În Faza 1 lansăm **`Qwen3.5-2B` (Q4)** unificat pe toate platformele; în Faza 2+, același script compilează două artefacte din același dataset JSONL: `orbit-core-v1-2b.lora` și `orbit-core-v1-4b.lora`.

### 4.4 Pipeline-ul de Fine-Tuning 100% Local pe **Apple M3 Max 96 GB** (Cost: **\$0**)

Nu avem nevoie de GPU cloud pentru antrenare. Întreg laboratorul rulează local în `AISpec/training/` cu **`mlx-lm`**:

#### A. Structura Dataset-ului Balansat (`6.000 – 8.000` exemple validate)
- **30% `[TASK:CAPTURE]` (`~2.200` ex.):** RO, EN și Romgleză, dictare vocală cu zgomot/abrevieri, acțiuni multiple mixte (`SmartLedger` + `Bubbles`/`Smokes` + `TagDoS`), plus **exemple de ambiguitate** unde `clarification_needed` trebuie completat în loc să inventeze sume/chei.
- **25% `[TASK:BRIEFING]` (`~1.600` ex.):** Perechi `(Compact Snapshot → 9-field SmartBriefingNarrative + <=650B WearableDigest)` pe toate cele 4 sloturi (`morning`, `intraday`, `evening`, `nightly`), toate cele 4 stări **Monkey Mascot**, `ReadinessSummary` (inclusiv cap termic `>= +1.0°C`), cazuri fără somn (*"vitals syncing"*), `SmartLedger` neinițializat, coaching anti-fumat, plus variante `[STYLE:LCARS_CAPTAINS_LOG]`.
- **20% `[TASK:PRISM]` (`~1.400` ex.):** Extragere `tldr`, `extract_tasks`, `key_facts`, `explain_selection` și Q&A EN/RO, incluzând **20% exemple negative** (răspunsul lipsește din context → modelul spune explicit asta, zero halucinație!).
- **15% `[TASK:LENS]` (`~1.000` ex.):** Clustere multi-sursă EN/RO etichetate cu `bias`, `factuality`, `ownership_type` din [`media_outlet_profiles`](file:///Users/mihai/Source/Daily/supabase/migrations/20261114000001_perspectives_media_intelligence.sql) → `summary_text`, `common_facts`, `framing_differences`, `omissions`.
- **10% `[TASK:HEALTH_COACH]` (`~800` ex.):** Dialoguri scurte EN/RO peste `Lean Health v2.1` + `ReadinessEngine` (somn Deep/REM/eficiență, HRV delta 28d, `Autonomic Stress Score`, `Smokes` streak & economii reale), cu **refuz strict de diagnostic medical**.

#### B. Poarta Deterministă Zero-Hallucination (Automated Validator Gate)
Niciun exemplu generat sintetic de modelul teacher nu intră în `train.jsonl` până nu trece automat toate verificările:
1. Validare JSON Schema (`AISpec/schemas/*.schema.json`) + compilare efectivă prin gramatica `.gbnf` reală;
2. `CAPTURE`: testare prin CLI harness care apelează **`SmartLedgerParser`** și **`TagdosParser`** reale;
3. `BRIEFING`: **zero** simboluri `$` pentru finanțe (doar `Lei`), **zero** felicitări la fumat, verificare că toate valorile numerice din narativ provin din JSON-ul de input, și `UTF-8 byte length(wearableDigest) <= 650`;
4. `PRISM` / `LENS`: verificare citări/ancore textuale față de documentul sursă.

#### C. Antrenare QLoRA, Conversie & Evaluare Held-Out
- **Hyperparametri `mlx_lm.lora`:** `rank=32`, `alpha=64`, `dropout=0.05`, cosine LR (`1e-4`), `2–3` epoci, toate proiecțiile liniare (`q,k,v,o,gate,up,down`).
- **Timp estimat pe M3 Max 96 GB:** **~8–12 min** (`2B`), **~20–30 min** (`4B`).
- **Export:** conversie safetensors → `orbit-core-v1-2b.gguf` via `llama.cpp/convert_lora_to_gguf.py` (~28 MB).
- **Poarta de Lansare (`AISpec/eval_fixtures/` — 150 teste held-out, zero suprapunere cu train):**
  - **100%** validitate sintactică JSON/AST;
  - **`>= 95%`** acuratețe semantică pe Omni-Capture (RO/EN/Romgleză);
  - **`0%`** halucinații numerice pe Smart Briefing & Health/Readiness Coach;
  - **`0%`** blocuri `<think>` în output-urile GBNF;
  - **`>= 92%`** grounding pe Prism & Orbit Lens (inclusiv detecție răspuns lipsă).

---

## 5. Contractele `AISpec/` & Specificația Detaliată pe Module

### 5.1 Structura Directorului `AISpec/` (După Modelul [`HealthSpec/`](file:///Users/mihai/Source/Daily/HealthSpec/generate_contracts.js))

```text
AISpec/
├── manifest_schema.json              # Contract pentru manifest.v1.json (public) & ai_model_manifests (Supabase)
├── schemas/
│   ├── omni_capture.schema.json
│   ├── smart_briefing.schema.json    # Cele 9 câmpuri SmartBriefingNarrative + wearableDigest
│   ├── prism_copilot.schema.json
│   ├── orbit_lens.schema.json
│   └── health_coach.schema.json
├── grammars/                         # Compilate & testate direct cu llama.cpp
│   ├── omni_capture.gbnf
│   ├── smart_briefing.gbnf
│   ├── prism_copilot.gbnf
│   └── orbit_lens.gbnf
├── prompts/                          # System prefixes compacte (<250 tokeni cu LoRA)
├── eval_fixtures/                    # 150+ cazuri golden EN/RO/Romgleză
├── training/                         # Generare teacher, validare AST, mlx-lm, export GGUF
└── generate_contracts.js             # Generează DTO-uri + resurse sincronizate în DailyCore, Android, WinUI
```

### 5.2 `Smart Briefing` / `Captain's Log` (LCARS) + `Wearable Digest` (`<= 650 B`)

- **Păstrează exact cele 9 câmpuri** din [`SmartBriefingModels.swift`](file:///Users/mihai/Source/Daily/DailyCore/Sources/DailyCore/Models/SmartBriefingModels.swift) (`greeting`, `weatherText`, `healthText`, `stressText`, `habitsText`, `financeText`, `tagdosText`, `newsText`, `outroText`) + `closingWish`/`closingIcon` → **zero breaking changes** pe iOS, macOS, Android și widget-uri.
- **Adaugă al 10-lea câmp în GBNF:** `wearableDigest` (max `650 B` UTF-8) salvat în `daily_smart_summaries.wearable_digest`.
- **Input îmbogățit (`~420` tokeni):** include `ReadinessSummary` (scor 0–100, status, 3 piloni, `thermalCapActive`), `Stress` + `MonkeyMood`, `Habits`, `SmartLedger` (`Lei`), `TagDoS` driving pills, `Weather`, `Cosmos` (fereastră seară), și opțional `Calendar` (activ pe WinUI via [`CalendarService.cs`](file:///Users/mihai/Source/Daily/WinUI/Daily.WinUI/Services/CalendarService.cs), extensibil via `EventKit` pe Apple).
- **Unificare WinUI:** Elimină formatul vechi cu proză + `<insights>` XML din [`SmartBriefingPromptBuilder.cs`](file:///Users/mihai/Source/Daily/WinUI/Daily.WinUI/Services/SmartBriefingPromptBuilder.cs), păstrând mecanismul util de **adaptive token-budget pruning**!
- **LCARS Mode:** Când `uiSkin == .lcars`, adaugă tag-ul `[STYLE:LCARS_CAPTAINS_LOG]` (ton concis, de jurnal de bord), păstrând neschimbate schema JSON și acuratețea numerică.
- **Politica de limbă (Confirmată):** `Omni-Capture` înțelege nativ **RO / EN / Romgleză**. Modulele narative (`Smart Briefing`, `Sleep/Readiness Coach`, `Prism Co-Pilot`) expun în Settings selectorul **`Auto / English / Română`**, cu default **`English`** (păstrând moneda `"Lei"` și paritatea completă cu UI-ul actual).

```json
{
  "greeting": "Good morning! Your Clinical Readiness is 76/100 (Good) — steady ground for a focused day.",
  "weatherText": "11°C and clear in Bucharest; a light jacket is plenty until evening.",
  "healthText": "6h 12m asleep with 44m deep and 1h 18m REM. HRV is slightly below your 28-day median (-14%), so pace intense cardio.",
  "stressText": "Autonomic stress sits at 68/100. Busy Monkey suggests a 3-minute box-breathing pause between your morning blocks.",
  "habitsText": "Hydration is at 250/2200 ml — grab a full glass now. Yesterday stayed below your smokes baseline (6 vs 10); keep the momentum.",
  "financeText": "Monthly flow remains balanced in Lei; review pending household items before evening.",
  "tagdosText": "Focus first on the urgent items in your active TagDoS streams, especially cloud vendor follow-up.",
  "newsText": "Top headline radar stays centered on European energy and tech infrastructure.",
  "outroText": "Protect your recovery windows and knock out one high-impact task before noon.",
  "wearableDigest": {
    "headline": "Readiness 76 • Good",
    "monkeyTip": "Busy Monkey: 3m box breath at noon",
    "focusPill": "Cloud invoice!",
    "cosmosCue": "Clear 19:30 • ISS 20:14"
  }
}
```

### 5.3 Universal Omni-Capture (Aliniat 100% la `SmartLedger` ×100 & `TagDoS` Real)

Modelul primește un micro-context determinist (~120 tokeni: secțiunile/cheile reale din `SmartLedger`, titlurile active ale stream-urilor din `TagDoS`, obiceiurile active și data curentă) și emite strict JSON constrâns prin `omni_capture.gbnf`:

*Exemplu input (voce/text/coadă `DailyShare`):*  
`„am pus motorină 280 lei, am băut 2 espresso, și pune urgent la Mașină să sun la service mâine”`

```json
{
  "actions": [
    {
      "kind": "smart_ledger_adjust",
      "section": "Outgoing",
      "target_key_match": "Car/Benzina/Honda",
      "delta_lei": 280,
      "currency": "Lei",
      "note": "Motorină"
    },
    {
      "kind": "habit_log",
      "habit_type": "water",
      "archetype": "BUILD",
      "beverage": "coffee",
      "amount": 120,
      "unit": "ml",
      "label": "2x Espresso"
    },
    {
      "kind": "tagdos_pill",
      "stream_title": "Mașină",
      "pill_text": "Sună service!",
      "decoded_note": "Programare service mâine",
      "reminder_relative_days": 1
    }
  ],
  "clarification_needed": null
}
```

**Stratul Determinist Nativ (AST Validation Gate obligatoriu):**
1. **`smart_ledger_adjust`:** Caută item-ul real în `SmartLedgerStore.parsedLedger`. Dacă `item.isScaled == true` (înainte de `**Deposit**`), aplică determinist `deltaRaw = 280.0 / 100.0 = 2.8`. Recalculează cu `SmartLedgerParser` și afișează **preview 1-tap**: `Car/Benzina/Honda: 3 → 5.8 (+280 Lei)`.
2. **`habit_log`:** Validează `HabitType` (`.water` în `ml`, `beverage: coffee/water`, `.smokes` în `cigs`) sau arhetipurile viitoare (`CHECK`, `BUILD`, `LIMIT`, `TIMER`) din planul [`Habits_Ecosystem_Expansion_And_Custom_Engine_2026.md`](file:///Users/mihai/Source/Daily/Docs/Planning/Habits_Ecosystem_Expansion_And_Custom_Engine_2026.md).
3. **`tagdos_pill` / `tagdos_quick_note`:** Apelează `TagdosParser.addPill(...)` — tokenul `!` declanșează automat `.urgent`, `$`/`€` declanșează `.financial`.
4. **Coadă `DailyShare`:** Extensia iOS doar salvează payload-ul în `GroupDefaults`; aplicația principală îl deschide ca preview Omni-Capture la revenirea în foreground.

### 5.4 `Sleep & Readiness AI Coach` + Corelator Privat `Health/Smokes`

- **Quick-win imediat:** Înlocuiește direct stub-ul `generateIntelligentResponse(for:)` din [`SleepAICoachCard.swift`](file:///Users/mihai/Source/Daily/iOS/Daily/Views/Health/SleepAICoachCard.swift) (și [`MacOS`](file:///Users/mihai/Source/Daily/MacOS/Daily/Views/Health/SleepAICoachCard.swift)) și aduce paritate pe Android & WinUI.
- **Date de intrare 100% locale:** Rezumat agregat `Lean Health v2.1` + `ReadinessSummary` (7–14 zile, 3 piloni, delte 28d/7d) + `Habits` + `Smokes` streak & economii reale calculate determinist + `Calendar`.
- **Intervenții anti-craving (`Smokes`):** Micro-mesaje scurte, ne-repetitive, alături de timer-ul *Physiological Sigh*, ancorate în economiile reale calculate din `SmartLedger`.
- **Guardrail medical strict:** Fără diagnostice, fără prescripții; semnalează explicit când `thermalCapActive == true` (`>= +1.0°C` față de baseline) ca recomandare de odihnă și monitorizare.

### 5.5 `Prism Co-Pilot`, Photo Viewer Vision & `Semantic Vault Recall`

- **Anti-Prefill pe Mobil:**
  - Articole `< 1.800` cuvinte → inferență directă (`prism_copilot.gbnf`: `summary`, `bullets`, `tasks`, compatibil 1:1 cu [`PrismCoPilotService.swift`](file:///Users/mihai/Source/Daily/DailyCore/Sources/DailyCore/Services/PrismCoPilotService.swift)).
  - Articole `> 1.800` cuvinte → chunking determinist (`400` tokeni, overlap `50`) + `multilingual-e5-small` → selecție top-4 chunk-uri relevante pentru Q&A (prefill `< 1.5s`).
- **iOS RAM Handshake:** În [`PrismWebEngineModel.swift`](file:///Users/mihai/Source/Daily/iOS/Daily/Views/Prism/PrismWebEngineModel.swift), extragem textul DOM în Swift, eliberăm `WKWebView`-urile inactive (`Single-Active-Engine` hibernation) și abia apoi alocăm contextul KV (`4,096` tokeni, `q8_0`).
- **Compatibilitate cu `Prism Local-Only`, `Folders` & `Trash`:**
  - Când `Prism Local-Only` privacy mode este activ, escaladarea Cloud Gemini este **blocată structural** — doar `liborbit_ai` și fallback-ul determinist sunt permise.
  - Indexul semantic `orbit_semantic_index.sqlite` păstrează `folder_id` ([`prism_folders`](file:///Users/mihai/Source/Daily/supabase/migrations/20261217000001_prism_vault_folders.sql)) pentru căutare filtrată și **exclude/șterge imediat** itemii cu `is_deleted = true` ([`purge_prism_trash`](file:///Users/mihai/Source/Daily/supabase/migrations/20261217000002_prism_trash_purge_and_autopurge.sql)).
- **Photo Viewer Vision (`mmproj` opțional):** Lazy-load `mmproj` → OCR/descriere semantică pe imagini crop-uite (`<= 1600px`, ex: bon fiscal → propunere `smart_ledger_adjust` cu preview 1-tap, diagramă tehnică → `bullets`) → **unload imediat** `mmproj` pentru eliberarea celor ~450 MB RAM.
- **Hybrid Semantic Recall (`sqlite-vec` + `FTS5`):** Combinare **RRF (Reciprocal Rank Fusion)** peste `prism_clips`, `tagdos_quick_notes`, `tagdos_streams`, notele din paranteze ale `smart_ledgers` și istoricul `daily_smart_summaries`.

### 5.6 `News / Orbit Lens` (`NewsPerspectiveService`)

- Păstrează exact cascada [`NewsPerspectiveService.swift`](file:///Users/mihai/Source/Daily/DailyCore/Sources/DailyCore/Services/NewsPerspectiveService.swift) (`memorie → news_perspective_cache 72h → sinteză AI → fallback determinist`).
- Pentru clustere românești sau nișe absente din cache-ul 72h (sau când user-ul este în mod Local-First / fără cheie Gemini), `liborbit_ai` generează local exact schema `PerspectiveComparison` (`summary_text`, `common_facts`, `framing_differences`, `omissions`) etichetată cu metadatele din catalogul `media_outlet_profiles`.
- **Protecția calității cache-ului global:** Output-urile generate local de modelul `2B` **NU** suprascriu intrările `news_perspective_cache` din Supabase (pentru a nu degrada rezultatele globale generate de Gemini 2.5 Flash; eventual adăugăm metadată opțională `model_tier`).

### 5.7 `Cosmos` (`Astronomy`) & Granițe Stricte de Confidențialitate

- **`Cosmos`:** `AstronomyService` / `CAstronomy` + `SGP4Propagator` + `OpenWeatherMap` livrează fapte exacte (scor cer, faza Lunii, planete vizibile, treceri ISS, indice Kp) în JSON-ul briefing-ului de seară/noapte. Modelul integrează faptele într-o singură propoziție naturală (zero risc de halucinație orbitală).
- **`Loreen Veil` (Visual Privacy Shield):** Când `isLoreenVeilActiveForTagdos` sau `isLoreenVeilActiveForNotes` sunt active (în special cu `loreenVeilRequireBiometricsForPeek == true`), conținutul protejat este **mascat / omis din `wearable_digest`**, din previzualizările `Smart Briefing` și din snippet-urile `Semantic Vault Recall` până la autorizarea explicită a utilizatorului.

---

## 6. Distribuție, Aliniere la `Storage Modes`, SQL Schema & Compliance

### 6.1 Distribuție Hibridă (Varianta A — Supabase Free Default + HuggingFace Pinned, cu Scalare Varianta C / R2)

Pentru a evita orice infrastructură nouă astăzi (rămânând pe proiectul default **`akkfouifxztnfwwiclwg` — Supabase Free**) și a păstra compatibilitatea nativă cu **`Mode 0 (Local-Only)`** și **`Mode 3 (BYOC)`** (vezi [`Orbit_Private_Infrastructure_And_BYOC_Architecture_2026.md`](file:///Users/mihai/Source/Daily/Docs/Planning/Orbit_Private_Infrastructure_And_BYOC_Architecture_2026.md)):

1. **Bucket public read-only `orbit-ai-artifacts` în Supabase (`<= 45 MiB/fișier`, `< 60 MB` total):** Găzduiește strict artefactele compacte proprietare: `orbit-core-v1-2b.lora.gguf` (`~25–30 MB`), `gbnf_bundle.json` (`~20 KB`) și **`manifest.v1.json` (`~3 KB`)** — accesibil public read-only fără login/JWT, astfel încât și clienții `Mode 0 (Local-Only)` / `Mode 3 (BYOC)` pot descărca și verifica manifestul (maxim `1×/24h` sau la deschiderea AI Settings).
2. **Modele mari open-weight pe HuggingFace CDN (Pinned Commit SHA + `SHA-256`):** `base_model` (`1.5–2.9 GB`), `e5-small` (`~115 MB`) și opțional `mmproj` (`~300–550 MB`) nu ating niciodată cotele Supabase Storage/Egress (`50 MB/fișier`, `1 GB` storage, `5 GB/lună` egress pe Free).
3. **Cale de scalare zero-code (Varianta C / `Cloudflare R2` / `Supabase Pro`):** Dacă un LoRA `4B` depășește `45 MB` sau dacă traficul public crește la lansarea în store-uri, artefactele se mută într-un repo HuggingFace propriu (`intellidream/orbit-ai`), GitHub Releases sau Cloudflare R2, cu un simplu `UPDATE` de `download_url` + `sha256` în manifest — **zero update de aplicație**.
4. **Supabase Control Plane (opțional pentru `Mode 1` / `Mode 2`):** O singură migrație SQL aditivă (`supabase/migrations/202612XX_orbit_local_ai_control_plane.sql`), reutilizând trigger-ul `public.trg_fn_touch_updated_at_utc()`, RLS InitPlan-safe `(SELECT auth.uid())`, **ZERO `supabase_realtime`** și **ZERO `pgvector`**:

```sql
-- 1. Public read-only bucket for compact Orbit-owned AI artifacts (<= 45 MiB per file, Free-tier safe)
INSERT INTO storage.buckets (id, name, public, file_size_limit)
VALUES ('orbit-ai-artifacts', 'orbit-ai-artifacts', true, 47185920)
ON CONFLICT (id) DO UPDATE SET
    public = EXCLUDED.public,
    file_size_limit = EXCLUDED.file_size_limit;

DROP POLICY IF EXISTS "Public read orbit-ai-artifacts" ON storage.objects;
CREATE POLICY "Public read orbit-ai-artifacts"
    ON storage.objects FOR SELECT
    TO anon, authenticated
    USING (bucket_id = 'orbit-ai-artifacts');

-- Writes remain restricted to service_role (publish script only; zero client uploads)

-- 2. Dynamic manifest & kill-switch for Mode 1 / Mode 2 (mirrors manifest.v1.json)
CREATE TABLE IF NOT EXISTS public.ai_model_manifests (
    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    artifact_key text NOT NULL,              -- e.g. 'base_qwen35_2b_q4', 'lora_orbit_core_2b', 'emb_e5_small_q8', 'mmproj_qwen35_2b', 'gbnf_bundle'
    artifact_type text NOT NULL
        CHECK (artifact_type IN ('base_model', 'lora_adapter', 'embedding_model', 'vision_mmproj', 'gbnf_bundle')),
    version text NOT NULL,
    compatible_base_key text,
    target_tier text NOT NULL
        CHECK (target_tier IN ('tier0_low', 'tier1_mobile', 'tier2_desktop', 'all')),
    chat_template_id text NOT NULL DEFAULT 'qwen35_nothink',
    download_url text NOT NULL,              -- Pinned HuggingFace CDN / orbit-ai-artifacts / future Varianta C or R2
    size_bytes bigint NOT NULL CHECK (size_bytes > 0),
    sha256 text NOT NULL CHECK (char_length(sha256) = 64),
    min_ram_gb integer NOT NULL DEFAULT 6,
    min_app_version text NOT NULL,
    is_active boolean NOT NULL DEFAULT true, -- Instant kill-switch
    release_notes text,
    created_at timestamptz NOT NULL DEFAULT timezone('utc'::text, now()),
    updated_at timestamptz NOT NULL DEFAULT timezone('utc'::text, now()),
    UNIQUE (artifact_key, version)
);

DROP TRIGGER IF EXISTS trg_touch_ai_model_manifests_updated_at ON public.ai_model_manifests;
CREATE TRIGGER trg_touch_ai_model_manifests_updated_at
    BEFORE INSERT OR UPDATE ON public.ai_model_manifests
    FOR EACH ROW EXECUTE FUNCTION public.trg_fn_touch_updated_at_utc();

ALTER TABLE public.ai_model_manifests ENABLE ROW LEVEL SECURITY;

DROP POLICY IF EXISTS "Authenticated users can select ai_model_manifests" ON public.ai_model_manifests;
CREATE POLICY "Authenticated users can select ai_model_manifests"
    ON public.ai_model_manifests FOR SELECT
    TO authenticated
    USING (true);

-- 3. Additive compact wearable digest on existing public.daily_smart_summaries
ALTER TABLE public.daily_smart_summaries
    ADD COLUMN IF NOT EXISTS wearable_digest jsonb DEFAULT NULL;

DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint WHERE conname = 'chk_daily_smart_summaries_wearable_digest_bytes'
    ) THEN
        ALTER TABLE public.daily_smart_summaries
            ADD CONSTRAINT chk_daily_smart_summaries_wearable_digest_bytes
            CHECK (wearable_digest IS NULL OR octet_length(wearable_digest::text) <= 700);
    END IF;
END $$;

CREATE INDEX IF NOT EXISTS idx_daily_smart_summaries_user_updated_desc
    ON public.daily_smart_summaries (user_id, updated_at DESC);
```

### 6.2 Conformitate App Store, Google Play & Reguli Platformă

- **Apple Guideline 2.5.2 (Cod executabil):** Runtime-ul C++ (`llama.cpp`, `sqlite3`, `sqlite-vec`) este compilat static în `OrbitAI.xcframework`. Se descarcă exclusiv **asset-uri de date** (`.gguf`, `.lora`, `.gbnf`).
- **Apple Guideline 2.4.2 (Power / Thermal):** Download **strict opt-in**, implicit **Wi-Fi only**, cu progres, pauză/reluare (HTTP `Range`), verificare `SHA-256` înainte de load, buton **Delete All Models** în Settings și oprire automată la `ProcessInfo.thermalState >= .serious`.
- **macOS App Sandbox & Signing:** Păstrăm [`MacOS/Daily/Daily.entitlements`](file:///Users/mihai/Source/Daily/MacOS/Daily/Daily.entitlements) (`com.apple.security.app-sandbox = true`, `7LZ9ZT2Z5B.group.com.intellidream.daily`), zero ad-hoc signing (`Apple Development`, Team `7LZ9ZT2Z5B`), stocare în containerul sandboxed `Application Support/OrbitAI/Models/` cu `NSURLIsExcludedFromBackupKey = true`.
- **iOS Entitlements:** Adăugăm `com.apple.developer.kernel.increased-memory-limit = true` în [`iOS/Daily/Daily.entitlements`](file:///Users/mihai/Source/Daily/iOS/Daily/Daily.entitlements) (și în profilul de provisioning Bundle ID).
- **Android:** Stocare exclusiv în `context.noBackupFilesDir/orbit_ai/`, descărcare prin `WorkManager` cu constrângere `NetworkType.UNMETERED` (implicit Wi-Fi).
- **Windows 11:** MSIX dual `win-x64` / `win-arm64`; modele în `%LocalAppData%\Daily.WinUI\OrbitAI\Models\`.

---

## 7. Guardrails de Producție (Memorie, Termice, Baterie & Securitate)

1. **Idle Memory Unload Policy:**
   - **iOS / Android:** Descarcă greutățile LLM după **180 secunde** de inactivitate (sau imediat la `applicationDidEnterBackground` / `didReceiveMemoryWarning` / `onTrimMemory(TRIM_MEMORY_RUNNING_LOW)`). Encoder-ul `e5-small` (`~150 MB`) poate rămâne rezident în sesiunea activă și se eliberează la `TRIM_MEMORY_BACKGROUND`.
   - **macOS / Windows 11:** Politică LRU — LLM rezident în RAM timp de **15 minute** după ultimul apel (descărcat imediat sub presiune de memorie OS).
   - **`mmproj` (Vision):** Încărcat strict on-demand per imagine și **descărcat imediat** la finalul apelului.
2. **Protecție Termică, Baterie & Frame Pacing `120Hz`:**
   - Baterie `< 15%` (neîncărcat) sau stare termică ridicată (`.serious`/`.critical` pe Apple, `THERMAL_STATUS_SEVERE`+ pe Android) → comutare instantanee și silențioasă pe **Tier 4 Deterministic (`<10 ms`)**.
   - Pe Android, thread-ul nativ de inferență rulează la `THREAD_PRIORITY_BACKGROUND` / `Process.THREAD_PRIORITY_LESS_FAVORABLE` pentru a proteja 100% scroll-ul Compose la **120Hz**.
3. **Anulare Cooperativă (`Cancel Handle`):** Toate apelurile de streaming primesc `cancel_flag` legat de `Task.isCancelled` (Swift), `CoroutineContext.isActive` (Kotlin) și `CancellationToken` (C#), oprind inferența între tokeni (`<50 ms`).
4. **Integritate & Apărare la Prompt Injection:**
   - Orice fișier descărcat este verificat **SHA-256** într-un fișier `.part` înainte de rename atomic;
   - Textul provenit din surse externe nesigure (pagini web `Prism`, fluxuri `RSS`, `orbit_drops`) este delimitat strict în blocuri de date și **nu** poate executa niciodată mutații automate în `SmartLedger`, `TagDoS` sau `Habits` fără confirmarea umană **1-tap** din preview.

---

## 8. Roadmap Detaliat de Implementare (6 Faze) & Porți de Verificare

| Fază | Durată | Obiectiv Principal | Livrabile Concrete | Exit Criteria & Verificare |
| :--- | :---: | :--- | :--- | :--- |
| **Faza 0** | Săpt. 1 | `AISpec/`, Gramatici & Benchmark real pe **M3 Max 96 GB** | `AISpec/` (JSON Schemas, `.gbnf`, prompts, `generate_contracts.js`), 150 teste golden în `AISpec/eval_fixtures/`, benchmark A/B `Qwen3.5-2B` vs `Gemma 4 E2B` (non-thinking) via `llama-cli`. | Model de bază ales pe date măsurate; 100% din cele 4 gramatici `.gbnf` validează fără erori; 0% `<think>` leaks. |
| **Faza 1** | Săpt. 2–3 | Nucleul unic `liborbit_ai` (C ABI) & Pilot **macOS** | `OrbitAI/native/` + `OrbitAI.xcframework` (Metal, KV `q8_0`, Prefix KV Cache, GBNF, LoRA, static `sqlite-vec`+`FTS5`), target `OrbitAI` + `actor OrbitAIEngine` în `DailyCore`, înlocuire stub [`SleepAICoachCard.swift`](file:///Users/mihai/Source/Daily/MacOS/Daily/Views/Health/SleepAICoachCard.swift) + conectare [`SmartBriefingService.swift`](file:///Users/mihai/Source/Daily/DailyCore/Sources/DailyCore/Services/SmartBriefingService.swift). | `xcodebuild -project MacOS/Daily.xcodeproj -scheme Daily -configuration Debug -destination 'platform=macOS' build`, zero prompturi Keychain, `swift test --package-path DailyCore`, `TTFT < 450 ms` pe Mac. |
| **Faza 2** | Săpt. 4 | Fine-Tuning `orbit-core-v1.lora`, **Supabase Control Plane** & HF Pinned | Dataset 6.000–8.000 ex. filtrat AST + antrenare `mlx-lm` pe M3 Max (`2B`, opțional `4B`) + `convert_lora_to_gguf`, bucket Supabase `orbit-ai-artifacts` (`<= 45 MiB/fișier`) + `manifest.v1.json` + migrație Supabase (`ai_model_manifests` + `wearable_digest`) + URL-uri pinned HuggingFace (`SHA-256`), UI **Orbit AI Settings** (Liquid Glass & LCARS). | `>= 95%` pe cele 150 teste golden; `>= 50%` reducere tokeni system prompt; download Range + SHA-256 + hot-load LoRA funcțional (fallback Varianta C dacă LoRA `4B > 45 MB`). |
| **Faza 3** | Săpt. 5–6 | Rollout complet **macOS & iOS** (`SimulaPhone`/`SimulaDuo` → **`Schmitz`**) | `OmniCaptureService` (`⌘K` macOS, iOS, procesare coadă `DailyShare`), `PrismCoPilotService` (chunking + handshake hibernare `WKWebView` + respectare `Prism Local-Only`), `NewsPerspectiveService` local RO/nișă, `increased-memory-limit` pe iOS. | Zero crash-uri Jetsam în stress-test (8 tab-uri Prism + Co-Pilot + background/memory warning); verificare live pe **iPhone fizic (`Schmitz`)** (`TTFT < 1.5s`, temperatură stabilă). |
| **Faza 4** | Săpt. 7 | Convergența **Windows 11 (`WinUI 3` ARM64 & x64)** *(confirmat `orbit_ai.dll`)* | `orbit_ai.dll` dual `win-arm64`/`win-x64` P/Invoke în spatele `AIManager` (păstrând `PhiSilicaNpuEngine`), `ModelDownloadManager` pe manifest/HF pinned/SHA-256/LoRA, unificare `SmartBriefingPromptBuilder` + `PrismService` + `NewsPerspectiveService` + `OmniCapture` + `Sleep/Readiness Coach`. | `git push` → `prlctl exec "Windows 11"` pull & `dotnet build -c Debug -p:Platform=ARM64`; verificare live Taskbar Flyout & confirmare că `Daily.WidgetsHost.exe` nu referențiază `orbit_ai.dll`. |
| **Faza 5** | Săpt. 8–9 | **Android & Foldables** (`:core-ai` NDK/JNI → Emulator, **`Trapper`**, **`RADAR`**, **S25 Edge**) | Modul nou `:core-ai` (`arm64-v8a`, Vulkan + KleidiAI), binding JNI, `WorkManager` download Wi-Fi în `noBackupFilesDir`, conectare `SmartBriefingRepository`, `PrismRepository`, `NewsRepository`, `Sleep/Readiness Coach`, `OmniCapture`, Dual-Pane Foldable (stânga `0–1 ms`, dreapta AI). | Verificare emulator `Medium_Phone_API_36.1` + deploy live `adb` pe **Pixel 9 Pro (`Trapper`)**, **Galaxy Z Fold 8 (`RADAR`)** și **S25 Edge**; scroll 120Hz neatins. |
| **Faza 6** | Săpt. 10–11 | **Memorie Semantică (`sqlite-vec`)**, **Vision (`mmproj`)** & **Wearable Digest** | Indexer incremental `e5-small` → `orbit_semantic_index.sqlite` (RRF `sqlite-vec` + `FTS5`, respectând `prism_folders`, `Trash` și `Loreen Veil`), `mmproj` lazy-load în `Prism Photo Viewer`, `wearable_digest` (`<= 650 B`, TTL 15 min) pe **watchOS**, **Wear OS**, **Zepp OS**, **HarmonyOS**, documentare finală în `Docs/Features/`. | `watchOS` simulator + **Apple Watch Ultra 2** (`devicectl`); **Wear OS** obligatoriu `./gradlew assembleRelease` (R8) pe **Pixel Watch 5** / **OnePlus Watch 3**; zero egress vectori în Supabase. |

---

## 9. Directive Non-Negociabile pentru Agenții de Coding & Decizii Confirmate

### 9.1 Cele 8 Reguli Non-Negociabile

1. **ZERO modele mari (`> 45 MB`) în App Bundles sau Supabase Storage:** Doar artefactele mici proprietare (`orbit-core-2b.lora` ~25–30 MB, `gbnf_bundle.json`, `manifest.v1.json`) pot locui în bucket-ul public read-only `orbit-ai-artifacts` (`<= 45 MiB/fișier`). Modelele de bază (`1.5–2.9 GB`), `e5-small` (`~115 MB`) și `mmproj` se descarcă exclusiv din URL-uri externe pinned (`HuggingFace CDN` / viitor `Varianta C` / `Cloudflare R2`) declarate în manifest, cu verificare obligatorie `SHA-256`.
2. **ZERO vectori în Supabase:** `orbit_semantic_index.sqlite` (`sqlite-vec` + `FTS5`) este 100% local per dispozitiv. Nu adăuga `pgvector` pentru note personale și nu sincroniza embeddings.
3. **ZERO inferență în Wearables, Widgets și `DailyShare`:** `watchOS`, `Wear OS`, `Zepp OS`, `HarmonyOS`, `DailyWidgets`, `DailyShare` și `Daily.WidgetsHost.exe` nu linkează și nu încarcă niciodată `liborbit_ai`.
4. **AST Validation Gate obligatoriu:** Nicio ieșire a modelului local nu scrie direct în `SmartLedger`, `TagDoS` sau `Habits` fără trecere prin parser-ul determinist nativ (`SmartLedgerParser` cu `/100` pe `isScaled`, `TagdosParser`, validator `HabitType`) și confirmare UI 1-tap.
5. **Respectarea strictă a `Loreen Veil` & `Prism Local-Only`:** Datele mascate prin `Loreen Veil` (cu `requireBiometricsForPeek`) nu se expun în clar în `wearable_digest` sau snippet-urile AI; când `Prism Local-Only` e activ, escaladarea Cloud Gemini este interzisă.
6. **Non-Thinking enforcement pe GBNF:** Toate apelurile structurate impun `enable_thinking = false` pentru a preveni conflictele `<think>` cu gramaticile JSON.
7. **Non-blocking UI & Lifecycle Unload:** Inferența rulează strict off-main-thread cu anulare cooperativă, `180s` idle unload pe mobil (`15 min` pe desktop) și downgrade silențios la Tier 4 Deterministic sub presiune termică / baterie `< 15%`.
8. **Single Source of Truth (`AISpec/`):** Schemele JSON, gramaticile `.gbnf`, prompt-urile și testele golden se mențin exclusiv în `AISpec/` și se generează/sincronizează către Swift, Kotlin și C#.

### 9.2 Decizii Strategice Confirmate (Locked-In — 23 Decembrie 2026)

| # | Decizie Strategică | Opțiune Aleasă | Status |
| :--- | :--- | :--- | :---: |
| **1** | **Distribuție modele & manifest** | **Varianta A** pe proiectul default **`akkfouifxztnfwwiclwg` (Supabase Free acum → Pro ulterior)**: `ai_model_manifests` + bucket public read-only `orbit-ai-artifacts` (`<= 45 MiB/fișier`, `< 60 MB` total: `orbit-core-2b.lora`, `gbnf_bundle.json`, `manifest.v1.json`) + modelele mari open-weight pe **HuggingFace CDN (pinned commit + `SHA-256`)**. Cale zero-code către **Varianta C** (repo HF propriu `intellidream/orbit-ai` / GitHub Releases) sau **Cloudflare R2** prin `UPDATE` de URL în manifest. | **Confirmat** |
| **2** | **Politica de limbă AI** | **`Omni-Capture`**: înțelege nativ **RO / EN / Romgleză**. Module narative (`Smart Briefing`, `Sleep/Readiness Coach`, `Prism Co-Pilot`): selector în Settings **`Auto / English / Română`**, cu default **`English`** (păstrând moneda `"Lei"`). | **Confirmat** |
| **3** | **Convergența Windows 11 (`WinUI 3`)** | Unificare peste nucleul unic C ABI **`orbit_ai.dll`** (`win-x64` / `win-arm64`) prin P/Invoke în spatele `AIManager` în Faza 4, păstrând [`PhiSilicaNpuEngine`](file:///Users/mihai/Source/Daily/WinUI/Daily.WinUI/Services/PhiSilicaNpuEngine.cs) ca fallback opțional zero-download și `Daily.WidgetsHost.exe` 100% izolat (ZERO-AI). | **Confirmat** |
| **4** | **Ordinea de execuție** | Pornim riguros cu **Faza 0** (`AISpec/`, cele 4 gramatici `.gbnf`, 150 teste golden și benchmark empiric `Qwen3.5-2B` vs `Gemma 4 E2B` non-thinking pe M3 Max 96 GB), **după** finalizarea și comiterea acestui document + confirmarea finală pentru pornirea Fazei 0. | **Confirmat** |
