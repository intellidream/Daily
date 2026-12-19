import Foundation
#if canImport(AVFoundation)
import AVFoundation
#endif

/// Pure-Swift synthesized LCARS tactile chirp engine.
/// Generates polite, click-free 16-bit PCM WAV cues in memory with zero external assets,
/// zero copyright risk, and zero network calls. Respects iOS silent mode & mixes with music.
@MainActor
public final class LCARSSoundEngine {
    public static let shared = LCARSSoundEngine()
    
    public enum SoundEffect: String, CaseIterable, Sendable {
        case tap
        case confirm
        case back
        case engage
        case alert
    }
    
    nonisolated private static let sampleRate: Double = 44_100.0
    private var wavCache: [SoundEffect: Data] = [:]
    
    #if canImport(AVFoundation)
    private var playerPool: [AVAudioPlayer] = []
    private var poolCursor: Int = 0
    private var didConfigureAudioSession: Bool = false
    #endif
    
    private init() {}
    
    /// Synthesizes a valid mono 16-bit 44.1 kHz RIFF/WAVE cue for the requested effect.
    nonisolated public static func synthesizeWavData(for effect: SoundEffect) -> Data {
        let segments: [(startHz: Double, endHz: Double, durationMs: Double, amplitude: Double)]
        switch effect {
        case .tap:
            segments = [
                (1260, 1520, 42, 0.22)
            ]
        case .confirm:
            segments = [
                (880, 880, 34, 0.22),
                (0, 0, 6, 0.0),
                (1320, 1320, 36, 0.24)
            ]
        case .back:
            segments = [
                (1180, 800, 48, 0.20)
            ]
        case .engage:
            segments = [
                (660, 660, 42, 0.20),
                (0, 0, 7, 0.0),
                (990, 990, 42, 0.22),
                (0, 0, 7, 0.0),
                (1320, 1320, 42, 0.24)
            ]
        case .alert:
            segments = [
                (920, 920, 42, 0.25),
                (0, 0, 21, 0.0),
                (920, 920, 42, 0.25)
            ]
        }
        
        var samples: [Int16] = []
        let totalMs = segments.reduce(0.0) { $0 + $1.durationMs }
        samples.reserveCapacity(Int((totalMs / 1000.0) * sampleRate) + 16)
        
        var phase: Double = 0.0
        let fadeSamples = Int(0.005 * sampleRate) // 5ms raised-cosine fade to prevent clicks/pops
        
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
                
                // Subtle second harmonic for warm glass-computer timbre
                let sampleVal = (sin(phase) * 0.88 + sin(phase * 2.0) * 0.12) * seg.amplitude * env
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
    
    /// Plays an LCARS tactile chirp if enabled (and an LCARS skin is active), or unconditionally when `forcePreview` is `true`.
    public func play(_ effect: SoundEffect, forcePreview: Bool = false) {
        if !forcePreview {
            let settings = SettingsService.shared.settings
            guard settings.uiSkin.isLcars && settings.lcarsSoundEffectsEnabled else { return }
        }
        
        #if canImport(AVFoundation)
        configureAudioSessionIfNeeded()
        
        let wavData: Data
        if let cached = wavCache[effect] {
            wavData = cached
        } else {
            let generated = Self.synthesizeWavData(for: effect)
            wavCache[effect] = generated
            wavData = generated
        }
        
        do {
            let player = try AVAudioPlayer(data: wavData, fileTypeHint: AVFileType.wav.rawValue)
            player.volume = 0.65
            player.prepareToPlay()
            
            if playerPool.count < 3 {
                playerPool.append(player)
            } else {
                let slot = poolCursor % 3
                playerPool[slot].stop()
                playerPool[slot] = player
                poolCursor = (poolCursor + 1) % 3
            }
            
            player.play()
        } catch {
            // Silently ignore audio hardware errors (e.g., headless test environments)
        }
        #endif
    }
    
    #if canImport(AVFoundation)
    private func configureAudioSessionIfNeeded() {
        guard !didConfigureAudioSession else { return }
        didConfigureAudioSession = true
        #if os(iOS)
        do {
            try AVAudioSession.sharedInstance().setCategory(.ambient, options: [.mixWithOthers])
            try AVAudioSession.sharedInstance().setActive(true)
        } catch {
            // Never interrupt app UX if audio session activation fails
        }
        #endif
    }
    #endif
}
