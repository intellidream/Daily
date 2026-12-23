# Poesis (`PERSONAL LOG // FOLIO`) — Cross-Platform Architecture & Implementation (2026)

## Overview

**Poesis** is Daily/DayOne's literary poetry, prose, and personal journaling studio spanning **iOS, macOS, Android (Phone & Foldables), Windows 11 (WinUI 3 + `Daily.WidgetsHost`), watchOS, Wear OS**, **OS Widgets** (`WidgetKit`, `Jetpack Glance`, Windows Desktop Widgets), and **Supabase Cloud**.

- **Standard / Liquid Glass Name:** `Poesis`
- **LCARS Name:** `PERSONAL LOG` (navigation / sidebar / tabs) & **`PERSONAL LOG // FOLIO`** (header segmented rule)
- **Local Stardate Formula (Zero Egress):** `(UTC_year - 1978) * 1000.0 + yearFraction * 1000.0` formatted to 1 decimal place (e.g., `2026-01-01T00:00:00Z` → `STARDATE 48000.0`).
- **LCARS Typography Rule:** Chrome, headers, tabs, buttons, and metadata badges use LCARS `Antonio` uppercase on pure OLED `#000000`. **Literary body text always preserves original letter casing and the user's chosen literary font (or Loreen font when veiled).**

---

## 1. Supabase Schema & Egress Discipline

**Migration:** `supabase/migrations/20261223000001_poesis_literary_studio.sql` (applied to `akkfouifxztnfwwiclwg`).

### Dedicated Tables
- `public.poesis_collections`: notebooks/anthologies (`id`, `user_id`, `title`, `description`, `icon`, `color_hex`, `sort_order`, `is_deleted`, `created_at`, `updated_at`).
- `public.poesis_entries`: poems, prose, and journal logs (`id`, `user_id`, `collection_id`, `entry_kind CHECK ('poem','prose','journal')`, `title`, `subtitle`, `body`, precomputed `excerpt`, `language CHECK ('ro','en','mixed')`, `mood`, `tags`, `style_json`, `context_meta`, `source_tagdos_note_id`, `source_prism_clip_id`, `word_count`, `stanza_count`, `is_pinned`, `is_favorite`, `is_veiled`, `is_draft`, `is_deleted`, `written_at`, `created_at`, `updated_at`).

### Anti-Egress Guarantees
1. **ZERO `supabase_realtime` membership**: Neither table is published to `supabase_realtime`, avoiding WALRUS CPU churn and idle WebSocket broadcasts.
2. **Initplan-safe RLS**: 8 policies using `((SELECT auth.uid()) = user_id)` for `authenticated`.
3. **Minimal B-Tree footprint**: Only `idx_poesis_collections_user_updated`, `idx_poesis_entries_user_updated`, and partial active `idx_poesis_entries_user_written_active`.
4. **On-demand delta sync (`updated_at > watermark`)**: Zero startup queries unless Poesis is opened; 3-minute cooldown on phone/desktop, 15-minute TTL on watches.
5. **Minimal-return writes**: All upserts use `Prefer: return=minimal` with `1.5s` debounce during typing.
6. **Smartwatch `excerpt`-first projection**: watchOS and Wear OS list syncs request at most 15 rows **without `body`**, downloading full `body` on-demand only when opening an uncached entry.
7. **0 bytes cloud audio**: Voice dictation stores UTF-8 text only.
8. **Automated 30-day soft-delete purge**: `public.prune_deleted_poesis_records()` scheduled via `pg_cron` (`prune_deleted_poesis_records_daily`, `15 3 * * *`).
9. **Apple `UserDefaults` protection**: Full poem archive lives in `poesis_cache_v1.json` inside the App Group container; only a `<3 KB` `PoesisWidgetSnapshot` is stored in `GroupDefaults` for Dashboard cards and `WidgetKit`.

---

## 2. Literary Formatting, Context Stamp & RO/EN Voice Commands

- **Entry Kinds**:
  - `poem`: hard line breaks preserved, stanza breaks (`\n\n`), optional `✦` stanza dividers, alignment (`leading`/`center`/`trailing`), epigraph (`subtitle`), verse & stanza count.
  - `prose`: editorial measure (~660pt/dp), optional Drop Cap on first paragraph, bold/italic/blockquote support.
  - `journal`: chronological `written_at`, mood tags, optional local **Context Stamp** (`context_meta` — location, weather/temp, moon phase, stress label, stardate — read strictly from local RAM caches with zero extra network calls).
