# Feedback Hub — Ecosystem Architecture & Implementation (2026)

## Overview

The **DayOne Feedback Hub** provides unified, privacy-first bug reporting, voice/text feedback capture, two-way user follow-up (`My Feedback`), a curated `Feature Board & Roadmap`, and a biometrically-protected native Admin Console across **Supabase Cloud**, **macOS**, **iOS**, **Android**, and **Windows 11 (WinUI 3)**.

---

## 1. Cloud Backend & Privacy/GDPR Architecture (`supabase/`)

### Database & Storage (`supabase/migrations/20261215000001_feedback_hub.sql`)
- **Zero Realtime Egress**: None of the Feedback Hub tables belong to `supabase_realtime`, eliminating WALRUS polling and background subscription egress.
- **Private Admin & Rate-Limit Schema (`private`)**:
  - `public.app_admins` (`user_id`, `role` in `admin | super_admin`), bootstrapped for the primary operator account (`32b8b75f-a0b0-4686-8519-f790f0b3822a`). All direct privileges are revoked from `PUBLIC`, `anon`, and `authenticated`.
  - `private.is_app_admin()` and RPC `public.check_is_feedback_admin()` (`SECURITY DEFINER`) allow authenticated clients to check admin UI visibility without exposing `app_admins`.
  - `private.feedback_rate_limits` + `public.check_and_record_feedback_rate_limit()` enforce per-user hourly submission quotas (`10/hour`).
- **Private Inbox & Attachments**:
  - `public.feedback_items`: Private user inbox with column-level RLS isolation keeping internal `admin_notes` hidden from end users while exposing `status`, `severity`, `ai_summary`, and `public_reply` for identified submissions.
  - `public.feedback_attachments`: Attachment metadata tracking active vs purged retention windows (`audio` 30-day TTL; screenshots/images 90–180-day TTL).
  - Private Supabase Storage bucket `feedback-attachments` with a strict `524288` B (512 KB) object cap and strict MIME allowlist (`image/jpeg`, `image/webp`, `audio/mp4`, `audio/aac`, `audio/m4a`, `audio/x-m4a`, `audio/ogg`, `audio/webm`).
- **Public Community Roadmap**:
  - `public.feedback_proposals` & `public.feedback_proposal_votes` with atomic upvote toggle RPC `public.toggle_proposal_vote(uuid)`.
- **Automated Hygiene**:
  - Daily `pg_cron` retention job `public.prune_expired_feedback_records()`.

### Edge Functions (`supabase/functions/`)
1. **`feedback-ingest`**:
   - Validates authenticated JWT session and enforces hourly rate limit (`10/hour`).
   - Sanitizes accidental PII inside `diagnostics_json`.
   - Mints short-lived Signed Upload URLs directly to private Storage so large binary payloads bypass Edge Function memory/egress.
   - Runs **Gemini 3.5 Flash Lite** auto-triage when server secret `GEMINI_API_KEY` is configured and `ai_consent = true`, automatically falling back to deterministic local classification/summarization when `GEMINI_API_KEY` is unset or AI consent is disabled.
2. **`feedback-admin`**:
   - Verifies `app_admins` membership before handling inbox listing, detail inspection, lazy Signed Media URL generation, status/severity/reply triage, promotion to `feedback_proposals` (respecting `allow_public_promotion` or explicit manual sanitization override), proposal status management, `sweep_expired_media`, and `ai_digest` executive clustering.
3. **`feedback-gdpr-delete`**:
   - Supports **GDPR Art. 17** permanent hard deletion by the owning user (`user_id == auth.uid()`) or admin, deleting Storage objects before removing database rows.

---

## 2. Decoupled Gemini API Architecture

By design decision, **Smart Briefing / Prism / News** and **Feedback Hub** remain **100% separated**:
- **Smart Briefing & Content AI**: Uses client-side BYOK keys (`AppSettings.geminiApiKey`). Never sent to Feedback Hub endpoints.
- **Feedback Hub AI Triage & Digests**: Runs strictly server-side inside `feedback-ingest` and `feedback-admin` using the Supabase Edge Function Secret `GEMINI_API_KEY`. Until `GEMINI_API_KEY` is set via Supabase Secrets (`npx supabase secrets set GEMINI_API_KEY=...`), both ingestion triage and Admin Digests run cleanly via deterministic fallback heuristics and surface `"DETERMINISTIC"` vs `"GEMINI AI"` badges in Admin UIs.

---

## 3. Shared Privacy, Voice & Quick Access Patterns Across Platforms

### On-Device Voice & Compressed Media
- **Default 0-Byte Voice**: Live on-device Speech-to-Text (`FeedbackVoiceController`) transcribes speech directly into the feedback body with zero audio bytes uploaded.
- **Optional Audio Clip**: Opt-in toggle (`<= 60s`, AAC-LC mono 16 kHz / 20 kbps target ~150 KB/min) auto-purged after 30 days.
- **Screenshot Capture & Local Redaction**:
  - Client-side compression enforces the `<= 512 KB` budget before signed upload.
  - On-device blur/blackout pixel redaction burns masks directly into rasterized image bytes before upload.
  - **Quick Orb Snapshot Flow**: Tapping the Quick Feedback Orb captures an in-RAM screenshot of the current screen prior to opening the composer and presents an opt-in one-click `"Attach"` suggestion chip (nothing is uploaded unless explicitly attached). On iOS, taking a hardware screenshot while in-app also offers a quick-capture banner.
