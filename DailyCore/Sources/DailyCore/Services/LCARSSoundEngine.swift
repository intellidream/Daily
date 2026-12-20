import Foundation
#if canImport(AVFoundation)
import AVFoundation
#endif

/// Pure-Swift synthesized LCARS 7-cue tactile console sound engine.
/// Supports distinct TNG (`classic`) vs Picard (`picard`) synthesis timbres, per-category
/// gating (`navigation`, `actions`, `alerts`), live volume control, 2-voice round-robin
/// `AVAudioPlayer` pools, and 70ms debounce. Zero external assets, zero network calls.
@MainActor
public final class LCARSSoundEngine {
    public static let shared = LCARSSoundEngine()
    
    public enum SoundCategory: String, Sendable {
        case navigation
        case actions
        case alerts
    }
    
    public enum TimbreProfile: String, CaseIterable, Sendable {
        case classic
        case picard
    }
    
    public enum SoundEffect: String, CaseIterable, Sendable {
        case tap
        case tab
        case confirm
        case back
        case engage
        case scan
        case alert
        
        public var category: SoundCategory {
            switch self {
            case .tap, .tab, .back: return .navigation
            case .confirm, .engage, .scan: return .actions
            case .alert: return .alerts
            }
        }
    }
    
    private struct CacheKey: Hashable {
        let effect: SoundEffect
        let timbre: TimbreProfile
    }
    
    nonisolated private static let sampleRate: Double = 44_100.0
    private static let debounceInterval: TimeInterval = 0.070
    private static let voicesPerEffect: Int = 2
    
    private var wavCache: [CacheKey: Data] = [:]
    private var lastPlayedEffect: SoundEffect?
    private var lastPlayedAt: CFAbsoluteTime = 0
    
    #if canImport(AVFoundation)
    private var playerPools: [CacheKey: [AVAudioPlayer]] = [:]
    private var voiceCursor: [CacheKey: Int] = [:]
    private var didConfigureAudioSession: Bool = false
    #endif
    
    private init() {}
    
    /// Synthesizes a valid mono 16-bit 44.1 kHz RIFF/WAVE cue for the requested effect & preset timbre.
    nonisolated public static func synthesizeWavData(for effect: SoundEffect, timbre: TimbreProfile = .classic) -> Data {
        let baseSegments: [(startHz: Double, endHz: Double, durationMs: Double, amplitude: Double)]
        switch effect {
        case .tap:
            baseSegments = [(1396, 1568, 55, 0.54)]
        case .tab:
            baseSegments = [(1046, 1046, 38, 0.56), (0, 0, 10, 0.0), (1568, 1568, 48, 0.56)]
        case .confirm:
            baseSegments = [(987, 987, 48, 0.60), (0, 0, 12, 0.0), (1480, 1480, 64, 0.60)]
        case .back:
            baseSegments = [(1318, 1318, 36, 0.52), (0, 0, 10, 0.0), (880, 880, 56, 0.52)]
        case .engage:
            baseSegments = [
                (784, 784, 55, 0.62), (0, 0, 12, 0.0),
                (1175, 1175, 55, 0.62), (0, 0, 12, 0.0),
                (1568, 1568, 76, 0.62)
            ]
        case .scan:
            baseSegments = [(1244, 1244, 36, 0.52), (0, 0, 14, 0.0), (1661, 1661, 46, 0.52)]
        case .alert:
            baseSegments = [(587, 587, 65, 0.62), (0, 0, 30, 0.0), (440, 440, 85, 0.62)]
        }
        
        let pitchScale: Double = (timbre == .picard) ? 1.08 : 1.0
        let h1: Double = (timbre == .picard) ? 0.76 : 0.86
        let h2: Double = (timbre == .picard) ? 0.18 : 0.14
        let h3: Double = (timbre == .picard) ? 0.06 : 0.0
        
        let leadInSamples = Int(0.015 * sampleRate)
        let totalMs = baseSegments.reduce(0.0) { $0 + $1.durationMs }
        var samples: [Int16] = []
        samples.reserveCapacity(leadInSamples + Int((totalMs / 1000.0) * sampleRate) + 16)
        samples.append(contentsOf: repeatElement(0, count: leadInSamples))
        
        var phase: Double = 0.0
        let fadeSamples = Int(0.006 * sampleRate)
        
        for seg in baseSegments {
            let count = max(1, Int((seg.durationMs / 1000.0) * sampleRate))
            if seg.amplitude <= 0.0 || (seg.startHz <= 0.0 && seg.endHz <= 0.0) {
                samples.append(contentsOf: repeatElement(0, count: count))
                phase = 0.0
                continue
            }
            
            for i in 0..<count {
                let t = Double(i) / Double(max(1, count - 1))
                let freq = (seg.startHz + (seg.endHz - seg.startHz) * t) * pitchScale
                
                var env = 1.0
                if i < fadeSamples {
                    let x = Double(i) / Double(max(1, fadeSamples))
                    env = 0.5 * (1.0 - cos(.pi * x))
                } else if i >= count - fadeSamples {
                    let remaining = Double(count - 1 - i)
                    let x = remaining / Double(max(1, fadeSamples))
                    env = 0.5 * (1.0 - cos(.pi * x))
                }
                
                let sampleVal = (sin(phase) * h1 + sin(phase * 2.0) * h2 + sin(phase * 3.0) * h3) * seg.amplitude * env
                let clamped = max(-1.0, min(1.0, sampleVal))
                samples.append(Int16(clamped * Double(Int16.max)))
                
                phase += (2.0 * .pi * freq) / sampleRate
                if phase >= 2.0 * .pi {
                    phase -= 2.0 * .pi
                }
            }
        }
        
        return buildWavData(samples: samples, sampleRate: UInt32(sampleRate))
    }
    
