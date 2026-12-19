using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Daily.Models;

namespace Daily_WinUI.Services;

public interface IPositronService
{
    event EventHandler? StateChanged;
    event EventHandler<string>? StreamLineReceived;

    IReadOnlyList<PositronNodeRecord> Nodes { get; }
    IReadOnlyList<PositronProjectInfo> Projects { get; }
    IReadOnlyList<PositronProviderInfo> Providers { get; }
    IReadOnlyList<PositronMissionRecord> Missions { get; }
    PositronQuotaSnapshot? Quotas { get; }
    PositronDiffResponse? ActiveDiff { get; }

    string SelectedNodeKey { get; set; }
    string SelectedProjectSlug { get; set; }
    string SelectedModel { get; set; }
    string SelectedMode { get; set; }
    string? SelectedMissionId { get; set; }

    bool IsRefreshing { get; }
    bool IsDispatching { get; }
    bool LanConnected { get; }
    bool CanStartLocalDaemon { get; }
    string? LocalDaemonPath { get; }
    string? LastError { get; }
    string? LastNotice { get; }

    void ClearBanner();
    Task EnsureLoadedAsync();
    Task RefreshAsync(bool force = false);
    Task RefreshQuotasAsync(bool force = true);
    Task<bool> DispatchMissionAsync(string prompt);
    Task SubmitApprovalAsync(PositronMissionRecord mission, bool approved);
    Task CancelMissionAsync(PositronMissionRecord mission);
    Task LoadDiffAsync(string missionId);
    Task MergeWorktreeAsync(string missionId);
    Task DiscardWorktreeAsync(string missionId);
    Task<bool> AddProjectAsync(string path, string? displayName = null);
    Task<bool> CreateProjectAsync(string name);
    Task<bool> RemoveProjectAsync(string slug);
    Task<bool> TryStartLocalDaemonAsync();
    void StopStream();
    void ApplyPairingUri(Uri uri);
    Task TestAndSaveDaemonAsync(string url, string token);
}