- **Paper Presets (`style_json`)**: `midnight_ink`, `warm_parchment`, `obsidian_gold`, `aurora_glass`, `rose_velvet` (plus pure OLED `#000000` in LCARS mode).
- **RO/EN Voice Dictation & Optional Commands** (default ON, toggleable):
  - Reuses existing `FeedbackVoiceController` (extended backwards-compatibly with `appendSeparator` and `transformSpoken`).
  - Case-insensitive & diacritic-tolerant Unicode matching:
    - New stanza (`\n\n`): `strofă nouă` / `strofa noua` / `paragraf nou` / `new stanza` / `new paragraph`
    - New line (`\n`): `vers nou` / `linie nouă` / `linie noua` / `rând nou` / `rand nou` / `new line` / `next line`
  - **Windows 11 WinRT Safeguard**: `PoesisDetailPage` inspects `SpeechRecognizer.SupportedTopicLanguages` before constructing `SpeechRecognizer`; when `ro-RO` lacks a WinRT pack, it focuses the editor and guides cleanly to native Windows 11 Voice Typing (`Win+H`) without throwing `0x80045509`.
- **Poem Card Export (100% on-device)**: `ImageRenderer` PNG on iOS/macOS, Android `Canvas` PNG + Share Intent, WinUI `RenderTargetBitmap` + `BitmapEncoder` (`Pictures\PoesisCards\`).

---

## 3. Ecosystem Integrations

- **TagDoS & Notes**: Promote Quick Notes to Poesis (`source_tagdos_note_id`) and send Poesis entries/titles back to TagDoS Notes or Stream 1.
- **Loreen Veil**: Global (`loreenVeilApplyToPoesis = true` across `AppSettings`, `SettingsService`) + per-entry `is_veiled` lock, hold/toggle peek (respecting biometric gate where enabled), and widget veil support.
- **Prism Quotes**: `→ Poesis` selection action on iOS, macOS, and Android creates a journal reflection with the quoted text as epigraph.
- **Navigation Integrity**: The 5-pill phone dock (`FloatingGlassCapsule`) remains untouched. Poesis is accessed via Dashboard cards, `daily://poesis` deep links (`?entryId=...`, `?action=dictate`), macOS sidebar (`⌘⇧L`), WinUI sidebar (`Ctrl+⇧+O`), and dedicated **page/tag `8`** on watchOS & Wear OS (`About` shifted to `9`).

---

## 4. Platform Modules & OS Widgets

| Platform | Implementation | OS Widget |
| :--- | :--- | :--- |
| **DailyCore** | `PoesisModels.swift`, `PoesisStore.swift`, `PoesisTests.swift` | `PoesisWidgetSnapshot` (`GroupDefaults`) |
| **iOS** | `iOS/Daily/Views/Poesis/{PoesisMainView,PoesisFolioReaderView,PoesisEditorSheet,PoesisPoemCardRenderer,PoesisDashboardCard}.swift` | `iOS/DailyWidgets/PoesisWidget.swift` (`Small`/`Medium`/`Large` + Lock Screen) |
| **macOS** | `MacOS/Daily/Views/Poesis/{PoesisMainView,PoesisFolioReaderView,PoesisEditorSheet,PoesisPoemCardRenderer,PoesisDashboardCard}.swift` | `MacOS/DailyWidgets/PoesisWidget.swift` |
| **Android** | `core-model/PoesisModels.kt`, `core-database/{PoesisEntities,PoesisDao,PoesisRepository}.kt` (Room `v13→v14`), `core-network/PoesisRemoteService.kt`, `app/.../presentation/poesis/*` | `DailyPoesisGlanceWidget.kt` (`DailyPoesisGlanceReceiver`) |
| **Windows 11** | `Models/PoesisModels.cs`, `Services/{IPoesisService,PoesisService}.cs`, `WinUI/Daily.WinUI/Views/PoesisDetailPage.xaml(.cs)` | `DesktopPoesisWidgetView.xaml(.cs)` (`Daily.WidgetsHost.csproj`) |
| **watchOS** | `WatchPoesisModels.swift`, `WatchPoesisStore.swift`, `WatchPoesisView.swift` (pager tag `8`, Dashboard card) | — |
| **Wear OS** | `WatchPoesisRepository.kt`, `PoesisScreen.kt` (zero-alloc `ScalingLazyColumn`, `RO`/`EN` mic toggle, pager page `8`, Dashboard tile) | — |