    nonisolated private static func buildWavData(samples: [Int16], sampleRate: UInt32) -> Data {
        let numChannels: UInt16 = 1
        let bitsPerSample: UInt16 = 16
        let byteRate: UInt32 = sampleRate * UInt32(numChannels) * UInt32(bitsPerSample / 8)
        let blockAlign: UInt16 = numChannels * (bitsPerSample / 8)
        let dataSize: UInt32 = UInt32(samples.count * MemoryLayout<Int16>.size)
        let riffSize: UInt32 = 36 + dataSize
        
        var data = Data(capacity: 44 + Int(dataSize))
        func appendASCII(_ str: String) {
            data.append(contentsOf: str.utf8)
        }
        func appendLE<T: FixedWidthInteger>(_ value: T) {
            var le = value.littleEndian
            withUnsafeBytes(of: &le) { data.append(contentsOf: $0) }
        }
        
        appendASCII("RIFF")
        appendLE(riffSize)
        appendASCII("WAVE")
        appendASCII("fmt ")
        appendLE(UInt32(16))
        appendLE(UInt16(1))
        appendLE(numChannels)
        appendLE(sampleRate)
        appendLE(byteRate)
        appendLE(blockAlign)
        appendLE(bitsPerSample)
        appendASCII("data")
        appendLE(dataSize)
        
        samples.withUnsafeBufferPointer { buf in
            for sample in buf {
                appendLE(sample)
            }
        }
        
        return data
    }
    
    private func activeTimbre(for skin: AppUISkin) -> TimbreProfile {
        skin == .lcarsPicard ? .picard : .classic
    }
    
    private func isCategoryEnabled(_ category: SoundCategory, settings: AppSettings) -> Bool {
        switch category {
        case .navigation: return settings.lcarsSoundNavEnabled
        case .actions: return settings.lcarsSoundActionsEnabled
        case .alerts: return settings.lcarsSoundAlertsEnabled
        }
    }
    
    /// Pre-warms cached WAV buffers & round-robin `AVAudioPlayer` pools for the active preset.
    public func warmUpIfNeeded() {
        #if canImport(AVFoundation)
        let timbre = activeTimbre(for: SettingsService.shared.settings.uiSkin)
        configureAudioSessionIfNeeded()
        for effect in SoundEffect.allCases {
            _ = nextPlayer(for: CacheKey(effect: effect, timbre: timbre), advance: false)
        }
        #endif
    }
    
    /// Plays an LCARS tactile chirp if enabled (and category allowed), or unconditionally when `forcePreview` is `true`.
    public func play(_ effect: SoundEffect, forcePreview: Bool = false) {
        let settings = SettingsService.shared.settings
        if !forcePreview {
            guard settings.uiSkin.isLcars && settings.lcarsSoundEffectsEnabled else { return }
            guard isCategoryEnabled(effect.category, settings: settings) else { return }
        }
        
        let now = CFAbsoluteTimeGetCurrent()
        if !forcePreview && (now - lastPlayedAt) < Self.debounceInterval {
            return
        }
        lastPlayedEffect = effect
        lastPlayedAt = now
        
        #if canImport(AVFoundation)
        configureAudioSessionIfNeeded()
        ensureAudioSessionActive()
        
        let key = CacheKey(effect: effect, timbre: activeTimbre(for: settings.uiSkin))
        let clampedVol = Float(max(0.15, min(1.0, settings.lcarsSoundVolume)))
        guard let player = nextPlayer(for: key, advance: true) else { return }
        player.stop()
        player.currentTime = 0
        player.volume = clampedVol
        player.play()
        #endif
    }
    
    #if canImport(AVFoundation)
    private func nextPlayer(for key: CacheKey, advance: Bool) -> AVAudioPlayer? {
        if playerPools[key] == nil {
            let wavData: Data
            if let cached = wavCache[key] {
                wavData = cached
            } else {
                let generated = Self.synthesizeWavData(for: key.effect, timbre: key.timbre)
                wavCache[key] = generated
                wavData = generated
            }
            
            var pool: [AVAudioPlayer] = []
            pool.reserveCapacity(Self.voicesPerEffect)
            for _ in 0..<Self.voicesPerEffect {
                if let player = try? AVAudioPlayer(data: wavData, fileTypeHint: AVFileType.wav.rawValue) {
                    player.prepareToPlay()
                    pool.append(player)
                }
            }
            guard !pool.isEmpty else { return nil }
            playerPools[key] = pool
            voiceCursor[key] = 0
        }
        
        guard let pool = playerPools[key], !pool.isEmpty else { return nil }
        let idx = (voiceCursor[key] ?? 0) % pool.count
        if advance {
            voiceCursor[key] = (idx + 1) % pool.count
        }
        return pool[idx]
    }
    
    private func configureAudioSessionIfNeeded() {
        guard !didConfigureAudioSession else { return }
        didConfigureAudioSession = true
        #if os(iOS)
        do {
            let session = AVAudioSession.sharedInstance()
            try session.setCategory(.playback, mode: .default, options: [.mixWithOthers])
            try session.setActive(true)
        } catch {
            didConfigureAudioSession = false
        }
        #endif
    }
    
    private func ensureAudioSessionActive() {
        #if os(iOS)
        try? AVAudioSession.sharedInstance().setActive(true)
        #endif
    }
    #endif
}
