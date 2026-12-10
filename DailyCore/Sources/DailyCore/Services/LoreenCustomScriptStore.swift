import Foundation
import Combine
import Supabase
#if canImport(WidgetKit)
import WidgetKit
#endif

/// Offline-first manager for the user's custom Loreen Glyph Studio alphabet.
/// - Compiles deterministic patched `.ttf` fonts locally off the main thread in ~2–5ms.
/// - Syncs only compact JSONB polyline deltas (~2–4 KB) with Supabase (`public.user_loreen_scripts`)
///   via a 45-byte `version` check throttled to 15-minute intervals (~0 Egress).
@MainActor
public final class LoreenCustomScriptStore: ObservableObject {
    public static let shared = LoreenCustomScriptStore()

    @Published public private(set) var config: LoreenCustomScriptConfig
    @Published public private(set) var activePostScriptName: String
    @Published public private(set) var isCompiling: Bool = false
    @Published public private(set) var isSyncing: Bool = false
    @Published public private(set) var lastSyncError: String? = nil

    private let configStorageKey = "loreen_custom_script_config_v1"
    private let lastSyncCheckKey = "loreen_custom_script_last_sync_check_v1"
    private let minSyncIntervalSeconds: TimeInterval = 15 * 60

    private var defaults: UserDefaults {
        GroupDefaults.shared.userDefaults
    }

    private struct RemoteScriptMeta: Decodable {
        let version: Int
        let is_active: Bool
        let updated_at: String?
    }

    private struct RemoteScriptRow: Codable {
        let user_id: String
        let is_active: Bool
        let script_name: String
        let version: Int
        let stroke_width: Int
        let overrides_json: [String: [[[Int]]]]
        let updated_at: String
    }

    private init() {
        let loaded = Self.loadLocalConfig(from: GroupDefaults.shared.userDefaults, key: "loreen_custom_script_config_v1")
        self.config = loaded
        self.activePostScriptName = LoreenFontRegistry.postScriptName

        _ = LoreenFontRegistry.registerIfNeeded()
        applyRecognizerOverrides(for: loaded)

        if loaded.isActive && loaded.hasCustomGlyphs {
            let psName = Self.postScriptName(forVersion: loaded.version)
            let url = Self.fontFileURL(forVersion: loaded.version)
            if FileManager.default.fileExists(atPath: url.path),
               LoreenFontRegistry.activateCustomFont(url: url, postScriptName: psName) {
                self.activePostScriptName = psName
            } else {
                Task { [weak self] in
                    await self?.recompileAndActivate(for: loaded)
                }
            }
        } else {
            LoreenFontRegistry.activateDefaultFont()
            self.activePostScriptName = LoreenFontRegistry.postScriptName
        }
    }

    // MARK: - Public Mutations

    public func saveGlyph(_ letter: Character, rawStrokes: [[LoreenPoint]]) async {
        let upper = String(letter).uppercased()
        guard upper.count == 1, let ch = upper.first, ch >= "A" && ch <= "Z" else { return }

        let cleaned = LoreenStrokeSmoother.clean(strokes: rawStrokes)
        guard !cleaned.isEmpty else {
            await resetGlyph(ch)
            return
        }

        var next = config
        next.overrides[upper] = cleaned
        next.isActive = true
        next.version += 1
        next.updatedAt = Date()

        await commitConfigAndCompile(next, pushRemote: true)
    }

    public func resetGlyph(_ letter: Character) async {
        let upper = String(letter).uppercased()
        guard config.overrides[upper] != nil else { return }

        var next = config
        next.overrides.removeValue(forKey: upper)
        if !next.hasCustomGlyphs {
            next.isActive = false
        }
        next.version += 1
        next.updatedAt = Date()

        await commitConfigAndCompile(next, pushRemote: true)
    }

    public func setCustomActive(_ active: Bool) async {
        let targetActive = active && config.hasCustomGlyphs
        guard config.isActive != targetActive else { return }

        var next = config
        next.isActive = targetActive
        next.updatedAt = Date()

        await commitConfigAndCompile(next, pushRemote: true)
    }

    public func setStrokeWeight(_ weight: LoreenStrokeWeight) async {
        guard config.strokeWidth != weight.rawValue else { return }

        var next = config
        next.strokeWidth = weight.rawValue
        next.version += 1
        next.updatedAt = Date()

        await commitConfigAndCompile(next, pushRemote: true)
    }

