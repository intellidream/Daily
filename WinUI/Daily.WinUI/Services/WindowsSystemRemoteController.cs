using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Daily.Models;
using Windows.Media.Control;

namespace Daily_WinUI.Services;

/// <summary>
/// Windows 11 native System Remote controller: CoreAudio Endpoint Volume, GSMTC media controls,
/// Win32 LockWorkStation, and SendInput presentation slide stepping.
/// </summary>
internal static class WindowsSystemRemoteController
{
    public static (int? pct, bool? muted) ReadCurrentVolumeAndMute()
    {
        try
        {
            var volume = GetEndpointVolume();
            if (volume == null) return (null, null);
            try
            {
                volume.GetMasterVolumeLevelScalar(out float scalar);
                volume.GetMute(out bool muted);
                return ((int)Math.Round(scalar * 100f), muted);
            }
            finally
            {
                Marshal.ReleaseComObject(volume);
            }
        }
        catch
        {
            return (null, null);
        }
    }

    public static (bool ok, string message) HandleVolume(int? level, int? delta, string? muted)
    {
        try
        {
            var volume = GetEndpointVolume();
            if (volume == null) return (false, "Audio endpoint unavailable");

            try
            {
                if (!string.IsNullOrWhiteSpace(muted))
                {
                    volume.GetMute(out bool currentMute);
                    bool nextMute = muted.Equals("toggle", StringComparison.OrdinalIgnoreCase)
                        ? !currentMute
                        : muted.Equals("true", StringComparison.OrdinalIgnoreCase);
                    Marshal.ThrowExceptionForHR(volume.SetMute(nextMute, Guid.Empty));
                    return (true, nextMute ? "PC Muted" : "PC Unmuted");
                }

                volume.GetMasterVolumeLevelScalar(out float currentScalar);
                int currentPct = (int)Math.Round(currentScalar * 100f);
                int targetPct = level.HasValue
                    ? Math.Clamp(level.Value, 0, 100)
                    : Math.Clamp(currentPct + (delta ?? 0), 0, 100);
                if (targetPct > 0)
                {
                    volume.GetMute(out bool isMuted);
                    if (isMuted) volume.SetMute(false, Guid.Empty);
                }
                Marshal.ThrowExceptionForHR(volume.SetMasterVolumeLevelScalar(targetPct / 100f, Guid.Empty));
                return (true, $"Volume {targetPct}%");
            }
            finally
            {
                Marshal.ReleaseComObject(volume);
            }
        }
        catch (Exception ex)
        {
            return (false, $"Volume error: {ex.Message}");
        }
    }

