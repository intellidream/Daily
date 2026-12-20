import SwiftUI
import Combine
import CoreText
import WatchKit
import AVFoundation

enum WatchUISkin: String, CaseIterable, Identifiable {
    case orbit
    case lcarsClassic
    case lcarsPicard

    var id: String { rawValue }

    var isLCARS: Bool {
        self != .orbit
    }

    var shortName: String {
        switch self {
        case .orbit: return "Orbit"
        case .lcarsClassic: return "TNG"
        case .lcarsPicard: return "Picard"
        }
    }

    var displayName: String {
        switch self {
        case .orbit: return "Orbit"
        case .lcarsClassic: return "LCARS TNG"
        case .lcarsPicard: return "LCARS Modern"
        }
    }

    var palette: WatchLCARSPalette {
        switch self {
        case .lcarsPicard: return .picard
        default: return .classic
        }
    }
}

struct WatchLCARSPalette {
    let canvas: Color
    let surface: Color
    let primary: Color
    let secondary: Color
    let accent: Color
    let info: Color
    let highlight: Color
    let alert: Color
    let textPrimary: Color
    let textMuted: Color
    let textOnBar: Color

    static let classic = WatchLCARSPalette(
        canvas: .black,
        surface: Color(red: 0.05, green: 0.05, blue: 0.07),
        primary: Color(red: 1.0, green: 0.60, blue: 0.0),       // #FF9900
        secondary: Color(red: 1.0, green: 0.80, blue: 0.60),     // #FFCC99
        accent: Color(red: 0.80, green: 0.60, blue: 0.80),       // #CC99CC
        info: Color(red: 0.60, green: 0.60, blue: 1.0),          // #9999FF
        highlight: Color(red: 0.60, green: 0.80, blue: 1.0),     // #99CCFF
        alert: Color(red: 0.80, green: 0.27, blue: 0.27),        // #CC4444
        textPrimary: Color(red: 1.0, green: 0.93, blue: 0.80),
        textMuted: Color(red: 0.80, green: 0.60, blue: 0.40),
        textOnBar: .black
    )

    static let picard = WatchLCARSPalette(
        canvas: .black,
        surface: Color(red: 0.03, green: 0.05, blue: 0.08),
        primary: Color(red: 0.33, green: 0.80, blue: 1.0),       // #55CCFF
        secondary: Color(red: 0.96, green: 0.65, blue: 0.14),    // #F5A623
        accent: Color(red: 0.31, green: 0.55, blue: 1.0),        // #4F8BFF
        info: Color(red: 0.49, green: 0.65, blue: 0.85),         // #7CA6D8
        highlight: Color(red: 0.53, green: 0.88, blue: 1.0),     // #88E0FF
        alert: Color(red: 1.0, green: 0.23, blue: 0.19),         // #FF3B30
        textPrimary: Color(red: 0.91, green: 0.96, blue: 1.0),
        textMuted: Color(red: 0.53, green: 0.72, blue: 0.85),
        textOnBar: .black
    )
}

enum WatchLCARSFontRegistry {
    private static var didRegister = false

    static func registerIfNeeded() {
        guard !didRegister else { return }
        didRegister = true
        if let url = Bundle.main.url(forResource: "Antonio-Regular", withExtension: "ttf") {
            CTFontManagerRegisterFontsForURL(url as CFURL, .process, nil)
        }
    }

    static func condensed(size: CGFloat, weight: Font.Weight = .bold) -> Font {
        switch weight {
        case .heavy, .black, .bold:
            return .custom("Antonio-Bold", size: size)
        case .semibold, .medium:
            return .custom("Antonio-SemiBold", size: size)
        default:
            return .custom("Antonio-Regular", size: size)
        }
    }
}

enum WatchLCARSStardate {
    static func string(for date: Date = Date()) -> String {
        let cal = Calendar.current
        let year = cal.component(.year, from: date)
        let day = cal.ordinality(of: .day, in: .year, for: date) ?? 1
        let hour = cal.component(.hour, from: date)
        let minute = cal.component(.minute, from: date)
        let isLeap = (year % 4 == 0 && year % 100 != 0) || (year % 400 == 0)
        let totalDays = isLeap ? 366.0 : 365.0
        let frac = (Double(day - 1) + Double(hour) / 24.0 + Double(minute) / 1440.0) / totalDays
        let sd = Double(year - 1966) * 1000.0 + frac * 1000.0
        return String(format: "%07.1f", sd)
    }
}

