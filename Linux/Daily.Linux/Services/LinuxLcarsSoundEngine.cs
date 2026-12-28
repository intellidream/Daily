using System.Collections.Concurrent;
using System.Diagnostics;

namespace Daily.Linux.Services;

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
/// Pure C# synthesized LCARS 7-cue console sound engine (16-bit 44.1 kHz mono PCM WAV)
/// matching WinUI LcarsSoundEngine. Played asynchronously on Linux via PipeWire (pw-play),
/// with PulseAudio (paplay) and ALSA (aplay) fallbacks.
/// </summary>
public static class LinuxLcarsSoundEngine
{
    private const int SampleRate = 44100;
    private const int LeadInSamples = 661; // ~15ms zero-sample lead-in for cold DAC wake
    private const long DebounceMs = 70;
    private static readonly ConcurrentDictionary<string, string> _cachedWavPaths = new();
    private static long _lastPlayedTicks;

    public static LcarsSoundCategory GetCategory(LcarsSoundEffect effect) => effect switch
    {
        LcarsSoundEffect.Tap or LcarsSoundEffect.Tab or LcarsSoundEffect.Back => LcarsSoundCategory.Navigation,
        LcarsSoundEffect.Alert => LcarsSoundCategory.Alerts,
        _ => LcarsSoundCategory.Actions
    };

    public static void Play(LcarsSoundEffect effect, bool forcePreview = false)
    {
        if (!OperatingSystem.IsLinux()) return;

        try
        {
            var settings = LinuxSettingsService.Load();
            var skin = AppUiSkinExtensions.Parse(settings.UiSkin);

            if (!forcePreview)
            {
                if (!settings.LcarsSoundEffectsEnabled || !skin.IsLcars())
                    return;

                var catEnabled = GetCategory(effect) switch
                {
                    LcarsSoundCategory.Navigation => settings.LcarsSoundNavEnabled,
                    LcarsSoundCategory.Actions => settings.LcarsSoundActionsEnabled,
                    LcarsSoundCategory.Alerts => settings.LcarsSoundAlertsEnabled,
                    _ => true
                };
                if (!catEnabled) return;

                long nowTicks = Environment.TickCount64;
                long prev = Interlocked.Read(ref _lastPlayedTicks);
                if (nowTicks - prev < DebounceMs) return;
                Interlocked.Exchange(ref _lastPlayedTicks, nowTicks);
            }

            bool isPicard = skin == AppUiSkin.LcarsPicard;
            double vol = Math.Clamp(settings.LcarsSoundVolume, 0.15, 1.0);
            int volumeBucket = (int)Math.Round(vol * 20.0);
            double volumeScale = volumeBucket / 20.0;

            var wavPath = GetOrCreateWavFile(effect, isPicard, volumeBucket, volumeScale);
            _ = Task.Run(() => PlayWavFileBestEffort(wavPath));
        }
        catch
        {
            // Audio failures must never interrupt UI interactions.
        }
    }

    private static string GetOrCreateWavFile(LcarsSoundEffect effect, bool isPicard, int volumeBucket, double volumeScale)
    {
        var timbre = isPicard ? "picard" : "classic";
        var key = $"{effect.ToString().ToLowerInvariant()}_{timbre}_{volumeBucket}";
        if (_cachedWavPaths.TryGetValue(key, out var cached) && File.Exists(cached))
            return cached;

        LinuxStoragePaths.EnsureDirectories();
        var path = Path.Combine(LinuxStoragePaths.LcarsSfxCacheDir, $"{key}.wav");
        if (!File.Exists(path))
        {
            var wav = BuildWavBytes(effect, isPicard, volumeScale);
            var temp = path + $".{Environment.ProcessId}.tmp";
            File.WriteAllBytes(temp, wav);
            File.Move(temp, path, overwrite: true);
        }

        _cachedWavPaths[key] = path;
        return path;
    }

    private static void PlayWavFileBestEffort(string wavPath)
    {
        if (TryRunAudioPlayer("pw-play", [wavPath])) return;
        if (TryRunAudioPlayer("paplay", [wavPath])) return;
        _ = TryRunAudioPlayer("aplay", ["-q", wavPath]);
    }

    private static bool TryRunAudioPlayer(string exe, string[] args)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = exe,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            foreach (var arg in args) psi.ArgumentList.Add(arg);

            using var process = Process.Start(psi);
            if (process == null) return false;
            process.WaitForExit(1500);
            return process.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }

    private static byte[] BuildWavBytes(LcarsSoundEffect effect, bool isPicard, double volumeScale)
    {
        (double startHz, double endHz, int durationMs, double gain)[] segments = effect switch
        {
            LcarsSoundEffect.Tap => [(1396.0, 1568.0, 55, 0.54)],
            LcarsSoundEffect.Tab => [(1046.0, 1046.0, 38, 0.56), (0.0, 0.0, 10, 0.0), (1568.0, 1568.0, 48, 0.56)],
            LcarsSoundEffect.Confirm => [(987.0, 987.0, 48, 0.60), (0.0, 0.0, 12, 0.0), (1480.0, 1480.0, 64, 0.60)],
            LcarsSoundEffect.Back => [(1318.0, 1318.0, 36, 0.52), (0.0, 0.0, 10, 0.0), (880.0, 880.0, 56, 0.52)],
            LcarsSoundEffect.Engage => [(784.0, 784.0, 55, 0.62), (0.0, 0.0, 12, 0.0), (1175.0, 1175.0, 55, 0.62), (0.0, 0.0, 12, 0.0), (1568.0, 1568.0, 76, 0.62)],
            LcarsSoundEffect.Scan => [(1244.0, 1244.0, 36, 0.52), (0.0, 0.0, 14, 0.0), (1661.0, 1661.0, 46, 0.52)],
            LcarsSoundEffect.Alert => [(587.0, 587.0, 65, 0.62), (0.0, 0.0, 30, 0.0), (440.0, 440.0, 85, 0.62)],
            _ => [(1396.0, 1568.0, 55, 0.54)]
        };

        double pitchMultiplier = isPicard ? 1.08 : 1.0;

        int totalBodySamples = 0;
        foreach (var seg in segments)
            totalBodySamples += Math.Max(1, (SampleRate * seg.durationMs) / 1000);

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
                continue;
            }

            for (int i = 0; i < count; i++)
            {
                double t = count > 1 ? (double)i / (count - 1) : 0.0;
                double freq = (startHz + (endHz - startHz) * t) * pitchMultiplier;
                phase += (2.0 * Math.PI * freq) / SampleRate;

                double env = 1.0;
                if (i < fadeSamples) env = 0.5 * (1.0 - Math.Cos(Math.PI * i / fadeSamples));
                else if (i >= count - fadeSamples) env = 0.5 * (1.0 - Math.Cos(Math.PI * (count - 1 - i) / fadeSamples));

                double sample = Math.Sin(phase) * gain * env * volumeScale;
                if (isPicard)
                    sample = (sample * 0.85) + (Math.Sin(phase * 2.0) * 0.15 * gain * env * volumeScale);

                short pcm = (short)Math.Clamp(sample * short.MaxValue, short.MinValue, short.MaxValue);
                bw.Write(pcm);
            }
        }

        return ms.ToArray();
    }
}