- **Diagnostic Minimizer & PII Scrubber**:
  - Separate opt-in toggles for Basic Context (app version, OS, current module) vs scrubbed ring-buffer breadcrumbs, with `"Preview Exact JSON"` inspection prior to sending.

### Quick Access UX (Unified Entry Points)
- **Floating Liquid Glass Orb (`QuickFeedbackFloatingOrb`)**: Positioned beside `FloatingGlassCapsule` on iOS, macOS, Android, and Windows 11 (enabled by default; toggleable in Settings under Feedback Hub).
  - Tap -> immediate RAM snapshot + Quick Capture sheet pre-scoped to the active module.
  - Long-press / Context Menu / Right-click -> Send Feedback, My Feedback & Feature Board, and (when `isAdmin == true`) biometrically-protected Admin Hub.
- **Desktop Shortcuts & Sidebar**:
  - Dedicated Feedback Hub sidebar item and keyboard shortcut: `⌘⇧F` on macOS, `Ctrl+Shift+F` on Windows 11.
- **Admin Isolation**:
  - Admin controls remain hidden (`isAdmin == false` by default) and gated behind Face ID / Touch ID (`LAContext`), Android `BiometricPrompt`, or Windows Hello (`UserConsentVerifier`), locking on page exit / backgrounding.

---

## 4. Platform Modules

### Apple (`DailyCore`, `MacOS/Daily`, `iOS/Daily`)
- **`DailyCore`**: `FeedbackModels.swift`, `FeedbackDiagnosticsBuffer.swift`, `FeedbackMediaProcessor.swift`, `FeedbackService.swift`, `FeedbackVoiceController.swift`, and unit suite `DailyCore/Tests/DailyCoreTests/FeedbackHubTests.swift`.
- **macOS**: `MacOS/Daily/Views/Feedback/{FeedbackQuickCaptureSheet,FeedbackSettingsSection,FeedbackHubUserSheet,FeedbackAdminConsoleView,QuickFeedbackFloatingOrb}.swift`, wired into `RootView.swift`, `MacOSSidebarView.swift`, `MenuBarCompanionView.swift`, `SettingsView.swift`, and `DataSyncSettingsSection.swift`. `Daily.entitlements` includes `com.apple.security.device.audio-input` alongside Team-prefixed App Group `7LZ9ZT2Z5B.group.com.intellidream.daily`.
- **iOS**: `iOS/Daily/Views/Feedback/{FeedbackQuickCaptureSheet,FeedbackSettingsSection,FeedbackHubUserSheet,FeedbackAdminConsoleView,QuickFeedbackFloatingOrb}.swift`, wired into `RootView.swift` (with screenshot detection banner and `scenePhase` admin lock), `SettingsView.swift`, and `DataSyncSettingsSection.swift`.

### Android (`Android/`)
- **`core-model`**: `FeedbackModels.kt`, `FeedbackDiagnosticsBuffer.kt`, and unit tests `FeedbackHubModelTest.kt`.
- **`core-network`**: `FeedbackRepository.kt` (ingestion, signed uploads, My Feedback, Proposals + voting, Admin endpoints).
- **`app`**: `Android/app/src/main/java/com/intellidream/daily/presentation/feedback/{FeedbackMediaHelper,FeedbackVoiceController,QuickFeedbackFloatingOrb,FeedbackQuickCaptureSheet,FeedbackHubUserSheet,FeedbackAdminScreen}.kt`, wired into `SettingsScreen.kt` and `MainActivity.kt` with `RECORD_AUDIO` permission in `AndroidManifest.xml`.

### Windows 11 (`WinUI/Daily.WinUI`)
- **Models & Services**: `WinUI/Daily.WinUI/Models/FeedbackModels.cs` (`FeedbackCatalog`, DTOs, `FeedbackDiagnosticsBuffer`, `FeedbackMediaProcessor`), `WinUI/Daily.WinUI/Services/FeedbackService.cs` (Supabase REST/Edge transport, Windows Hello gating, preferences).
- **Views & Shell Integration**:
  - `FeedbackCaptureWindow.cs`: Mica-backed quick capture window with kind chips, module selector, `SpeechRecognizer` live dictation + compressed audio fallback, redaction editor, and JSON payload preview.
  - `FeedbackSettingsPage.xaml(.cs)`: Quick Orb toggle, `My Feedback` GDPR deletion, and `Feature Board & Roadmap` voting.
  - `FeedbackAdminPage.xaml(.cs)`: Fluent 2-column Admin Console with filters, lazy signed-URL `BitmapImage` / `MediaPlayerElement` playback, triage editor, proposal promotion, AI Digest dialog, Media Sweep, and Windows Hello toggle.
  - Wired into `SettingsPage.xaml(.cs)`, `DataSyncSettingsPage.xaml(.cs)`, `DesktopSidebarView.xaml(.cs)`, and `MainWindow.xaml(.cs)` (`BottomDockPanel` hosting `FloatingGlassCapsule` + `QuickFeedbackOrbButton` with right-click `MenuFlyout`, `Ctrl+Shift+F`, and `RenderTargetBitmap` + `BitmapEncoder` RAM capture).