@MainActor
final class WatchThemeManager: ObservableObject {
    static let shared = WatchThemeManager()
    static let suiteName = "group.com.intellidream.daily"
    static let skinKey = "watch_ui_skin"
    static let soundKey = "watch_lcars_sound_enabled"
    static let panelCodesKey = "watch_lcars_panel_codes_enabled"

    private let defaults: UserDefaults

    @Published var skin: WatchUISkin {
        didSet {
            defaults.set(skin.rawValue, forKey: Self.skinKey)
        }
    }

    @Published var soundEnabled: Bool {
        didSet {
            defaults.set(soundEnabled, forKey: Self.soundKey)
        }
    }

    @Published var panelCodesEnabled: Bool {
        didSet {
            defaults.set(panelCodesEnabled, forKey: Self.panelCodesKey)
        }
    }

    var isLCARS: Bool { skin.isLCARS }
    var palette: WatchLCARSPalette { skin.palette }

    private init() {
        let group = UserDefaults(suiteName: Self.suiteName) ?? .standard
        self.defaults = group
        let stored = group.string(forKey: Self.skinKey) ?? WatchUISkin.orbit.rawValue
        self.skin = WatchUISkin(rawValue: stored) ?? .orbit
        self.soundEnabled = group.bool(forKey: Self.soundKey)
        self.panelCodesEnabled = group.object(forKey: Self.panelCodesKey) == nil ? true : group.bool(forKey: Self.panelCodesKey)
    }

    func playFeedback(_ type: WKHapticType = .click, force: Bool = false) {
        guard force || (isLCARS && soundEnabled) else { return }
        WKInterfaceDevice.current().play(type)
        let cue: WatchLCARSSoundCue = {
            switch type {
            case .success: return .confirm
            case .failure, .notification: return .alert
            case .directionUp, .directionDown: return .tab
            case .start: return .engage
            default: return .tap
            }
        }()
        WatchLCARSSoundEngine.shared.play(cue)
    }
}

enum WatchLCARSSoundCue: CaseIterable {
    case tap, tab, confirm, back, engage, alert
}

/// Pure-Swift synthesized LCARS PCM audio engine for watchOS (pairs with WKHapticType).
/// Differentiates Classic (TNG) and Modern (Picard) timbres dynamically.
@MainActor
final class WatchLCARSSoundEngine {
    struct CacheKey: Hashable {
        let cue: WatchLCARSSoundCue
        let isPicard: Bool
    }

    static let shared = WatchLCARSSoundEngine()
    private static let sampleRate: Double = 44_100.0
    private var players: [CacheKey: AVAudioPlayer] = [:]
    private var lastPlayedAt: CFAbsoluteTime = 0
    private var configured = false

    private init() {}

    func play(_ cue: WatchLCARSSoundCue) {
        let now = CFAbsoluteTimeGetCurrent()
        if (now - lastPlayedAt) < 0.070 { return }
        lastPlayedAt = now

        if !configured {
            configured = true
            try? AVAudioSession.sharedInstance().setCategory(.playback, mode: .default, options: [.mixWithOthers])
            try? AVAudioSession.sharedInstance().setActive(true)
        }

        let isPicard = WatchThemeManager.shared.skin == .lcarsPicard
        let key = CacheKey(cue: cue, isPicard: isPicard)

        let player: AVAudioPlayer?
        if let existing = players[key] {
            player = existing
        } else {
            let wav = Self.buildWav(for: cue, isPicard: isPicard)
            player = try? AVAudioPlayer(data: wav, fileTypeHint: AVFileType.wav.rawValue)
            player?.volume = 0.80
            player?.prepareToPlay()
            if let player { players[key] = player }
        }
        player?.stop()
        player?.currentTime = 0
        player?.play()
    }

