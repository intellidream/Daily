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
    string SelectedProvider { get; set; }
    string SelectedModel { get; set; }
    string SelectedMode { get; set; }
    bool UseWorktree { get; set; }
    string? SelectedMissionId { get; set; }
    string? StagedPrompt { get; }
    IReadOnlyList<string> GetModelsForSelectedProvider();
    void StageDraft(string prompt);
    string? ConsumeStagedDraft();
    Task<PositronRouteRecommendation?> RecommendRouteAsync(string prompt);
    Task<bool> HandoffMissionAsync(string missionId, string targetProvider, string? targetModel = null);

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
    Task<bool> SendFollowUpAsync(string missionId, string prompt);
    Task SubmitApprovalAsync(PositronMissionRecord mission, bool approved);
    Task SubmitApprovalAsync(PositronMissionRecord mission, string decision);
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
