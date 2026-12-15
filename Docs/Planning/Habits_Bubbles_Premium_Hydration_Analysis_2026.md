# Orbit Bubbles — Analiză Strategică, Funcțională, Forensic & Arhitecturală pentru Hidratare Premium (2026)

> **Versiune:** 1.0 (Productization & Engineering Blueprint)  
> **Data:** Decembrie 2026  
> **Brand Ecosistem:** **Orbit** (`Daily` codebase)  
> **Domeniu:** `Habits / Bubbles` (Hydration & Liquids Intake)  
> **Referințe Interne:** [Orbit_Market_Study_And_Competitive_Landscape_2026.md](file:///Users/mihai/Source/Daily/Docs/Planning/Orbit_Market_Study_And_Competitive_Landscape_2026.md), [BubblesWaterProvider.md](file:///Users/mihai/Source/Daily/Docs/BubblesWaterProvider.md), [Supabase_Storage_Egress_Logging_Analysis_2026-10-30.md](file:///Users/mihai/Source/Daily/Docs/Supabase_Storage_Egress_Logging_Analysis_2026-10-30.md)

---

## 1. Executive Summary (Verdict Fără Menajamente)

Din punct de vedere **vizual și al latenței UI**, **Bubbles** este deja peste media aplicațiilor indie de hidratare: simularea hidrodinamică cu unde sinusoidale și stratificare multi-lichid (`WaterProgressWaveView`), cardurile de Dashboard, widget-urile native pe 6 platforme (`iOS`, `macOS`, `Android`, `WinUI 3`, `watchOS`, `Wear OS`) și puntea atomică App Group (`daily_habits_widget_bridge_v1.json`) oferă feedback în **0 ms**.

Din punct de vedere **funcțional și al productizării comerciale**, însă, există un decalaj clar între **ambalajul premium** și **inteligența produsului**:
1. **Știința din cod este decorativă:** Coeficienții de hidratare (`WaterPreset.hydrationFactor` și `HabitsGuidance.drinkHydrationIndex`) există în modele, dar **nu sunt aplicați în niciun calcul**. Pe WinUI, inclusiv `Beer (330 ml)` și `Wine (150 ml)` se adună 1:1 ca hidratare pozitivă.
2. **Ținta zilnică este pur statică (`2000 ml`):** Deși Orbit are deja în memorie locală date de **Vreme**, **Activitate/Calorii**, **Somn** și **HealthKit/Health Connect**, Bubbles nu ajustează ținta și nu programează notificări locale anti-spam.
3. **Paritate ruptă și bug-uri cross-platform reale:** Pe Android nu se poate edita ținta de apă în Settings și numele băuturii custom este aruncat; pe WinUI slider-ul din Settings este deconectat, iar widget-ul de desktop scrie metadata non-JSON; pe watchOS și Wear OS editarea țintei declanșează un *split-brain* între `user_preferences` și `habits_goals`, fiind suprascrisă la următorul sync; iar Android generează **egress inutil** la fiecare navigare pe calendar/tab.

**Obiectivul acestei analize:** Transformarea Bubbles într-un modul de **Liquids Intake & Hydration** la nivel de *Waterllama / WaterMinder*, păstrând **regula de aur a simplității („1-Tap Surface, Deep Science Underneath”)** și reducând consumul de Egress Supabase.

---

## 2. Analiză Competitivă & Poziționare de Business

### 2.1 Matricea Competitorilor (2025–2026)

| Dimensiune | **Waterllama** | **WaterMinder** | **HidrateSpark** | **Hydro Coach / Suu** | **Orbit Bubbles (Țintă)** |
| :--- | :--- | :--- | :--- | :--- | :--- |
| **Preț Public** | ~$9.99–$19.99/an (sau lifetime) | ~$11.99–$19.99/an | App gratuit + sticlă $60–$80 | ~$10–$25/an | Inclus în **Orbit Core ($0)** + **Orbit Pro ($49.99–$59.99/an)** |
| **Platforme** | Doar Apple (iOS, macOS, watchOS) | iOS, Android, macOS, Watch (fără Windows) | iOS, Android, Watch | Predominant Android / iOS | **iOS, macOS, Android, Windows 11, watchOS, Wear OS** |
| **Coeficienți BHI** | Da (150+ băuturi, net hydration) | Parțial (tipuri custom) | Nu (doar apă) | Parțial | **Da — catalog curat (8–10 băuturi) + BHI calibrat + toggle 1:1** |
| **Țintă Dinamică** | Greutate, activitate, climă | Greutate, sex, climă/vreme | Vreme + pași/exerciții | Activitate live Health | **Auto-ajustată local din Weather + Active kcal/Workouts + Alcool** |
| **Correlare Somn / HRV** | Nu | Nu | Nu | Nu | **Da — Sleep Studio (night taper, caffeine half-life cutoff)** |
| **Risc Complexitate** | Mediu (150+ băuturi, multe ecrane) | Mediu-Mare (UX utilitar dens) | Hardware-dependent | Mediu | **Scăzut — 4–6 quick presets 1-tap + pilulă discretă dinamică** |

### 2.2 Avantajul Asimetric (Moat) Orbit — 0 Bytes Extra Egress

Competitorii standalone cer utilizatorului să introducă manual vremea sau antrenamentele ori plătesc API-uri separate. **Orbit are deja toate aceste semnale încărcate în memorie locală:**
- **`WeatherService` / `WeatherRepository`** (cache la 15 min): temperatură curentă, *feels-like* și umiditate → detectează zilele toride sau uscate fără niciun request nou.
- **`HealthDataService` / `HealthDataRepository`**: `totalActiveCalories`, `totalStepsToday`, sesiuni de antrenament, greutate corporală (`currentVitals`) și `primarySleepSession` (ora medie de culcare) → ajustează hidratarea și fereastra de *night taper*.
- **`SmartBriefingService`** + **`Monkey` / Foldable Companion**: integrează deja hidratarea în briefing-ul zilnic și în inelele concentrice de recuperare.

### 2.3 Poziționare Comercială (Orbit Core vs. Orbit Pro)

Aliniat cu [Orbit_Market_Study_And_Competitive_Landscape_2026.md](file:///Users/mihai/Source/Daily/Docs/Planning/Orbit_Market_Study_And_Competitive_Landscape_2026.md):
- **Orbit Core ($0, Local-First, 1 dispozitiv):** Bubbles complet funcțional local (toate preset-urile, unde lichide, BHI, goal static sau din greutate, notificări locale anti-spam, `ml` / `fl oz`, scriere în HealthKit / Health Connect). Cost Supabase = **$0**.
- **Orbit Pro:** Sincronizare cloud cross-device în timp real (telefon + desktop `Glance` + ceasuri), țintă dinamică adaptivă din Weather + Workouts + Somn, analiză *Caffeine Half-Life vs. Deep Sleep*, istoric 112+ zile.

---

## 3. Audit Forensic al Implementării Curente

Verificarea directă a codului sursă pe toate cele 6 platforme a evidențiat următoarele fapte și defecte reale:

### 3.1 Model de Date, Metadata & BHI Neutilizat
- **Structură curentă:** `habits_logs` (`id`, `user_id`, `habit_type = "water"`, `value` în ml, `unit = "ml"`, `logged_at`, `metadata`, `updated_at`, `is_deleted`), `habits_goals`, `habits_daily_summaries`, plus `user_preferences.water_goal`.
- **Coeficienți neutilizați:** `WaterPreset.hydrationFactor` (`DailyCore/Sources/DailyCore/Models/HabitModels.swift:681-687`, `Android/core-model/.../HabitModels.kt:52-59`: Water `1.0`, Tea `0.95`, Coffee `0.80`) și `HabitsGuidance.drinkHydrationIndex` (`DailyCore/Sources/DailyCore/Services/HabitsGuidance.swift:195-228`: Pure Water `1.0`, Herbal & Green Tea `0.95`, Black Coffee `0.80`, Electrolyte Water `1.15`) **nu sunt aplicate nicăieri** în calculul `waterTotalToday` sau al progresului.
- **Alcool tratat ca hidratare pe Windows:** `WinUI/Daily.WinUI/Views/HabitsDetailPage.xaml.cs:786-796` oferă butoanele `Beer` (`330 ml`) și `Wine` (`150 ml`), care adaugă `+330 ml` / `+150 ml` direct la progresul pozitiv de hidratare.
- **Metadata inconsistentă între platforme:**
  - iOS/macOS (`HabitsService.swift:342-347`): `{"drink": "Small Water"|"Large Water"|..., "multiplier": "2", "base_value": "250.0"}`.
  - Android (`HabitsRepository.kt:508-514`): `{"drink": "Small"|"Large"|...}` (folosește `displayName`, diferit de `rawValue`-ul iOS).
  - WinUI Desktop Widget (`DesktopBubblesWidgetView.xaml.cs:167`): trimite string brut `"Coffee"`/`"Water"` **în loc de JSON**, ceea ce face ca `JsonDocument.Parse` în `Services/HabitsService.cs:313` să arunce excepție și să cadă pe `"water"`, iar `parsedDrink` pe iOS/Android să returneze `nil`.
  - watchOS & Wear OS (`WatchHabitStore.swift:282`, `WatchSessionManager.kt:363-366`): scriu `{"drink": "<type>", "type": "<type>"}`, dar omit `"multiplier"` și `"base_value"` când se folosește multiplicator `1×–4×`.

### 3.2 Defecte Critice & Inconsistențe Cross-Platform

| # | Severitate | Platformă | Fișier & Linie | Bug / Discrepanță Identificată |
| :--- | :--- | :--- | :--- | :--- |
| **1** | **CRITICAL** | Android | `HabitsMainView.kt:423-425`, `HabitQuickActionGrid.kt:70,323-398` | **Numele băuturii custom este aruncat:** Dialogul nu are câmp de nume, iar callback-ul ignoră al doilea parametru și loghează mereu `WaterPreset.GLASS`. |
| **2** | **CRITICAL** | Android | `SettingsScreen.kt:553-568`, `HabitsRepository.kt:457-460` | **Ținta de apă nu se poate modifica:** UI-ul afișează text static read-only, iar `setWaterGoal()` modifică doar `_waterGoal` în RAM fără persistență în SharedPrefs sau Supabase. |
| **3** | **CRITICAL** | WinUI | `FeaturesPage.xaml.cs:1402-1409` | **Slider-ul din Settings este deconectat:** Scrie doar în `_settings.HabitsWaterTargetLiters` local, fără să apeleze `_habitsService.UpdateGoalAsync("water", ...)`, pe care se bazează toate ecranele și widget-urile. |
| **4** | **CRITICAL** | WinUI Desktop | `DesktopBubblesWidgetView.xaml.cs:93,109-124,167` | **Metadata invalidă + breakdown mereu 0:** Caută chei case-sensitive (`"Coffee"`, `"Tea"`, `"Electrolytes"`) într-un dicționar cu chei lowercase (`HabitsService.cs:326`), afișând mereu `0 ml`. Fallback goal = `2500 ml` vs `2000 ml`. |
| **5** | **HIGH** | All / Watches | `WatchHabitStore.swift:404`, `WatchSessionManager.kt:509`, `HabitsService.swift:546,742-771` | **Split-brain `user_preferences` vs `habits_goals` + UUID drift:** Ceasurile salvează `water_goal` doar în `user_preferences`, dar telefoanele suprascriu cu `habits_goals.target_value`. În plus, `HabitsService.swift:546` generează un nou `UUID()` la fiecare upsert fără `onConflict`. |
| **6** | **HIGH** | watchOS | `WatchHabitStore.swift:158-188,236,436-445`, `WatchCustomWaterSheet.swift:114` | **Corupere total zilnic & App Group mismatch:** `deleteLog` pe zile trecute scade din `waterTotalToday`; `WatchCustomWaterSheet` ignoră `dayOffset` și loghează pe azi; `water_goal` e citit/scris ca `String` vs `Double` în `DailyCore`; lipsește verificarea `cached_habits_date` la cold boot. |
| **7** | **HIGH** | Android | `HabitsRepository.kt:602-608`, `DailyBubblesGlanceWidget.kt:526-550`, `MainActivity.kt:123` | **Totaluri trecute stale & Health Connect ocolit:** `deleteLog` recalculează doar ziua curentă; Large Glance widget nu afișează `teaMl` deși are buton de Tea; `onWaterLogged` e legat în `MainActivity` (taps din widget la rece nu scriu în Health Connect). |
| **8** | **HIGH** | iOS | `WidgetDataCoordinator.swift:1444-1531`, `HealthKitManager.swift:521-545,691` | **HealthKit incomplet:** Widget-urile iOS ocolesc `onWaterLogged`; ștergerile nu elimină sample-ul din HealthKit (lipsește `HKMetadataKeyExternalUUID`); `fetchDietaryWater` este cod neapelat. |
| **9** | **HIGH** | All | `AppSettings.swift:25`, `AppSettings.kt:88`, `FeaturesSettingsSection.swift:342`, `FeaturesPage.xaml:854` | **Setare moartă de notificări & 0 suport `fl oz`:** `habitsRemindersEnabled` nu este citit de niciun scheduler. Unitatea `ml`/`L` este hardcodată 100% peste tot (zero conversie imperială `oz`). |
| **10** | **MEDIUM** | All | Multiple | **Drift de volume, etichete și UX:** Tea = `250 ml` în aplicații vs `200 ml` în widget-uri & WinUI; Coffee = `100 ml` vs `150 ml` în WinUI; Wear OS etichetează Tea/Bottle/Glass ca `"Large"` (`BubblesScreen.kt:461-463`); `water_drop.wav` este folosit doar în vechiul MAUI; macOS nu are haptic de trackpad; tooltip-ul heatmap pe macOS dublează valoarea (`1500 ml: 1500 ml`); `HabitsGuidance.swift` are typo-uri (`"cellular cellular osmosis"`) și sloturile circadiene însumează `1450 ml` vs `2000 ml`; `get_habits_consistency` grupează UTC, nu local. |

---

## 4. Soluții Funcționale & UX Premium (Păstrând Simplitatea)

Principiul director: **Ecranul principal rămâne curat și acționabil cu un singur tap (`1-Tap Surface`), iar știința și personalizarea trăiesc în straturi discrete dedesubt (`Deep Science Underneath`).**

### 4.1 Pilon 1: Hidratare Efectivă (BHI — Maughan et al., 2016) + Catalog Curat

Nu copiem lista de 150+ băuturi din Waterllama (care introduce fricțiune și *choice paralysis*). Propunem un **catalog curat de 10 categorii canonice**, din care utilizatorul își fixează **4–6 butoane favorite** în grila rapidă:

| Categorie Canonică (`slug`) | Coeficient BHI Calibrat | Caffeină (`caf_mg`/100ml) | Impact Hidratare & Logică Produs |
| :--- | :---: | :---: | :--- |
| `water` / `sparkling` | **1.00** | 0 | Referință clinică standard. |
| `electrolytes` (ORS / Mineral) | **1.20** | 0 | Retenție celulară superioară post-efort / căldură (conservator față de 1.54 din studiu pentru a nu încuraja supraconsumul de sodiu). |
| `milk` (Dairy / Fortified) | **1.15** | 0 | Golire gastrică lentă, electroliți naturali (conservator față de 1.50). |
| `tea_herbal` | **0.98** | 0 | Practic echivalent cu apa pură. |
| `tea_green_black` | **0.95** | ~25 mg | Net pozitiv, contribuție completă cu ușoară corecție. |
| `coffee` (Espresso / Filter) | **0.85** | ~65 mg (100 ml) | Studiul Maughan arată că dozele uzuale (~100–200 mg) NU deshidratează net; coeficientul `0.85` păstrează realismul fără a penaliza fals. |
| `juice_smoothie` | **0.90** | 0 | Aport lichid real, cu avertisment subtil opțional de zahăr. |
| `soda` (Zero / Regular) | **0.85** | 0–10 mg | Contribuție netă de lichid, separată vizual în breakdown. |
| `alcohol_beer` (~5% ABV) | **-0.25** *(datorie)* | 0 | **NU adaugă ml la hidratare!** Scade din hidratarea efectivă sau adaugă un *Recovery Offset* (`+150 ml` apă recomandată / unitate). |
| `alcohol_wine_spirits` | **-0.50** *(datorie)* | 0 | Efect diuretic (inhibare ADH/vasopresină): **+200 ml** necesar compensator de apă. |

- **Transparență fără confuzie (Opt-in Toggle):**
  - Implicit afișăm **Effective Hydration (BHI)** sau **Raw Fluid (1:1)** configurabil printr-un singur switch în Bubbles (`Effective Hydration (Science)` vs `Raw Volume (1:1)`).
  - **Regulă critică de date:** `habits_logs.value` stochează **întotdeauna volumul brut în `ml`**, iar `metadata.bhi` păstrează factorul aplicat. Astfel, comutarea modului recalculează instantaneu istoricul fără a altera datele brute sau a rupe compatibilitatea cu HealthKit/Health Connect!

### 4.2 Pilon 2: Țintă Dinamică Inteligentă (Adaptive Hydration Target, Zero Egress)

În locul valorii rigide `2000 ml`, introducem un **calculator determinist local**, rulat în memorie din datele deja existente pe dispozitiv:

$$\text{Target}_{\text{final}}(d) = \text{BaseGoal} + \Delta_{\text{Weather}}(d) + \Delta_{\text{Activity}}(d) + \Delta_{\text{Alcohol}}(d)$$

1. **`BaseGoal` (Bază Personală):**
   - Mod `Auto`: $\text{clamp}(\text{Weight}_{\text{kg}} \times 33\text{ ml}, 1500, 3500)$ (folosind greutatea din `HealthDataService` sau profil) **sau**
   - Mod `Manual`: valoarea setată de utilizator (ex. `2250 ml`).
2. **`Δ_Weather` (din `WeatherService.currentWeather`):**
   - Dacă $\text{FeelsLike} \ge 26^\circ\text{C}$ și $< 31^\circ\text{C}$ → **$+250\text{ ml}$**.
   - Dacă $\text{FeelsLike} \ge 31^\circ\text{C}$ → **$+500\text{ ml}$**.
   - Dacă umiditate $< 30\%$ (aer foarte uscat / iarnă încălzită) și temperatură confortabilă → **$+150\text{ ml}$**.
3. **`Δ_Activity` (din `HealthDataService`):**
   - $+150\text{ ml}$ per $250\text{ kcal}$ active peste pragul de bază de $300\text{ kcal}$ (plafonat la $+1200\text{ ml}$ pentru siguranță).
4. **`Δ_Alcohol` (compensare din logurile zilei):**
   - $+150\text{ ml}$ / bere și $+200\text{ ml}$ / pahar de vin/tărie adăugate la ținta zilnică de apă pură.

**UX Simplu:** Sub cercul lichid apare doar o **pilulă discretă interactivă**, ex.: `Goal 2,400 ml (+250°C · +150kcal)` — la tap explică exact formula pe azi, cu opțiune `Freeze Static Goal`. Nu încărcăm ecranul principal cu formulare.

### 4.3 Pilon 3: Circadian Pacing & Smart Local Reminders (Anti-Spam)

- **Scalare dinamică a sloturilor circadiene:** Cele 5 ferestre din `HabitsGuidance.swift` trebuie să însumeze **100% din `Target_final`** (nu `1450 ml` fix):
  - Wake-up (`07:00–09:30`): `22%` | Mid-Morning (`09:30–12:00`): `20%` | Pre-Meal / Midday (`12:00–14:30`): `18%` | Afternoon (`14:30–18:00`): `28%` | Wind-down (`18:00–20:30`): `12%`.
- **Pace Marker pe cerc:** Un mic punct luminos pe conturul inelului care indică unde *ar trebui* să fii la ora curentă a zilei (ex. `14:00 → ~60% din țintă`).
- **Notificări locale inteligente (0 server push, 0 egress):**
  - Activăm `habitsRemindersEnabled` cu programare locală (`UNUserNotificationCenter` pe iOS/macOS, `AlarmManager`/`WorkManager` pe Android, `AppNotificationManager` pe Windows).
  - **Reguli Anti-Spam (de ce urăsc oamenii aplicațiile de apă):**
    1. **Auto-Silence on Log:** Dacă utilizatorul a logat lichid în ultimele **90–120 min** sau este deja **peste Pace Marker**, notificarea următoare se anulează/amână automat.
    2. **Sleep-Aware DND:** Se oprește automat cu **90 min înainte de ora obișnuită de culcare** calculată din `Sleep Studio` (prevenind trezirile nocturne).
    3. **Actionable Notifications:** Butoane direct în notificare: `[+150 ml]`, `[+300 ml]`, `[Snooze 1h]` — procesate local fără a deschide UI-ul.

### 4.4 Pilon 4: Caffeine Half-Life & Sleep Studio Bridge (Diferențiator Unic)

Pentru fiecare log de tip `Coffee` / `Tea` / `Soda`, salvăm opțional `caf_mg` în `metadata`. Local, fără cost de rețea:
- Calculăm cafeina reziduală estimată la ora de culcare ($t_{1/2} = 5\text{h}$):
  $$C(t_{\text{bed}}) = \sum_{i} C_i \cdot 0.5^{\frac{t_{\text{bed}} - t_i}{5}}$$
- Dacă o cafea după ora `15:00` lasă $> 50\text{ mg}$ la ora de culcare, afișăm un indicator fin în Bubbles & în `Sleep Studio` (*„~68 mg caffeine estimated at 23:00 bedtime — may reduce Deep Sleep”*).

### 4.5 Pilon 5: Imperial (`fl oz`), Sensory Polish & HealthKit / Health Connect 2-Way Sync

1. **Suport Unități (`ml`/`L` vs `fl oz`):** Citim `weatherUnitSystem` sau un nou `hydrationUnit` (`ml` / `oz`). Stocarea rămâne **strict în `ml`** în DB; conversia ($1\text{ fl oz US} = 29.5735\text{ ml}$) se face exclusiv în stratul de prezentare, iar preset-urile devin rotunde și naturale (`8 oz`, `12 oz`, `16 oz`, `4 oz Espresso`).
2. **Audio & Haptics:** Portăm `water_drop.wav` (sunet subtil opt-in, redat fără a întrerupe muzica: `.ambient` AudioSession pe iOS) și adăugăm `NSHapticFeedbackManager` pe macOS Trackpad.
3. **HealthKit / Health Connect Bidirecțional Real (extinzând [BubblesWaterProvider.md](file:///Users/mihai/Source/Daily/Docs/BubblesWaterProvider.md)):**
   - **Scriere deterministă:** Atașăm `HKMetadataKeyExternalUUID = log.id` (iOS) și `clientRecordId = log.id` (Android) la scriere, **inclusiv din Widget-uri / AppIntents / Glance**.
   - **Ștergere sincronizată:** Când utilizatorul șterge un log în Bubbles, ștergem și record-ul asociat din HealthKit / Health Connect.
   - **Citire externă fără dublare:** Apelăm `fetchDietaryWater` (iOS) / `HydrationRecord` (Android) filtrând sursele cu bundle ID-ul propriu (`com.intellidream.daily`), importând doar diferența externă (ex. MyFitnessPal / Apple Health) ca un singur pseudo-log zilnic local sau sincronizat curat.

---

## 5. Arhitectură Tehnică, Schema & Guardrails Egress / Performanță

### 5.1 Contract `habits_logs.metadata` (Compact & Backward-Compatible)

Nu adăugăm coloane noi în `habits_logs` și nu creștem payload-ul Realtime. Un log rămâne sub **120 bytes** în JSON:

```json
{
  "drink": "Coffee",
  "cat": "coffee",
  "bhi": 0.85,
  "caf_mg": 65,
  "mult": 2,
  "base_ml": 100
}
```
- `value` rămâne volumul brut în `ml` (`200`).
- `cat` oferă cheie canonică stabilă independentă de limbă sau display name (rezolvă definitiv mismatch-ul `"Small Water"` vs `"Small"` între iOS și Android).
- Parserele vechi continuă să citească cheia `"drink"` fără erori.

### 5.2 Eliminarea Scurgerilor de Egress & Latență Descoperite

| Problemă Curentă | Remediu Arhitectural Exact | Impact Estimat Egress / CPU |
| :--- | :--- | :--- |
| **Android `syncLogs()` fără throttle** (6 request-uri la fiecare tap de dată/tab + fallback 5000 rânduri când RPC e gol) | Adăugăm TTL de **15 min** pentru prefs/goals/consistency în `HabitsRepository.kt` și reparăm `HabitRemoteService.kt:156` (`fetchedViaRpc = true` la răspuns HTTP 200 valid chiar dacă lista e `[]`). | **-85% până la -95% apeluri PostgREST** pe Android |
| **WinUI `HabitsDetailPage` apelează `get_habits_consistency` de 2 ori** (7d + 112d) la fiecare log | Extragem cele 7 zile direct din răspunsul 112d în memorie; eliminăm apelul duplicat. | **-50% RPC calls** pe WinUI |
| **iOS Settings slider trimite 2 upsert-uri per pixel de drag** | Debounce `500 ms` / `onEditingChanged(false)` + refolosire `goal.id` stabil (`UNIQUE(user_id, habit_type)`). | **-95% scrieri redundante** la editare țintă |
| **Split-brain `user_preferences.water_goal` vs `habits_goals`** | Consolidăm SSOT-ul în `habits_goals` (sau `habits_definitions` — vezi Analiza 3) cu `UNIQUE(user_id, habit_type)` și migrăm ceasurile să scrie în același loc. | **0 conflicte** între telefon și ceas |
| **watchOS (2 min TTL) & Wear OS (1 min TTL + 2 query-uri separate)** | Aliniem la **10–15 min TTL** fără acțiune explicită a utilizatorului (conform regulii Smartwatch Battery Policy) și unim cele 2 query-uri Wear OS într-unul singur. | **-80% polling de rețea** pe ceasuri |
| **UTC mismatch în `get_habits_consistency`** | Adăugăm parametrul opțional `p_tz text DEFAULT 'UTC'` cu `(logged_at AT TIME ZONE p_tz)::date`. | **100% acuratețe** pe orele `00:00–02:59` local |
| **Wear OS composition allocations** (`BubblesScreen.kt:461-463`) | Precomputăm label/icon/color în model `@Immutable` la încărcarea listei, nu în `items {}` la scroll. | **120Hz/60Hz zero-allocation** |

---

## 6. Roadmap Pragmatic de Execuție (Bubbles)

1. **Faza P0 — Corectitudine, Paritate & Egress Hygiene (1–2 săptămâni):**
   - Repararea celor 10 bug-uri din Secțiunea 3 (Android goal editor + custom drink name, WinUI Settings slider + Desktop Widget JSON/lowercase/2000ml, watchOS historical delete/dayOffset/App Group type, Android `syncLogs` 15m TTL + RPC empty guard, WinUI single 112d RPC, iOS slider debounce + goal UUID fix, `p_tz` în SQL RPC).
   - Eliminarea alcoolului din suma pozitivă de hidratare pe WinUI.
2. **Faza P1 — Hidratare Inteligentă & Notificări Locale (2 săptămâni):**
   - Activare BHI Engine (`Effective` vs `1:1` toggle) + catalog curat 10 categorii + `cat` + `bhi` în `metadata`.
   - Țintă Dinamică locală (`Weather + Activity + Alcohol`) cu pilulă explicativă.
   - Activare `habitsRemindersEnabled` cu algoritm local anti-spam + Sleep DND + acțiuni rapide.
   - Suport `fl oz` / `oz` în UI + `HKMetadataKeyExternalUUID` / `clientRecordId` pentru HealthKit & Health Connect (inclusiv din widget-uri).
3. **Faza P2 — Sleep & Caffeine Intelligence (1 săptămână):**
   - Urmărire `caf_mg` și *Caffeine Half-Life Cutoff* conectat la `Sleep Studio` + `SmartBriefing`.
   - Corelație locală pe 112 zile între hidratare / cafeină târzie și calitatea somnului / Readiness.
