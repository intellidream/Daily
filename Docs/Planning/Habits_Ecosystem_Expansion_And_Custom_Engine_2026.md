# Orbit Habits Ecosystem — Expansiune Strategică, Noi Obiceiuri & Motorul Generic Custom Habits (2026)

> **Versiune:** 1.0 (Ecosystem Architecture & Generic Engine Blueprint)  
> **Data:** Decembrie 2026  
> **Brand Ecosistem:** **Orbit** (`Daily` codebase)  
> **Domeniu:** `Habits Platform` (Multi-Habit Catalog + Generic Custom Engine + Biometric Correlations)  
> **Referințe Interne:** [Orbit_Market_Study_And_Competitive_Landscape_2026.md](file:///Users/mihai/Source/Daily/Docs/Planning/Orbit_Market_Study_And_Competitive_Landscape_2026.md), [Supabase_Storage_Egress_Logging_Analysis_2026-10-30.md](file:///Users/mihai/Source/Daily/Docs/Supabase_Storage_Egress_Logging_Analysis_2026-10-30.md), [Habits.md](file:///Users/mihai/Source/Daily/Docs/Features/Habits.md)

---

## 1. Executive Summary (Paradoxul Simplității vs. Extensibilitate)

Astăzi, modulul **Habits** din Orbit suportă exclusiv `water` (*Bubbles*) și `smokes` (*Smokes*). Această focalizare ne-a permis să construim experiențe tactile excelente, dar creează două limite comerciale majore:
1. **Ne-fumătorii pierd jumătate din modul:** Pentru ~70–80% dintre potențialii utilizatori, `Smokes` este irelevant (și ar trebui să poată fi ascuns cu un tap), lăsând în urmă doar un tracker de apă.
2. **Riscul de a deveni un „Notion cu 100 de checkbox-uri”:** Dacă transformăm Habits într-un tabel complex de productivitate (care se suprapune oricum cu `TagDoS`), pierdem exact ce face Orbit special: **interfața Liquid Glass calmă, acțiunea în 1 tap de pe Widget/Glance/Ceas și legătura nativă cu biometria**.

### Strategia Câștigătoare pe 3 Niveluri
1. **Nivelul 1 — Flagship Studios (2 module aprofundate):** `Bubbles` (Hydration) și `Smokes` (Reduction & Cessation), pe care utilizatorul le poate activa/ascunde modular.
2. **Nivelul 2 — Smart Curated Templates (8–12 obiceiuri „1-tap add”):** Obiceiuri cu cerere uriașă în piață, pre-configurate cu icon, culoare, unitate și **hook-uri biometrice automate** (`Health`, `Sleep`, `Stress`, `Weather`).
3. **Nivelul 3 — Ultra-Simple Generic Custom Habits (Motorul Universal cu 4 Arhetipuri):** Orice obicei personalizat creat în **< 10 secunde (3 câmpuri)**, fără formulare stufoase, complet sincronizat cross-platform și fără să degradeze Egress-ul Supabase sau scroll-ul la 120Hz/Wear OS.

---

## 2. Studiu de Piață & Tendințe UX (2025–2026)

### 2.1 Peisaj Competitiv

| Aplicație | Preț | Punct Forte Principal | Punct Slab vs. **Orbit** |
| :--- | :--- | :--- | :--- |
| **Streaks** | ~$5.99 one-time | Design ultra-minimalist; auto-completare din Apple Health (12 obiceiuri max). | Exclusiv Apple; streak-uri punitive; zero Windows/Android; zero corelații HRV/Somn. |
| **Habitify** | ~$30–$60/an | Multi-platform (inclusiv Web/Android/Watch), statistici bogate. | Interfață utilitară rece; fără biometrie nativă sau vreme; abonament separat doar pentru bife. |
| **Atoms** (James Clear) | ~$50–$99/an | Psihologie solidă (*Atomic Habits*: cue, identity, law of 2 minutes). | Prea rigid și orientat pe text; fără widget-uri native desktop/smartwatch avansate. |
| **Finch** | ~$40–$70/an | Ton empatic, zero vinovăție, mascotă prietenoasă; adorat de utilizatorii cu oboseală cognitivă. | Zero profunzime analitică sau date de sănătate reale. *(Notă: Orbit are deja **Monkey**!)* |
| **Loop Habit Tracker** | $0 (Open Source) | 100% offline, fără cont, scor de consistență superior streak-ului binar. | Doar Android; zero sincronizare multi-device, zero iOS/Mac/Windows/Watch. |
| **Whoop Journal** | Inclus în $239–$360/an | Corelează obiceiuri zilnice (cafeină, alcool, magneziu) cu Recovery / HRV / Deep Sleep. | Necesită brățară scumpă; nu e un habit tracker de zi cu zi; zero desktop/widget-uri. |

### 2.2 Cele 4 Schimbări Majore de UX pe care Orbit Trebuie să le Adopte
1. **„Forgiving Consistency” în loc de Streak-uri Punitive:** Majoritatea utilizatorilor abandonează habit trackers în 14 zile după ce rup un streak rigid (*„what-the-hell effect”*). Modelul superior combină un **Consistency Score** (media mobilă exponențială tip *Loop*, unde o zi ratată scade scorul cu 5%, nu îl resetează la 0) + **Flexible Weekly Target** (ex. `4× / săptămână` sau `L–V`) + **Grace / Rest Days**.
2. **Passive Auto-Completion (0 Tap-uri Manuale):** Obiceiurile de tip Pași, Somn, Energie Activă sau Respirație se bifează **automat** din `HealthDataService` / `HealthKit` / `Health Connect`.
3. **Behavioral Mirroring (Whoop-Style Journal, 0 Hardware Proprietară):** Legătura dintre comportament (*Am băut alcool / am meditat / am respectat ora de somn*) și consecința biologică din ziua următoare (*HRV, RHR, Deep Sleep, Readiness*).
4. **Companion Empatic fără Infantilizare:** Folosirea discretă a mascotei **Monkey** (deja existentă în ecosistem) pentru încurajare și reducerea stresului, nu pentru presiune toxică.

---

## 3. Catalogul de Noi Obiceiuri & Matricea de Prioritizare

### 3.1 Valul 1 — Smart Templates cu Impact Maxim & Sinergie Orbit

| Obicei (Template) | Arhetip | Cerere Piață | Hook Unic Orbit (0 Egress Extra) | Complexitate UI |
| :--- | :---: | :---: | :--- | :---: |
| **Caffeine Cutoff** (Ultima cafea înainte de 14:00 / limită mg) | `LIMIT` | Foarte Mare | Preluare automată din *Bubbles* (`caf_mg`) + impact pe `Deep Sleep` / latență somn în `Sleep Studio`. | Foarte Mică |
| **Alcohol-Free / Drink Limit** | `LIMIT` | Foarte Mare | Preluare din *Bubbles* sau log direct → afișare impact real pe `HRV`, `RHR` și `Readiness` a doua zi! | Foarte Mică |
| **Supplements / Medication** (AM / PM Stack: Magneziu, Vit D3, Omega-3) | `CHECK` (multi) | Masivă | Reminder local zilnic + opțional corelație Magneziu/Melatonină vs. `Sleep Score`. | Mică |
| **Mindfulness / Breathwork** (ex. 5–10 min/zi) | `TIMER` / `BUILD` | Mare | Conectare directă la **Physiological Sigh / Breathing Studio** existent + scădere `StressScore` + `HKCategoryTypeIdentifier.mindfulSession`. | Mică |
| **Steps / Movement / Mobility** (ex. 8,000 pași / 10m stretching) | `BUILD` (`auto`) | Masivă | **Auto-bifat 100% pasiv** din `HealthDataService.totalStepsToday` / `totalActiveCalories`! | Foarte Mică |
| **Consistent Bedtime / Digital Sunset** (ex. în pat înainte de 23:30) | `CHECK` (`auto`) | Mare | Verificat automat a doua zi dimineață din `SleepSession.startTime` + reminder local pre-culcare. | Foarte Mică |

### 3.2 Valul 2 — Lifestyle, Longevitate & Biohacking (Fără Bloat)

- **Intermittent Fasting (16:8 / 14:10):** Folosește arhetipul `TIMER` (doar 2 timestamp-uri: `window_start`, `window_end` — **zero** apeluri în fundal sau realtime).
- **Morning Sunlight / Outdoor Walk:** Conectat la `WeatherService` (ora răsăritului + cer senin/condiții meteo).
- **Reading / Deep Learning** (`20 min` sau `15 pagini` / zi) & **No Sugar / No Late Snack**.
- **Micro-Gratitude / Evening Check-in:** O singură propoziție sau bifă care poate crea automat o notă scurtă în **`TagDoS`** fără a duplică motoarele de text.

### 3.3 Diferențiatorul „Killer”: **Orbit Habit × Biometrics Impact** (100% Local, $0 Cost AI/Server)

Pe ecranul de detalii al oricărui obicei (sau în `SmartBriefing`), folosind **exclusiv datele deja cache-uite pe 112 zile** în `Habits` și `HealthDataService.historicalTrends`, rulăm un calculator statistic local determinist:

- Comparăm zilele `Habit Met (ON)` vs `Habit Missed (OFF)` pe următoarea noapte / zi:
  - Ex. *„Zile fără alcool (n=19 vs n=9): **+14% HRV**, **-5 bpm RHR**, **+11 pts Readiness**.”*
  - Ex. *„Cafeină după 15:00 (n=11 vs n=16): **-18 min Deep Sleep**.”*
- **Guardrail de credibilitate științifică:** Nu afișăm nicio corelație până nu există minimum **`n >= 7` zile în ambele cohorte** și o diferență minimă relevantă (ex. `>= 5%`), evitând afirmații false din zgomot statistic!

---

## 4. Designul Motorului Generic de Custom Habits (Simplu, Accesibil, Coerent)

### 4.1 Cele 4 Arhetipuri Universale (Acoperă 99% din Obiceiuri)

În loc de zeci de tipuri speciale, orice obicei din ecosistem (inclusiv template-urile de mai sus) este instanțiat prin unul din **4 arhetipuri simple**:

| Arhetip | Semantică Goal | Exemple | Interacțiune 1-Tap (Hub / Widget / Ceas) |
| :--- | :--- | :--- | :--- |
| **`CHECK`** | Binar (`1`) sau multi-bifă (`N` doze/zi) | Vitamine (AM/PM), Pat făcut, Duș rece, Fără zahăr | Un singur tap umple cercul/bifa (`0/1` → `1/1`, sau `1/2` → `2/2`). |
| **`BUILD`** | Cantitativ pozitiv (`sum >= target`) | Citit (20 pag), Flotări (30), Proteine (120g), Pași (`auto`) | Quick chips configurabile (ex. `+5`, `+10`, `+1`) sau auto-completare din Health. |
| **`LIMIT`** | Reducere sau abstinență (`sum <= target`, incl. `0`) | Cafea (`<= 2`), Zahăr (`0`), Alcool (`<= 1`), Screen time | Culoare inversată (Verde sub limită, Amber aproape, Roșu peste) + buton **Resist/Beat Urge** (`value=0`). |
| **`TIMER`** | Durată sau fereastră temporală (`minutes >= target`) | Meditație (10m), Post 16:8, Deep Work (45m), Citit (20m) | Tap `Start` (salvează doar `started_at` local) → Tap `Done` (scrie `duration_min` în `habits_logs`). |

### 4.2 Flux de Creare în < 10 Secunde (3 Câmpuri Obligatorii + Progressive Disclosure)

Utilizatorul apasă **`+ New Habit`**:
- **Opțiunea Rapidă:** Alege un *Smart Template* dintr-o listă curată → **1 singur tap (`Add`)** și e live!
- **Opțiunea Custom (doar 3 câmpuri vizibile inițial):**
  1. **Nume + Icon + Culoare** (ex. `Read`, icon carte, culoare Indigo).
  2. **Tip** (`Check-off` / `Build Amount` / `Stay Under Limit` / `Timed`).
  3. **Țintă & Unitate** (ascuns pentru `Check-off` simplu! Apare doar dacă alege `Build`/`Limit`/`Timer`, ex. `20 pages/day`).
- *Secțiune colapsată „More Options”:* Program (`Every day`, `Weekdays`, `4×/week`), `Quick Presets` (max 3 butoane), `Passive Auto-Track` (Health source), `Local Reminder` (oră + auto-skip dacă e deja completat).
- **Focus Guardrail:** Recomandare soft în UI de **3–6 obiceiuri active** simultan (și plafon tehnic confortabil de **20 obiceiuri active**, cu arhivare ușoară fără pierderea istoricului).

### 4.3 Design Cross-Platform (Cum Păstrăm Magia Liquid Glass fără Bloat)

1. **Main Habits Hub (iOS, macOS, Android, WinUI):**
   - Păstrăm **cele 2 Studio-uri Flagship** (`Bubbles` și `Smokes`, ascuns dacă user-ul nu fumează!) într-un selector curat sus: `[ Daily Overview ] · [ Bubbles ] · [ Smokes ]` (sau carduri interactive în `Daily Overview`).
   - În **`Daily Overview` (Today's Habits Deck):** Lista compactă Liquid Glass cu toate obiceiurile active ale zilei — inel de progres + buton **1-tap direct pe rând** (`+1`, `✓`, `Start/Stop`, sau badge `Auto ✓ 8,420 steps`). Tap pe titlu deschide pagina generică de detaliu (7-day bar chart, 112-day heatmap, Consistency Score %, Corelații Biometrice, Edit/Archive).
2. **Dashboard Card, macOS `Glance` MenuBar & Windows Taskbar Flyout:**
   - Afișează `Bubbles`, `Smokes` (dacă activ) + până la **3–4 obiceiuri „Pinned”** selectate de user, cu bifare/incrementare 1-tap.
3. **OS Widgets (iOS WidgetKit, macOS, Android Glance, WinUI `Daily.WidgetsHost`):**
   - Păstrăm widget-urile dedicate `Bubbles` și `Smokes`, și adăugăm **1 singur widget generic configurabil: `Daily Habits Checklist Widget`** (afișează 3–6 obiceiuri pinned cu tap interactiv direct din Home Screen / Desktop!).
4. **Smartwatches (`watchOS` & `Wear OS`) — Protecția Strictă a Memoriei & 120Hz:**
   - **Regulă critică (din auditul Wear OS):** `DailyWearApp.kt` folosește `HorizontalPager` cu `beyondViewportPageCount = 0` (`0=Bubbles`, `1=Smokes`, `2=TagDoS`, `3=Pulse`, `4=Orbit`, `5=About`). **NU adăugăm N pagini noi în `HorizontalPager`!**
   - În schimb: (a) dacă `Smokes` e ascuns de user, pagina `Smokes` se ascunde; (b) adăugăm **maximum 1 ecran compact `"My Habits"`** bazat pe `ScalingLazyColumn` (cu modele `@Immutable` precomputate și zero calcule în compoziție) pentru cele 3–6 obiceiuri pinned, sincronizate în același call batched.

---

## 5. Arhitectură Tehnică: Migrare de la Binar la Generic & Protecția Egress

### 5.1 Ce Avem Deja Generic vs. Ce Trebuie Generalizat (Audit Real)

- **Deja 100% generic pe `habit_type: text`:**
  - Tabelele Supabase `habits_logs`, `habits_daily_summaries`, `habits_goals` + `soft_delete_log` + `get_habits_consistency(p_habit_type, ...)`.
  - Stratul de date WinUI (`Models/LocalModels.cs`, `HabitsRepository.cs`, `HabitsService.cs`, `SyncService.cs` grupează deja dinamic după `HabitType`).
  - Android Room (`HabitLogEntity` + `HabitLogDao`).
- **Momentan hardcodat binar (`"water"` / `"smokes"`):**
  - `DailyCore/HabitModels.swift:5-38` (`enum HabitType { case water, smokes }`), `Android/HabitModels.kt:24-42` (`enum class HabitType` care mapează orice alt string la `WATER`!).
  - `DailyCore/HabitsService.swift` și `Android/HabitsRepository.kt` (proprietăți paralele `water*`/`smokes*`, apeluri hardcodate pentru cele 2 tipuri).
  - `DailyCore` stochează logurile pe zi în `UserDefaults` (`local_water_logs_yyyy-MM-dd`). **Atenție:** cu 10 obiceiuri × 112 zile, stocarea în `UserDefaults` ar umfla plist-ul `cfprefsd`!
  - `SmartBriefingMetrics` (`Swift`, `Kotlin`, `C#`) trimite doar 4 scalari ficși (`waterMlToday`, `waterGoalMl`, `smokesToday`, `smokesBaseline`).

### 5.2 Extindere Minimă de Schemă PostgreSQL (1 Singur Tabel Mic Nou)

**Nu** lățim `user_preferences` cu zeci de coloane per obicei și **nu** punem configurații în `supabase_realtime`.

1. **Tabel nou `public.habits_definitions`** (1 rând per obicei configurat; pentru 10 obiceiuri = ~2 KB total):
```sql
CREATE TABLE public.habits_definitions (
  id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
  user_id uuid NOT NULL REFERENCES auth.users(id) ON DELETE CASCADE,
  slug text NOT NULL,              -- 'water', 'smokes', 'caffeine_cutoff', sau 'custom_<shortid>'
  name text NOT NULL,
  archetype text NOT NULL CHECK (archetype IN ('check', 'build', 'limit', 'timer')),
  category text DEFAULT 'general', -- 'hydration', 'cessation', 'nutrition', 'sleep', 'mind', 'fitness'
  icon_name text NOT NULL,         -- cheie canonică cross-platform (mapată în SF Symbols / Material / Segoe)
  color_hex text NOT NULL,
  unit text NOT NULL DEFAULT 'count',
  target_value double precision NOT NULL DEFAULT 1,
  schedule_json jsonb NOT NULL DEFAULT '{"type":"daily"}'::jsonb,
  presets_json jsonb NOT NULL DEFAULT '[]'::jsonb,
  config_json jsonb NOT NULL DEFAULT '{}'::jsonb, -- BHI toggle, smokes mode/baseline/pack_cost, auto_source, pinned
  sort_order integer NOT NULL DEFAULT 0,
  is_pinned boolean NOT NULL DEFAULT false,
  is_hidden boolean NOT NULL DEFAULT false,
  is_archived boolean NOT NULL DEFAULT false,
  is_deleted boolean NOT NULL DEFAULT false,
  created_at timestamptz NOT NULL DEFAULT timezone('utc', now()),
  updated_at timestamptz NOT NULL DEFAULT timezone('utc', now()),
  UNIQUE (user_id, slug)
);

CREATE INDEX idx_habits_definitions_user_updated_at
  ON public.habits_definitions (user_id, updated_at);
```
- **RLS strict:** `user_id = (select auth.uid())`.
- **Fără Realtime Publication!** Se trage incremental (`updated_at >= last_sync`) la foreground/refresh, exact când se modifică setările.
- Rezolvă definitiv *split-brain*-ul `user_preferences` vs `habits_goals` (`water` și `smokes` devin rânduri canonice în `habits_definitions`, sincronizate identic pe toate cele 6 platforme, păstrând fallback compatibil pe `user_preferences` în perioada de tranziție).

2. **`habits_logs` & `habits_daily_summaries`:** Rămân **neschimbate structural**! Orice obicei nou scrie în `habits_logs` cu `habit_type = definition.slug`.

### 5.3 Guardrails Obligatorii pentru Egress, Storage & Realtime

Extinderea la 8–12 obiceiuri **ar putea multiplica de 5× Egress-ul** dacă păstrăm arhitectura actuală de interogări per-obicei. Aplicând aceste 5 optimizări **înainte** de a deschide custom habits, vom consuma **de 20×–100× MAI PUȚIN** decât azi:

1. **Batched RPC `get_all_habits_consistency(p_start_date date, p_end_date date, p_tz text DEFAULT 'UTC')`:**
   - Înlocuiește `N` apeluri `get_habits_consistency` (câte unul per obicei) cu **1 singur apel RPC** care grupează după `(habit_type, local_day)` pentru toate obiceiurile active ale utilizatorului!
   - Include filtrul `WHERE value > 0 OR habit_type <> 'smokes'` în totalurile de `log_count` și previne reînvierea zilelor șterse complet.
2. **Pull Unificat pe Zi (`habits_logs`):**
   - `DailyCore`, `Android`, `watchOS` și `Wear OS` trebuie să interogheze `habits_logs` **o singură dată per fereastră de timp fără filtru `habit_type`** (exact cum face deja `WatchHabitStore` și WinUI `SyncService`), distribuind apoi rândurile local în memorie după `habit_type`! Astfel, 1 obicei sau 15 obiceiuri = **același număr de request-uri HTTP (1 singur)**.
3. **Mutarea Consolidării & Pruning-ului pe Server (`pg_cron`):**
   - În prezent, doar WinUI `SyncService.cs:1111-1239` consolidează logurile > 90 zile în `habits_daily_summaries` și le șterge. Mutăm această mentenanță într-o funcție `pg_cron` nocturnă (`apply_habits_data_retention`) și rulăm `REINDEX` periodic, eliminând definitiv riscul de `DELETE` storms din clienți.
4. **Storage Local Scalabil pe iOS/macOS (`DailyCore`):**
   - Mutăm cache-ul istoric și logurile zilnice din `UserDefaults` (`local_water_logs_*`) într-un fișier atomic compact în containerul App Group (ex. `habits_store_v2.json` sau SQLite mic, lăsând în `UserDefaults` doar `WidgetBridge` minimal) pentru a proteja `cfprefsd` și memoria WidgetKit.
5. **SmartBriefing Generic Payload:**
   - Înlocuim cei 4 scalari hardcoded din `SmartBriefingMetrics` cu o structură compactă `habit_briefing_summary` (`completedCount`, `activeCount`, `hydrationPct`, `smokesCount`, `topStreakHabit`, `pendingPinnedNames`), păstrând hash-ul de invalidare și consumul zero de rețea.

### 5.4 Buget Comparativ de Egress (Estimare Realistă pe 3 Săptămâni / Cont Multi-Device)

| Scenariu | Apeluri PostgREST (3 săpt.) | Evenimente Realtime | Egress Total Estimativ | Verdict |
| :--- | :---: | :---: | :---: | :--- |
| **Baseline Audit Oct 2026** (2 obiceiuri, fără throttle Android, WinUI double RPC & prune) | **~370.000** | ~71k+ modificări / bloat | ~150–250 MB doar Habits | Nesustenabil la scară |
| **Scenariu Naiv cu 8 Obiceiuri** (8× RPC per navigare fără batching) | **> 1.200.000** | ~150k+ | > 600 MB / user | **Blocat (risc limită Supabase)** |
| **Arhitectură Țintă cu 8 Obiceiuri** (Batched RPC + 15m TTL Android/Watch + Pull unificat fără `habit_type` + `pg_cron` retention) | **~1.800 – 3.000** | ~500–1.500 (doar loguri noi pe WinUI, ~300B/event) | **< 3–5 MB / user** | **Reducere > 98% — gata de producție!** |

---

## 6. Impact de Business, Monetizare & Master Roadmap Integrat

### 6.1 Cum Crește Conversia & Retenția
- **Extinderea pieței adresabile (TAM):** Utilizatorii ne-fumători pot ascunde `Smokes` la onboarding și primesc instant un tracker complet (Hydration + Supplements + Caffeine + Bedtime + Movement).
- **Retenție D30+ prin „Biometric Proof”:** Spre deosebire de aplicațiile unde bifezi mecanic fără să vezi rezultatul, Orbit îți arată după 14 zile **dovada numerică** din propriul corp (HRV, RHR, Deep Sleep) — creând cel mai puternic *lock-in* pozitiv din ecosistem.
- **Model Monetizare Clar:**
  - **Orbit Core ($0, Local-First):** `Bubbles` + `Smokes` + până la **2 custom/template habits** local pe 1 dispozitiv.
  - **Orbit Pro ($49.99–$59.99/an):** Obiceiuri nelimitate + Smart Templates cu **auto-completare HealthKit/Health Connect** + **Habit × Biometrics Impact** + Sync cross-device (iOS, macOS, Windows, Android, Ceasuri) + Widget-uri & Glance sync.

### 6.2 Master Roadmap Integrat (Toate Cele 3 Analize)

| Fază | Durată Estimată | Livrabile Concrete (Ordine Recomandată de Execuție) |
| :--- | :---: | :--- |
| **Faza 0 — Fundația Matematică & Egress Shield** | 1.5–2 săpt. | 1. Repararea celor 21 de bug-uri Smokes & 10 bug-uri Bubbles (inclusive Android Settings/Goal/Custom name, WinUI inverted bars & Desktop JSON, watchOS midnight/delete).<br>2. Batched RPC `get_all_habits_consistency(..., p_tz)` + Android 15m sync TTL + Smartwatch 10–15m TTL + `pg_cron` retention. |
| **Faza 1 — Transformarea Flagships (`Bubbles` & `Smokes`)** | 2–3 săpt. | 1. **Smokes:** Separare `pre_quit_baseline` vs `daily_target`, activare **Quitting Mode** vs **Reducing Mode**, heatmap verde la `0`, **Craving SOS** unificat (`value=0`) + Slip vs Relapse.<br>2. **Bubbles:** BHI calibrat (`Effective` vs `1:1`), Țintă Dinamică (`Weather + Activity + Alcohol`), notificări locale anti-spam + Sleep DND, suport `fl oz`, HealthKit/Health Connect 2-way cu UUID determinist. |
| **Faza 2 — Motorul Generic & Smart Templates** | 2–3 săpt. | 1. Tabelul `habits_definitions` + migrare `DailyCore` din `UserDefaults` + generalizare `HabitType` string în `DailyCore` & `Android`.<br>2. Onboarding modular (hide `Smokes`) + 4 Arhetipuri (`CHECK`, `BUILD`, `LIMIT`, `TIMER`) + 8 Smart Templates (Caffeine Cutoff, Alcohol, Supplements, Mindfulness, Steps Auto, Bedtime Auto).<br>3. UI `Daily Overview` + `Daily Habits Checklist Widget` + `My Habits` pe WatchOS/WearOS (1 ecran `ScalingLazyColumn`). |
| **Faza 3 — Orbit Biometric Moat & Inteligenta Locală** | 1–2 săpt. | 1. **Habit × Biometrics Impact** (corelații locale pe 112 zile cu `n >= 7` guard).<br>2. **Smokes Real Proof** (delta RHR/HRV/Sleep) + **Caffeine Half-Life** în `Sleep Studio` + `SmartBriefing` generic + Monkey stress nudges. |