    private static func buildWav(for cue: WatchLCARSSoundCue, isPicard: Bool) -> Data {
        let segments: [(Double, Double, Double, Double)]
        switch cue {
        case .tap: segments = [(1396, 1568, 55, 0.54)]
        case .tab: segments = [(1046, 1046, 38, 0.56), (0, 0, 10, 0), (1568, 1568, 48, 0.56)]
        case .confirm: segments = [(987, 987, 48, 0.60), (0, 0, 12, 0), (1480, 1480, 64, 0.60)]
        case .back: segments = [(1318, 1318, 36, 0.52), (0, 0, 10, 0), (880, 880, 56, 0.52)]
        case .engage: segments = [(784, 784, 55, 0.62), (0, 0, 12, 0), (1175, 1175, 55, 0.62), (0, 0, 12, 0), (1568, 1568, 76, 0.62)]
        case .alert: segments = [(587, 587, 65, 0.62), (0, 0, 30, 0), (440, 440, 85, 0.62)]
        }

        let pitchMultiplier = isPicard ? 1.08 : 1.0
        let leadIn = Int(0.015 * sampleRate)
        let fade = Int(0.006 * sampleRate)
        var samples = [Int16](repeating: 0, count: leadIn)
        var phase = 0.0
        for (sHz, eHz, ms, amp) in segments {
            let count = max(1, Int((ms / 1000.0) * sampleRate))
            if amp <= 0 {
                samples.append(contentsOf: repeatElement(0, count: count))
                phase = 0
                continue
            }
            for i in 0..<count {
                let t = Double(i) / Double(max(1, count - 1))
                let freq = (sHz + (eHz - sHz) * t) * pitchMultiplier
                let env: Double
                if i < fade { env = 0.5 * (1.0 - cos(.pi * Double(i) / Double(max(1, fade)))) }
                else if i >= count - fade { env = 0.5 * (1.0 - cos(.pi * Double(count - 1 - i) / Double(max(1, fade)))) }
                else { env = 1.0 }
                let wave = isPicard
                    ? (sin(phase) * 0.76 + sin(phase * 2.0) * 0.18 + sin(phase * 3.0) * 0.06)
                    : (sin(phase) * 0.86 + sin(phase * 2.0) * 0.14)
                let val = wave * amp * env
                samples.append(Int16(max(-1.0, min(1.0, val)) * Double(Int16.max)))
                phase += (2.0 * .pi * freq) / sampleRate
                if phase >= 2.0 * .pi { phase -= 2.0 * .pi }
            }
        }

        let dataSize = UInt32(samples.count * 2)
        var data = Data(capacity: 44 + Int(dataSize))
        func le<T: FixedWidthInteger>(_ v: T) { var x = v.littleEndian; withUnsafeBytes(of: &x) { data.append(contentsOf: $0) } }
        data.append(contentsOf: "RIFF".utf8); le(36 + dataSize)
        data.append(contentsOf: "WAVE".utf8)
        data.append(contentsOf: "fmt ".utf8); le(UInt32(16)); le(UInt16(1)); le(UInt16(1))
        le(UInt32(sampleRate)); le(UInt32(sampleRate) * 2); le(UInt16(2)); le(UInt16(16))
        data.append(contentsOf: "data".utf8); le(dataSize)
        for s in samples { le(s) }
        return data
    }
}

/// Compact Micro-LCARS / PADD top header strip tailored for 41–49mm Apple Watch OLED displays.
/// Never steals horizontal space with a full-height left rail.
struct WatchLcarsHeaderBar: View {
    let title: String
    var code: String? = nil
    var accent: Color? = nil

    @ObservedObject private var theme = WatchThemeManager.shared

    var body: some View {
        if theme.isLCARS {
            let p = theme.palette
            let barColor = accent ?? p.primary
            HStack(spacing: 3) {
                RoundedRectangle(cornerRadius: 7, style: .continuous)
                    .fill(barColor)
                    .frame(width: 22, height: 14)

                Text(title.uppercased())
                    .font(WatchLCARSFontRegistry.condensed(size: 12, weight: .bold))
                    .tracking(0.6)
                    .foregroundColor(p.secondary)
                    .lineLimit(1)
                    .minimumScaleFactor(0.8)

                Rectangle()
                    .fill(barColor)
                    .frame(maxWidth: .infinity)
                    .frame(height: 6)

                Text(code ?? WatchLCARSStardate.string())
                    .font(WatchLCARSFontRegistry.condensed(size: 10, weight: .semibold))
                    .foregroundColor(p.textOnBar)
                    .padding(.horizontal, 5)
                    .frame(height: 14)
                    .background(p.accent)
                    .clipShape(Capsule())
                    .fixedSize()
            }
            .frame(height: 16)
            .padding(.horizontal, 2)
        }
    }
}

private struct WatchLcarsCardModifier: ViewModifier {
    let accent: Color?
    @ObservedObject private var theme = WatchThemeManager.shared

    func body(content: Content) -> some View {
        if theme.isLCARS {
            let p = theme.palette
            let spine = accent ?? p.primary
            content
                .overlay(alignment: .leading) {
                    Rectangle()
                        .fill(spine)
                        .frame(width: 3.5)
                        .clipShape(RoundedRectangle(cornerRadius: 2))
                }
                .background(p.surface)
                .clipShape(RoundedRectangle(cornerRadius: 10, style: .continuous))
        } else {
            content
        }
    }
}

extension View {
    func watchLcarsCard(accent: Color? = nil) -> some View {
        modifier(WatchLcarsCardModifier(accent: accent))
    }
}
