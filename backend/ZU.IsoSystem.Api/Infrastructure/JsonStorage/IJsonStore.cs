using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace ZU.IsoSystem.Api.Infrastructure.JsonStorage
{
    public interface IJsonStore
    {
        string StorageRootPath { get; }
        string StateDirectoryPath { get; }
        string JournalDirectoryPath { get; }
        string TransactionsDirectoryPath { get; }
        string IndexesDirectoryPath { get; }
        string BackupsDirectoryPath { get; }
        string AttachmentsDirectoryPath { get; }

        bool IsInitialized { get; }
        JsonIsoStateSnapshot WorkingState { get; }
        JsonIsoStateSnapshot CommittedState { get; }
        JsonStorageManifest Manifest { get; }

        Task EnsureInitializedAsync(CancellationToken cancellationToken = default);
        void EnsureInitialized();
        Task ReloadExternalChangesIfNeededAsync(CancellationToken cancellationToken = default);
        Dictionary<string, byte[]> SerializeAllWorkingCollections();
        IReadOnlyDictionary<string, byte[]> GetCommittedEnvelopeBytes();
        IReadOnlyList<string> DetectChangedCollections(IReadOnlyDictionary<string, byte[]> candidateBytes);

        Task CommitPreparedChangesAsync(
            IReadOnlyList<string> modifiedCollections,
            IReadOnlyDictionary<string, byte[]> postImageBytes,
            string opToken,
            CancellationToken cancellationToken = default);

        void RestoreWorkingStateFromCommittedBytes(IEnumerable<string>? collectionsToRestore = null);

        Task ReplaceAllFromSnapshotAsync(
            JsonIsoStateSnapshot newSnapshot,
            MigrationSummaryInfo? migrationSummary = null,
            CancellationToken cancellationToken = default);

        Task UpdateManifestAsync(Action<JsonStorageManifest> mutate, CancellationToken cancellationToken = default);

        Task<(bool Healthy, string? FailureCategory, string Details)> CheckReadinessAsync(CancellationToken cancellationToken = default);
    }
}

