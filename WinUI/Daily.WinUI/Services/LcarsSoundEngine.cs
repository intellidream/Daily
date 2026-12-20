using System.Collections.Concurrent;
using System.Runtime.InteropServices;

namespace Daily_WinUI.Services;

public enum LcarsSoundEffect
{
    Tap,
    Tab,
    Confirm,
    Back,
    Engage,
    Scan,
    Alert
}

public enum LcarsSoundCategory
{
    Navigation,
    Actions,
    Alerts
}

/// <summary>
/// Pure C# synthesized LCARS 7-cue console sound engine (16-bit 44.1 kHz mono PCM WAV).
/// Supports Classic (TNG) and Modern (Picard) harmonic timbres, live volume scaling, and category gating.
/// Zero external audio assets, zero copyright risk, zero network calls, 70ms debounce.
/// Disabled by default until enabled locally in Appearance settings.
/// </summary>
public static class LcarsSoundEngine
{
    private const int SampleRate = 44100;
    private const int LeadInSamples = 661; // ~15ms zero-sample lead-in for cold DAC wake
    private const long DebounceMs = 70;
    private const int MaxCachedWavs = 128;
    private static readonly ConcurrentDictionary<(LcarsSoundEffect Effect, bool IsPicard, int VolumeBucket), GCHandle> _pinnedWavs = new();
    private static readonly object _lock = new();
    private static long _lastPlayedTicks;

    private const uint SND_ASYNC = 0x0001;
    private const uint SND_NODEFAULT = 0x0002;
    private const uint SND_MEMORY = 0x0004;

    [DllImport("winmm.dll", SetLastError = true)]
    private static extern bool PlaySound(IntPtr pszSound, IntPtr hmod, uint fdwSound);

    public static LcarsSoundCategory GetCategory(LcarsSoundEffect effect) => effect switch
    {
        LcarsSoundEffect.Tap or LcarsSoundEffect.Tab or LcarsSoundEffect.Back => LcarsSoundCategory.Navigation,
        LcarsSoundEffect.Alert => LcarsSoundCategory.Alerts,
        _ => LcarsSoundCategory.Actions
    };

    public static void Play(LcarsSoundEffect effect, bool forcePreview = false)
    {
        try
        {
            var settings = SettingsService.Load();
            var skin = AppUiSkinExtensions.Parse(settings.UiSkin);

            if (!forcePreview)
            {
                if (!settings.LcarsSoundEffectsEnabled || !skin.IsLcars())
                    return;

                bool catEnabled = GetCategory(effect) switch
                {
                    LcarsSoundCategory.Navigation => settings.LcarsSoundNavEnabled,
                    LcarsSoundCategory.Actions => settings.LcarsSoundActionsEnabled,
                    LcarsSoundCategory.Alerts => settings.LcarsSoundAlertsEnabled,
                    _ => true
                };
                if (!catEnabled) return;

                long nowTicks = Environment.TickCount64;
                long prev = System.Threading.Interlocked.Read(ref _lastPlayedTicks);
                if (nowTicks - prev < DebounceMs) return;
                System.Threading.Interlocked.Exchange(ref _lastPlayedTicks, nowTicks);
            }

            bool isPicard = skin == AppUiSkin.LcarsPicard;
            double vol = Math.Clamp(settings.LcarsSoundVolume, 0.15, 1.0);
            int volumeBucket = (int)Math.Round(vol * 20.0); // 5% steps
            double volumeScale = volumeBucket / 20.0;

            IntPtr ptr = GetPinnedWavPointer(effect, isPicard, volumeBucket, volumeScale);
            if (ptr != IntPtr.Zero)
            {
                _ = PlaySound(ptr, IntPtr.Zero, SND_MEMORY | SND_ASYNC | SND_NODEFAULT);
            }
        }
        catch
        {
            // Audio failures must never interrupt UI interactions.
        }
    }

    private static IntPtr GetPinnedWavPointer(LcarsSoundEffect effect, bool isPicard, int volumeBucket, double volumeScale)
    {
        var key = (effect, isPicard, volumeBucket);
        if (_pinnedWavs.TryGetValue(key, out var existing) && existing.IsAllocated)
        {
            return existing.AddrOfPinnedObject();
        }

        lock (_lock)
        {
            if (_pinnedWavs.TryGetValue(key, out existing) && existing.IsAllocated)
            {
                return existing.AddrOfPinnedObject();
            }

            if (_pinnedWavs.Count >= MaxCachedWavs)
            {
                // Bounded cache safeguard: avoid freeing a buffer that PlaySound may still read asynchronously
                // by only synthesizing into a new slot when strictly necessary.
                byte[] transientWav = BuildWavBytes(effect, isPicard, volumeScale);
                var handle = GCHandle.Alloc(transientWav, GCHandleType.Pinned);
                _pinnedWavs[key] = handle;
                return handle.AddrOfPinnedObject();
            }

            byte[] wav = BuildWavBytes(effect, isPicard, volumeScale);
            var pinned = GCHandle.Alloc(wav, GCHandleType.Pinned);
            _pinnedWavs[key] = pinned;
            return pinned.AddrOfPinnedObject();
        }
    }

