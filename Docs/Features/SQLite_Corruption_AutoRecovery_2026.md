# SQLite Local Cache Corruption Auto-Recovery (2026)

## Problem
If the local `Daily.db3` SQLite cache becomes corrupted (for example, an outdated or interrupted WAL/schema state in a virtualized MSIX `LocalCache\Local\DailyApp\` folder throwing `SQLiteException: malformed database schema` or `database disk image is malformed`), `DatabaseService.InitializeAsync()` previously failed and left every SQLite-backed module (`Preferences` widget layout, `Habits`, `Finances`, `Calendar`, `TagDoS`, `Poesis`, `Prism`, `News`) empty and unable to sync from Supabase.

## Solution (`Services/DatabaseService.cs`)
1. **Fast Integrity Probe (`PRAGMA quick_check(1)`)**: Runs once during `DatabaseService.InitializeAsync()` (`< 1ms` on healthy databases, zero extra Supabase Egress).
2. **Automatic Quarantine & Rebuild (`RecoverCorruptedDatabaseAsync`)**: When `SQLiteException` (`Corrupt`, `NonDBFile`, or `malformed` / `corrupt` / `not a database`) is detected during initialization or integrity probing:
   - Closes the broken `SQLiteAsyncConnection`.
   - Quarantines `Daily.db3` to `Daily.db3.corrupt.<yyyyMMddHHmmss>.bak` (retaining at most the 2 most recent backups) and removes stale `-wal` / `-shm` sidecar files.
   - Resets `SyncService_LastPullTime_*.txt` watermarks (`Habits`, `Preferences`, `SavedArticles`, `RssSubscriptions`, `CalendarAccounts`, `Finances`, `Tagdos`) **only** on corruption recovery so `SyncService` automatically performs a full re-hydration from Supabase into the rebuilt database.
   - Records an audit entry (`[DatabaseService] AUTO-RECOVERY`) in `DailyApp/Cache/sync_debug.log`.
   - Reopens a fresh `SQLiteAsyncConnection` and recreates the full schema cleanly.

## Impact
- **Zero Supabase Egress overhead** on healthy startups (only `< 1ms` local `PRAGMA quick_check(1)`).
- Shared across both `Daily.WinUI` and `Daily.WidgetsHost` via linked `Services/DatabaseService.cs`.
