using System.Collections.Concurrent;
using System.Runtime.InteropServices;

namespace Daily_WinUI.Services;

public enum LcarsSoundEffect
{
    Tap,
    Tab,
    Confirm,
    Alert
}

/// <summary>
/// Pure C# synthesized LCARS-inspired UI chirps (16-bit 44.1 kHz mono PCM WAV).
/// Zero external audio assets, zero copyright risk, zero network calls.
/// Disabled by default until enabled locally in Appearance settings.
/// </summary>
public static class LcarsSoundEngine
{
    private const int SampleRate = 44100;
    private const int LeadInSamples = 661; // ~15ms zero-sample lead-in for cold DAC wake
    private static readonly ConcurrentDictionary<LcarsSoundEffect, GCHandle> _pinnedWavs = new();
    private static readonly object _lock = new();

    private const uint SND_ASYNC = 0x0001;
    private const uint SND_NODEFAULT = 0x0002;
    private const uint SND_MEMORY = 0x0004;
    private const uint SND_NOSTOP = 0x0010;

    [DllImport("winmm.dll", SetLastError = true)]
    private static extern bool PlaySound(IntPtr pszSound, IntPtr hmod, uint fdwSound);

    public static void Play(LcarsSoundEffect effect, bool forcePreview = false)
    {
        try
        {
            if (!forcePreview)
            {
                var settings = SettingsService.Load();
                if (!settings.LcarsSoundEffectsEnabled || !AppUiSkinExtensions.Parse(settings.UiSkin).IsLcars())
                    return;
            }

            IntPtr ptr = GetPinnedWavPointer(effect);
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

    private static IntPtr GetPinnedWavPointer(LcarsSoundEffect effect)
    {
        if (_pinnedWavs.TryGetValue(effect, out var existing) && existing.IsAllocated)
        {
            return existing.AddrOfPinnedObject();
        }

        lock (_lock)
        {
            if (_pinnedWavs.TryGetValue(effect, out existing) && existing.IsAllocated)
            {
                return existing.AddrOfPinnedObject();
            }

            byte[] wav = BuildWavBytes(effect);
            var handle = GCHandle.Alloc(wav, GCHandleType.Pinned);
            _pinnedWavs[effect] = handle;
            return handle.AddrOfPinnedObject();
        }
    }

    private static byte[] BuildWavBytes(LcarsSoundEffect effect)
    {
        (double freq, int durationMs, double gain)[] segments = effect switch
        {
            LcarsSoundEffect.Tap => new[] { (1320.0, 50, 0.55) },
            LcarsSoundEffect.Tab => new[] { (1046.5, 42, 0.48), (1568.0, 48, 0.54) },
            LcarsSoundEffect.Confirm => new[] { (1174.7, 50, 0.52), (1760.0, 68, 0.60) },
            LcarsSoundEffect.Alert => new[] { (880.0, 72, 0.58), (659.3, 82, 0.58) },
            _ => new[] { (1320.0, 50, 0.55) }
        };

        int totalBodySamples = 0;
        for (int i = 0; i < segments.Length; i++)
        {
            totalBodySamples += (SampleRate * segments[i].durationMs) / 1000;
            if (i < segments.Length - 1) totalBodySamples += (SampleRate * 18) / 1000;
        }

        int totalSamples = LeadInSamples + totalBodySamples;
        int dataSize = totalSamples * 2;
        using var ms = new MemoryStream(44 + dataSize);
        using var bw = new BinaryWriter(ms);

        // RIFF / WAVE header
        bw.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));
        bw.Write(36 + dataSize);
        bw.Write(System.Text.Encoding.ASCII.GetBytes("WAVE"));
        bw.Write(System.Text.Encoding.ASCII.GetBytes("fmt "));
        bw.Write(16); // PCM chunk size
        bw.Write((short)1); // PCM format
        bw.Write((short)1); // Mono
        bw.Write(SampleRate);
        bw.Write(SampleRate * 2); // Byte rate
        bw.Write((short)2); // Block align
        bw.Write((short)16); // Bits per sample
        bw.Write(System.Text.Encoding.ASCII.GetBytes("data"));
        bw.Write(dataSize);

        // Cold-DAC wake silence
        for (int i = 0; i < LeadInSamples; i++) bw.Write((short)0);

        int fadeSamples = (SampleRate * 6) / 1000;
        int gapSamples = (SampleRate * 18) / 1000;

        for (int s = 0; s < segments.Length; s++)
        {
            var (freq, durationMs, gain) = segments[s];
            int count = (SampleRate * durationMs) / 1000;
            double twoPiF = 2.0 * Math.PI * freq / SampleRate;

            for (int i = 0; i < count; i++)
            {
                double env = 1.0;
                if (i < fadeSamples)
                {
                    env = 0.5 * (1.0 - Math.Cos(Math.PI * i / fadeSamples));
                }
                else if (i >= count - fadeSamples)
                {
                    int rem = count - 1 - i;
                    env = 0.5 * (1.0 - Math.Cos(Math.PI * rem / fadeSamples));
                }

                double sample = Math.Sin(twoPiF * i) * gain * env;
                short pcm = (short)Math.Clamp(Math.Round(sample * 32767.0), short.MinValue, short.MaxValue);
                bw.Write(pcm);
            }

            if (s < segments.Length - 1)
            {
                for (int i = 0; i < gapSamples; i++) bw.Write((short)0);
            }
        }

        return ms.ToArray();
    }
}