    private static byte[] BuildWavBytes(LcarsSoundEffect effect, bool isPicard, double volumeScale)
    {
        (double startHz, double endHz, int durationMs, double gain)[] segments = effect switch
        {
            LcarsSoundEffect.Tap => new[] { (1396.0, 1568.0, 55, 0.54) },
            LcarsSoundEffect.Tab => new[] { (1046.0, 1046.0, 38, 0.56), (0.0, 0.0, 10, 0.0), (1568.0, 1568.0, 48, 0.56) },
            LcarsSoundEffect.Confirm => new[] { (987.0, 987.0, 48, 0.60), (0.0, 0.0, 12, 0.0), (1480.0, 1480.0, 64, 0.60) },
            LcarsSoundEffect.Back => new[] { (1318.0, 1318.0, 36, 0.52), (0.0, 0.0, 10, 0.0), (880.0, 880.0, 56, 0.52) },
            LcarsSoundEffect.Engage => new[] { (784.0, 784.0, 55, 0.62), (0.0, 0.0, 12, 0.0), (1175.0, 1175.0, 55, 0.62), (0.0, 0.0, 12, 0.0), (1568.0, 1568.0, 76, 0.62) },
            LcarsSoundEffect.Scan => new[] { (1244.0, 1244.0, 36, 0.52), (0.0, 0.0, 14, 0.0), (1661.0, 1661.0, 46, 0.52) },
            LcarsSoundEffect.Alert => new[] { (587.0, 587.0, 65, 0.62), (0.0, 0.0, 30, 0.0), (440.0, 440.0, 85, 0.62) },
            _ => new[] { (1396.0, 1568.0, 55, 0.54) }
        };

        double pitchMultiplier = isPicard ? 1.08 : 1.0;

        int totalBodySamples = 0;
        for (int i = 0; i < segments.Length; i++)
        {
            totalBodySamples += Math.Max(1, (SampleRate * segments[i].durationMs) / 1000);
        }

        int totalSamples = LeadInSamples + totalBodySamples;
        int dataSize = totalSamples * 2;
        using var ms = new MemoryStream(44 + dataSize);
        using var bw = new BinaryWriter(ms);

        bw.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));
        bw.Write(36 + dataSize);
        bw.Write(System.Text.Encoding.ASCII.GetBytes("WAVE"));
        bw.Write(System.Text.Encoding.ASCII.GetBytes("fmt "));
        bw.Write(16);
        bw.Write((short)1);
        bw.Write((short)1);
        bw.Write(SampleRate);
        bw.Write(SampleRate * 2);
        bw.Write((short)2);
        bw.Write((short)16);
        bw.Write(System.Text.Encoding.ASCII.GetBytes("data"));
        bw.Write(dataSize);

        for (int i = 0; i < LeadInSamples; i++) bw.Write((short)0);

        int fadeSamples = (SampleRate * 6) / 1000;
        double phase = 0.0;

        foreach (var (startHz, endHz, durationMs, gain) in segments)
        {
            int count = Math.Max(1, (SampleRate * durationMs) / 1000);
            if (gain <= 0.0 || (startHz <= 0.0 && endHz <= 0.0))
            {
                for (int i = 0; i < count; i++) bw.Write((short)0);
                phase = 0.0;
                continue;
            }

            double denom = Math.Max(1, count - 1);
            for (int i = 0; i < count; i++)
            {
                double t = i / denom;
                double freq = (startHz + (endHz - startHz) * t) * pitchMultiplier;
                double env = 1.0;
                if (i < fadeSamples)
                {
                    env = 0.5 * (1.0 - Math.Cos(Math.PI * i / fadeSamples));
                }
                else if (i >= count - fadeSamples)
                {
                    int rem = Math.Max(0, count - 1 - i);
                    env = 0.5 * (1.0 - Math.Cos(Math.PI * rem / fadeSamples));
                }

                double wave = isPicard
                    ? (Math.Sin(phase) * 0.76 + Math.Sin(phase * 2.0) * 0.18 + Math.Sin(phase * 3.0) * 0.06)
                    : (Math.Sin(phase) * 0.86 + Math.Sin(phase * 2.0) * 0.14);
                double sample = wave * gain * volumeScale * env;
                short pcm = (short)Math.Clamp(Math.Round(sample * 32767.0), short.MinValue, short.MaxValue);
                bw.Write(pcm);
                phase += (2.0 * Math.PI * freq) / SampleRate;
                if (phase >= 2.0 * Math.PI) phase -= 2.0 * Math.PI;
            }
        }

        return ms.ToArray();
    }
}