    public func renameScript(_ newName: String) async {
        let trimmed = String(newName.trimmingCharacters(in: .whitespacesAndNewlines).prefix(32))
        guard !trimmed.isEmpty, trimmed != config.scriptName else { return }

        var next = config
        next.scriptName = trimmed
        next.updatedAt = Date()
        persistLocal(next)
        config = next
        await pushConfigToSupabase(next)
    }

    public func resetAllToDefaults() async {
        guard config.hasCustomGlyphs || config.isActive else { return }

        var next = config
        next.overrides = [:]
        next.isActive = false
        next.version += 1
        next.updatedAt = Date()

        await commitConfigAndCompile(next, pushRemote: true)
    }

    // MARK: - Egress-Minimal Supabase Sync

    public func syncIfNeeded(force: Bool = false) async {
        if !force {
            let lastCheck = defaults.double(forKey: lastSyncCheckKey)
            if lastCheck > 0, (Date().timeIntervalSince1970 - lastCheck) < minSyncIntervalSeconds {
                return
            }
        }
        guard let userId = await effectiveUserIdAsync() else { return }

        isSyncing = true
        lastSyncError = nil
        defaults.set(Date().timeIntervalSince1970, forKey: lastSyncCheckKey)
        defer { isSyncing = false }

        do {
            // Lightweight version check (~45 bytes) to avoid fetching JSONB unnecessarily
            let metaRows: [RemoteScriptMeta] = try await SupabaseService.shared.client
                .from("user_loreen_scripts")
                .select("version,is_active,updated_at")
                .eq("user_id", value: userId)
                .limit(1)
                .execute()
                .value

            if let meta = metaRows.first {
                if meta.version > config.version {
                    let fullRows: [RemoteScriptRow] = try await SupabaseService.shared.client
                        .from("user_loreen_scripts")
                        .select("user_id,is_active,script_name,version,stroke_width,overrides_json,updated_at")
                        .eq("user_id", value: userId)
                        .limit(1)
                        .execute()
                        .value

                    if let remote = fullRows.first {
                        let expanded = LoreenCustomScriptConfig.expandCompactOverrides(remote.overrides_json)
                        let pulled = LoreenCustomScriptConfig(
                            isActive: remote.is_active && !expanded.isEmpty,
                            scriptName: remote.script_name.isEmpty ? "My Script" : remote.script_name,
                            version: remote.version,
                            strokeWidth: remote.stroke_width,
                            overrides: expanded,
                            updatedAt: Self.parseISO8601(remote.updated_at) ?? Date()
                        )
                        await commitConfigAndCompile(pulled, pushRemote: false)
                    }
                } else if meta.version == config.version && meta.is_active != config.isActive {
                    // Only active toggle changed remotely
                    var next = config
                    next.isActive = meta.is_active && config.hasCustomGlyphs
                    next.updatedAt = Self.parseISO8601(meta.updated_at) ?? Date()
                    await commitConfigAndCompile(next, pushRemote: false)
                } else if config.version > meta.version {
                    await pushConfigToSupabase(config)
                }
            } else if config.hasCustomGlyphs {
                await pushConfigToSupabase(config)
            }
        } catch {
            // Silently ignore if table isn't migrated yet or offline; local-first cache continues seamlessly
            lastSyncError = error.localizedDescription
        }
    }

    // MARK: - Internal Pipeline

    private func commitConfigAndCompile(_ next: LoreenCustomScriptConfig, pushRemote: Bool) async {
        config = next
        persistLocal(next)
        applyRecognizerOverrides(for: next)

        if next.isActive && next.hasCustomGlyphs {
            await recompileAndActivate(for: next)
        } else {
            LoreenFontRegistry.activateDefaultFont()
            activePostScriptName = LoreenFontRegistry.postScriptName
        }

        reloadTagdosWidgets()

        if pushRemote {
            await pushConfigToSupabase(next)
        }
    }

