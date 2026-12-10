import Foundation
import CoreText
#if canImport(SwiftUI)
import SwiftUI
#endif

/// Registers and exposes the bundled `Loreen-Regular.ttf` font (and active custom script `.ttf`
/// stored inside the App Group container) once per process, with instant widget sharing.
public enum LoreenFontRegistry {
    public static let postScriptName = "Loreen-Regular"
    public static let familyName = "Loreen"

    private static let activePsKey = "loreen_custom_active_ps_name"
    private static let activeFilenameKey = "loreen_custom_active_filename"

    private static let lock = NSLock()
    nonisolated(unsafe) private static var didRegister = false
    nonisolated(unsafe) private static var didSucceed = false
    nonisolated(unsafe) private static var activeCustomPostScriptName: String?
    nonisolated(unsafe) private static var registeredCustomFontURL: URL?

    /// Returns the currently active PostScript font name (`LoreenCustom-vN` or bundled `Loreen-Regular`).
    public static var currentPostScriptName: String {
        lock.lock()
        defer { lock.unlock() }
        return activeCustomPostScriptName ?? postScriptName
    }

    /// Directory inside App Group (or Application Support fallback) where custom `.ttf` builds are cached
    /// so both the host app and `DailyWidgetsExtension` can register them with zero network calls.
    public static func customFontsDirectory() -> URL {
        let base: URL
        if let groupURL = FileManager.default.containerURL(forSecurityApplicationGroupIdentifier: GroupDefaults.suiteName) {
            base = groupURL
        } else {
            base = FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask).first
                ?? FileManager.default.temporaryDirectory
        }
        return base.appendingPathComponent("LoreenFonts", isDirectory: true)
    }

    /// Registers `Loreen-Regular.ttf` from `DailyCore`'s `Bundle.module` if not already registered,
    /// and auto-activates any locally cached custom script font from App Group storage.
    @discardableResult
    public static func registerIfNeeded() -> Bool {
        let baseRegistered = registerBundledBaseIfNeeded()
        registerCachedCustomFontIfPresent()
        return baseRegistered
    }

    /// Registers and activates a locally compiled custom script font (plus persists App Group metadata for widgets).
    @discardableResult
    public static func activateCustomFont(url: URL, postScriptName customName: String) -> Bool {
        _ = registerBundledBaseIfNeeded()
        lock.lock()
        let prevURL = registeredCustomFontURL
        lock.unlock()

        if let prevURL, prevURL != url {
            CTFontManagerUnregisterFontsForURL(prevURL as CFURL, .process, nil)
        }

        let registered = registerFontFile(at: url, expectedPostScriptName: customName)
        guard registered else { return false }

        lock.lock()
        activeCustomPostScriptName = customName
        registeredCustomFontURL = url
        lock.unlock()

        let defaults = GroupDefaults.shared.userDefaults
        defaults.set(customName, forKey: activePsKey)
        defaults.set(url.lastPathComponent, forKey: activeFilenameKey)
        return true
    }

    /// Switches back immediately to bundled `Loreen-Regular.ttf` and clears active App Group custom metadata.
    public static func activateDefaultFont() {
        lock.lock()
        let prevURL = registeredCustomFontURL
        activeCustomPostScriptName = nil
        registeredCustomFontURL = nil
        lock.unlock()

        if let prevURL {
            CTFontManagerUnregisterFontsForURL(prevURL as CFURL, .process, nil)
        }

        let defaults = GroupDefaults.shared.userDefaults
        defaults.removeObject(forKey: activePsKey)
        defaults.removeObject(forKey: activeFilenameKey)
    }

    @discardableResult
    private static func registerBundledBaseIfNeeded() -> Bool {
        lock.lock()
        if didRegister && didSucceed {
            lock.unlock()
            return true
        }
        lock.unlock()

        guard let url = resolveFontURL() else {
            lock.lock()
            didSucceed = false
            lock.unlock()
            return false
        }

        let ok = registerFontFile(at: url, expectedPostScriptName: postScriptName)
        lock.lock()
        didSucceed = ok
        if ok { didRegister = true }
        lock.unlock()
        return ok
    }

    private static func registerCachedCustomFontIfPresent() {
        let defaults = GroupDefaults.shared.userDefaults
        guard let psName = defaults.string(forKey: activePsKey),
              let filename = defaults.string(forKey: activeFilenameKey),
              !psName.isEmpty, !filename.isEmpty else {
            return
        }

        let fileURL = customFontsDirectory().appendingPathComponent(filename)
        guard FileManager.default.fileExists(atPath: fileURL.path) else {
            return
        }

        lock.lock()
        let alreadyActive = (activeCustomPostScriptName == psName && registeredCustomFontURL == fileURL)
        lock.unlock()
        if alreadyActive {
            return
        }

        if registerFontFile(at: fileURL, expectedPostScriptName: psName) {
            lock.lock()
            activeCustomPostScriptName = psName
            registeredCustomFontURL = fileURL
            lock.unlock()
        }
    }

    private static func registerFontFile(at url: URL, expectedPostScriptName: String) -> Bool {
        var errorRef: Unmanaged<CFError>?
        let registered = CTFontManagerRegisterFontsForURL(url as CFURL, .process, &errorRef)
        if registered {
            return true
        }
        if let err = errorRef?.takeRetainedValue() {
            let code = CFErrorGetCode(err)
            // kCTFontManagerErrorAlreadyRegistered == 105
            if code == 105 {
                return true
            }
        }
        let probe = CTFontCreateWithName(expectedPostScriptName as CFString, 16, nil)
        let resolvedName = CTFontCopyPostScriptName(probe) as String
        return resolvedName == expectedPostScriptName
    }

    public static func resolveFontURL() -> URL? {
        if let url = Bundle.module.url(forResource: "Loreen-Regular", withExtension: "ttf", subdirectory: "Fonts") {
            return url
        }
        if let url = Bundle.module.url(forResource: "Loreen-Regular", withExtension: "ttf") {
            return url
        }
        if let resourceRoot = Bundle.module.resourceURL {
            let candidate = resourceRoot.appendingPathComponent("Fonts/Loreen-Regular.ttf")
            if FileManager.default.fileExists(atPath: candidate.path) {
                return candidate
            }
        }
        if let url = Bundle.main.url(forResource: "Loreen-Regular", withExtension: "ttf", subdirectory: "Fonts") {
            return url
        }
        if let url = Bundle.main.url(forResource: "Loreen-Regular", withExtension: "ttf") {
            return url
        }
        return nil
    }
}

#if canImport(SwiftUI)
public extension Font {
    /// Returns the active Loreen Script font (custom user script if active, otherwise bundled `Loreen-Regular`) at the requested size.
    static func loreen(size: CGFloat) -> Font {
        LoreenFontRegistry.registerIfNeeded()
        return .custom(LoreenFontRegistry.currentPostScriptName, size: size)
    }

    /// Always returns the built-in default `Loreen-Regular` font (for Glyph Studio ghost guides & comparison).
    static func loreenDefault(size: CGFloat) -> Font {
        LoreenFontRegistry.registerIfNeeded()
        return .custom(LoreenFontRegistry.postScriptName, size: size)
    }
}
#endif
