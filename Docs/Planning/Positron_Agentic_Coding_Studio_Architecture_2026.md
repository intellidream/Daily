# Positron (`daily://positron`) — Integrated Agentic Coding Studio & Multi-Platform Mission Control Architecture (2026)

> **Versiune:** 1.0 (Living Architecture & Implementation Blueprint)  
> **Data:** 19 Decembrie 2026  
> **Brand Ecosistem:** **Orbit · Positron** *(DayOne / Daily)*  
> **Nume & Origine:** Rețeaua neurală pozitronică (Star Trek: TNG) — risc trademark zero, armonie naturală cu **`Orbit`**, **`Cosmos`**, **`Prism`**, **`Constellation`** și **`Loreen`**  
> **Aliniere Strategică:** Document pereche cu [`Orbit_Private_Infrastructure_And_BYOC_Architecture_2026.md`](file:///Users/mihai/Source/Daily/Docs/Planning/Orbit_Private_Infrastructure_And_BYOC_Architecture_2026.md), [`Orbit_Constellation_Remote_And_Presence_2026.md`](file:///Users/mihai/Source/Daily/Docs/Features/Orbit_Constellation_Remote_And_Presence_2026.md), [`Orbit_MultiCam_Camera_Share.md`](file:///Users/mihai/Source/Daily/Docs/Features/Orbit_MultiCam_Camera_Share.md) și [`Prism_Assisted_Web_Studio_Architecture_2026.md`](file:///Users/mihai/Source/Daily/Docs/Features/Prism_Assisted_Web_Studio_Architecture_2026.md)

---

## Rezumat Executiv & Direcție Agreată

Obiectivul modulului **`Positron`** (`daily://positron`) este să aducă în ecosistemul **Orbit** un **studio minimalist de Agentic Coding** în spiritul aplicației **Antigravity App** *(explicit anti-VSCode, fără editor greu, LSP sau Electron)*, cu propriul tile dedicat (**`⌘0`** pe macOS / **`Ctrl+0`** pe Windows 11, activabil opt-in din *Settings → Modules*), care permite:

- Orchestrarea și monitorizarea misiunilor de coding pe **Antigravity** *(primar)*, **GitHub Copilot** *(secundar)*, **Claude Code**, **OpenAI Codex** și **Local AI** (`Ollama` / `LiteRT` / `Phi-Silica NPU`).
- **Voice-to-Agent („Walk & Code”)** și aprobări rapide **Human-in-the-Loop** direct de pe **Apple Watch Ultra 2**, **Pixel Watch 5 / OnePlus Watch 3**, **iPhone** și **Android**.
- **Quota Cockpit** unificat pentru vizualizarea cotelor și limitelor rămase pe modele/ferestre (`5h` / `weekly` / credite / cost tracked).
- **Execuție cross-machine** pe nodurile tale din Constellation (**`HAWKEYE`** macOS ARM64 și **`Winchester`** Windows 11 ARM64/x64).

### Cele 4 Decizii de Arhitectură Bătute în Cuie

| # | Decizie | Alegere Oficială | Justificare Tehnică |
| :---: | :--- | :--- | :--- |
| **1** | **Numele modulului** | **`Positron`** (`daily://positron`) | Inspirat din Star Trek TNG (*creierul pozitronic*), termen științific public cu risc trademark zero în store-uri, scurt pentru tile/ceas și aliniat cu `Orbit` / `Cosmos` / `Prism` / `Constellation` / `Loreen`. |
| **2** | **Transport & Egress** | **Loopback (`127.0.0.1`) + LAN Fast Lane (`_orbit-mesh._tcp`)** + **Lean Supabase Control Plane** *(Tailscale documentat opțional pentru Faza 4)* | Data plane-ul greu (token streaming, diff-uri, log-uri) nu atinge niciodată cloud-ul (`0 bytes` egress Supabase). Control plane-ul pentru 5G și ceasuri rămâne sub **`0.25 MB/zi`**. |
| **3** | **Daemon local (Engineering Node)** | **Go** (`PositronDaemon/` → binar static unic `positron-daemon`) | `~10–15 MB`, `< 20 MB` RAM idle, `0.0%` CPU idle, zero dependențe de runtime (fără venv Python sau Node obligatoriu), cross-compile nativ pentru macOS ARM64, Windows ARM64/x64 și Linux. |
| **4** | **Ordinea de lansare (MVP)** | **Faza 0** (`positron-daemon` + Antigravity) → **Faza 1** (`macOS` + `iOS` + `Apple Watch Ultra 2`) → **Faza 2** (`Android` + `Pixel Watch 5` / `OnePlus Watch 3` + `Windows 11`) → **Faza 3** (Multi-Provider + sinergii Orbit) → **Faza 4** (Tailscale opțional + Night Shift) | Livrează cel mai rapid fluxul complet end-to-end **„dictare voce de pe ceas → cod în worktree izolat pe Mac → aprobare de la încheietură”**, fără riscuri și fără regresii. |

### Invarianta Absolută (Zero-Regression Contract)

Nicio componentă introdusă de **Positron** nu are voie să degradeze sau să modifice contractele validate ale ecosistemului actual:
1. **`macOS` rămâne 100% App Sandbox** (`com.apple.security.app-sandbox = true`, semnat nativ cu `DEVELOPMENT_TEAM = 7LZ9ZT2Z5B` și container `7LZ9ZT2Z5B.group.com.intellidream.daily`). Zero `CODE_SIGNING_ALLOWED=NO`, zero execuție de binare externe din aplicația sandboxed.
2. **Bugetul actual Supabase Egress (`1.5 – 3.0 MB/zi` `Lean Health v2.1`)** rămâne intact: Positron adaugă `~0.02 – 0.05 MB/zi` pe LAN și `< 0.25 MB/zi` în regim remote 5G + voce ceas.
3. **`0.0%` Idle CPU** pe desktop și mobil când tile-ul Positron nu este deschis (fără WebSocket de streaming permanent, fără polling în fundal).
4. **Fluiditate `60/120 Hz` & Politica de Baterie Smartwatch**: zero WebSocket permanent pe `watchOS` / `Wear OS`, modele `@Immutable` + `remember(...)`, livrare obligatorie **`assembleRelease`** (cu R8) pe Wear OS.
5. **Opt-in pentru utilizatorii non-dezvoltatori**: toggle `positronEnabled` în *Settings → Modules*, astfel încât capsula de navigație și Dashboard-ul rămân aerisite pentru utilizatorii obișnuiți.

---

## 1. Audit Verificat al Mediului Gazdă & Tooling-ului (`HAWKEYE` — Decembrie 2026)

Verificarea directă pe MacBook Pro (`HAWKEYE`) confirmă următoarele capabilități reale disponibile în producție:

| Instrument | Status pe `HAWKEYE` | Cale / Versiune Verificată | Rol în Positron |
| :--- | :---: | :--- | :--- |
| **Antigravity CLI (`agy`)** | ✅ **Instalat & Autentificat** | `/Users/mihai/.gemini/bin/agy` (**v1.6.0**) | Motorul primar Faza 0/1 (execuție + streaming + cote + catalog modele) |
| **Ollama** | ✅ **Instalat** | `/usr/local/bin/ollama` | Motor Local AI pregătit pentru Faza 3 (`\$0`, 100% offline) |
| **Homebrew (`brew`)** | ✅ **Instalat** | `/opt/homebrew/bin/brew` | Instalare toolchain Go în Faza 0 (`brew install go`) |
| **Go (`go`)** | ⏳ **De instalat** | Lipsă curentă → `brew install go` | Compilare `PositronDaemon/` (Faza 0) |
| **Claude Code (`claude`)** | ⏳ **Absent local** | Neinstalat | Adapter opțional Faza 3 (auto-detectat via `exec.LookPath`) |
| **OpenAI Codex (`codex`)** | ⏳ **Absent local** | Neinstalat | Adapter opțional Faza 3 (auto-detectat via `exec.LookPath`) |
| **GitHub CLI / Copilot (`gh`, `copilot`)** | ⏳ **Absent local** | Neinstalat | Adapter opțional Faza 3 (CLI local + GitHub Cloud PR Agent) |

### 1.1 Capabilități Native Verificate pentru `agy` v1.6.0

1. **Mod Primar Interactiv — Agent Client Protocol (`agy acp --stdio --sandbox`)**:
   - Transport bidirecțional **JSON-RPC peste stdio** cu suport nativ pentru:
     - `session/request_permission` (aprobare interactivă Human-in-the-Loop fără a omorî procesul!);
     - `session/cancel` (anulare instantanee la nivelul turn-ului);
     - streaming live pentru `thoughts`, `tool_calls`, text și diff-uri;
     - `--process-per-session` (izolare completă a fiecărei misiuni în proces dedicat), `--add-dir` (atașare directoare worktree), `--sandbox` (restricții terminal OS).
2. **Mod Fallback / Batch — Headless Multi-Turn NDJSON (`agy -p`)**:
   - `agy -p --input-format stream-json --output-format stream-json --mode plan|accept-edits|auto --model <id> --effort <none|low|medium|high|xhigh|max> --sandbox --resume <id>`
   - Suportă suplimentar `--print-timeout`, `--json-schema`, `--project`, `--no-server` / `--server`, `--disable-slash-commands`.
3. **Catalog Dinamic de Modele (`agy models`)**:
   - Returnează dinamic modelele și nivelurile de efort disponibile pe contul autentificat (`gemini-4-neon-*`, `gemini-4-carbon-*`, `gemini-helium-*`, `gemini-4-hydrogen-*`, `gemini-pro-orchestrator-neon`, `gemini-pro-orchestrator`, `claude-opus-5-5-*`, `claude-sonnet-5-5-*`).
4. **Telemetrie Oficială de Cote (`agy usage --json`)**:
   - Endpoint oficial JSON verificat live pe `HAWKEYE` — returnează direct cotele rămase și timestamp-urile de reset, fără scraping fragil:

```json
{
  "conversation_id": "",
  "status": "SUCCESS",
  "response": "<rezumat tabelar TSV>",
  "duration_seconds": 0,
  "num_turns": 0,
  "usage": {
    "input_tokens": 0,
    "output_tokens": 0,
    "thinking_tokens": 0,
    "cache_read_tokens": 0,
    "total_tokens": 0
  },
  "command": {
    "name": "usage",
    "data": {
      "description": "Within each group, models share a weekly limit and a 5-hour limit...",
      "groups": [
        {
          "name": "Gemini Models",
          "description": "Gemini Neon, Gemini Carbon, Gemini Helium, Gemini Hydrogen, Orchestrator (Neon), Orchestrator (Carbon)",
          "buckets": [
            {
              "id": "gemini-weekly",
              "name": "Weekly Limit Remaining",
              "window": "weekly",
              "remaining_fraction": 0.7687,
              "reset_time": "2026-12-21T14:35:48Z"
            },
            {
              "id": "gemini-5h",
              "name": "Five Hour Limit Remaining",
              "window": "5h",
              "remaining_fraction": 0.9853,
              "reset_time": "2026-12-19T06:02:08Z"
            }
          ]
        },
        {
          "name": "Claude and GPT models",
          "description": "Claude Opus 5.5, Claude Sonnet 5.5",
          "buckets": [
            {
              "id": "3p-weekly",
              "name": "Weekly Limit Remaining",
              "window": "weekly",
              "remaining_fraction": 1.0
            },
            {
              "id": "3p-5h",
              "name": "Five Hour Limit Remaining",
              "window": "5h",
              "remaining_fraction": 1.0
            }
          ]
        }
      ]
    }
  }
}
```

> **Notă operațională:** `agy usage --json` funcționează pentru autentificările pe cont (Google AI Pro / Ultra / Workspace). În modul cu `GEMINI_API_KEY` brut, daemon-ul calculează și agregă local tokenii și costul estimat din evenimentele `usage` ale sesiunii.

---

## 2. Arhitectura Split pe 2 Niveluri („Mission Control UI” + „Positron Engineering Node”)

Exact după modelul validat în [`Orbit_MultiCam_Camera_Share.md`](file:///Users/mihai/Source/Daily/Docs/Features/Orbit_MultiCam_Camera_Share.md) și [`Orbit_Constellation_Remote_And_Presence_2026.md`](file:///Users/mihai/Source/Daily/Docs/Features/Orbit_Constellation_Remote_And_Presence_2026.md), separăm strict **interfața nativă App-Store-safe** de **motorul de execuție**:

```text
┌───────────────────────────────────────────────────────────────────────────────┐
│  TIER 1: ORBIT NATIVE APPS (100% App Sandbox & Store Safe, 0.0% Idle CPU)     │
│  macOS (⌘0) · Windows 11 (Ctrl+0) · iOS/SimulaDuo · Android/Fold · watchOS · Wear │
│  → Mission Control UI (stil Antigravity App, explicit anti-VSCode)            │
└──────────────────┬──────────────────────────────────────────┬─────────────────┘
                   │                                          │
   [DATA PLANE — 0 BYTES SUPABASE EGRESS]     [CONTROL PLANE — < 0.25 MB/zi]
   • Loopback 127.0.0.1:19850 (local)         • public.positron_nodes (TTL ≥15m)
   • Orbit LAN Fast Lane (_orbit-mesh._tcp)   • public.positron_missions (≤4KB)
   • Opțional (Faza 4): Tailscale / WireGuard • orbit-remote-dispatch (APNs/FCM)
   (streaming tokeni, thoughts, diff, log)    • iOS Dynamic Island Live Activity
                   │                                          │
                   ▼                                          ▼
┌───────────────────────────────────────────────────────────────────────────────┐
│  TIER 2: `positron-daemon` (Go Static Binary — ~10-15 MB, <20 MB RAM idle)    │
│  Rulează ca agent user-space: launchd (macOS) · Windows Service/Tray · systemd│
│  Noduri țintă: HAWKEYE (MacBook Pro) · Winchester (Windows 11) · Linux/HomeLab│
├───────────────────────────────────────────────────────────────────────────────┤
│  • Orbit Agent Protocol v1 (OAP/1) Server (HTTP/JSON + WebSocket)             │
│  • Unified Provider Adapter Interface:                                        │
│      [Antigravity `agy` ACP / stream-json]  (Faza 0/1)                        │
│      [GitHub Copilot CLI & Cloud PR Agent]  (Faza 3)                          │
│      [Claude Code `claude -p`]              (Faza 3)                          │
│      [OpenAI Codex `codex exec --json`]     (Faza 3)                          │
│      [Local AI: Ollama / LiteRT / Phi-Silica] (Faza 3)                        │
│  • Git Worktree Sandbox Manager (`positron/<slug>`)                           │
│  • Explicit Project Allowlist + Symlink Traversal Guard                       │
│  • Cryptographic Auth (Orbit JWT + HMAC/Ed25519 Pairing)                      │
│  • Quota Aggregator (TTL cache 15-30m, 0 background polling spam)             │
└───────────────────────────────────────────────────────────────────────────────┘
```

### 2.1 De ce macOS App Sandbox impune această arhitectură

- `MacOS/Daily/Daily.entitlements` menține strict `com.apple.security.app-sandbox = true`. O aplicație sandboxed **nu poate** porni arbitrar binare externe (`agy`, `git`, `xcodebuild`, `gradle`, `dotnet`), **nu poate** accesa arbitrar `~/Source/*` și **nu poate** citi credențialele CLI din `~/.gemini`, `~/.claude` sau `~/.codex`.
- Prin `com.apple.security.network.client` (deja permis și complet legal în Mac App Store), aplicația **`Daily.app`** comunică instant și sigur cu **`positron-daemon`** pe `http://127.0.0.1:19850` (când rulează local pe `HAWKEYE`) sau prin **`_orbit-mesh._tcp`** (când te conectezi de pe `Schmitz`, `Trapper`, `RADAR` sau `Winchester`).
- **Zero duplicare pe 6 platforme:** întreaga logică de invocare CLI, parsare stream-uri, worktree-uri și agregare cote trăiește într-un singur codebase Go (`PositronDaemon/`). Când un CLI își schimbă un flag, actualizăm doar daemon-ul, fără resubmisii în App Store sau Google Play.
- **Compatibilitate cu `Mode 0 (Local-Only)`**: în infrastructura privată Orbit ([`Orbit_Private_Infrastructure_And_BYOC_Architecture_2026.md`](file:///Users/mihai/Source/Daily/Docs/Planning/Orbit_Private_Infrastructure_And_BYOC_Architecture_2026.md)), Positron funcționează integral pe loopback/LAN cu **\$0 cost cloud**.

### 2.2 Contractul „Orbit Agent Protocol v1” (`OAP/1`)

Daemon-ul expune un API REST + WebSocket simplu, versionat și autentificat (`Authorization: Bearer <local-or-lan-token>` + semnătură opțională per dispozitiv pe LAN):

| Metodă & Endpoint | Scop | Payload / Comportament |
| :--- | :--- | :--- |
| `GET /v1/health` | Stare nod | `node_key`, `display_name`, `platform`, `daemon_version`, `uptime_sec`, `active_missions_count`, `lan_enabled`. |
| `GET /v1/providers` | Catalog provideri | Lista adaptoarelor cu `id`, `available` (`true/false`), `version`, `binary_path`, `models[]` (id, label, effort tiers, group). |
| `GET /v1/quotas?refresh=false` | Quota Cockpit | Snapshot-uri agregate din cache TTL (default `15 min`); `refresh=true` forțează interogare `agy usage --json` (rate-limited la max 1/30s). |
| `GET /v1/projects` | Proiecte permise | Doar repo-urile din allowlist: `slug`, `display_name`, `default_branch`, `current_branch`, `is_dirty`, `active_worktrees_count`. *(Fără arbori de fișiere în listă.)* |
| `POST /v1/missions` | Lansare misiune | Creează misiune + opțional `git worktree` izolat: `project_slug`, `provider`, `model`, `effort`, `mode` (`plan` \| `safe-worktree` \| `auto-sandbox`), `use_worktree`, `prompt`, `source_device_key`, `source_device_name`. |
| `GET /v1/missions` | Listă misiuni | Filtrare după `status`, `project_slug`, `pinned`, limită implicită `50`. |
| `GET /v1/missions/:id` | Detaliu misiune | Metadata completă, istoric turn-uri, `pending_approval`, `usage`, `files_changed[]`, `summary_markdown`. |
| `GET /v1/missions/:id/diff` | Unified Diff | `git diff` complet (read-only) între baza worktree-ului și starea curentă, capabil de paginație per fișier. |
| `POST /v1/missions/:id/prompt` | Follow-up turn | Continuă conversația existentă (ACP session sau `--resume`). |
| `POST /v1/missions/:id/approve` | Răspuns permisiune | `{ "request_id": "...", "decision": "allow" \| "allow_session" \| "deny", "signature": "..." }`. |
| `POST /v1/missions/:id/cancel` | Oprire imediată | Trimite `session/cancel` și termină curat subprocesul dacă nu răspunde în `3s`. |
| `POST /v1/missions/:id/worktree/merge` | Integrare branch | Merge controlat (verifică conflicte, opțional fast-forward / squash). |
| `POST /v1/missions/:id/worktree/pr` | Creare PR | Creează Pull Request (când `gh` / GitHub token este configurat). |
| `POST /v1/missions/:id/worktree/discard` | Curățare worktree | Șterge worktree-ul și branch-ul izolat fără a atinge `main`. |
| `WS /v1/missions/:id/stream` | Streaming live | Evenimente JSON/NDJSON unificate (detaliate mai jos). |

#### Schema Evenimentelor Unificate (`WS /v1/missions/:id/stream`)

Toate adaptoarele (Antigravity, Copilot, Claude, Codex, Ollama) traduc output-ul lor nativ către exact aceste 10 tipuri de evenimente:

```json
{ "seq": 42, "ts_ms": 1766106000123, "mission_id": "m_01J...", "type": "...", "data": {} }
```

- `thought_delta` — delta din blocul de raționament (colapsabil în UI).
- `text_delta` — delta din răspunsul final al agentului.
- `tool_start` — nume tool, argumente sanitizate (fără secrete), timestamp.
- `tool_output` — chunk-uri `stdout`/`stderr` limitate/trunchiate (ex. max 8 KB/event, buffer circular per turn).
- `tool_end` — exit code, durată ms, rezumat scurt.
- `diff_updated` — lista actualizată `files_changed[]` (`path`, `additions`, `deletions`, `status`).
- `permission_request` — `request_id`, `kind` (`shell` | `file_write` | `git_push` | `network`), `title`, `command_preview`, `risk_level`, `expires_at`.
- `usage_update` — `input_tokens`, `output_tokens`, `thinking_tokens`, `cache_read_tokens`, `estimated_cost_usd`.
- `turn_complete` — `status` (`completed` | `cancelled` | `failed`), `summary_markdown`, `duration_seconds`, `build_status`.
- `error` — cod eroare normalizat (`auth_required`, `quota_exhausted`, `timeout`, `binary_missing`, `worktree_conflict`) + mesaj clar și acțiune sugerată (ex. *switch provider*).

### 2.3 Puntea cu `OrbitLanFastLaneService` (`_orbit-mesh._tcp`)

- Reutilizăm mecanismul mDNS/Bonjour/NSD/DNS-SD existent din [`OrbitLanFastLaneService.swift`](file:///Users/mihai/Source/Daily/DailyCore/Sources/DailyCore/Services/OrbitLanFastLaneService.swift) (TXT record/capability suplimentară `positron_port=19850`, protejat cu același token SHA-256 derivat din `userId` + pairing token per nod).
- **Flux automat de rutare pe client:**
  1. **Același Mac/PC** → conectare directă `127.0.0.1:19850` (`< 1 ms`, `0 bytes` Supabase).
  2. **Peer vizibil în LAN (`_orbit-mesh._tcp`)** → HTTP/WS direct la nod (`< 10 ms`, `0 bytes` Supabase).
  3. **Off-LAN / 5G / Smartwatch** → fallback transparent către **Lean Supabase Control Plane** (`positron_nodes` + `positron_missions` + `orbit-remote-dispatch`).

---

## 3. Matricea Realistă Provider cu Provider (Execuție + Cote)

| Provider | Fază | Mecanism de Execuție Headless / Streaming | Sursă Cote & Limite Rămase | Limitări & Onestitate Tehnică |
| :--- | :---: | :--- | :--- | :--- |
| **1. Antigravity** *(Primar)* | **Faza 0/1** | **Primar:** `agy acp --stdio --sandbox` (JSON-RPC bidirecțional cu permisiuni live & cancel).<br>**Fallback:** `agy -p --input-format stream-json --output-format stream-json --mode ... --resume <id>`.<br>**Opțional:** Plugin Python `google-antigravity` SDK (doar dacă e nevoie de LiteRT). | ✅ **Oficial & Exact:** `agy usage --json` (`command.data.groups[].buckets[]` cu `remaining_fraction` și `reset_time` pe ferestre `5h` & `weekly`, pentru `Gemini Models` și `Claude and GPT models`).<br>În modul raw `GEMINI_API_KEY`: contor local tokeni din evenimentele SDK. | **Fezabilitate 95%.** Verificat live pe `HAWKEYE` (`agy v1.6.0`). Necesită sesiune `agy login` activă pe nod. |
| **2. GitHub Copilot** *(Secundar)* | **Faza 3** | **Local:** Copilot CLI headless / SDK (server headless cu `COPILOT_CONNECTION_TOKEN`).<br>**Cloud (când Mac/PC sunt închise):** GitHub Cloud Coding Agent prin REST/GraphQL Issues & PRs. | ⚠️ **Hibrid:**<br>• **Org / Enterprise:** oficial `GET /orgs/{org}/copilot/usage` (AI credits, tokeni, sesiuni).<br>• **Cont Personal (Pro / Pro+):** nu există API REST public oficial → afișăm onest **Tracked / Estimated + Reset Date + link `github.com/settings/billing`**. | **Fezabilitate 85%.** Aplicația **nu** trebuie să depindă rigid de rute interne nedocumentate (`copilot_internal/*`), pentru a nu se rupe la schimbări GitHub. |
| **3. Claude Code** *(Anthropic)* | **Faza 3** | `claude -p "<prompt>" --output-format stream-json --verbose --include-partial-messages` + `--resume <session_id>`, `--allowedTools`. Emite NDJSON live + `total_cost_usd`. | ⚠️ **Hibrid:**<br>• **API Key:** exact (`total_cost_usd` per run + headere `anthropic-ratelimit-*` + Usage API).<br>• **Pro / Max OAuth:** agregare locală din log-urile de sesiune (fereastră mobilă `5h`) + captură automată `reset_time` la HTTP `429`. | **Fezabilitate 90%.** Mapare 1:1 peste evenimentele `OAP/1`. |
| **4. OpenAI Codex** *(OpenAI)* | **Faza 3** | `codex exec --json "<prompt>"` (JSONL live cu `stdout`/`stderr` separate curat) + `--output-schema`. | ⚠️ **Hibrid:**<br>• **API Key (`OPENAI_API_KEY` / `CODEX_API_KEY`):** exact (Usage/Costs API + metrici din JSONL).<br>• **ChatGPT Plus/Pro OAuth:** agregare din rollout logs `~/.codex/sessions/YYYY/MM/DD/` + detecție `429` reset. | **Fezabilitate 90%.** Separarea `stdout`/`stderr` îl face foarte curat pentru daemon. |
| **5. Local / Sovereign AI** | **Faza 3** | **Ollama** (`/usr/local/bin/ollama`, deja instalat pe `HAWKEYE`), **Antigravity SDK `LiteRTAgentConfig`** (Gemma 4), **Windows 11 `Phi-Silica NPU`** (integrare cu `ai_offload_request` din Orbit Constellation M4). | ✅ **Exact Local:** Cotă `∞`, cost `\$0`, plus telemetrie VRAM/RAM, `tok/s` și `%` fereastră context. | **Fezabilitate 95%.** Ideal pentru task-uri offline, commit messages și triaj rapid fără consum de cotă cloud. |

> **Auto-Detection & Graceful Degradation:** La pornire, `positron-daemon` scanează fiecare binar via `exec.LookPath` și căi standard (`/Users/<user>/.gemini/bin`, `/opt/homebrew/bin`, `/usr/local/bin`, `%LOCALAPPDATA%`). Providerii neinstalați raportează `available: false` fără erori sau log spam.

---

## 4. Schema Lean Supabase Control Plane, Buget Egress & Push Notifications

Control plane-ul cloud este activat **doar** pentru sincronizarea nodurilor, trimiterea comenzilor remote (5G / ceasuri), aprobări Human-in-the-Loop și rezumate compacte. **Niciun stream token-by-token, niciun `stdout` de build și niciun diff brut nu trece prin Supabase.**

### 4.1 Draft Migrație SQL (`supabase/migrations/202612XX000001_positron_control_plane.sql`)

```sql
-- Positron Control Plane (Lean Metadata & Remote Dispatch ONLY)
-- Zero raw token streaming, zero build stdout, zero binary logs.

CREATE TABLE IF NOT EXISTS public.positron_nodes (
  id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
  user_id uuid NOT NULL REFERENCES auth.users(id) ON DELETE CASCADE,
  device_key text NOT NULL,
  display_name text NOT NULL,
  platform text NOT NULL CHECK (platform IN ('macos', 'windows', 'linux')),
  daemon_version text NOT NULL,
  status text NOT NULL DEFAULT 'offline' CHECK (status IN ('online', 'busy', 'offline')),
  lan_host text,
  lan_port integer CHECK (lan_port IS NULL OR (lan_port > 0 AND lan_port < 65536)),
  capabilities_json jsonb NOT NULL DEFAULT '{}'::jsonb,
  -- Strict allowlisted slugs/names/branches ONLY (no file trees, <= ~2 KB)
  projects_json jsonb NOT NULL DEFAULT '[]'::jsonb
    CHECK (octet_length(projects_json::text) <= 4096),
  providers_json jsonb NOT NULL DEFAULT '[]'::jsonb
    CHECK (octet_length(providers_json::text) <= 4096),
  -- Aggregated quota snapshot (<= ~2 KB, daemon enforces TTL >= 15 min)
  quota_snapshot_json jsonb NOT NULL DEFAULT '{}'::jsonb
    CHECK (octet_length(quota_snapshot_json::text) <= 4096),
  quota_updated_at timestamptz,
  last_seen_at timestamptz NOT NULL DEFAULT timezone('utc'::text, now()),
  created_at timestamptz NOT NULL DEFAULT timezone('utc'::text, now()),
  updated_at timestamptz NOT NULL DEFAULT timezone('utc'::text, now()),
  UNIQUE (user_id, device_key)
);

CREATE TABLE IF NOT EXISTS public.positron_missions (
  id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
  user_id uuid NOT NULL REFERENCES auth.users(id) ON DELETE CASCADE,
  target_node_key text NOT NULL,
  source_device_key text NOT NULL,
  source_device_name text NOT NULL,
  project_slug text NOT NULL,
  provider text NOT NULL,
  model text,
  effort text,
  execution_mode text NOT NULL DEFAULT 'safe-worktree'
    CHECK (execution_mode IN ('plan', 'safe-worktree', 'auto-sandbox')),
  worktree_branch text,
  title text,
  prompt_text text NOT NULL CHECK (char_length(prompt_text) <= 8000),
  status text NOT NULL DEFAULT 'queued'
    CHECK (status IN ('queued', 'running', 'awaiting_approval', 'completed', 'failed', 'cancelled')),
  -- Compact Human-in-the-Loop approval gate (<= 1 KB)
  pending_approval_json jsonb
    CHECK (pending_approval_json IS NULL OR octet_length(pending_approval_json::text) <= 1024),
  approval_decision_json jsonb
    CHECK (approval_decision_json IS NULL OR octet_length(approval_decision_json::text) <= 512),
  -- Strictly capped executive summary & changed file manifest
  summary_markdown text
    CHECK (summary_markdown IS NULL OR octet_length(summary_markdown) <= 4096),
  files_changed_json jsonb
    CHECK (files_changed_json IS NULL OR octet_length(files_changed_json::text) <= 2048),
  pr_url text,
  usage_json jsonb
    CHECK (usage_json IS NULL OR octet_length(usage_json::text) <= 1024),
  is_pinned boolean NOT NULL DEFAULT false,
  created_at timestamptz NOT NULL DEFAULT timezone('utc'::text, now()),
  updated_at timestamptz NOT NULL DEFAULT timezone('utc'::text, now()),
  expires_at timestamptz NOT NULL DEFAULT (timezone('utc'::text, now()) + interval '14 days')
);

-- Indexes tuned for lean dashboard & daemon queue polling
CREATE INDEX IF NOT EXISTS idx_positron_nodes_user_seen
  ON public.positron_nodes (user_id, last_seen_at DESC);

CREATE INDEX IF NOT EXISTS idx_positron_missions_user_updated
  ON public.positron_missions (user_id, updated_at DESC);

CREATE INDEX IF NOT EXISTS idx_positron_missions_queue
  ON public.positron_missions (user_id, target_node_key, status)
  WHERE status IN ('queued', 'awaiting_approval');

-- Strict RLS (anon completely revoked)
ALTER TABLE public.positron_nodes ENABLE ROW LEVEL SECURITY;
ALTER TABLE public.positron_missions ENABLE ROW LEVEL SECURITY;

REVOKE ALL ON TABLE public.positron_nodes FROM anon;
REVOKE ALL ON TABLE public.positron_missions FROM anon;

CREATE POLICY positron_nodes_owner_all
  ON public.positron_nodes FOR ALL TO authenticated
  USING ((SELECT auth.uid()) = user_id)
  WITH CHECK ((SELECT auth.uid()) = user_id);

CREATE POLICY positron_missions_owner_all
  ON public.positron_missions FOR ALL TO authenticated
  USING ((SELECT auth.uid()) = user_id)
  WITH CHECK ((SELECT auth.uid()) = user_id);

-- Updated-at triggers (reusing existing project trigger helper or local fn)
CREATE OR REPLACE FUNCTION public.positron_touch_updated_at()
RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  NEW.updated_at := timezone('utc'::text, now());
  RETURN NEW;
END;
$$;

CREATE TRIGGER trg_positron_nodes_updated_at
  BEFORE UPDATE ON public.positron_nodes
  FOR EACH ROW EXECUTE FUNCTION public.positron_touch_updated_at();

CREATE TRIGGER trg_positron_missions_updated_at
  BEFORE UPDATE ON public.positron_missions
  FOR EACH ROW EXECUTE FUNCTION public.positron_touch_updated_at();

-- Summary defensive truncation guard (never reject a completed mission due to verbose summary)
CREATE OR REPLACE FUNCTION public.positron_guard_mission_payload()
RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
  IF NEW.summary_markdown IS NOT NULL AND octet_length(NEW.summary_markdown) > 4096 THEN
    NEW.summary_markdown := convert_from(substring(convert_to(NEW.summary_markdown, 'UTF8') FROM 1 FOR 4000), 'UTF8') || E'\n\n… [trunchiat — deschide pe LAN/local pentru raportul complet]';
  END IF;
  RETURN NEW;
END;
$$;

CREATE TRIGGER trg_positron_missions_guard
  BEFORE INSERT OR UPDATE ON public.positron_missions
  FOR EACH ROW EXECUTE FUNCTION public.positron_guard_mission_payload();

-- Realtime publication: metadata changes ONLY (zero token streaming!)
ALTER PUBLICATION supabase_realtime ADD TABLE public.positron_nodes;
ALTER PUBLICATION supabase_realtime ADD TABLE public.positron_missions;

-- Hourly pg_cron auto-pruning (preserves pinned missions)
SELECT cron.schedule(
  'positron_missions_prune_expired',
  '17 * * * *',
  $$DELETE FROM public.positron_missions WHERE is_pinned = false AND expires_at < timezone('utc'::text, now());$$
);
```

### 4.2 Extensii `supabase/functions/orbit-remote-dispatch/index.ts`

Reutilizăm infrastructura existentă APNs HTTP/2 (`.p8` ES256) + FCM HTTP v1 (OAuth2 RS256) adăugând doar 3 acțiuni noi:

| `action` | Țintă | Comportament APNs / FCM |
| :--- | :--- | :--- |
| **`positron_approval_needed`** | iPhone, Apple Watch Ultra 2, Android, Wear OS | Categorie interactivă APNs **`POSITRON_APPROVAL`** cu butoane **`Approve`** / **`Deny`** (și `interruption-level: time-sensitive`), respectiv FCM **`HIGH`** priority notification actions. Include `mission_id`, `request_id`, `command_preview` (`<= 160` chars). |
| **`positron_mission_done`** | Dispozitivul sursă + telefon | Notificare concisă (`Daily · Build verde · 2 fișiere modificate`) + rezumat de 1–2 propoziții pentru playback TTS pe căști/ceas. |
| **`positron_wake_node`** | Nodul țintă (`HAWKEYE` / `Winchester`) | Semnal push pentru trezirea sincronizării daemon-ului sau alertă dacă nodul e offline (`queued`). |

- **iOS Dynamic Island Live Activity:** reutilizăm câmpul existent `orbit_devices.live_activity_token` pentru a actualiza discret starea misiunii active pe ecranul blocat al iPhone-ului (`Positron · Daily · Running tests · 2m` → `Needs Approval` / `Green Build`).

### 4.3 Calcul Realist al Bugetului Supabase Egress

| Scenariu Zilnic | Ce circulă prin Supabase | Egress Estimat / Zi | % din bugetul actual (`1.5–3.0 MB/zi`) |
| :--- | :--- | :---: | :---: |
| **Acasă / Birou (LAN + Loopback)** | Doar update `positron_nodes` (quota snapshot `< 2 KB` la 15–30 min) + status heartbeat minimal | **`~0.02 – 0.05 MB`** | `< 2%` |
| **Remote 5G + 10 comenzi vocale de pe ceas** | 10 × (`INSERT` prompt `~1 KB` + `UPDATE` status `~0.5 KB` + approval `~1 KB` + summary `~3–4 KB` + sync Realtime `~3 KB`) + quota snapshots | **`~0.10 – 0.25 MB`** | `< 8%` |
| **Streaming live tokeni / log-uri `xcodebuild` / diff** | **Interzis prin Supabase** (exclusiv Loopback / LAN Fast Lane / viitor Tailscale) | **`0.00 MB`** | **`0%`** |

---

## 5. Securitate, Sandboxing & Izolare Git Worktree

Execuția autonomă de comenzi declanșată remote de pe telefon sau ceas cere măsuri stricte de protecție:

1. **Explicit Project Allowlist (`~/.config/orbit-positron/config.yaml`)**:
   - Daemon-ul refuză categoric orice cale din afara folderelor înregistrate explicit de utilizator (ex. `Daily: /Users/mihai/Source/Daily`).
   - Protecție la symlink traversal (`filepath.EvalSymlinks` verificat înainte de orice operațiune Git/CLI).
2. **Git Worktree Isolation by Default**:
   - Orice misiune lansată remote (sau marcată *Isolated*) rulează automat într-un worktree dedicat (`<repo-parent>/.positron-worktrees/<slug-id>`, branch `positron/<slug>`).
   - **Modificările nesalvate din working copy-ul tău curent (`main`) nu sunt atinse niciodată.**
   - La final ai 4 acțiuni sigure: **`Merge`**, **`Create PR`**, **`Open in Antigravity`** sau **`Discard Worktree`**.
3. **3 Profile de Permisiuni (aliniate cu Antigravity App)**:
   - **`plan`** — read-only strict (investigație, arhitectură, audit, fără editări de fișiere sau comenzi shell).
   - **`safe-worktree`** *(default pentru voce / remote)* — editări libere **doar** în worktree-ul izolat + cere aprobare umană pentru comenzi shell sensibile, `git push`, ștergeri și migrații DB.
   - **`auto-sandbox`** — execuție autonomă folosind **`agy --sandbox`** în interiorul worktree-ului izolat.
4. **Semnare Criptografică & Biometrie**:
   - La pairing-ul unui dispozitiv cu nodul `positron-daemon`, se schimbă un secret/cheie **Ed25519 / HMAC** stocată local (pe macOS în `GroupDefaults` `7LZ9ZT2Z5B.group.com.intellidream.daily` conform regulii Zero-Prompt).
   - Acțiunile cu risc ridicat (`git push`, `rm -rf`, deploy, migrații SQL) cer **biometrie opțională** (Face ID / Touch ID / Watch Unlock) înainte de semnarea aprobării.
5. **Zero Scăpări de Secrete (Redaction Filter)**:
   - Înainte de a scrie `summary_markdown`, `pending_approval_json` sau `files_changed_json` în Supabase, daemon-ul aplică un filtru de redactare pentru `.env`, token-uri Bearer, chei `sk-*`, `AIza*`, `ghp_*` și blocuri PEM.

---

## 6. Design UX Minimalist („Antigravity App” — Explicit Anti-VSCode)

### 6.1 Ce CONSTRUIM vs. Anti-Scope Asumat

| ✅ În Scope (`Positron`) | ❌ Anti-Scope Intenționat |
| :--- | :--- |
| **Mission Rail** (misiuni grupate pe proiect, filtre `Active` / `Needs Approval` / `Done` / `Pinned`) | Editor de cod greu (Monaco / CodeMirror / Electron) |
| **Streaming Agent Canvas** (markdown curat, blocuri colapsabile *Thinking*, timeline compact *Tool Calls*) | Engine LSP / IntelliSense / Autocomplete |
| **Approval Cards** (`Allow` / `Allow for Session` / `Deny` cu risk badge și comandă exactă) | Debugger interactiv / Breakpoints |
| **Auxiliary Drawer Compact** (3 tab-uri light: **Diff read-only**, **Artifacts/Plans**, **Git/Checks**) | Terminal emulator complet (PTY bash în app) |
| **Unified Quota Cockpit** (bare `5h` & `weekly`, reset countdown, per-group & per-provider) | Browser de fișiere / tree explorer complet al IDE-ului |
| **1-Tap Escape Hatch**: *Open in Antigravity / Terminal / Xcode / VS Code* direct pe worktree | Stocare locală de modele LLM în interiorul aplicațiilor mobile |

### 6.2 Adaptare Nativă per Platformă

- **macOS (`MacOS/`) — 100% App Sandbox (`⌘0`)**:
  - Tile `NavigationTab.positron` în [`FloatingGlassCapsule.swift`](file:///Users/mihai/Source/Daily/MacOS/Daily/DesignSystem/FloatingGlassCapsule.swift) (opt-in în Settings) + card compact opțional în `MenuBarExtra` (indicator activ misiune + bare mini cote `Gemini` / `3P`).
  - Layout adaptiv Liquid Glass pe 3 coloane (Mission Rail · Agent Canvas · Auxiliary Drawer colapsabil) + buton **Open in Antigravity / Xcode / Terminal**.
- **iOS (`iOS/` + `SimulaDuo` Foldable)**:
  - Compact: listă misiuni + chat/stream detail + Composer cu voce nativă + bottom sheet pentru Diff & Quota.
  - Foldable (`SimulaDuo`): Dual-pane `Mission Rail | Canvas`.
  - **Dynamic Island / Live Activity** + notificări interactive **`Approve` / `Deny`**.
- **watchOS (`Apple Watch Ultra 2`) — Faza 1**:
  - Zero WebSocket în fundal; citire `< 1 ms` din `UserDefaults` cache (`@Immutable` snapshot).
  - Card rapid în **Dashboard Cockpit (`page 0`)** + ecran dedicat: **Dictare Voce OS → Preview (`Daily · AGY Neon · HAWKEYE`) → 1-Tap Confirm** → 1 request HTTPS (`~500 B`) + wake push.
  - Notificări interactive **`Approve` / `Deny`** + rezumat **TTS** opțional la finalizare.
- **Android (`Trapper` + `RADAR` Foldable) & Wear OS (`Pixel Watch 5` / `OnePlus Watch 3`) — Faza 2**:
  - Paritate completă UI Material / Liquid Glass, Dual-Pane pe `RADAR`, FCM actionable notifications.
  - Pe Wear OS: zero-allocation `remember(...)` în `ScalingLazyColumn`, butoane `maxLines = 1, softWrap = false`, livrare strictă **`./gradlew assembleRelease`** (R8).
- **Windows 11 (`WinUI 3`, `Winchester`) — Faza 2**:
  - Shortcut `Ctrl+0`, Fluent/Mica 3-column layout, opțiune de supervizare automată `positron-daemon.exe` (x64/ARM64) sau conectare LAN la `HAWKEYE`. Integrare nativă `Phi-Silica NPU` în Faza 3.

### 6.3 Sinergii Unice cu Ecosistemul Orbit

- **TagDoS → Positron:** pill-urile `#dev` / `#bug` / `#code` primesc buton 1-tap **„Dispatch to Positron”**; misiunea atașează automat link-ul de commit/PR înapoi pe task.
- **Prism → Positron:** din orice GitHub Issue, documentație API sau stack trace deschis în Prism → 1-tap **„Send to Positron”** atașează textul curățat + captura relevantă în Composer.
- **Orbit Constellation Multi-Node:** din același Composer (Mac, iPhone sau Ceas), alegi **`HAWKEYE`** (iOS/macOS/Android) sau **`Winchester`** (WinUI 3 ARM64 / Phi-Silica).
- **Loreen Veil Integration:** când Global Loreen Veil este activ, Positron maschează automat numele repo-urilor sensibile, prompt-urile și metricile de cost pentru protecție anti-shoulder-surfing.
- **Smart Quota Router („Impulse vs. Warp”) + Fallback:** task-uri mici (commit messages, explicații) rutate automat spre `Hydrogen` / `Ollama` (cotă premium `0`); la epuizarea ferestrei `5h`, buton 1-tap **„Continue mission on Copilot / Claude / Codex”** cu transfer compact al contextului.
- **Morning Dev Briefing & Readiness Safety Guard:** sumar opțional dimineața cu misiunile nocturne și reset-urile de cotă; opțional (bazat pe `ReadinessEngine`), mod nocturn/stres ridicat care trece automat misiunile în `plan` sau cere biometrie la `push`.

---

## 7. Extensie Viitoare (Doar Documentată — Faza 4): Tunel Direct Tailscale / WireGuard

> **Status:** Documentată intenționat, **neimplementată** în MVP. Se activează doar după validarea completă a Fazelor 0–3 pe Loopback + LAN Fast Lane + Lean Supabase Control Plane.

Pentru utilizatorii care rulează deja **Tailscale** sau **WireGuard** pe `HAWKEYE` / `Winchester` și telefon:
- **Configurare:** câmp opțional `remote_direct_url` (ex. `http://hawkeye.tailnet-xxxx.ts.net:19850` sau HTTPS Tailscale MagicDNS) în setările nodului Positron.
- **Comportament:** când telefonul este în afara Wi-Fi-ului de acasă (`5G`), aplicația încearcă un probe rapid (`400 ms`) către `remote_direct_url` înainte de a folosi Supabase:
  - Dacă răspunde → streaming live complet token-by-token și diff viewer direct pe 5G cu **`0 bytes` Supabase egress**!
  - Dacă nu răspunde → fallback instantaneu și invizibil către Lean Supabase Control Plane.
- **Zero schimbări de protocol:** folosește exact același API `OAP/1` și aceeași autentificare criptografică.

---

## 7.1 Distribuția în Producție (Zero-Manual-Start pentru Utilizatori Viitori)

Deoarece `MacOS/Daily.app` rămâne 100% în `App Sandbox` pentru Mac App Store, **utilizatorii finali NU trebuie să pornească niciodată un daemon manual din Terminal**:

| Platformă / Scenariu | Mecanism de Pornire & Pairing | Experiența Utilizatorului |
| :--- | :--- | :--- |
| **macOS (App Store / Producție)** | Companion separat semnat Developer ID + Apple Notarized (**`Positron Engine.app`**, descărcabil de pe `orbit.intellidream.com/positron` sau `brew install --cask orbit-positron`), folosind **`SMAppService.mainApp.register()`** (*Start at Login* nativ macOS) + iconiță Menu Bar. | Deschide o singură dată → alege repo-urile din Finder → click **„Pair with Orbit”** (`daily://positron/pair?url=...&token=...` + QR pentru telefon). Zero Terminal, zero YAML, zero pornire manuală la reboot. |
| **Windows 11 (`WinUI 3` `runFullTrust`)** | `positron-daemon-win-arm64.exe` / `x64.exe` inclus direct în pachetul MSIX. | `Daily.WinUI` îl pornește, monitorizează și împerechează automat și silențios la activarea Positron. |
| **Beta / Dev (`HAWKEYE` azi)** | Script 1-command [`PositronDaemon/scripts/install-macos-agent.sh`](file:///Users/mihai/Source/Daily/PositronDaemon/scripts/install-macos-agent.sh) (`launchd` `RunAtLoad = true`, `KeepAlive = true`). | Rulează permanent după login și face auto-pairing prin `daily://positron/pair` (`--pair`). |
| **Utilizatori fără daemon local** | Modul **opt-in**; în Faza 3 pot utiliza direct **Cloud-Direct** (GitHub Copilot Cloud PR Agent / BYOK API). | Zero instalare locală necesară pentru cei care nu vor execuție pe mașina proprie. |

---

## 8. Roadmap de Implementare în 5 Faze & Gate-uri de Verificare

| Fază | Livrabile Concrete | Fișiere / Module Noi & Afectate | Gate-uri Obligatorii de Verificare |
| :--- | :--- | :--- | :--- |
| **Faza 0** *(Core Daemon + AGY)* | 1. Instalare `go` (`brew install go`).<br>2. Scaffolding `PositronDaemon/` (Go module, config YAML allowlist, pairing auth, Git Worktree Manager, Redaction Filter).<br>3. Server `OAP/1` (`127.0.0.1:19850` + WS streaming).<br>4. Adapter **Antigravity** (`agy acp --stdio --sandbox` + fallback `agy -p stream-json` + parser oficial `agy usage --json` + `agy models`).<br>5. Serviciu `launchd` opțional pe `HAWKEYE`. | `PositronDaemon/cmd/positron-daemon/`, `PositronDaemon/internal/{api,auth,config,worktree,quota,adapters/antigravity}/` | `go test ./...` (unit + worktree isolation + mock ACP + parser `agy usage --json`); test live pe `HAWKEYE`: `GET /v1/quotas` returnează cotele reale `Gemini`/`3P`, misiune test `plan` + `safe-worktree` în repo temporar. |
| **Faza 1** *(MVP Apple End-to-End)* | 1. `DailyCore`: `PositronModels.swift`, `PositronClient.swift` (Loopback/LAN + Lean Supabase fallback), `PositronStore.swift`, unit tests.<br>2. Migrație Supabase `positron_nodes` + `positron_missions` (`pg_cron`, RLS, truncation guard) + extensii `orbit-remote-dispatch` (`positron_approval_needed`, `positron_mission_done`).<br>3. `macOS`: `NavigationTab.positron` (`⌘0`, opt-in), 3-column Liquid Glass Studio, Quota Cockpit, Diff viewer, „Open in Antigravity/Xcode/Terminal”, mini MenuBarExtra badge.<br>4. `iOS`: listă/stream/voice composer, Dynamic Island Live Activity, actionable push (`Approve`/`Deny`).<br>5. `watchOS`: card Dashboard Cockpit (`page 0`) + pagină dedicată Voice-to-Positron + actionable notifications. | `DailyCore/.../Positron*`, `supabase/migrations/...`, `supabase/functions/orbit-remote-dispatch/index.ts`, `MacOS/Daily/Views/Positron/`, `iOS/Daily/Views/Positron/`, `WatchOS/.../WatchPositronView.swift` | `swift test --filter PositronTests`; `xcodebuild` macOS (100% App Sandbox, semnat nativ `7LZ9ZT2Z5B`), verificat `0.0%` idle CPU; `xcodebuild` iOS + **SimulaPhone** + **SimulaDuo** + **Schmitz**; `xcodebuild` watchOS + **Apple Watch Ultra 2** (`xcrun devicectl`). Verificare end-to-end: **dictare voce pe ceas → worktree izolat pe `HAWKEYE` → push aprobare pe ceas/iPhone → merge/discard curat.** |
| **Faza 2** *(Android, Wear OS & Windows 11)* | 1. `Android`: `core-model` + `PositronRepository` + UI phone & foldable `RADAR` + FCM actionable push.<br>2. `Wear OS`: `@Immutable` Dashboard Cockpit card + Voice-to-Positron screen + zero-allocation scroll.<br>3. `Windows 11`: cross-compile `positron-daemon.exe` (ARM64/x64) + tile `Ctrl+0` Fluent/Mica 3-column + supervizor local opțional. | `Android/.../positron/`, `WearOS/.../positron/`, `WinUI/Daily.WinUI/Views/Positron*` | `:core-model:testDebugUnitTest assembleDebug` + `Trapper` & `RADAR`; Wear OS **`./gradlew assembleRelease`** (R8) pe `Pixel Watch 5` & `OnePlus Watch 3`; WinUI 3 `dotnet build -c Debug -p:Platform=ARM64` pe Parallels VM (`Winchester`). |
| **Faza 3** *(Multi-Provider & Sinergii)* | 1. Adaptoare daemon: **GitHub Copilot** (CLI + Cloud PR Agent), **Claude Code**, **OpenAI Codex**, **Local AI** (`Ollama` / `LiteRT` / `Win11 Phi-Silica`).<br>2. Auto-Router „Impulse vs. Warp” + 1-tap Provider Fallback.<br>3. Poduri **TagDoS `#dev`**, **Prism**, **Loreen Veil**, **Morning Dev Briefing** & opțional **Readiness Safety Guard**. | `PositronDaemon/internal/adapters/{copilot,claude,codex,ollama}/`, extensii minimale în `Tagdos`, `Prism`, `Briefing` | Teste unitare per adapter cu fixture-uri NDJSON reale; verificare graceful degradation (`available: false`) pentru CLI-urile neinstalate; audit Egress Supabase zilnic (`< 0.25 MB/zi`). |
| **Faza 4** *(Post-MVP Documentat)* | 1. Tunel opțional **Tailscale / WireGuard** (`remote_direct_url`).<br>2. **Night Shift** (misiuni programate nocturne `plan`-only cu briefing dimineața). | Documentație & extensie opțională `config.yaml` + `PositronClient` | Validare probe `400 ms` + fallback invizibil Supabase. |

---

## Întrebări Rămase Deschise Înainte de Startul Fazei 0

1. **Portul implicit local & LAN:** Confirmăm **`19850`** (următorul liber imediat după portul **`19847`** folosit de [`OrbitLocalObsMjpegServer`](file:///Users/mihai/Source/Daily/Docs/Features/Orbit_MultiCam_Camera_Share.md))?
2. **Proiectele inițiale în allowlist pe `HAWKEYE`:** Pentru testele live ale Fazei 0, includem doar `/Users/mihai/Source/Daily` (plus un repo sandbox temporar pentru testarea izolării `git worktree`)?
3. **Permisiune pentru instalarea Go:** Putem instala `go` prin Homebrew (`brew install go`) ca prim pas al Fazei 0?
