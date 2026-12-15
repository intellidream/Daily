# Orbit Smokes — Audit Matematic Forensic, Psihologie Dual-Mode (Reducing vs. Quitting) & Arhitectură Premium (2026)

> **Versiune:** 1.0 (Forensic Math Audit & Cessation Product Blueprint)  
> **Data:** Decembrie 2026  
> **Brand Ecosistem:** **Orbit** (`Daily` codebase)  
> **Domeniu:** `Habits / Smokes` (Tobacco Harm Reduction & Smoking Cessation)  
> **Referințe Interne:** [iOS_Habits.md](file:///Users/mihai/Source/Daily/Docs/Features/iOS_Habits.md), [CrossPlatform_Widget_Smokes_Sync_And_Android_Glance_Performance_2026.md](file:///Users/mihai/Source/Daily/Docs/Features/CrossPlatform_Widget_Smokes_Sync_And_Android_Glance_Performance_2026.md), [habits_rpc_functions.sql](file:///Users/mihai/Source/Daily/supabase/migrations/habits_rpc_functions.sql)

---

## 1. Executive Summary (Verdict Brutal de Onest)

Modulul **Smokes** are o estetică puternică (silueta anatomică a plămânilor în `SmokesLungsGaugeView`, pacing badge pe ceasuri, protocolul 4D și `Physiological Sigh`), însă auditul codului real pe toate cele 6 platforme scoate la iveală două probleme majore care blochează productizarea:

1. **Inversare Psihologică:** Deși intenția este reducerea/renunțarea, interfața actuală este construită ca un **contor de fumat** — butoanele dominante pe ecran și pe toate widget-urile de Home Screen sunt `+Cig / +Heat / +Rol / +Cgr` cu multiplicator **`1x / 2x / 3x / 5x`** deasupra, în timp ce o zi cu `0` țigări arată **gri stins** pe heatmap (identic cu lipsa datelor), iar fumatul a 1–9 țigări strălucește **verde mint (#00FFB2)**! În plus, nu există un **Quitting Mode** dedicat, iar rezistența la pofte (*cravings defeated*) nu este salvată nicăieri.
2. **21 de Bug-uri Matematice & Inconsistențe Cross-Platform:** Un utilizator care își deschide aplicația pe iPhone, Android, Windows și ceas vede **5 prețuri diferite per țigară**, **4 baseline-uri implicite diferite (`0`, `15`, `20`, `40`)**, economii fantomă de `+821.50 RON` din prima zi (`now - 30d`), bare inversate pe Windows (verde când fumezi peste limită!), plămâni roșu-închis pe Android la 75% consum, și `"0s"` afișat pe widget-uri fix când ai `0` țigări azi!

**Obiectivul acestei analize:** Să reparăm integral matematica într-o **specificație canonică unică**, să separăm clar **Reducing Mode** de **Quitting Mode** și să transformăm `Craving SOS` + dovezile biometrice din Orbit (`RHR`, `HRV`, `Sleep`) într-un avantaj competitiv unic față de *Smoke Free*, *Kwit*, *QuitNow* și *Flamy*.

---

## 2. Audit Matematic & Forensic Complet (Verificat Linie cu Linie în Cod)

### 2.1 Problema Fundamentală de Model: Confuzia `Baseline` vs. `Daily Target`

În baza de date există un singur câmp: `user_preferences.smokes_baseline` (oglindit parțial în `habits_goals.target_value`). Aplicația îl folosește simultan în **două sensuri contradictorii**:
- **Sensul A (Pre-Quit Baseline):** Câte țigări fumai *înainte* să reduci/renunți (pentru `Money Saved`, `Cigs Avoided`, `Life Regained`).
- **Sensul B (Current Daily Limit):** Plafonul zilnic maxim pe care încerci să nu-l depășești *astăzi* (pentru inelul de progres, heatmap și avertismente).

**Consecință matematică fatală:** Dacă un utilizator pornește de la `20/zi` și după o lună își scade limita zilnică la `10/zi` (sau `0/zi` când se lasă), **toate economiile sale istorice, țigările evitate și orele de viață câștigate se prăbușesc retroactiv spre `0`!**

### 2.2 Inventarul Complet al Celor 21 de Bug-uri & Inconsistențe Găsite în Cod

| # | Severitate | Platformă(e) | Fișier & Linie | Bug / Formulă Greșită & Impact Concret |
| :--- | :--- | :--- | :--- | :--- |
| **1** | **CRITICAL** | iOS, macOS, Android | `HabitModels.swift:767`, `HabitModels.kt:394`, `HabitsService.swift:590-599` | **Economii fantomă de 30 zile & otrăvire DB:** `quitStartDate` are default `now - 30 days`. Un cont nou vede instant ~`+821.50 RON` și `113h 40m` viață câștigată. Când iOS/macOS salvează *orice* setare Smokes, scrie acest `now - 30d` fals în Supabase `user_preferences.smokes_quit_date`! |
| **2** | **CRITICAL** | WinUI | `HabitsWidgetControl.xaml.cs:1118` | **Culori inversate pe graficul de 7 zile:** `val >= GoalValue ? "#FF4CAF50" : "#FFF44336"` — pentru Smokes, depășirea limitei devine **VERDE**, iar fumatul sub limită devine **ROȘU**! |
| **3** | **CRITICAL** | Android | `SmokesLungsGaugeView.kt:105-106` | **Bug de unitate RGB (0–255 vs 0–1):** `(125f - t * (125f - 0.44f)) / 255f` și `(142f - t * (142f - 0.42f)) / 255f`. La `ratio = 0.75`, culoarea plămânilor devine `(0.47, 0.0017, 0.0016)` (**roșu-sângeriu închis**), apoi sare brusc la `0.7501` în gri! |
| **4** | **HIGH** | SQL RPC, Toate | `supabase/migrations/habits_rpc_functions.sql:25,32,77,83,93,103` | **UTC vs local + ziua 1 parțială + reînviere ștergeri:** RPC-urile grupează `logged_at AT TIME ZONE 'UTC'` și folosesc `CURRENT_DATE` (UTC). Pentru România (UTC+2/3), țigările între `00:00–02:59` apar pe *ieri* în heatmap/7-day și pe *azi* în gauge. În plus, `logged_at >= p_since_date` taie dimineața zilei 1 în timp ce `+ 1` numără o zi întreagă; dacă ștergi toate logurile unei zile din `habits_logs`, `NOT EXISTS` reînvie vechiul total din `habits_daily_summaries`! |
| **5** | **HIGH** | Toate | `WidgetDataCoordinator.swift:1608`, `DesktopSmokesWidgetView.xaml.cs:122`, `WatchHabitStore.swift:117`, `WatchSessionManager.kt:492`, `UserPreferences.cs:53` | **5 prețuri diferite & monede hardcodate:** `1.25 Lei` (widget iOS/macOS), `1.325 RON/Lei` (DailyCore/Android/Ceasuri), `1.35 Lei` (WinUI Desktop Widget), `0 USD` (SQL/WinUI default). Widget-urile și ceasurile ignoră `smokes_pack_cost`, `smokes_pack_size` și `smokes_currency`. |
| **6** | **HIGH** | Toate | `HabitsService.swift:1601-1616`, `HabitsRepository.kt:686-695`, `HabitHistoryAndHeatmapView.swift:354` | **Heatmap-ul recompensează fumatul vs. abstinența & crapă la `baseline = 0`:** `0` țigări este **gri neutru** (`level 0`), identic cu lipsa datelor, iar `1–49%` din limită este **Verde Mint** (`level 1`). Mai grav: dacă `baseline == 0`, `sRatio = 0` (`HabitsService.swift:1601`), astfel că **25 de țigări fumate cu limită 0 apar ca Level 1 VERDE!** |
| **7** | **HIGH** | DailyCore (iOS/macOS) | `HabitsService.swift:516-527` | **Race condition la ștergere:** `deleteLog()` apelează `fetchSmokesFinancials()` *înainte* ca `update(["is_deleted": true])` să fie trimis la Supabase, întorcând totaluri vechi din RPC. |
| **8** | **HIGH** | Android | `HabitsRepository.kt:317-325` | **`Instant.parse()` eșuează pe formatul Postgres `+00:00`:** Aruncă excepție silențioasă și lasă `quitStartDate` blocat pe `now - 30d`. |
| **9** | **HIGH** | Android | `HabitsRepository.kt:556-609,728-761` | **RPC financiar stale & off-by-one:** `logSmokeAndPersist`/`deleteLog` nu reîmprospătează `_remoteSmokesFinancials` (care are prioritate peste calculul local); `deleteLog` actualizează doar ziua curentă; fallback-ul local omite `+ 1` față de iOS/SQL. |
| **10** | **HIGH** | Wear OS | `Smokes7DaysInlineCard.kt:94-98` | **Media săptămânală exclude zilele fără fum:** Împarte la `buckets.count { it.total > 0 }`. O zi cu 10 țigări + 6 zile fără fum afișează `10.0 /zi` în loc de `1.4 /zi`! |
| **11** | **HIGH** | Toate | `FeaturesSettingsSection.swift`, `SettingsScreen.kt`, `HabitsDetailPage.xaml` | **Setări lipsă în UI:** `smokes_quit_date` și `smokes_currency` nu pot fi editate în **nicio** aplicație nativă. Pe Android lipsește **complet** UI-ul de setări Smokes (`updateSmokesSettings` e cod neapelat). |
| **12** | **HIGH** | iOS, macOS, Android Widgets | `WidgetSharedComponents.swift:198`, `WidgetVisualGraphics.kt:98` | **Afișează `"0s"` când nu ai fumat azi:** `formatCompactTimeAgo(nil)` returnează `"0s"`, dând impresia că tocmai ai stins țigara acum 0 secunde! |
| **13** | **MEDIUM** | watchOS, Wear OS | `WatchCustomSmokeSheet.swift:129-151`, `WatchSessionManager.kt:410-449,491`, `WatchHabitStore.swift:158-206` | **Bug-uri la miezul nopții & logare retroactivă:** Un log `-1h` la `00:15` corupe totalul și bucket-ul zilei curente pe ambele ceasuri; watchOS inserează la index `0` fără sortare (stricând `lastSmokeDate`) și nu verifică `cached_habits_date` la cold boot; Wear OS citește `KEY_SMOKES_TOTAL` la bani fără check de dată. |
| **14** | **MEDIUM** | Toate | `SmokesLungsGaugeView.swift`, `HabitsDetailPage.xaml.cs:627`, `SmokesView.swift:55`, `SmokesScreen.kt:144` | **7 seturi diferite de praguri de culoare & direcții opuse de umplere:** watchOS golește inelul (`remaining/baseline`), toate celelalte platforme îl umplu. Pragurile diferă între iOS/Android (`0/0.6/1.0`), Widgets (`0/0.4/0.75/1.0`), iOS Dash (`0.8/1.0`), Android Dash (`1.0`), WinUI Detail (`0.265/0.5` — bug copy-paste din `StartWidth = 0.265`!), WinUI Widget (`0.5/0.9`), watchOS (`0/0.5/1.0`), Wear OS (`0.75/1.0`). |
| **15** | **MEDIUM** | Toate | `WatchHabitStore.swift:60`, `SmokesComplicationService.kt:59`, `DesktopSmokesWidgetView.xaml.cs:100`, `HabitModels.swift:768` | **4 valori implicite conflictuale de baseline:** `0` (SQL/WinUI model), `15` (WearOS Complication), `20` (iOS/macOS/Android/WinUI Detail), `40` (watchOS, WearOS main, WinUI Desktop Widget). |
| **16** | **MEDIUM** | iOS, macOS, Android, Watches | `SmokesLungsGaugeView.swift:239-265`, `CravingPacingCard.kt:59`, `CravingPacingBadge.swift:11` | **Amnezie de miez de noapte & timer inconsistent:** La `00:01` după o țigară la `23:55`, afișează `"Smoke-Free Today!"`; la 3 zile fără fum nu arată `"3d Xh"`. Mobilul scade `5/6/12m` durata fumatului; ceasurile și WinUI Desktop nu scad. WearOS devine verde la `1h`, watchOS la `2h`. `CravingPacingBadge` pe watchOS nu are timer live. |
| **17** | **MEDIUM** | Android | `HabitsRepository.kt:774` | **Cheie JSON greșită pentru `lastSmokeType`:** Citește `"preset"` în loc de `"type"`, întorcând stringul JSON brut `{"type":"..."}`. |
| **18** | **MEDIUM** | WinUI | `LungsControl.cs:292-302` | **Gradient inversat la plămâni:** Rozul este la `Offset=0` (jos) și negrul de gudron la `Offset=1` (sus), contrazicând chiar comentariul din cod pentru decuparea bottom-up. |
| **19** | **MEDIUM** | Wear OS | `BreathingStudioDialog.kt:74,248`, `PhysiologicalSighDialog.kt:167` | **Bug-uri în exercițiul de respirație:** În `BOX_BREATHING`, faza `HOLD` post-expir expandează cercul la `0.95f` ca la inhalare; în `PhysiologicalSighDialog`, diametrul `(90 * discScale).dp` sare brusc fără animație. |
| **20** | **MEDIUM** | watchOS, Wear OS, WinUI Desktop | `WatchHabitStore.swift:200`, `SmokesScreen.kt:124,161,457`, `DesktopSmokesWidgetView.xaml.cs:97` | **Rolled și Cigarillo colapsate în Cigarette:** Sunt numărate și afișate ca `"Cigarette"` (deși ceasurile au dialog pentru ele). În `SmokesScreen.kt:124,537` apare și `contains("Heated")` case-sensitive. |
| **21** | **LOW** | DailyCore, WinUI, watchOS | `HabitsService.swift:114-116,796`, `HabitsDetailPage.xaml.cs:497`, `Smokes7DaysInlineSection.swift:78,83` | **Cod mort & scurgeri i18n:** `logSmoke(type:)` ignoră parametrul; `Set.suffix(1000)` aruncă tombstones aleatoriu; WinUI ignoră `daysTracked` din RPC; watchOS afișează `"Cheltuit"`/`"salvat"` în română într-un UI englez; `unit` variază (`"cigs"` / `"unit"` / `"items"`). |

---

## 3. Specificația Matematică Canonică (Unică pe Toate Platformele + SQL)

Pentru ca iOS, macOS, Android, WinUI, watchOS și Wear OS să afișeze **exact aceleași cifre la virgulă**, adoptăm o singură specificație matematică:

### 3.1 Separarea Configurației
- `pre_quit_baseline` (ex. `20/zi`): consumul istoric *înainte* de a începe reducerea/renunțarea. Nu scade când user-ul progresează!
- `daily_target` (ex. `10/zi` în Reducing, `0/zi` în Quitting): plafonul țintă actual pentru grafice și alerte.
- `quit_date_at` (`timestamptz`, **NULL explicit** până la onboarding sau prima activare — **niciodată `now - 30d`!**).
- `pack_cost`, `pack_size` ($\ge 1$), `currency` (propagate obligatoriu către toate widget-urile și ceasurile!).
- `last_smoke_at` (`timestamptz`): cel mai recent timestamp real de consum (`value > 0`), stocat în cache-ul rapid astfel încât să supraviețuiască trecerii peste miezul nopții.

### 3.2 Formule Canonice Unificate

1. **Economii și Țigări Evitate:**
   $$\text{CostPerUnit} = \frac{\text{pack\_cost}}{\max(1, \text{pack\_size})}$$
   - **În `Quitting Mode` (acumulare continuă pe oră, fără salt artificial la 00:00):**
     $$\text{Expected}_{\text{elapsed}} = \text{pre\_quit\_baseline} \times \frac{\max(0, t_{\text{now}} - t_{\text{quit}})}{86400\text{ s}}$$
     $$\text{CigsAvoided} = \max\left(0,\ \lfloor \text{Expected}_{\text{elapsed}} - \text{SlipsSinceQuit} \rfloor\right)$$
     *(Exemplu: la `20/zi` și `12h` de la renunțare, ai evitat `10` țigări chiar în prima zi — recompensă imediată, reală, fără fantome de 30 de zile!)*
   - **În `Reducing Mode` (pe zile cu tracking real, fără a fabrica economii pentru zile lipsă dinainte de instalare):**
     - `TodaySpent = TodaySmoked * CostPerUnit`
     - `TotalAvoided = max(0, (ActiveTrackedDays * pre_quit_baseline) - TotalSmokedSinceStart)` unde `ActiveTrackedDays` începe strict de la `first_smoke_tracking_at` (data configurării sau a primului log real), **excluzând** zilele anterioare instalării.
   - **Timp de Viață Câștigat (`LifeRegained`):**
     $$\text{MinutesRegained} = \text{CigsAvoided} \times 11\text{ min}$$
     *(Păstrăm estimarea conservatoare BMJ Shaw et al. = 11 min/țigară; opțional notăm în Guidance actualizarea UCL 2024 de ~20 min/țigară, dar în metrică rămânem conservatori și credibili).*

2. **Durata Smoke-Free (`TimeSmokeFree`):**
   - Calculată din `last_smoke_at` cross-day (nu doar `todaysSmokesLogs`!):
   - Dacă `elapsed < 24h`: format `"Xh Ym"` (sau `"Xm"`). Dacă `>= 24h`: **`"Xd Yh"`** (ex. `"3d 14h"`).
   - **Zero `"0s"` pe widget-uri:** Dacă `last_smoke_at == nil` (nicio țigară logată vreodată în tracking), afișăm `"Smoke-Free"` / `"Clean ✨"`, niciodată `"0s"`.
   - Eliminăm scăderea arbitrară de `5/6/12m` doar pe mobil — folosim `max(0, now - last_smoke_at)` unitar pe toate cele 6 platforme (sau aplicăm o constantă unică în `DailyCore`/shared, cu aceeași logică pe ceasuri și desktop).

3. **Scală Unică de Culori & Heatmap (0 Smokes = Victoria Supremă):**
   - **Heatmap (112 zile):**
     - **Fără date (înainte de `tracking_start_date`):** Gri neutru stins (`Level 0`).
     - **`0` țigări (`Smoke-Free Day`):** **Verde Radiant / Emerald (`#00FFB2`, Level 4 — cel mai luminos!)**.
     - `1 .. <= 50% din daily_target` (și `daily_target > 0`): Verde-Cyan (`#00E5FF`, Level 3).
     - `51% .. <= 100% din daily_target`: Galben/Chihlimbar (`#FFB800`, Level 2).
     - `> daily_target` (sau `> 0` când `daily_target == 0`): Roșu Coral (`#FF3B30`, Alert).
   - **Gauge / Inel (Reducing Mode):** Toate cele 6 platforme + widget-uri + ceasuri folosesc **direcția unică** (`0% → 100%` din `daily_target` consumat, iar `0` = inel curat verde/roz sănătos) și aceleași 4 praguri: `0` (Mint), `<= 0.5` (Cyan), `<= 1.0` (Amber), `> 1.0` (Red).
   - **Media pe 7 zile:** Se calculează identic peste tot: $\frac{\sum \text{smokes}}{7}$ (sau zilele scurse din fereastră incluzând zilele cu `0`!).

4. **Repararea SQL RPCs (`get_habits_consistency` & `get_smokes_financials`):**
   - Adăugare parametru `p_tz text DEFAULT 'UTC'` pentru grupare locală corectă.
   - Adăugare CTE `deleted_days` din `habits_logs` (`WHERE is_deleted = true`) sau filtrare corectă astfel încât ștergerea tuturor logurilor dintr-o zi să **nu** mai reînvie datele vechi din `habits_daily_summaries`.
   - Filtrare `value > 0` în totalurile de fumat pentru a permite salvarea evenimentelor `craving_resisted` (`value = 0`) în `habits_logs` fără a contamina numărul de țigări fumate!

---

## 4. Arhitectura Dual-Mode: `Reducing Mode` vs. `Quitting Mode`

### 4.1 Benchmark Competitiv (2025–2026)

| Feature Cheie | **Smoke Free** | **Kwit** | **QuitNow** | **Flamy** | **Orbit Smokes (Dual-Mode)** |
| :--- | :--- | :--- | :--- | :--- | :--- |
| **Moduri** | Quit only | Quit only | Quit only | Quit + Tapering | **Reducing (Tapering) + Quitting (Cessation)** |
| **Craving SOS** | Misiuni + timer | Carduri shake | Chat comunitate | Joculețe + respirație | **Physiological Sigh (existent) + Timer 3m + `+250ml Water` + `Beat Craving` log** |
| **Slip vs. Relapse** | Reset / Log | Reset | Reset | Log slip fără reset | **1-Tap Slip cu Trigger Tag fără a distruge moralul + Reset opțional** |
| **Dovezi Biometrice** | Timeline teoretic | Timeline teoretic | Timeline teoretic | Timeline teoretic | **Timeline WHO/CDC LIVE + Delta reală RHR / HRV / Sleep din ceas!** |
| **Smartwatch Native** | Slab / inexistent | Limitat | Nu | Bun pe Wear OS | **Native watchOS + Wear OS cu Complication + Breathing Studio** |

### 4.2 Designul Celor Două Moduri (Păstrând Simplitatea)

#### A. `Reducing Mode` (Tapering & Pacing Inteligent)
Ideal pentru utilizatorii care încă nu sunt gata de „Cold Turkey”, dar vor să taie consumul progresiv:
- **Hero:** Plămâni + Inel de buget (`8 / 15 left today`) + „Next Pacing Window” (ex. dacă ținta e `10/zi` în `16h` de veghe → interval țintă `1h 36m`; indicatorul devine verde după trecerea intervalului).
- **Plan de reducere opțional (Simplu):** Ex. `-1 țigară / săptămână` până la `0`, ajustând `daily_target` automat fără a strica `pre_quit_baseline`.
- **Anti-Friction Bias:** Păstrăm butoanele principale de log (`Cig`, `Heat`, `Rol`, `Cgr` — ideal utilizatorul își alege doar 1–2 tipuri pe care chiar le folosește!), dar **ascundem bara `1x / 2x / 3x / 5x`** din ecranul principal (disponibilă doar în sheet-ul `Custom / Retroactive`) și aducem un buton clar **`Craving SOS`** lângă acțiuni.

#### B. `Quitting Mode` (Smoke-Free First — Schimbare Completă de Centru de Greutate)
Când utilizatorul activează **Quitting Mode** (sau acceptă invitația automată după 24h fără fum):
1. **Hero Inversat:**
   - În centru: **Cronometru Live Smoke-Free** (`4d 11h 23m`) + **Plămâni Roz Sănătoși** + următorul milestone WHO/CDC cu bară de progres live (ex. `72h Bronchial Relaxation — 86%`).
   - Dedesubt, 3 pilule de victorie: **`+142.50 RON Saved` · `89 Avoided` · `12 Cravings Beat`**.
2. **Primary CTA (Mare, Liquid Glass Emerald/Cyan):**
   - **`Craving SOS — Beat the Urge`** (atât în aplicație, cât și **pe toate widget-urile de Home Screen, MenuBar/Flyout și Ceasuri!**).
3. **Secondary Discreet Action (`Log a Slip`):**
   - Un link discret sub zona principală (nu un buton roșu uriaș cu `5x`).
   - **Psihologia *Slip vs. Relapse* (prevenirea „Abstinence Violation Effect”):**
     - Când loghează o țigară în `Quitting Mode`, aplicația întreabă cu empatie într-un bottom-sheet rapid:
       - **`Just a Slip (1 cigarette — keep my journey)`** → înregistrează slip-ul (`1` log) și un **Trigger Tag** cu 1 tap (`Stress`, `Coffee`, `Social`, `Alcohol`, `Boredom`), actualizează cronometrul *Time Since Last*, dar **PĂSTREAZĂ** *Days in Recovery*, *Total Money Saved* și *Cravings Beat*!
       - **`Full Relapse (restart quit date)`** → arhivează încercarea anterioară ca lecție și resetează `quit_date_at` la `now` (sau trece în `Reducing Mode`).

---

## 5. Funcționalități Premium Specifice Orbit (Cu Simplitate Maximă)

1. **Live Clinical Recovery Timeline + Biometric Proof Moat (0 Egress):**
   - Conectăm reperele deja definite în `HabitsGuidance.swift:296+` (`20m`, `8h`, `24h`, `48h`, `72h`, `2w`, `1y`) la `timeSmokeFree` real → bife și procente live (`100% Unlocked`, `64%`).
   - **Exclusiv Orbit:** Lângă milestone-urile teoretice, o secțiune compactă **„Your Body's Real Proof”** calculată 100% local din `HealthDataService.historicalTrends`:
     - *Resting Heart Rate:* `74 bpm → 66 bpm (-8 bpm since quit)`
     - *HRV (Recovery):* `38 ms → 49 ms (+29%)`
     - *Sleep Quality:* `+14% Deep Sleep avg`
     *(Afișată doar dacă există ≥ 3 zile de date biometrice valide înainte și după `quit_date_at`).*
2. **Craving SOS Unificat (Mobile + Desktop + Watch):**
   - Repară bug-urile din `BreathingStudioDialog.kt` / `PhysiologicalSighDialog.kt` și aduce **Physiological Sigh** direct în `HabitGuidanceSheet` (folosind și eliminând starea moartă `breathScale` din `HabitGuidanceSheet.swift:15-16`).
   - Flux rapid de 60–180s cu 3 acțiuni integrate:
     1. *Breathe (Physiological Sigh — 47.5s)*;
     2. *Drink Cold Water (`+250 ml Water` logat direct în **Bubbles** cu 1 tap!)*;
     3. *Confirmare **`I Beat This Craving!`** → salvează un log `value = 0`, `metadata = {"event":"craving_resisted","trigger":"stress"}` + haptic de victorie.*
3. **Paritate Produse Moderne de Nicotină:**
   - Lângă `Cigarette`, `Heated (TEREA/HEETS)`, `Rolled`, `Cigarillo`, adăugăm **`Vape / E-Cig`** (sesiune/puffs) și **`Nicotine Pouch`**, dar în Onboarding utilizatorul bifează **doar produsele pe care le folosește** (1–2), păstrând grila ultra-curată!
4. **Savings Reward Target (Opțional, 1 câmp):**
   - Utilizatorul poate seta un obiectiv concret (ex. `AirPods Pro — 1,200 RON`), iar banii economisiți devin o bară de progres tangibilă.
5. **Monkey Pre-Emptive Nudge (Local, 0 Egress):**
   - Când `StressAnalysisResult.currentStressLevel == .high` în timp real (deja calculat local de Engine-ul de Stress), Monkey poate sugera discret: *„High autonomic stress detected — 1 Physiological Sigh beats the cigarette urge before it starts.”*

---

## 6. Arhitectură Tehnică, Schema & Guardrails Egress / Performanță

- **Compatibilitate deplină cu `habits_logs`:**
  - Evenimentele de rezistență la poftă și trigger-ele nu necesită tabele noi:
    - Slip / Smoke: `habit_type = "smokes"`, `value = 1`, `unit = "cigs"`, `metadata = {"type":"Cigarette","trigger":"coffee","mode":"quitting"}`.
    - Craving Defeated: `habit_type = "smokes"`, `value = 0`, `unit = "craving"`, `metadata = {"event":"craving_resisted","method":"sigh","trigger":"stress"}`.
  - **Guardrail critic:** `SUM(value)` rămâne exact numărul de țigări fumate (deoarece `value = 0`), iar în `get_habits_consistency` ajustăm `COUNT(*) FILTER (WHERE value > 0) AS log_count` pentru `habit_type = 'smokes'` astfel încât rezistența la pofte să nu apară ca o țigară fumată în statistici.
- **Zero Impact pe Egress & Realtime:**
  - Configurația Smokes (`mode`, `pre_quit_baseline`, `daily_target`, `quit_date_at`, `pack_cost`, `pack_size`, `currency`, `products`, `reward_goal`) se păstrează într-un singur obiect JSON compact în `habits_definitions` (vezi Analiza 3) cu fallback compatibil pe `user_preferences`.
  - Nu adăugăm canale noi Realtime și nu rulăm niciun job server-side pentru calculele biometrice sau milestone-uri (100% client-side pe datele deja cache-uite).

---

## 7. Roadmap Pragmatic pe Faze (Smokes)

1. **Faza P0 — Stop the Bleeding: Repararea Celor 21 de Bug-uri Matematice (1–1.5 săptămâni):**
   - Eliminarea default-ului `now - 30d` (nu mai otrăvim `user_preferences.smokes_quit_date`), separarea `pre_quit_baseline` vs `daily_target`.
   - Repararea culorilor inversate WinUI (`HabitsWidgetControl.xaml.cs:1118`), a bug-ului RGB din `SmokesLungsGaugeView.kt:105-106`, a gradientului `LungsControl.cs:292-302`, a `"0s"` din widget-uri, a mediei Wear OS, a parser-ului `+00:00` și a setărilor lipsă pe Android.
   - Propagarea reală a `pack_cost`, `pack_size`, `currency` și `last_smoke_at` cross-day pe widget-uri și ceasuri; repararea `p_tz` și soft-delete resurrection în RPC-urile SQL.
2. **Faza P1 — Dual Mode (`Reducing` vs. `Quitting`) & Craving SOS (2 săptămâni):**
   - Mode switcher + inversare UI în `Quitting Mode` (Smoke-Free timer + Craving SOS primar pe telefon, desktop și ceasuri + Slip vs. Relapse + Trigger tags).
   - Heatmap corect (`0 smokes = Mint Green`), `Physiological Sigh` pe mobil/desktop + salvare `craving_resisted` (`value = 0`) + cross-link `+250ml Water`.
3. **Faza P2 — Biometric Proof & Smart Coaching (1 săptămână):**
   - Milestone-uri WHO/CDC live + delta reală `RHR / HRV / Sleep` din `HealthDataService` + Savings Reward bar + Monkey stress nudge.
