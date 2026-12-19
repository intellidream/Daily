import Foundation
import CoreText
#if canImport(SwiftUI)
import SwiftUI
#endif

/// Registers and exposes the bundled SIL OFL `Antonio` variable condensed font
/// (`Antonio-Thin`, `Antonio-Light`, `Antonio-Regular`, `Antonio-SemiBold`, `Antonio-Bold`)
/// once per process, working inside iOS, macOS App Sandbox, and WidgetKit with zero `Info.plist` edits.
public enum LCARSFontRegistry {
    public static let familyName = "Antonio"
    public static let regularPostScriptName = "Antonio-Regular"
    public static let semiBoldPostScriptName = "Antonio-SemiBold"
    public static let boldPostScriptName = "Antonio-Bold"
    public static let lightPostScriptName = "Antonio-Light"
    
    private static let lock = NSLock()
    nonisolated(unsafe) private static var didRegister = false
    nonisolated(unsafe) private static var didSucceed = false
    nonisolated(unsafe) private static var availablePostScriptNames: Set<String> = []
    
    @discardableResult
    public static func registerIfNeeded() -> Bool {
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
        
        var discovered: Set<String> = []
        if let descs = CTFontManagerCreateFontDescriptorsFromURL(url as CFURL) as? [CTFontDescriptor] {
            for desc in descs {
                if let ps = CTFontDescriptorCopyAttribute(desc, kCTFontNameAttribute) as? String {
                    discovered.insert(ps)
                }
            }
        }
        
        var errorRef: Unmanaged<CFError>?
        let registered = CTFontManagerRegisterFontsForURL(url as CFURL, .process, &errorRef)
        var ok = registered
        if !ok, let err = errorRef?.takeRetainedValue(), CFErrorGetCode(err) == 105 {
            // kCTFontManagerErrorAlreadyRegistered
            ok = true
        }
        if !ok {
            let probe = CTFontCreateWithName(regularPostScriptName as CFString, 16, nil)
            let resolved = CTFontCopyPostScriptName(probe) as String
            ok = resolved.hasPrefix("Antonio")
        }
        
        lock.lock()
        didSucceed = ok
        if ok {
            didRegister = true
            availablePostScriptNames = discovered.isEmpty ? [regularPostScriptName, semiBoldPostScriptName, boldPostScriptName] : discovered
        }
        lock.unlock()
        return ok
    }
    
    public static func resolveFontURL() -> URL? {
        if let url = Bundle.module.url(forResource: "Antonio-Regular", withExtension: "ttf", subdirectory: "Fonts") {
            return url
        }
        if let url = Bundle.module.url(forResource: "Antonio-Regular", withExtension: "ttf") {
            return url
        }
        if let resourceRoot = Bundle.module.resourceURL {
            let candidate = resourceRoot.appendingPathComponent("Fonts/Antonio-Regular.ttf")
            if FileManager.default.fileExists(atPath: candidate.path) {
                return candidate
            }
        }
        if let url = Bundle.main.url(forResource: "Antonio-Regular", withExtension: "ttf", subdirectory: "Fonts") {
            return url
        }
        if let url = Bundle.main.url(forResource: "Antonio-Regular", withExtension: "ttf") {
            return url
        }
        return nil
    }
    
    #if canImport(SwiftUI)
    /// Returns the registered PostScript name matching the requested SwiftUI font weight, or `nil` if unavailable.
    public static func postScriptName(for weight: Font.Weight) -> String? {
        guard registerIfNeeded() else { return nil }
        let preferred: String
        switch weight {
        case .ultraLight, .thin, .light:
            preferred = lightPostScriptName
        case .regular, .medium:
            preferred = regularPostScriptName
        case .semibold:
            preferred = semiBoldPostScriptName
        case .bold, .heavy, .black:
            preferred = boldPostScriptName
        default:
            preferred = boldPostScriptName
        }
        
        lock.lock()
        let available = availablePostScriptNames
        lock.unlock()
        
        if available.contains(preferred) {
            return preferred
        }
        if available.contains(regularPostScriptName) {
            return regularPostScriptName
        }
        return available.first
    }
    #endif
}

#if canImport(SwiftUI)
public extension Font {
    /// Returns the bundled condensed `Antonio` LCARS font at the given size and weight,
    /// falling back cleanly to the system font if registration fails.
    static func lcars(size: CGFloat, weight: Font.Weight = .bold) -> Font {
        if let name = LCARSFontRegistry.postScriptName(for: weight) {
            return .custom(name, size: size)
        }
        return .system(size: size, weight: weight, design: .default)
    }
    
    /// Condensed LCARS font with tabular monospaced digits for telemetry readouts and stardates.
    static func lcarsNumeric(size: CGFloat, weight: Font.Weight = .bold) -> Font {
        lcars(size: size, weight: weight).monospacedDigit()
    }
}
#endif