    public static async Task<OrbitNowPlaying?> ReadCurrentNowPlayingAsync()
    {
        try
        {
            var mgr = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            if (mgr == null) return null;

            GlobalSystemMediaTransportControlsSession? picked = null;
            string status = "paused";
            var sessions = mgr.GetSessions();
            if (sessions != null)
            {
                foreach (var s in sessions)
                {
                    var pb = s.GetPlaybackInfo()?.PlaybackStatus;
                    if (pb == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
                    {
                        picked = s;
                        status = "playing";
                        break;
                    }
                }
            }

            if (picked == null)
            {
                var current = mgr.GetCurrentSession();
                if (current == null) return null;
                var pb = current.GetPlaybackInfo()?.PlaybackStatus;
                if (pb == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
                {
                    picked = current;
                    status = "playing";
                }
                else if (pb == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Paused)
                {
                    picked = current;
                    status = "paused";
                }
                else
                {
                    return null;
                }
            }

            var props = await picked.TryGetMediaPropertiesAsync();
            var title = props?.Title?.Trim();
            if (string.IsNullOrWhiteSpace(title)) return null;

            return new OrbitNowPlaying
            {
                Title = title,
                Artist = string.IsNullOrWhiteSpace(props?.Artist) ? null : props!.Artist.Trim(),
                App = FormatSourceApp(picked.SourceAppUserModelId),
                Status = status,
                UpdatedAtMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
            };
        }
        catch
        {
            return null;
        }
    }

    private static string FormatSourceApp(string? aumid)
    {
        var raw = (aumid ?? string.Empty).Trim().ToLowerInvariant();
        if (raw.Contains("spotify")) return "Spotify";
        if (raw.Contains("brave")) return "Brave";
        if (raw.Contains("msedge") || raw.Contains("edge")) return "Edge";
        if (raw.Contains("chrome")) return "Chrome";
        if (raw.Contains("firefox")) return "Firefox";
        if (raw.Contains("vlc")) return "VLC";
        if (raw.Contains("zunemusic") || raw.Contains("mediaplayer")) return "Media Player";
        if (raw.Contains("itunes") || raw.Contains("applemusic")) return "Apple Music";
        if (string.IsNullOrWhiteSpace(aumid)) return "Media";
        var baseName = aumid.Split('!')[0].Split('.')[0];
        return string.IsNullOrWhiteSpace(baseName) ? "Media" : baseName;
    }

    public static async Task<(bool ok, string message)> HandleMediaAsync(string op)
    {
        try
        {
            var mgr = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            var session = mgr?.GetCurrentSession();
            if (session == null) return (false, "No active media session");

            bool ok = op.Trim().ToLowerInvariant() switch
            {
                "next" => await session.TrySkipNextAsync(),
                "previous" => await session.TrySkipPreviousAsync(),
                "play" => await session.TryPlayAsync(),
                "pause" => await session.TryPauseAsync(),
                _ => await session.TryTogglePlayPauseAsync()
            };

            string? track = null;
            try
            {
                var props = await session.TryGetMediaPropertiesAsync();
                track = string.IsNullOrWhiteSpace(props?.Title) ? null : props.Title;
            }
            catch { }

            return (ok, ok ? (track != null ? $"{op}: {track}" : $"Media {op}") : "Media command declined");
        }
        catch (Exception ex)
        {
            return (false, $"Media error: {ex.Message}");
        }
    }

    public static (bool ok, string message) HandleLock()
    {
        bool ok = LockWorkStation();
        if (ok) return (true, "Workstation locked");
        int err = Marshal.GetLastWin32Error();
        return (false, $"LockWorkStation failed (err {err})");
    }

    public static (bool ok, string message) HandleSlide(string direction)
    {
        ushort vk = direction.Equals("prev", StringComparison.OrdinalIgnoreCase) ||
                    direction.Equals("previous", StringComparison.OrdinalIgnoreCase)
            ? (ushort)0x25 // VK_LEFT
            : (ushort)0x27; // VK_RIGHT

        var inputs = new INPUT[2];
        inputs[0] = new INPUT
        {
            type = 1, // INPUT_KEYBOARD
            U = new InputUnion { ki = new KEYBDINPUT { wVk = vk } }
        };
        inputs[1] = new INPUT
        {
            type = 1,
            U = new InputUnion { ki = new KEYBDINPUT { wVk = vk, dwFlags = 0x0002 } } // KEYEVENTF_KEYUP
        };

        uint sent = SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());
        bool ok = sent == 2;
        return (ok, ok ? $"Slide {direction}" : "SendInput blocked");
    }

    private static IAudioEndpointVolume? GetEndpointVolume()
    {
        var enumeratorType = Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"));
        if (enumeratorType == null) return null;
        var enumeratorObj = Activator.CreateInstance(enumeratorType);
        if (enumeratorObj is not IMMDeviceEnumerator enumerator) return null;

        IMMDevice? device = null;
        try
        {
            int hr = enumerator.GetDefaultAudioEndpoint(0 /* eRender */, 1 /* eMultimedia */, out device);
            if (hr != 0 || device == null) return null;
            Guid iid = typeof(IAudioEndpointVolume).GUID;
            hr = device.Activate(ref iid, 23 /* CLSCTX_ALL */, IntPtr.Zero, out object epObj);
            return hr == 0 ? epObj as IAudioEndpointVolume : null;
        }
        finally
        {
            if (device != null) Marshal.ReleaseComObject(device);
            Marshal.ReleaseComObject(enumerator);
        }
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool LockWorkStation();

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT
    {
        public uint type;
        public InputUnion U;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)] public MOUSEINPUT mi;
        [FieldOffset(0)] public KEYBDINPUT ki;
        [FieldOffset(0)] public HARDWAREINPUT hi;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSEINPUT
    {
        public int dx;
        public int dy;
        public uint mouseData;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT
    {
        public ushort wVk;
        public ushort wScan;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct HARDWAREINPUT
    {
        public uint uMsg;
        public ushort wParamL;
        public ushort wParamH;
    }

    [ComImport]
    [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, int dwStateMask, out IntPtr ppDevices);
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice ppEndpoint);
    }

    [ComImport]
    [Guid("D666063F-1587-4E43-81F1-B948E807363F")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, uint dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
    }

    [ComImport]
    [Guid("5CDF2C82-841E-4546-9722-0CF74078229A")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioEndpointVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(IntPtr pNotify);
        [PreserveSig] int UnregisterControlChangeNotify(IntPtr pNotify);
        [PreserveSig] int GetChannelCount(out uint pnChannelCount);
        [PreserveSig] int SetMasterVolumeLevel(float fLevelDB, ref Guid pguidEventContext);
        [PreserveSig] int SetMasterVolumeLevelScalar(float fLevel, [MarshalAs(UnmanagedType.LPStruct)] Guid pguidEventContext);
        [PreserveSig] int GetMasterVolumeLevel(out float pfLevelDB);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float pfLevel);
        [PreserveSig] int SetChannelVolumeLevel(uint nChannel, float fLevelDB, ref Guid pguidEventContext);
        [PreserveSig] int SetChannelVolumeLevelScalar(uint nChannel, float fLevel, ref Guid pguidEventContext);
        [PreserveSig] int GetChannelVolumeLevel(uint nChannel, out float pfLevelDB);
        [PreserveSig] int GetChannelVolumeLevelScalar(uint nChannel, out float pfLevel);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool bMute, [MarshalAs(UnmanagedType.LPStruct)] Guid pguidEventContext);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool pbMute);
    }
}
