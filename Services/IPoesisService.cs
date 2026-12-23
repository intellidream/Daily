using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Daily.Models;

namespace Daily.Services
{
    public interface IPoesisService
    {
        event EventHandler? DataChanged;
        Task InitializeAsync();
        Task<List<LocalPoesisEntry>> GetActiveEntriesAsync();
        Task<List<LocalPoesisEntry>> GetTrashedEntriesAsync();
        Task<List<LocalPoesisCollection>> GetActiveCollectionsAsync();
        Task<LocalPoesisEntry> UpsertEntryAsync(LocalPoesisEntry entry, bool immediatePush = false);
        Task<LocalPoesisCollection> CreateCollectionAsync(string title, string colorHex = "#A78BFA");
        Task SoftDeleteEntryAsync(string id);
        Task RestoreEntryAsync(string id);
        Task PermanentlyDeleteEntryAsync(string id);
        Task EmptyTrashAsync();
        Task ReorderEntryAsync(IList<string> visibleIds, string movedId, int toIndex);
        Task ToggleFavoriteAsync(string id);
        Task ToggleVeiledAsync(string id);
        Task SyncWithSupabaseAsync(bool force = false);
    }
}
