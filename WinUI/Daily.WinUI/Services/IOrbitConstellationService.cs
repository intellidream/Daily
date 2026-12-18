using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Daily.Models;

namespace Daily_WinUI.Services;

public interface IOrbitConstellationService
{
    string LocalDeviceKey { get; }
    string LocalDisplayName { get; }
    bool IsConnected { get; }
    IReadOnlyList<OrbitConstellationDevice> Devices { get; }
    IReadOnlyList<OrbitDropItem> IncomingDrops { get; }
    OrbitConstellationDevice? ActiveHandoffCandidate { get; }
    string? LastAckToast { get; }
    string? ActiveFindRingSource { get; }
    string? ActiveBreathingPhase { get; }
    bool LanFastLaneEnabled { get; }
    int LanPeerCount { get; }
    bool IsUploadingFile { get; }
    OrbitCameraShareInvite? PendingCameraInvite { get; }
    IReadOnlyList<OrbitCameraStreamSession> ActiveIncomingCameras { get; }
    bool IsMultiCamDirectorPresented { get; }

    event Action? StateChanged;
    event Action<string>? ScreenDirectorRequested;
    event Action<string, string?>? PrismBeamRequested;
    event Action<OrbitDropItem>? DropReceived;
    event Action<OrbitCameraShareInvite>? CameraInviteReceived;
    event Action<string, byte[]>? IncomingCameraFrameReceived;
    event Action<string>? IncomingCameraClosed;

    Task StartAsync();
    Task StopAsync();
    Task RefreshFleetAndDropsAsync();
    void UpdateLocalContext(string? activeModule = null, OrbitHandoffContext? handoff = null, bool clearHandoff = false, bool interactionOccurred = true);
    Task BroadcastLoreenVeilAllAsync(bool enabled);
    Task ToggleLoreenVeilOnDeviceAsync(string targetDeviceKey, bool enabled);
    Task BeamPrismAsync(string url, string? title, string? targetDeviceKey = null);
    Task SendDropAsync(string? text, string? url = null, string? title = null, string dropType = "clipboard_text", string? targetDeviceKey = null);
    Task SendFileDropAsync(string filePath, string? targetDeviceKey = null);
    Task<string?> DownloadFileDropAsync(OrbitDropItem drop);
    bool IsDropDownloading(string dropId);
    void ReportLocalNotice(string message);
    Task SendScreenDirectorAsync(string module, string targetDeviceKey);
    Task SendFindPingAsync(string targetDeviceKey);
    void StopFindRing();
    Task SendVolumeAsync(int? level, int? delta, string? muted, string targetDeviceKey);
    Task SendMediaAsync(string op, string targetDeviceKey);
    Task SendSlideAsync(string direction, string targetDeviceKey);
    Task SendLockDeviceAsync(string targetDeviceKey);
    Task SendSyncedBreathingAsync(bool active, int durationSec = 64, string label = "Orbit Focus Breath");
    Task SendCameraShutterAsync(string op, int delaySec, string targetDeviceKey);
    Task SendTorchToggleAsync(string mode, string targetDeviceKey);
    Task SendHapticNudgeAsync(string label, string targetDeviceKey);
    Task SendShortcutRunAsync(string name, string targetDeviceKey);
    Task SetLanFastLaneEnabledAsync(bool enabled);
    Task AcceptCameraShareAsync(OrbitCameraShareInvite invite);
    Task DeclineCameraShareAsync(OrbitCameraShareInvite invite);
    Task DisconnectIncomingCameraAsync(string sessionId);
    Task StopAllIncomingCamerasAsync();
    void RetryIncomingCamera(string sessionId);
    Task SendCameraControlAsync(string sessionId, string targetDeviceKey, string cmd, string? value = null, long? syncTsMs = null);
    Task SendRecordAllCamerasAsync(bool start);
    Task ConsumeDropAsync(OrbitDropItem drop);
    void ClearAckToast();
}