    private func recompileAndActivate(for targetConfig: LoreenCustomScriptConfig) async {
        guard let baseURL = LoreenFontRegistry.resolveFontURL(),
              let baseData = try? Data(contentsOf: baseURL) else {
            return
        }

        isCompiling = true
        defer { isCompiling = false }

        let version = targetConfig.version
        let halfStroke = Double(targetConfig.effectiveWeight.rawValue)
        let overrides = targetConfig.overrides
        let psName = Self.postScriptName(forVersion: version)
        let outURL = Self.fontFileURL(forVersion: version)

        do {
            try await Task.detached(priority: .userInitiated) {
                let compiledData = try LoreenTtfPatcher.buildCustomFont(
                    baseFontData: baseData,
                    overrides: overrides,
                    halfStroke: halfStroke,
                    familyAndPostScriptName: psName,
                    versionNumber: version
                )
                let dir = outURL.deletingLastPathComponent()
                try FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)
                try compiledData.write(to: outURL, options: .atomic)
                Self.pruneOldFonts(in: dir, keepingVersion: version)
            }.value

            // Guard against rapid edits overwriting newer state
            guard config.version == version, config.isActive else { return }

            if LoreenFontRegistry.activateCustomFont(url: outURL, postScriptName: psName) {
                activePostScriptName = psName
            }
        } catch {
            print("[LoreenCustomScriptStore] Failed to compile custom TTF: \(error)")
        }
    }

    private func pushConfigToSupabase(_ target: LoreenCustomScriptConfig) async {
        guard let userId = await effectiveUserIdAsync() else { return }
        let row = RemoteScriptRow(
            user_id: userId,
            is_active: target.isActive,
            script_name: target.scriptName,
            version: target.version,
            stroke_width: target.strokeWidth,
            overrides_json: target.compactOverridesPayload(),
            updated_at: Self.iso8601String(target.updatedAt)
        )
        do {
            try await SupabaseService.shared.client
                .from("user_loreen_scripts")
                .upsert(row, onConflict: "user_id")
                .execute()
            defaults.set(Date().timeIntervalSince1970, forKey: lastSyncCheckKey)
        } catch {
            lastSyncError = error.localizedDescription
        }
    }

    private func applyRecognizerOverrides(for target: LoreenCustomScriptConfig) {
        if target.isActive && target.hasCustomGlyphs {
            LoreenStrokeRecognizer.setCustomOverrides(target.strokesForCharacterOverrides())
        } else {
            LoreenStrokeRecognizer.setCustomOverrides([:])
        }
    }

    private func persistLocal(_ target: LoreenCustomScriptConfig) {
        let encoder = JSONEncoder()
        encoder.dateEncodingStrategy = .iso8601
        if let data = try? encoder.encode(target) {
            defaults.set(data, forKey: configStorageKey)
        }
    }

    private func reloadTagdosWidgets() {
        #if canImport(WidgetKit)
        WidgetCenter.shared.reloadTimelines(ofKind: "com.intellidream.daily.TagdosWidget")
        #endif
    }

    private func effectiveUserIdAsync() async -> String? {
        if let id = AuthService.shared.currentUser?.id, id != "guest" {
            return id.lowercased()
        }
        if let stored = defaults.string(forKey: "supabase_user_id"), stored != "guest" {
            return stored.lowercased()
        }
        if let session = try? await SupabaseService.shared.client.auth.session {
            let uid = session.user.id.uuidString.lowercased()
            if uid != "guest" { return uid }
        }
        return nil
    }

    // MARK: - Helpers

    private static func loadLocalConfig(from defaults: UserDefaults, key: String) -> LoreenCustomScriptConfig {
        guard let data = defaults.data(forKey: key) else {
            return LoreenCustomScriptConfig()
        }
        let decoder = JSONDecoder()
        decoder.dateDecodingStrategy = .iso8601
        return (try? decoder.decode(LoreenCustomScriptConfig.self, from: data)) ?? LoreenCustomScriptConfig()
    }

    private static func postScriptName(forVersion version: Int) -> String {
        "LoreenCustom-v\(version)"
    }

    private static func fontFileURL(forVersion version: Int) -> URL {
        LoreenFontRegistry.customFontsDirectory()
            .appendingPathComponent("LoreenCustom-v\(version).ttf")
    }

    nonisolated private static func pruneOldFonts(in dir: URL, keepingVersion version: Int) {
        guard let files = try? FileManager.default.contentsOfDirectory(at: dir, includingPropertiesForKeys: nil) else {
            return
        }
        let keepCurrent = "LoreenCustom-v\(version).ttf"
        let keepPrev = "LoreenCustom-v\(max(0, version - 1)).ttf"
        for file in files {
            let name = file.lastPathComponent
            if name.hasPrefix("LoreenCustom-v") && name != keepCurrent && name != keepPrev {
                try? FileManager.default.removeItem(at: file)
            }
        }
    }

    private static func iso8601String(_ date: Date) -> String {
        let f = ISO8601DateFormatter()
        f.formatOptions = [.withInternetDateTime, .withFractionalSeconds]
        return f.string(from: date)
    }

    private static func parseISO8601(_ str: String?) -> Date? {
        guard let str else { return nil }
        let f1 = ISO8601DateFormatter()
        f1.formatOptions = [.withInternetDateTime, .withFractionalSeconds]
        if let d = f1.date(from: str) { return d }
        return ISO8601DateFormatter().date(from: str)
    }
}
