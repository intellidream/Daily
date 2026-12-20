import Foundation
#if canImport(AVFoundation)
import AVFoundation
#endif

/// Pure-Swift synthesized LCARS 7-cue tactile console sound engine.
/// Generates polite, click-free 16-bit mono 44.1 kHz PCM WAV cues in memory with zero external assets,
/// zero copyright risk, and zero network calls. Uses a 2-voice round-robin `AVAudioPlayer` pool per cue
/// plus a 70ms debounce so overlapping navigation/button callbacks never clip or double-fire.
@MainActor
public final class LCARSSoundEngine {
    public static let shared = LCARSSoundEngine()
    
    public enum SoundEffect: String, CaseIterable, Sendable {
        case tap
        case tab
        case confirm
        case back
        case engage
        case scan
        case alert
    }
    
    nonisolated private static let sampleRate: Double = 44_100.0
    private static let debounceInterval: TimeInterval = 0.070
    private static let voicesPerEffect: Int = 2
    
    private var wavCache: [SoundEffect: Data] = [:]
    private var lastPlayedEffect: SoundEffect?
    private var lastPlayedAt: CFAbsoluteTime = 0
    
    #if canImport(AVFoundation)
    private var playerPools: [SoundEffect: [AVAudioPlayer]] = [:]
    private var voiceCursor: [SoundEffect: Int] = [:]
    private var didConfigureAudioSession: Bool = false
    #endif
    
    private init() {}
    
    /// Synthesizes a valid mono 16-bit 44.1 kHz RIFF/WAVE cue for the requested effect.
    nonisolated public static func synthesizeWavData(for effect: SoundEffect) -> Data {
        let segments: [(startHz: Double, endHz: Double, durationMs: Double, amplitude: Double)]
        switch effect {
        case .tap:
            // Standard console touch
            segments = [
                (1396, 1568, 55, 0.54)
            ]
        case .tab:
            // Panel / module switch
            segments = [
                (1046, 1046, 38, 0.56),
                (0, 0, 10, 0.0),
                (1568, 1568, 48, 0.56)
            ]
        case .confirm:
            // Acknowledge / log / complete
            segments = [
                (987, 987, 48, 0.60),
                (0, 0, 12, 0.0),
                (1480, 1480, 64, 0.60)
            ]
        case .back:
            // Dismiss / return to deck
            segments = [
                (1318, 1318, 36, 0.52),
                (0, 0, 10, 0.0),
                (880, 880, 56, 0.52)
            ]
        case .engage:
            // Activate LCARS / major command
            segments = [
                (784, 784, 55, 0.62),
                (0, 0, 12, 0.0),
                (1175, 1175, 55, 0.62),
                (0, 0, 12, 0.0),
                (1568, 1568, 76, 0.62)
            ]
        case .scan:
            // Refresh / telemetry sync
            segments = [
                (1244, 1244, 36, 0.52),
                (0, 0, 14, 0.0),
                (1661, 1661, 46, 0.52)
            ]
        case .alert:
            // Warning / destructive / deny
            segments = [
                (587, 587, 65, 0.62),
                (0, 0, 30, 0.0),
                (440, 440, 85, 0.62)
            ]
        }
        
        let leadInSamples = Int(0.015 * sampleRate) // 15ms silence pad so cold DAC wake-up never clips attack
        let totalMs = segments.reduce(0.0) { $0 + $1.durationMs }
        var samples: [Int16] = []
        samples.reserveCapacity(leadInSamples + Int((totalMs / 1000.0) * sampleRate) + 16)
        samples.append(contentsOf: repeatElement(0, count: leadInSamples))
        
        var phase: Double = 0.0
        let fadeSamples = Int(0.006 * sampleRate) // 6ms raised-cosine Hann fade to prevent clicks/pops
        
        for seg in segments {
            let count = max(1, Int((seg.durationMs / 1000.0) * sampleRate))
            if seg.amplitude <= 0.0 || (seg.startHz <= 0.0 && seg.endHz <= 0.0) {
                samples.append(contentsOf: repeatElement(0, count: count))
                phase = 0.0
                continue
            }
            
            for i in 0..<count {
                let t = Double(i) / Double(max(1, count - 1))
                let freq = seg.startHz + (seg.endHz - seg.startHz) * t
                
                var env = 1.0
                if i < fadeSamples {
                    let x = Double(i) / Double(max(1, fadeSamples))
                    env = 0.5 * (1.0 - cos(.pi * x))
                } else if i >= count - fadeSamples {
                    let remaining = Double(count - 1 - i)
                    let x = remaining / Double(max(1, fadeSamples))
                    env = 0.5 * (1.0 - cos(.pi * x))
                }
                
                // Warm computer-console timbre with subtle 2nd harmonic
                let sampleVal = (sin(phase) * 0.86 + sin(phase * 2.0) * 0.14) * seg.amplitude * env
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
        appendLE(UInt32(16))       // PCM subchunk size
        appendLE(UInt16(1))        // PCM audio format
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
    
    /// Pre-warms cached WAV buffers & round-robin `AVAudioPlayer` pools for zero-latency first tap.
    public func warmUpIfNeeded() {
        #if canImport(AVFoundation)
        configureAudioSessionIfNeeded()
        for effect in SoundEffect.allCases {
            _ = nextPlayer(for: effect, advance: false)
        }
        #endif
    }
    
    /// Plays an LCARS tactile chirp if enabled (and an LCARS skin is active), or unconditionally when `forcePreview` is `true`.
    public func play(_ effect: SoundEffect, forcePreview: Bool = false) {
        if !forcePreview {
            let settings = SettingsService.shared.settings
            guard settings.uiSkin.isLcars && settings.lcarsSoundEffectsEnabled else { return }
        }
        
        let now = CFAbsoluteTimeGetCurrent()
        if !forcePreview && (now - lastPlayedAt) < Self.debounceInterval {
            // Suppress overlapping duplicate/secondary cues fired within 70ms of another cue
            return
        }
        lastPlayedEffect = effect
        lastPlayedAt = now
        
        #if canImport(AVFoundation)
        configureAudioSessionIfNeeded()
        ensureAudioSessionActive()
        
        guard let player = nextPlayer(for: effect, advance: true) else { return }
        player.stop()
        player.currentTime = 0
        player.volume = 0.85
        player.play()
        #endif
    }
    
    #if canImport(AVFoundation)
    private func nextPlayer(for effect: SoundEffect, advance: Bool) -> AVAudioPlayer? {
        if playerPools[effect] == nil {
            let wavData: Data
            if let cached = wavCache[effect] {
                wavData = cached
            } else {
                let generated = Self.synthesizeWavData(for: effect)
                wavCache[effect] = generated
                wavData = generated
            }
            
            var pool: [AVAudioPlayer] = []
            pool.reserveCapacity(Self.voicesPerEffect)
            for _ in 0..<Self.voicesPerEffect {
                if let player = try? AVAudioPlayer(data: wavData, fileTypeHint: AVFileType.wav.rawValue) {
                    player.volume = 0.85
                    player.prepareToPlay()
                    pool.append(player)
                }
            }
            guard !pool.isEmpty else { return nil }
            playerPools[effect] = pool
            voiceCursor[effect] = 0
        }
        
        guard let pool = playerPools[effect], !pool.isEmpty else { return nil }
        let idx = (voiceCursor[effect] ?? 0) % pool.count
        if advance {
            voiceCursor[effect] = (idx + 1) % pool.count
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
